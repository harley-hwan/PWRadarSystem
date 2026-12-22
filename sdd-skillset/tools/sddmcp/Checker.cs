using System.Text.RegularExpressions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SddRun;

namespace SddMcp;

/// <summary>
/// 실제 MCP 클라이언트로 서버에 접속해 확인한다(sddmcp check). 기본은 조회만 하고, --full은 시험용 작업 폴더에서
/// 작성·제출·고치기·검증·조립과 보호 규칙(경로 탈출, 없는 함수 이름 저장 거부 등)까지 시험한다.
/// </summary>
public static class Checker
{
    static int fail, pass;
    static void T(string name, bool ok, string detail = "")
    {
        if (ok) { pass++; Console.WriteLine($"PASS {name}"); }
        else { fail++; Console.WriteLine($"FAIL {name}: {Hub.Short(detail, 600)}"); }
    }

    public static async Task<int> Run(ServerOptions opt, string? url, bool full)
    {
        IClientTransport tr;
        if (url != null)
        {
            var o = new HttpClientTransportOptions { Endpoint = new Uri(url), TransportMode = HttpTransportMode.StreamableHttp, Name = "sddmcp" };
            if (Environment.GetEnvironmentVariable("SDD_MCP_TOKEN") is { Length: > 0 } tok) o.AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + tok };
            tr = new HttpClientTransport(o);
        }
        else
        {
            var (cmd, a) = Program.Self();
            a.AddRange(new[] { "--work", opt.Work, "--max-chars", opt.MaxChars.ToString() });
            if (opt.Skills != null) a.AddRange(new[] { "--skills", opt.Skills });
            if (opt.ReadOnly) a.Add("--read-only");
            tr = new StdioClientTransport(new StdioClientTransportOptions { Name = "sddmcp", Command = cmd, Arguments = a, StandardErrorLines = l => Console.WriteLine("  서버> " + l) });
        }
        McpClient c;
        try { c = await McpClient.CreateAsync(tr); }
        catch (Exception e) { Console.WriteLine($"FAIL 접속: {e.Message}"); return 1; }
        await using var _ = c;

        async Task<(bool Err, string Text)> Call(string tool, params (string, object?)[] args)
        {
            var r = await c.CallToolAsync(tool, args.ToDictionary(x => x.Item1, x => x.Item2));
            return (r.IsError == true, string.Join("\n", r.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        }

        T($"접속({(url ?? "stdio")}): {c.ServerInfo.Name} {c.ServerInfo.Version}, 프로토콜 {c.NegotiatedProtocolVersion}", c.ServerInfo.Name == "sddmcp");
        var tools = await c.ListToolsAsync();
        T($"도구 {tools.Count}개: {string.Join(", ", tools.Select(t => t.Name))}", tools.Count >= 9);
        T("게이트 승인·설계 지도 수정·시험 실행 도구가 없음", !tools.Any(t => Regex.IsMatch(t.Name, "gate|approve|design_(set|write)|facts_add|exec|shell")));
        bool ro = !tools.Any(t => t.Name == "write_start");
        var st = await Call("sdd_status");
        T("sdd_status", !st.Err && st.Text.Contains("작업 폴더"), st.Text);
        if (!full) { Console.WriteLine("\n" + st.Text); return End(); }

        // ------------------------------------------------------------ 조회
        var ls = await Call("unit_list");
        T("unit_list", !ls.Err && ls.Text.StartsWith("단위 "), ls.Text);
        var dg = await Call("design_get"); var csu = Regex.Match(dg.Text, @"CSU (\S+) .*?\[(\S+)\]");
        T("design_get 전체", !dg.Err && csu.Success, dg.Text);
        var d1 = await Call("design_get", ("id", csu.Groups[2].Value));
        T("design_get 설계 식별자", !d1.Err && d1.Text.StartsWith("CSU " + csu.Groups[1].Value), d1.Text);
        string fn = Regex.Match(d1.Text, @"functions: (\w+)").Groups[1].Value;
        var cs = await Call("code_search", ("query", fn));
        T($"code_search {fn}", !cs.Err && cs.Text.Contains($"- {fn} [") && cs.Text.Contains("부르는 함수"), cs.Text);
        T("code_search 본문", (await Call("code_search", ("query", fn), ("mode", "text"))) is (false, var tx) && tx.Contains(fn + "("), "");
        var cr = await Call("code_read", ("symbol", fn));
        T($"code_read {fn}", !cr.Err && cr.Text.Contains("■") && cr.Text.Contains(fn), cr.Text);
        T("facts_query", (await Call("facts_query")) is (false, var fq) && fq.Contains("{{F:"), "");
        foreach (var bad in new[] { "../mini-work/project.yaml", @"..\..\Windows\win.ini", @"C:\Windows\win.ini", "/etc/passwd", "project.yaml" })
        {
            var r = await Call("code_read", ("path", bad));
            T($"code_read 거부: {bad}", r.Err && !r.Text.Contains("■"), r.Text);
        }
        T("없는 단위 오류를 알려 줌", (await Call("unit_context", ("unit", "9.9.9"))) is (true, var nu) && nu.Contains("9.9.9"), "");
        var res = await c.ListResourcesAsync(); var rt = await c.ListResourceTemplatesAsync();
        T($"자료 {res.Count}개, 자료 틀 {rt.Count}개", res.Count == 3 && rt.Count == 2);
        T("자료 읽기(설계 지도)", (await c.ReadResourceAsync("sdd://design-map")).Contents.OfType<TextResourceContents>().First().Text.Contains("csci"));
        if (ro) return End();
        T("프롬프트 3개", (await c.ListPromptsAsync()).Count == 3);

        // ------------------------------------------------------------ 작성 → 제출 → 고치기
        var w = await Call("write_start", ("all_pending", true), ("wait_seconds", 0));
        T("write_start(배경 실행)", !w.Err && w.Text.Contains("작업 W"), w.Text);
        for (int i = 0; i < 60 && !w.Err && w.Text.Contains("아직 진행 중"); i++) w = await Call("job_status", ("wait_seconds", 5));
        T("job_status 끝남, 실패 0", !w.Err && w.Text.Contains("[끝남]") && w.Text.Contains("실패 0"), w.Text);
        var ok = await Call("unit_list", ("status", "ok")); var todo = await Call("unit_list", ("status", "todo"));
        T("모든 단위 완료", !ok.Err && todo.Text == "맞는 단위 없음", todo.Text);
        T("다시 부르면 쓸 단위 없음", (await Call("write_start", ("all_pending", true))) is (false, var again) && again.Contains("쓸 단위가 없다"), "");

        string unit = Regex.Match(ok.Text, @"^(\S+) \| 완료 \| csu_detail", RegexOptions.Multiline).Groups[1].Value;
        var sk = await Call("unit_context", ("unit", unit), ("what", "skeleton"));
        var pr = await Call("unit_context", ("unit", unit));
        T($"unit_context {unit}", !sk.Err && sk.Text.Contains("{{LLM") && !pr.Err && pr.Text.Contains("작성 규칙"), sk.Text);
        T("unit_submit: 골격만 낸 글 거부", (await Call("unit_submit", ("unit", unit), ("text", sk.Text))) is (true, var s1) && s1.Contains("저장하지 않음"), "");
        T("거부해도 완료 상태 유지", (await Call("unit_list", ("status", "ok"), ("prefix", unit))).Text.Contains(unit + " | 완료"), "");
        string good = LlmClient.Mock(sk.Text);
        var sub = await Call("unit_submit", ("unit", unit), ("text", good));
        T("unit_submit: 채운 글 저장", !sub.Err && sub.Text.Contains("통과"), sub.Text);

        string file = unit + ".md";
        var toc = await Call("manuscript_read");
        T("manuscript_read 차례", !toc.Err && toc.Text.Contains(file), toc.Text);
        string sec = Regex.Match(toc.Text, @"^\s*(\d+(?:\.\d+)+)\.? .*\(" + Regex.Escape(file) + @":\d+\)", RegexOptions.Multiline).Groups[1].Value;
        var ms = await Call("manuscript_read", ("section", sec));
        T($"manuscript_read {sec}", !ms.Err && ms.Text.Contains("■ " + file), ms.Text);
        string? line = ms.Text.Split('\n').FirstOrDefault(l => l.Length > 8 && l.Contains("추후결정") && ms.Text.Split(l).Length == 2);
        if (line != null)
        {
            var e1 = await Call("manuscript_edit", ("file", file), ("old_text", line), ("new_text", line.Replace("추후결정", "`no_such_function_xyz()`를 부른다")));
            T("manuscript_edit: 없는 함수 이름 거부", e1.Err && e1.Text.Contains("새 오류"), e1.Text);
            var e2 = await Call("manuscript_edit", ("file", file), ("old_text", line), ("new_text", line.Replace("추후결정", $"`{fn}()` 참조. 추후결정")));
            T("manuscript_edit: 바른 고치기 저장", !e2.Err && e2.Text.Contains("_backup"), e2.Text);
        }
        else T("manuscript_edit: 고칠 줄 찾기", false, ms.Text);
        T("manuscript_edit: 목록 밖 파일 거부", (await Call("manuscript_edit", ("file", "../project.yaml"), ("old_text", "a"), ("new_text", "b"))).Err);

        // ------------------------------------------------------------ 검증 → 조립
        async Task<(bool Err, string Text)> Done((bool Err, string Text) r) { for (int i = 0; i < 60 && !r.Err && r.Text.Contains("아직 진행 중"); i++) r = await Call("job_status", ("wait_seconds", 5)); return r; }
        var v = await Done(await Call("verify_run"));
        T("verify_run 오류 0", !v.Err && v.Text.Contains("오류 0"), v.Text);
        var b = await Done(await Call("build", ("format", "all")));
        T("build(hwpx, docx)", !b.Err && Regex.Matches(b.Text, "형식 검사 통과").Count == 2, b.Text);
        st = await Call("sdd_status");
        T("마지막 상태", !st.Err && st.Text.Contains("SDD.hwpx"), st.Text);
        return End();
    }

    static int End() { Console.WriteLine($"\n{pass}/{pass + fail} 통과"); return fail == 0 ? 0 : 1; }
}
