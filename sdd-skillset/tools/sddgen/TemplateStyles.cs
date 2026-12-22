using System.Text;

namespace SddGen;

/// <summary>
/// HWP 템플릿의 서식 정의 전체를 HWPX 머리(header.xml) 모형으로 옮기고, 원고의 역할(본문·제목·표·캡션…)마다 쓸 스타일을 고른다.
/// 템플릿에 없는 역할은 바탕글에서 파생한 서식을 새로 만든다.
/// </summary>
sealed class TemplateStyles
{
    public HwpxHeader Header = new();
    public string Source = "기본 서식";
    public readonly Dictionary<string, (int Style, int Para, int Char)> Roles = new();
    public readonly List<string> Notes = new();

    // 역할 → 템플릿 스타일 이름 후보(앞에서부터). DAPA SDD 템플릿(별첨1-5)의 이름이 먼저 온다
    static readonly (string Role, string[] Names)[] RoleNames =
    {
        ("body", new[] { "03_본문_내용", "본문", "Body", "바탕글" }),
        ("heading", new[] { "02_본문_항목제목", "장절", "개요 1", "Outline 1" }),
        ("caption", new[] { "04_도표그림_제목", "캡션", "Caption" }),
        ("th", new[] { "05_도표내용_항목제목" }),
        ("tc", new[] { "06_도표내용_본문중앙" }),
        ("tl", new[] { "07_도표내용_본문혼합", "06_도표내용_본문중앙" }),
        ("cover_title", new[] { "08_표지_제목" }),
        ("cover_name", new[] { "09_표지_장비명" }),
        ("cover_author", new[] { "10_표지_작성자" }),
        ("toc", new[] { "11_표지_목차", "목차 1", "차례 1" }),
        ("hf", new[] { "12_머리꼬리말", "머리말", "Header" }),
        ("note", new[] { "13_주석", "주석" }),
    };

    // ------------------------------------------------------------------ 템플릿에서
    public static TemplateStyles FromHwp(string path)
    {
        var f = new Hwp5File(path);
        var t = new TemplateStyles { Source = path };
        var h = t.Header;
        uint ver = f.Version;
        bool Over(int a, int b, int c, int d) => ver >= (uint)((a << 24) | (b << 16) | (c << 8) | d);

        int[] idm = null;
        var faces = new List<HFont>();
        var bfs = new List<HBorderFill>();
        var chars = new List<(HCharPr C, int Bf)>();
        var paras = new List<(HParaPr P, int Bf)>();
        foreach (var rec in f.DocInfo)
        {
            var r = new RecReader(rec.Data);
            switch (rec.Tag)
            {
                case 16:   // DOCUMENT_PROPERTIES
                    r.U16();
                    for (int i = 0; i < 6; i++) h.BeginNum[i] = Math.Max(1, (int)r.U16());
                    break;
                case 17:   // ID_MAPPINGS
                {
                    var l = new List<int>();
                    while (r.Has(4)) l.Add(r.S32());
                    idm = l.ToArray();
                    break;
                }
                case 19: faces.Add(Face(r)); break;
                case 20: bfs.Add(BorderFill(r)); break;
                case 21: chars.Add(CharShape(r, Over(5, 0, 2, 1), Over(5, 0, 3, 0))); break;
                case 22: h.TabPrs.Add(TabDef(r)); break;
                case 23: h.Numberings.Add(Numbering(r, Over(5, 0, 2, 5))); break;
                case 24: h.Bullets.Add(Bullet(r)); break;
                case 25: paras.Add(ParaShape(r, Over(5, 0, 1, 7), Over(5, 0, 2, 5))); break;
                case 26: h.Styles.Add(Style(r)); break;
            }
        }
        // 글꼴: ID_MAPPINGS의 언어별 개수대로 차례로 나눈다(한글, 영어, 한자, 일어, 기타, 기호, 사용자)
        int k = 0;
        for (int lang = 0; lang < 7; lang++)
        {
            int n = idm != null && idm.Length > lang + 1 ? idm[lang + 1] : (lang == 0 ? faces.Count : 0);
            for (int i = 0; i < n && k < faces.Count; i++) h.Fonts[lang].Add(faces[k++]);
        }
        // 테두리/배경: 글자·문단 모양이 0번을 가리키면 기본 테두리를 1번에 넣고 나머지를 하나씩 민다(hwp2hwpx와 같은 규칙)
        int shift = chars.Any(c => c.Bf == 0) || paras.Any(p => p.Bf == 0) ? 1 : 0;
        if (shift == 1) h.BorderFills.Add(new HBorderFill());
        h.BorderFills.AddRange(bfs);
        int Ref(int id) => id + shift;
        foreach (var (c, bf) in chars) { c.BorderFill = Ref(bf); h.CharPrs.Add(c); }
        foreach (var (p, bf) in paras) { p.BorderFill = Ref(bf); h.ParaPrs.Add(p); }
        if (h.TabPrs.Count == 0) h.TabPrs.Add(new HTabPr());
        if (h.CharPrs.Count == 0 || h.ParaPrs.Count == 0 || h.Styles.Count == 0)
            throw new ArgumentException($"HWP 템플릿의 서식 정의가 비어 있음: {path}");

        Section(f.Section0, h.Page);
        t.MapRoles();
        return t;
    }

    static HFont Face(RecReader r)
    {
        int prop = r.U8();
        static string Ty(int v) => v switch { 1 => "TTF", 2 => "HFT", _ => "REP" };
        var f = new HFont { Face = r.WStr(), Type = Ty(prop & 3) };
        if ((prop & 0x80) != 0) { int st = r.U8(); f.SubstFace = r.WStr(); f.SubstType = Ty(st & 3); }
        if ((prop & 0x40) != 0) { var ti = r.Bytes(10); if (ti.Length == 10) f.TypeInfo = ti; }
        return f;
    }

    static HBorderFill BorderFill(RecReader r)
    {
        int prop = r.U16();
        var b = new HBorderFill { ThreeD = (prop & 1) != 0, Shadow = (prop & 2) != 0, Crooked = (prop & 0x300) != 0 };
        static string Sl(int v) => v switch { 2 => "CENTER", 3 => "CENTER_BELOW", 6 => "CENTER_ABOVE", 7 => "ALL", _ => "NONE" };
        b.Slash = Sl((prop >> 2) & 7); b.BackSlash = Sl((prop >> 5) & 7);
        b.CenterLine = (prop & 0x2000) == 0 ? "NONE" : ((prop >> 8) & 3) switch { 1 => "HORIZONTAL", 2 => "VERTICAL", 3 => "CROSS", _ => "NONE" };
        HBorder Bd() { int ty = r.U8(), w = r.U8(); uint c = r.U32(); return new HBorder(X.LT(ty), X.LW(w), X.Color(c)); }
        b.Left = Bd(); b.Right = Bd(); b.Top = Bd(); b.Bottom = Bd(); b.Diagonal = Bd();
        uint ft = r.U32();
        if (ft == 0) return b;
        var fill = new StringBuilder();
        if ((ft & 1) != 0)
        {
            uint back = r.U32(), pat = r.U32(); int pt = (sbyte)(byte)r.S32();
            string hs = pt switch { 0 => "HORIZONTAL", 1 => "VERTICAL", 2 => "BACK_SLASH", 3 => "SLASH", 4 => "CROSS", 5 => "CROSS_DIAGONAL", _ => null };
            fill.Append($"<hc:winBrush faceColor=\"{X.Color(back)}\" hatchColor=\"{X.Color(pat)}\"{(hs != null ? $" hatchStyle=\"{hs}\"" : "")} alpha=\"0\"/>");
        }
        if ((ft & 4) != 0)
        {
            int gt = r.S8(); uint ang = r.U32(), cx = r.U32(), cy = r.U32(), blur = r.U32(), cnt = r.U32();
            if (cnt > 64) cnt = 0;
            if (cnt > 2) r.Skip((int)cnt * 4);
            var cols = new List<string>(); for (int i = 0; i < cnt; i++) cols.Add(X.Color(r.U32()));
            string gty = gt switch { 2 => "RADIAL", 3 => "CONICAL", 4 => "SQUARE", _ => "LINEAR" };
            if (cols.Count >= 2)
                fill.Append($"<hc:gradation type=\"{gty}\" angle=\"{ang}\" centerX=\"{cx}\" centerY=\"{cy}\" step=\"{blur}\" colorNum=\"{cols.Count}\" stepCenter=\"50\" alpha=\"0\">{string.Concat(cols.Select(c => $"<hc:color value=\"{c}\"/>"))}</hc:gradation>");
        }
        // 그림 채우기(ft & 2)는 템플릿의 그림 자료를 옮기지 않으므로 뺀다
        if (fill.Length > 0) b.FillXml = "<hc:fillBrush>" + fill + "</hc:fillBrush>";
        return b;
    }

    static (HCharPr, int) CharShape(RecReader r, bool hasBf, bool hasStrikeColor)
    {
        var c = new HCharPr();
        for (int i = 0; i < 7; i++) c.FontRef[i] = r.U16();
        for (int i = 0; i < 7; i++) c.Ratio[i] = r.U8();
        for (int i = 0; i < 7; i++) c.Spacing[i] = r.S8();
        for (int i = 0; i < 7; i++) c.RelSz[i] = r.U8();
        for (int i = 0; i < 7; i++) c.Offset[i] = r.S8();
        c.Height = r.S32();
        uint p = r.U32();
        c.ShadowX = r.S8(); c.ShadowY = r.S8();
        c.TextColor = X.Color(r.U32());
        c.UnderColor = X.Color(r.U32());
        c.ShadeColor = X.Color(r.U32());
        c.ShadowColor = X.Color(r.U32());
        int bf = hasBf && r.Has(2) ? r.U16() : 0;
        uint strikeColor = hasStrikeColor && r.Has(4) ? r.U32() : 0;
        c.Italic = (p & 1) != 0; c.Bold = (p & 2) != 0;
        c.UnderType = ((p >> 2) & 3) switch { 1 => "BOTTOM", 3 => "TOP", _ => "NONE" };
        c.UnderShape = X.Shape2((int)((p >> 4) & 0xF), false);
        c.Outline = ((p >> 8) & 7) switch { 1 => "SOLID", 2 => "DOT", 3 => "THICK", 4 => "DASH", 5 => "DASH_DOT", 6 => "DASH_DOT_DOT", _ => "NONE" };
        c.ShadowType = ((p >> 11) & 3) switch { 1 => "DROP", 2 => "CONTINUOUS", _ => "NONE" };
        c.Emboss = (p & (1 << 13)) != 0; c.Engrave = (p & (1 << 14)) != 0; c.Sup = (p & (1 << 15)) != 0; c.Sub = (p & (1 << 16)) != 0;
        if ((p & (1 << 18)) != 0) { c.StrikeShape = X.Shape2((int)((p >> 26) & 0xF), true); c.StrikeColor = X.Color(strikeColor); }
        string[] sym = { "NONE", "DOT_ABOVE", "RING_ABOVE", "TILDE", "CARON", "SIDE", "COLON", "GRAVE_ACCENT", "ACUTE_ACCENT", "CIRCUMFLEX", "MACRON", "HOOK_ABOVE", "DOT_BELOW" };
        int sm = (int)((p >> 21) & 0xF); c.SymMark = sm < sym.Length ? sym[sm] : "NONE";
        c.UseFontSpace = (p & (1 << 25)) != 0; c.UseKerning = (p & (1 << 30)) != 0;
        return (c, bf);
    }

    static HTabPr TabDef(RecReader r)
    {
        uint p = r.U32();
        var t = new HTabPr { AutoLeft = (p & 1) != 0, AutoRight = (p & 2) != 0 };
        uint n = r.U32();
        for (int i = 0; i < n && r.Has(8); i++)
        {
            int pos = (int)r.U32(); int ty = r.U8(), fill = r.U8(); r.Skip(2);
            t.Items.Add((pos, ty switch { 1 => "RIGHT", 2 => "CENTER", 3 => "DECIMAL", _ => "LEFT" }, X.LT(fill)));
        }
        return t;
    }

    static HParaHead Head(RecReader r, int level)
    {
        uint p = r.U32();
        var h = new HParaHead
        {
            Level = level,
            Align = (p & 3) switch { 1 => "CENTER", 2 => "RIGHT", _ => "LEFT" },
            UseInstWidth = (p & 4) != 0, AutoIndent = (p & 8) != 0,
            TextOffsetType = (p & 16) != 0 ? "HWPUNIT" : "PERCENT",
            NumFormat = X.NF((int)((p >> 5) & 0x1F)),
        };
        h.WidthAdjust = r.U16(); h.TextOffset = r.U16(); h.CharPr = r.U32();
        return h;
    }

    static HNumbering Numbering(RecReader r, bool hasStarts)
    {
        var n = new HNumbering();
        for (int lv = 1; lv <= 7; lv++)
        {
            var h = Head(r, lv);
            string s = r.WStr();
            h.Text = s == "\0" ? "" : s.Replace("\0", "");
            h.Start = 0;
            n.Heads.Add(h);
        }
        n.Start = r.U16();
        if (hasStarts) foreach (var h in n.Heads) h.Start = r.Has(4) ? (int)r.U32() : 0;
        return n;
    }

    static HBullet Bullet(RecReader r)
    {
        var b = new HBullet { Head = Head(r, 0) };
        b.Char = ((char)r.U16()).ToString();
        if (r.Left >= 4) { r.U32(); r.Skip(5); }
        if (r.Left >= 2) { char cc = (char)r.U16(); if (cc != 0) b.CheckedChar = cc.ToString(); }
        if (b.Char == "\0") b.Char = "●";
        return b;
    }

    static (HParaPr, int) ParaShape(RecReader r, bool hasP2, bool hasP3)
    {
        uint p1 = r.U32();
        var p = new HParaPr
        {
            Left = r.S32(), Right = r.S32(), Intent = r.S32(), Prev = r.S32(), Next = r.S32(),
        };
        int lsOld = r.S32();
        p.TabPr = r.U16(); p.HeadIdRef = r.U16();
        int bf = r.U16();
        p.OffL = r.S16(); p.OffR = r.S16(); p.OffT = r.S16(); p.OffB = r.S16();
        uint p2 = hasP2 && r.Has(4) ? r.U32() : 0;
        int ls = lsOld;
        if (hasP3 && r.Has(8)) { r.U32(); ls = (int)r.U32(); }
        p.LsType = (p1 & 3) switch { 1 => "FIXED", 2 => "BETWEEN_LINES", 3 => "AT_LEAST", _ => "PERCENT" };
        p.LsValue = ls;
        p.Align = ((p1 >> 2) & 7) switch { 1 => "LEFT", 2 => "RIGHT", 3 => "CENTER", 4 => "DISTRIBUTE", 5 => "DISTRIBUTE_SPACE", _ => "JUSTIFY" };
        p.BreakLatin = ((p1 >> 5) & 3) switch { 1 => "HYPHENATION", 2 => "BREAK_WORD", _ => "KEEP_WORD" };
        p.BreakNonLatin = (p1 & (1 << 7)) != 0 ? "KEEP_WORD" : "BREAK_WORD";
        p.SnapToGrid = (p1 & (1 << 8)) != 0;
        p.Condense = (int)((p1 >> 9) & 0x7F);
        p.WidowOrphan = (p1 & (1 << 16)) != 0; p.KeepWithNext = (p1 & (1 << 17)) != 0; p.KeepLines = (p1 & (1 << 18)) != 0; p.PageBreakBefore = (p1 & (1 << 19)) != 0;
        p.VAlign = ((p1 >> 20) & 3) switch { 1 => "TOP", 2 => "CENTER", 3 => "BOTTOM", _ => "BASELINE" };
        p.FontLineHeight = (p1 & (1 << 22)) != 0;
        p.HeadType = ((p1 >> 23) & 3) switch { 1 => "OUTLINE", 2 => "NUMBER", 3 => "BULLET", _ => "NONE" };
        p.HeadLevel = (int)((p1 >> 25) & 7);
        p.Connect = (p1 & (1 << 28)) != 0; p.IgnoreMargin = (p1 & (1 << 29)) != 0;
        p.LineWrap = (p2 & 3) != 0 ? "SQUEEZE" : "BREAK";
        p.AutoSpEng = (p2 & 16) != 0; p.AutoSpNum = (p2 & 32) != 0; p.SuppressLineNumbers = (p2 & 64) != 0;
        return (p, bf);
    }

    static HStyle Style(RecReader r)
    {
        var s = new HStyle { Name = r.WStr(), EngName = r.WStr() };
        int prop = r.U8();
        s.Type = (prop & 7) == 1 ? "CHAR" : "PARA";
        s.Next = r.U8();
        s.LangId = r.S16();
        s.ParaPr = r.U16();
        s.CharPr = r.U16();
        return s;
    }

    /// <summary>첫 구역 정의(secd)의 용지 설정.</summary>
    static void Section(List<Hwp5File.Rec> recs, HPage pg)
    {
        int i = recs.FindIndex(x => x.Tag == 71 && x.Data.Length >= 4 && Encoding.ASCII.GetString(x.Data, 0, 4) == "dces");
        if (i < 0) return;
        var r = new RecReader(recs[i].Data);
        r.Skip(4); r.U32();
        pg.ColumnGap = r.U16(); r.U16(); r.U16();
        int tab = (int)r.U32(); if (tab > 0) pg.TabStop = tab;
        pg.OutlineShape = r.U16();
        var pd = recs.Skip(i + 1).FirstOrDefault(x => x.Tag == 73);
        if (pd == null) return;
        var q = new RecReader(pd.Data);
        pg.Width = (int)q.U32(); pg.Height = (int)q.U32();
        pg.Left = (int)q.U32(); pg.Right = (int)q.U32(); pg.Top = (int)q.U32(); pg.Bottom = (int)q.U32();
        pg.Header = (int)q.U32(); pg.Footer = (int)q.U32(); pg.Gutter = (int)q.U32();
        uint prop = q.U32();
        pg.Landscape = (prop & 1) != 0;
        pg.GutterType = ((prop >> 1) & 3) switch { 1 => "LEFT_RIGHT", 2 => "TOP_BOTTOM", _ => "LEFT_ONLY" };
    }

    // ------------------------------------------------------------------ 기본 서식(템플릿이 없을 때)
    public static TemplateStyles Default()
    {
        var t = new TemplateStyles();
        var h = t.Header;
        string[] faces = { "함초롬바탕", "함초롬돋움", "돋움체" };
        for (int l = 0; l < 7; l++) foreach (var f in faces) h.Fonts[l].Add(new HFont { Face = f });
        h.BorderFills.Add(new HBorderFill());                                     // 1: 없음
        h.BorderFills.Add(new HBorderFill { FillXml = "<hc:fillBrush><hc:winBrush faceColor=\"none\" hatchColor=\"#999999\" alpha=\"0\"/></hc:fillBrush>" });   // 2: 글자 테두리 없음
        h.TabPrs.Add(new HTabPr());
        h.Numberings.Add(new HNumbering { Start = 0, Heads = Enumerable.Range(1, 7).Select(lv => new HParaHead { Level = lv, Text = $"^{lv}.", Start = 1 }).ToList() });
        HCharPr C(int pt10, int face, bool bold = false, string color = "#000000")
        {
            var c = new HCharPr { Height = pt10 * 10, Bold = bold, TextColor = color };
            for (int i = 0; i < 7; i++) c.FontRef[i] = face;
            return c;
        }
        HParaPr P(string align, int ls = 160) => new() { Align = align, LsValue = ls, SnapToGrid = true, BreakNonLatin = "KEEP_WORD" };
        int S(string name, string eng, HParaPr p, HCharPr c)
        {
            int pi = h.ParaId(p), ci = h.CharId(c);
            return h.AddStyle(new HStyle { Name = name, EngName = eng, ParaPr = pi, CharPr = ci, Next = h.Styles.Count });
        }
        S("바탕글", "Normal", P("JUSTIFY"), C(100, 0));
        S("02_본문_항목제목", "Heading", P("LEFT"), C(110, 1, true));
        S("03_본문_내용", "Body", P("JUSTIFY"), C(110, 0));
        S("04_도표그림_제목", "Caption", P("CENTER"), C(100, 1, true));
        S("05_도표내용_항목제목", "Table Head", P("CENTER", 130), C(95, 1, true));
        S("06_도표내용_본문중앙", "Table Center", P("CENTER", 130), C(95, 0));
        S("07_도표내용_본문혼합", "Table Text", P("JUSTIFY", 130), C(95, 0));
        S("08_표지_제목", "Cover Title", P("CENTER"), C(210, 1, true));
        S("09_표지_장비명", "Cover Name", P("CENTER"), C(180, 1, true));
        S("10_표지_작성자", "Cover Author", P("CENTER"), C(120, 0));
        S("11_표지_목차", "TOC", P("JUSTIFY"), C(110, 0));
        S("12_머리꼬리말", "Header Footer", P("JUSTIFY", 130), C(90, 1));
        S("13_주석", "Note", P("JUSTIFY", 140), C(90, 0, false, "#404040"));
        foreach (var st in h.Styles) st.Next = h.Styles.IndexOf(st);
        t.MapRoles();
        return t;
    }

    // ------------------------------------------------------------------ 역할 대응
    void MapRoles()
    {
        var st = Header.Styles;
        int normal = Math.Max(0, st.FindIndex(s => s.Name == "바탕글"));
        foreach (var (role, names) in RoleNames)
        {
            int id = -1;
            foreach (var n in names) { id = st.FindIndex(s => s.Type == "PARA" && s.Name == n); if (id >= 0) break; }
            if (id < 0) { id = normal; Notes.Add($"{role}: 템플릿에 [{string.Join(", ", names)}] 스타일이 없어 바탕글에서 파생"); }
            var s = st[id];
            int para = Math.Clamp(s.ParaPr, 0, Header.ParaPrs.Count - 1), chr = Math.Clamp(s.CharPr, 0, Header.CharPrs.Count - 1);
            Roles[role] = (id, para, chr);
        }
    }

    public string Describe()
    {
        var o = new StringBuilder();
        o.AppendLine($"HWPX 서식 원본: {Source}");
        var h = Header;
        o.AppendLine($"글꼴 {string.Join("/", h.Fonts.Select(f => f.Count))}(한글/영문/한자/일어/기타/기호/사용자), 테두리 {h.BorderFills.Count}, 글자 모양 {h.CharPrs.Count}, 탭 {h.TabPrs.Count}, 번호 {h.Numberings.Count}, 글머리표 {h.Bullets.Count}, 문단 모양 {h.ParaPrs.Count}, 스타일 {h.Styles.Count}");
        o.AppendLine($"용지 {h.Page.Width / 7200.0 * 25.4:F0}×{h.Page.Height / 7200.0 * 25.4:F0}mm{(h.Page.Landscape ? " 가로" : "")}, 여백 왼 {h.Page.Left / 7200.0 * 25.4:F0} 오 {h.Page.Right / 7200.0 * 25.4:F0} 위 {h.Page.Top / 7200.0 * 25.4:F0} 아래 {h.Page.Bottom / 7200.0 * 25.4:F0} 머리말 {h.Page.Header / 7200.0 * 25.4:F0} 꼬리말 {h.Page.Footer / 7200.0 * 25.4:F0} 제본 {h.Page.Gutter / 7200.0 * 25.4:F0}mm");
        o.AppendLine("역할별 스타일:");
        foreach (var (role, (s, p, c)) in Roles)
        {
            var cp = h.CharPrs[c]; var pp = h.ParaPrs[p];
            string face = h.Fonts[0].Count > cp.FontRef[0] ? h.Fonts[0][cp.FontRef[0]].Face : "?";
            o.AppendLine($"  {role,-13} 스타일 {s} '{h.Styles[s].Name}'  문단 {p}({pp.Align}, 줄 간격 {pp.LsValue}{(pp.LsType == "PERCENT" ? "%" : "")})  글자 {c}({cp.Height / 100.0}pt {face}{(cp.Bold ? " 굵게" : "")} {cp.TextColor})");
        }
        foreach (var n in Notes) o.AppendLine("  참고: " + n);
        return o.ToString();
    }
}
