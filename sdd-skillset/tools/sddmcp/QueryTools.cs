using System.ComponentModel;
using System.Text;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using SddCheck;
using SddRun;

namespace SddMcp;

/// <summary>조회 도구: 아무것도 고치지 않는다. 결과는 로컬 모델이 읽기 쉬운 짧은 글이며, 길면 offset으로 나눠 본다.</summary>
[McpServerToolType]
public sealed class QueryTools(Hub hub)
{
    const string OffsetHelp = "이어 볼 위치(앞 결과 끝에 나온 offset 값). 처음은 0";

    [McpServerTool(Name = "sdd_status", Title = "진행 상태", ReadOnly = true, OpenWorld = false)]
    [Description("SDD 작업의 전체 상태(작성 단위 진행, 검증 결과, 조립 결과물)와 다음에 할 일을 본다. 대화를 시작할 때 먼저 부른다.")]
    public string Status()
    {
        var c = hub.Load();
        var sb = new StringBuilder();
        sb.Append($"시스템: {c.Ws.Project["project"].Str("system_name") ?? "(이름 없음)"}\n작업 폴더: {hub.Work}\n");
        var next = new List<string>();
        var files = hub.Order();
        DateTime? edited = files.Select(f => Path.Combine(hub.MsDir, f)).Where(File.Exists).Select(f => (DateTime?)File.GetLastWriteTime(f)).Max();
        bool own = true;
        if (c.R is not { } r) { sb.Append($"작성 단위: 만들 수 없음 — {c.RunnerError}\n"); next.Add("(사람) 위 문제를 먼저 해결한다"); own = false; }
        else
        {
            sb.Append($"LLM 서버: {r.Cfg.Endpoint}, 모델 {(r.Cfg.Model.Length > 0 ? r.Cfg.Model : "(비어 있음)")}\n");
            var foreign = hub.ForeignFiles(r);
            if (foreign.Count > 0) { own = false; sb.Append($"원고: 사람이 나눈 파일 {files.Count}개(작성 단위별 파일이 아님). 고칠 때는 manuscript_edit를 쓴다\n"); }
            else
            {
                var st = r.Plan.Select(u => (u, s: State(r, u))).ToList();
                var bad = st.Where(x => x.s == "failed").Select(x => x.u.Id).ToList();
                int todo = st.Count(x => x.s == "todo");
                sb.Append($"작성 단위 {st.Count}개: 완료 {st.Count(x => x.s == "ok")}, 실패 {bad.Count}, 대기 {todo}\n");
                if (bad.Count > 0) { sb.Append($"  실패한 단위: {string.Join(", ", bad.Take(10))}{(bad.Count > 10 ? " …" : "")}\n"); next.Add($"실패한 단위의 오류 보기: unit_context(unit=\"{bad[0]}\", what=\"result\")"); }
                if (todo > 0) next.Add($"남은 단위 쓰기: write_start(all_pending=true)" + (r.Cfg.Model.Length == 0 && !r.Cfg.Endpoint.StartsWith("mock") ? " — 먼저 사람이 project.yaml의 llm.model을 채운다" : ""));
            }
        }
        var rep = Report();
        if (rep == null) { sb.Append("검증: 아직 하지 않음\n"); if (files.Count > 0) next.Add("전체 검증: verify_run()"); }
        else
        {
            var s = rep.Value.Json["summary"];
            int err = Int(s, "errors");
            bool old = edited != null && edited > rep.Value.At;
            sb.Append($"검증({rep.Value.At:yyyy-MM-dd HH:mm}{(old ? ", 이후 원고가 바뀜" : "")}): 오류 {err}, 경고 {Int(s, "warnings")}, 추후결정 {Int(s, "tbd")}, 미처리 이슈 {Int(s, "issues_open")}\n");
            if (old) next.Add("원고가 바뀌었으니 다시 검증: verify_run()");
            else if (err > 0) next.Add("오류 보기: verify_report(severity=\"error\")");
        }
        string outDir = Path.Combine(hub.Work, "80_output");
        var outs = Directory.Exists(outDir) ? Directory.GetFiles(outDir).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".hwpx" or ".hwp" or ".docx" or ".pdf").Select(f => new FileInfo(f)).ToList() : new();
        sb.Append(outs.Count == 0 ? "결과 문서: 없음\n" : $"결과 문서: {string.Join(", ", outs.Select(f => $"{f.Name}({f.LastWriteTime:MM-dd HH:mm})"))}\n");
        if (own && next.Count == 0 && files.Count > 0)
        {
            var hx = outs.FirstOrDefault(f => f.Name == "SDD.hwpx");
            next.Add(hx == null || edited > hx.LastWriteTime ? "문서 조립: build()" : "(사람) 한글이 설치된 PC에서 sdd.cmd hwp로 .hwp 저장, 최종 점검(G4)");
        }
        if (hub.Current != null) sb.Append(hub.Current.Describe(0)).Append('\n');
        if (hub.Opt.ReadOnly) sb.Append("이 서버는 읽기 전용으로 켜졌다(작성·검증 실행·조립 도구 없음)\n");
        if (next.Count > 0) sb.Append("다음 할 일:\n").Append(string.Join("\n", next.Select(n => "- " + n)));
        return sb.ToString().TrimEnd();
    }

    internal static string State(Runner r, Unit u) => r.Result(u)?.Str("status") switch { "ok" when File.Exists(Path.Combine(r.MsDir, u.File)) => "ok", "failed" => "failed", _ => "todo" };
    static int Int(JsonNode? n, string k) => (int)(JsonExt.Num((n as JsonObject)?[k]) ?? 0);

    (JsonObject Json, DateTime At)? Report()
    {
        string p = Path.Combine(hub.Work, "70_verify", "report.json");
        return File.Exists(p) && JsonNode.Parse(File.ReadAllText(p, Encoding.UTF8)) is JsonObject o ? (o, File.GetLastWriteTime(p)) : null;
    }

    [McpServerTool(Name = "unit_list", Title = "작성 단위 목록", ReadOnly = true, OpenWorld = false)]
    [Description("작성 단위(LLM이 한 번에 쓰는 절 묶음)의 번호·종류·상태를 본다. 다른 도구에 넘길 단위 번호를 찾을 때 쓴다.")]
    public string UnitList(
        [Description("상태로 거르기: all, ok(완료), failed(실패), todo(대기)")] string status = "all",
        [Description("이 번호로 시작하는 단위만(예: 4.1.3). 비우면 전체")] string prefix = "",
        [Description(OffsetHelp)] int offset = 0)
    {
        status = status.Trim().ToLowerInvariant();
        if (status is not ("all" or "ok" or "failed" or "todo")) throw new McpException("status는 all, ok, failed, todo 중 하나");
        return hub.WithRunner(r =>
        {
            var rows = r.Plan.Where(u => u.Id.StartsWith(prefix.Trim(), StringComparison.OrdinalIgnoreCase)).Select(u => (u, s: State(r, u))).Where(x => status == "all" || x.s == status).ToList();
            if (rows.Count == 0) return "맞는 단위 없음";
            var sb = new StringBuilder($"단위 {rows.Count}개(번호 | 상태 | 종류 | 제목)\n");
            foreach (var (u, s) in rows)
                sb.Append($"{u.Id} | {(s == "ok" ? "완료" : s == "failed" ? "실패" : "대기")} | {(u.UsesLlm ? u.Kind : "스크립트")} | {u.Root.E.TitlePattern}{(u.Parts > 1 ? $" ({u.Part}/{u.Parts})" : "")}\n");
            return hub.Page(sb.ToString().TrimEnd(), offset);
        });
    }

    [McpServerTool(Name = "unit_context", Title = "단위 작성 자료", ReadOnly = true, OpenWorld = false)]
    [Description("작성 단위 하나를 쓰는 데 필요한 자료를 본다. what=prompt는 작성 규칙·근거·골격이 모두 든 요청문, skeleton은 채울 골격만, result는 마지막 작성 결과와 오류. 직접 쓸 때는 prompt를 끝까지 읽고 골격의 {{LLM}} 자리만 채워 unit_submit으로 낸다.")]
    public string UnitContext(
        [Description("단위 번호(예: 4.1.1.1). unit_list로 찾는다")] string unit,
        [Description("prompt, skeleton, result 중 하나")] string what = "prompt",
        [Description(OffsetHelp)] int offset = 0)
    {
        string text = hub.WithRunner(r =>
        {
            var u = One(r, unit);
            switch (what.Trim().ToLowerInvariant())
            {
                case "skeleton": return r.Skeleton(u);
                case "result":
                    var res = r.Result(u);
                    if (res == null) return $"{u.Id}: 아직 쓰지 않음";
                    var sb = new StringBuilder($"{u.Id}: {(res.Str("status") == "ok" ? "완료" : "실패")}, 시도 {res.Str("attempts")}회, {res.Str("at")}\n");
                    if (File.Exists(Path.Combine(r.MsDir, u.File))) sb.Append($"원고: 50_manuscript/{u.File}\n");
                    foreach (var (k, t) in new[] { ("errors", "오류"), ("issues", "이슈") })
                        if (res[k] is JsonArray a && a.Count > 0) sb.Append($"{t} {a.Count}개:\n").Append(string.Join("\n", a.Select(x => "- " + JsonExt.ScalarText(x)))).Append('\n');
                    return sb.ToString().TrimEnd();
                case "prompt":
                    if (!u.UsesLlm) return $"{u.Id}는 스크립트가 만드는 단위라 쓸 내용이 없다. write_start(units=\"{u.Id}\")로 만든다.";
                    var p = r.PromptFor(u);
                    return "### 작성 규칙\n\n" + p.System + "\n\n### 작성 요청\n\n" + p.User;
                default: throw new McpException("what은 prompt, skeleton, result 중 하나");
            }
        });
        return hub.Page(text, offset);
    }

    internal static Unit One(Runner r, string id)
    {
        id = id.Trim();
        var u = r.Plan.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (u != null) return u;
        var near = r.Plan.Where(x => x.Id.StartsWith(id, StringComparison.OrdinalIgnoreCase)).Take(8).Select(x => x.Id).ToList();
        throw new McpException($"작성 단위 '{id}' 없음. " + (near.Count > 0 ? $"비슷한 단위: {string.Join(", ", near)}" : "unit_list로 번호를 확인한다"));
    }

    [McpServerTool(Name = "design_get", Title = "설계 지도", ReadOnly = true, OpenWorld = false)]
    [Description("설계 지도(CSCI·CSC·CSU 구조, 인터페이스, 요구사항, 시험)를 본다. id를 비우면 전체 구조, 주면 그 항목의 상세.")]
    public string DesignGet(
        [Description("구성요소(C41), 설계 식별자, 인터페이스·요구사항·시험 식별자 또는 함수 이름. 비우면 전체 구조")] string id = "",
        [Description(OffsetHelp)] int offset = 0)
    {
        var c = hub.Load();
        var d = c.Ws.Design ?? throw new McpException("40_design/design_map.yaml이 없음(사람이 sdd.cmd design-draft로 초안을 만들고 확정한다)");
        id = id.Trim().TrimEnd('(', ')');
        var sb = new StringBuilder();
        if (id.Length == 0)
        {
            foreach (var ci in d.Cscis)
            {
                sb.Append($"CSCI {ci.Id} {ci.Name}\n");
                foreach (var cs in ci.Cscs)
                {
                    sb.Append($"  CSC {cs.Id} {cs.Name}\n");
                    foreach (var u in cs.Csus) sb.Append($"    CSU {u.Id} {u.Name} [{u.DesignId}] 함수 {u.Functions.Count}개\n");
                }
            }
            foreach (var g in d.Ieirs.GroupBy(x => x.Kind))
                sb.Append($"{(g.Key == "external" ? "외부" : g.Key == "internal" ? "내부" : "사용자")} 인터페이스: {string.Join(", ", g.Select(x => $"{x.Id} {x.Name}"))}\n");
            return hub.Page(sb.ToString().TrimEnd(), offset);
        }
        Csu? csu = d.CsuById.GetValueOrDefault(id) ?? d.Csus.FirstOrDefault(x => x.DesignId.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (csu == null && d.FuncOwner.TryGetValue(id, out var own)) { csu = own; sb.Append($"{id}() 함수는 아래 CSU에 속한다.\n"); }
        if (csu != null)
        {
            sb.Append($"CSU {csu.Id} {csu.Name}\n설계 식별자: {csu.DesignId}\n소속: {csu.Csc.Id} {csu.Csc.Name} / {csu.Csc.Csci.Name}\n");
            if (c.R != null) { var us = c.R.Plan.Where(u => u.Root.E.Csu == csu || u.Root.E.Csu?.Id == csu.Id).Select(u => u.Id).ToList(); if (us.Count > 0) sb.Append($"작성 단위: {string.Join(", ", us)}\n"); }
            sb.Append(Yaml(csu.Json, 0, "id", "name", "design_id"));
            var df = c.Ws.Defects.Where(x => x.Csu == csu.Id).ToList();
            if (df.Count > 0) sb.Append("확인된 결함(문서에 적어도 되는 것):\n").Append(string.Join("\n", df.Select(x => $"- {x.Id} {x.Title}"))).Append('\n');
            return hub.Page(sb.ToString().TrimEnd(), offset);
        }
        if (d.Cscs.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || (x.Abbr.Length > 0 && x.Abbr.Equals(id, StringComparison.OrdinalIgnoreCase))) is { } csc)
        {
            sb.Append($"CSC {csc.Id} {csc.Name} (CSCI {csc.Csci.Name})\n").Append(Yaml(csc.Json, 0, "id", "name", "csu"));
            foreach (var u in csc.Csus) sb.Append($"- CSU {u.Id} {u.Name} [{u.DesignId}] 파일 {string.Join(", ", u.Files)}\n");
            return hub.Page(sb.ToString().TrimEnd(), offset);
        }
        if (d.Ieirs.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || x.Subs.Values.Contains(id, StringComparer.OrdinalIgnoreCase) || x.Items.Any(i => i.U.Equals(id, StringComparison.OrdinalIgnoreCase))) is { } ie)
            return hub.Page($"인터페이스 {ie.Id} {ie.Name}\n" + Yaml(ie.Json, 0, "ieir", "name").TrimEnd(), offset);
        var raw = c.R?.Facts.DesignRaw;
        foreach (var (key, name) in new[] { ("requirements", "요구사항"), ("tests", "시험") })
        {
            var items = key == "tests" ? raw.Objs("tests") : raw?[key].Objs("items") ?? Enumerable.Empty<JsonObject>();
            if (items.FirstOrDefault(x => string.Equals(x.Str("id"), id, StringComparison.OrdinalIgnoreCase)) is { } it) return hub.Page($"{name} {id}\n" + Yaml(it, 0, "id").TrimEnd(), offset);
        }
        throw new McpException($"설계 지도에 '{id}' 없음. id를 비우고 부르면 전체 구조를 볼 수 있다");
    }

    /// <summary>JSON 값을 들여쓴 글로(따옴표·괄호를 줄여 토큰을 아낀다).</summary>
    static string Yaml(JsonNode? n, int ind, params string[] skip)
    {
        var sb = new StringBuilder(); string pad = new(' ', ind);
        if (n is JsonObject o)
        {
            foreach (var (k, v) in o)
            {
                if (skip.Contains(k) || v == null) continue;
                if (v is JsonArray a && a.All(x => x is JsonValue or null)) sb.Append($"{pad}{k}: {string.Join(", ", a.Select(JsonExt.ScalarText))}\n");
                else if (v is JsonObject or JsonArray) sb.Append($"{pad}{k}:\n").Append(Yaml(v, ind + 2));
                else sb.Append($"{pad}{k}: {JsonExt.ScalarText(v)}\n");
            }
        }
        else if (n is JsonArray arr)
            foreach (var x in arr)
            {
                if (x is JsonObject) { var t = Yaml(x, ind + 2); sb.Append(pad).Append("- ").Append(t.Length > ind + 2 ? t.Substring(ind + 2) : "\n"); }
                else sb.Append($"{pad}- {JsonExt.ScalarText(x)}\n");
            }
        return sb.ToString();
    }

    [McpServerTool(Name = "code_search", Title = "코드 검색", ReadOnly = true, OpenWorld = false)]
    [Description("소스 코드에서 함수·구조체·매크로 이름을 찾거나(mode=symbol) 글자 그대로 찾는다(mode=text). 함수 이름이 정확히 맞으면 부르는 함수와 불리는 함수도 보여 준다.")]
    public string CodeSearch(
        [Description("찾을 이름이나 글(일부만 적어도 됨, 대소문자 무시)")] string query,
        [Description("symbol: 이름 찾기, text: 소스 본문에서 찾기")] string mode = "symbol",
        [Description("최대 결과 수(1~100)")] int limit = 20)
    {
        query = query.Trim(); if (query.EndsWith("()")) query = query[..^2];
        if (query.Length < 2) throw new McpException("query는 두 글자 이상");
        limit = Math.Clamp(limit, 1, 100);
        var c = hub.Load();
        var sb = new StringBuilder();
        switch (mode.Trim().ToLowerInvariant())
        {
            case "symbol":
            {
                var hit = c.Ws.SymByName.Where(kv => kv.Key.Contains(query, StringComparison.OrdinalIgnoreCase)).SelectMany(kv => kv.Value)
                    .OrderBy(s => s.Name.Equals(query, StringComparison.Ordinal) ? 0 : s.Name.Equals(query, StringComparison.OrdinalIgnoreCase) ? 1 : s.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 2 : 3)
                    .ThenBy(s => s.IsFunction ? 0 : s.Kind == "field" ? 2 : 1).ThenBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.Path, StringComparer.Ordinal).ToList();
                if (hit.Count == 0) { var g = c.Ws.Suggest(query); return $"'{query}' 이름 없음." + (g != null ? $" 비슷한 이름: {g}." : "") + " 본문에서 찾으려면 mode=\"text\""; }
                sb.Append($"{hit.Count}개{(hit.Count > limit ? $" 중 {limit}개" : "")}\n");
                foreach (var s in hit.Take(limit))
                    sb.Append($"- {s.Name} [{s.Kind}{(s.Parent.Length > 0 ? " of " + s.Parent : "")}] {s.Path}:{s.Line}{(s.End > s.Line ? "-" + s.End : "")}{(s.Signature.Length > 0 ? "  " + Hub.Short(s.Signature, 160) : "")}\n");
                if (c.Ws.Functions(query) is { Count: > 0 })
                {
                    var from = c.Ws.Calls.Where(x => x.Item2 == query && x.Item1 != query).Select(x => x.Item1).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
                    var to = c.Ws.Calls.Where(x => x.Item1 == query && x.Item2 != query).Select(x => x.Item2).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
                    sb.Append($"{query}()를 부르는 함수({from.Count}): {Some(from)}\n{query}()가 부르는 함수({to.Count}): {Some(to)}\n");
                    if (c.Ws.Design?.FuncOwner.GetValueOrDefault(query) is { } u) sb.Append($"소속 CSU: {u.Id} {u.Name}\n");
                }
                break;
            }
            case "text":
            {
                int n = 0;
                foreach (var f in c.Ws.Files.Keys.OrderBy(x => x, StringComparer.Ordinal))
                {
                    if (Hub.SourcePath(c.Ws, f) is not string p) continue;
                    int ln = 0;
                    foreach (var line in File.ReadLines(p, Encoding.UTF8))
                    {
                        ln++;
                        if (!line.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                        if (++n <= limit) sb.Append($"{f}:{ln}: {Hub.Short(line, 180)}\n");
                    }
                }
                if (n == 0) return $"소스 본문에 '{query}' 없음";
                sb.Insert(0, $"{n}줄{(n > limit ? $" 중 {limit}줄" : "")}\n");
                break;
            }
            default: throw new McpException("mode는 symbol, text 중 하나");
        }
        return hub.Cut(sb.ToString().TrimEnd(), "limit을 줄이거나 query를 더 자세히 적는다");
    }

    static string Some(List<string> l) => l.Count == 0 ? "없음" : string.Join(", ", l.Take(25)) + (l.Count > 25 ? $" 외 {l.Count - 25}개" : "");

    [McpServerTool(Name = "code_read", Title = "코드 읽기", ReadOnly = true, OpenWorld = false)]
    [Description("소스 코드를 줄 번호와 함께 읽는다. 함수·구조체 이름(symbol)이나 파일 경로와 줄 범위로 지정한다. 색인된 소스 파일만 읽을 수 있다.")]
    public string CodeRead(
        [Description("함수·구조체 이름. 주면 그 정의 전체를 읽는다")] string symbol = "",
        [Description("파일 경로(code_search가 보여 준 것. 뒷부분만 적어도 됨)")] string path = "",
        [Description("시작 줄(path를 줄 때)")] int start = 1,
        [Description("끝 줄(path를 줄 때). 0이면 시작 줄부터 200줄")] int end = 0)
    {
        var c = hub.Load();
        symbol = symbol.Trim(); if (symbol.EndsWith("()")) symbol = symbol[..^2];
        path = path.Trim();
        if (symbol.Length > 0)
        {
            if (!c.Ws.SymByName.TryGetValue(symbol, out var l)) throw new McpException($"'{symbol}' 정의 없음." + (c.Ws.Suggest(symbol) is string g ? $" 비슷한 이름: {g}" : " code_search로 찾는다"));
            if (path.Length > 0) { var m = l.Where(s => s.Path == path || s.Path.EndsWith("/" + path.Replace('\\', '/').TrimStart('/'))).ToList(); if (m.Count > 0) l = m; }
            var defs = l.Where(s => s.IsFunction || s.Kind is "struct" or "union" or "class" or "enum").ToList();
            if (defs.Count == 0) defs = l;
            var sb = new StringBuilder();
            foreach (var s in defs.Take(3))
            {
                if (sb.Length > hub.Opt.MaxChars / 2) { sb.Append($"(다른 정의: {s.Path}:{s.Line}. path를 함께 주면 읽을 수 있다)\n"); continue; }
                sb.Append(Lines(c.Ws, s.Path, Lead(c.Ws, s), s.End > s.Line ? s.End : s.Line + (s.Kind is "struct" or "union" or "enum" ? 40 : 0))).Append('\n');
            }
            if (defs.Count > 3) sb.Append($"(같은 이름의 정의 {defs.Count - 3}개 더 있음: path로 지정)\n");
            return sb.ToString().TrimEnd();
        }
        if (path.Length == 0) throw new McpException("symbol 또는 path 중 하나가 필요");
        var fs = c.Ws.FindFiles(path);
        if (fs.Count == 0) throw new McpException($"색인에 없는 파일: {path}. 색인된 소스 파일만 읽을 수 있다(code_search로 경로 확인)");
        if (fs.Count > 1) throw new McpException($"경로가 여러 파일과 맞음: {string.Join(", ", fs.Take(8))}");
        if (start < 1) start = 1;
        return Lines(c.Ws, fs[0], start, end <= 0 ? start + 199 : end).TrimEnd();
    }

    /// <summary>정의 바로 위 주석의 첫 줄(설계 의도의 근거라 함께 보여 준다).</summary>
    static int Lead(Workspace ws, Sym s)
    {
        if (Hub.SourcePath(ws, s.Path) is not string p) return s.Line;
        var all = File.ReadAllLines(p, Encoding.UTF8); int from = s.Line;
        while (from > 1 && from - 1 <= all.Length && System.Text.RegularExpressions.Regex.IsMatch(all[from - 2], @"^\s*(/\*|\*|//|#\s)") && s.Line - from < 30) from--;
        return from;
    }

    string Lines(Workspace ws, string rel, int from, int to)
    {
        string p = Hub.SourcePath(ws, rel) ?? throw new McpException($"소스 파일을 찾지 못함: {rel} (project.yaml의 inputs.source_roots 확인)");
        var all = File.ReadAllLines(p, Encoding.UTF8);
        if (from > all.Length) throw new McpException($"{rel}은 {all.Length}줄이다");
        to = Math.Clamp(to, from, all.Length);
        var sb = new StringBuilder($"■ {rel} (L{from}-L{to} / 전체 {all.Length}줄)\n");
        for (int i = from; i <= to; i++)
        {
            if (sb.Length + all[i - 1].Length > hub.Opt.MaxChars && i > from) { sb.Append($"…(L{to}까지 중 L{i - 1}까지만 보임. 이어 보려면 code_read(path=\"{rel}\", start={i}, end={to}))\n"); break; }
            sb.Append($"{i,5}| {Clip(all[i - 1])}\n");
        }
        return sb.ToString();
    }

    /// <summary>자료 표처럼 한 줄이 아주 긴 소스는 줄을 자른다.</summary>
    static string Clip(string l) => l.Length > 600 ? l.Substring(0, 600) + "…(줄이 길어 자름)" : l;

    [McpServerTool(Name = "facts_query", Title = "사실·근거 조회", ReadOnly = true, OpenWorld = false)]
    [Description("문서에 쓸 수 있는 확인된 수치(설정 기본값·한계값), 시험·측정 근거, 확인된 결함을 찾는다. 여기 없는 수치는 원고에 쓰면 안 된다.")]
    public string FactsQuery(
        [Description("키·설명·값에 들어 있는 글(예: prf). 비우면 전체")] string query = "",
        [Description("최대 결과 수(1~200)")] int limit = 40)
    {
        limit = Math.Clamp(limit, 1, 200); query = query.Trim();
        var c = hub.Load();
        var rows = new List<string>();
        foreach (var (file, tag) in new[] { ("25_facts/facts.jsonl", "F"), ("30_evidence/evidence.jsonl", "E") })
        {
            string p = Path.Combine(hub.Work, file);
            if (!File.Exists(p)) continue;
            foreach (var line in File.ReadLines(p, Encoding.UTF8))
            {
                if (line.Trim().Length == 0) continue;
                JsonObject? o; try { o = JsonNode.Parse(line) as JsonObject; } catch (System.Text.Json.JsonException) { continue; }
                if (o.Str("key") is not string k) continue;
                string desc = o.Str("desc") ?? o.Str("cmd") ?? o.Str("reason") ?? "";
                string val = o.Str("value") ?? $"(값 없음: {o.Str("status")})";
                if (query.Length > 0 && !$"{k} {desc} {val}".Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                string src = o["src"].Str("path") is string sp ? $" ← {sp}:{o["src"].Str("line")}" : "";
                rows.Add($"{{{{{tag}:{k}}}}} = {val}{(o.Str("unit") is { Length: > 0 } un ? " " + un : "")}{(desc.Length > 0 ? "  " + Hub.Short(desc, 100) : "")}{src}{(o["verified"] is JsonValue v && v.TryGetValue<bool>(out bool b) && !b ? " (미확인)" : "")}");
            }
        }
        foreach (var d in c.Ws.Defects.Where(d => query.Length == 0 || $"{d.Id} {d.Csu} {d.Title}".Contains(query, StringComparison.OrdinalIgnoreCase)))
            rows.Add($"결함 {d.Id} {d.Csu} {d.Title}{(d.Document ? "" : " (문서에 쓰지 않음)")}");
        if (rows.Count == 0) return query.Length > 0 ? $"'{query}'에 맞는 사실·근거 없음. 원고에는 수치 대신 '추후결정'으로 쓴다" : "등록된 사실·근거 없음";
        return hub.Cut($"{rows.Count}개{(rows.Count > limit ? $" 중 {limit}개" : "")}(앞의 {{{{F:…}}}}·{{{{E:…}}}}는 원고에 붙이는 근거 태그)\n" + string.Join("\n", rows.Take(limit)), "query로 좁힌다");
    }

    [McpServerTool(Name = "manuscript_read", Title = "원고 읽기", ReadOnly = true, OpenWorld = false)]
    [Description("작성된 원고를 읽는다. section에 절 번호(4.1.3)나 제목의 일부를 주면 그 절(하위 절 포함)을, 비우면 차례를 보여 준다.")]
    public string ManuscriptRead(
        [Description("절 번호 또는 제목의 일부. 비우면 차례")] string section = "",
        [Description(OffsetHelp)] int offset = 0)
    {
        var docs = hub.Order().Select(f => Path.Combine(hub.MsDir, f)).Where(File.Exists).Select(p => (p, d: Manuscript.ParseFile(p))).ToList();
        if (docs.Count == 0) throw new McpException("원고가 아직 없음(write_start 또는 unit_submit으로 쓴다)");
        section = section.Trim().TrimEnd('.');
        var heads = docs.SelectMany(x => x.d.Blocks.Where(b => b.Kind == BK.Heading).Select(b => (x.p, x.d.Name, b))).ToList();
        if (section.Length == 0)
        {
            int max = heads.Count > 250 ? 4 : 6;
            return hub.Page($"차례(제목 {heads.Count}개{(max < 6 ? $", {max}수준까지" : "")})\n" + string.Join("\n", heads.Where(h => h.b.Level <= max).Select(h => $"{new string(' ', (h.b.Level - 1) * 2)}{h.b.Text}  ({h.Name}:{h.b.Line})")), offset);
        }
        int at = heads.FindIndex(h => h.b.Number == section);
        if (at < 0) at = heads.FindIndex(h => h.b.Text.Contains(section, StringComparison.OrdinalIgnoreCase));
        if (at < 0) throw new McpException($"원고에 '{section}' 절 없음. section을 비우고 부르면 차례를 볼 수 있다");
        var start = heads[at];
        var stop = heads.Skip(at + 1).FirstOrDefault(h => h.b.Level <= start.b.Level);
        var sb = new StringBuilder(); bool on = false;
        foreach (var (p, d) in docs)
        {
            if (!on && p != start.p) continue;
            var lines = Txt.Read(p).Split('\n');
            int a = on ? 1 : start.b.Line, z = lines.Length; bool last = stop.p == p && (on || stop.b.Line > start.b.Line);
            if (last) z = stop.b.Line - 1;
            on = true;
            if (z >= a) sb.Append($"■ {d.Name} (L{a}-L{z})\n").Append(string.Join("\n", lines.Skip(a - 1).Take(z - a + 1)).TrimEnd()).Append("\n\n");
            if (last) break;
        }
        return hub.Page(sb.ToString().TrimEnd(), offset);
    }

    [McpServerTool(Name = "verify_report", Title = "검증 결과", ReadOnly = true, OpenWorld = false)]
    [Description("마지막 전체 검증의 오류·경고 목록을 본다(새로 검증하려면 verify_run). check·file로 좁힐 수 있다.")]
    public string VerifyReport(
        [Description("error(오류), warning(경고), all, tbd(추후결정으로 남은 칸), issue(미처리 이슈)")] string severity = "error",
        [Description("검사 번호(예: V-CODE-01). 비우면 전체")] string check = "",
        [Description("원고 파일 이름(예: 4.1.1.1.md). 비우면 전체")] string file = "",
        [Description("최대 결과 수(1~100)")] int limit = 20)
    {
        limit = Math.Clamp(limit, 1, 100); severity = severity.Trim().ToLowerInvariant();
        var rep = Report() ?? throw new McpException("검증 결과가 없음. verify_run()을 먼저 부른다");
        var s = rep.Json["summary"];
        var sb = new StringBuilder($"{rep.At:yyyy-MM-dd HH:mm} 검증: 오류 {Int(s, "errors")}, 경고 {Int(s, "warnings")}, 추후결정 {Int(s, "tbd")}, 미처리 이슈 {Int(s, "issues_open")}\n");
        if (severity is "tbd" or "issue")
        {
            var l = (rep.Json[severity == "tbd" ? "tbd" : "issues_open"] as JsonArray ?? new()).Select(x => x is JsonObject t ? $"{t.Str("loc")} {t.Str("text")}" : JsonExt.ScalarText(x) ?? "").Where(x => x.Contains(file.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            sb.Append($"{l.Count}개{(l.Count > limit ? $" 중 {limit}개" : "")}\n").Append(string.Join("\n", l.Take(limit).Select(x => "- " + Hub.Short(x, 300))));
            return hub.Cut(sb.ToString().TrimEnd(), "limit을 줄이거나 file로 좁힌다");
        }
        if (severity is not ("error" or "warning" or "all")) throw new McpException("severity는 error, warning, all, tbd, issue 중 하나");
        var fs = rep.Json.Objs("findings").Where(f => f.Str("waived") == null && (severity == "all" ? f.Str("severity") != "info" : f.Str("severity") == severity)
            && (check.Trim().Length == 0 || f.Str("id")!.StartsWith(check.Trim(), StringComparison.OrdinalIgnoreCase)) && (file.Trim().Length == 0 || string.Equals(f.Str("file"), Path.GetFileName(file.Trim()), StringComparison.OrdinalIgnoreCase))).ToList();
        if (fs.Count == 0) return sb.Append("맞는 항목 없음").ToString();
        if (check.Trim().Length == 0) sb.Append("검사별: ").Append(string.Join(", ", fs.GroupBy(f => f.Str("id")).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"))).Append('\n');
        sb.Append($"{fs.Count}개{(fs.Count > limit ? $" 중 {limit}개" : "")}\n");
        foreach (var f in fs.Take(limit))
            sb.Append($"- [{f.Str("id")}] {f.Str("file")}:{f.Str("line")} {Hub.Short(f.Str("message") ?? "", 300)}{(f.Str("suggest") is string g ? $" (제안: {g})" : "")}{(f.Str("expected") is string x ? $" (기대: {x})" : "")}\n");
        return hub.Cut(sb.ToString().TrimEnd(), "limit을 줄이거나 check·file로 좁힌다");
    }
}
