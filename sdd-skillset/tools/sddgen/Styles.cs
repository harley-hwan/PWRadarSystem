namespace SddGen;

static class Styles
{
    public const string Ns =
        "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" " +
        "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" " +
        "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" " +
        "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" " +
        "xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"";

    const string Serif = "<w:rFonts w:ascii=\"Times New Roman\" w:hAnsi=\"Times New Roman\" w:eastAsia=\"바탕\" w:cs=\"Times New Roman\"/>";
    const string Sans = "<w:rFonts w:ascii=\"Arial\" w:hAnsi=\"Arial\" w:eastAsia=\"돋움\" w:cs=\"Arial\"/>";

    static string PStyle(string id, string name, string basedOn, string ppr, string rpr, bool custom = true, int? ui = null, string next = null)
        => $"<w:style w:type=\"paragraph\"{(custom ? " w:customStyle=\"1\"" : "")} w:styleId=\"{id}\"><w:name w:val=\"{name}\"/>" +
           (basedOn != null ? $"<w:basedOn w:val=\"{basedOn}\"/>" : "") + (next != null ? $"<w:next w:val=\"{next}\"/>" : "") +
           (ui.HasValue ? $"<w:uiPriority w:val=\"{ui}\"/>" : "") + "<w:qFormat/>" +
           $"<w:pPr>{ppr}</w:pPr><w:rPr>{rpr}</w:rPr></w:style>";

    static string Heading(int lv, int sz, int before, int after, string extra = "", bool bold = true)
        => PStyle($"Heading{lv}", $"heading {lv}", "Normal",
            $"<w:keepNext/><w:keepLines/>{extra}<w:spacing w:before=\"{before}\" w:after=\"{after}\" w:line=\"276\" w:lineRule=\"auto\"/><w:jc w:val=\"left\"/><w:outlineLvl w:val=\"{lv - 1}\"/>",
            Sans + (bold ? "<w:b/><w:bCs/>" : "") + $"<w:sz w:val=\"{sz}\"/><w:szCs w:val=\"{sz}\"/>", false, 9, "Body");

    static string Toc(int lv, int ind, string rpr = "")
        => PStyle($"TOC{lv}", $"toc {lv}", "Normal",
            $"<w:tabs><w:tab w:val=\"right\" w:leader=\"dot\" w:pos=\"8789\"/></w:tabs><w:spacing w:before=\"{(lv == 1 ? 100 : 0)}\" w:after=\"20\" w:line=\"264\" w:lineRule=\"auto\"/><w:ind w:left=\"{ind}\"/>",
            rpr + "<w:sz w:val=\"20\"/>", false, 39, "Normal");

    public static readonly string Xml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        $"<w:styles {Ns}>" +
        "<w:docDefaults><w:rPrDefault><w:rPr>" + Serif +
        "<w:sz w:val=\"22\"/><w:szCs w:val=\"22\"/><w:lang w:val=\"en-US\" w:eastAsia=\"ko-KR\" w:bidi=\"ar-SA\"/></w:rPr></w:rPrDefault>" +
        "<w:pPrDefault><w:pPr><w:spacing w:after=\"0\" w:line=\"300\" w:lineRule=\"auto\"/><w:jc w:val=\"both\"/></w:pPr></w:pPrDefault></w:docDefaults>" +
        "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:qFormat/><w:pPr><w:wordWrap w:val=\"0\"/><w:autoSpaceDE w:val=\"0\"/><w:autoSpaceDN w:val=\"0\"/></w:pPr><w:rPr/></w:style>" +
        "<w:style w:type=\"character\" w:default=\"1\" w:styleId=\"DefaultParagraphFont\"><w:name w:val=\"Default Paragraph Font\"/><w:uiPriority w:val=\"1\"/><w:semiHidden/></w:style>" +
        "<w:style w:type=\"table\" w:default=\"1\" w:styleId=\"TableNormal\"><w:name w:val=\"Normal Table\"/><w:semiHidden/><w:tblPr><w:tblInd w:w=\"0\" w:type=\"dxa\"/><w:tblCellMar><w:top w:w=\"0\" w:type=\"dxa\"/><w:left w:w=\"108\" w:type=\"dxa\"/><w:bottom w:w=\"0\" w:type=\"dxa\"/><w:right w:w=\"108\" w:type=\"dxa\"/></w:tblCellMar></w:tblPr></w:style>" +
        Heading(1, 30, 0, 240, "<w:pageBreakBefore/>") +
        Heading(2, 26, 300, 120) +
        Heading(3, 24, 240, 100) +
        Heading(4, 22, 200, 80) +
        Heading(5, 22, 160, 60) +
        Heading(6, 22, 140, 60, "", false) +
        PStyle("Body", "03_본문_내용", "Normal", "<w:spacing w:before=\"40\" w:after=\"60\" w:line=\"312\" w:lineRule=\"auto\"/><w:ind w:left=\"227\" w:firstLine=\"0\"/>", "<w:spacing w:val=\"-4\"/>") +
        PStyle("Bullet1", "본문_글머리1", "Body", "<w:tabs><w:tab w:val=\"left\" w:pos=\"567\"/></w:tabs><w:spacing w:before=\"20\" w:after=\"40\"/><w:ind w:left=\"567\" w:hanging=\"340\"/>", "") +
        PStyle("Bullet2", "본문_글머리2", "Body", "<w:tabs><w:tab w:val=\"left\" w:pos=\"851\"/></w:tabs><w:spacing w:before=\"0\" w:after=\"30\"/><w:ind w:left=\"851\" w:hanging=\"227\"/>", "") +
        PStyle("Bullet3", "본문_글머리3", "Body", "<w:tabs><w:tab w:val=\"left\" w:pos=\"1077\"/></w:tabs><w:spacing w:before=\"0\" w:after=\"20\"/><w:ind w:left=\"1077\" w:hanging=\"170\"/>", "") +
        PStyle("NoteText", "13_주석", "Body", "<w:spacing w:before=\"0\" w:after=\"40\" w:line=\"264\" w:lineRule=\"auto\"/><w:ind w:left=\"567\" w:hanging=\"284\"/>", "<w:color w:val=\"404040\"/><w:sz w:val=\"19\"/><w:szCs w:val=\"19\"/>") +
        PStyle("Equation", "본문_수식", "Normal", "<w:spacing w:before=\"80\" w:after=\"80\"/><w:jc w:val=\"center\"/>", "<w:rFonts w:ascii=\"Cambria Math\" w:hAnsi=\"Cambria Math\" w:eastAsia=\"바탕\" w:cs=\"Cambria Math\"/>") +
        PStyle("Caption", "caption", "Normal", "<w:keepNext/><w:spacing w:before=\"160\" w:after=\"80\" w:line=\"240\" w:lineRule=\"auto\"/><w:jc w:val=\"center\"/>", Sans + "<w:b/><w:bCs/><w:sz w:val=\"20\"/><w:szCs w:val=\"20\"/>", false, 35) +
        PStyle("FigCaption", "04_도표그림_제목(그림)", "Caption", "<w:keepNext w:val=\"0\"/><w:spacing w:before=\"60\" w:after=\"220\"/>", "") +
        PStyle("Figure", "그림_본체", "Normal", "<w:spacing w:before=\"120\" w:after=\"0\" w:line=\"240\" w:lineRule=\"auto\"/><w:jc w:val=\"center\"/>", "") +
        PStyle("TableText", "06_도표내용_본문", "Normal", "<w:spacing w:before=\"10\" w:after=\"10\" w:line=\"252\" w:lineRule=\"auto\"/><w:jc w:val=\"left\"/>", "<w:spacing w:val=\"-4\"/><w:sz w:val=\"18\"/><w:szCs w:val=\"18\"/>") +
        PStyle("TableHead", "05_도표내용_항목제목", "TableText", "<w:keepNext/><w:jc w:val=\"center\"/>", Sans + "<w:b/><w:bCs/>") +
        PStyle("TableKey", "05_도표내용_항목칸", "TableText", "<w:jc w:val=\"center\"/>", Sans + "<w:b/><w:bCs/>") +
        PStyle("BoxText", "상자_본문", "TableText", "<w:spacing w:before=\"20\" w:after=\"20\" w:line=\"276\" w:lineRule=\"auto\"/><w:jc w:val=\"both\"/>", "<w:sz w:val=\"19\"/><w:szCs w:val=\"19\"/>") +
        PStyle("Code", "고정폭_블록", "Normal", "<w:pBdr><w:top w:val=\"single\" w:sz=\"4\" w:space=\"2\" w:color=\"A6A6A6\"/><w:left w:val=\"single\" w:sz=\"4\" w:space=\"4\" w:color=\"A6A6A6\"/><w:bottom w:val=\"single\" w:sz=\"4\" w:space=\"2\" w:color=\"A6A6A6\"/><w:right w:val=\"single\" w:sz=\"4\" w:space=\"4\" w:color=\"A6A6A6\"/></w:pBdr><w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"F5F5F5\"/><w:spacing w:before=\"0\" w:after=\"0\" w:line=\"228\" w:lineRule=\"auto\"/><w:ind w:left=\"340\" w:right=\"113\"/><w:jc w:val=\"left\"/>", "<w:rFonts w:ascii=\"Consolas\" w:hAnsi=\"Consolas\" w:eastAsia=\"돋움체\" w:cs=\"Consolas\"/><w:sz w:val=\"16\"/><w:szCs w:val=\"16\"/>") +
        PStyle("Header", "header", "Normal", "<w:pBdr><w:bottom w:val=\"single\" w:sz=\"6\" w:space=\"1\" w:color=\"000000\"/></w:pBdr><w:tabs><w:tab w:val=\"right\" w:pos=\"8789\"/></w:tabs><w:spacing w:line=\"240\" w:lineRule=\"auto\"/>", Sans + "<w:sz w:val=\"17\"/><w:szCs w:val=\"17\"/>", false, 99) +
        PStyle("Footer", "footer", "Normal", "<w:tabs><w:tab w:val=\"center\" w:pos=\"4394\"/><w:tab w:val=\"right\" w:pos=\"8789\"/></w:tabs><w:spacing w:line=\"240\" w:lineRule=\"auto\"/>", Sans + "<w:sz w:val=\"17\"/><w:szCs w:val=\"17\"/>", false, 99) +
        PStyle("FrontTitle", "11_표지_목차", "Normal", "<w:spacing w:before=\"0\" w:after=\"360\"/><w:jc w:val=\"center\"/>", Sans + "<w:b/><w:bCs/><w:sz w:val=\"36\"/><w:szCs w:val=\"36\"/>") +
        Toc(1, 0, "<w:b/><w:bCs/>") + Toc(2, 220) + Toc(3, 440) + Toc(4, 660) +
        PStyle("TableofFigures", "table of figures", "Normal", "<w:tabs><w:tab w:val=\"right\" w:leader=\"dot\" w:pos=\"8789\"/></w:tabs><w:spacing w:after=\"20\" w:line=\"264\" w:lineRule=\"auto\"/>", "<w:sz w:val=\"20\"/>", false, 99) +
        "</w:styles>";

    public static readonly string Settings =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        $"<w:settings {Ns}><w:defaultTabStop w:val=\"800\"/><w:characterSpacingControl w:val=\"doNotCompress\"/><w:updateFields w:val=\"true\"/>" +
        "<w:compat><w:compatSetting w:name=\"compatibilityMode\" w:uri=\"http://schemas.microsoft.com/office/word\" w:val=\"15\"/></w:compat></w:settings>";
}
