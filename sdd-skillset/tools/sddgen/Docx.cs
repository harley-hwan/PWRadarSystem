using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

namespace SddGen;

class DocWriter
{
    public const int TextW = 8789;   // A4 - 25/25 mm margins - 5 mm gutter, in twips
    public const int TblW = 8640;
    readonly StringBuilder body = new();
    readonly WordprocessingDocument doc;
    readonly MainDocumentPart main;
    int picId = 1;
    int bookmarkId = 1;
    public Dictionary<string, string> Refs = new();
    public string DocNo = "";
    public string Version = "Ver 1.0";
    public string System = "";
    public string Title = "소프트웨어설계기술서", Org = "";

    public DocWriter(string path)
    {
        doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        main = doc.AddMainDocumentPart();
    }

    // ------------------------------------------------------------------ text
    public static string Esc(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    string ResolveRefs(string s) => Regex.Replace(s, @"\[\[([^\]]+)\]\]", m => Refs.TryGetValue(m.Groups[1].Value, out var v) ? v : "??" + m.Groups[1].Value);

    /// Inline markup: **bold**, `code`, \t.
    public string Runs(string text, string rpr = "")
    {
        text = ResolveRefs(text);
        var sb = new StringBuilder();
        bool bold = false, code = false;
        var cur = new StringBuilder();
        void Flush()
        {
            if (cur.Length == 0) return;
            string r = rpr;
            if (bold) r += "<w:b/><w:bCs/>";
            if (code) r = "<w:rFonts w:ascii=\"Consolas\" w:hAnsi=\"Consolas\" w:cs=\"Consolas\"/>" + r + "<w:spacing w:val=\"-4\"/>";
            var parts = cur.ToString().Split('\t');
            for (int k = 0; k < parts.Length; k++)
            {
                if (k > 0) sb.Append($"<w:r>{(r.Length > 0 ? $"<w:rPr>{r}</w:rPr>" : "")}<w:tab/></w:r>");
                if (parts[k].Length == 0) continue;
                sb.Append($"<w:r>{(r.Length > 0 ? $"<w:rPr>{r}</w:rPr>" : "")}<w:t xml:space=\"preserve\">{Esc(parts[k])}</w:t></w:r>");
            }
            cur.Clear();
        }
        for (int i = 0; i < text.Length; i++)
        {
            if (!code && i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*') { Flush(); bold = !bold; i++; continue; }
            if (text[i] == '`') { Flush(); code = !code; continue; }
            cur.Append(text[i]);
        }
        Flush();
        return sb.ToString();
    }

    public void Raw(string xml) => body.Append(xml);

    public void P(string style, string text, string ppr = "", string rpr = "")
        => body.Append($"<w:p><w:pPr><w:pStyle w:val=\"{style}\"/>{ppr}</w:pPr>{Runs(text, rpr)}</w:p>");

    public void Heading(int level, string text, bool noBreak = false)
    {
        string ppr = noBreak && level == 1 ? "<w:pageBreakBefore w:val=\"0\"/>" : "";
        int id = bookmarkId++;
        body.Append($"<w:p><w:pPr><w:pStyle w:val=\"Heading{level}\"/>{ppr}</w:pPr><w:bookmarkStart w:id=\"{id}\" w:name=\"_Toc{100000 + id}\"/>{Runs(text)}<w:bookmarkEnd w:id=\"{id}\"/></w:p>");
    }

    static readonly string[] Marks = { "", "○", "-", "·" };
    public void Bullet(int level, string text)
        => body.Append($"<w:p><w:pPr><w:pStyle w:val=\"Bullet{level}\"/></w:pPr>{Runs(Marks[level] + "\t" + text)}</w:p>");

    public void Note(string text) => P("NoteText", text);
    public void Equation(string text) => P("Equation", text);

    public void Caption(string kind, int num, string text, bool table)
    {
        string style = table ? "Caption" : "FigCaption";
        body.Append($"<w:p><w:pPr><w:pStyle w:val=\"{style}\"/></w:pPr>{Runs(kind + " ")}" +
                    $"<w:fldSimple w:instr=\" SEQ {kind} \\* ARABIC \"><w:r><w:t>{num}</w:t></w:r></w:fldSimple>{Runs(". " + text)}</w:p>");
    }

    public void PageBreak() => body.Append("<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>");

    public void Code(List<string> lines)
    {
        foreach (var l in lines)
            body.Append($"<w:p><w:pPr><w:pStyle w:val=\"Code\"/></w:pPr>{(l.Length == 0 ? "" : $"<w:r><w:t xml:space=\"preserve\">{Esc(l)}</w:t></w:r>")}</w:p>");
        body.Append("<w:p><w:pPr><w:pStyle w:val=\"Body\"/><w:spacing w:after=\"0\" w:line=\"120\" w:lineRule=\"auto\"/></w:pPr></w:p>");
    }

    public void Box(List<string> lines)
    {
        var sb = new StringBuilder();
        sb.Append($"<w:tbl><w:tblPr><w:tblW w:w=\"{TblW}\" w:type=\"dxa\"/><w:jc w:val=\"center\"/>");
        sb.Append("<w:tblBorders><w:top w:val=\"single\" w:sz=\"6\" w:color=\"595959\"/><w:left w:val=\"single\" w:sz=\"6\" w:color=\"595959\"/><w:bottom w:val=\"single\" w:sz=\"6\" w:color=\"595959\"/><w:right w:val=\"single\" w:sz=\"6\" w:color=\"595959\"/></w:tblBorders>");
        sb.Append("<w:tblLayout w:type=\"fixed\"/><w:tblCellMar><w:top w:w=\"85\" w:type=\"dxa\"/><w:left w:w=\"142\" w:type=\"dxa\"/><w:bottom w:w=\"85\" w:type=\"dxa\"/><w:right w:w=\"142\" w:type=\"dxa\"/></w:tblCellMar></w:tblPr>");
        sb.Append($"<w:tblGrid><w:gridCol w:w=\"{TblW}\"/></w:tblGrid><w:tr><w:tc><w:tcPr><w:tcW w:w=\"{TblW}\" w:type=\"dxa\"/><w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"F7F9FC\"/></w:tcPr>");
        foreach (var l in lines) sb.Append(CellPara("BoxText", l, false));
        sb.Append("</w:tc></w:tr></w:tbl>");
        body.Append(sb);
        Spacer();
    }

    void Spacer() => body.Append("<w:p><w:pPr><w:pStyle w:val=\"Body\"/><w:spacing w:before=\"0\" w:after=\"0\" w:line=\"160\" w:lineRule=\"auto\"/></w:pPr></w:p>");

    // ---------------------------------------------------------------- images
    public void Image(string png, double widthMm, bool keepNext = true)
    {
        int pxW, pxH; float dpi;
        using (var im = global::System.Drawing.Image.FromFile(png)) { pxW = im.Width; pxH = im.Height; dpi = im.HorizontalResolution; }
        double natural = pxW / (double)dpi * 25.4;
        double w = widthMm > 0 ? widthMm : Math.Min(natural, 152.0);
        double h = w * pxH / pxW;
        if (h > 215) { w *= 215 / h; h = 215; }
        long cx = (long)(w * 36000), cy = (long)(h * 36000);
        var ip = main.AddImagePart(ImagePartType.Png);
        using (var fs = File.OpenRead(png)) ip.FeedData(fs);
        string rid = main.GetIdOfPart(ip);
        int id = picId++;
        string kn = keepNext ? "<w:keepNext/>" : "";
        body.Append($"<w:p><w:pPr><w:pStyle w:val=\"Figure\"/>{kn}</w:pPr><w:r><w:drawing><wp:inline distT=\"0\" distB=\"0\" distL=\"0\" distR=\"0\"><wp:extent cx=\"{cx}\" cy=\"{cy}\"/>" +
            $"<wp:docPr id=\"{id}\" name=\"그림 {id}\"/><wp:cNvGraphicFramePr><a:graphicFrameLocks noChangeAspect=\"1\"/></wp:cNvGraphicFramePr>" +
            "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><pic:pic>" +
            $"<pic:nvPicPr><pic:cNvPr id=\"{id}\" name=\"fig{id}.png\"/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill><a:blip r:embed=\"{rid}\"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>" +
            $"<pic:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{cx}\" cy=\"{cy}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:ln w=\"6350\"><a:solidFill><a:srgbClr val=\"BFBFBF\"/></a:solidFill></a:ln></pic:spPr>" +
            "</pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>");
    }

    // ---------------------------------------------------------------- tables
    static readonly Regex Step = new(@"^(\d+)(\.\d+)*\s");

    string CellPara(string style, string seg, bool center)
    {
        string t = seg.TrimEnd();
        string lead = t.Substring(0, t.Length - t.TrimStart().Length);
        t = t.Trim();
        string ppr = center ? "<w:jc w:val=\"center\"/>" : "";
        string text = t;
        if (t.StartsWith("○ ") || t.StartsWith("● ")) { ppr = "<w:ind w:left=\"227\" w:hanging=\"227\"/>"; text = t.Substring(0, 1) + "\t" + t.Substring(2); }
        else if (t.StartsWith("- ")) { ppr = "<w:ind w:left=\"397\" w:hanging=\"170\"/>"; text = "-\t" + t.Substring(2); }
        else if (t.StartsWith("· ") || t.StartsWith("• ")) { ppr = "<w:ind w:left=\"510\" w:hanging=\"170\"/>"; text = "·\t" + t.Substring(2); }
        else if (!center)
        {
            var m = Step.Match(t);
            if (m.Success)
            {
                int depth = t.Substring(0, m.Length).Count(ch => ch == '.') + (lead.Length >= 2 && !t.Substring(0, m.Length).Contains('.') ? 1 : 0);
                int left = 227 + depth * 255;
                ppr = $"<w:ind w:left=\"{left}\" w:hanging=\"227\"/>";
                if (depth > 0) ppr = $"<w:ind w:left=\"{left + 170}\" w:hanging=\"397\"/>";
                text = t.Substring(0, m.Length).TrimEnd() + "\t" + t.Substring(m.Length);
            }
        }
        return $"<w:p><w:pPr><w:pStyle w:val=\"{style}\"/>{ppr}</w:pPr>{Runs(text)}</w:p>";
    }

    static int VisLen(string s) => Regex.Replace(s, @"<br>|\*\*|`", "").Length;

    public void Table(Block b)
    {
        var rows = b.Rows;
        int nc = rows.Max(r => r.Count);
        foreach (var r in rows) while (r.Count < nc) r.Add("");
        int nr = rows.Count;

        // column widths
        double[] pct = new double[nc];
        if (b.Widths != null && b.Widths.Length == nc) for (int c = 0; c < nc; c++) pct[c] = b.Widths[c];
        else
        {
            if (b.Widths != null) Console.Error.WriteLine($"WARN {b.Src}: w= 열 수({b.Widths.Length}) != 표 열 수({nc})");
            for (int c = 0; c < nc; c++)
            {
                double m = 3;
                for (int r = 0; r < nr; r++)
                {
                    string s = rows[r][c]; if (s == "^^" || s == "<<") continue;
                    int longest = s.Split("<br>").Max(x => VisLen(x));
                    m = Math.Max(m, Math.Min(longest, 46));
                }
                pct[c] = m;
            }
        }
        double sum = pct.Sum();
        int[] tw = pct.Select(p => (int)Math.Round(TblW * p / sum)).ToArray();

        // per-column alignment (centre narrow columns)
        bool[] centerCol = new bool[nc];
        for (int c = 0; c < nc; c++)
        {
            int mx = 0;
            for (int r = b.HeaderRows; r < nr; r++) { string s = rows[r][c]; if (s == "^^" || s == "<<") continue; mx = Math.Max(mx, VisLen(s)); }
            centerCol[c] = b.Kv ? (c % 2 == 0) : mx <= 9;
        }

        var sb = new StringBuilder();
        sb.Append($"<w:tbl><w:tblPr><w:tblW w:w=\"{tw.Sum()}\" w:type=\"dxa\"/><w:jc w:val=\"center\"/>");
        sb.Append("<w:tblBorders><w:top w:val=\"single\" w:sz=\"8\" w:color=\"000000\"/><w:left w:val=\"single\" w:sz=\"8\" w:color=\"000000\"/><w:bottom w:val=\"single\" w:sz=\"8\" w:color=\"000000\"/><w:right w:val=\"single\" w:sz=\"8\" w:color=\"000000\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"000000\"/><w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"000000\"/></w:tblBorders>");
        sb.Append("<w:tblLayout w:type=\"fixed\"/><w:tblCellMar><w:top w:w=\"40\" w:type=\"dxa\"/><w:left w:w=\"85\" w:type=\"dxa\"/><w:bottom w:w=\"40\" w:type=\"dxa\"/><w:right w:w=\"85\" w:type=\"dxa\"/></w:tblCellMar><w:tblLook w:val=\"04A0\" w:firstRow=\"1\" w:lastRow=\"0\" w:firstColumn=\"0\" w:lastColumn=\"0\" w:noHBand=\"1\" w:noVBand=\"1\"/></w:tblPr><w:tblGrid>");
        foreach (var w in tw) sb.Append($"<w:gridCol w:w=\"{w}\"/>");
        sb.Append("</w:tblGrid>");
        for (int r = 0; r < nr; r++)
        {
            bool head = r < b.HeaderRows;
            sb.Append("<w:tr>");
            if (head) sb.Append("<w:trPr><w:tblHeader/><w:cantSplit/></w:trPr>");
            else if (b.RowHeight > 0) sb.Append($"<w:trPr><w:cantSplit/><w:trHeight w:val=\"{b.RowHeight}\" w:hRule=\"atLeast\"/></w:trPr>");
            for (int c = 0; c < nc; c++)
            {
                string s = rows[r][c];
                if (s == "<<") continue;
                int span = 1; while (c + span < nc && rows[r][c + span] == "<<") span++;
                int w = 0; for (int k = c; k < c + span; k++) w += tw[k];
                bool cont = s == "^^";
                bool restart = !cont && r + 1 < nr && rows[r + 1][c] == "^^";
                bool mark = s.StartsWith("## ");
                if (mark) s = s.Substring(3);
                bool key = (b.Kv && c % 2 == 0) || mark;
                string fill = head ? "D9D9D9" : key ? "EDEDED" : null;
                sb.Append($"<w:tc><w:tcPr><w:tcW w:w=\"{w}\" w:type=\"dxa\"/>");
                if (span > 1) sb.Append($"<w:gridSpan w:val=\"{span}\"/>");
                if (cont) sb.Append("<w:vMerge/>"); else if (restart) sb.Append("<w:vMerge w:val=\"restart\"/>");
                if (fill != null) sb.Append($"<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"{fill}\"/>");
                sb.Append("<w:vAlign w:val=\"center\"/></w:tcPr>");
                if (cont) sb.Append("<w:p><w:pPr><w:pStyle w:val=\"TableText\"/></w:pPr></w:p>");
                else
                {
                    string style = head ? "TableHead" : key ? "TableKey" : "TableText";
                    bool center = head || key || (span == 1 && centerCol[c]) || (span > 1 && VisLen(s) <= 12);
                    foreach (var seg in s.Split("<br>")) sb.Append(CellPara(style, seg, center && !(seg.TrimStart().StartsWith("○ ") || seg.TrimStart().StartsWith("- "))));
                }
                sb.Append("</w:tc>");
            }
            sb.Append("</w:tr>");
        }
        sb.Append("</w:tbl>");
        body.Append(sb);
        Spacer();
    }

    // ----------------------------------------------------------------- TOC
    public void TocField(string instr, List<(string style, string text)> entries)
    {
        if (entries.Count == 0) entries = new() { ("TOC1", "(필드 갱신 필요)") };
        for (int k = 0; k < entries.Count; k++)
        {
            var (style, text) = entries[k];
            body.Append($"<w:p><w:pPr><w:pStyle w:val=\"{style}\"/></w:pPr>");
            if (k == 0) body.Append($"<w:r><w:fldChar w:fldCharType=\"begin\" w:dirty=\"true\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> {Esc(instr)} </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>");
            body.Append($"<w:r><w:t xml:space=\"preserve\">{Esc(text)}</w:t></w:r><w:r><w:tab/></w:r>");
            if (k == entries.Count - 1) body.Append("<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>");
            body.Append("</w:p>");
        }
    }

    // ------------------------------------------------------------- sections
    const string PgSz = "<w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1984\" w:right=\"1417\" w:bottom=\"1417\" w:left=\"1417\" w:header=\"1417\" w:footer=\"851\" w:gutter=\"283\"/>";

    public void SectionBreakFront()
        => body.Append($"<w:p><w:pPr><w:sectPr><w:type w:val=\"nextPage\"/>{PgSz}<w:cols w:space=\"425\"/><w:docGrid w:linePitch=\"360\"/></w:sectPr></w:pPr></w:p>");

    public void Save()
    {
        var styles = main.AddNewPart<StyleDefinitionsPart>();
        Feed(styles, Styles.Xml);
        var settings = main.AddNewPart<DocumentSettingsPart>();
        Feed(settings, Styles.Settings);
        var hdr = main.AddNewPart<HeaderPart>();
        Feed(hdr, $"<w:hdr {Styles.Ns}><w:p><w:pPr><w:pStyle w:val=\"Header\"/></w:pPr><w:r><w:t>{Esc(System)}</w:t></w:r><w:r><w:tab/></w:r><w:r><w:t>{Esc(Title)}(SDD)</w:t></w:r></w:p></w:hdr>");
        var ftr = main.AddNewPart<FooterPart>();
        Feed(ftr, $"<w:ftr {Styles.Ns}><w:p><w:pPr><w:pStyle w:val=\"Footer\"/></w:pPr><w:r><w:t>{Esc(DocNo)}</w:t></w:r><w:r><w:tab/></w:r><w:r><w:t xml:space=\"preserve\">- </w:t></w:r>" +
                   "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> PAGE </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:t>1</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>" +
                   $"<w:r><w:t xml:space=\"preserve\"> -</w:t></w:r><w:r><w:tab/></w:r><w:r><w:t>{Esc(Version)}</w:t></w:r></w:p></w:ftr>");
        string sect = $"<w:sectPr><w:headerReference w:type=\"default\" r:id=\"{main.GetIdOfPart(hdr)}\"/><w:footerReference w:type=\"default\" r:id=\"{main.GetIdOfPart(ftr)}\"/>{PgSz}<w:pgNumType w:start=\"1\"/><w:cols w:space=\"425\"/><w:docGrid w:linePitch=\"360\"/></w:sectPr>";
        string xml = $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:document {Styles.Ns}><w:body>{body}{sect}</w:body></w:document>";
        Feed(main, xml);
        doc.PackageProperties.Title = $"{System} {Title}(SDD)".Trim();
        doc.PackageProperties.Subject = "Software Design Description";
        doc.PackageProperties.Creator = Org.Length > 0 ? Org : System;
        doc.PackageProperties.Created = DateTime.Now;
        doc.Dispose();
    }

    static void Feed(OpenXmlPart part, string xml)
    {
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        part.FeedData(ms);
    }
}
