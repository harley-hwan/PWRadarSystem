using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SddGen;

static class HwpxNs
{
    public const string All =
        "xmlns:ha=\"http://www.hancom.co.kr/hwpml/2011/app\" xmlns:hp=\"http://www.hancom.co.kr/hwpml/2011/paragraph\" " +
        "xmlns:hp10=\"http://www.hancom.co.kr/hwpml/2016/paragraph\" xmlns:hs=\"http://www.hancom.co.kr/hwpml/2011/section\" " +
        "xmlns:hc=\"http://www.hancom.co.kr/hwpml/2011/core\" xmlns:hh=\"http://www.hancom.co.kr/hwpml/2011/head\" " +
        "xmlns:hhs=\"http://www.hancom.co.kr/hwpml/2011/history\" xmlns:hm=\"http://www.hancom.co.kr/hwpml/2011/master-page\" " +
        "xmlns:hpf=\"http://www.hancom.co.kr/schema/2011/hpf\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" " +
        "xmlns:opf=\"http://www.idpf.org/2007/opf/\" xmlns:ooxmlchart=\"http://www.hancom.co.kr/hwpml/2016/ooxmlchart\" " +
        "xmlns:hwpunitchar=\"http://www.hancom.co.kr/hwpml/2016/HwpUnitChar\" xmlns:epub=\"http://www.idpf.org/2007/ops\" " +
        "xmlns:config=\"urn:oasis:names:tc:opendocument:xmlns:config:1.0\"";
}

/// <summary>
/// 원고 블록을 HWPX(OWPML) 패키지로 쓴다. 서식은 TemplateStyles(HWP 템플릿에서 읽은 글꼴·글자·문단·테두리·스타일)를 쓰고,
/// 원고에 필요한 변형(제목 간격, 글머리 내어쓰기, 코드 상자, 표 칸 테두리)만 템플릿 서식을 복제해 덧붙인다.
/// 앞부분(표지~그림 목차)은 머리말·꼬리말 없는 구역 0, 본문은 머리말·꼬리말과 쪽 번호(1부터)가 있는 구역 1.
/// 차례 쪽 번호는 비워 두고 위치를 &lt;이름&gt;.toc.json에 남긴다(hwp-save.ps1이 한글에게 쪽을 물어 채운다).
/// </summary>
sealed class HwpxWriter : ISddWriter
{
    public string Kind => "HWPX";
    public string OutPath { get; }

    readonly record struct Fmt(int S, int P, int C);

    readonly TemplateStyles th;
    readonly HwpxHeader h;
    readonly Dictionary<string, string> refs;
    readonly DocInfo info;
    readonly List<StringBuilder> secs = new() { new StringBuilder() };
    StringBuilder Cur => secs[^1];
    Func<int, string> pendingHead;          // 구역 첫 문단에 넣을 구역 정의(secPr)·단 정의·머리말·꼬리말
    bool started, pendingBreak;
    int topIdx = -1;                         // 문서 전체의 최상위 문단 번호(0부터, 구역을 이어서 센다)
    int objId = 1, zOrder;
    readonly List<(string Id, string Href, byte[] Data)> bins = new();
    readonly StringBuilder preview = new();
    readonly List<int> hPara = new(), tPara = new(), fPara = new();
    readonly List<(int Para, string Text)> tocH = new(), tocT = new(), tocF = new();
    public int Paragraphs, Tables, Pictures;

    // 역할별 서식
    readonly Fmt body, note, eq, code, caption, figcap, figure, thF, keyF, tcF, tlF, boxF, anchor, hdr, ftr, frontTitle, tocList;
    readonly Fmt[] head = new Fmt[7], bullet = new Fmt[4], tocLv = new Fmt[5];
    readonly int tabAuto, bfNone, bfBox, bfWarn, codeLatin, codeOther, bodyC, sansC;
    readonly Dictionary<(int, bool, bool), int> charVar = new();
    readonly Dictionary<(int, int, int), int> hang = new();
    readonly Dictionary<(bool, bool, bool, bool, string), int> cellBf = new();

    const int TblW = 43200;                  // 152.4 mm(DOCX와 같은 표 너비)
    static int Tw(double twips) => (int)Math.Round(twips * 5);         // twip → HWPUNIT
    static int R2(int hu) => hu * 2;                                     // HWPUNIT → 문단 여백 원값
    static string T(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    // 탭은 hp:t 안에 둔다(run에 바로 두면 한글이 버림). 너비·종류는 한글이 조판할 때 다시 잰다
    const string TabXml = "<hp:tab/>";
    int pid = 1;                              // 문단 id: 문서 안에서 겹치지 않게 차례로 붙인다
    string Pid() => (pid++).ToString();

    int DP(int baseP, Action<HParaPr> f) { var p = h.ParaPrs[baseP].Clone(); f(p); return h.ParaId(p); }
    int DC(int baseC, Action<HCharPr> f) { var c = h.CharPrs[baseC].Clone(); f(c); return h.CharId(c); }

    public HwpxWriter(string path, TemplateStyles th, Dictionary<string, string> refs, DocInfo info)
    {
        OutPath = path; this.th = th; h = th.Header; this.refs = refs; this.info = info;
        var R = th.Roles;
        int tw = h.Page.TextWidth;

        bfNone = h.AddBorderFill(new HBorderFill());
        tabAuto = h.AddTabPr(new HTabPr { AutoLeft = true });
        int tabHf = h.AddTabPr(new HTabPr { Items = { (tw, "CENTER", "NONE"), (tw * 2, "RIGHT", "NONE") } });
        int tabToc = h.AddTabPr(new HTabPr { Items = { (tw * 2 - 2, "RIGHT", "DOT") } });
        bfBox = h.AddBorderFill(HBorderFill.Box("SOLID", "0.12 mm", "#595959", "#F7F9FC"));
        bfWarn = h.AddBorderFill(HBorderFill.Box("DOUBLE_SLIM", "0.5 mm", "#000000"));
        int bfCode = h.AddBorderFill(HBorderFill.Box("SOLID", "0.12 mm", "#A6A6A6", "#F5F5F5"));
        var bfHdr = new HBorderFill(); bfHdr.Bottom = new HBorder("SOLID", "0.12 mm", "#000000");
        var bfFtr = new HBorderFill(); bfFtr.Top = new HBorder("SOLID", "0.12 mm", "#000000");
        int bfH = h.AddBorderFill(bfHdr), bfF = h.AddBorderFill(bfFtr);

        // 본문: 템플릿 "03_본문_내용"(문단 모양 그대로, 왼쪽 4 mm 들여 시작, 앞뒤 간격만 더함)
        var rb = R["body"];
        bodyC = rb.Char;
        body = new(rb.Style, DP(rb.Para, p => { p.Left = R2(Tw(227)); p.Intent = 0; p.Prev = R2(Tw(40)); p.Next = R2(Tw(60)); p.HeadType = "NONE"; }), bodyC);

        // 제목: 템플릿 "02_본문_항목제목"의 글꼴을 쓰고 수준별 크기·간격·다음 문단과 함께
        var rh = R["heading"];
        sansC = rh.Char;
        int[] size = { 0, 1400, 1200, 1100, 1100, 1100, 1100 }, before = { 0, 0, 300, 240, 200, 160, 140 }, after = { 0, 240, 120, 100, 80, 60, 60 };
        for (int lv = 1; lv <= 6; lv++)
        {
            int L = lv;
            head[lv] = new(rh.Style,
                DP(rh.Para, p => { p.Align = "LEFT"; p.Left = 0; p.Intent = 0; p.Prev = R2(Tw(before[L])); p.Next = R2(Tw(after[L])); p.KeepWithNext = true; p.KeepLines = true; p.HeadType = "NONE"; p.PageBreakBefore = false; }),
                DC(rh.Char, c => { c.Height = Math.Max(c.Height, size[L]); c.Bold = L <= 3 || c.Bold; }));
        }

        // 글머리: 본문에서 내어쓰기(○ 4 mm, - 8 mm, · 11 mm)와 내어쓰기용 자동 탭
        int[] first = { 0, 227, 624, 907 }, hangTw = { 0, 340, 227, 170 }, bNext = { 0, 40, 30, 20 };
        for (int lv = 1; lv <= 3; lv++)
        {
            int L = lv;
            bullet[lv] = new(rb.Style, DP(body.P, p => { p.Left = R2(Tw(first[L])); p.Intent = -R2(Tw(hangTw[L])); p.TabPr = tabAuto; p.Prev = L == 1 ? R2(Tw(20)) : 0; p.Next = R2(Tw(bNext[L])); }), bodyC);
        }

        var rn = R["note"];
        note = new(rn.Style, DP(rn.Para, p => { p.Align = "JUSTIFY"; p.Left = R2(Tw(283)); p.Intent = -R2(Tw(284)); p.Prev = 0; p.Next = R2(Tw(40)); p.HeadType = "NONE"; }), rn.Char);
        eq = new(rb.Style, DP(body.P, p => { p.Align = "CENTER"; p.Left = 0; p.Prev = R2(Tw(60)); p.Next = R2(Tw(60)); }), bodyC);

        // 코드: 돋움체/Consolas 8.5pt, 회색 상자(문단 테두리를 이어 그림)
        int fH = h.FontId(0, "돋움체"), fHanja = h.FontId(2, "돋움체"), fJp = h.FontId(3, "돋움체");
        codeLatin = h.FontId(1, "Consolas"); codeOther = h.FontId(4, "Consolas");
        int codeC = DC(bodyC, c =>
        {
            c.Height = 850; c.Bold = false; c.Italic = false; c.TextColor = "#000000";
            for (int i = 0; i < 7; i++) { c.Ratio[i] = 100; c.Spacing[i] = 0; c.RelSz[i] = 100; c.Offset[i] = 0; }
            c.FontRef[0] = fH; c.FontRef[1] = codeLatin; c.FontRef[2] = fHanja; c.FontRef[3] = fJp; c.FontRef[4] = codeOther;
        });
        code = new(rb.Style, DP(body.P, p =>
        {
            p.Align = "LEFT"; p.Left = R2(Tw(227)); p.Right = 0; p.Intent = 0; p.Prev = 0; p.Next = 0; p.LsType = "PERCENT"; p.LsValue = 125;
            p.BorderFill = bfCode; p.OffL = 340; p.OffR = 340; p.OffT = 170; p.OffB = 170; p.Connect = true;
            p.BreakLatin = "BREAK_WORD"; p.BreakNonLatin = "BREAK_WORD"; p.SnapToGrid = false; p.Condense = 0; p.WidowOrphan = false; p.KeepLines = false;
        }), codeC);

        // 캡션: 템플릿 "04_도표그림_제목"(가운데), 표 캡션은 다음 문단(표)과 함께
        var rc = R["caption"];
        caption = new(rc.Style, DP(rc.Para, p => { p.Align = "CENTER"; p.Left = 0; p.Intent = 0; p.KeepWithNext = true; p.Prev = R2(Tw(160)); p.Next = R2(Tw(80)); p.HeadType = "NONE"; }), rc.Char);
        figcap = new(rc.Style, DP(rc.Para, p => { p.Align = "CENTER"; p.Left = 0; p.Intent = 0; p.KeepWithNext = false; p.Prev = R2(Tw(60)); p.Next = R2(Tw(220)); p.HeadType = "NONE"; }), rc.Char);
        figure = new(rb.Style, DP(body.P, p => { p.Align = "CENTER"; p.Left = 0; p.Prev = R2(Tw(120)); p.Next = 0; p.KeepWithNext = true; p.LsType = "PERCENT"; p.LsValue = 100; }), bodyC);

        // 표 칸: 머리행 "05_도표내용_항목제목", 가운데 "06_도표내용_본문중앙", 왼쪽 "07_도표내용_본문혼합"
        var rth = R["th"]; var rtc = R["tc"]; var rtl = R["tl"];
        thF = new(rth.Style, DP(rth.Para, p => { p.Align = "CENTER"; p.Left = 0; p.Right = 0; p.Intent = 0; p.Prev = 0; p.Next = 0; p.HeadType = "NONE"; }), rth.Char);
        keyF = thF;
        tcF = new(rtc.Style, DP(rtc.Para, p => { p.Align = "CENTER"; p.Left = 0; p.Right = 0; p.Intent = 0; p.Prev = 0; p.Next = 0; p.HeadType = "NONE"; }), rtc.Char);
        tlF = new(rtl.Style, DP(rtl.Para, p => { if (p.Align == "CENTER") p.Align = "JUSTIFY"; p.Left = 0; p.Right = 0; p.Prev = 0; p.Next = 0; p.HeadType = "NONE"; }), rtl.Char);
        boxF = new(rb.Style, DP(body.P, p => { p.Left = 0; p.Intent = 0; p.Prev = 0; p.Next = R2(Tw(40)); }), bodyC);
        // 표를 싣는 문단: 빈 줄이 표 아래 작은 간격이 된다
        anchor = new(rb.Style, DP(body.P, p => { p.Align = "CENTER"; p.Left = 0; p.Intent = 0; p.Prev = 0; p.Next = 0; p.LsType = "PERCENT"; p.LsValue = 100; p.KeepWithNext = false; }), DC(bodyC, c => c.Height = 600));

        var rhf = R["hf"];
        int hfC = DC(rhf.Char, c => { c.Height = 900; c.Bold = false; });
        hdr = new(rhf.Style, DP(rhf.Para, p => { p.Align = "LEFT"; p.Left = 0; p.Right = 0; p.Intent = 0; p.Prev = 0; p.Next = 0; p.TabPr = tabHf; p.BorderFill = bfH; p.OffB = 142; p.HeadType = "NONE"; }), hfC);
        ftr = new(rhf.Style, DP(rhf.Para, p => { p.Align = "LEFT"; p.Left = 0; p.Right = 0; p.Intent = 0; p.Prev = 0; p.Next = 0; p.TabPr = tabHf; p.BorderFill = bfF; p.OffT = 142; p.HeadType = "NONE"; }), hfC);

        // 차례: 템플릿 "11_표지_목차" 글꼴, 오른쪽 점선 탭(쪽 번호 자리)
        var rt = R["toc"];
        // 템플릿 차례 문단에 오른쪽 탭(점선 채움)이 있으면 그것을 쓴다. 탭 위치는 문단 왼쪽 여백과 무관하게 편집 영역 왼쪽 끝에서 잰다
        int tplTab = h.ParaPrs[rt.Para].TabPr;
        if (tplTab >= 0 && tplTab < h.TabPrs.Count && h.TabPrs[tplTab].Items.Any(t => t.Type == "RIGHT" && t.Leader != "NONE" && t.Raw / 2 <= tw)) tabToc = tplTab;
        frontTitle = new(rt.Style, DP(rt.Para, p => { p.Align = "CENTER"; p.Left = 0; p.Intent = 0; p.Prev = 0; p.Next = R2(Tw(360)); p.HeadType = "NONE"; }), DC(sansC, c => { c.Height = 1800; c.Bold = true; }));
        for (int lv = 1; lv <= 4; lv++)
        {
            int L = lv;
            tocLv[lv] = new(rt.Style, DP(rt.Para, p => { p.Align = "LEFT"; p.Left = R2(Tw((L - 1) * 220)); p.Intent = 0; p.Prev = L == 1 ? R2(Tw(80)) : 0; p.Next = R2(Tw(20)); p.TabPr = tabToc; p.HeadType = "NONE"; p.LsType = "PERCENT"; p.LsValue = 140; }),
                L == 1 ? DC(rt.Char, c => c.Bold = true) : rt.Char);
        }
        tocList = new(rt.Style, DP(rt.Para, p => { p.Align = "LEFT"; p.Left = 0; p.Intent = 0; p.Prev = 0; p.Next = R2(Tw(20)); p.TabPr = tabToc; p.HeadType = "NONE"; p.LsType = "PERCENT"; p.LsValue = 140; }), rt.Char);
    }

    // ------------------------------------------------------------------ 문단·글자
    string ResolveRefs(string s) => Regex.Replace(s, @"\[\[([^\]]+)\]\]", m => refs.TryGetValue(m.Groups[1].Value, out var v) ? v : "??" + m.Groups[1].Value);

    int CharVar(int baseC, bool bold, bool codeRun)
    {
        if (!bold && !codeRun) return baseC;
        if (charVar.TryGetValue((baseC, bold, codeRun), out int id)) return id;
        id = DC(baseC, c =>
        {
            if (bold) c.Bold = true;
            if (codeRun) { c.FontRef[1] = codeLatin; c.FontRef[4] = codeOther; c.Ratio[1] = 100; c.Spacing[1] = 0; c.RelSz[1] = 95; }
        });
        return charVar[(baseC, bold, codeRun)] = id;
    }

    static string Clean(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s) if ((ch >= 0x20 || ch == '\t') && ch != '\uFFFE' && ch != '\uFFFF') sb.Append(ch);
        return sb.ToString();
    }

    /// <summary>인라인 마크업(**굵게**, `코드`, 탭, [[참조]])을 글자 모양별 run으로.</summary>
    string Runs(string text, int baseC)
    {
        text = Clean(ResolveRefs(text ?? ""));
        var sb = new StringBuilder();
        bool bold = false, codeRun = false;
        var cur = new StringBuilder();
        void Flush()
        {
            if (cur.Length == 0) return;
            sb.Append($"<hp:run charPrIDRef=\"{CharVar(baseC, bold, codeRun)}\"><hp:t>");
            var parts = cur.ToString().Split('\t');
            for (int k = 0; k < parts.Length; k++) { if (k > 0) sb.Append(TabXml); sb.Append(T(parts[k])); }
            sb.Append("</hp:t></hp:run>");
            cur.Clear();
        }
        for (int i = 0; i < text.Length; i++)
        {
            if (!codeRun && i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*') { Flush(); bold = !bold; i++; continue; }
            if (text[i] == '`') { Flush(); codeRun = !codeRun; continue; }
            cur.Append(text[i]);
        }
        Flush();
        return sb.ToString();
    }

    static string Plain(string runs) => Regex.Replace(Regex.Replace(runs, "<hp:tab[^>]*/>", "\t"), "<[^>]+>", "").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");

    /// <summary>최상위 문단 하나. 구역의 첫 문단이면 구역 정의를 앞에 싣는다.</summary>
    void P(Fmt f, string runs)
    {
        if (!started) { started = true; pendingHead = c => SecHead(false, c); }
        topIdx++; Paragraphs++;
        bool br = pendingBreak; pendingBreak = false;
        var head = pendingHead; pendingHead = null;
        Cur.Append($"<hp:p id=\"{Pid()}\" paraPrIDRef=\"{f.P}\" styleIDRef=\"{f.S}\" pageBreak=\"{X.B(br)}\" columnBreak=\"0\" merged=\"0\">");
        if (head != null) Cur.Append(head(f.C));
        Cur.Append(runs.Length > 0 ? runs : $"<hp:run charPrIDRef=\"{f.C}\"/>");
        Cur.Append("</hp:p>");
        if (preview.Length < 2000) { string t = Plain(runs).Trim(); if (t.Length > 0) preview.Append(t).Append("\r\n"); }
    }

    /// <summary>표 칸·머리말 안의 문단(최상위 번호를 세지 않는다).</summary>
    string Sub(Fmt f, string runs)
        => $"<hp:p id=\"{Pid()}\" paraPrIDRef=\"{f.P}\" styleIDRef=\"{f.S}\" pageBreak=\"0\" columnBreak=\"0\" merged=\"0\">{(runs.Length > 0 ? runs : $"<hp:run charPrIDRef=\"{f.C}\"/>")}</hp:p>";

    // ------------------------------------------------------------------ 구역
    string SecHead(bool front, int charC)
    {
        var pg = h.Page;
        var sb = new StringBuilder();
        sb.Append($"<hp:run charPrIDRef=\"{charC}\">");
        sb.Append($"<hp:secPr id=\"\" textDirection=\"HORIZONTAL\" spaceColumns=\"{pg.ColumnGap}\" tabStop=\"{pg.TabStop}\" tabStopVal=\"{pg.TabStop / 2}\" tabStopUnit=\"HWPUNIT\" outlineShapeIDRef=\"{(pg.OutlineShape > 0 || h.Numberings.Count == 0 ? pg.OutlineShape : 1)}\" memoShapeIDRef=\"0\" textVerticalWidthHead=\"0\" masterPageCnt=\"0\">");
        sb.Append("<hp:grid lineGrid=\"0\" charGrid=\"0\" wonggojiFormat=\"0\"/>");
        sb.Append($"<hp:startNum pageStartsOn=\"BOTH\" page=\"{(front ? 0 : 1)}\" pic=\"0\" tbl=\"0\" equation=\"0\"/>");
        sb.Append("<hp:visibility hideFirstHeader=\"0\" hideFirstFooter=\"0\" hideFirstMasterPage=\"0\" border=\"SHOW_ALL\" fill=\"SHOW_ALL\" hideFirstPageNum=\"0\" hideFirstEmptyLine=\"0\" showLineNumber=\"0\"/>");
        sb.Append("<hp:lineNumberShape restartType=\"0\" countBy=\"0\" distance=\"0\" startNumber=\"0\"/>");
        sb.Append($"<hp:pagePr landscape=\"{(pg.Landscape ? "NARROWLY" : "WIDELY")}\" width=\"{pg.Width}\" height=\"{pg.Height}\" gutterType=\"{pg.GutterType}\">");
        sb.Append($"<hp:margin header=\"{pg.Header}\" footer=\"{pg.Footer}\" gutter=\"{pg.Gutter}\" left=\"{pg.Left}\" right=\"{pg.Right}\" top=\"{pg.Top}\" bottom=\"{pg.Bottom}\"/></hp:pagePr>");
        sb.Append("<hp:footNotePr><hp:autoNumFormat type=\"DIGIT\" userChar=\"\" prefixChar=\"\" suffixChar=\")\" supscript=\"0\"/><hp:noteLine length=\"-1\" type=\"SOLID\" width=\"0.12 mm\" color=\"#000000\"/><hp:noteSpacing betweenNotes=\"283\" belowLine=\"567\" aboveLine=\"850\"/><hp:numbering type=\"CONTINUOUS\" newNum=\"1\"/><hp:placement place=\"EACH_COLUMN\" beneathText=\"0\"/></hp:footNotePr>");
        sb.Append("<hp:endNotePr><hp:autoNumFormat type=\"DIGIT\" userChar=\"\" prefixChar=\"\" suffixChar=\")\" supscript=\"0\"/><hp:noteLine length=\"14692344\" type=\"SOLID\" width=\"0.12 mm\" color=\"#000000\"/><hp:noteSpacing betweenNotes=\"0\" belowLine=\"567\" aboveLine=\"850\"/><hp:numbering type=\"CONTINUOUS\" newNum=\"1\"/><hp:placement place=\"END_OF_DOCUMENT\" beneathText=\"0\"/></hp:endNotePr>");
        foreach (var t in new[] { "BOTH", "EVEN", "ODD" })
            sb.Append($"<hp:pageBorderFill type=\"{t}\" borderFillIDRef=\"{bfNone}\" textBorder=\"PAPER\" headerInside=\"0\" footerInside=\"0\" fillArea=\"PAPER\"><hp:offset left=\"1417\" right=\"1417\" top=\"1417\" bottom=\"1417\"/></hp:pageBorderFill>");
        sb.Append("</hp:secPr>");
        sb.Append("<hp:ctrl><hp:colPr id=\"\" type=\"NEWSPAPER\" layout=\"LEFT\" colCount=\"1\" sameSz=\"1\" sameGap=\"0\"/></hp:ctrl>");
        if (!front)
        {
            int tw = pg.TextWidth;
            string Rt(string s) => $"<hp:run charPrIDRef=\"{hdr.C}\"><hp:t>{T(Clean(s))}</hp:t></hp:run>";
            string hp = Sub(hdr, Rt(info.System) + $"<hp:run charPrIDRef=\"{hdr.C}\"><hp:t>{TabXml}{TabXml}</hp:t></hp:run>" + Rt(info.Title + "(SDD)"));
            string fp = Sub(ftr, $"<hp:run charPrIDRef=\"{ftr.C}\"><hp:t>{T(Clean(info.DocNo))}{TabXml}- </hp:t></hp:run>" +
                $"<hp:run charPrIDRef=\"{ftr.C}\"><hp:ctrl><hp:autoNum num=\"1\" numType=\"PAGE\"><hp:autoNumFormat type=\"DIGIT\" userChar=\"\" prefixChar=\"\" suffixChar=\"\" supscript=\"0\"/></hp:autoNum></hp:ctrl></hp:run>" +
                $"<hp:run charPrIDRef=\"{ftr.C}\"><hp:t> -{TabXml}{T("Ver " + info.Version)}</hp:t></hp:run>");
            sb.Append($"<hp:ctrl><hp:header id=\"{objId++}\" applyPageType=\"BOTH\"><hp:subList id=\"\" textDirection=\"HORIZONTAL\" lineWrap=\"BREAK\" vertAlign=\"TOP\" linkListIDRef=\"0\" linkListNextIDRef=\"0\" textWidth=\"{tw}\" textHeight=\"{pg.Header}\" hasTextRef=\"0\" hasNumRef=\"0\">{hp}</hp:subList></hp:header></hp:ctrl>");
            sb.Append($"<hp:ctrl><hp:footer id=\"{objId++}\" applyPageType=\"BOTH\"><hp:subList id=\"\" textDirection=\"HORIZONTAL\" lineWrap=\"BREAK\" vertAlign=\"BOTTOM\" linkListIDRef=\"0\" linkListNextIDRef=\"0\" textWidth=\"{tw}\" textHeight=\"{pg.Footer}\" hasTextRef=\"0\" hasNumRef=\"1\">{fp}</hp:subList></hp:footer></hp:ctrl>");
        }
        sb.Append("</hp:run>");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ 앞부분(표지·경고·이력·차례)
    public void Front(DocInfo i, List<(string Style, string Text)> toc, List<(string Style, string Text)> tables, List<(string Style, string Text)> figs)
    {
        started = true;
        pendingHead = c => SecHead(true, c);
        Fmt Line(int halfPt, bool bold, string color, string align, int beforeTw, int afterTw, int leftTw = 0, bool serif = false)
            => new(body.S,
                DP(body.P, p => { p.Align = align; p.Left = R2(Tw(leftTw)); p.Intent = 0; p.Prev = R2(Tw(beforeTw)); p.Next = R2(Tw(afterTw)); p.LsType = "PERCENT"; p.LsValue = 130; p.KeepWithNext = false; }),
                DC(serif ? bodyC : sansC, c => { c.Height = halfPt * 50; c.Bold = bold; if (color != null) c.TextColor = color; for (int k = 0; k < 7; k++) { c.Ratio[k] = 100; c.Spacing[k] = 0; } }));
        void L(Fmt f, string text) => P(f, Runs(text, f.C));

        // 표지
        var meta = Line(20, false, null, "LEFT", 0, 40, 5670);
        L(meta, $"문서번호 : {i.DocNo}");
        L(meta, $"제정일자 : {i.Date}");
        L(meta, "개정일자 : -");
        L(Line(36, true, null, "CENTER", 1300, 60), i.System);
        L(Line(24, false, null, "CENTER", 0, 500), i.SystemDesc);
        L(Line(56, true, null, "CENTER", 0, 120), i.Title);
        L(Line(32, false, null, "CENTER", 0, 120), i.Subtitle);
        L(Line(28, false, null, "CENTER", 0, 360), $"(Ver {i.Version})");
        if (i.Cover != null && File.Exists(i.Cover)) Image(i.Cover, 118, false);
        L(Line(28, false, null, "CENTER", 500, 900), i.Date);
        L(Line(32, true, null, "CENTER", 0, 60), i.Org.Length > 0 ? i.Org : i.System);
        L(Line(20, false, "#595959", "CENTER", 0, 0), i.DocNo);
        PageBreak();

        // 경고
        L(Line(64, true, "#C00000", "CENTER", 1200, 600), "경   고");
        var cell = new StringBuilder();
        var bt = Line(26, true, null, "CENTER", 0, 360);
        var bl = Line(24, false, null, "LEFT", 0, 200, 700);
        var blLast = Line(24, false, null, "LEFT", 0, 0, 700);
        cell.Append(Sub(bt, Runs("본 책자를 취급함에 있어 다음사항을 유의하시기 바랍니다.", bt.C)));
        cell.Append(Sub(bl, Runs("●  목적 이외의 불필요한 제공을 금함", bl.C)));
        cell.Append(Sub(bl, Runs("●  발행권자의 승인 없이 복제, 복사 및 인용을 금함", bl.C)));
        string basis = i.BasisNote.Length > 0 ? i.BasisNote : $"본 문서는 {i.System}{(i.Baseline.Length > 0 ? " 기준선 " + i.Baseline : "")} 소스코드를 근거로 작성됨";
        cell.Append(Sub(blLast, Runs("●  " + basis, blLast.C)));
        OneCell(cell.ToString(), Tw(7800), bfWarn, Tw(340), Tw(340));
        L(Line(20, false, null, "CENTER", 0, 900), "");
        var sign = new Block { Kind = BK.Table, HeaderRows = 1, Widths = new[] { 16, 21, 21, 21, 21 }, RowHeight = 560 };
        sign.Rows.Add(new() { "구 분", "작 성 자", "검 토 자 1", "검 토 자 2", "승 인 자" });
        foreach (var k in new[] { "소 속", "성 명", "서 명", "일 자" }) sign.Rows.Add(new() { k, "", "", "", "" });
        Table(sign);
        PageBreak();

        // 제·개정 이력
        L(frontTitle, "제·개정 이력서");
        var rev = new Block { Kind = BK.Table, HeaderRows = 1, Widths = new[] { 16, 12, 52, 20 }, RowHeight = 520 };
        rev.Rows.Add(new() { "제·개정일자", "버전번호", "개 정 내 용", "관 련 근 거" });
        string revNote = i.RevisionNote.Length > 0 ? i.RevisionNote : i.Baseline.Length > 0 ? $"소스코드 기준선 {i.Baseline} 기준" : "";
        rev.Rows.Add(new() { i.Date, "V" + i.Version, "신규 작성" + (revNote.Length > 0 ? $"<br>({revNote})" : ""), "-" });
        for (int k = 0; k < 9; k++) rev.Rows.Add(new() { "", "", "", "" });
        Table(rev);
        PageBreak();

        // 차례(쪽 번호는 hwp-save.ps1이 채운다)
        L(frontTitle, "목     차");
        foreach (var (style, text) in toc)
        {
            int lv = Math.Clamp(style.Length > 0 && char.IsDigit(style[^1]) ? style[^1] - '0' : 1, 1, 4);
            P(tocLv[lv], Runs(text, tocLv[lv].C) + $"<hp:run charPrIDRef=\"{tocLv[lv].C}\"><hp:t>{TabXml}</hp:t></hp:run>");
            tocH.Add((topIdx, text));
        }
        if (toc.Count == 0) L(tocList, "(해당 없음)");
        PageBreak();
        L(frontTitle, "표   목   차");
        foreach (var (_, text) in tables) { P(tocList, Runs(text, tocList.C) + $"<hp:run charPrIDRef=\"{tocList.C}\"><hp:t>{TabXml}</hp:t></hp:run>"); tocT.Add((topIdx, text)); }
        if (tables.Count == 0) L(tocList, "(해당 없음)");
        PageBreak();
        L(frontTitle, "그 림 목 차");
        foreach (var (_, text) in figs) { P(tocList, Runs(text, tocList.C) + $"<hp:run charPrIDRef=\"{tocList.C}\"><hp:t>{TabXml}</hp:t></hp:run>"); tocF.Add((topIdx, text)); }
        if (figs.Count == 0) L(tocList, "(해당 없음)");

        // 본문 구역: 새 쪽에서 시작, 머리말·꼬리말, 쪽 번호 1부터
        secs.Add(new StringBuilder());
        pendingHead = c => SecHead(false, c);
    }

    // ------------------------------------------------------------------ 본문 블록
    public void Heading(int level, string text, bool firstH1)
    {
        level = Math.Clamp(level, 1, 6);
        if (level == 1 && !firstH1) pendingBreak = true;
        P(head[level], Runs(text, head[level].C));
        if (level <= 4) hPara.Add(topIdx);
    }

    public void Body(string text) => P(body, Runs(text, body.C));

    static readonly string[] Marks = { "", "○", "-", "·" };
    public void Bullet(int level, string text)
    {
        level = Math.Clamp(level, 1, 3);
        P(bullet[level], Runs(Marks[level] + "\t" + text, bullet[level].C));
    }

    public void Note(string text) => P(note, Runs(text, note.C));
    public void Equation(string text) => P(eq, Runs(text, eq.C));

    public void Code(List<string> lines)
    {
        foreach (var l in lines)
        {
            string s = Clean(l.Replace("\t", "    "));
            P(code, s.Length == 0 ? "" : $"<hp:run charPrIDRef=\"{code.C}\"><hp:t>{T(s)}</hp:t></hp:run>");
        }
        P(anchor, "");
    }

    public void Box(List<string> lines)
    {
        var sb = new StringBuilder();
        foreach (var l in lines) sb.Append(CellPara(boxF, l, false));
        OneCell(sb.ToString(), Math.Min(TblW, h.Page.TextWidth), bfBox, Tw(142), Tw(85));
    }

    public void PageBreak() => pendingBreak = true;

    public void Caption(string kind, int num, string text, bool table)
    {
        var f = table ? caption : figcap;
        P(f, Runs($"{kind} {num}. {text}", f.C));
        (table ? tPara : fPara).Add(topIdx);
    }

    // ------------------------------------------------------------------ 표
    static readonly Regex Step = new(@"^(\d+)(\.\d+)*\s");
    static int VisLen(string s) => Regex.Replace(s, @"<br>|\*\*|`", "").Length;

    int Hang(int baseP, int firstTw, int hangTw)
    {
        if (hang.TryGetValue((baseP, firstTw, hangTw), out int id)) return id;
        id = DP(baseP, p => { if (p.Align == "CENTER") p.Align = "JUSTIFY"; p.Left = R2(Tw(firstTw)); p.Intent = -R2(Tw(hangTw)); p.TabPr = tabAuto; });
        return hang[(baseP, firstTw, hangTw)] = id;
    }

    static bool IsBulletSeg(string seg) { var t = seg.TrimStart(); return t.StartsWith("○ ") || t.StartsWith("● ") || t.StartsWith("- ") || t.StartsWith("· ") || t.StartsWith("• "); }

    string CellPara(Fmt f, string seg, bool center)
    {
        string t = seg.TrimEnd();
        string lead = t.Substring(0, t.Length - t.TrimStart().Length);
        t = t.Trim();
        int p = f.P;
        string text = t;
        if (t.StartsWith("○ ") || t.StartsWith("● ")) { p = Hang(f.P, 0, 227); text = t.Substring(0, 1) + "\t" + t.Substring(2); }
        else if (t.StartsWith("- ")) { p = Hang(f.P, 227, 170); text = "-\t" + t.Substring(2); }
        else if (t.StartsWith("· ") || t.StartsWith("• ")) { p = Hang(f.P, 340, 170); text = "·\t" + t.Substring(2); }
        else if (!center)
        {
            var m = Step.Match(t);
            if (m.Success)
            {
                string num = t.Substring(0, m.Length);
                int depth = num.Count(ch => ch == '.') + (lead.Length >= 2 && !num.Contains('.') ? 1 : 0);
                p = depth == 0 ? Hang(f.P, 0, 227) : Hang(f.P, depth * 255, 397);
                text = num.TrimEnd() + "\t" + t.Substring(m.Length);
            }
        }
        return Sub(new Fmt(f.S, p, f.C), Runs(text, f.C));
    }

    int CellBf(bool top, bool bottom, bool left, bool right, string fill)
    {
        var key = (top, bottom, left, right, fill ?? "");
        if (cellBf.TryGetValue(key, out int id)) return id;
        HBorder B(bool outer) => new("SOLID", outer ? "0.4 mm" : "0.12 mm", "#000000");
        var b = new HBorderFill { Top = B(top), Bottom = B(bottom), Left = B(left), Right = B(right) };
        if (fill != null) b.FillXml = HBorderFill.Solid(fill);
        return cellBf[key] = h.AddBorderFill(b);
    }

    string Tc(int r, int c, int rs, int cs, int w, int hgt, int bf, bool header, string paras, int ml, int mt, string valign = "CENTER")
        => $"<hp:tc name=\"\" header=\"{X.B(header)}\" hasMargin=\"0\" protect=\"0\" editable=\"0\" dirty=\"0\" borderFillIDRef=\"{bf}\">" +
           $"<hp:subList id=\"\" textDirection=\"HORIZONTAL\" lineWrap=\"BREAK\" vertAlign=\"{valign}\" linkListIDRef=\"0\" linkListNextIDRef=\"0\" textWidth=\"0\" textHeight=\"0\" hasTextRef=\"0\" hasNumRef=\"0\">{paras}</hp:subList>" +
           $"<hp:cellAddr colAddr=\"{c}\" rowAddr=\"{r}\"/><hp:cellSpan colSpan=\"{cs}\" rowSpan=\"{rs}\"/><hp:cellSz width=\"{w}\" height=\"{hgt}\"/><hp:cellMargin left=\"{ml}\" right=\"{ml}\" top=\"{mt}\" bottom=\"{mt}\"/></hp:tc>";

    string TblOpen(int nr, int nc, int width, int height, bool repeatHeader, int ml, int mt)
        => $"<hp:tbl id=\"{objId++}\" zOrder=\"{zOrder++}\" numberingType=\"TABLE\" textWrap=\"TOP_AND_BOTTOM\" textFlow=\"BOTH_SIDES\" lock=\"0\" dropcapstyle=\"None\" pageBreak=\"CELL\" repeatHeader=\"{X.B(repeatHeader)}\" rowCnt=\"{nr}\" colCnt=\"{nc}\" cellSpacing=\"0\" borderFillIDRef=\"{bfNone}\" noAdjust=\"0\">" +
           $"<hp:sz width=\"{width}\" widthRelTo=\"ABSOLUTE\" height=\"{height}\" heightRelTo=\"ABSOLUTE\" protect=\"0\"/>" +
           "<hp:pos treatAsChar=\"0\" affectLSpacing=\"0\" flowWithText=\"1\" allowOverlap=\"0\" holdAnchorAndSO=\"0\" vertRelTo=\"PARA\" horzRelTo=\"COLUMN\" vertAlign=\"TOP\" horzAlign=\"CENTER\" vertOffset=\"0\" horzOffset=\"0\"/>" +
           "<hp:outMargin left=\"0\" right=\"0\" top=\"0\" bottom=\"283\"/>" +
           $"<hp:inMargin left=\"{ml}\" right=\"{ml}\" top=\"{mt}\" bottom=\"{mt}\"/>";

    void PutTable(string tblXml)
    {
        Tables++;
        P(anchor, $"<hp:run charPrIDRef=\"{anchor.C}\">{tblXml}<hp:t/></hp:run>");
    }

    void OneCell(string paras, int width, int bf, int ml, int mt)
    {
        int lines = Math.Max(1, Regex.Matches(paras, "<hp:p ").Count);
        int height = lines * 1800 + 2 * mt;
        PutTable(TblOpen(1, 1, width, height, false, ml, mt) + "<hp:tr>" + Tc(0, 0, 1, 1, width, height, bf, false, paras, ml, mt, "TOP") + "</hp:tr></hp:tbl>");
    }

    public void Table(Block b)
    {
        var rows = b.Rows;
        if (rows.Count == 0) return;
        int nc = rows.Max(r => r.Count);
        foreach (var r in rows) while (r.Count < nc) r.Add("");
        int nr = rows.Count;
        int width = Math.Min(TblW, h.Page.TextWidth);

        double[] pct = new double[nc];
        if (b.Widths != null && b.Widths.Length == nc) for (int c = 0; c < nc; c++) pct[c] = b.Widths[c];
        else
            for (int c = 0; c < nc; c++)
            {
                double m = 3;
                for (int r = 0; r < nr; r++) { string s = rows[r][c]; if (s == "^^" || s == "<<") continue; m = Math.Max(m, Math.Min(s.Split("<br>").Max(x => VisLen(x)), 46)); }
                pct[c] = m;
            }
        double sum = pct.Sum();
        int[] cw = pct.Select(p => (int)Math.Round(width * p / sum)).ToArray();
        width = cw.Sum();

        bool[] centerCol = new bool[nc];
        for (int c = 0; c < nc; c++)
        {
            int mx = 0;
            for (int r = b.HeaderRows; r < nr; r++) { string s = rows[r][c]; if (s == "^^" || s == "<<") continue; mx = Math.Max(mx, VisLen(s)); }
            centerCol[c] = b.Kv ? (c % 2 == 0) : mx <= 9;
        }

        const int ml = 425, mt = 170;
        int minRow = b.RowHeight > 0 ? Tw(b.RowHeight) : 0;
        // 행 높이 추정(한글이 열 때 내용에 맞게 다시 잰다)
        int[] rh = new int[nr];
        for (int r = 0; r < nr; r++)
        {
            int best = 1;
            for (int c = 0; c < nc; c++)
            {
                string s = rows[r][c]; if (s == "^^" || s == "<<") continue;
                int span = 1; while (c + span < nc && rows[r][c + span] == "<<") span++;
                int w = 0; for (int k = c; k < c + span; k++) w += cw[k];
                double perLine = Math.Max(1, (w - 2 * ml) / 800.0);
                int lines = s.Split("<br>").Sum(seg => Math.Max(1, (int)Math.Ceiling(VisLen(seg) / perLine)));
                best = Math.Max(best, lines);
            }
            rh[r] = Math.Max(minRow, best * 1500 + 2 * mt);
        }

        var sb = new StringBuilder();
        sb.Append(TblOpen(nr, nc, width, rh.Sum(), b.HeaderRows > 0, ml, mt));
        for (int r = 0; r < nr; r++)
        {
            bool headRow = r < b.HeaderRows;
            sb.Append("<hp:tr>");
            for (int c = 0; c < nc; c++)
            {
                string s = rows[r][c];
                if (s == "<<" || s == "^^") continue;   // 병합으로 덮인 칸은 쓰지 않는다
                int cs = 1; while (c + cs < nc && rows[r][c + cs] == "<<") cs++;
                int rs = 1; while (r + rs < nr && rows[r + rs][c] == "^^") rs++;
                int w = 0; for (int k = c; k < c + cs; k++) w += cw[k];
                int hgt = 0; for (int k = r; k < r + rs; k++) hgt += rh[k];
                bool mark = s.StartsWith("## ");
                if (mark) s = s.Substring(3);
                bool key = (b.Kv && c % 2 == 0) || mark;
                string fill = headRow ? "#D9D9D9" : key ? "#EDEDED" : null;
                int bf = CellBf(r == 0, r + rs >= nr, c == 0, c + cs >= nc, fill);
                bool center = headRow || key || (cs == 1 && centerCol[c]) || (cs > 1 && VisLen(s) <= 12);
                var paras = new StringBuilder();
                foreach (var seg in s.Split("<br>"))
                {
                    bool bul = IsBulletSeg(seg);
                    var f = headRow ? thF : key ? keyF : (center && !bul ? tcF : tlF);
                    paras.Append(CellPara(f, seg, center && !bul));
                }
                sb.Append(Tc(r, c, rs, cs, w, hgt, bf, headRow, paras.ToString(), ml, mt));
            }
            sb.Append("</hp:tr>");
        }
        sb.Append("</hp:tbl>");
        PutTable(sb.ToString());
    }

    // ------------------------------------------------------------------ 그림
    public void Image(string png, double widthMm, bool keepNext = true)
    {
        int pxW, pxH; float dpi;
        using (var im = global::System.Drawing.Image.FromFile(png)) { pxW = im.Width; pxH = im.Height; dpi = im.HorizontalResolution; }
        if (dpi <= 1) dpi = 96;
        double natural = pxW / (double)dpi * 25.4;
        double wMm = widthMm > 0 ? widthMm : Math.Min(natural, 152.0);
        double hMm = wMm * pxH / pxW;
        if (hMm > 215) { wMm *= 215 / hMm; hMm = 215; }
        int W = X.Mm(wMm), H = X.Mm(hMm);
        int dimW = pxW * 75, dimH = pxH * 75;       // 한글은 원본 크기를 픽셀×75(96 dpi 기준 HWPUNIT)로 적는다
        string id = $"image{bins.Count + 1}";
        bins.Add((id, $"BinData/{id}{Path.GetExtension(png).ToLowerInvariant()}", File.ReadAllBytes(png)));
        int oid = objId++;
        string pic =
            $"<hp:pic id=\"{oid}\" zOrder=\"{zOrder++}\" numberingType=\"PICTURE\" textWrap=\"TOP_AND_BOTTOM\" textFlow=\"BOTH_SIDES\" lock=\"0\" dropcapstyle=\"None\" href=\"\" groupLevel=\"0\" instid=\"{oid + 1000000}\" reverse=\"0\">" +
            "<hp:offset x=\"0\" y=\"0\"/>" +
            $"<hp:orgSz width=\"{W}\" height=\"{H}\"/><hp:curSz width=\"{W}\" height=\"{H}\"/>" +
            "<hp:flip horizontal=\"0\" vertical=\"0\"/>" +
            $"<hp:rotationInfo angle=\"0\" centerX=\"{W / 2}\" centerY=\"{H / 2}\" rotateimage=\"1\"/>" +
            "<hp:renderingInfo><hc:transMatrix e1=\"1\" e2=\"0\" e3=\"0\" e4=\"0\" e5=\"1\" e6=\"0\"/><hc:scaMatrix e1=\"1\" e2=\"0\" e3=\"0\" e4=\"0\" e5=\"1\" e6=\"0\"/><hc:rotMatrix e1=\"1\" e2=\"0\" e3=\"0\" e4=\"0\" e5=\"1\" e6=\"0\"/></hp:renderingInfo>" +
            $"<hp:imgRect><hc:pt0 x=\"0\" y=\"0\"/><hc:pt1 x=\"{W}\" y=\"0\"/><hc:pt2 x=\"{W}\" y=\"{H}\"/><hc:pt3 x=\"0\" y=\"{H}\"/></hp:imgRect>" +
            $"<hp:imgClip left=\"0\" right=\"{dimW}\" top=\"0\" bottom=\"{dimH}\"/>" +
            "<hp:inMargin left=\"0\" right=\"0\" top=\"0\" bottom=\"0\"/>" +
            $"<hp:imgDim dimwidth=\"{dimW}\" dimheight=\"{dimH}\"/>" +
            $"<hc:img binaryItemIDRef=\"{id}\" bright=\"0\" contrast=\"0\" effect=\"REAL_PIC\" alpha=\"0\"/>" +
            "<hp:effects/>" +
            $"<hp:sz width=\"{W}\" widthRelTo=\"ABSOLUTE\" height=\"{H}\" heightRelTo=\"ABSOLUTE\" protect=\"0\"/>" +
            "<hp:pos treatAsChar=\"1\" affectLSpacing=\"0\" flowWithText=\"1\" allowOverlap=\"0\" holdAnchorAndSO=\"0\" vertRelTo=\"PARA\" horzRelTo=\"COLUMN\" vertAlign=\"TOP\" horzAlign=\"LEFT\" vertOffset=\"0\" horzOffset=\"0\"/>" +
            "<hp:outMargin left=\"0\" right=\"0\" top=\"0\" bottom=\"0\"/>" +
            "</hp:pic>";
        Pictures++;
        var f = keepNext ? figure : new Fmt(figure.S, DP(figure.P, p => p.KeepWithNext = false), figure.C);
        P(f, $"<hp:run charPrIDRef=\"{f.C}\">{pic}<hp:t/></hp:run>");
    }

    // ------------------------------------------------------------------ 저장
    public void Save()
    {
        if (!started || pendingHead != null) P(body, "");
        var sections = secs.Select(s => $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?><hs:sec {HwpxNs.All}>{s}</hs:sec>").ToList();
        string header = h.ToXml(sections.Count);
        string now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        string title = $"{info.System} {info.Title}(SDD)".Trim();

        var hpf = new StringBuilder();
        hpf.Append($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?><opf:package {HwpxNs.All} version=\"\" unique-identifier=\"\" id=\"\">");
        hpf.Append($"<opf:metadata><opf:title>{T(title)}</opf:title><opf:language>ko</opf:language>");
        hpf.Append($"<opf:meta name=\"creator\" content=\"text\">{T(info.Org.Length > 0 ? info.Org : info.System)}</opf:meta>");
        hpf.Append("<opf:meta name=\"subject\" content=\"text\">Software Design Description</opf:meta><opf:meta name=\"description\" content=\"text\"/>");
        hpf.Append($"<opf:meta name=\"lastsaveby\" content=\"text\">sddgen</opf:meta><opf:meta name=\"CreatedDate\" content=\"text\">{now}</opf:meta><opf:meta name=\"ModifiedDate\" content=\"text\">{now}</opf:meta>");
        hpf.Append($"<opf:meta name=\"date\" content=\"text\">{T(info.Date)}</opf:meta><opf:meta name=\"keyword\" content=\"text\"/></opf:metadata>");
        hpf.Append("<opf:manifest><opf:item id=\"header\" href=\"Contents/header.xml\" media-type=\"application/xml\"/>");
        for (int i = 0; i < sections.Count; i++) hpf.Append($"<opf:item id=\"section{i}\" href=\"Contents/section{i}.xml\" media-type=\"application/xml\"/>");
        hpf.Append("<opf:item id=\"settings\" href=\"settings.xml\" media-type=\"application/xml\"/>");
        foreach (var (id, href, _) in bins) hpf.Append($"<opf:item id=\"{id}\" href=\"{href}\" media-type=\"{Mime(href)}\" isEmbeded=\"1\"/>");
        hpf.Append("</opf:manifest><opf:spine><opf:itemref idref=\"header\" linear=\"yes\"/>");
        for (int i = 0; i < sections.Count; i++) hpf.Append($"<opf:itemref idref=\"section{i}\" linear=\"yes\"/>");
        hpf.Append("</opf:spine></opf:package>");

        var rdf = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">");
        void Part(string file, string type)
        {
            rdf.Append($"<rdf:Description rdf:about=\"\"><ns0:hasPart xmlns:ns0=\"http://www.hancom.co.kr/hwpml/2016/meta/pkg#\" rdf:resource=\"{file}\"/></rdf:Description>");
            rdf.Append($"<rdf:Description rdf:about=\"{file}\"><rdf:type rdf:resource=\"http://www.hancom.co.kr/hwpml/2016/meta/pkg#{type}\"/></rdf:Description>");
        }
        Part("Contents/header.xml", "HeaderFile");
        for (int i = 0; i < sections.Count; i++) Part($"Contents/section{i}.xml", "SectionFile");
        rdf.Append("<rdf:Description rdf:about=\"\"><rdf:type rdf:resource=\"http://www.hancom.co.kr/hwpml/2016/meta/pkg#Document\"/></rdf:Description></rdf:RDF>");

        if (File.Exists(OutPath)) File.Delete(OutPath);
        using (var fs = File.Create(OutPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var utf8 = new UTF8Encoding(false);
            void Add(string name, byte[] data, bool store)
            {
                var e = zip.CreateEntry(name, store ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                using var s = e.Open(); s.Write(data, 0, data.Length);
            }
            void AddT(string name, string text, bool store = false) => Add(name, utf8.GetBytes(text), store);
            AddT("mimetype", "application/hwp+zip", true);
            AddT("version.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?><hv:HCFVersion xmlns:hv=\"http://www.hancom.co.kr/hwpml/2011/version\" tagetApplication=\"WORDPROCESSOR\" major=\"5\" minor=\"1\" micro=\"1\" buildNumber=\"0\" os=\"1\" xmlVersion=\"1.4\" application=\"Hancom Office Hangul\" appVersion=\"12, 0, 0, 0 WIN32LEWindows_10\"/>");
            AddT("Contents/header.xml", header);
            for (int i = 0; i < sections.Count; i++) AddT($"Contents/section{i}.xml", sections[i]);
            foreach (var (_, href, data) in bins) Add(href, data, true);
            AddT("settings.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?><ha:HWPApplicationSetting xmlns:ha=\"http://www.hancom.co.kr/hwpml/2011/app\" xmlns:config=\"urn:oasis:names:tc:opendocument:xmlns:config:1.0\"><ha:CaretPosition listIDRef=\"0\" paraIDRef=\"0\" pos=\"0\"/></ha:HWPApplicationSetting>");
            AddT("Preview/PrvText.txt", preview.Length > 1024 ? preview.ToString(0, 1024) : preview.ToString());
            AddT("META-INF/container.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?><ocf:container xmlns:ocf=\"urn:oasis:names:tc:opendocument:xmlns:container\" xmlns:hpf=\"http://www.hancom.co.kr/schema/2011/hpf\"><ocf:rootfiles><ocf:rootfile full-path=\"Contents/content.hpf\" media-type=\"application/hwpml-package+xml\"/><ocf:rootfile full-path=\"Preview/PrvText.txt\" media-type=\"text/plain\"/><ocf:rootfile full-path=\"META-INF/container.rdf\" media-type=\"application/rdf+xml\"/></ocf:rootfiles></ocf:container>");
            AddT("META-INF/manifest.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?><odf:manifest xmlns:odf=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"/>");
            AddT("Contents/content.hpf", hpf.ToString());
            AddT("META-INF/container.rdf", rdf.ToString());
        }

        // 차례 쪽 번호 자리(hwp-save.ps1용): 차례 문단 번호 ↔ 제목·캡션 문단 번호
        var entries = new List<object>();
        void Pair(List<(int Para, string Text)> toc, List<int> target, string kind)
        {
            int n = Math.Min(toc.Count, target.Count);
            for (int k = 0; k < n; k++) entries.Add(new { kind, toc = toc[k].Para, heading = target[k], text = toc[k].Text });
        }
        Pair(tocH, hPara, "heading"); Pair(tocT, tPara, "table"); Pair(tocF, fPara, "figure");
        string tocPath = Path.ChangeExtension(OutPath, ".toc.json");
        if (entries.Count > 0)
            File.WriteAllText(tocPath, JsonSerializer.Serialize(new { file = Path.GetFileName(OutPath), paragraphs = topIdx + 1, entries },
                new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));
        else if (File.Exists(tocPath)) File.Delete(tocPath);
    }

    static string Mime(string href) => Path.GetExtension(href).ToLowerInvariant() switch
    {
        ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".bmp" => "image/bmp", _ => "application/octet-stream",
    };
}
