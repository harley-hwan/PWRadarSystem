using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SddCheck;

namespace SddRun;

/// <summary>작성 단위별 실행: 골격 → 프롬프트 → LLM → 응답 정리 → 골격 보존 검사 → 단위 검증 → 재작성.</summary>
public sealed class Runner
{
    public readonly Workspace Ws;
    public readonly RunConfig Cfg;
    public readonly List<Unit> Plan;
    readonly Facts fx;
    readonly Library lib;
    readonly Skeleton skel;
    readonly PromptBuilder pb;
    readonly TextWriter o;
    public string UnitsDir => Path.Combine(Ws.WorkDir, "45_units");
    public string MsDir => Path.Combine(Ws.WorkDir, "50_manuscript");
    /// <summary>한 줄 JSON(jsonl)용: 들여쓰기 없이, 한글은 그대로.</summary>
    static readonly System.Text.Json.JsonSerializerOptions Compact = new() { Encoder = Report.Json.Encoder };

    public Runner(string work, string? skills, TextWriter o)
    {
        this.o = o;
        if (!Directory.Exists(work)) throw new ArgumentException($"작업 폴더 없음: {work}");
        Ws = Workspace.Load(work, null, new());
        if (Ws.Spec == null) throw new ArgumentException("10_template/template_spec.json이 없음(sddrun init이 기본 템플릿 사양을 복사한다)");
        Cfg = RunConfig.Load(Ws, skills);
        fx = new Facts(Ws);
        lib = Library.Load(Cfg);
        var guide = Guidance.Load(Cfg.Skill("skills", "sdd-section-writer", "references", "chapter-guide-dapa-sdd.md"));
        var roots = Planner.Build(Ws.Spec, fx.D);
        Plan = Planner.Plan(roots, fx, Cfg, guide);
        skel = new Skeleton(fx, Plan);
        pb = new PromptBuilder(fx, Cfg, lib, guide);
    }

    public string Skeleton(Unit u) => skel.Build(u);
    public Facts Facts => fx;
    /// <summary>단위 하나가 끝날 때마다 부른다(단위, 통과 여부). 진행률 표시용(sddmcp).</summary>
    public Action<Unit, bool>? OnUnit;

    /// <summary>LLM에 보낼 시스템·사용자 프롬프트(파일로 저장하지 않음).</summary>
    public (string System, string User, bool Truncated) PromptFor(Unit u)
    {
        var (user, _, cut) = pb.Build(u, Skeleton(u));
        return (pb.System, user, cut);
    }

    /// <summary>
    /// 원고 쓰기 잠금. 명령 창의 sddrun과 MCP 서버(sddmcp)가 같은 작업 폴더의 원고·order.txt·issues.jsonl을 동시에 고치지 못하게 한다.
    /// 프로세스가 갑자기 끝나도 운영체제가 파일을 닫으면서 풀린다.
    /// </summary>
    public static IDisposable LockWork(string work)
    {
        string p = Path.Combine(work, "45_units", ".write.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        try { return new FileStream(p, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { throw new InvalidOperationException("다른 프로세스(sddrun 또는 MCP 서버)가 이 작업 폴더의 원고를 쓰는 중이다. 끝난 뒤 다시 실행한다"); }
    }

    // ------------------------------------------------------------------ 계획·상태

    public void SavePlan()
    {
        var arr = new JsonArray();
        foreach (var u in Plan)
            arr.Add(new JsonObject
            {
                ["id"] = u.Id, ["kind"] = u.Kind, ["llm"] = u.UsesLlm, ["scope"] = u.ScopeArg, ["file"] = u.File,
                ["part"] = u.Part, ["parts"] = u.Parts, ["functions"] = new JsonArray(u.Funcs.Select(f => (JsonNode)JsonValue.Create(f)!).ToArray()),
            });
        Txt.Write(Path.Combine(UnitsDir, "units.json"), arr.ToJsonString(Report.Json));
    }

    public JsonObject? Result(Unit u)
    {
        string p = Path.Combine(UnitsDir, u.Id, "result.json");
        return File.Exists(p) ? JsonNode.Parse(Txt.Read(p)) as JsonObject : null;
    }

    public void PrintStatus()
    {
        int ok = 0, fail = 0, todo = 0;
        o.WriteLine($"{"단위",-22} {"종류",-15} {"상태",-8} {"시도",4}  비고");
        foreach (var u in Plan)
        {
            var r = Result(u);
            string st = r?.Str("status") ?? "대기";
            if (st == "ok") ok++; else if (st == "failed") fail++; else todo++;
            string note = r?["errors"] is JsonArray e && e.Count > 0 ? JsonExt.ScalarText(e[0]) ?? "" : "";
            if (note.Length > 60) note = note.Substring(0, 60) + "…";
            o.WriteLine($"{u.Id,-22} {u.Kind,-15} {st,-8} {(r != null ? (int)(JsonExt.Num(r["attempts"]) ?? 0) : 0),4}  {note}");
        }
        o.WriteLine($"합계 {Plan.Count}: 완료 {ok}, 실패 {fail}, 대기 {todo}   (LLM 단위 {Plan.Count(u => u.UsesLlm)}개)");
    }

    // ------------------------------------------------------------------ 프롬프트 내보내기(수동 모드·점검용)

    public void ExportPrompt(Unit u)
    {
        string dir = Path.Combine(UnitsDir, u.Id);
        string sk = Skeleton(u);
        Txt.Write(Path.Combine(dir, "skeleton.md"), sk);
        if (!u.UsesLlm) { o.WriteLine($"{u.Id}: 스크립트 단위(LLM 불필요) → {dir}"); return; }
        var (user, _, cut) = pb.Build(u, sk);
        Txt.Write(Path.Combine(dir, "prompt.system.txt"), pb.System);
        Txt.Write(Path.Combine(dir, "prompt.user.txt"), user);
        Txt.Write(Path.Combine(dir, "prompt.txt"), "### 시스템 프롬프트(채팅 도구의 System 칸에 넣는다)\n\n" + pb.System + "\n\n### 사용자 프롬프트(메시지로 보낸다)\n\n" + user);
        o.WriteLine($"{u.Id}: 약 {Cfg.EstTokens(pb.System + user)} 토큰{(cut ? "(입력 일부 생략)" : "")} → {Path.Combine(dir, "prompt.txt")}");
    }

    // ------------------------------------------------------------------ 작성

    public sealed class Check
    {
        public string Clean = "";
        public List<string> Errors = new();      // 재작성 요청에 붙일 오류 문장
        public List<string> Ids = new();         // 오류 검사 ID(같은 오류 반복 판단)
        public bool Truncated;
    }

    // 동시 작성(writer.parallel > 1)일 때: LLM 호출만 겹치고, 검증·원고 저장·issues.jsonl·order.txt 갱신은 io 잠금 안에서 하나씩 한다.
    readonly object io = new(), say = new();
    bool par;

    /// <summary>한 단위의 출력 줄을 한 번에 쓴다(동시 작성 때 줄이 섞이지 않게).</summary>
    void Say(params string[] lines) { lock (say) foreach (var l in lines) o.WriteLine(l); }

    /// <param name="ct">중단 요청. 진행 중인 단위는 끝까지 쓰고, 새 단위는 시작하지 않는다(끝난 단위의 원고는 남는다).</param>
    public int Write(IEnumerable<Unit> units, bool redo, bool dryRun, int? parallel = null, CancellationToken ct = default)
    {
        using var hold = dryRun ? null : LockWork(Ws.WorkDir);
        var llm = new LlmClient(Cfg);
        int failed = 0;
        var todo = new List<Unit>();
        foreach (var u in units)
        {
            if (!redo && Result(u)?.Str("status") == "ok" && File.Exists(Path.Combine(MsDir, u.File))) { o.WriteLine($"{u.Id}: 완료됨(건너뜀, 다시 쓰려면 --redo)"); continue; }
            if (dryRun) { ExportPrompt(u); continue; }
            todo.Add(u);
        }
        int n = Math.Clamp(parallel ?? Cfg.Parallel, 1, 32);
        par = n > 1 && todo.Count(u => u.UsesLlm) > 1;
        if (!par)
        {
            foreach (var u in todo)
            {
                if (ct.IsCancellationRequested) { o.WriteLine("중단 요청: 남은 단위를 쓰지 않고 멈춘다"); return 1; }
                bool ok = u.UsesLlm ? WriteLlm(u, llm) : WriteScript(u);
                if (!ok) failed++;
                UpdateOrder();
                OnUnit?.Invoke(u, ok);
            }
            return failed > 0 ? 1 : 0;
        }
        o.WriteLine($"동시 작성: 단위 {todo.Count}개를 최대 {n}개씩 LLM에 보낸다(writer.parallel). 끝난 순서대로 표시된다.");
        // 스크립트 단위는 LLM을 쓰지 않으므로 먼저 차례로 처리한다
        foreach (var u in todo.Where(u => !u.UsesLlm)) { bool ok = WriteScript(u); if (!ok) failed++; lock (io) UpdateOrder(); OnUnit?.Invoke(u, ok); }
        var t0 = DateTime.Now;
        try
        {
            Parallel.ForEach(todo.Where(u => u.UsesLlm), new ParallelOptions { MaxDegreeOfParallelism = n, CancellationToken = ct }, u =>
            {
                bool ok = WriteLlm(u, llm);
                if (!ok) Interlocked.Increment(ref failed);
                lock (io) UpdateOrder();
                OnUnit?.Invoke(u, ok);
            });
        }
        catch (OperationCanceledException) { o.WriteLine("중단 요청: 남은 단위를 쓰지 않고 멈춘다"); return 1; }
        catch (AggregateException ae) { throw ae.InnerExceptions[0]; }
        o.WriteLine($"동시 작성 끝: {(DateTime.Now - t0).TotalSeconds:F0}초");
        return failed > 0 ? 1 : 0;
    }

    bool WriteScript(Unit u)
    {
        Check c;
        lock (io)
        {
            string text = Skeleton(u) + "\n@@ISSUES\n@@END\n";
            c = Evaluate(u, text, text, "stop"); Finish(u, c, 0, c.Errors.Count == 0);
        }
        Say($"{u.Id}: 스크립트 생성 {(c.Errors.Count == 0 ? "통과" : "오류 " + c.Errors.Count)}");
        return c.Errors.Count == 0;
    }

    bool WriteLlm(Unit u, LlmClient llm)
    {
        string dir = Path.Combine(UnitsDir, u.Id);
        string sk, user; Dictionary<string, string> vars; bool cut;
        lock (io) { sk = Skeleton(u); (user, vars, cut) = pb.Build(u, sk); }   // 골격 생성기는 내부 버퍼를 공유한다
        Txt.Write(Path.Combine(dir, "skeleton.md"), sk);
        Check? last = null; List<string>? prevIds = null;
        int maxAttempts = Cfg.Retries + 1;
        for (int a = 1; a <= maxAttempts; a++)
        {
            string prompt;
            if (a == 1) prompt = user;
            else lock (io) prompt = pb.Repair(u, vars, last!.Clean, FormatErrors(last), prevIds != null && last.Ids.Intersect(prevIds).Any());
            double temp = a == 1 ? Cfg.Temperature : Cfg.RetryTemperature;
            Txt.Write(Path.Combine(dir, $"attempt{a}.prompt.txt"), prompt);
            string head = $"{u.Id}: {a}회차 요청(약 {Cfg.EstTokens(pb.System + prompt)} 토큰{(a == 1 && cut ? ", 입력 일부 생략" : "")})";
            if (par) Say(head); else o.Write(head + " … ");
            string who = par ? $"{u.Id}: {a}회차 " : "";
            LlmResult r;
            try { r = llm.Chat(pb.System, prompt, temp, sk); }
            catch (IOException e)
            {
                Say(who + "실패", "  " + e.Message);
                lock (io) Finish(u, new Check { Errors = { e.Message } }, a, false);
                return false;
            }
            Txt.Write(Path.Combine(dir, $"attempt{a}.response.txt"), r.Text);
            prevIds = last?.Ids;
            lock (io) last = Evaluate(u, sk, r.Text, r.Finish);
            var lines = new List<string> { who + (last.Errors.Count == 0 ? $"통과 ({r.Seconds:F0}초, 출력 {r.CompletionTokens} 토큰)" : $"오류 {last.Errors.Count} ({r.Seconds:F0}초)") };
            lines.AddRange(last.Errors.Take(5).Select(e => "    " + e));
            if (last.Errors.Count == 0) { Say(lines.ToArray()); lock (io) Finish(u, last, a, true); return true; }
            if (last.Truncated)
            {
                lines.Add("    출력이 잘렸다: writer.functions_per_call 또는 llm.max_output_tokens를 조정한 뒤 다시 실행(이어 쓰기는 하지 않는다)");
                Say(lines.ToArray());
                lock (io) Finish(u, last, a, false); return false;
            }
            Say(lines.ToArray());
        }
        lock (io) Finish(u, last!, maxAttempts, false);
        return false;
    }

    /// <summary>수동 모드: 사람이 채팅 도구에서 받은 응답을 검사한다. 실패하면 재작성 프롬프트를 만든다.</summary>
    public bool Accept(Unit u, string responsePath)
    {
        using var hold = LockWork(Ws.WorkDir);
        string dir = Path.Combine(UnitsDir, u.Id);
        string sk = Skeleton(u);
        var c = Evaluate(u, sk, Txt.Read(responsePath), "stop");
        int attempts = (int)(JsonExt.Num(Result(u)?["attempts"]) ?? 0) + 1;
        if (c.Errors.Count == 0) { Finish(u, c, attempts, true); o.WriteLine($"{u.Id}: 통과 → {Path.Combine(MsDir, u.File)}"); UpdateOrder(); return true; }
        var (_, vars, _) = pb.Build(u, sk);
        string repair = pb.Repair(u, vars, c.Clean, FormatErrors(c), false);
        Txt.Write(Path.Combine(dir, "repair.prompt.txt"), "### 시스템 프롬프트\n\n" + pb.System + "\n\n### 사용자 프롬프트\n\n" + repair);
        Finish(u, c, attempts, false, saveManuscript: false);
        o.WriteLine($"{u.Id}: 오류 {c.Errors.Count}");
        foreach (var e in c.Errors.Take(10)) o.WriteLine("    " + e);
        o.WriteLine($"  재작성 프롬프트: {Path.Combine(dir, "repair.prompt.txt")} (채팅 도구에 보내고 응답을 다시 response.md로 저장)");
        return false;
    }

    /// <summary>
    /// 원고 파일을 직접 고친 뒤 단위 검사를 다시 한다. 실패로 남아 있던 단위가 통과하면 완료로 바꾼다
    /// (바꾸지 않으면 다음 write가 고친 원고를 덮어쓴다). 통과 여부와 남은 오류를 돌려준다.
    /// </summary>
    public (bool Ok, List<string> Errors) Recheck(Unit u)
    {
        using var hold = LockWork(Ws.WorkDir);
        string text = Txt.Read(Path.Combine(MsDir, u.File));
        var c = Evaluate(u, Skeleton(u), text + "\n@@ISSUES\n@@END\n", "stop");
        if (c.Errors.Count > 0) return (false, c.Errors);
        var r = Result(u);
        if (r?.Str("status") == "ok") return (true, c.Errors);
        var issues = (r?["issues"] as JsonArray ?? new()).Select(JsonExt.ScalarText).Where(s => s != null && !s.StartsWith("[재시도초과]")).Select(s => s!).ToList();
        SaveIssues(u, issues.Select(s => { var m = Regex.Match(s, @"^\[([^\]]+)\]\s*(.*)$"); return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : ("기타", s); }).ToList());
        Txt.Write(Path.Combine(UnitsDir, u.Id, "result.json"), new JsonObject
        {
            ["status"] = "ok", ["attempts"] = (int)(JsonExt.Num(r?["attempts"]) ?? 0), ["at"] = DateTime.Now.ToString("s"), ["edited"] = true,
            ["errors"] = new JsonArray(), ["issues"] = new JsonArray(issues.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()),
        }.ToJsonString(Report.Json));
        return (true, c.Errors);
    }

    // ------------------------------------------------------------------ 검사

    public Check Evaluate(Unit u, string skeleton, string response, string finish)
    {
        var c = new Check();
        string first = PromptBuilder.FirstHeading(skeleton);
        c.Clean = CleanResponse(response, first, finish, c);
        if (c.Truncated) { c.Errors.Add("출력이 잘림(finish_reason=length 또는 @@END 없음)"); c.Ids.Add("TRUNC"); return c; }
        foreach (var e in Preserve(skeleton, ref c.Clean)) { c.Errors.Add(e); c.Ids.Add("SKEL"); }
        string cand = Path.Combine(UnitsDir, u.Id, "candidate.md");
        Txt.Write(cand, c.Clean);
        var args = new List<string> { "verify", "--work", Ws.WorkDir, "--unit", cand };
        if (u.Scope.Count > 0) { args.Add("--scope"); args.Add(u.ScopeArg); }
        Cli.Run(args.ToArray(), TextWriter.Null, out var findings);
        foreach (var f in findings.Where(f => f.Sev == Severity.Error && f.Waived == null && f.Id != "V-FIG-01"))
        {
            string hint = lib.FixHint(f.Id, f.Message) is string h ? $"\n   → 바르게: {h}" : "";
            c.Errors.Add($"{f.Id} 줄 {f.Line}: {f.Message}" + (f.Suggest != null ? $" (제안: {f.Suggest})" : "") + (f.Expected != null ? $" (기대: {f.Expected})" : "") + hint);
            c.Ids.Add(f.Id);
        }
        return c;
    }

    static string FormatErrors(Check c) =>
        string.Join("\n", c.Errors.Take(10).Select((e, i) => $"{i + 1} {e}")) + (c.Errors.Count > 10 ? $"\n(이 밖에 {c.Errors.Count - 10}개: 위 오류를 고친 뒤 다시 알린다)" : "");

    /// <summary>사고 과정·잡담·코드 펜스 제거, 줄바꿈·유니코드 정규화, @@ISSUES 블록 마무리(local-llm-operation.md 4절).</summary>
    public static string CleanResponse(string r, string firstHeading, string finish, Check c)
    {
        string s = r.Replace("\r\n", "\n").Replace("\t", "    ");
        s = Regex.Replace(s, @"<(think|thinking|reasoning)>.*?</\1>\s*", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"^.*?</(think|thinking|reasoning)>\s*", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var lines = s.Split('\n').ToList();
        // 응답 전체를 감싼 펜스
        int fs = lines.FindIndex(l => l.Trim().Length > 0);
        if (fs >= 0 && Regex.IsMatch(lines[fs].Trim(), @"^```(markdown|md|text)?$"))
        {
            lines.RemoveAt(fs);
            int fe = lines.FindLastIndex(l => l.Trim() == "```");
            if (fe >= 0) lines.RemoveAt(fe);
        }
        // 첫 제목 앞의 잡담
        int h = lines.FindIndex(l => l.TrimEnd() == firstHeading.TrimEnd());
        if (h < 0) h = lines.FindIndex(l => l.StartsWith('#'));
        if (h > 0) lines.RemoveRange(0, h);
        s = Txt.Nfc(string.Join("\n", lines).Trim());
        int end = s.IndexOf("@@END", StringComparison.Ordinal);
        if (end >= 0) s = s.Substring(0, end).TrimEnd();
        else if (finish == "length") c.Truncated = true;
        if (!s.Contains("@@ISSUES")) s += "\n\n@@ISSUES";
        return s.TrimEnd() + "\n@@END\n";
    }

    /// <summary>골격 보존 검사(prompts/README.md 1.3): {{LLM}}이 없는 줄은 같은 순서로 글자 그대로, 칸 안에 {{LLM}}이 있는 줄은 그 앞부분이 같아야 한다.</summary>
    /// 공백만 다른 줄(표 칸 둘레 공백, 연속 공백)은 같은 줄로 보고 골격의 글자로 되돌린다(재작성 낭비를 줄인다).
    public static List<string> Preserve(string skeleton, ref string response)
    {
        static string Norm(string s) => Regex.Replace(Regex.Replace(s.Trim(), @"\s+", " "), @"\s*\|\s*", "|");
        var errs = new List<string>();
        var resp = response.Split('\n').Select(l => l.TrimEnd()).ToList();
        int p = 0, n = 0;
        foreach (var raw in skeleton.Split('\n'))
        {
            n++;
            string l = raw.TrimEnd();
            if (l.Trim().Length == 0) continue;
            int k = l.IndexOf("{{LLM", StringComparison.Ordinal);
            string want = k < 0 ? l : l.Substring(0, k).TrimEnd();
            if (want.Trim().Length == 0) continue;                         // 줄 전체가 자리표시
            string nw = Norm(want);
            int found = -1;
            for (int i = p; i < resp.Count; i++)
                if (k < 0 ? (resp[i] == want || Norm(resp[i]) == nw) : (resp[i].StartsWith(want, StringComparison.Ordinal) || Norm(resp[i]).StartsWith(nw, StringComparison.Ordinal)))
                { found = i; break; }
            if (found < 0)
            {
                errs.Add($"골격 {n}번째 줄이 없거나 바뀜: `{(l.Length > 90 ? l.Substring(0, 90) + "…" : l)}` — 골격의 이 줄을 글자 그대로 두고 {{{{LLM}}}} 자리만 채운다");
                if (errs.Count >= 8) break;
                continue;
            }
            if (k < 0) resp[found] = want;                                  // 공백 차이 복원
            p = found + 1;
        }
        foreach (var l in resp)
            if (l.Contains("{{LLM", StringComparison.Ordinal)) { errs.Add($"채우지 않은 자리: `{l.Trim()}`"); break; }
        response = string.Join("\n", resp);
        return errs;
    }

    // ------------------------------------------------------------------ 저장

    void Finish(Unit u, Check c, int attempts, bool ok, bool saveManuscript = true)
    {
        string dir = Path.Combine(UnitsDir, u.Id);
        var issues = new List<(string Kind, string Text)>();
        string body = c.Clean;
        int iss = body.IndexOf("@@ISSUES", StringComparison.Ordinal);
        if (iss >= 0)
        {
            foreach (var line in body.Substring(iss).Split('\n').Skip(1))
            {
                string t = line.Trim();
                if (t == "@@END" || t.Length == 0) continue;
                t = t.TrimStart('-', ' ');
                var m = Regex.Match(t, @"^\[([^\]]+)\]\s*(.*)$");
                issues.Add(m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : ("기타", t));
            }
            body = body.Substring(0, iss).TrimEnd() + "\n";
        }
        if (saveManuscript && body.Trim().Length > 0) Txt.Write(Path.Combine(MsDir, u.File), body);
        if (!ok && saveManuscript && c.Errors.Count > 0)
            issues.Add(("재시도초과", $"{u.Id}: 검증 오류 {c.Errors.Count}개가 남음 — {c.Errors[0]}"));
        if (saveManuscript) SaveIssues(u, issues);
        Txt.Write(Path.Combine(dir, "result.json"), new JsonObject
        {
            ["status"] = ok ? "ok" : "failed", ["attempts"] = attempts, ["at"] = DateTime.Now.ToString("s"),
            ["errors"] = new JsonArray(c.Errors.Select(e => (JsonNode)JsonValue.Create(e)!).ToArray()),
            ["issues"] = new JsonArray(issues.Select(i => (JsonNode)JsonValue.Create($"[{i.Kind}] {i.Text}")!).ToArray()),
        }.ToJsonString(Report.Json));
    }

    void SaveIssues(Unit u, List<(string Kind, string Text)> issues)
    {
        string p = Path.Combine(MsDir, "issues.jsonl");
        var keep = File.Exists(p) ? File.ReadAllLines(p, Encoding.UTF8).Where(l => l.Trim().Length > 0 && (JsonNode.Parse(l) as JsonObject).Str("unit") != u.Id).ToList() : new();
        foreach (var (k, t) in issues)
            keep.Add(new JsonObject { ["unit"] = u.Id, ["file"] = u.File, ["kind"] = k, ["text"] = t, ["status"] = "open" }.ToJsonString(Compact));
        // 작성 단위 순서로 정렬(동시 작성으로 끝나는 순서가 달라도 같은 파일이 되게). 같은 단위 안의 순서는 그대로 둔다
        var rank = Plan.Select((x, i) => (x.Id, i)).ToDictionary(x => x.Id, x => x.i);
        keep = keep.Select((l, i) => (l, i)).OrderBy(x => rank.GetValueOrDefault((JsonNode.Parse(x.l) as JsonObject).Str("unit") ?? "", int.MaxValue)).ThenBy(x => x.i).Select(x => x.l).ToList();
        Txt.Write(p, string.Join("\n", keep) + (keep.Count > 0 ? "\n" : ""));
    }

    public void UpdateOrder()
    {
        var files = Plan.Select(u => u.File).Where(f => File.Exists(Path.Combine(MsDir, f))).ToList();
        Txt.Write(Path.Combine(MsDir, "order.txt"), "# sddrun이 작성 단위 순서대로 만든 목록(조립 순서)\n" + string.Join("\n", files) + "\n");
    }
}
