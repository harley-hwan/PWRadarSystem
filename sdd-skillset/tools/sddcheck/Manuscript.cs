using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SddCheck;

public enum BK { Heading, Para, Bullet, Note, Equation, Box, PageBreak, Table, Figure, Flow, Code }

public sealed class Cell
{
    public string Text = "";
    public int Line;
    public bool Key;          // "## " 항목 칸 또는 kv 표의 홀수 열
    public bool MergeUp => Text == "^^";
    public bool MergeLeft => Text == "<<";
}

public sealed class Block
{
    public BK Kind;
    public string File = "";
    public int Line;
    public int EndLine;
    public int Level;                 // 제목 수준, 글머리 수준
    public string Text = "";          // 제목 전체 텍스트, 문단, 캡션
    public string? Number;            // 제목 번호("4.1.2")
    public string Title = "";         // 번호를 뺀 제목
    public List<List<Cell>> Rows = new();
    public int HeaderRows;
    public bool Kv;
    public int[]? Widths;
    public string? FigId, Img, Id;
    public double Mm;
    public string Dir = "세로";
    public List<(string Box, string Note, int Line)> Items = new();
    public List<string> Lines = new();
    public string Options = "";
    public bool HasCaption;
    public int Index;                 // 전체 블록 목록 안의 위치
    public string Loc => $"{File}:{Line}";

    public string FigureKey()
    {
        if (Kind == BK.Flow) return Id ?? "flow-" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Text))).Substring(0, 8).ToLowerInvariant();
        return FigId ?? Img ?? "";
    }
}

public sealed record IssueItem(string Kind, string Text, int Line);

public sealed class Doc
{
    public string Path = "";
    public string Name = "";
    public List<Block> Blocks = new();
    public List<IssueItem> Issues = new();
    public bool IssuesBlock;
    public List<Finding> ParseFindings = new();
}

public static class Manuscript
{
    static readonly Regex SepRow = new(@"^\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?\s*$");
    static readonly Regex HeadNum = new(@"^(\d+(?:\.\d+)*)\.?\s+(.*)$");
    static readonly HashSet<string> KnownOpts = new() { "kv", "w", "fig", "img", "mm", "id" };

    public static Doc ParseFile(string path) => Parse(File.ReadAllText(path, Encoding.UTF8), path);

    public static Doc Parse(string text, string path)
    {
        var doc = new Doc { Path = path, Name = System.IO.Path.GetFileName(path) };
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        string F = doc.Name;
        void Err(string id, int line, string msg, Severity sev = Severity.Error) => doc.ParseFindings.Add(new Finding(id, sev, F, line, msg));

        // @@ISSUES … @@END 블록 분리
        int iss = lines.FindIndex(l => l.Trim() == "@@ISSUES");
        if (iss >= 0)
        {
            doc.IssuesBlock = true;
            int end = lines.FindIndex(iss, l => l.Trim() == "@@END");
            if (end < 0) { Err("V-FMT-01", iss + 1, "@@ISSUES 블록에 @@END가 없음"); end = lines.Count; }
            for (int k = iss + 1; k < end; k++)
            {
                string t = lines[k].Trim();
                if (t.Length == 0) continue;
                if (t.StartsWith("- ")) t = t.Substring(2).Trim();
                var m = Regex.Match(t, @"^\[([^\]]+)\]\s*(.*)$");
                doc.Issues.Add(m.Success ? new IssueItem(m.Groups[1].Value, m.Groups[2].Value, k + 1) : new IssueItem("기타", t, k + 1));
            }
            for (int k = end + 1; k < lines.Count; k++)
                if (lines[k].Trim().Length > 0) { Err("V-FMT-01", k + 1, "@@END 뒤에 내용이 있음"); break; }
            for (int k = iss; k < lines.Count; k++) lines[k] = "";
        }

        // 응답 전체를 코드 펜스로 감쌌는지(V-FMT-09)
        var nonEmpty = lines.Select((l, k) => (l: l.Trim(), k)).Where(x => x.l.Length > 0).ToList();
        if (nonEmpty.Count >= 2 && nonEmpty[0].l.StartsWith("```") && nonEmpty[0].l != "```flow" && nonEmpty[^1].l == "```"
            && lines.Skip(nonEmpty[0].k + 1).Take(nonEmpty[^1].k - nonEmpty[0].k - 1).Any(l => l.TrimStart().StartsWith("#")))
            Err("V-FMT-09", nonEmpty[0].k + 1, "응답 전체가 코드 펜스로 감싸져 있음");

        int i = 0;
        while (i < lines.Count)
        {
            string raw = lines[i].TrimEnd();
            string t = raw.TrimStart();
            int ln = i + 1;
            if (t.Length == 0) { i++; continue; }
            if (t.StartsWith("<!--"))
            {
                int st = i;
                while (i < lines.Count && !lines[i].Contains("-->")) i++;
                if (i >= lines.Count) Err("V-FMT-01", st + 1, "주석(<!--)이 닫히지 않음");
                i++; continue;
            }
            if (t.StartsWith("```"))
            {
                string tag = t.Substring(3).Trim();
                var body = new List<string>();
                int st = i; i++;
                while (i < lines.Count && !lines[i].TrimStart().StartsWith("```")) { body.Add(lines[i].TrimEnd()); i++; }
                if (i >= lines.Count) Err("V-FMT-01", st + 1, "코드 펜스가 닫히지 않음");
                i++;
                if (tag == "flow") doc.Blocks.Add(ParseFlow(body, F, st + 1, doc));
                else
                {
                    if (tag.Length > 0) Err("V-FMT-07", st + 1, $"언어 표시가 있는 코드 펜스(```{tag})는 쓰지 않음", Severity.Warning);
                    doc.Blocks.Add(new Block { Kind = BK.Code, Lines = body, File = F, Line = st + 1, EndLine = i });
                }
                continue;
            }
            if (t == "[[pagebreak]]") { doc.Blocks.Add(new Block { Kind = BK.PageBreak, File = F, Line = ln, EndLine = ln }); i++; continue; }
            if (t.StartsWith("#"))
            {
                int lv = 0; while (lv < t.Length && t[lv] == '#') lv++;
                var b = new Block { Kind = BK.Heading, Level = lv, Text = t.Substring(lv).Trim(), File = F, Line = ln, EndLine = ln };
                if (lv > 6) Err("V-FMT-02", ln, $"제목 수준 {lv}은 6을 넘음");
                if (lv < t.Length && t[lv] != ' ') Err("V-FMT-02", ln, "'#' 뒤에 공백이 없음");
                var m = HeadNum.Match(b.Text);
                if (m.Success) { b.Number = m.Groups[1].Value; b.Title = m.Groups[2].Value.Trim(); }
                else b.Title = b.Text;
                doc.Blocks.Add(b);
                i++; continue;
            }
            if (t.StartsWith("표:") || t.StartsWith("|"))
            {
                var b = new Block { Kind = BK.Table, File = F, Line = ln };
                if (t.StartsWith("표:"))
                {
                    b.HasCaption = true;
                    (b.Text, b.Options) = SplitOpts(t.Substring(2).Trim());
                    ApplyOpts(b, doc);
                    i++;
                }
                bool sepSeen = false;
                while (i < lines.Count && lines[i].TrimStart().StartsWith("|"))
                {
                    string row = lines[i].Trim();
                    if (SepRow.IsMatch(row))
                    {
                        if (sepSeen) Err("V-FMT-03", i + 1, "구분줄(|---|)이 두 번 있음");
                        if (b.Kv) Err("V-FMT-03", i + 1, "kv 표에는 구분줄을 쓰지 않음");
                        sepSeen = true; b.HeaderRows = b.Rows.Count; i++; continue;
                    }
                    if (!row.EndsWith("|") || row.EndsWith("\\|")) Err("V-FMT-03", i + 1, "표 행이 '|'로 끝나지 않음");
                    b.Rows.Add(SplitRow(row, i + 1));
                    i++;
                }
                b.EndLine = i;
                if (b.Kv) b.HeaderRows = 0;
                if (b.Rows.Count == 0) { Err("V-FMT-01", ln, "캡션 뒤에 표가 없음"); i = Math.Max(i, ln); continue; }
                foreach (var r in b.Rows)
                    for (int c = 0; c < r.Count; c++)
                    {
                        if (r[c].Text.StartsWith("## ")) { r[c].Key = true; r[c].Text = r[c].Text.Substring(3).Trim(); }
                        else if (b.Kv && c % 2 == 0 && !r[c].MergeLeft && !r[c].MergeUp) r[c].Key = true;
                    }
                doc.Blocks.Add(b);
                continue;
            }
            if (t.StartsWith("그림:"))
            {
                var b = new Block { Kind = BK.Figure, File = F, Line = ln, EndLine = ln, HasCaption = true };
                (b.Text, b.Options) = SplitOpts(t.Substring(3).Trim());
                ApplyOpts(b, doc);
                if (b.FigId == null && b.Img == null) Err("V-FMT-01", ln, "그림 줄에 {fig=…} 또는 {img=…}가 없음");
                doc.Blocks.Add(b); i++; continue;
            }
            if (t.StartsWith(">"))
            {
                var b = new Block { Kind = BK.Box, File = F, Line = ln };
                while (i < lines.Count && lines[i].TrimStart().StartsWith(">"))
                {
                    string s = lines[i].TrimStart().Substring(1);
                    if (s.StartsWith(" ")) s = s.Substring(1);
                    b.Lines.Add(s.TrimEnd());
                    i++;
                }
                b.EndLine = i; b.Text = string.Join("<br>", b.Lines);
                doc.Blocks.Add(b); continue;
            }
            Block P(BK k, string txt, int lv = 0) => new() { Kind = k, Text = txt, Level = lv, File = F, Line = ln, EndLine = ln };
            if (t.StartsWith("$$")) doc.Blocks.Add(P(BK.Equation, t.Substring(2).Trim()));
            else if (t.StartsWith("○ ") || t.StartsWith("● ")) doc.Blocks.Add(P(BK.Bullet, t.Substring(2), 1));
            else if (t.StartsWith("- ")) doc.Blocks.Add(P(BK.Bullet, t.Substring(2), 2));
            else if (t.StartsWith("· ") || t.StartsWith("• ")) doc.Blocks.Add(P(BK.Bullet, t.Substring(2), 3));
            else if (t.StartsWith("* ")) { Err("V-FMT-07", ln, "마크다운 글머리 '* ' 대신 '· '를 씀", Severity.Warning); doc.Blocks.Add(P(BK.Bullet, t.Substring(2), 3)); }
            else if (t.StartsWith("※") || t.StartsWith("＊")) doc.Blocks.Add(P(BK.Note, t));
            else doc.Blocks.Add(P(BK.Para, t));
            i++;
        }
        return doc;
    }

    static Block ParseFlow(List<string> body, string file, int line, Doc doc)
    {
        var b = new Block { Kind = BK.Flow, File = file, Line = line, EndLine = line + body.Count + 1 };
        for (int k = 0; k < body.Count; k++)
        {
            var l = body[k].Trim();
            int ln = line + 1 + k;
            if (l.Length == 0) continue;
            if (l.StartsWith("캡션:")) { b.HasCaption = true; (b.Text, b.Options) = SplitOpts(l.Substring(3).Trim()); ApplyOpts(b, doc); continue; }
            if (l.StartsWith("방향:")) { b.Dir = l.Substring(3).Trim(); continue; }
            int p = IndexOfUnescapedPipe(l);
            if (p >= 0) b.Items.Add((l.Substring(0, p).Trim(), l.Substring(p + 1).Trim(), ln));
            else b.Items.Add((l, "", ln));
        }
        return b;
    }

    static int IndexOfUnescapedPipe(string s)
    {
        for (int k = 0; k < s.Length; k++) if (s[k] == '|' && (k == 0 || s[k - 1] != '\\')) return k;
        return -1;
    }

    static List<Cell> SplitRow(string row, int line)
    {
        var cells = new List<Cell>();
        var cur = new StringBuilder();
        bool inCode = false;
        for (int k = 0; k < row.Length; k++)
        {
            char c = row[k];
            if (c == '\\' && k + 1 < row.Length && row[k + 1] == '|') { cur.Append('|'); k++; continue; }
            if (c == '`') inCode = !inCode;
            if (c == '|' && !inCode) { cells.Add(new Cell { Text = cur.ToString().Trim(), Line = line }); cur.Clear(); continue; }
            cur.Append(c);
        }
        cells.Add(new Cell { Text = cur.ToString().Trim(), Line = line });
        if (cells.Count > 0 && cells[0].Text.Length == 0) cells.RemoveAt(0);
        if (cells.Count > 0 && cells[^1].Text.Length == 0) cells.RemoveAt(cells.Count - 1);
        return cells;
    }

    static (string, string) SplitOpts(string s)
    {
        var m = Regex.Match(s, @"\{([^{}]*)\}\s*$");
        if (!m.Success || (m.Index > 0 && s[m.Index - 1] == '{')) return (s.Trim(), "");
        return (s.Substring(0, m.Index).Trim(), m.Groups[1].Value.Trim());
    }

    static void ApplyOpts(Block b, Doc doc)
    {
        foreach (var tok in b.Options.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = tok.IndexOf('=');
            string k = eq < 0 ? tok : tok.Substring(0, eq), v = eq < 0 ? "" : tok.Substring(eq + 1);
            if (!KnownOpts.Contains(k)) { doc.ParseFindings.Add(new Finding("V-FMT-01", Severity.Error, b.File, b.Line, $"알 수 없는 옵션 '{tok}'")); continue; }
            try
            {
                switch (k)
                {
                    case "kv": b.Kv = true; break;
                    case "w": b.Widths = v.Split(',').Select(x => int.Parse(x.Trim())).ToArray(); break;
                    case "fig": b.FigId = v; break;
                    case "img": b.Img = v; break;
                    case "id": b.Id = v; break;
                    case "mm": b.Mm = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture); break;
                }
            }
            catch (FormatException) { doc.ParseFindings.Add(new Finding("V-FMT-01", Severity.Error, b.File, b.Line, $"옵션 값 형식 오류 '{tok}'")); }
        }
    }
}

/// <summary>문단·셀 안의 인라인 요소(근거 태그, 코드, 굵게).</summary>
public static class Inline
{
    public static readonly Regex Tag = new(@"\{\{([FES]):([^{}]*)\}\}");
    public static readonly Regex AnyTagLike = new(@"\{\{|\}\}");
    public static readonly Regex Code = new(@"`([^`]+)`");

    public static string StripTags(string s) => Tag.Replace(s, "");
    /// <summary>코드 구간을 같은 길이의 공백으로 바꾼다(위치 유지).</summary>
    public static string MaskCode(string s) => Code.Replace(s, m => new string(' ', m.Length));
    public static string Plain(string s) => MaskCode(StripTags(s)).Replace("**", "");
}
