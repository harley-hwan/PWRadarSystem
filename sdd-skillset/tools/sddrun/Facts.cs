using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SddCheck;

namespace SddRun;

/// <summary>코드 색인(20_code)에서 골격·입력 자료에 쓰는 사실을 꺼낸다.</summary>
public sealed class Facts
{
    public readonly Workspace Ws;
    public readonly Design D;
    public readonly JsonObject DesignRaw;
    readonly Dictionary<string, List<string>> callers = new(), callees = new();
    readonly Dictionary<string, List<(string Name, string Path, int Line)>> fields = new();
    readonly Dictionary<string, (string Path, int Line, int End)> structs = new();

    public Facts(Workspace ws)
    {
        Ws = ws;
        D = ws.Design ?? throw new ArgumentException("40_design/design_map.yaml이 없음: 먼저 'sddrun design-draft'로 초안을 만들고 사람이 확정한다(G2)");
        DesignRaw = Yaml.Load(Path.Combine(ws.WorkDir, "40_design", "design_map.yaml")) as JsonObject ?? new JsonObject();
        foreach (var (a, b) in ws.Calls)
        {
            if (a == b) continue;
            Add(callers, b, a); Add(callees, a, b);
        }
        string sym = Path.Combine(ws.WorkDir, "20_code", "symbols.jsonl");
        if (File.Exists(sym))
            foreach (var line in File.ReadLines(sym, Encoding.UTF8))
            {
                if (line.Trim().Length == 0) continue;
                if (JsonNode.Parse(line) is not JsonObject o) continue;
                string kind = o.Str("kind") ?? "", name = o.Str("name") ?? "", path = o.Str("path") ?? "";
                int ln = (int)(JsonExt.Num(o["line"]) ?? 0);
                if (kind == "field" && o.Str("parent") is string p) Add(fields, p, (name, path, ln));
                else if (kind is "struct" or "union" or "class") structs.TryAdd(name, (path, ln, (int)(JsonExt.Num(o["end"]) ?? 0)));
            }
    }

    static void Add<T>(Dictionary<string, List<T>> d, string k, T v) { if (!d.TryGetValue(k, out var l)) d[k] = l = new(); if (!l.Contains(v)) l.Add(v); }

    public List<string> CallersOf(string f) => callers.GetValueOrDefault(f) ?? new();
    public List<string> CalleesOf(string f) => callees.GetValueOrDefault(f) ?? new();

    /// <summary>CSU 파일 안의 정의를 우선한다(플랫폼별 같은 이름 함수).</summary>
    public Sym? Fn(string name, Csu? csu)
    {
        var l = Ws.Functions(name);
        if (l.Count == 0) return null;
        if (csu != null) { var m = l.FirstOrDefault(s => csu.Files.Contains(s.Path)); if (m != null) return m; }
        return l[0];
    }

    public static string TypeOf(Sym s)
    {
        string ret = Regex.Replace(s.Return ?? "", @"\s+", " ").Trim();
        if (ret.Length == 0) ret = s.Kind == "macro_function" ? "매크로" : "-";
        return (s.Static ? "static " : "") + (s.Kind == "inline_function" ? "inline " : "") + ret;
    }

    public int Length(Sym s) => s.End > s.Line ? s.End - s.Line + 1 : 1;

    /// <summary>함수 내역을 쓸 주요 함수: 공개 함수, 다른 CSU가 부르는 함수, 긴 함수.</summary>
    public List<string> MajorFunctions(Csu csu, RunConfig cfg)
    {
        var scored = new List<(string f, int score, Sym s)>();
        foreach (var f in csu.Functions.Distinct())
        {
            var s = Fn(f, csu);
            if (s == null) continue;
            bool exported = !s.Static && s.Kind != "macro_function";
            bool cross = CallersOf(f).Any(c => D.FuncOwner.TryGetValue(c, out var o) && o != csu);
            bool lng = Length(s) >= cfg.LongFunctionLines;
            int score = (exported ? 2 : 0) + (cross ? 2 : 0) + (lng ? 1 : 0);
            scored.Add((f, score, s));
        }
        var pick = scored.Where(x => x.score > 0).OrderByDescending(x => x.score).ThenBy(x => x.s.Line).Take(cfg.MaxMajorFunctions).ToList();
        if (pick.Count == 0 && scored.Count > 0) pick.Add(scored.OrderByDescending(x => Length(x.s)).First());
        return pick.OrderBy(x => x.s.Path, StringComparer.Ordinal).ThenBy(x => x.s.Line).Select(x => x.f).ToList();
    }

    /// <summary>줄 번호를 붙인 소스 발췌.</summary>
    public string Excerpt(string path, int from, int to, int maxLines = 400)
    {
        var lines = Ws.ReadSource(path);
        if (lines == null || from < 1) return "";
        to = Math.Min(Math.Max(to, from), lines.Length);
        if (to - from + 1 > maxLines) to = from + maxLines - 1;
        var sb = new StringBuilder();
        sb.AppendLine($"■ {path} (L{from}-L{to})");
        for (int i = from; i <= to; i++) sb.AppendLine($"{i,6}| {lines[i - 1]}");
        return sb.ToString();
    }

    public string FunctionExcerpt(Sym s, int maxLines = 400)
    {
        // 함수 바로 위 주석도 함께 준다(설계 의도의 근거)
        var lines = Ws.ReadSource(s.Path);
        int from = s.Line;
        if (lines != null)
            while (from > 1 && from - 1 <= lines.Length && Regex.IsMatch(lines[from - 2], @"^\s*(/\*|\*|//|#\s)") && s.Line - from < 30) from--;
        return Excerpt(s.Path, from, s.End > 0 ? s.End : s.Line + 40, maxLines);
    }

    /// <summary>구조체 필드(이름, 형식). 형식은 필드 줄의 앞부분에서 읽는다.</summary>
    public List<(string Name, string Type)> FieldsOf(string structName)
    {
        var res = new List<(string, string)>();
        foreach (var (name, path, line) in fields.GetValueOrDefault(structName) ?? new())
        {
            var src = Ws.ReadSource(path);
            string type = "";
            if (src != null && line >= 1 && line <= src.Length)
            {
                string l = Regex.Replace(src[line - 1], @"/\*.*?\*/|//.*$", "");
                var m = Regex.Match(l, @"^\s*(?<t>[^;{}]*?)\b" + Regex.Escape(name) + @"\b(?<a>\s*(\[[^\]]*\]\s*)*)");
                if (m.Success)
                {
                    type = Regex.Replace(m.Groups["t"].Value, @"\b(const|volatile)\s+", "$1 ").Trim().TrimEnd(',');
                    if (type.Contains(',')) type = type.Split(',')[0].Trim();   // "int a, b;"의 b
                    type += Regex.Replace(m.Groups["a"].Value, @"\s+", "");
                }
            }
            res.Add((name, type.Length > 0 ? type : "-"));
        }
        return res;
    }

    public string StructExcerpt(string name)
    {
        if (!structs.TryGetValue(name, out var s)) return "";
        int end = s.End;
        var src = Ws.ReadSource(s.Path);
        if (end <= s.Line && src != null)
        {
            end = Math.Min(src.Length, s.Line + 30);
            for (int i = s.Line; i <= Math.Min(src.Length, s.Line + 200); i++)
                if (Regex.IsMatch(src[i - 1], @"^\s*}\s*[\w\s,*]*;")) { end = i; break; }
        }
        return Excerpt(s.Path, Math.Max(1, s.Line - 2), end, 200);
    }

    public bool HasStruct(string name) => structs.ContainsKey(name);
}
