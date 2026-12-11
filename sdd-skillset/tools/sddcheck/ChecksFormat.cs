using System.Text.RegularExpressions;

namespace SddCheck;

public sealed partial class Verifier
{
    // 이미지는 항상, 링크는 대상이 URL·경로·앵커일 때만(벡터 "[x y](ENU)", 배열 "rx[N](선형)"은 링크가 아님)
    static readonly Regex MdLink = new(@"!\[[^\]\n]*\]\([^)\n]+\)|\[[^\]\n]+\]\((?:https?://|www\.|mailto:|#|\.{0,2}/|[\w./\-]+\.(?:md|html?|png|jpe?g|gif|svg|pdf|docx?|hwpx?)\b)[^)\n]*\)", RegexOptions.IgnoreCase);
    static readonly Regex PtrStars = new(@"[A-Za-z0-9_]\*\*(?=\s*[A-Za-z_(])");
    static readonly Regex Html = new(@"</?(?!br\b)[A-Za-z][A-Za-z0-9]*(\s[^<>]*)?/?>");
    static readonly Regex Emoji = new(@"[\uD83C-\uD83E][\uDC00-\uDFFF]|️");

    void CheckFormat()
    {
        // 인라인 짝, 금지 마크업, 셀 길이
        foreach (var t in Texts)
        {
            string s = t.Text;
            int ticks = s.Count(c => c == '`');
            if (ticks % 2 == 1) Add("V-FMT-01", Severity.Error, t.Block, t.Line, "백틱(`) 짝이 맞지 않음");
            string noCode = Inline.MaskCode(s);
            // 짝이 안 맞으면 C 이중 포인터("PWR_Engine** out")를 빼고 다시 센다
            if (Regex.Matches(noCode, @"\*\*").Count % 2 == 1 && Regex.Matches(PtrStars.Replace(noCode, "_  "), @"\*\*").Count % 2 == 1)
                Add("V-FMT-01", Severity.Error, t.Block, t.Line, "굵게(**) 짝이 맞지 않음");
            int open = Regex.Matches(noCode, @"\{\{").Count, tags = Inline.Tag.Matches(noCode).Count;
            // 골격 채우기 방식(prompts/)의 빈자리가 남은 경우는 따로 알려 재작성 지시를 분명히 한다
            if (Regex.IsMatch(noCode, @"\{\{\s*LLM\b")) Add("V-FMT-01", Severity.Error, t.Block, t.Line, "채우지 않은 {{LLM}} 자리가 남음(내용으로 바꾸거나 근거가 없으면 '추후결정')");
            else if (open != tags) Add("V-FMT-01", Severity.Error, t.Block, t.Line, "근거 태그 형식 오류({{F:키}}, {{E:키}}, {{S:경로#L시작-L끝}} 중 하나여야 함)");
            if (MdLink.IsMatch(noCode)) Add("V-FMT-07", Severity.Error, t.Block, t.Line, "마크다운 링크·이미지 문법");
            var hm = Html.Match(noCode);
            if (hm.Success) Add("V-FMT-07", Severity.Error, t.Block, t.Line, $"HTML 태그 '{hm.Value}'");
            if (Emoji.IsMatch(s)) Add("V-FMT-07", Severity.Error, t.Block, t.Line, "이모지");
            if (t.Row < 0 && t.Block.Kind != BK.Box && noCode.Contains("<br>")) Add("V-FMT-07", Severity.Error, t.Block, t.Line, "<br>은 표 셀 안에서만 씀");
            if (t.Row >= 0)
                foreach (var seg in CellSegments(Inline.StripTags(s)))
                    if (seg.Trim().Length > 200) { Add("V-FMT-08", Severity.Warning, t.Block, t.Line, $"셀 안 문장이 {seg.Trim().Length}자(200자 초과)"); break; }
        }

        // 제목 번호
        List<int>? stack = null;
        var seen = new Dictionary<string, Block>();
        foreach (var b in Blocks.Where(b => b.Kind == BK.Heading))
        {
            if (b.Number == null) { if (b.Level == 1) stack = null; continue; }
            var nums = b.Number.Split('.').Select(int.Parse).ToList();
            if (nums.Count != b.Level) Add("V-FMT-02", Severity.Error, b, b.Line, $"제목 번호 {b.Number}의 마디 수({nums.Count})와 '#' 수({b.Level})가 다름");
            if (seen.TryGetValue(b.Number, out var prev)) Add("V-FMT-10", Severity.Error, b, b.Line, $"제목 번호 {b.Number} 중복(앞: {prev.Loc})");
            else seen[b.Number] = b;
            if (stack != null)
            {
                var exp = new List<int>(stack.Take(nums.Count - 1));
                while (exp.Count < nums.Count - 1) exp.Add(0);
                exp.Add((stack.Count >= nums.Count ? stack[nums.Count - 1] : 0) + 1);
                if (!exp.SequenceEqual(nums))
                    Add("V-FMT-10", Severity.Error, b, b.Line, $"제목 번호 {b.Number}이(가) 이어지지 않음", string.Join('.', exp));
            }
            stack = nums;
        }

        // 표·흐름도
        foreach (var b in Blocks)
        {
            if (b.Kind == BK.Table)
            {
                int nc = b.Rows.Max(r => r.Count);
                var counts = b.Rows.Select(r => r.Count).ToList();
                if (counts.Any(c => c != nc)) Add("V-FMT-03", Severity.Error, b, b.Line, $"행마다 칸 수가 다름({string.Join(",", counts.Distinct())})");
                for (int c = 0; c < b.Rows[0].Count; c++) if (b.Rows[0][c].MergeUp) Add("V-FMT-04", Severity.Error, b, b.Rows[0][c].Line, "첫 행에 ^^(위 셀 병합)");
                foreach (var r in b.Rows) if (r.Count > 0 && r[0].MergeLeft) Add("V-FMT-04", Severity.Error, b, r[0].Line, "첫 열에 <<(왼쪽 셀 병합)");
                if (b.Widths != null)
                {
                    if (b.Widths.Length != nc) Add("V-FMT-05", Severity.Error, b, b.Line, $"w= 값 {b.Widths.Length}개, 열 {nc}개");
                    if (b.Widths.Sum() != 100) Add("V-FMT-05", Severity.Error, b, b.Line, $"w= 합계 {b.Widths.Sum()}(100이어야 함)");
                }
                if (b.HasCaption && b.Text.Length == 0) Add("V-FMT-01", Severity.Error, b, b.Line, "표 캡션이 비어 있음");
            }
            else if (b.Kind == BK.Flow)
            {
                if (!b.HasCaption || b.Text.Length == 0) Add("V-FMT-06", Severity.Error, b, b.Line, "flow 블록에 '캡션:' 없음");
                bool horiz = b.Dir.StartsWith("가로");
                if (!horiz && !b.Dir.StartsWith("세로")) Add("V-FMT-06", Severity.Error, b, b.Line, $"방향 '{b.Dir}'(세로 또는 가로)");
                int lo = 3, hi = horiz ? 7 : 10;
                if (b.Items.Count < lo || b.Items.Count > hi) Add("V-FMT-06", Severity.Error, b, b.Line, $"상자 {b.Items.Count}개({(horiz ? "가로" : "세로")} {lo}~{hi}개)");
                foreach (var it in b.Items)
                    if (it.Box.TrimStart('?', ' ').Length > 40) Add("V-FMT-06", Severity.Warning, b, it.Line, $"상자 문구 {it.Box.Length}자(25자 안팎 권장)");
            }
            else if (b.Kind == BK.Code && b.Lines.Count > 30) Add("V-FMT-08", Severity.Warning, b, b.Line, $"고정폭 블록 {b.Lines.Count}줄(30줄 이내)");
        }
    }
}
