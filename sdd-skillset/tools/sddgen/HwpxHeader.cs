using System.Text;

namespace SddGen;

// HWPX Contents/header.xml의 서식 정의 모형.
// 요소·속성 이름과 순서, HWP 5.0 값의 변환 규칙은 공개 변환기(neolord0/hwp2hwpx, hwpxlib)의 출력과 같게 맞췄다.
// 여백·탭 위치는 HWP 바이너리와 같은 "원값"(HWPUNIT의 2배, 홀수면 글자 단위)으로 들고 있다가
// hp:case(HwpUnitChar) 갈래에는 절반 값, hp:default 갈래에는 원값을 쓴다.

static class X
{
    public static string A(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    public static string B(bool b) => b ? "1" : "0";
    /// <summary>COLORREF(0x00BBGGRR) → #RRGGBB, 0xFFFFFFFF → none(hwp2hwpx ValueConvertor.color).</summary>
    public static string Color(uint c)
    {
        if (c == 0xFFFFFFFF) return "none";
        uint r = c & 0xFF, g = (c >> 8) & 0xFF, b = (c >> 16) & 0xFF, a = (c >> 24) & 0xFF;
        return a == 0 ? $"#{r:X2}{g:X2}{b:X2}" : $"#{a:X}{r:X2}{g:X2}{b:X2}";
    }
    public const string CaseNs = "http://www.hancom.co.kr/hwpml/2016/HwpUnitChar";
    public static readonly string[] Langs = { "HANGUL", "LATIN", "HANJA", "JAPANESE", "OTHER", "SYMBOL", "USER" };
    public static readonly string[] LineType = { "NONE", "SOLID", "DOT", "DASH", "DASH_DOT", "DASH_DOT_DOT", "LONG_DASH", "CIRCLE", "DOUBLE_SLIM", "SLIM_THICK", "THICK_SLIM", "SLIM_THICK_SLIM" };
    public static readonly string[] LineWidth = { "0.1 mm", "0.12 mm", "0.15 mm", "0.2 mm", "0.25 mm", "0.3 mm", "0.4 mm", "0.5 mm", "0.6 mm", "0.7 mm", "1.0 mm", "1.5 mm", "2.0 mm", "3.0 mm", "4.0 mm", "5.0 mm" };
    public static string LT(int i) => i >= 0 && i < LineType.Length ? LineType[i] : (i >= 12 && i <= 17 ? "NONE" : "SOLID");
    public static string LW(int i) => i >= 0 && i < LineWidth.Length ? LineWidth[i] : "0.1 mm";
    /// <summary>밑줄·취소선 모양(BorderType2).</summary>
    public static string Shape2(int v, bool strike) => v switch
    {
        0 => "SOLID", 1 => "DASH", 2 => "DOT", 3 => "DASH_DOT", 4 => "DASH_DOT_DOT", 5 => "LONG_DASH", 6 => "CIRCLE",
        7 => "DOUBLE_SLIM", 8 => "SLIM_THICK", 9 => "THICK_SLIM", 10 => "SLIM_THICK_SLIM",
        11 => strike ? "NONE" : "WAVE", 12 => strike ? "NONE" : "DOUBLEWAVE", _ => strike ? "NONE" : "SOLID",
    };
    public static readonly string[] NumFmt = { "DIGIT", "CIRCLED_DIGIT", "ROMAN_CAPITAL", "ROMAN_SMALL", "LATIN_CAPITAL", "LATIN_SMALL", "CIRCLED_LATIN_CAPITAL", "CIRCLED_LATIN_SMALL", "HANGUL_SYLLABLE", "CIRCLED_HANGUL_SYLLABLE", "HANGUL_JAMO", "CIRCLED_HANGUL_JAMO", "HANGUL_PHONETIC", "IDEOGRAPH", "CIRCLED_IDEOGRAPH" };
    public static string NF(int v) => v >= 0 && v < NumFmt.Length ? NumFmt[v] : "DIGIT";
    public static int Mm(double mm) => (int)Math.Round(mm * 7200 / 25.4);
}

sealed class HFont
{
    public string Face = "함초롬바탕", Type = "TTF";
    public string SubstFace, SubstType;
    public byte[] TypeInfo;              // PANOSE 10바이트(없으면 null)
    public void Xml(StringBuilder o, int id)
    {
        o.Append($"<hh:font id=\"{id}\" face=\"{X.A(Face)}\" type=\"{Type}\" isEmbedded=\"0\"");
        if (SubstFace == null && TypeInfo == null) { o.Append("/>"); return; }
        o.Append('>');
        if (SubstFace != null) o.Append($"<hh:substFont face=\"{X.A(SubstFace)}\" type=\"{SubstType ?? "TTF"}\" isEmbedded=\"0\" binaryItemIDRef=\"\"/>");
        if (TypeInfo != null)
        {
            var t = TypeInfo;
            string fam = t[0] switch { 1 => "FCAT_MYUNGJO", 2 => "FCAT_GOTHIC", 3 => "FCAT_SSERIF", 4 => "FCAT_BRUSHSCRIPT", 5 => "FCAT_DECORATIVE", 6 => "FCAT_NONRECTMJ", 7 => "FCAT_NONRECTGT", _ => "FCAT_UNKNOWN" };
            o.Append($"<hh:typeInfo familyType=\"{fam}\" weight=\"{t[2]}\" proportion=\"{t[3]}\" contrast=\"{t[4]}\" strokeVariation=\"{t[5]}\" armStyle=\"{X.B(t[5] != 0)}\" letterform=\"{X.B(t[7] != 0)}\" midline=\"{t[8]}\" xHeight=\"{t[9]}\"/>");
        }
        o.Append("</hh:font>");
    }
}

sealed class HBorder
{
    public string Type = "NONE", Width = "0.1 mm", Color = "#000000";
    public HBorder() { }
    public HBorder(string type, string width, string color) { Type = type; Width = width; Color = color; }
    public HBorder Clone() => (HBorder)MemberwiseClone();
}

sealed class HBorderFill
{
    public bool ThreeD, Shadow, Crooked;
    public string CenterLine = "NONE", Slash = "NONE", BackSlash = "NONE";
    public HBorder Left = new(), Right = new(), Top = new(), Bottom = new(), Diagonal = new("SOLID", "0.1 mm", "#000000");
    public string FillXml;               // hc:fillBrush 전체(없으면 null)
    public static string Solid(string face) => $"<hc:fillBrush><hc:winBrush faceColor=\"{face}\" hatchColor=\"#999999\" alpha=\"0\"/></hc:fillBrush>";
    public HBorderFill Clone() { var c = (HBorderFill)MemberwiseClone(); c.Left = Left.Clone(); c.Right = Right.Clone(); c.Top = Top.Clone(); c.Bottom = Bottom.Clone(); c.Diagonal = Diagonal.Clone(); return c; }
    public static HBorderFill Box(string type, string width, string color, string fill = null)
    {
        var b = new HBorderFill { FillXml = fill != null ? Solid(fill) : null };
        b.Left = new(type, width, color); b.Right = new(type, width, color); b.Top = new(type, width, color); b.Bottom = new(type, width, color);
        return b;
    }
    public void Xml(StringBuilder o, int id)
    {
        o.Append($"<hh:borderFill id=\"{id}\" threeD=\"{X.B(ThreeD)}\" shadow=\"{X.B(Shadow)}\" centerLine=\"{CenterLine}\" breakCellSeparateLine=\"0\">");
        o.Append($"<hh:slash type=\"{Slash}\" Crooked=\"{X.B(Crooked)}\" isCounter=\"0\"/><hh:backSlash type=\"{BackSlash}\" Crooked=\"{X.B(Crooked)}\" isCounter=\"0\"/>");
        void Bd(string n, HBorder b) => o.Append($"<hh:{n} type=\"{b.Type}\" width=\"{b.Width}\" color=\"{b.Color}\"/>");
        Bd("leftBorder", Left); Bd("rightBorder", Right); Bd("topBorder", Top); Bd("bottomBorder", Bottom); Bd("diagonal", Diagonal);
        if (FillXml != null) o.Append(FillXml);
        o.Append("</hh:borderFill>");
    }
}

sealed class HCharPr
{
    public int Height = 1000;
    public string TextColor = "#000000", ShadeColor = "none", SymMark = "NONE";
    public bool UseFontSpace, UseKerning, Bold, Italic, Emboss, Engrave, Sup, Sub;
    public int BorderFill = 2;
    public int[] FontRef = new int[7], Ratio = { 100, 100, 100, 100, 100, 100, 100 }, Spacing = new int[7], RelSz = { 100, 100, 100, 100, 100, 100, 100 }, Offset = new int[7];
    public string UnderType = "NONE", UnderShape = "SOLID", UnderColor = "#000000", StrikeShape = "NONE", StrikeColor = "#000000", Outline = "NONE";
    public string ShadowType = "NONE", ShadowColor = "#B2B2B2";
    public int ShadowX = 10, ShadowY = 10;

    public HCharPr Clone()
    {
        var c = (HCharPr)MemberwiseClone();
        c.FontRef = (int[])FontRef.Clone(); c.Ratio = (int[])Ratio.Clone(); c.Spacing = (int[])Spacing.Clone(); c.RelSz = (int[])RelSz.Clone(); c.Offset = (int[])Offset.Clone();
        return c;
    }
    public string Key() => string.Join(",", Height, TextColor, ShadeColor, SymMark, UseFontSpace, UseKerning, Bold, Italic, Emboss, Engrave, Sup, Sub, BorderFill,
        string.Join("/", FontRef), string.Join("/", Ratio), string.Join("/", Spacing), string.Join("/", RelSz), string.Join("/", Offset), UnderType, UnderShape, UnderColor, StrikeShape, StrikeColor, Outline, ShadowType, ShadowColor, ShadowX, ShadowY);

    public void Xml(StringBuilder o, int id)
    {
        static string L(string n, int[] v) => $"<hh:{n} hangul=\"{v[0]}\" latin=\"{v[1]}\" hanja=\"{v[2]}\" japanese=\"{v[3]}\" other=\"{v[4]}\" symbol=\"{v[5]}\" user=\"{v[6]}\"/>";
        o.Append($"<hh:charPr id=\"{id}\" height=\"{Height}\" textColor=\"{TextColor}\" shadeColor=\"{ShadeColor}\" useFontSpace=\"{X.B(UseFontSpace)}\" useKerning=\"{X.B(UseKerning)}\" symMark=\"{SymMark}\" borderFillIDRef=\"{BorderFill}\">");
        o.Append(L("fontRef", FontRef)).Append(L("ratio", Ratio)).Append(L("spacing", Spacing)).Append(L("relSz", RelSz)).Append(L("offset", Offset));
        if (Italic) o.Append("<hh:italic/>");      // 한글이 저장하는 순서(italic → bold)
        if (Bold) o.Append("<hh:bold/>");
        o.Append($"<hh:underline type=\"{UnderType}\" shape=\"{UnderShape}\" color=\"{UnderColor}\"/>");
        o.Append($"<hh:strikeout shape=\"{StrikeShape}\" color=\"{StrikeColor}\"/>");
        o.Append($"<hh:outline type=\"{Outline}\"/>");
        o.Append($"<hh:shadow type=\"{ShadowType}\" color=\"{ShadowColor}\" offsetX=\"{ShadowX}\" offsetY=\"{ShadowY}\"/>");
        if (Emboss) o.Append("<hh:emboss/>");
        if (Engrave) o.Append("<hh:engrave/>");
        if (Sup) o.Append("<hh:supscript/>");
        if (Sub) o.Append("<hh:subscript/>");
        o.Append("</hh:charPr>");
    }
}

sealed class HTabPr
{
    public bool AutoLeft, AutoRight;
    public List<(int Raw, string Type, string Leader)> Items = new();   // Raw = HWP 원값(HWPUNIT×2)
    public void Xml(StringBuilder o, int id)
    {
        o.Append($"<hh:tabPr id=\"{id}\" autoTabLeft=\"{X.B(AutoLeft)}\" autoTabRight=\"{X.B(AutoRight)}\"");
        if (Items.Count == 0) { o.Append("/>"); return; }
        o.Append('>');
        foreach (var (raw, type, leader) in Items)
            o.Append($"<hp:switch><hp:case hp:required-namespace=\"{X.CaseNs}\"><hh:tabItem pos=\"{raw / 2}\" type=\"{type}\" leader=\"{leader}\"/></hp:case>" +
                     $"<hp:default><hh:tabItem pos=\"{raw}\" type=\"{type}\" leader=\"{leader}\"/></hp:default></hp:switch>");
        o.Append("</hh:tabPr>");
    }
}

sealed class HParaHead
{
    public int Start = 1, Level = 1, WidthAdjust, TextOffset = 50;
    public string Align = "LEFT", TextOffsetType = "PERCENT", NumFormat = "DIGIT", Text = "";
    public bool UseInstWidth = true, AutoIndent = true;
    public long CharPr = 4294967295;
    public string Attrs(bool withStart) =>
        (withStart ? $"start=\"{Start}\" " : "") +
        $"level=\"{Level}\" align=\"{Align}\" useInstWidth=\"{X.B(UseInstWidth)}\" autoIndent=\"{X.B(AutoIndent)}\" widthAdjust=\"{WidthAdjust}\" textOffsetType=\"{TextOffsetType}\" textOffset=\"{TextOffset}\" numFormat=\"{NumFormat}\" charPrIDRef=\"{CharPr}\" checkable=\"0\"";
}

sealed class HNumbering
{
    public int Start;
    public List<HParaHead> Heads = new();
    public void Xml(StringBuilder o, int id)
    {
        o.Append($"<hh:numbering id=\"{id}\" start=\"{Start}\">");
        foreach (var h in Heads) o.Append($"<hh:paraHead {h.Attrs(true)}>{X.A(h.Text)}</hh:paraHead>");
        o.Append("</hh:numbering>");
    }
}

sealed class HBullet
{
    public string Char = "●", CheckedChar = "";
    public HParaHead Head = new() { Level = 0 };
    public void Xml(StringBuilder o, int id)
        => o.Append($"<hh:bullet id=\"{id}\" char=\"{X.A(Char)}\"{(CheckedChar.Length > 0 ? $" checkedChar=\"{X.A(CheckedChar)}\"" : "")} useImage=\"0\"><hh:paraHead {Head.Attrs(false)}/></hh:bullet>");
}

sealed class HParaPr
{
    public int TabPr, Condense;
    public bool FontLineHeight, SnapToGrid = true, SuppressLineNumbers;
    public string Align = "JUSTIFY", VAlign = "BASELINE", HeadType = "NONE";
    public int HeadIdRef, HeadLevel;
    public string BreakLatin = "KEEP_WORD", BreakNonLatin = "KEEP_WORD", LineWrap = "BREAK";
    public bool WidowOrphan, KeepWithNext, KeepLines, PageBreakBefore, AutoSpEng, AutoSpNum;
    // 여백 원값: HWPUNIT×2(짝수) 또는 글자 단위×2+1(홀수). 새로 만드는 값은 Hu()로 넣는다
    public int Intent, Left, Right, Prev, Next;
    public string LsType = "PERCENT";
    public int LsValue = 160;            // PERCENT면 %, 그 밖이면 원값(HWPUNIT×2)
    public int BorderFill = 2, OffL, OffR, OffT, OffB;
    public bool Connect, IgnoreMargin;

    public static int Hu(int hwpunit) => hwpunit * 2;
    public HParaPr Clone() => (HParaPr)MemberwiseClone();
    public string Key() => string.Join(",", TabPr, Condense, FontLineHeight, SnapToGrid, SuppressLineNumbers, Align, VAlign, HeadType, HeadIdRef, HeadLevel, BreakLatin, BreakNonLatin, LineWrap,
        WidowOrphan, KeepWithNext, KeepLines, PageBreakBefore, AutoSpEng, AutoSpNum, Intent, Left, Right, Prev, Next, LsType, LsValue, BorderFill, OffL, OffR, OffT, OffB, Connect, IgnoreMargin);

    static string Mar(string n, int raw, bool caseBranch, bool charable)
    {
        if (!caseBranch) return $"<hc:{n} value=\"{raw}\" unit=\"HWPUNIT\"/>";
        if (charable && (raw & 1) != 0) return $"<hc:{n} value=\"{(raw - 1) / 2}\" unit=\"CHAR\"/>";
        return $"<hc:{n} value=\"{raw / 2}\" unit=\"HWPUNIT\"/>";
    }
    string Margin(bool c) =>
        "<hh:margin>" + Mar("intent", Intent, c, true) + Mar("left", Left, c, true) + Mar("right", Right, c, true) + Mar("prev", Prev, c, false) + Mar("next", Next, c, false) + "</hh:margin>" +
        $"<hh:lineSpacing type=\"{LsType}\" value=\"{(c && LsType != "PERCENT" ? LsValue / 2 : LsValue)}\" unit=\"HWPUNIT\"/>";

    public void Xml(StringBuilder o, int id)
    {
        o.Append($"<hh:paraPr id=\"{id}\" tabPrIDRef=\"{TabPr}\" condense=\"{Condense}\" fontLineHeight=\"{X.B(FontLineHeight)}\" snapToGrid=\"{X.B(SnapToGrid)}\" suppressLineNumbers=\"{X.B(SuppressLineNumbers)}\" checked=\"0\">");
        o.Append($"<hh:align horizontal=\"{Align}\" vertical=\"{VAlign}\"/>");
        o.Append($"<hh:heading type=\"{HeadType}\" idRef=\"{HeadIdRef}\" level=\"{HeadLevel}\"/>");
        o.Append($"<hh:breakSetting breakLatinWord=\"{BreakLatin}\" breakNonLatinWord=\"{BreakNonLatin}\" widowOrphan=\"{X.B(WidowOrphan)}\" keepWithNext=\"{X.B(KeepWithNext)}\" keepLines=\"{X.B(KeepLines)}\" pageBreakBefore=\"{X.B(PageBreakBefore)}\" lineWrap=\"{LineWrap}\"/>");
        o.Append($"<hh:autoSpacing eAsianEng=\"{X.B(AutoSpEng)}\" eAsianNum=\"{X.B(AutoSpNum)}\"/>");
        o.Append($"<hp:switch><hp:case hp:required-namespace=\"{X.CaseNs}\">{Margin(true)}</hp:case><hp:default>{Margin(false)}</hp:default></hp:switch>");
        o.Append($"<hh:border borderFillIDRef=\"{BorderFill}\" offsetLeft=\"{OffL}\" offsetRight=\"{OffR}\" offsetTop=\"{OffT}\" offsetBottom=\"{OffB}\" connect=\"{X.B(Connect)}\" ignoreMargin=\"{X.B(IgnoreMargin)}\"/>");
        o.Append("</hh:paraPr>");
    }
}

sealed class HStyle
{
    public string Type = "PARA", Name = "", EngName = "";
    public int ParaPr, CharPr, Next, LangId = 1042;
    public void Xml(StringBuilder o, int id)
        => o.Append($"<hh:style id=\"{id}\" type=\"{Type}\" name=\"{X.A(Name)}\" engName=\"{X.A(EngName)}\" paraPrIDRef=\"{ParaPr}\" charPrIDRef=\"{CharPr}\" nextStyleIDRef=\"{Next}\" langID=\"{LangId}\" lockForm=\"0\"/>");
}

/// <summary>용지·여백·각주 모양(구역 정의). 템플릿 첫 구역에서 읽고, 없으면 A4 기본값.</summary>
sealed class HPage
{
    public int Width = 59528, Height = 84186, Left = X.Mm(25), Right = X.Mm(25), Top = X.Mm(20), Bottom = X.Mm(15), Header = X.Mm(10), Footer = X.Mm(10), Gutter = X.Mm(0);
    public bool Landscape;
    public string GutterType = "LEFT_ONLY";
    public int ColumnGap = 1134, TabStop = 8000, OutlineShape = 1;
    public int TextWidth => Width - Left - Right - Gutter;
}

/// <summary>header.xml 전체. 목록의 순서가 곧 ID(테두리·번호는 1부터, 나머지는 0부터).</summary>
sealed class HwpxHeader
{
    public readonly List<HFont>[] Fonts = Enumerable.Range(0, 7).Select(_ => new List<HFont>()).ToArray();
    public readonly List<HBorderFill> BorderFills = new();     // id = 인덱스 + 1
    public readonly List<HCharPr> CharPrs = new();
    public readonly List<HTabPr> TabPrs = new();
    public readonly List<HNumbering> Numberings = new();       // id = 인덱스 + 1
    public readonly List<HBullet> Bullets = new();             // id = 인덱스 + 1
    public readonly List<HParaPr> ParaPrs = new();
    public readonly List<HStyle> Styles = new();
    public int[] BeginNum = { 1, 1, 1, 1, 1, 1 };            // page footnote endnote pic tbl equation
    public HPage Page = new();

    readonly Dictionary<string, int> charCache = new(), paraCache = new();

    public int AddBorderFill(HBorderFill b) { BorderFills.Add(b); return BorderFills.Count; }
    public int AddTabPr(HTabPr t) { TabPrs.Add(t); return TabPrs.Count - 1; }
    public int AddStyle(HStyle s) { Styles.Add(s); return Styles.Count - 1; }

    /// <summary>같은 글자 모양이 있으면 그 ID, 없으면 새로 추가.</summary>
    public int CharId(HCharPr c)
    {
        if (charCache.Count == 0) for (int i = 0; i < CharPrs.Count; i++) charCache.TryAdd(CharPrs[i].Key(), i);
        string k = c.Key();
        if (charCache.TryGetValue(k, out int id)) return id;
        CharPrs.Add(c); charCache[k] = CharPrs.Count - 1; return CharPrs.Count - 1;
    }
    public int ParaId(HParaPr p)
    {
        if (paraCache.Count == 0) for (int i = 0; i < ParaPrs.Count; i++) paraCache.TryAdd(ParaPrs[i].Key(), i);
        string k = p.Key();
        if (paraCache.TryGetValue(k, out int id)) return id;
        ParaPrs.Add(p); paraCache[k] = ParaPrs.Count - 1; return ParaPrs.Count - 1;
    }

    /// <summary>글꼴 이름으로 언어 묶음 안의 ID를 찾고, 없으면 추가한다.</summary>
    public int FontId(int lang, string face, string type = "TTF")
    {
        var l = Fonts[lang];
        int i = l.FindIndex(f => f.Face == face);
        if (i >= 0) return i;
        l.Add(new HFont { Face = face, Type = type });
        return l.Count - 1;
    }

    public string ToXml(int secCnt)
    {
        var o = new StringBuilder();
        o.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>");
        o.Append($"<hh:head {HwpxNs.All} version=\"1.4\" secCnt=\"{secCnt}\">");
        o.Append($"<hh:beginNum page=\"{BeginNum[0]}\" footnote=\"{BeginNum[1]}\" endnote=\"{BeginNum[2]}\" pic=\"{BeginNum[3]}\" tbl=\"{BeginNum[4]}\" equation=\"{BeginNum[5]}\"/>");
        o.Append("<hh:refList>");
        o.Append("<hh:fontfaces itemCnt=\"7\">");
        for (int l = 0; l < 7; l++)
        {
            if (Fonts[l].Count == 0) Fonts[l].Add(new HFont { Face = "함초롬바탕" });
            o.Append($"<hh:fontface lang=\"{X.Langs[l]}\" fontCnt=\"{Fonts[l].Count}\">");
            for (int i = 0; i < Fonts[l].Count; i++) Fonts[l][i].Xml(o, i);
            o.Append("</hh:fontface>");
        }
        o.Append("</hh:fontfaces>");
        o.Append($"<hh:borderFills itemCnt=\"{BorderFills.Count}\">");
        for (int i = 0; i < BorderFills.Count; i++) BorderFills[i].Xml(o, i + 1);
        o.Append("</hh:borderFills>");
        o.Append($"<hh:charProperties itemCnt=\"{CharPrs.Count}\">");
        for (int i = 0; i < CharPrs.Count; i++) CharPrs[i].Xml(o, i);
        o.Append("</hh:charProperties>");
        o.Append($"<hh:tabProperties itemCnt=\"{TabPrs.Count}\">");
        for (int i = 0; i < TabPrs.Count; i++) TabPrs[i].Xml(o, i);
        o.Append("</hh:tabProperties>");
        if (Numberings.Count > 0)
        {
            o.Append($"<hh:numberings itemCnt=\"{Numberings.Count}\">");
            for (int i = 0; i < Numberings.Count; i++) Numberings[i].Xml(o, i + 1);
            o.Append("</hh:numberings>");
        }
        if (Bullets.Count > 0)
        {
            o.Append($"<hh:bullets itemCnt=\"{Bullets.Count}\">");
            for (int i = 0; i < Bullets.Count; i++) Bullets[i].Xml(o, i + 1);
            o.Append("</hh:bullets>");
        }
        o.Append($"<hh:paraProperties itemCnt=\"{ParaPrs.Count}\">");
        for (int i = 0; i < ParaPrs.Count; i++) ParaPrs[i].Xml(o, i);
        o.Append("</hh:paraProperties>");
        o.Append($"<hh:styles itemCnt=\"{Styles.Count}\">");
        for (int i = 0; i < Styles.Count; i++) Styles[i].Xml(o, i);
        o.Append("</hh:styles>");
        o.Append("</hh:refList>");
        o.Append("<hh:compatibleDocument targetProgram=\"HWP201X\"><hh:layoutCompatibility/></hh:compatibleDocument>");
        o.Append("<hh:docOption><hh:linkinfo path=\"\" pageInherit=\"0\" footnoteInherit=\"0\"/></hh:docOption>");
        o.Append("<hh:trackchageConfig flags=\"56\"/>");
        o.Append("</hh:head>");
        return o.ToString();
    }
}
