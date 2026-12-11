using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SddCheck;

namespace SddRun;

/// <summary>template_spec 절 하나를 design_map으로 펼친 것(반복 절이면 항목 하나).</summary>
public sealed class Inst
{
    public JsonObject Node = null!;
    public Expected E = null!;
    public string? Per;                         // 반복 절이면 repeat.per
    public List<Inst> Children = new();
    public bool IsRepeat => Per != null;
    public bool HasElements => E.Elements != null && E.Elements.Count > 0;
    public IEnumerable<Inst> Desc() { foreach (var c in Children) { yield return c; foreach (var d in c.Desc()) yield return d; } }
    public bool ContainsRepeat => Desc().Any(d => d.IsRepeat);
    /// <summary>하위 반복 절에 표 요소가 있으면(예: 4.1.k 아래 CSU 상세) 하위 절을 따로 작성한다.</summary>
    public bool NeedsSplit => Desc().Any(d => d.IsRepeat && (d.HasElements || d.Desc().Any(x => x.HasElements)));
    public string? Number => E.Number;
    public bool HasElement(string role) => E.Elements?.OfType<JsonObject>().Any(e => e.Str("role") == role) == true;
}

/// <summary>LLM 호출 1회(또는 스크립트 생성 1회)로 쓰는 원고 조각.</summary>
public sealed class Unit
{
    public string Id = "", Kind = "";
    public Inst Root = null!;
    public bool ExactRoot;                      // 루트 제목만(하위 반복 절은 다른 단위)
    public List<Inst> Included = new();         // 루트 아래 이 단위에 포함되는 하위 절(ExactRoot일 때)
    public int Part = 1, Parts = 1;
    public List<string> Funcs = new();          // csu_detail: 이 회차의 함수 내역
    public int FuncStart = 1;                   // 함수 내역 제목 번호 시작(4.1.k.n.2.m의 m)
    public List<string> Scope = new();
    public string File => Id + ".md";
    public bool UsesLlm => Kind is not ("heading" or "script");
    public string ScopeArg => string.Join(",", Scope);
}

public static class Planner
{
    static readonly Dictionary<string, string> DefaultVar = new() { ["csci"] = "i", ["csc"] = "k", ["csu"] = "n", ["ieir_ext"] = "k", ["ieir_int"] = "k", ["ieir_user"] = "k", ["u"] = "n" };

    public static List<Inst> Build(JsonObject spec, Design d)
    {
        var res = Walk((spec["sections"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>(), new(), new(), d);
        foreach (var a in spec.Objs("appendices"))
        {
            var e = new Expected { Number = null, TitlePattern = a.Str("title") ?? "", Level = 1, NodeId = "appendix:" + a.Str("id"), Required = a.Bool("required", true), Open = a.Bool("open", true), Elements = a["elements"] as JsonArray, MustList = a.StrList("must_list") };
            res.Add(new Inst { Node = a, E = e });
        }
        return res;
    }

    static List<Inst> Walk(IEnumerable<JsonObject> nodes, Dictionary<string, object> bind, Dictionary<string, string> vars, Design d)
    {
        var res = new List<Inst>();
        foreach (var n in nodes)
        {
            var rep = n["repeat"] as JsonObject;
            string? per = rep.Str("per");
            if (rep == null || per == null || per == "function")
            {
                var i = Make(n, bind, vars, null);
                if (n["children"] is JsonArray ch) i.Children = Walk(ch.OfType<JsonObject>(), bind, vars, d);
                res.Add(i);
                continue;
            }
            string v = rep.Str("var") ?? DefaultVar.GetValueOrDefault(per, "x");
            int idx = 1;
            foreach (var (name, obj) in Items(per, bind, d))
            {
                var b2 = new Dictionary<string, object>(bind) { [name] = obj };
                var v2 = new Dictionary<string, string>(vars) { [v] = idx.ToString() };
                var i = Make(n, b2, v2, per);
                if (n["children"] is JsonArray ch) i.Children = Walk(ch.OfType<JsonObject>(), b2, v2, d);
                res.Add(i);
                idx++;
            }
        }
        return res;
    }

    static List<(string, object)> Items(string per, Dictionary<string, object> bind, Design d) => per switch
    {
        "csci" => d.Cscis.Select(x => ("csci", (object)x)).ToList(),
        "csc" => (bind.TryGetValue("csci", out var ci) ? d.Cscs.Where(c => c.Csci == ci) : d.Cscs).Select(x => ("csc", (object)x)).ToList(),
        "csu" => (bind.TryGetValue("csc", out var cc) ? ((Csc)cc).Csus : d.Csus).Select(x => ("csu", (object)x)).ToList(),
        "ieir_ext" => d.Ieirs.Where(x => x.Kind == "external").Select(x => ("ieir", (object)x)).ToList(),
        "ieir_int" => d.Ieirs.Where(x => x.Kind == "internal").Select(x => ("ieir", (object)x)).ToList(),
        "ieir_user" => d.Ieirs.Where(x => x.Kind == "user").Select(x => ("ieir", (object)x)).ToList(),
        "u" => (bind.TryGetValue("ieir", out var ie) ? ((Ieir)ie).Items : d.UItems).Select(x => ("u", (object)x)).ToList(),
        _ => throw new ArgumentException($"template_spec: 알 수 없는 repeat.per '{per}'"),
    };

    static Inst Make(JsonObject n, Dictionary<string, object> bind, Dictionary<string, string> vars, string? per)
    {
        string? num = n.Str("number");
        var e = new Expected
        {
            Number = num == null ? null : Outline.Subst(num, bind, vars),
            TitlePattern = Outline.Subst(n.Str("title") ?? "", bind, vars),
            Required = n.Bool("required", true), Open = n.Bool("open"), FromRepeat = bind.Count > 0,
            NodeId = n.Str("id") ?? num ?? "", Elements = n["elements"] as JsonArray, MustList = n.StrList("must_list"),
            Bind = bind, Vars = vars,
        };
        e.Level = (int)(JsonExt.Num(n["level"]) ?? (e.Number?.Split('.').Length ?? 1));
        return new Inst { Node = n, E = e, Per = per };
    }

    // ------------------------------------------------------------------ 작성 단위 나누기

    public static List<Unit> Plan(List<Inst> roots, Facts facts, RunConfig cfg, Guidance guide)
    {
        var units = new List<Unit>();
        foreach (var r in roots) PlanNode(r, units, facts, cfg, guide);
        var seen = new HashSet<string>();
        foreach (var u in units)
        {
            string id = u.Id; int k = 2;
            while (!seen.Add(u.Id)) u.Id = $"{id}-{k++}";
        }
        return units;
    }

    static void PlanNode(Inst n, List<Unit> units, Facts facts, RunConfig cfg, Guidance guide)
    {
        if (n.Number == null)
        {
            units.Add(Single(n, "narrative", "appx-" + Regex.Replace(n.E.NodeId.Replace("appendix:", ""), @"[^\w.-]", "")));
            return;
        }
        if (n.IsRepeat)
        {
            if (n.NeedsSplit)
            {
                units.Add(new Unit { Id = n.Number + "-head", Kind = "script", Root = n, ExactRoot = true, Scope = { n.Number + "=" } });
                foreach (var c in n.Children) PlanNode(c, units, facts, cfg, guide);
            }
            else if (KindFor(n) == "csu_detail") units.AddRange(CsuUnits(n, facts, cfg));
            else units.Add(Single(n, KindFor(n), n.Number));
            return;
        }
        if (n.E.Level == 1)
        {
            if (n.Children.Count == 0) { units.Add(Single(n, n.Node.Str("unit") ?? "narrative", n.Number)); return; }
            bool intro = guide.Has(n.E.NodeId) || n.Node.Str("guidance") != null;
            units.Add(new Unit { Id = n.Number + (intro ? "-intro" : "-head"), Kind = intro ? "narrative" : "heading", Root = n, ExactRoot = true, Scope = { n.Number + "=" } });
            foreach (var c in n.Children) PlanNode(c, units, facts, cfg, guide);
            return;
        }
        if (!n.ContainsRepeat) { units.Add(Single(n, n.Node.Str("unit") ?? "narrative", n.Number)); return; }

        // 하위에 반복 절이 있는 고정 절: 제목과 도입, 반복 절 앞의 고정 하위 절까지만 한 단위
        var u = new Unit { Id = n.Number + "-intro", Kind = "narrative", Root = n, ExactRoot = true, Scope = { n.Number + "=" } };
        int i = 0;
        while (i < n.Children.Count && !n.Children[i].IsRepeat && !n.Children[i].ContainsRepeat)
        {
            u.Included.Add(n.Children[i]); u.Scope.Add(n.Children[i].Number!); i++;
        }
        units.Add(u);
        for (; i < n.Children.Count; i++) PlanNode(n.Children[i], units, facts, cfg, guide);
    }

    static Unit Single(Inst n, string kind, string id) =>
        new() { Id = id, Kind = kind, Root = n, Scope = n.Number != null ? new() { n.Number } : new() };

    public static string KindFor(Inst n)
    {
        if (n.Node.Str("unit") is string k) return k;
        return n.Per switch
        {
            "csc" => "csc_concept",
            "csu" => n.Desc().Prepend(n).Any(x => x.HasElement("function_list")) ? "csu_detail" : "narrative",
            "ieir_ext" => "interface_ext",
            "ieir_int" => "interface_int",
            "ieir_user" => "interface_user",
            _ => "narrative",
        };
    }

    /// <summary>CSU 상세 설계: 주요 함수가 많으면 함수 내역을 여러 회차로 나눈다.</summary>
    static IEnumerable<Unit> CsuUnits(Inst n, Facts facts, RunConfig cfg)
    {
        var csu = n.E.Csu!;
        var major = facts.MajorFunctions(csu, cfg);
        int per = cfg.FunctionsPerCall;
        var chunks = major.Chunk(per).Select(c => c.ToList()).ToList();
        if (chunks.Count == 0) chunks.Add(new());
        var fnHead = n.Desc().FirstOrDefault(x => x.HasElement("function_list"));
        for (int p = 0; p < chunks.Count; p++)
        {
            var u = new Unit { Kind = "csu_detail", Root = n, Part = p + 1, Parts = chunks.Count, Funcs = chunks[p], FuncStart = p * per + 1 };
            if (p == 0) { u.Id = n.Number!; u.Scope.Add(n.Number!); }
            else
            {
                u.Id = $"{n.Number}-p{p + 1}";
                for (int m = 0; m < chunks[p].Count; m++) u.Scope.Add($"{fnHead?.Number ?? n.Number}.{u.FuncStart + m}");
            }
            yield return u;
        }
    }
}
