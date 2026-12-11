using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SddCheck;

public sealed partial class Verifier
{
    void CheckStructure()
    {
        var headings = Blocks.Where(b => b.Kind == BK.Heading).ToList();
        foreach (var h in headings)
            if (h.Level <= 4 && h.Text.Length > 70) Add("V-STR-09", Severity.Warning, h, h.Line, $"차례에 들어가는 제목이 {h.Text.Length}자(70자 초과)");

        // 범위 표기: "4.1.5.1"은 그 절과 하위 절 전체, "3.2="는 그 제목만(하위 절은 다른 작성 단위). 쉼표로 여러 개.
        var scopes = (opt.Scope ?? headings.FirstOrDefault(h => h.Number != null)?.Number ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => (n: s.TrimEnd('='), exact: s.EndsWith('='))).ToList();
        bool InScope(string? num) => num != null && scopes.Any(s => num == s.n || (!s.exact && num.StartsWith(s.n + ".")));
        string? scope = scopes.Count > 0 ? scopes[0].n : null;
        if (unit && scope != null)
            foreach (var h in headings)
                if (!InScope(h.Number))
                    Add("V-STR-11", Severity.Error, h, h.Line, $"요청 범위({opt.Scope ?? scope}) 밖의 제목: {h.Text}");

        if (ws.Spec == null) return;
        var warn = new List<Finding>();
        Outline = SddCheck.Outline.Expand(ws.Spec, ws.Design, warn);
        F.AddRange(warn);
        var outline = Outline;
        if (unit) outline = scope == null ? new() : outline.Where(e => InScope(e.Number)).ToList();

        if (unit && scope != null)
        {
            var first = headings.FirstOrDefault();
            var want = outline.FirstOrDefault(e => e.Number == scope);
            if (first == null) Add("V-STR-11", Severity.Error, Docs[0].Name, 1, "원고에 제목이 없음", want?.Display);
            else if (want != null && (first.Number != scope || !want.TitleMatches(first.Title, ignoreSpaces: true)))
                Add("V-STR-11", Severity.Error, first, first.Line, $"첫 제목이 요청한 제목과 다름: {first.Text}", want.Display);
        }

        var byNum = new Dictionary<string, Block>();
        foreach (var h in headings) if (h.Number != null) byNum.TryAdd(h.Number, h);
        var expByNum = new Dictionary<string, Expected>();
        foreach (var e in outline) if (e.Number != null) expByNum.TryAdd(e.Number, e);

        foreach (var e in outline)
        {
            Block? a = null;
            if (e.Number != null)
            {
                // 번호가 같으면 제목이 달라도 그 절로 보고(V-STR-10) 하위 표·CSU 문맥 검사를 이어 간다
                if (byNum.TryGetValue(e.Number, out a) && !e.TitleMatches(a.Title))
                {
                    if (e.TitleMatches(a.Title, ignoreSpaces: true))
                        Add("V-STR-10", Severity.Warning, a, a.Line, $"제목의 띄어쓰기가 템플릿·설계 지도와 다름: {a.Text}", e.Display);
                    else
                        Add("V-STR-10", Severity.Error, a, a.Line, $"제목이 템플릿·설계 지도와 다름: {a.Text}", e.Display);
                }
            }
            else
            {
                a = headings.FirstOrDefault(h => h.Number == null && h.Level == e.Level && e.TitleMatches(h.Title))
                    ?? headings.FirstOrDefault(h => h.Number == null && h.Level == e.Level && e.TitleMatches(h.Title, ignoreSpaces: true));
                if (a != null && !e.TitleMatches(a.Title))
                    Add("V-STR-10", Severity.Warning, a, a.Line, $"제목의 띄어쓰기가 템플릿과 다름: {a.Text}", e.Display);
            }
            if (a == null)
            {
                if (e.Required)
                {
                    var (file, line) = Anchor(e, byNum);
                    Add(e.FromRepeat ? "V-STR-05" : "V-STR-01", Severity.Error, file, line, $"절 없음: {e.Display}", e.Display);
                }
                continue;
            }
            e.Actual = a;
            expOf[a] = e;
        }

        // 순서
        int lastIdx = -1;
        foreach (var e in outline.Where(e => e.Actual != null))
        {
            if (e.Actual!.Index < lastIdx) Add("V-STR-02", Severity.Error, e.Actual, e.Actual.Line, $"절 순서가 템플릿과 다름: {e.Actual.Text}");
            else lastIdx = e.Actual.Index;
        }

        // 템플릿에 없는 제목
        foreach (var h in headings)
        {
            if (expOf.ContainsKey(h) || (h.Number != null && expByNum.ContainsKey(h.Number))) continue;
            if (h.Number == null) { if (!unit) Add("V-STR-03", Severity.Warning, h, h.Line, $"템플릿에 없는 제목: {h.Text}"); continue; }
            if (unit && !InScope(h.Number)) continue;      // 범위 밖 제목은 V-STR-11로 이미 알림
            var parts = h.Number.Split('.');
            Expected? anc = null;
            for (int k = parts.Length - 1; k >= 1 && anc == null; k--) expByNum.TryGetValue(string.Join('.', parts.Take(k)), out anc);
            if (anc != null && anc.Open) continue;
            if (unit && anc == null) continue;
            Add("V-STR-03", Severity.Warning, h, h.Line, $"템플릿에 없는 제목: {h.Text}" + (anc != null ? $"(상위 {anc.Number}은 하위 제목을 정하지 않음)" : ""));
        }

        // 필수 표
        foreach (var e in outline.Where(e => e.Actual != null && e.Elements != null))
            foreach (var el in e.Elements!.OfType<JsonObject>())
                CheckElement(e, el);
    }

    (string, int) Anchor(Expected e, Dictionary<string, Block> byNum)
    {
        if (e.Number != null)
        {
            var parts = e.Number.Split('.');
            for (int k = parts.Length - 1; k >= 1; k--)
                if (byNum.TryGetValue(string.Join('.', parts.Take(k)), out var p)) return (p.File, p.Line);
        }
        return Docs.Count > 0 ? (Docs[0].Name, 1) : ("", 0);
    }

    void CheckElement(Expected e, JsonObject el)
    {
        var tables = Subtree(e.Actual!).Where(b => b.Kind == BK.Table).ToList();
        string kind = el.Str("kind") ?? "fill_table";
        string? role = el.Str("role");
        string? capT = el.Str("caption");
        bool required = el.Bool("required", true);
        if (kind is "fixed" or "paragraphs" or "figure" or "code_sample") return;

        if (el["repeat"] is JsonObject rep && rep.Str("per") == "function")
        {
            if (capT == null) return;
            string pat = Regex.Escape(Outline_Subst(capT, e, keepFunc: true)).Replace(Regex.Escape("{func}"), @"(?<func>[A-Za-z_]\w*)");
            // 같은 이름의 함수가 여러 CSU에 있으면 캡션 끝에 "(CSU 식별자)"를 붙여 구분한다(common-mistakes B3)
            var rx = new Regex("^" + pat.Replace(@"\ ", @"\s+") + @"(\s*\([A-Za-z0-9_.-]+\))?$");
            var hits = tables.Select(t => (t, m: rx.Match(Norm(t.Text)))).Where(x => x.t.HasCaption && x.m.Success).ToList();
            int min = (int)(JsonExt.Num(el["min"]) ?? 0);
            if (hits.Count < min) Add("V-STR-07", Severity.Error, e.Actual!, e.Actual!.Line, $"반복 표 '{capT}'가 {hits.Count}개(최소 {min}개)");
            foreach (var (t, m) in hits)
            {
                CheckKeys(t, el, "V-STR-07");
                if (role == "function_detail") CheckFunctionDetail(t, m.Groups["func"].Value, e.Csu);
            }
            return;
        }

        string? cap = capT == null ? null : Outline_Subst(capT, e);
        Block? tb = cap != null
            ? tables.FirstOrDefault(t => t.HasCaption && Norm(t.Text) == Norm(cap))
            : tables.FirstOrDefault(t => LooksLike(t, el));
        if (tb == null)
        {
            if (required) Add("V-STR-04", Severity.Error, e.Actual!, e.Actual!.Line, $"필수 표 없음: {cap ?? DescribeTable(el)} ({e.Display})", cap);
            return;
        }
        switch (kind)
        {
            case "fill_table": CheckHead(tb, el); break;
            case "kv_table": if (el["head"] != null) CheckHead(tb, el, "head"); CheckKeys(tb, el, "V-STR-06"); break;
            case "meta_table": CheckMeta(tb, el); break;
        }
        if (role == "function_list") CheckFunctionList(tb, e.Csu);
    }

    string Outline_Subst(string s, Expected e, bool keepFunc = false)
    {
        var extra = keepFunc ? new Dictionary<string, string> { ["func"] = "{func}" } : null;
        return SddCheck.Outline.Subst(s, e.Bind, e.Vars, extra);
    }

    static string DescribeTable(JsonObject el)
    {
        var cols = el.StrList("columns");
        if (cols.Count == 0) cols = el.StrList("keys");
        return cols.Count > 0 ? $"[{string.Join(" | ", cols)}] 표" : "표";
    }

    static bool LooksLike(Block t, JsonObject el)
    {
        var cols = el.StrList("columns");
        if (cols.Count > 0 && t.HeaderRows > 0) return SameIgnoringSpace(t.Rows[t.HeaderRows - 1].Select(c => c.Text).ToList(), cols);
        var keys = el.StrList("keys");
        if (keys.Count > 0) return t.Rows.Any(r => r.Count > 0 && NoSp(r[0].Text) == NoSp(keys[0]));
        return false;
    }

    void CheckHead(Block t, JsonObject el, string field = "columns")
    {
        List<List<string>> want;
        if (field == "columns" && el["head_rows"] is JsonArray hr) want = hr.OfType<JsonArray>().Select(r => r.Select(x => JsonExt.ScalarText(x) ?? "").ToList()).ToList();
        else want = new() { el.StrList(field) };
        if (want.Count == 0 || want[0].Count == 0) return;
        if (t.HeaderRows != want.Count)
        {
            Add("V-STR-04", Severity.Error, t, t.Line, $"머리행 {t.HeaderRows}줄(템플릿 {want.Count}줄): {t.Text}", string.Join(" / ", want.Select(r => string.Join(" | ", r))));
            return;
        }
        for (int r = 0; r < want.Count; r++)
        {
            var got = t.Rows[r].Select(c => c.Text).ToList();
            if (!SameIgnoringSpace(got, want[r]))
                Add("V-STR-04", Severity.Error, t, t.Rows[r][0].Line, $"머리행이 템플릿과 다름: {string.Join(" | ", got)}", string.Join(" | ", want[r]));
        }
    }

    void CheckKeys(Block t, JsonObject el, string id)
    {
        var want = el.StrList("keys");
        if (want.Count == 0) return;
        var got = new List<string>();
        if (t.Kv) foreach (var r in t.Rows) foreach (var c in r) { if (c.Key) got.Add(c.Text); }
        else foreach (var r in t.Rows.Skip(t.HeaderRows)) if (r.Count > 0 && !r[0].MergeUp) got.Add(r[0].Text);
        // 표 항목 칸의 띄어쓰기는 조판용(예: "처    리")이므로 비교에서 뺀다
        var gotN = got.Select(NoSp).ToList(); var wantN = want.Select(NoSp).ToList();
        if (gotN.SequenceEqual(wantN)) return;
        var missing = want.Where(w => !gotN.Contains(NoSp(w))).ToList();
        var extra = got.Where(g => !wantN.Contains(NoSp(g))).ToList();
        string msg = $"표 항목이 템플릿과 다름: {t.Text}";
        if (missing.Count > 0) msg += $" — 누락 [{string.Join(", ", missing)}]";
        if (extra.Count > 0) msg += $" — 추가 [{string.Join(", ", extra)}]";
        if (missing.Count == 0 && extra.Count == 0) msg += " — 순서 다름";
        Add(id, Severity.Error, t, t.Line, msg, string.Join(", ", want));
    }

    static string NoSp(string s) => Regex.Replace(s, @"\s+", "");

    void CheckMeta(Block t, JsonObject el)
    {
        var wantMeta = el.StrList("meta_keys");
        var cols = el.StrList("columns");
        var metaRows = t.Rows.Where(r => r.Count > 0 && r[0].Key && !r.All(c => c.Key || c.MergeLeft)).ToList();
        var gotMeta = metaRows.Select(r => r[0].Text).ToList();
        if (wantMeta.Count > 0 && !SameIgnoringSpace(gotMeta, wantMeta))
            Add("V-STR-08", Severity.Error, t, t.Line, $"메타 행 항목이 템플릿과 다름: [{string.Join(", ", gotMeta)}]", string.Join(", ", wantMeta));
        if (cols.Count > 0)
        {
            var colRow = t.Rows.FirstOrDefault(r => r.Count == cols.Count && r.All(c => c.Key));
            if (colRow == null || !SameIgnoringSpace(colRow.Select(c => c.Text).ToList(), cols))
                Add("V-STR-08", Severity.Error, t, colRow?[0].Line ?? t.Line, $"요소 머리행이 템플릿과 다름: {(colRow == null ? "없음" : string.Join(" | ", colRow.Select(c => c.Text)))}", string.Join(" | ", cols));
        }
    }

    static bool SameIgnoringSpace(List<string> a, List<string> b) =>
        a.Count == b.Count && a.Zip(b).All(p => NoSp(p.First) == NoSp(p.Second));
}
