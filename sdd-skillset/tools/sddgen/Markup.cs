using System.Text.RegularExpressions;

namespace SddGen;

enum BK { Heading, Para, Bullet, Note, Equation, Table, Flow, Figure, Code, Box, PageBreak }

class Block
{
    public BK Kind;
    public int Level;
    public string Text = "";
    public List<List<string>> Rows = new();
    public int HeaderRows;
    public bool Kv;
    public int[] Widths;
    public string Id;
    public string Img;
    public string FigId;
    public List<string> Lines = new();
    public string Dir = "세로";
    public List<(string box, string note)> Items = new();
    public int Number;
    public string Src = "";
    public double ImgWidthMm;
    public int RowHeight;
    public string FigKey;     // 흐름도 그림 파일 이름(sddcheck와 같은 규칙: id 또는 flow-<캡션 SHA1 8자리>)
}

static class Markup
{
    static readonly Regex SepRow = new(@"^\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?\s*$");
    // 태그 앞 공백도 함께 뗀다("문장 {{F:x}}." → "문장."). 본문의 " .h" 같은 공백은 건드리지 않는다.
    static readonly Regex EvidenceTag = new(@"[ \t]*\{\{[FES]:[^{}]*\}\}");
    public static readonly List<string> Warnings = new();

    /// <summary>근거 태그는 검증용이므로 조립할 때 뗀다(AGENTS.md 2절).</summary>
    public static string StripTags(string s) => EvidenceTag.Replace(s, "").TrimEnd();

    public static List<Block> Parse(string path)
    {
        // @@ISSUES … @@END 블록(사람 검토 목록)은 원고가 아니다
        var raw0 = new List<string>();
        bool inIssues = false;
        foreach (var l in File.ReadAllLines(path, System.Text.Encoding.UTF8))
        {
            string tt = l.Trim();
            if (tt == "@@ISSUES") { inIssues = true; continue; }
            if (tt == "@@END") { inIssues = false; continue; }
            if (!inIssues) raw0.Add(l);
        }
        var rawLines = raw0.ToArray();
        var lines = rawLines.Select(StripTags).ToArray();
        var res = new List<Block>();
        string name = Path.GetFileName(path);
        for (int k = 0; k < lines.Length; k++)
            if (lines[k].Contains("{{LLM")) Warnings.Add($"{name}:{k + 1}: 채우지 않은 {{{{LLM}}}} 자리가 남음");
        int i = 0;
        while (i < lines.Length)
        {
            string raw = lines[i].TrimEnd();
            string t = raw.TrimStart();
            string src = $"{name}:{i + 1}";
            if (t.Length == 0) { i++; continue; }
            if (t.StartsWith("<!--"))
            {
                while (i < lines.Length && !lines[i].Contains("-->")) i++;
                i++; continue;
            }
            if (t.StartsWith("```"))
            {
                string tag = t.Substring(3).Trim();
                var body = new List<string>();
                string rawCaption = null;
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith("```"))
                {
                    body.Add((tag == "flow" ? lines[i] : rawLines[i]).TrimEnd());
                    if (rawLines[i].Trim().StartsWith("캡션:")) rawCaption = rawLines[i].Trim().Substring(3).Trim();
                    i++;
                }
                i++;
                if (tag == "flow")
                {
                    var fb = ParseFlow(body, src);
                    string capText = SplitOpts(rawCaption ?? fb.Text).Item1;
                    fb.FigKey = fb.Id ?? "flow-" + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(capText))).Substring(0, 8).ToLowerInvariant();
                    res.Add(fb);
                }
                else res.Add(new Block { Kind = BK.Code, Lines = body, Src = src });
                continue;
            }
            if (t == "[[pagebreak]]") { res.Add(new Block { Kind = BK.PageBreak, Src = src }); i++; continue; }
            if (t.StartsWith("#"))
            {
                int lv = 0; while (lv < t.Length && t[lv] == '#') lv++;
                res.Add(new Block { Kind = BK.Heading, Level = Math.Min(lv, 6), Text = t.Substring(lv).Trim(), Src = src });
                i++; continue;
            }
            if (t.StartsWith("표:") || t.StartsWith("|"))
            {
                var b = new Block { Kind = BK.Table, Src = src };
                if (t.StartsWith("표:")) { (b.Text, var opt) = SplitOpts(t.Substring(2).Trim()); ApplyOpts(b, opt); i++; }
                while (i < lines.Length && lines[i].TrimStart().StartsWith("|"))
                {
                    string row = lines[i].Trim();
                    if (SepRow.IsMatch(row)) { b.HeaderRows = b.Rows.Count; i++; continue; }
                    b.Rows.Add(SplitRow(row));
                    i++;
                }
                if (b.Kv) b.HeaderRows = 0;
                if (b.Rows.Count == 0) throw new Exception($"{src}: 캡션 뒤에 표가 없음");
                res.Add(b);
                continue;
            }
            if (t.StartsWith("그림:"))
            {
                var b = new Block { Kind = BK.Figure, Src = src };
                (b.Text, var opt) = SplitOpts(t.Substring(3).Trim()); ApplyOpts(b, opt);
                res.Add(b); i++; continue;
            }
            if (t.StartsWith(">"))
            {
                var b = new Block { Kind = BK.Box, Src = src };
                while (i < lines.Length && lines[i].TrimStart().StartsWith(">"))
                {
                    string s = lines[i].TrimStart().Substring(1);
                    if (s.StartsWith(" ")) s = s.Substring(1);
                    b.Lines.Add(s.TrimEnd());
                    i++;
                }
                res.Add(b); continue;
            }
            if (t.StartsWith("$$")) { res.Add(new Block { Kind = BK.Equation, Text = t.Substring(2).Trim(), Src = src }); i++; continue; }
            if (t.StartsWith("○ ") || t.StartsWith("● ")) { res.Add(new Block { Kind = BK.Bullet, Level = 1, Text = t.Substring(2), Src = src }); i++; continue; }
            if (t.StartsWith("- ")) { res.Add(new Block { Kind = BK.Bullet, Level = 2, Text = t.Substring(2), Src = src }); i++; continue; }
            if (t.StartsWith("· ") || t.StartsWith("• ") || t.StartsWith("* ")) { res.Add(new Block { Kind = BK.Bullet, Level = 3, Text = t.Substring(2), Src = src }); i++; continue; }
            if (t.StartsWith("※") || t.StartsWith("＊")) { res.Add(new Block { Kind = BK.Note, Text = t, Src = src }); i++; continue; }
            res.Add(new Block { Kind = BK.Para, Text = t, Src = src });
            i++;
        }
        return res;
    }

    static Block ParseFlow(List<string> body, string src)
    {
        var b = new Block { Kind = BK.Flow, Src = src };
        foreach (var l0 in body)
        {
            var l = l0.Trim();
            if (l.Length == 0) continue;
            if (l.StartsWith("캡션:")) { (b.Text, var opt) = SplitOpts(l.Substring(3).Trim()); ApplyOpts(b, opt); continue; }
            if (l.StartsWith("방향:")) { b.Dir = l.Substring(3).Trim(); continue; }
            int p = IndexOfUnescapedPipe(l);
            if (p >= 0) b.Items.Add((l.Substring(0, p).Trim(), l.Substring(p + 1).Trim()));
            else b.Items.Add((l, ""));
        }
        if (string.IsNullOrEmpty(b.Text)) throw new Exception($"{src}: flow 캡션 없음");
        return b;
    }

    static int IndexOfUnescapedPipe(string s)
    {
        for (int k = 0; k < s.Length; k++) if (s[k] == '|' && (k == 0 || s[k - 1] != '\\')) return k;
        return -1;
    }

    static List<string> SplitRow(string row)
    {
        var cells = new List<string>();
        var cur = new System.Text.StringBuilder();
        for (int k = 0; k < row.Length; k++)
        {
            char c = row[k];
            if (c == '\\' && k + 1 < row.Length && row[k + 1] == '|') { cur.Append('|'); k++; continue; }
            if (c == '|') { cells.Add(cur.ToString()); cur.Clear(); continue; }
            cur.Append(c);
        }
        cells.Add(cur.ToString());
        if (cells.Count > 0 && cells[0].Trim().Length == 0) cells.RemoveAt(0);
        if (cells.Count > 0 && cells[^1].Trim().Length == 0) cells.RemoveAt(cells.Count - 1);
        return cells.Select(x => x.Trim()).ToList();
    }

    static (string, string) SplitOpts(string s)
    {
        var m = Regex.Match(s, @"\{([^{}]*)\}\s*$");
        if (!m.Success) return (s.Trim(), "");
        return (s.Substring(0, m.Index).Trim(), m.Groups[1].Value);
    }

    static void ApplyOpts(Block b, string opt)
    {
        foreach (var tok in opt.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (tok == "kv") b.Kv = true;
            else if (tok.StartsWith("w=")) b.Widths = tok.Substring(2).Split(',').Select(x => int.Parse(x.Trim())).ToArray();
            else if (tok.StartsWith("id=")) b.Id = tok.Substring(3);
            else if (tok.StartsWith("img=")) b.Img = tok.Substring(4);
            else if (tok.StartsWith("fig=")) b.FigId = tok.Substring(4);
            else if (tok.StartsWith("mm=")) b.ImgWidthMm = double.Parse(tok.Substring(3));
            else if (tok.StartsWith("rh=")) b.RowHeight = int.Parse(tok.Substring(3));
        }
    }
}
