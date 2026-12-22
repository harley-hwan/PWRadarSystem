using System.ComponentModel;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using SddCheck;
using SddRun;

namespace SddMcp;

/// <summary>
/// 실행 도구: 작업 폴더 안의 원고·검증 보고서·결과 문서만 쓴다. 소스 코드, 설계 지도, 사실 DB, project.yaml을 고치는 도구와
/// 게이트(G1~G4)를 승인하는 도구는 일부러 두지 않았다(사람이 한다). --read-only로 켜면 이 도구들은 등록되지 않는다.
/// </summary>
[McpServerToolType]
public sealed class RunTools(Hub hub)
{
    const string WaitHelp = "끝날 때까지 기다릴 최대 시간(초, 0~50). 넘으면 배경에서 계속되고 job_status로 확인한다";

    // ------------------------------------------------------------------ 원고 작성

    [McpServerTool(Name = "write_start", Title = "원고 작성 시작", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description("작성 단위를 하네스가 쓰게 한다: 골격 만들기 → project.yaml에 적힌 LLM 서버 호출 → 검증 → 틀리면 다시 쓰기. 배경에서 돌며 진행은 job_status로 본다. 많은 단위를 쓸 때는 직접 쓰지 말고 이 도구를 쓴다.")]
    public async Task<string> WriteStart(
        [Description("쓸 단위 번호(쉼표로 여러 개, 예: 4.1.1.1,4.1.1.2). 앞부분만 적으면 그 아래 단위 전부(예: 4.1.1)")] string units = "",
        [Description("true면 아직 완료되지 않은(대기·실패) 단위 전부")] bool all_pending = false,
        [Description("true면 완료된 단위도 다시 쓴다. 사용자가 다시 쓰라고 했을 때만 true")] bool redo = false,
        [Description(WaitHelp)] int wait_seconds = 20,
        CancellationToken ct = default)
    {
        var ids = units.Split(new[] { ',', ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (ids.Count == 0 && !all_pending) throw new McpException("units에 단위 번호를 적거나 all_pending=true로 부른다");
        if (ids.Count > 0 && all_pending) throw new McpException("units와 all_pending 중 하나만 쓴다");
        if (all_pending && redo) throw new McpException("all_pending은 완료되지 않은 단위만 쓴다. 다시 쓰려면 units에 번호를 적고 redo=true");
        hub.EnsureIdle();
        var log = new LineWriter();
        var r = new Runner(hub.Work, hub.Opt.Skills, log);
        hub.NeedOwnManuscript(r);
        var pick = ids.Count > 0 ? SddRun.Program.Select(r, ids, null) : r.Plan;
        var todo = pick.Where(u => redo || QueryTools.State(r, u) != "ok").ToList();
        if (todo.Count == 0) return $"쓸 단위가 없다: 고른 {pick.Count}개가 모두 완료됨(다시 쓰려면 redo=true)";
        string title = $"원고 작성: {string.Join(", ", todo.Take(4).Select(u => u.Id))}{(todo.Count > 4 ? $" 등 {todo.Count}개" : "")}";
        return await hub.RunJob(title, todo.Count, wait_seconds, ct, j =>
        {
            j.Log = log;
            // 서버가 꺼져 있으면 모든 단위가 실패로 바뀌므로, 원고를 건드리기 전에 짧은 요청으로 확인한다
            if (todo.Any(u => u.UsesLlm)) new LlmClient(r.Cfg).Chat("너는 한국어로 답한다.", "'확인'이라고만 답하라.", 0, "# 확인\n");
            var kept = todo.Select(u => hub.Backup(u.File)).Where(b => b != null).ToList();
            r.OnUnit = (_, ok) => { if (ok) Interlocked.Increment(ref j.Ok); else Interlocked.Increment(ref j.Failed); };
            r.SavePlan();
            r.Write(todo, true, false, null, j.Cancel.Token);
            var bad = todo.Where(u => QueryTools.State(r, u) == "failed").ToList();
            var sb = new StringBuilder(j.Describe(0, j.Cancel.IsCancellationRequested ? "중단됨" : "끝남"));
            if (kept.Count > 0) sb.Append($"\n이전 원고 {kept.Count}개는 45_units/_backup에 남겼다");
            foreach (var u in bad.Take(8)) sb.Append($"\n- 실패 {u.Id}: {Hub.Short(JsonExt.ScalarText(r.Result(u)?["errors"]?[0]) ?? "", 200)}");
            if (bad.Count > 0) sb.Append($"\n실패한 단위는 unit_context(unit, what=\"result\")로 오류를 보고, 다시 쓰거나(write_start) manuscript_edit로 고친다.");
            else if (!j.Cancel.IsCancellationRequested) sb.Append("\n다음: 전체를 다 썼으면 verify_run()");
            j.Result = sb.ToString();
        });
    }

    [McpServerTool(Name = "job_status", Title = "작업 진행 보기", ReadOnly = true, OpenWorld = false)]
    [Description("배경 작업(원고 작성·검증·조립)의 진행과 결과를 본다.")]
    public async Task<string> JobStatus([Description(WaitHelp)] int wait_seconds = 0, CancellationToken ct = default)
    {
        if (hub.Current is not { } j) return "이 서버를 켠 뒤로 시작한 작업이 없다.";
        await Hub.Wait(j, wait_seconds, ct);
        return hub.Answer(j, 10);
    }

    [McpServerTool(Name = "job_cancel", Title = "작업 멈추기", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("진행 중인 원고 작성을 멈춘다. 지금 쓰는 단위까지 마치고 멈추며, 끝난 단위의 원고는 남는다. 사용자가 멈추라고 했을 때만 부른다.")]
    public string JobCancel()
    {
        if (hub.Current is not { Running: true } j) return "진행 중인 작업이 없다.";
        if (j.Total == 0) return $"{j.Title}은(는) 중간에 멈출 수 없다. 곧 끝난다.";
        j.Cancel.Cancel();
        return j.Describe(0);
    }

    [McpServerTool(Name = "unit_submit", Title = "단위 원고 제출", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description("네가 직접 쓴 작성 단위 하나를 검사하고, 통과하면 원고로 저장한다. unit_context(what=\"prompt\")의 골격을 글자 그대로 두고 {{LLM}} 자리만 채운 전체 글을 낸다. 오류가 나오면 저장되지 않으니 그 부분만 고쳐 전체를 다시 낸다.")]
    public string UnitSubmit(
        [Description("단위 번호")] string unit,
        [Description("골격을 채운 원고 전체(첫 제목부터 끝까지)")] string text)
    {
        hub.EnsureIdle();
        if (text.Length > 400_000) throw new McpException("원고가 너무 길다(40만 자 초과)");
        string msg = hub.WithRunner(r =>
        {
            hub.NeedOwnManuscript(r);
            var u = QueryTools.One(r, unit);
            if (!u.UsesLlm) throw new McpException($"{u.Id}는 스크립트가 만드는 단위라 제출하지 않는다. write_start(units=\"{u.Id}\")로 만든다.");
            string dir = Path.Combine(r.UnitsDir, u.Id), resp = Path.Combine(dir, "response.md"), res = Path.Combine(dir, "result.json");
            bool wasOk = QueryTools.State(r, u) == "ok";
            string? before = wasOk && File.Exists(res) ? Txt.Read(res) : null, kept = hub.Backup(u.File);
            Txt.Write(resp, text);
            if (r.Accept(u, resp))
            {
                var iss = r.Result(u)?["issues"] as System.Text.Json.Nodes.JsonArray;
                return $"{u.Id} 통과: 50_manuscript/{u.File}에 저장했다.{(iss is { Count: > 0 } ? $" 이슈 {iss.Count}개는 검토 목록에 넣었다." : "")}{(kept != null ? $" 이전 원고: {kept}" : "")}";
            }
            var errs = (r.Result(u)?["errors"] as System.Text.Json.Nodes.JsonArray ?? new()).Select(JsonExt.ScalarText).ToList();
            if (before != null) Txt.Write(res, before);      // 이미 통과한 원고가 있으면 상태를 실패로 바꾸지 않는다
            return $"!{u.Id} 저장하지 않음: 오류 {errs.Count}개\n" + string.Join("\n", errs.Take(12).Select((e, i) => $"{i + 1}. {e}")) + (errs.Count > 12 ? $"\n(이 밖에 {errs.Count - 12}개)" : "") + "\n위 오류만 고쳐 전체 글을 다시 낸다.";
        });
        return msg.StartsWith('!') ? throw new McpException(msg[1..]) : msg;
    }

    // ------------------------------------------------------------------ 원고 고치기

    [McpServerTool(Name = "manuscript_edit", Title = "원고 고치기", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description("원고의 한 부분을 다른 글로 바꾼다. 저장하기 전에 전체 검증을 해서 새 오류가 생기면 저장하지 않는다. 먼저 manuscript_read로 지금 글을 읽고, 바꿀 부분을 줄 번호 표시 없이 글자 그대로 old_text에 적는다.")]
    public string ManuscriptEdit(
        [Description("원고 파일 이름(manuscript_read가 보여 준 것, 예: 4.1.1.1.md)")] string file,
        [Description("지금 있는 글. 파일 안에서 한 번만 나와야 한다")] string old_text,
        [Description("바꿀 글")] string new_text)
    {
        hub.EnsureIdle();
        file = file.Trim();
        string name = hub.Order().FirstOrDefault(f => f.Equals(file, StringComparison.OrdinalIgnoreCase)) ?? throw new McpException($"원고 목록에 없는 파일: {file}. manuscript_read()의 차례에서 파일 이름을 확인한다");
        string path = Path.GetFullPath(Path.Combine(hub.MsDir, name));
        if (!path.StartsWith(Path.GetFullPath(hub.MsDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) throw new McpException($"원고 파일이 없음: {name}");
        old_text = old_text.Replace("\r\n", "\n"); new_text = Txt.Nfc(new_text.Replace("\r\n", "\n"));
        if (old_text.Trim().Length == 0) throw new McpException("old_text가 비어 있음");
        if (old_text == new_text) throw new McpException("old_text와 new_text가 같음");
        string kept, tail = "";
        Workspace ws;
        using (Runner.LockWork(hub.Work))
        {
            string raw = File.ReadAllText(path, Encoding.UTF8); bool crlf = raw.Contains("\r\n");
            string cur = raw.Replace("\r\n", "\n");
            int at = cur.IndexOf(old_text, StringComparison.Ordinal);
            if (at < 0) throw new McpException($"{name}에 old_text와 같은 글이 없음. manuscript_read로 지금 글을 다시 읽고 글자 그대로 적는다");
            if (cur.IndexOf(old_text, at + 1, StringComparison.Ordinal) >= 0) throw new McpException($"{name}에 old_text가 여러 번 나옴. 앞뒤 글을 더 넣어 한 곳만 가리키게 한다");
            string next = cur[..at] + new_text + cur[(at + old_text.Length)..];
            ws = Workspace.Load(hub.Work, null, new());
            var was = Errors(ws, path, cur); var now = Errors(ws, path, next);
            // 줄 번호는 고치면 밀리므로 빼고 견준다
            var left = was.GroupBy(f => (f.Id, f.File, f.Message)).ToDictionary(g => g.Key, g => g.Count());
            var fresh = new List<Finding>();
            foreach (var f in now) { var k = (f.Id, f.File, f.Message); if (left.GetValueOrDefault(k) > 0) left[k]--; else fresh.Add(f); }
            if (fresh.Count > 0)
                throw new McpException($"저장하지 않음: 이렇게 고치면 새 오류 {fresh.Count}개가 생긴다\n" + string.Join("\n", fresh.Take(10).Select(f => $"- [{f.Id}] {f.File}:{f.Line} {f.Message}{(f.Suggest != null ? $" (제안: {f.Suggest})" : "")}{(f.Expected != null ? $" (기대: {f.Expected})" : "")}")));
            kept = hub.Backup(name) ?? "";
            File.WriteAllText(path, crlf ? next.Replace("\n", "\r\n") : next, Txt.U8);
            tail = $"오류 {was.Count} → {now.Count}";
        }
        // 작성 단위 파일이면 단위 상태도 맞춘다(실패로 남아 있으면 다음 작성 때 고친 글이 덮인다)
        if (hub.Load().R != null)
            hub.WithRunner(r =>
            {
                if (r.Plan.FirstOrDefault(x => x.File.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } u && QueryTools.State(r, u) == "failed")
                {
                    var (ok, errs) = r.Recheck(u);
                    tail += ok ? $". 단위 {u.Id}는 이제 완료 상태" : $". 단위 {u.Id}에 아직 오류 {errs.Count}개: {Hub.Short(errs[0], 200)}";
                }
                return 0;
            });
        return $"{name}을(를) 고쳤다({tail}). 이전 원고: {kept}";
    }

    /// <summary>전체 검증의 오류(그림 파일은 조립 때 그리므로 뺀다).</summary>
    static List<Finding> Errors(Workspace ws, string path, string text)
    {
        var v = new Verifier(ws, new VerifyOptions { Work = ws.WorkDir, Overlay = new(StringComparer.OrdinalIgnoreCase) { [path] = text } });
        v.Run();
        return v.F.Where(f => f.Sev == Severity.Error && f.Id != "V-FIG-01").ToList();
    }

    // ------------------------------------------------------------------ 검증·조립

    [McpServerTool(Name = "verify_run", Title = "전체 검증", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("원고 전체를 검증하고 결과를 70_verify에 저장한다. 원고를 고친 뒤나 문서를 조립하기 전에 부른다.")]
    public Task<string> VerifyRun([Description(WaitHelp)] int wait_seconds = 45, CancellationToken ct = default)
    {
        if (hub.Order().Count == 0) throw new McpException("원고가 아직 없음(write_start 또는 unit_submit으로 쓴다)");
        return hub.RunJob("전체 검증", 0, wait_seconds, ct, j =>
        {
            var (code, text) = hub.Sddgen("figs", "--work", hub.Work);
            if (code == 2) throw new McpException("흐름도를 그리지 못함: " + Hub.Short(text, 400));
            Cli.Run(new[] { "verify", "--work", hub.Work, "--quiet" }, j.Log, out _);
            j.Result = new QueryTools(hub).VerifyReport("error", limit: 10) + "\n보고서: 70_verify/report.md";
        });
    }

    [McpServerTool(Name = "build", Title = "문서 조립", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("원고를 템플릿 서식의 문서로 조립해 80_output에 저장하고 파일을 검사한다. 검증 오류를 없앤 뒤에 부른다.")]
    public Task<string> Build(
        [Description("hwpx(한글에서 여는 형식), docx(워드), all(둘 다), hwp(이 PC에 한글이 설치되어 있을 때만: hwpx를 만든 뒤 한글로 .hwp 저장)")] string format = "all",
        [Description(WaitHelp)] int wait_seconds = 45,
        CancellationToken ct = default)
    {
        format = format.Trim().ToLowerInvariant();
        if (format is not ("all" or "hwpx" or "docx" or "hwp")) throw new McpException("format은 all, hwpx, docx, hwp 중 하나");
        if (hub.Order().Count == 0) throw new McpException("원고가 아직 없음(write_start 또는 unit_submit으로 쓴다)");
        return hub.RunJob($"문서 조립({format})", 0, wait_seconds, ct, j =>
        {
            string outDir = Path.Combine(hub.Work, "80_output");
            var (code, text) = hub.Sddgen("build", "--work", hub.Work, "--format", format == "hwp" ? "hwpx" : format);
            j.Log.WriteLine(text);
            if (code == 2) throw new McpException("조립 실패: " + Hub.Short(text, 600));
            var sb = new StringBuilder();
            bool bad = false;
            foreach (var f in new[] { "SDD.hwpx", "SDD.docx" }.Where(f => format == "all" || f.EndsWith(format == "docx" ? "docx" : "hwpx")))
            {
                string p = Path.Combine(outDir, f);
                if (!File.Exists(p)) throw new McpException($"조립했지만 {f}이(가) 없음: {Hub.Short(text, 400)}");
                var (vc, vt) = hub.Sddgen("validate", p);
                bad |= vc != 0;
                sb.Append($"{p} ({new FileInfo(p).Length / 1024:N0} KB) 형식 검사 {(vc == 0 ? "통과" : "문제 있음")}\n  {string.Join("\n  ", vt.Split('\n').TakeLast(vc == 0 ? 2 : 8))}\n");
            }
            var warn = text.Split('\n').Where(l => l.StartsWith("경고")).ToList();
            if (warn.Count > 0) sb.Append($"조립 경고 {warn.Count}개:\n").Append(string.Join("\n", warn.Take(8).Select(w => "- " + Hub.Short(w, 200)))).Append('\n');
            if (format == "hwp")
            {
                var (hc, ht) = hub.HwpSave(Path.Combine(outDir, "SDD.hwpx"));
                string hwp = Path.Combine(outDir, "SDD.hwp");
                sb.Append(hc == 0 && File.Exists(hwp) ? $"{hwp} 저장 완료\n" : $".hwp 저장 실패(hwpx는 만들어짐): {Hub.Short(ht, 400)}\n");
            }
            else if (format != "docx") sb.Append("한글 파일(.hwp)은 한글이 설치된 PC에서 sdd.cmd hwp를 실행하거나, SDD.hwpx를 한글로 열어 다른 이름으로 저장한다.\n");
            if (bad) sb.Append("형식 검사에서 문제가 나온 파일은 제출하기 전에 사람이 열어 확인한다.\n");
            j.Result = sb.ToString().TrimEnd();
        });
    }
}
