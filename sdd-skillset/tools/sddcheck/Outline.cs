using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SddCheck;

/// <summary>template_spec의 절 트리를 design_map으로 펼친 "있어야 할 제목" 하나.</summary>
public sealed class Expected
{
    public string? Number;
    public string TitlePattern = "";      // {변수} 치환 후, '*'는 임의 문자열
    public int Level;
    public bool Required = true;
    public bool Open;                     // 하위 제목을 자유롭게 둘 수 있음
    public bool FromRepeat;
    public string NodeId = "";
    public JsonArray? Elements;
    public List<string> MustList = new();
    public Dictionary<string, object> Bind = new();
    public Dictionary<string, string> Vars = new();
    public Block? Actual;                 // 원고에서 찾은 제목

    public string Display => (Number != null ? Number + " " : "") + TitlePattern;
    public Csu? Csu => Bind.TryGetValue("csu", out var o) ? o as Csu : null;
    public Csc? Csc => Bind.TryGetValue("csc", out var o) ? o as Csc : null;
    public Ieir? Ieir => Bind.TryGetValue("ieir", out var o) ? o as Ieir : null;

    /// <param name="ignoreSpaces">띄어쓰기를 무시하고 비교(템플릿 자체의 띄어쓰기가 일정하지 않으므로 보조 판정에 쓴다)</param>
    public bool TitleMatches(string title, bool ignoreSpaces = false)
    {
        string a = Norm(title), p = Norm(TitlePattern);
        if (ignoreSpaces) { a = a.Replace(" ", ""); p = p.Replace(" ", ""); }
        if (!p.Contains('*')) return a == p;
        return Regex.IsMatch(a, "^" + string.Join(".+", p.Split('*').Select(Regex.Escape)) + "$");
    }
    public static string Norm(string s) => Regex.Replace(s.Trim(), @"\s+", " ");
}

public static class Outline
{
    static readonly Dictionary<string, string> DefaultVar = new() { ["csci"] = "i", ["csc"] = "k", ["csu"] = "n", ["ieir_ext"] = "k", ["ieir_int"] = "k", ["ieir_user"] = "k", ["u"] = "n", ["function"] = "f" };

    public static List<Expected> Expand(JsonObject spec, Design? d, List<Finding> warn)
    {
        var res = new List<Expected>();
        if (spec["sections"] is JsonArray secs)
            Walk(secs.OfType<JsonObject>(), new(), new(), d, res, warn);
        foreach (var a in spec.Objs("appendices"))
            res.Add(new Expected { Number = null, TitlePattern = a.Str("title") ?? "", Level = 1, NodeId = "appendix:" + a.Str("id"), Required = a.Bool("required", true), Open = a.Bool("open", true), Elements = a["elements"] as JsonArray, MustList = a.StrList("must_list") });
        return res;
    }

    static void Walk(IEnumerable<JsonObject> nodes, Dictionary<string, object> bind, Dictionary<string, string> vars, Design? d, List<Expected> res, List<Finding> warn)
    {
        foreach (var n in nodes)
        {
            var rep = n["repeat"] as JsonObject;
            string? per = rep.Str("per");
            if (rep == null || per == null || per == "function")
            {
                Emit(n, bind, vars, res, bind.Count > 0);   // 반복 절 안의 고정 하위 절도 반복 대상(V-STR-05)
                if (n["children"] is JsonArray ch) Walk(ch.OfType<JsonObject>(), bind, vars, d, res, warn);
                continue;
            }
            if (d == null) continue;
            string v = rep.Str("var") ?? DefaultVar.GetValueOrDefault(per, "x");
            var items = Items(per, bind, d);
            if (items == null) { warn.Add(new Finding("V-INPUT", Severity.Warning, "template_spec.json", 0, $"알 수 없는 repeat.per '{per}' ({n.Str("id")})")); continue; }
            int idx = 1;
            foreach (var (name, obj) in items)
            {
                var b2 = new Dictionary<string, object>(bind) { [name] = obj };
                var v2 = new Dictionary<string, string>(vars) { [v] = idx.ToString() };
                Emit(n, b2, v2, res, true);
                if (n["children"] is JsonArray ch) Walk(ch.OfType<JsonObject>(), b2, v2, d, res, warn);
                idx++;
            }
        }
    }

    static List<(string, object)>? Items(string per, Dictionary<string, object> bind, Design d) => per switch
    {
        "csci" => d.Cscis.Select(x => ("csci", (object)x)).ToList(),
        "csc" => (bind.TryGetValue("csci", out var ci) ? d.Cscs.Where(c => c.Csci == ci) : d.Cscs).Select(x => ("csc", (object)x)).ToList(),
        "csu" => (bind.TryGetValue("csc", out var cc) ? ((Csc)cc).Csus : d.Csus).Select(x => ("csu", (object)x)).ToList(),
        "ieir_ext" => d.Ieirs.Where(x => x.Kind == "external").Select(x => ("ieir", (object)x)).ToList(),
        "ieir_int" => d.Ieirs.Where(x => x.Kind == "internal").Select(x => ("ieir", (object)x)).ToList(),
        "ieir_user" => d.Ieirs.Where(x => x.Kind == "user").Select(x => ("ieir", (object)x)).ToList(),
        "u" => (bind.TryGetValue("ieir", out var ie) ? ((Ieir)ie).Items : d.UItems).Select(x => ("u", (object)x)).ToList(),
        _ => null,
    };

    static void Emit(JsonObject n, Dictionary<string, object> bind, Dictionary<string, string> vars, List<Expected> res, bool fromRepeat)
    {
        string? num = n.Str("number");
        string title = n.Str("title") ?? "";
        var e = new Expected
        {
            Number = num == null ? null : Subst(num, bind, vars),
            TitlePattern = Subst(title, bind, vars),
            Required = n.Bool("required", true),
            Open = n.Bool("open"),
            FromRepeat = fromRepeat,
            NodeId = n.Str("id") ?? num ?? title,
            Elements = n["elements"] as JsonArray,
            MustList = n.StrList("must_list"),
            Bind = bind, Vars = vars,
        };
        e.Level = (int)(JsonExt.Num(n["level"]) ?? (e.Number?.Split('.').Length ?? 1));
        res.Add(e);
    }

    static readonly Regex Var = new(@"\{([a-z_]+)(?:\.([a-z_]+))?\}");

    /// <summary>{k}, {csu.id}, {ieir.ie} 같은 자리표시를 채운다. 모르는 자리표시는 그대로 둔다.</summary>
    public static string Subst(string s, Dictionary<string, object> bind, Dictionary<string, string> vars, Dictionary<string, string>? extra = null)
    {
        return Var.Replace(s, m =>
        {
            string a = m.Groups[1].Value, f = m.Groups[2].Value;
            if (f.Length == 0)
            {
                if (extra != null && extra.TryGetValue(a, out var ev)) return ev;
                if (vars.TryGetValue(a, out var vv)) return vv;
                if (bind.TryGetValue(a, out var o)) return PrimaryId(o);
                return m.Value;
            }
            if (!bind.TryGetValue(a, out var obj)) return m.Value;
            JsonObject j = obj switch { Csci x => x.Json, Csc x => x.Json, Csu x => x.Json, Ieir x => x.Json, UItem x => x.Json, _ => new JsonObject() };
            if (obj is Ieir ie && ie.Subs.TryGetValue(f, out var sub)) return sub;
            if (f == "ieir" && obj is Ieir ie2) return ie2.Id;
            return j.Str(f) ?? m.Value;
        });
    }

    static string PrimaryId(object o) => o switch { Csci x => x.Id, Csc x => x.Id, Csu x => x.Id, Ieir x => x.Id, UItem x => x.U, _ => o.ToString() ?? "" };
}
