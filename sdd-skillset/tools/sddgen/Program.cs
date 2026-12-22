using System.Text;
using System.Text.Json.Nodes;
using SddGen;
using J = SddCheck.JsonExt;

// sddgen — 검증을 통과한 원고(50_manuscript)를 DOCX와 HWPX로 조립한다.
// HWPX는 HWP 템플릿의 서식 정의(글꼴·글자 모양·문단 모양·테두리·스타일)를 읽어 그대로 쓴다. 한글에서 열어 .hwp로 저장한다(sdd.cmd hwp).
Console.OutputEncoding = new UTF8Encoding(false);
const string Usage = """
    sddgen — SDD 원고 조립기(원고 마크업 → DOCX, HWPX)

    사용법:
      sddgen build --work <작업 폴더> [--format all|docx|hwpx] [--out <파일>] [--template <템플릿.hwp>]
                   [--manuscript <폴더>] [--figures <폴더>] [--no-front]
                    50_manuscript/order.txt 순서로 원고를 이어 붙여 80_output/SDD.docx와 SDD.hwpx를 만든다.
                    흐름도(```flow)는 그림으로 그려 60_figures/png에 저장하고, 그림: {fig=id}는 60_figures/png/<id>.png를 넣는다.
                    표지·경고·서명·제개정 이력·목차는 project.yaml의 document: 값으로 만든다.
                    HWPX 서식: --template, project.yaml document.template_hwp, 스킬 세트 templates/dapa-sdd/*.hwp 순으로 찾고,
                    없으면 기본 서식을 쓴다.
      sddgen figs  --work <작업 폴더>        흐름도만 60_figures/png에 그린다(sddcheck verify 전에 실행하면 그림 오류가 사라짐)
      sddgen validate <파일.docx|파일.hwpx>  형식 검사와 남은 마크업 찾기
      sddgen styles <템플릿.hwp> [--out <폴더>]
                    HWP 템플릿의 서식 정의를 읽어 header.xml과 역할별 서식 대응표(style_map.txt)로 내보낸다(점검용)
    종료 코드: 0 정상, 1 빠진 그림·채우지 않은 자리 등 경고 있음(파일은 만듦), 2 사용법·입력 오류
    """;
try { return Run(args); }
catch (Exception e) when (e is IOException or ArgumentException or FormatException or UnauthorizedAccessException or SddCheck.Yaml.YamlException)
{ Console.Error.WriteLine("sddgen: " + e.Message); return 2; }

static int Run(string[] args)
{
    if (args.Length == 0 || args[0] is "-h" or "--help" or "help") { Console.WriteLine(Usage); return args.Length == 0 ? 2 : 0; }
    var rest = args.Skip(1).ToList();
    string Opt(string n) { int i = rest.IndexOf(n); if (i < 0) return null; if (i + 1 >= rest.Count) throw new ArgumentException($"{n} 값 없음"); var v = rest[i + 1]; rest.RemoveRange(i, 2); return v; }
    bool Flag(string n) => rest.Remove(n);
    switch (args[0])
    {
        case "validate":
            if (rest.Count != 1) throw new ArgumentException("validate <파일.docx|파일.hwpx>");
            return rest[0].EndsWith(".hwpx", StringComparison.OrdinalIgnoreCase) ? HwpxCheck.Validate(rest[0], Console.Out) : Validate(rest[0]);
        case "styles":
        {
            string outDir = Opt("--out");
            if (rest.Count != 1) throw new ArgumentException("styles <템플릿.hwp> [--out <폴더>]");
            var th = TemplateStyles.FromHwp(Path.GetFullPath(rest[0]));
            outDir = Path.GetFullPath(outDir ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(rest[0])), "hwpx-styles"));
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "header.xml"), th.Header.ToXml(1), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "style_map.txt"), th.Describe(), new UTF8Encoding(false));
            Console.WriteLine(th.Describe());
            Console.WriteLine($"→ {outDir}");
            return 0;
        }
        case "figs":
        case "build":
        {
            string work = Path.GetFullPath(Opt("--work") ?? throw new ArgumentException("--work <작업 폴더> 필요"));
            string ms = Opt("--manuscript") ?? Path.Combine(work, "50_manuscript");
            string figs = Opt("--figures") ?? Path.Combine(work, "60_figures", "png");
            string outPath = Opt("--out") ?? Path.Combine(work, "80_output", "SDD.docx");
            string format = (Opt("--format") ?? "all").ToLowerInvariant();
            if (format is not ("all" or "docx" or "hwpx")) throw new ArgumentException("--format 은 all, docx, hwpx 중 하나");
            string template = Opt("--template");
            bool noFront = Flag("--no-front");
            if (rest.Count > 0) throw new ArgumentException($"알 수 없는 인자: {string.Join(" ", rest)}");
            return Build(work, ms, figs, outPath, args[0] == "figs", noFront, format, template);
        }
        default:
            Console.WriteLine(Usage);
            return 2;
    }
}

static int Build(string work, string ms, string figDir, string outPath, bool figsOnly, bool noFront, string format, string template)
{
    string orderPath = Path.Combine(ms, "order.txt");
    if (!File.Exists(orderPath)) throw new ArgumentException($"조립 순서 파일 없음: {orderPath} (sddrun write가 만든다)");
    var order = File.ReadAllLines(orderPath, Encoding.UTF8).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToList();
    var blocks = new List<Block>();
    var warn = new List<string>();
    foreach (var f in order)
    {
        string p = Path.Combine(ms, f);
        if (!File.Exists(p)) { warn.Add($"원고 파일 없음: {f}"); continue; }
        blocks.AddRange(Markup.Parse(p));
    }
    warn.AddRange(Markup.Warnings);
    Directory.CreateDirectory(figDir);

    // ---------------------------------------------------------------- 흐름도 그림
    int drawn = 0;
    foreach (var b in blocks.Where(b => b.Kind == BK.Flow))
    {
        string png = Path.Combine(figDir, b.FigKey + ".png");
        if (b.Items.Count < 2) { warn.Add($"{b.Src}: 흐름도 상자가 {b.Items.Count}개(2개 이상 필요)"); continue; }
        if (!File.Exists(png) || File.GetLastWriteTimeUtc(png) < File.GetLastWriteTimeUtc(Path.Combine(ms, b.Src.Split(':')[0]))) { FlowRender.Render(b, png); drawn++; }
    }
    Console.WriteLine($"흐름도 {blocks.Count(b => b.Kind == BK.Flow)}개(새로 그림 {drawn}개) → {figDir}");
    if (figsOnly) { foreach (var w0 in warn) Console.Error.WriteLine("경고 " + w0); return 0; }

    // ---------------------------------------------------------------- 번호·목차
    int tno = 0, fno = 0;
    var refs = new Dictionary<string, string>();
    var tables = new List<(string, string)>();
    var figs = new List<(string, string)>();
    var toc = new List<(string, string)>();
    foreach (var b in blocks)
    {
        if (b.Kind == BK.Table && b.Text.Length > 0) { b.Number = ++tno; tables.Add(("TableofFigures", $"표 {tno}. {b.Text}")); if (b.Id != null) refs[b.Id] = $"표 {tno}"; }
        if (b.Kind == BK.Figure || b.Kind == BK.Flow) { b.Number = ++fno; figs.Add(("TableofFigures", $"그림 {fno}. {b.Text}")); if (b.Id != null) refs[b.Id] = $"그림 {fno}"; }
        if (b.Kind == BK.Heading && b.Level <= 4) toc.Add(($"TOC{b.Level}", b.Text));
    }

    // ---------------------------------------------------------------- 문서 정보(project.yaml)
    var pj = File.Exists(Path.Combine(work, "project.yaml")) ? SddCheck.Yaml.Load(Path.Combine(work, "project.yaml")) : null;
    var d = pj?["document"];
    var prj = pj?["project"];
    var info = new DocInfo
    {
        System = J.Str(prj, "system_name") ?? J.Str(pj?["system"], "name") ?? "시스템",
        Abbr = J.Str(prj, "abbr") ?? "SYS",
        Baseline = J.Str(prj, "baseline") ?? "",
        DocNo = J.Str(d, "doc_no") ?? $"{J.Str(prj, "abbr") ?? "SYS"}-SDD-001",
        Title = J.Str(d, "title") ?? "소프트웨어설계기술서",
        Subtitle = J.Str(d, "subtitle") ?? "(Software Design Description)",
        SystemDesc = J.Str(d, "system_desc") ?? "",
        Version = J.Str(d, "version") ?? "1.0",
        Date = J.Str(d, "date") is { Length: > 0 } dt ? dt : DateTime.Now.ToString("yyyy. MM. dd."),
        Org = J.Str(d, "org") ?? "",
        BasisNote = J.Str(d, "basis_note") ?? "",
        RevisionNote = J.Str(d, "revision_note") ?? "",
        Cover = J.Str(d, "cover_image") is { Length: > 0 } ci ? Path.Combine(work, ci) : null,
    };

    // ---------------------------------------------------------------- 쓰기(DOCX, HWPX)
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
    string stem = Path.ChangeExtension(Path.GetFullPath(outPath), null);
    var writers = new List<ISddWriter>();
    if (format is "all" or "docx") writers.Add(new DocxOut(stem + ".docx", refs, info));
    if (format is "all" or "hwpx")
    {
        string tpl = ResolveTemplate(work, pj, template, warn);
        var th = tpl != null ? TemplateStyles.FromHwp(tpl) : TemplateStyles.Default();
        Console.WriteLine(tpl != null ? $"HWPX 서식: {tpl}" : "HWPX 서식: 기본 서식(HWP 템플릿을 찾지 못함)");
        writers.Add(new HwpxWriter(stem + ".hwpx", th, refs, info));
    }
    // 그림 파일 경로는 한 번만 찾는다
    string FigPath(Block b) => b.Kind == BK.Flow
        ? Path.Combine(figDir, b.FigKey + ".png")
        : b.Img != null
            ? new[] { Path.Combine(work, b.Img), Path.Combine(ms, b.Img) }.FirstOrDefault(File.Exists)
            : (b.FigId != null ? Path.Combine(figDir, b.FigId + ".png") : null);
    int missing = 0;
    foreach (var b in blocks.Where(b => b.Kind is BK.Flow or BK.Figure))
    {
        string png = FigPath(b);
        if (png != null && File.Exists(png)) continue;
        missing++;
        if (b.Kind == BK.Figure) warn.Add($"{b.Src}: 그림 파일 없음 {b.Img ?? $"60_figures/png/{b.FigId}.png"} (그림을 넣고 다시 조립)");
    }
    foreach (var w in writers)
    {
        if (!noFront) w.Front(info, toc, tables, figs);
        bool firstH1 = true;
        foreach (var b in blocks)
        {
            switch (b.Kind)
            {
                case BK.Heading: w.Heading(b.Level, b.Text, b.Level == 1 && firstH1); if (b.Level == 1) firstH1 = false; break;
                case BK.Para: w.Body(b.Text); break;
                case BK.Bullet: w.Bullet(b.Level, b.Text); break;
                case BK.Note: w.Note(b.Text); break;
                case BK.Equation: w.Equation(b.Text); break;
                case BK.Code: w.Code(b.Lines); break;
                case BK.Box: w.Box(b.Lines); break;
                case BK.PageBreak: w.PageBreak(); break;
                case BK.Table:
                    if (b.Text.Length > 0) w.Caption("표", b.Number, b.Text, true);
                    w.Table(b);
                    break;
                case BK.Flow:
                case BK.Figure:
                {
                    string png = FigPath(b);
                    double mm = b.Kind == BK.Flow ? (b.ImgWidthMm > 0 ? b.ImgWidthMm : (b.Dir.StartsWith("가로") ? 155 : 140)) : b.ImgWidthMm;
                    if (png != null && File.Exists(png)) w.Image(png, mm);
                    else w.Body($"【그림 없음: {(b.Kind == BK.Flow ? b.FigKey : b.Img ?? $"60_figures/png/{b.FigId}.png")}】");
                    w.Caption("그림", b.Number, b.Text, false);
                    break;
                }
            }
        }
        w.Save();
    }
    foreach (var w0 in warn) Console.Error.WriteLine("경고 " + w0);
    foreach (var w in writers)
        Console.WriteLine($"{w.Kind}: 원고 {order.Count}개, 제목 {blocks.Count(x => x.Kind == BK.Heading)}개, 표 {tno}개, 그림 {fno}개(빠짐 {missing}) → {w.OutPath}");
    Console.WriteLine(writers.Any(w => w.Kind == "HWPX")
        ? "다음: .\\sdd.cmd hwp -Work <작업 폴더> (한글이 있는 PC) 또는 한글에서 SDD.hwpx를 열어 차례 쪽 번호를 확인하고 .hwp로 저장한다"
        : "다음: 한글에서 파일을 열어 목차를 갱신(도구 → 차례 새로 고침)하고 .hwp로 저장한다");
    return warn.Count > 0 ? 1 : 0;
}

/// <summary>HWPX 서식에 쓸 HWP 템플릿: --template → project.yaml document.template_hwp → 스킬 세트 templates/dapa-sdd/*.hwp.</summary>
static string ResolveTemplate(string work, JsonNode pj, string explicitPath, List<string> warn)
{
    if (explicitPath != null)
    {
        string p = Path.GetFullPath(explicitPath);
        if (!File.Exists(p)) throw new ArgumentException($"템플릿 파일 없음: {p}");
        return p;
    }
    if (J.Str(pj?["document"], "template_hwp") is { Length: > 0 } tp)
    {
        string p = Path.IsPathRooted(tp) ? tp : Path.GetFullPath(Path.Combine(work, tp));
        if (File.Exists(p)) return p;
        warn.Add($"project.yaml document.template_hwp 파일 없음: {p} (기본 템플릿을 찾는다)");
    }
    var roots = new List<string>();
    if (J.Str(pj, "skillset_dir") is { Length: > 0 } sd) roots.Add(Path.IsPathRooted(sd) ? sd : Path.GetFullPath(Path.Combine(work, sd)));
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) roots.Add(d.FullName);
    foreach (var r in roots)
    {
        string dir = Path.Combine(r, "templates", "dapa-sdd");
        if (!Directory.Exists(dir)) continue;
        var hwp = Directory.GetFiles(dir, "*.hwp").OrderBy(x => x, StringComparer.Ordinal).FirstOrDefault();
        if (hwp != null) return hwp;
    }
    return null;
}

static int Validate(string path)
{
    using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(path, false);
    var v = new DocumentFormat.OpenXml.Validation.OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2016);
    var errs = v.Validate(doc).ToList();
    foreach (var e in errs.Take(30)) Console.WriteLine($"오류 {e.Part?.Uri} {e.Path?.XPath} : {e.Description}");
    var body = doc.MainDocumentPart!.Document.Body!;
    var paras = body.Descendants<DocumentFormat.OpenXml.Wordprocessing.Paragraph>().ToList();
    int H(int n) => paras.Count(p => p.ParagraphProperties?.ParagraphStyleId?.Val?.Value == $"Heading{n}");
    Console.WriteLine($"형식 오류 {errs.Count}; 문단 {paras.Count}; 표 {body.Descendants<DocumentFormat.OpenXml.Wordprocessing.Table>().Count()}; 그림 {doc.MainDocumentPart.ImageParts.Count()}");
    Console.WriteLine($"제목 수준별 H1 {H(1)} H2 {H(2)} H3 {H(3)} H4 {H(4)} H5 {H(5)} H6 {H(6)}");
    var paraTexts = paras.Select(p => string.Concat(p.Descendants<DocumentFormat.OpenXml.Wordprocessing.Text>().Select(t => t.Text))).ToList();
    var (leftMsgs, left) = Leftover.Find(paraTexts);
    foreach (var m in leftMsgs) Console.WriteLine(m);
    Console.WriteLine($"글자 수 {paraTexts.Sum(t => t.Length)}");
    return errs.Count == 0 && left == 0 ? 0 : 1;
}

class DocInfo
{
    public string System, Abbr, Baseline, DocNo, Title, Subtitle, SystemDesc, Version, Date, Org, BasisNote, RevisionNote, Cover;
}

static class Front
{
    const string Sans = "<w:rFonts w:ascii=\"Arial\" w:hAnsi=\"Arial\" w:eastAsia=\"돋움\" w:cs=\"Arial\"/>";

    static string R(string text, int halfPt, bool bold = false, string color = null)
        => $"<w:r><w:rPr>{Sans}{(bold ? "<w:b/><w:bCs/>" : "")}{(color != null ? $"<w:color w:val=\"{color}\"/>" : "")}<w:sz w:val=\"{halfPt}\"/><w:szCs w:val=\"{halfPt}\"/></w:rPr><w:t xml:space=\"preserve\">{DocWriter.Esc(text)}</w:t></w:r>";

    static string Para(string runs, string jc = "center", int before = 0, int after = 0, string extra = "")
        => $"<w:p><w:pPr><w:spacing w:before=\"{before}\" w:after=\"{after}\" w:line=\"264\" w:lineRule=\"auto\"/>{extra}<w:jc w:val=\"{jc}\"/></w:pPr>{runs}</w:p>";

    public static void Write(DocWriter w, DocInfo i, List<(string, string)> toc, List<(string, string)> tables, List<(string, string)> figs)
    {
        // ---------------- 표지
        string ind = "<w:ind w:left=\"5670\"/>";
        w.Raw(Para(R($"문서번호 : {i.DocNo}", 20), "left", 0, 40, ind));
        w.Raw(Para(R($"제정일자 : {i.Date}", 20), "left", 0, 40, ind));
        w.Raw(Para(R("개정일자 : -", 20), "left", 0, 40, ind));
        w.Raw(Para(R(i.System, 36, true), "center", 1300, 60));
        w.Raw(Para(R(i.SystemDesc, 24), "center", 0, 500));
        w.Raw(Para(R(i.Title, 56, true), "center", 0, 120));
        w.Raw(Para(R(i.Subtitle, 32), "center", 0, 120));
        w.Raw(Para(R($"(Ver {i.Version})", 28), "center", 0, 360));
        if (i.Cover != null && File.Exists(i.Cover)) w.Image(i.Cover, 118, false);
        w.Raw(Para(R(i.Date, 28), "center", 500, 900));
        w.Raw(Para(R(i.Org.Length > 0 ? i.Org : i.System, 32, true), "center", 0, 60));
        w.Raw(Para(R(i.DocNo, 20, false, "595959"), "center", 0, 0));
        w.PageBreak();

        // ---------------- 경고
        w.Raw(Para(R("경   고", 64, true, "C00000"), "center", 1200, 600));
        var box = new StringBuilder();
        box.Append("<w:tbl><w:tblPr><w:tblW w:w=\"7800\" w:type=\"dxa\"/><w:jc w:val=\"center\"/><w:tblBorders><w:top w:val=\"double\" w:sz=\"6\" w:color=\"000000\"/><w:left w:val=\"double\" w:sz=\"6\" w:color=\"000000\"/><w:bottom w:val=\"double\" w:sz=\"6\" w:color=\"000000\"/><w:right w:val=\"double\" w:sz=\"6\" w:color=\"000000\"/></w:tblBorders><w:tblLayout w:type=\"fixed\"/><w:tblCellMar><w:top w:w=\"340\" w:type=\"dxa\"/><w:left w:w=\"340\" w:type=\"dxa\"/><w:bottom w:w=\"340\" w:type=\"dxa\"/><w:right w:w=\"340\" w:type=\"dxa\"/></w:tblCellMar></w:tblPr><w:tblGrid><w:gridCol w:w=\"7800\"/></w:tblGrid><w:tr><w:tc><w:tcPr><w:tcW w:w=\"7800\" w:type=\"dxa\"/></w:tcPr>");
        box.Append(Para(R("본 책자를 취급함에 있어 다음사항을 유의하시기 바랍니다.", 26, true), "center", 0, 360));
        box.Append(Para(R("●  목적 이외의 불필요한 제공을 금함", 24), "left", 0, 200, "<w:ind w:left=\"700\"/>"));
        box.Append(Para(R("●  발행권자의 승인 없이 복제, 복사 및 인용을 금함", 24), "left", 0, 200, "<w:ind w:left=\"700\"/>"));
        string basis = i.BasisNote.Length > 0 ? i.BasisNote : $"본 문서는 {i.System}{(i.Baseline.Length > 0 ? " 기준선 " + i.Baseline : "")} 소스코드를 근거로 작성됨";
        box.Append(Para(R("●  " + basis, 24), "left", 0, 0, "<w:ind w:left=\"700\"/>"));
        box.Append("</w:tc></w:tr></w:tbl>");
        w.Raw(box.ToString());
        w.Raw(Para("", "center", 0, 900));
        var sign = new Block { Kind = BK.Table, HeaderRows = 1, Widths = new[] { 16, 21, 21, 21, 21 }, RowHeight = 560 };
        sign.Rows.Add(new() { "구 분", "작 성 자", "검 토 자 1", "검 토 자 2", "승 인 자" });
        foreach (var k in new[] { "소 속", "성 명", "서 명", "일 자" }) sign.Rows.Add(new() { k, "", "", "", "" });
        w.Table(sign);
        w.PageBreak();

        // ---------------- 제·개정 이력
        w.P("FrontTitle", "제·개정 이력서");
        var rev = new Block { Kind = BK.Table, HeaderRows = 1, Widths = new[] { 16, 12, 52, 20 }, RowHeight = 520 };
        rev.Rows.Add(new() { "제·개정일자", "버전번호", "개 정 내 용", "관 련 근 거" });
        string revNote = i.RevisionNote.Length > 0 ? i.RevisionNote : i.Baseline.Length > 0 ? $"소스코드 기준선 {i.Baseline} 기준" : "";
        rev.Rows.Add(new() { i.Date, "V" + i.Version, "신규 작성" + (revNote.Length > 0 ? $"<br>({revNote})" : ""), "-" });
        for (int k = 0; k < 9; k++) rev.Rows.Add(new() { "", "", "", "" });
        w.Table(rev);
        w.PageBreak();

        // ---------------- 목차
        w.P("FrontTitle", "목     차");
        w.TocField("TOC \\o \"1-4\" \\h \\z \\u", toc);
        w.PageBreak();
        w.P("FrontTitle", "표   목   차");
        w.TocField("TOC \\h \\z \\c \"표\"", tables);
        w.PageBreak();
        w.P("FrontTitle", "그 림 목 차");
        w.TocField("TOC \\h \\z \\c \"그림\"", figs);
        w.SectionBreakFront();
    }
}
