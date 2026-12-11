using System.Text.RegularExpressions;

namespace SddCheck;

public sealed partial class Verifier
{
    static readonly Regex IdRx = new(
        // 경계는 ASCII로만 판정한다(.NET의 \w는 한글도 포함하므로 "II-0002로" 같은 조사 결합을 놓친다)
        @"(?<![A-Za-z0-9_-])(?:D-[A-Z0-9]{2,8}-[A-Z]{2,5}-\d{3}|(?:IE|IEC|IEP|II|IIC|IIP)-\d{4}|U-\d{4}|R-[A-Z0-9]{2,8}-[A-Z]{2,5}-\d{3}|T-[A-Z0-9]{2,8}-[A-Z]{2,4}-\d{2,3})(?![A-Za-z0-9_])");
    static readonly Regex NameRx = new(@"(?<![A-Za-z0-9_])([CU]\d{1,3}) ((?:(?!CSU|CSC|[CU]\d)[^()\[\]|,.:;<>`\n]){1,40}?) (CSU|CSC)(?![A-Za-z0-9_])");

    static string IdKind(string id) => id[0] switch
    {
        'D' => id.Contains("-IEIR-") ? "ieir" : "design",
        'U' => "u",
        'R' => "req",
        'T' => "test",
        _ => id.Substring(0, id.IndexOf('-')).ToLowerInvariant(),
    };

    void CheckIds()
    {
        var d = ws.Design;
        if (d == null) return;

        foreach (var t in Texts)
        {
            foreach (Match m in IdRx.Matches(Inline.StripTags(t.Text)))
            {
                string id = m.Value;
                if (id.Contains("AAA") || id.Contains("XXX")) continue;          // 템플릿 예시값은 V-STY-03
                if (Regex.IsMatch(id, @"-0+$")) continue;                         // 일련번호 0(IE-0000 등)은 형식 설명용 예시
                if (!d.Ids.ContainsKey(id))
                {
                    string kind = IdKind(id);
                    string? sug = d.Ids.Where(kv => kv.Value == kind).Select(kv => kv.Key).OrderBy(k => Workspace.Lev(k, id)).FirstOrDefault();
                    if (sug != null && Workspace.Lev(sug, id) > 3) sug = null;
                    Add("V-ID-01", Severity.Error, t.Block, t.Line, $"설계 지도에 없는 식별자 {id}", null, sug);
                }
            }
            foreach (Match m in NameRx.Matches(Inline.MaskCode(t.Text)))
            {
                string id = m.Groups[1].Value, name = Norm(m.Groups[2].Value), kind = m.Groups[3].Value;
                string? want = kind == "CSU" ? (d.CsuById.TryGetValue(id, out var u) ? u.Name : null) : (d.CscById.TryGetValue(id, out var c) ? c.Name : null);
                if (want == null) continue;
                if (name != Norm(want) && !name.EndsWith(" " + Norm(want)))
                    Add("V-ID-05", Severity.Warning, t.Block, t.Line, $"{id} {kind} 이름이 설계 지도와 다름: '{name}'", want);
            }
        }

        if (Outline == null) return;

        // 목록 절의 식별자 집합(3.1.2, 3.3, 5장, 부록 C 등)
        foreach (var e in Outline.Where(e => e.Actual != null && e.MustList.Count > 0))
        {
            var text = string.Join("\n", Subtree(e.Actual!).SelectMany(BlockTexts).Append(e.Actual!.Text));
            var found = IdRx.Matches(text).Select(m => m.Value).ToHashSet();
            foreach (var what in e.MustList)
            {
                (IEnumerable<string> want, string id) = what switch
                {
                    "design_ids" => (d.Csus.Select(c => c.DesignId), "V-ID-02"),
                    "interface_ids" => (d.Ieirs.Select(i => i.Id), "V-ID-03"),
                    "interface_sub_ids" => (d.Ieirs.SelectMany(i => i.Subs.Values), "V-ID-03"),
                    "u_ids" => (d.UItems.Select(u => u.U), "V-ID-03"),
                    "requirement_ids" => (d.Ids.Where(kv => kv.Value == "req").Select(kv => kv.Key), "V-ID-02"),
                    "test_ids" => (d.Ids.Where(kv => kv.Value == "test").Select(kv => kv.Key), "V-ID-02"),
                    _ => (Enumerable.Empty<string>(), "V-INPUT"),
                };
                if (id == "V-INPUT") { Add("V-INPUT", Severity.Warning, "template_spec.json", 0, $"알 수 없는 must_list '{what}'"); continue; }
                var missing = want.Where(w => !string.IsNullOrEmpty(w) && !found.Contains(w) && !RangeCovers(text, w)).ToList();
                if (missing.Count > 0)
                    Add(id, Severity.Error, e.Actual!, e.Actual!.Line, $"{e.Display} 절에 빠진 식별자 {missing.Count}개: {string.Join(", ", missing.Take(12))}{(missing.Count > 12 ? " …" : "")}");
            }
        }

        // 인터페이스 절 안의 하위 식별자 번호
        foreach (var e in Outline.Where(e => e.Actual != null && e.Ieir != null && e.TitlePattern.Contains(e.Ieir!.Id)))
        {
            var ie = e.Ieir!;
            var allowed = ie.Subs.Values.Concat(ie.Items.Select(u => u.U)).ToHashSet();
            foreach (var b in Subtree(e.Actual!).Prepend(e.Actual!))
                foreach (var s in BlockTexts(b))
                    foreach (Match m in IdRx.Matches(s))
                    {
                        string k = IdKind(m.Value);
                        if (k is "ie" or "iec" or "iep" or "ii" or "iic" or "iip" or "u" && !allowed.Contains(m.Value) && d.Ids.ContainsKey(m.Value))
                            Add("V-ID-04", Severity.Error, b, b.Line, $"{ie.Id} 절에 다른 인터페이스의 식별자 {m.Value}", string.Join(", ", allowed.Order()));
                    }
        }
    }

    /// <summary>"U-0001~0008", "T-PWR-ST-01~21" 같은 범위 표기가 식별자를 포함하는가.</summary>
    static bool RangeCovers(string text, string id)
    {
        var m = Regex.Match(id, @"^(.*-)(\d+)$");
        if (!m.Success) return false;
        string prefix = m.Groups[1].Value; int n = int.Parse(m.Groups[2].Value);
        foreach (Match r in Regex.Matches(text, Regex.Escape(prefix) + @"(\d+)\s*[~∼]\s*(?:" + Regex.Escape(prefix) + @")?(\d+)"))
            if (int.Parse(r.Groups[1].Value) <= n && n <= int.Parse(r.Groups[2].Value)) return true;
        return false;
    }

    static IEnumerable<string> BlockTexts(Block b)
    {
        switch (b.Kind)
        {
            case BK.Table:
                if (b.HasCaption) yield return b.Text;
                foreach (var r in b.Rows) foreach (var c in r) yield return c.Text;
                break;
            case BK.Flow:
                yield return b.Text;
                foreach (var it in b.Items) yield return it.Box + " " + it.Note;
                break;
            case BK.Box: case BK.Code: foreach (var l in b.Lines) yield return l; break;
            default: yield return b.Text; break;
        }
    }
}
