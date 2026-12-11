using System.Text;
using System.Text.RegularExpressions;

namespace SddRun;

/// <summary>references/chapter-guide-*.md의 절별 "내용" 칸(서술 절 작성 지시).</summary>
public sealed class Guidance
{
    readonly Dictionary<string, string> byId = new();

    public static Guidance Load(string path)
    {
        var g = new Guidance();
        if (!File.Exists(path)) return g;
        int contentCol = -1;
        foreach (var raw in Txt.Read(path).Split('\n'))
        {
            string l = raw.Trim();
            if (!l.StartsWith('|')) { contentCol = -1; continue; }
            var cells = l.Trim('|').Split('|').Select(c => c.Trim()).ToList();
            if (cells.All(c => Regex.IsMatch(c, @"^:?-{3,}:?$"))) continue;
            if (contentCol < 0) { contentCol = cells.IndexOf("내용"); continue; }   // 머리행
            if (contentCol >= cells.Count) continue;
            string first = cells[0], text = cells[contentCol];
            var ch = Regex.Match(first, @"^(\d+)장");
            if (ch.Success) { g.byId.TryAdd(ch.Groups[1].Value, text); continue; }
            foreach (Match m in Regex.Matches(first, @"(?<![\w.])(\d+(?:\.(?:\d+|k|n))*)(?![\w.])"))
                g.byId.TryAdd(m.Groups[1].Value, text);
        }
        return g;
    }

    public bool Has(string nodeId) => byId.ContainsKey(nodeId);
    public string? Get(string nodeId) => byId.GetValueOrDefault(nodeId);
}

/// <summary>퓨샷 예(examples/fewshot-examples.md)와 실수 목록(references/common-mistakes.md).</summary>
public sealed class Library
{
    readonly Dictionary<string, string> fewshot = new(), mistakes = new();
    string mistakesF = "";

    public static Library Load(RunConfig c)
    {
        var lib = new Library();
        string fs = c.Skill("skills", "sdd-section-writer", "examples", "fewshot-examples.md");
        if (File.Exists(fs))
        {
            string? key = null; var sb = new StringBuilder();
            void Flush() { if (key != null) lib.fewshot[key] = sb.ToString().Trim(); sb.Clear(); }
            foreach (var l in Txt.Read(fs).Split('\n'))
            {
                var m = Regex.Match(l, @"^## (예 [^.\s]+)\.");
                if (m.Success) { Flush(); key = m.Groups[1].Value; continue; }
                if (l.StartsWith("## ")) { Flush(); key = null; continue; }
                if (l.Trim() == "---") { Flush(); key = null; continue; }
                if (key != null) sb.AppendLine(l);
            }
            Flush();
        }
        string cm = c.Skill("skills", "sdd-section-writer", "references", "common-mistakes.md");
        if (File.Exists(cm))
        {
            string? key = null; var sb = new StringBuilder();
            void Flush() { if (key != null) lib.mistakes[key] = sb.ToString().Trim(); sb.Clear(); }
            foreach (var l in Txt.Read(cm).Split('\n'))
            {
                var m = Regex.Match(l, @"^### ([A-Z]\d+)\.");
                if (m.Success) { Flush(); key = m.Groups[1].Value; sb.AppendLine(l.Substring(4)); continue; }
                if (l.StartsWith("## F")) { Flush(); key = "F"; sb.AppendLine("출력 형식에서 자주 나오는 실수:"); continue; }
                if (l.StartsWith("## ")) { Flush(); key = null; continue; }
                if (key != null) sb.AppendLine(l);
            }
            Flush();
            lib.mistakesF = lib.mistakes.GetValueOrDefault("F") ?? "";
        }
        return lib;
    }

    static readonly Dictionary<string, string[]> FewshotFor = new()
    {
        ["csc_concept"] = new[] { "예 1" },
        ["csu_detail"] = new[] { "예 2", "예 2-보충" },
        ["interface_int"] = new[] { "예 3" },
        ["interface_ext"] = new[] { "예 4" },
    };

    // prompts/README.md 2.1절 표
    static readonly Dictionary<string, string[]> CautionsFor = new()
    {
        ["csu_detail"] = new[] { "A1", "A5", "B3", "C2", "C3", "C4", "E1", "E2", "E3" },
        ["csc_concept"] = new[] { "C3", "E1", "E2" },
        ["interface_ext"] = new[] { "A1", "A2", "A3", "A4", "B2", "D1", "E2" },
        ["interface_int"] = new[] { "A2", "D1", "E1" },
        ["interface_user"] = new[] { "A1", "B2", "E2" },
        ["narrative"] = new[] { "B2", "E1", "E2", "E3" },
    };

    public string Fewshot(string kind) =>
        FewshotFor.TryGetValue(kind, out var keys) ? string.Join("\n\n", keys.Where(fewshot.ContainsKey).Select(k => fewshot[k])) : "";

    public string Cautions(string kind)
    {
        var keys = CautionsFor.GetValueOrDefault(kind) ?? CautionsFor["narrative"];
        var parts = keys.Where(mistakes.ContainsKey).Select(k => mistakes[k]).ToList();
        if (mistakesF.Length > 0) parts.Add(mistakesF);
        return parts.Count > 0 ? string.Join("\n\n", parts) : "없음";
    }

    /// <summary>
    /// 검사 ID와 오류 문장에 맞는 "바르게" 안내(재작성 요청에 붙임). 한 검사 ID가 여러 실수를 덮으므로(V-FMT-01 등)
    /// 오류 문장과 낱말이 겹치는 항목만 고른다. 맞는 항목이 없으면 안내를 붙이지 않는다(엉뚱한 안내가 더 해롭다).
    /// </summary>
    public string? FixHint(string checkId, string message)
    {
        var words = Regex.Matches(message, @"[가-힣A-Za-z_{}]{2,}").Select(m => m.Value).Where(w => w != checkId).ToHashSet();
        int Score(string text) => words.Count(text.Contains);
        var cands = new List<(int Score, string Hint)>();
        foreach (var (k, v) in mistakes)
        {
            if (k == "F" || !v.Split('\n')[0].Contains(checkId)) continue;
            var line = v.Split('\n').FirstOrDefault(x => x.TrimStart('-', ' ').StartsWith("바르게"));
            if (line != null) cands.Add((Score(v), $"{k}: " + line.Trim().TrimStart('-', ' ')));
        }
        foreach (var row in mistakesF.Split('\n'))
        {
            if (!row.Contains(checkId)) continue;
            var c = row.Trim().Trim('|').Split('|');
            if (c.Length >= 3) cands.Add((Score(c[0]), c[2].Trim()));
        }
        var best = cands.OrderByDescending(x => x.Score).FirstOrDefault();
        return best.Hint != null && (best.Score > 0 || cands.Count == 1 && !mistakesF.Contains(best.Hint)) ? best.Hint : null;
    }
}
