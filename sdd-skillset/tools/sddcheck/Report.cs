using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;

namespace SddCheck;

public enum Severity { Error, Warning, Info }

public sealed class Finding(string id, Severity sev, string file, int line, string message)
{
    public string Id = id;
    public Severity Sev = sev;
    public string File = file;
    public int Line = line;
    public string Message = message;
    public string? Expected;
    public string? Suggest;
    public string? Waived;      // 수용 사유

    public Finding With(string? expected = null, string? suggest = null) { Expected = expected; Suggest = suggest; return this; }
    public string SevText => Sev switch { Severity.Error => "error", Severity.Warning => "warning", _ => "info" };
    public override string ToString() => $"{SevText.ToUpperInvariant()} {Id} {File}:{Line} {Message}" + (Suggest != null ? $" (제안: {Suggest})" : "");
}

public sealed record Waiver(string Check, string? File, int? Line, string? Match, string Reason, string By);

public static class Report
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        // 한글·백틱·<>를 그대로 둔다(재작성 요청에 메시지를 그대로 붙이므로 읽기 쉬워야 함). HTML에 넣지 않는다.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static List<Waiver> LoadWaivers(string path)
    {
        var res = new List<Waiver>();
        if (!File.Exists(path)) return res;
        if (Yaml.Load(path) is not JsonArray arr) throw new Exception($"{path}: 목록(- check: …) 형식이어야 함");
        foreach (var n in arr)
        {
            if (n is not JsonObject o) continue;
            string check = o.Str("check") ?? throw new Exception($"{path}: check 없음");
            string reason = o.Str("reason") ?? throw new Exception($"{path}: {check} 수용 사유(reason) 없음");
            string by = o.Str("by") ?? throw new Exception($"{path}: {check} 승인자(by) 없음");
            int? line = o["line"] is JsonValue v && v.TryGetValue<long>(out long l) ? (int)l : null;
            res.Add(new Waiver(check, o.Str("file"), line, o.Str("match"), reason, by));
        }
        return res;
    }

    /// <summary>경고·정보만 수용할 수 있다. 오류 수용 시도는 정보 항목으로 남긴다.</summary>
    public static void ApplyWaivers(List<Finding> fs, List<Waiver> ws)
    {
        var extra = new List<Finding>();
        foreach (var w in ws)
        {
            int hit = 0;
            foreach (var f in fs)
            {
                if (!Matches(w.Check, f.Id)) continue;
                if (w.File != null && !string.Equals(w.File, f.File, StringComparison.OrdinalIgnoreCase)) continue;
                if (w.Line != null && w.Line != f.Line) continue;
                if (w.Match != null && !f.Message.Contains(w.Match)) continue;
                hit++;
                if (f.Sev == Severity.Error) { extra.Add(new Finding("V-WAIVE", Severity.Info, f.File, f.Line, $"오류 {f.Id}는 수용할 수 없음(waivers.yaml 무시)")); continue; }
                f.Waived = $"{w.Reason} ({w.By})";
            }
            if (hit == 0) extra.Add(new Finding("V-WAIVE", Severity.Info, w.File ?? "waivers.yaml", w.Line ?? 0, $"맞는 항목이 없는 수용 기록: {w.Check} {w.Match}"));
        }
        fs.AddRange(extra);
    }

    static bool Matches(string pat, string id) => pat.EndsWith("*") ? id.StartsWith(pat.TrimEnd('*')) : pat == id;

    public static JsonObject Summary(List<Finding> fs, int tbd, int issuesOpen)
    {
        var byCheck = new JsonObject();
        foreach (var g in fs.GroupBy(f => f.Id).OrderBy(g => g.Key)) byCheck[g.Key] = g.Count();
        return new JsonObject
        {
            ["errors"] = fs.Count(f => f.Sev == Severity.Error),
            ["warnings"] = fs.Count(f => f.Sev == Severity.Warning && f.Waived == null),
            ["warnings_waived"] = fs.Count(f => f.Sev == Severity.Warning && f.Waived != null),
            ["infos"] = fs.Count(f => f.Sev == Severity.Info),
            ["tbd"] = tbd,
            ["issues_open"] = issuesOpen,
            ["by_check"] = byCheck,
        };
    }

    public static JsonObject ToJson(List<Finding> fs, JsonObject summary, JsonObject? extra = null)
    {
        var arr = new JsonArray();
        foreach (var f in Sorted(fs))
        {
            var o = new JsonObject { ["id"] = f.Id, ["severity"] = f.SevText, ["file"] = f.File, ["line"] = f.Line, ["message"] = f.Message };
            if (f.Expected != null) o["expected"] = f.Expected;
            if (f.Suggest != null) o["suggest"] = f.Suggest;
            if (f.Waived != null) o["waived"] = f.Waived;
            arr.Add(o);
        }
        var root = new JsonObject { ["summary"] = summary, ["findings"] = arr };
        if (extra != null) foreach (var kv in extra.ToList()) { extra.Remove(kv.Key); root[kv.Key] = kv.Value; }
        return root;
    }

    public static IEnumerable<Finding> Sorted(IEnumerable<Finding> fs) =>
        fs.OrderBy(f => f.Sev).ThenBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line).ThenBy(f => f.Id, StringComparer.Ordinal);

    public static string ToMarkdown(List<Finding> fs, JsonObject s, List<(string Loc, string Text)> tbd, List<string> openIssues, string title, int perCheck = 30)
    {
        var sb = new StringBuilder();
        int errors = (int)s["errors"]!, warns = (int)s["warnings"]!;
        bool pass = errors == 0 && warns == 0 && tbd.Count == 0 && openIssues.Count == 0;
        sb.AppendLine($"# 검증 보고서 — {title}");
        sb.AppendLine();
        sb.AppendLine($"G3 판정: **{(errors > 0 ? "불통과(오류 있음)" : pass ? "통과 조건 충족" : "사람 처리 필요(경고·추후결정·이슈)")}**");
        sb.AppendLine();
        sb.AppendLine("| 오류 | 경고(미처리) | 경고(수용) | 정보 | 추후결정 | 미처리 이슈 |");
        sb.AppendLine("|---|---|---|---|---|---|");
        sb.AppendLine($"| {errors} | {warns} | {s["warnings_waived"]} | {s["infos"]} | {tbd.Count} | {openIssues.Count} |");
        sb.AppendLine();
        sb.AppendLine("## 검사별 건수");
        sb.AppendLine();
        sb.AppendLine("| 검사 | 심각도 | 건수 |");
        sb.AppendLine("|---|---|---|");
        foreach (var g in fs.GroupBy(f => (f.Id, f.Sev)).OrderBy(g => g.Key.Sev).ThenBy(g => g.Key.Id))
            sb.AppendLine($"| {g.Key.Id} | {g.First().SevText} | {g.Count()} |");
        sb.AppendLine();
        sb.AppendLine("## 파일별 상위");
        sb.AppendLine();
        sb.AppendLine("| 파일 | 오류 | 경고 |");
        sb.AppendLine("|---|---|---|");
        foreach (var g in fs.Where(f => f.Sev != Severity.Info && f.Waived == null).GroupBy(f => f.File)
                     .OrderByDescending(g => g.Count(f => f.Sev == Severity.Error)).ThenByDescending(g => g.Count()).Take(15))
            sb.AppendLine($"| {g.Key} | {g.Count(f => f.Sev == Severity.Error)} | {g.Count(f => f.Sev == Severity.Warning)} |");
        foreach (var sev in new[] { Severity.Error, Severity.Warning })
        {
            sb.AppendLine();
            sb.AppendLine(sev == Severity.Error ? "## 오류" : "## 경고(미처리)");
            foreach (var g in fs.Where(f => f.Sev == sev && f.Waived == null).GroupBy(f => f.Id).OrderBy(g => g.Key))
            {
                sb.AppendLine();
                sb.AppendLine($"### {g.Key} ({g.Count()}건)");
                foreach (var f in Sorted(g).Take(perCheck))
                    sb.AppendLine($"- `{f.File}:{f.Line}` {Esc(f.Message)}" + (f.Expected != null ? $" — 기대: {Esc(f.Expected)}" : "") + (f.Suggest != null ? $" — 제안: {Esc(f.Suggest)}" : ""));
                if (g.Count() > perCheck) sb.AppendLine($"- … 외 {g.Count() - perCheck}건(report.json 참조)");
            }
        }
        sb.AppendLine();
        sb.AppendLine("## 추후결정");
        sb.AppendLine();
        if (tbd.Count == 0) sb.AppendLine("없음.");
        foreach (var (loc, text) in tbd) sb.AppendLine($"- `{loc}` {Esc(text)}");
        sb.AppendLine();
        sb.AppendLine("## 미처리 이슈");
        sb.AppendLine();
        if (openIssues.Count == 0) sb.AppendLine("없음.");
        foreach (var x in openIssues) sb.AppendLine($"- {Esc(x)}");
        var waived = fs.Where(f => f.Waived != null).ToList();
        if (waived.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## 수용한 경고");
            sb.AppendLine();
            foreach (var f in Sorted(waived).Take(200)) sb.AppendLine($"- {f.Id} `{f.File}:{f.Line}` {Esc(f.Message)} — {Esc(f.Waived!)}");
        }
        return sb.ToString();
    }

    static string Esc(string s) => s.Replace("|", "\\|").Replace("\n", " ");
}

public static class JsonExt
{
    public static string? Str(this JsonNode? n, string key) => n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v != null ? ScalarText(v) : null;

    public static string? ScalarText(JsonNode? v) => v switch
    {
        null => null,
        JsonValue jv when jv.TryGetValue<string>(out var s) => s,
        JsonValue jv => jv.ToJsonString(),
        _ => v.ToJsonString(),
    };

    public static List<string> StrList(this JsonNode? n, string key)
    {
        if (n is not JsonObject o || !o.TryGetPropertyValue(key, out var v) || v == null) return new();
        if (v is JsonArray a) return a.Select(ScalarText).Where(x => x != null).Select(x => x!).ToList();
        var s = ScalarText(v);
        return s == null ? new() : new() { s };
    }

    public static IEnumerable<JsonObject> Objs(this JsonNode? n, string key) =>
        n is JsonObject o && o[key] is JsonArray a ? a.OfType<JsonObject>() : Enumerable.Empty<JsonObject>();

    public static bool Bool(this JsonNode? n, string key, bool def = false) =>
        n is JsonObject o && o[key] is JsonValue v && v.TryGetValue<bool>(out bool b) ? b : def;

    public static double? Num(JsonNode? v)
    {
        if (v is not JsonValue jv) return null;
        if (jv.TryGetValue<double>(out double d)) return d;
        if (jv.TryGetValue<long>(out long l)) return l;
        if (jv.TryGetValue<int>(out int i)) return i;
        if (jv.TryGetValue<string>(out var s) && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return d;
        return null;
    }
}
