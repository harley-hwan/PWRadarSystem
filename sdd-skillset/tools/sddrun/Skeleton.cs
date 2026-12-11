using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SddCheck;

namespace SddRun;

/// <summary>
/// 작성 단위의 골격(prompts/README.md 1절): 제목·표 캡션·머리행·항목 칸과 스크립트로 정해지는 값을 채우고,
/// LLM이 쓸 자리는 {{LLM}} / {{LLM: 지시}}로 둔다.
/// </summary>
public sealed class Skeleton
{
    readonly Facts fx;
    readonly Design d;
    readonly Dictionary<Csu, string> csuSection = new();
    StringBuilder sb = new();

    public Skeleton(Facts fx, List<Unit> plan)
    {
        this.fx = fx; d = fx.D;
        foreach (var u in plan.Where(u => u.Kind == "csu_detail" && u.Part == 1))
            if (u.Root.E.Csu is Csu c) csuSection.TryAdd(c, u.Root.Number!);
    }

    public string Build(Unit u)
    {
        sb = new StringBuilder();
        switch (u.Kind)
        {
            case "heading": H(u.Root); break;
            case "script": ScriptHead(u.Root); break;
            case "csc_concept": CscConcept(u.Root); break;
            case "csu_detail": CsuDetail(u); break;
            case "interface_ext": Iface(u.Root, false); break;
            case "interface_int": Iface(u.Root, true); break;
            case "interface_user": IfaceUser(u.Root); break;
            default: Narrative(u); break;
        }
        return Regex.Replace(sb.ToString().TrimEnd(), @"\n{3,}", "\n\n") + "\n";
    }

    // ------------------------------------------------------------------ 공통

    void L(string s = "") => sb.Append(s).Append('\n');

    void H(Inst n)
    {
        if (sb.Length > 0) L();
        string title = FillStar(n);
        L(n.Number == null ? "# " + title : $"{new string('#', n.E.Level)} {n.Number} {title}");
    }

    static string FillStar(Inst n)
    {
        string t = n.E.TitlePattern;
        if (!t.Contains('*')) return t;
        string? name = null;
        var m = Regex.Match(n.Node.Str("title") ?? "", @"\{ieir\.(ie|iec|iep|ii|iic|iip)\}");
        if (m.Success && n.E.Ieir is Ieir ie) name = ie.Json.Str(m.Groups[1].Value + "_name");
        return t.Replace("*", name ?? "{{LLM: 이름}}");
    }

    static string Sub(string s, Inst n, Dictionary<string, string>? extra = null) => Outline.Subst(s, n.E.Bind, n.E.Vars, extra);

    static string Widths(int n, bool kv = false, string? role = null)
    {
        if (kv && n == 2) return "24,76";
        string? w = (n, role) switch
        {
            (2, _) => "20,80", (3, _) => "20,30,50", (4, "function_list") => "10,24,30,36", (4, _) => "20,25,25,30",
            (5, _) => "18,20,20,22,20", (6, _) => "14,18,18,16,16,18", (7, _) => "20,14,12,10,7,15,22", _ => null,
        };
        if (w != null) return w;
        int each = 100 / n;
        return string.Join(",", Enumerable.Range(0, n).Select(i => i == n - 1 ? 100 - each * (n - 1) : each));
    }

    static string Row(IEnumerable<string> cells) => "| " + string.Join(" | ", cells) + " |";
    static string Sep(int n) => "|" + string.Concat(Enumerable.Repeat("---|", n));

    /// <summary>템플릿 요소(표) 하나. kv·채움·메타 표. 함수 반복 표는 CSU 상세에서 따로.</summary>
    void Element(Inst n, JsonObject el, Func<string, string?>? kvValue = null)
    {
        string kind = el.Str("kind") ?? "fill_table";
        if (el["repeat"] is JsonObject r && r.Str("per") == "function") return;
        string cap = Sub(el.Str("caption") ?? "", n);
        if (cap.Trim().Length == 0) cap = FillStar(n);      // 템플릿 표에 캡션이 없으면 절 제목을 캡션으로(표 목차에 들어간다)
        switch (kind)
        {
            case "kv_table":
            {
                var keys = el.StrList("keys");
                var head = el.StrList("head");
                if (head.Count == 2)
                {
                    L($"표: {cap} {{w={Widths(2)}}}");
                    L(Row(head)); L(Sep(2));
                }
                else L($"표: {cap} {{kv w={Widths(2, kv: true)}}}");
                foreach (var k in keys) L(Row(new[] { k, kvValue?.Invoke(k) ?? "{{LLM}}" }));
                break;
            }
            case "meta_table": MetaTable(n, el, cap); break;
            case "fill_table":
            {
                var cols = el.StrList("columns");
                if (cols.Count == 0) { L("{{LLM: 본문}}"); break; }
                L($"표: {cap} {{w={Widths(cols.Count, role: el.Str("role"))}}}");
                L(Row(cols)); L(Sep(cols.Count));
                L($"{{{{LLM: 표의 행. 열 {cols.Count}개를 모두 채운다}}}}");
                break;
            }
            default: L("{{LLM: 본문}}"); break;
        }
    }

    // ------------------------------------------------------------------ 서술 절

    void Narrative(Unit u)
    {
        if (u.ExactRoot)
        {
            H(u.Root);
            L(u.Root.E.Level == 1 ? "{{LLM: 장 도입 문단 1~2개}}" : "{{LLM: 이 절의 도입 문단 1~3문장. 하위 절에서 다루는 내용을 소개한다}}");
            foreach (var c in u.Included) NarrNode(c);
        }
        else NarrNode(u.Root);
    }

    void NarrNode(Inst n)
    {
        H(n);
        string? table = ScriptTable(n);
        if (table != null) { L("{{LLM: 표 앞 설명 1~2문장}}"); sb.Append(table); }
        else if (n.HasElements)
        {
            L("{{LLM: 표 앞 설명 1~2문장(없으면 지움)}}");
            foreach (var el in n.E.Elements!.OfType<JsonObject>()) Element(n, el);
        }
        else L(n.Children.Count > 0 ? "{{LLM: 도입 1~2문장(없으면 지움)}}" : "{{LLM: 본문}}");
        foreach (var c in n.Children) NarrNode(c);
    }

    // 3.1.2·5장·부록 C 등 식별자 목록 표는 design_map에서 스크립트로 만든다(chapter-guide 주의사항 1)
    // 템플릿 노드의 script 값(쉼표로 여러 개) 또는 must_list에서 정한다. must_list의 식별자가 모두 표에 나오게 한다.
    string? ScriptTable(Inst n)
    {
        var scripts = (n.Node.Str("script") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var ml = n.E.MustList;
        if (scripts.Count == 0)
        {
            bool trace = ml.Contains("requirement_ids") || ml.Contains("test_ids");
            if (trace) scripts.Add("trace");                                   // 추적표에 설계·인터페이스 식별자가 모두 들어간다
            else if (ml.Contains("design_ids")) scripts.Add(n.Number == null ? "appendix_c" : "design_ids");
            if (!trace && (ml.Contains("interface_ids") || ml.Contains("interface_sub_ids")) && d.Ieirs.Any(x => x.Kind != "user")) scripts.Add("interface_list");
            if (ml.Contains("u_ids") || (!trace && ml.Contains("interface_ids") && d.Ieirs.Any(x => x.Kind == "user"))) scripts.Add("u_list");
        }
        var parts = scripts.Select(s => s switch
        {
            "design_ids" => DesignIds(),
            "appendix_c" => AppendixC(),
            "u_list" => UList(),
            "trace" => Trace(),
            "interface_list" => IfaceList(null),
            "interface_list_ext" => IfaceList("external"),
            "interface_list_int" => IfaceList("internal"),
            _ => throw new InvalidOperationException($"템플릿 사양 {n.E.NodeId}의 script 값을 모름: {s}(design_ids, appendix_c, u_list, trace, interface_list, interface_list_ext, interface_list_int)"),
        }).ToList();
        return parts.Count > 0 ? string.Join("\n", parts) : null;
    }

    static string Esc(string s) => s.Replace("|", "\\|");

    string DesignIds()
    {
        var t = new StringBuilder();
        t.Append($"표: 구성요소별 설계 식별자 {{w=26,30,22,22}}\n{Row(new[] { "구성요소", "CSU", "설계 식별자", "기능" })}\n{Sep(4)}\n");
        foreach (var c in d.Cscs)
            for (int i = 0; i < c.Csus.Count; i++)
            {
                var u = c.Csus[i];
                t.Append(Row(new[] { i == 0 ? $"{c.Id} {Esc(c.Name)} CSC" : "^^", $"{u.Id} {Esc(u.Name)}", u.DesignId, u.Json.Str("summary") is string sm ? Esc(sm) : "{{LLM}}" })).Append('\n');
            }
        return t.ToString();
    }

    string AppendixC()
    {
        var t = new StringBuilder();
        t.Append($"표: 설계식별자 별 결과파일 추적목록 {{w=22,24,18,26,10}}\n{Row(new[] { "구성요소", "CSU", "설계 식별자", "결과파일 이름", "비고" })}\n{Sep(5)}\n");
        foreach (var c in d.Cscs)
            for (int i = 0; i < c.Csus.Count; i++)
            {
                var u = c.Csus[i];
                string files = u.Files.Count > 0 ? string.Join("<br>", u.Files.Select(Path.GetFileName)) : "-";
                t.Append(Row(new[] { i == 0 ? $"{c.Id} {Esc(c.Name)} CSC" : "^^", $"{u.Id} {Esc(u.Name)}", u.DesignId, files, csuSection.TryGetValue(u, out var sec) ? sec + "절" : "-" })).Append('\n');
            }
        return t.ToString();
    }

    string UList()
    {
        var t = new StringBuilder();
        t.Append($"표: 사용자 인터페이스 목록 {{w=22,14,20,20,24}}\n{Row(new[] { "사용자 인터페이스", "식별자", "기능명", "담당 CSU", "인터페이스 방법" })}\n{Sep(5)}\n");
        foreach (var ie in d.Ieirs.Where(x => x.Kind == "user"))
            for (int i = 0; i < ie.Items.Count; i++)
            {
                var it = ie.Items[i];
                string csu = d.CsuById.TryGetValue(it.Csu, out var cu) ? $"{cu.Id} {Esc(cu.Name)}" : (it.Csu.Length > 0 ? it.Csu : "-");
                t.Append(Row(new[] { i == 0 ? $"{ie.Id}({Esc(ie.Name)})" : "^^", it.U, Esc(it.Name), csu, "{{LLM}}" })).Append('\n');
            }
        return t.ToString();
    }

    string IfaceList(string? kind)
    {
        var t = new StringBuilder();
        bool inner = kind == "internal";
        var sub = inner ? new[] { "iic", "iip", "ii" } : new[] { "iec", "iep", "ie" };
        t.Append($"표: {(kind == null ? "" : inner ? "내부 " : "외부 ")}인터페이스 목록 {{w=18,18,22,14,14,14}}\n{Row(new[] { "식별자", "연동기능", "연동대상", "통신방법", "프로토콜", "데이터요소" })}\n{Sep(6)}\n");
        foreach (var ie in d.Ieirs.Where(x => kind == null ? x.Kind != "user" : x.Kind == kind))
        {
            var p = ie.Json["parties"];
            string parties = p is JsonObject po && po.Str("a") is string a && po.Str("b") is string b ? $"{Esc(a)} ↔ {Esc(b)}" : "{{LLM}}";
            string S(string k) => ie.Subs.GetValueOrDefault(k) ?? ie.Subs.GetValueOrDefault(k.Replace("ie", "ii")) ?? "-";
            t.Append(Row(new[] { ie.Id, Esc(ie.Name), parties, S(sub[0]), S(sub[1]), S(sub[2]) })).Append('\n');
        }
        return t.ToString();
    }

    string Trace()
    {
        var t = new StringBuilder();
        var req = fx.DesignRaw["requirements"].Objs("items").ToList();
        var tests = fx.DesignRaw.Objs("tests").ToList();
        if (req.Count > 0)
        {
            t.Append($"표: {(fx.DesignRaw["requirements"].Bool("provisional") ? "잠정 " : "")}요구사항 목록 {{w=24,26,50}}\n{Row(new[] { "요구사항 식별자", "요구사항명", "요약" })}\n{Sep(3)}\n");
            foreach (var r in req) t.Append(Row(new[] { r.Str("id") ?? "", Esc(r.Str("name") ?? ""), Esc(r.Str("summary") ?? "-") })).Append('\n');
            t.Append('\n');
        }
        if (tests.Count > 0)
        {
            t.Append($"표: 시험 식별자 목록 {{w=24,40,36}}\n{Row(new[] { "시험 식별자", "시험명", "근거" })}\n{Sep(3)}\n");
            foreach (var x in tests) t.Append(Row(new[] { x.Str("id") ?? "", Esc(x.Str("name") ?? ""), Esc(x.Str("evidence") ?? "-") })).Append('\n');
            t.Append('\n');
        }
        t.Append($"표: 요구사항 추적표 {{w=34,33,33}}\n{Row(new[] { "SW 설계 식별자", "SW 요구사항 식별자", "SW 시험 식별자" })}\n{Sep(3)}\n");
        foreach (var u in d.Csus)
        {
            var reqs = u.Json.StrList("requirements");
            var ts = u.Json.StrList("tests").Concat(tests.Where(x => x.StrList("csus").Contains(u.Id)).Select(x => x.Str("id") ?? "")).Where(x => x.Length > 0).Distinct().ToList();
            t.Append(Row(new[] { u.DesignId, reqs.Count > 0 ? string.Join("<br>", reqs) : "추후결정", ts.Count > 0 ? string.Join("<br>", ts) : "추후결정" })).Append('\n');
        }
        foreach (var ie in d.Ieirs)
        {
            var reqs = ie.Json.StrList("requirements");
            var ts = ie.Json.StrList("tests");
            t.Append(Row(new[] { ie.Id, reqs.Count > 0 ? string.Join("<br>", reqs) : "추후결정", ts.Count > 0 ? string.Join("<br>", ts) : "추후결정" })).Append('\n');
        }
        return t.ToString();
    }

    // ------------------------------------------------------------------ 반복 절 머리(스크립트)

    void ScriptHead(Inst n)
    {
        H(n);
        if (n.E.Csc is Csc c && n.Per == "csc")
        {
            L($"{c.Id} {c.Name} CSC는 다음 {c.Csus.Count}개 CSU로 구성된다.");
            foreach (var u in c.Csus) L($"○ {u.Id} {u.Name} CSU({u.DesignId})");
        }
        else
        {
            L("이 절은 다음 하위 절로 구성된다.");
            foreach (var ch in n.Children) L($"○ {ch.Number} {FillStar(ch)}");
        }
    }

    // ------------------------------------------------------------------ CSC 실행 개념

    void CscConcept(Inst n)
    {
        H(n);
        L("{{LLM: CSC 서술 2~4문단}}");
        L();
        L("```flow");
        L($"캡션: {(n.E.Csc?.Id ?? n.Number)} CSC 실행개념 도식화");
        L("방향: 세로");
        L("{{LLM: 상자 5~10줄. 한 줄에 \"상자 문구 | 옆 주석\", 판단은 \"? \"로 시작}}");
        L("```");
        foreach (var c in n.Children) CsuSummary(c);
    }

    void CsuSummary(Inst c)
    {
        H(c);
        L("{{LLM: CSU 요약 한 문단(2~3문장)}}");
        L("○ 실행 계기·주기: {{LLM}}");
        L("○ 제어 흐름: {{LLM}}");
        L("○ 예외처리: {{LLM}}");
        L("○ 동적 할당: {{LLM}}");
        foreach (var g in c.Children) CsuSummary(g);
    }

    // ------------------------------------------------------------------ CSU 상세 설계

    void CsuDetail(Unit u)
    {
        var n = u.Root;
        var csu = n.E.Csu!;
        var fnHead = n.Desc().FirstOrDefault(x => x.HasElement("function_list"));
        var fnEl = fnHead?.E.Elements!.OfType<JsonObject>().FirstOrDefault(e => e["repeat"] is JsonObject r && r.Str("per") == "function");
        if (u.Part == 1)
        {
            H(n);
            foreach (var c in n.Children)
            {
                H(c);
                if (c == fnHead)
                {
                    var listEl = c.E.Elements!.OfType<JsonObject>().First(e => e.Str("role") == "function_list");
                    FunctionList(c, listEl, csu);
                    for (int i = 0; i < u.Funcs.Count; i++) Detail(c, fnEl, u.FuncStart + i, u.Funcs[i], csu);
                }
                else if (c.HasElements)
                {
                    L("{{LLM: 설계 결정과 그 이유를 ○ 글머리 3~8개로. 확정된 결함이 있으면 그 뒤에 \"※ 알려진 제한사항(기준선 …): 현상. 조건. 영향.\"}}");
                    foreach (var el in c.E.Elements!.OfType<JsonObject>()) Element(c, el);
                }
                else L("{{LLM: 본문}}");
                foreach (var g in c.Children) NarrNode(g);
            }
        }
        else
            for (int i = 0; i < u.Funcs.Count; i++) Detail(fnHead!, fnEl, u.FuncStart + i, u.Funcs[i], csu);
    }

    void FunctionList(Inst c, JsonObject el, Csu csu)
    {
        var cols = el.StrList("columns");
        int nc = Math.Max(cols.Count, 4);
        L($"표: {Sub(el.Str("caption") ?? "{csu.id} CSU 변수·함수 목록", c)} {{w={Widths(nc, role: "function_list")}}}");
        L(Row(cols.Count > 0 ? cols : new() { "구분", "형식(반환 값)", "이 름", "기 능" })); L(Sep(nc));
        L($"{{{{LLM: 변수 행 0~8개(없으면 지움). 첫 칸 \"변수\"(이어지는 행은 \"^^\"), 열 {nc}개. 이 CSU가 쓰는 주요 전역·정적 변수와 구조체 필드}}}}");
        // 반환형이 같은 함수만 한 행에 묶는다(common-mistakes C1). 한 행에 5개까지.
        var byType = new List<(string Type, List<string> Names)>();
        foreach (var f in csu.Functions.Distinct()
                     .Select(f => (f, s: fx.Fn(f, csu)))
                     .OrderBy(x => x.s?.Path ?? "~", StringComparer.Ordinal).ThenBy(x => x.s?.Line ?? int.MaxValue))
        {
            string type = f.s != null ? Facts.TypeOf(f.s) : "-";
            int gi = byType.FindIndex(x => x.Type == type);
            if (gi < 0) byType.Add((type, new() { f.f })); else byType[gi].Names.Add(f.f);
        }
        bool first = true;
        foreach (var (type, all) in byType)
            foreach (var names in all.Chunk(5))
            {
                var cells = new List<string> { first ? "함수" : "^^", type, string.Join(", ", names.Select(x => $"`{x}()`")), "{{LLM}}" };
                while (cells.Count < nc) cells.Add("{{LLM}}");
                L(Row(cells));
                first = false;
            }
    }

    void Detail(Inst fnHead, JsonObject? el, int idx, string func, Csu csu)
    {
        string num = $"{fnHead.Number}.{idx}";
        if (sb.Length > 0) L();
        L($"{new string('#', num.Split('.').Length)} {num} {func}()");
        string cap = Sub(el?.Str("caption") ?? "{func}() 함수 내역", fnHead, new() { ["func"] = func });
        if (d.Csus.Count(x => x.Functions.Contains(func)) > 1) cap += $"({csu.Id})";
        L($"표: {cap} {{kv w=16,84}}");
        var keys = el?.StrList("keys") ?? new() { "기능", "모함수명", "소스파일명", "입 력", "출 력", "처 리" };
        var s = fx.Fn(func, csu);
        foreach (var k in keys)
        {
            string nk = Regex.Replace(k, @"\s+", "");
            string v = "{{LLM}}";
            if (nk.Contains("모함수"))
            {
                var callers = fx.CallersOf(func);
                if (callers.Count > 0)
                {
                    // 셀 한 문장 200자 제한(V-FMT-08) 안에서 최대한 나열
                    var shown = new List<string>();
                    foreach (var x in callers) { if (string.Join(", ", shown.Append(x + "()")).Length > 150) break; shown.Add(x + "()"); }
                    if (shown.Count == 0) shown.Add(callers[0] + "()");
                    v = string.Join(", ", shown) + (callers.Count > shown.Count ? $" 외 {callers.Count - shown.Count}개" : "");
                }
                else if (s != null && !s.Static) v = "없음(외부에서 호출하는 공개 API)";
                else v = "{{LLM: 색인에 호출자가 없음. 함수 포인터로 등록되면 등록 함수와 \"(간접 호출)\", 아니면 \"없음\"}}";
            }
            else if (nk.Contains("소스파일") && s != null) v = s.Path;
            L(Row(new[] { k, v }));
        }
        L("{{LLM: 설계 근거 1~3문장(쓸 근거가 없으면 지움)}}");
    }

    // ------------------------------------------------------------------ 인터페이스

    static string? SubKey(Inst c) => Regex.Match(c.Node.Str("title") ?? "", @"\{ieir\.(ie|iec|iep|ii|iic|iip)\}") is { Success: true } m ? m.Groups[1].Value : null;

    string SubLabel(Ieir ie, string key)
    {
        string id = ie.Subs.GetValueOrDefault(key) ?? "";
        string name = ie.Json.Str(key + "_name") ?? "{{LLM: 이름}}";
        return $"{name}({id})";
    }

    void Iface(Inst n, bool inner)
    {
        var ie = n.E.Ieir!;
        H(n);
        foreach (var c in n.Children)
        {
            H(c);
            string? key = SubKey(c);
            if (c.HasElements)
                foreach (var el in c.E.Elements!.OfType<JsonObject>())
                    Element(c, el, k => key != null && Regex.Replace(k, @"\s+", "").Contains("식별자") && el.StrList("keys").IndexOf(k) == 0 ? SubLabel(ie, key) : null);
            else if (inner && key != null) InnerDefault(ie, key);
            else L(key == null ? $"{{{{LLM: {c.E.TitlePattern}}}}}" : "{{LLM: 본문}}");
            foreach (var g in c.Children) NarrNode(g);
        }
    }

    /// <summary>템플릿이 내부 인터페이스 표를 정하지 않았을 때의 축약 kv(prompts/unit-interface-int.md).</summary>
    void InnerDefault(Ieir ie, string key)
    {
        string id = ie.Subs.GetValueOrDefault(key) ?? "";
        switch (key)
        {
            case "ii":
                L($"표: {id} 데이터요소 {{kv w=24,76}}");
                L(Row(new[] { $"데이터요소({id})", "{{LLM}}" }));
                L(Row(new[] { "송신처 / 수신처", "{{LLM}}" }));
                L(Row(new[] { "발생주기", "{{LLM}}" }));
                break;
            case "iic":
                L($"표: {id} 통신방법 {{kv w=24,76}}");
                L(Row(new[] { "통신 구분명(식별자)", SubLabel(ie, key) }));
                L(Row(new[] { "통신방법", "{{LLM}}" }));
                L(Row(new[] { "흐름제어", "{{LLM}}" }));
                break;
            case "iip":
                L($"표: {id} 프로토콜 {{kv w=24,76}}");
                L(Row(new[] { "프로토콜명(식별자)", SubLabel(ie, key) }));
                L(Row(new[] { "절차", "{{LLM}}" }));
                L(Row(new[] { "에러제어 및 복구", "{{LLM}}" }));
                L(Row(new[] { "설계 근거", "{{LLM}}" }));
                break;
            default: L("{{LLM: 본문}}"); break;
        }
    }

    void MetaTable(Inst c, JsonObject el, string cap)
    {
        var cols = el.StrList("columns");
        var meta = el.StrList("meta_keys");
        int nc = Math.Max(cols.Count, 3);
        var ie = c.E.Ieir;
        string? key = SubKey(c);
        L($"표: {cap} {{w={Widths(nc)}}}");
        for (int i = 0; i < meta.Count; i++)
        {
            string v = i == 0 && ie != null && key != null ? SubLabel(ie, key) : "{{LLM}}";
            var cells = new List<string> { "## " + meta[i], "<<", v };
            while (cells.Count < nc) cells.Add("<<");
            L(Row(cells));
        }
        L(Row(cols.Select(x => "## " + x)));
        int rows = 0;
        foreach (var st in ie?.Json.StrList("data_elements") ?? new())
            foreach (var (name, type) in fx.FieldsOf(st).Take(30 - rows))
            {
                var cells = cols.Select(col => Regex.Replace(col, @"\s+", "") switch
                {
                    "요소명" => $"`{st}.{name}`",
                    "타입" => type,
                    _ => "{{LLM}}",
                }).ToList();
                L(Row(cells)); rows++;
            }
        L(rows > 0
            ? $"{{{{LLM: 추가 요소 행(없으면 지움). 열 {cols.Count}개}}}}"
            : $"{{{{LLM: 요소 행. 열 {cols.Count}개를 모두 채운다(구조체 필드·파일 레코드·명령행 옵션 등)}}}}");
    }

    void IfaceUser(Inst n)
    {
        H(n);
        L("{{LLM: 사용자 인터페이스 개요 한 문단(화면 배치와 조작 흐름)}}");
        foreach (var c in n.Children)
        {
            H(c);
            if (c.E.Bind.TryGetValue("u", out var o) && o is UItem it)
            {
                L($"표: {it.U} 사용자 인터페이스 {{kv w=22,78}}");
                L(Row(new[] { "화면 위치", "{{LLM}}" }));
                L(Row(new[] { "구성 요소", "{{LLM}}" }));
                L(Row(new[] { "운용자 조작", "{{LLM}}" }));
                L(Row(new[] { "연동 기능", "{{LLM}}" }));
                L(Row(new[] { "담당 CSU", d.CsuById.TryGetValue(it.Csu, out var cu) ? $"{cu.Id} {Esc(cu.Name)} CSU" : "{{LLM}}" }));
            }
            else L("{{LLM: 본문}}");
        }
    }
}
