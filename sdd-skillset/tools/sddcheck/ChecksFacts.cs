using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SddCheck;

public sealed partial class Verifier
{
    static readonly Regex STag = new(@"^(?<path>[^#]+)#L(?<a>\d+)(?:-L?(?<b>\d+))?$");
    static readonly Regex DefectDecl = new(@"(?<![""“'‘「])알려진 제한사항\s*\(\s*기준선");

    void CheckFacts()
    {
        foreach (var t in Texts)
        {
            if (t.Block.Kind == BK.Heading) continue;
            var tags = Inline.Tag.Matches(t.Text).Cast<Match>().ToList();
            if (tags.Count == 0) { UntaggedNumbers(t); continue; }

            // 태그마다 앞 문장(같은 태그 묶음은 같은 문장)을 찾는다
            int segStart = 0, prevEnd = -1;
            string seg = "";
            foreach (var m in tags)
            {
                bool chained = prevEnd >= 0 && t.Text.Substring(prevEnd, m.Index - prevEnd).Trim().Length == 0;
                if (!chained)
                {
                    string before = t.Text.Substring(segStart, m.Index - segStart);
                    int br = before.LastIndexOf("<br>", StringComparison.Ordinal);
                    if (br >= 0) before = before.Substring(br + 4);
                    var sentences = Regex.Split(before.TrimEnd(), @"(?<=[.。!?])\s+").Where(x => x.Trim().Length > 0).ToList();
                    seg = sentences.Count > 0 ? sentences[^1] : before;
                }
                CheckTag(t, m.Groups[1].Value[0], m.Groups[2].Value.Trim(), seg);
                prevEnd = m.Index + m.Length;
                segStart = prevEnd;
            }
            // 마지막 태그 뒤에 남은 문장의 수치
            string rest = t.Text.Substring(segStart);
            if (rest.Trim().Length > 0) UntaggedNumbers(t, rest);
        }

        // 알려진 제한사항: 확정 결함만
        var bySection = ws.Defects.Where(x => x.Document).SelectMany(x => x.Sections.Select(s => (s, x))).ToList();
        var csuWithDefects = ws.Defects.Where(x => x.Document).Select(x => x.Csu).ToHashSet();
        if (ws.Design != null) foreach (var c in ws.Design.Csus) if (c.KnownDefects.Count > 0) csuWithDefects.Add(c.Id);
        var mentioned = new HashSet<string>();
        var reported = new HashSet<string>();
        foreach (var t in Texts.Where(t => t.Text.Contains("알려진 제한사항")))
        {
            var secs = Ancestors(t.Block.Index).Select(h => h.Number ?? h.Title).ToList();
            foreach (var s in secs) mentioned.Add(s);
            // 기재(선언)만 검사한다: "알려진 제한사항(기준선 …)" 형식, 또는 그 이름의 항목 칸·제목.
            // "C62 CSU의 알려진 제한사항이다", "(알려진 제한사항 참조)" 같은 상호 참조와 따옴표 속 규칙 설명은 제외.
            bool declares = DefectDecl.IsMatch(t.Text) || t.Text.Trim().TrimEnd('.', ':', '*').Trim('*').Trim() == "알려진 제한사항";
            if (!declares) continue;
            var csu = CsuOf(t.Block.Index);
            bool ok = (csu != null && csuWithDefects.Contains(csu.Id)) || secs.Any(s => bySection.Any(p => p.s == s));
            string where = secs.FirstOrDefault() ?? t.Block.File;
            if (!ok && (ws.Defects.Count > 0 || ws.Design != null) && reported.Add(where))
                Add("V-FACT-06", Severity.Error, t.Block, t.Line, $"확정 결함(confirmed_defects.yaml)이 지정되지 않은 절{(csu != null ? $"({csu.Id})" : $"({where})")}에 '알려진 제한사항' 기재");
        }
        if (!unit)
            foreach (var (s, x) in bySection)
                if (!mentioned.Contains(s))
                {
                    var h = Blocks.FirstOrDefault(b => b.Kind == BK.Heading && b.Number == s);
                    Add("V-FACT-07", Severity.Warning, h?.File ?? "confirmed_defects.yaml", h?.Line ?? 0, $"{x.Id}({x.Title})을(를) 기재할 절 {s}에 '알려진 제한사항'이 없음");
                }
    }

    void CheckTag(TextItem t, char kind, string key, string seg)
    {
        if (kind == 'S') { CheckSourceTag(t, key, seg); return; }
        var db = kind == 'F' ? ws.Facts : ws.Evidence;
        bool loaded = kind == 'F' ? ws.HasFacts : ws.HasEvidence;
        if (!db.TryGetValue(key, out var f))
        {
            string? sug = db.Keys.OrderBy(k => Workspace.Lev(k, key)).FirstOrDefault();
            if (sug != null && Workspace.Lev(sug, key) > 4) sug = null;
            Add("V-FACT-01", Severity.Error, t.Block, t.Line, loaded ? $"{(kind == 'F' ? "사실" : "근거")} 키 없음: {key}" : $"{(kind == 'F' ? "facts" : "evidence")}.jsonl이 없어 {key}를 확인할 수 없음", null, sug);
            return;
        }
        if (f.Status == "not_measured" || (kind == 'E' && f.Value == null)) { Add("V-FACT-05", Severity.Error, t.Block, t.Line, $"측정하지 못한 근거 {key} 인용"); return; }
        if (!f.Verified) { Add("V-FACT-01", Severity.Error, t.Block, t.Line, $"검증되지 않은 사실 {key}(verified: false)"); return; }
        var qs = Units.Parse(Inline.Plain(seg));
        if (JsonExt.Num(f.Value) is double v && f.Value is JsonValue)
        {
            if (qs.Count == 0) return;   // 수치 없는 문장(동작 서술)에 붙은 태그
            if (!qs.Any(q => Units.Same(q, v, f.Unit) == true))
            {
                bool anyComparable = qs.Any(q => Units.Same(q, v, f.Unit) != null);
                if (anyComparable)
                    Add("V-FACT-02", Severity.Error, t.Block, t.Line, $"문장 수치({string.Join(", ", qs.Select(q => q.Raw))})가 {key} 값과 다름", $"{JsonExt.ScalarText(f.Value)} {f.Unit}".Trim());
            }
        }
        else if (f.Value is JsonValue sv && sv.TryGetValue<string>(out var str))
        {
            string plain = Norm(Inline.StripTags(seg).Replace("`", "").Replace("**", ""));
            if (plain.Contains(Norm(str), StringComparison.OrdinalIgnoreCase)) return;
            var nums = Units.Parse(str).Select(q => q.Value).ToList();
            if (nums.Count > 0 && nums.All(n => qs.Any(q => Math.Abs(q.Value - n) < 1e-9 * Math.Max(1, Math.Abs(n))))) return;
            Add("V-FACT-02", Severity.Error, t.Block, t.Line, $"문장에 {key} 값 '{str}'(또는 그 수치)이 없음", str);
        }
    }

    void CheckSourceTag(TextItem t, string key, string seg)
    {
        var m = STag.Match(key);
        if (!m.Success) { Add("V-FMT-01", Severity.Error, t.Block, t.Line, $"소스 태그 형식 오류 {{{{S:{key}}}}}(경로#L시작-L끝)"); return; }
        string path = m.Groups["path"].Value.Trim();
        int a = int.Parse(m.Groups["a"].Value), b = m.Groups["b"].Success ? int.Parse(m.Groups["b"].Value) : a;
        if (!ws.HasFiles) return;
        var files = ws.FindFiles(path);
        if (files.Count == 0) { Add("V-FACT-03", Severity.Error, t.Block, t.Line, $"소스 태그의 파일 없음: {path}", null, SuggestFile(path)); return; }
        if (files.Count > 1) { Add("V-FACT-03", Severity.Error, t.Block, t.Line, $"소스 태그 경로가 여러 파일과 맞음: {path}", string.Join(", ", files.Take(5))); return; }
        var fr = ws.Files[files[0]];
        int lines = fr.Lines > 0 ? fr.Lines : ws.ReadSource(files[0])?.Length ?? 0;
        if (a < 1 || b < a || (lines > 0 && b > lines)) { Add("V-FACT-03", Severity.Error, t.Block, t.Line, $"소스 태그 줄 범위 {a}-{b}이(가) 파일({lines}줄) 밖이거나 거꾸로임"); return; }
        var src = ws.ReadSource(files[0]);
        if (src == null) return;
        var idents = Inline.Code.Matches(seg).Select(x => Regex.Match(x.Groups[1].Value, @"[A-Za-z_]\w*").Value).Where(x => x.Length > 2).Distinct().ToList();
        if (idents.Count == 0) return;
        string body = string.Join("\n", src.Skip(a - 1).Take(b - a + 1));
        if (!idents.Any(id => Regex.IsMatch(body, $@"\b{Regex.Escape(id)}\b")))
            Add("V-FACT-08", Severity.Warning, t.Block, t.Line, $"{path}#L{a}-L{b}에 문장의 식별자({string.Join(", ", idents.Take(4))})가 없음");
    }

    void UntaggedNumbers(TextItem t, string? text = null)
    {
        if (t.Block.Kind is BK.Equation or BK.Code or BK.Heading or BK.Flow) return;
        if (t.Row >= 0 && t.Block.HeaderRows > t.Row) return;
        if (t.Row >= 0 && t.Block.Rows[t.Row][t.Col].Key) return;
        var qs = Units.Parse(Inline.Plain(text ?? t.Text)).Where(q => Units.IsPhysical(q.Unit)).ToList();
        if (qs.Count > 0)
            Add("V-FACT-04", Severity.Warning, t.Block, t.Line, $"근거 태그 없는 수치: {string.Join(", ", qs.Take(4).Select(q => q.Raw))}{(qs.Count > 4 ? " …" : "")}");
    }
}
