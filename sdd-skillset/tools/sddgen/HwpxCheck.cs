using System.IO.Compression;
using System.Xml.Linq;

namespace SddGen;

/// <summary>
/// HWPX 패키지 구조 검사: mimetype(첫 항목, 압축 없음), 필수 파일, content.hpf 목록과 실제 파일, XML 형식,
/// header.xml의 itemCnt와 ID 참조(글꼴·테두리·글자·탭·번호·문단·스타일), 본문의 참조·표 칸 배치·그림 자료, 남은 원고 마크업.
/// 한글이 없는 PC에서 "열리지 않는 파일"을 미리 걸러 내기 위한 것이며, 쪽 나눔 같은 조판 결과는 한글에서 확인해야 한다.
/// </summary>
static class HwpxCheck
{
    static readonly XNamespace HH = "http://www.hancom.co.kr/hwpml/2011/head", HP = "http://www.hancom.co.kr/hwpml/2011/paragraph",
        HC = "http://www.hancom.co.kr/hwpml/2011/core", HS = "http://www.hancom.co.kr/hwpml/2011/section", OPF = "http://www.idpf.org/2007/opf/";

    public static int Validate(string path, TextWriter o)
    {
        var errs = new List<string>();
        void E(string m) { if (errs.Count < 200) errs.Add(m); }
        using var zip = ZipFile.OpenRead(path);
        var entries = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);

        // ---------------------------------------------------------------- 패키지
        var first = zip.Entries.FirstOrDefault();
        if (first == null || first.FullName != "mimetype") E("첫 항목이 mimetype이 아님");
        else
        {
            if (first.CompressedLength != first.Length) E("mimetype이 압축되어 있음(저장 방식이어야 함)");
            using var r = new StreamReader(first.Open());
            if (r.ReadToEnd() != "application/hwp+zip") E("mimetype 내용이 application/hwp+zip이 아님");
        }
        foreach (var req in new[] { "version.xml", "settings.xml", "Contents/header.xml", "Contents/content.hpf", "META-INF/container.xml" })
            if (!entries.ContainsKey(req)) E($"필수 파일 없음: {req}");

        var docs = new Dictionary<string, XDocument>();
        foreach (var e in zip.Entries.Where(e => e.FullName.EndsWith(".xml") || e.FullName.EndsWith(".hpf") || e.FullName.EndsWith(".rdf")))
        {
            try { using var s = e.Open(); docs[e.FullName] = XDocument.Load(s); }
            catch (Exception ex) { E($"XML 형식 오류 {e.FullName}: {ex.Message}"); }
        }

        // content.hpf 목록
        var manifest = new Dictionary<string, string>();
        var sections = new List<string>();
        if (docs.TryGetValue("Contents/content.hpf", out var hpf))
        {
            foreach (var it in hpf.Descendants(OPF + "item"))
            {
                string id = (string)it.Attribute("id"), href = (string)it.Attribute("href");
                if (id == null || href == null) { E("content.hpf item에 id/href 없음"); continue; }
                if (!manifest.TryAdd(id, href)) E($"content.hpf item id 중복: {id}");
                if (!entries.ContainsKey(href)) E($"content.hpf가 가리키는 파일 없음: {href}");
            }
            foreach (var ir in hpf.Descendants(OPF + "itemref"))
            {
                string idref = (string)ir.Attribute("idref");
                if (idref == null || !manifest.TryGetValue(idref, out var href)) { E($"spine itemref가 manifest에 없음: {idref}"); continue; }
                if (href.StartsWith("Contents/section")) sections.Add(href);
            }
        }
        if (sections.Count == 0) E("본문 구역(Contents/sectionN.xml)이 spine에 없음");
        foreach (var bin in entries.Keys.Where(k => k.StartsWith("BinData/")))
            if (!manifest.ContainsValue(bin)) E($"content.hpf에 없는 그림 자료: {bin}");

        // ---------------------------------------------------------------- header.xml
        var ids = new Dictionary<string, HashSet<string>>();
        int[] fontCnt = new int[7];
        string[] langs = { "HANGUL", "LATIN", "HANJA", "JAPANESE", "OTHER", "SYMBOL", "USER" };
        if (docs.TryGetValue("Contents/header.xml", out var hd))
        {
            var head = hd.Root;
            if ((string)head?.Attribute("secCnt") != sections.Count.ToString()) E($"header secCnt({(string)head?.Attribute("secCnt")}) ≠ 구역 수({sections.Count})");
            foreach (var (list, item) in new[] { ("fontfaces", "fontface"), ("borderFills", "borderFill"), ("charProperties", "charPr"), ("tabProperties", "tabPr"),
                                                 ("numberings", "numbering"), ("bullets", "bullet"), ("paraProperties", "paraPr"), ("styles", "style") })
            {
                var l = hd.Descendants(HH + list).FirstOrDefault();
                var set = new HashSet<string>();
                ids[item] = set;
                if (l == null) { if (list is "fontfaces" or "borderFills" or "charProperties" or "paraProperties" or "styles") E($"header에 {list} 없음"); continue; }
                var items = l.Elements(HH + item).ToList();
                if ((string)l.Attribute("itemCnt") != items.Count.ToString()) E($"header {list} itemCnt({(string)l.Attribute("itemCnt")}) ≠ 실제 {items.Count}");
                foreach (var x in items)
                {
                    string id = (string)x.Attribute("id") ?? (string)x.Attribute("lang");
                    if (id == null) continue;
                    if (!set.Add(id)) E($"header {item} id 중복: {id}");
                }
            }
            foreach (var ff in hd.Descendants(HH + "fontface"))
            {
                int li = Array.IndexOf(langs, (string)ff.Attribute("lang"));
                var fonts = ff.Elements(HH + "font").ToList();
                if (li < 0) { E($"fontface lang 알 수 없음: {(string)ff.Attribute("lang")}"); continue; }
                fontCnt[li] = fonts.Count;
                if ((string)ff.Attribute("fontCnt") != fonts.Count.ToString()) E($"fontface {langs[li]} fontCnt ≠ 실제 {fonts.Count}");
            }
            void Ref(XElement x, string attr, string kind, bool allowNone = false)
            {
                string v = (string)x.Attribute(attr);
                if (v == null) return;
                if (allowNone && v == "4294967295") return;
                if (!ids.TryGetValue(kind, out var set) || !set.Contains(v)) E($"header {x.Name.LocalName} id={(string)x.Attribute("id")}: {attr}={v} 인 {kind} 없음");
            }
            foreach (var c in hd.Descendants(HH + "charPr"))
            {
                Ref(c, "borderFillIDRef", "borderFill");
                var fr = c.Element(HH + "fontRef");
                if (fr == null) { E($"charPr {(string)c.Attribute("id")}: fontRef 없음"); continue; }
                for (int i = 0; i < 7; i++)
                {
                    string a = langs[i].ToLowerInvariant() switch { "hangul" => "hangul", "latin" => "latin", "hanja" => "hanja", "japanese" => "japanese", "other" => "other", "symbol" => "symbol", _ => "user" };
                    if (int.TryParse((string)fr.Attribute(a), out int fi) && (fi < 0 || fi >= Math.Max(1, fontCnt[i]))) E($"charPr {(string)c.Attribute("id")}: {a} 글꼴 {fi} 없음(글꼴 {fontCnt[i]}개)");
                }
            }
            foreach (var p in hd.Descendants(HH + "paraPr"))
            {
                Ref(p, "tabPrIDRef", "tabPr");
                var b = p.Element(HH + "border"); if (b != null) Ref(b, "borderFillIDRef", "borderFill");
                var hg = p.Element(HH + "heading");
                if (hg != null && (string)hg.Attribute("type") is "NUMBER" or "OUTLINE" && (string)hg.Attribute("idRef") is { } nr && nr != "0" && !ids["numbering"].Contains(nr)) E($"paraPr {(string)p.Attribute("id")}: 번호 {nr} 없음");
                if (hg != null && (string)hg.Attribute("type") == "BULLET" && !ids["bullet"].Contains((string)hg.Attribute("idRef") ?? "")) E($"paraPr {(string)p.Attribute("id")}: 글머리표 {(string)hg.Attribute("idRef")} 없음");
                if (p.Descendants(HH + "margin").Count() == 0) E($"paraPr {(string)p.Attribute("id")}: margin 없음");
            }
            foreach (var s in hd.Descendants(HH + "style"))
            {
                Ref(s, "paraPrIDRef", "paraPr", true); Ref(s, "charPrIDRef", "charPr", true); Ref(s, "nextStyleIDRef", "style", true);
            }
        }

        // ---------------------------------------------------------------- 본문 구역
        int paras = 0, tables = 0, pics = 0, chars = 0;
        var paraTexts = new List<string>();
        void Need(XElement x, string attr, string kind)
        {
            string v = (string)x.Attribute(attr);
            if (v == null) { E($"{x.Name.LocalName}에 {attr} 없음"); return; }
            if (!ids.TryGetValue(kind, out var set) || !set.Contains(v)) E($"본문 {x.Name.LocalName}: {attr}={v} 인 {kind} 없음");
        }
        foreach (var sec in sections)
        {
            if (!docs.TryGetValue(sec, out var sd)) continue;
            if (sd.Root?.Name != HS + "sec") { E($"{sec}: 뿌리 요소가 hs:sec이 아님"); continue; }
            var firstP = sd.Root.Elements(HP + "p").FirstOrDefault();
            if (firstP == null) E($"{sec}: 문단 없음");
            else if (firstP.Descendants(HP + "secPr").FirstOrDefault() == null) E($"{sec}: 첫 문단에 구역 정의(secPr) 없음");
            else
            {
                var pp = firstP.Descendants(HP + "pagePr").FirstOrDefault();
                if (pp == null || pp.Element(HP + "margin") == null) E($"{sec}: 용지 설정(pagePr/margin) 없음");
                foreach (var pbf in firstP.Descendants(HP + "pageBorderFill")) Need(pbf, "borderFillIDRef", "borderFill");
            }
            foreach (var p in sd.Descendants(HP + "p"))
            {
                paras++; Need(p, "paraPrIDRef", "paraPr"); Need(p, "styleIDRef", "style"); if (!p.Elements(HP + "run").Any()) E($"{sec}: run 없는 문단");
                paraTexts.Add(string.Concat(p.Elements(HP + "run").Elements(HP + "t").SelectMany(t => t.Nodes().OfType<XText>()).Select(n => n.Value)));
            }
            foreach (var r in sd.Descendants(HP + "run")) Need(r, "charPrIDRef", "charPr");
            foreach (var t in sd.Descendants(HP + "t")) chars += t.Nodes().OfType<XText>().Sum(n => n.Value.Length);
            foreach (var tbl in sd.Descendants(HP + "tbl"))
            {
                tables++;
                Need(tbl, "borderFillIDRef", "borderFill");
                int nr = (int?)tbl.Attribute("rowCnt") ?? -1, nc = (int?)tbl.Attribute("colCnt") ?? -1;
                var trs = tbl.Elements(HP + "tr").ToList();
                if (trs.Count != nr) { E($"{sec} 표 {(string)tbl.Attribute("id")}: rowCnt {nr} ≠ 행 {trs.Count}"); continue; }
                var grid = new int[Math.Max(0, nr), Math.Max(0, nc)];
                foreach (var tc in trs.SelectMany(tr => tr.Elements(HP + "tc")))
                {
                    Need(tc, "borderFillIDRef", "borderFill");
                    var a = tc.Element(HP + "cellAddr"); var sp = tc.Element(HP + "cellSpan");
                    if (a == null || sp == null || tc.Element(HP + "cellSz") == null || tc.Element(HP + "subList") == null) { E($"{sec} 표 {(string)tbl.Attribute("id")}: 칸 구성 요소 빠짐"); continue; }
                    int c0 = (int)a.Attribute("colAddr"), r0 = (int)a.Attribute("rowAddr"), cs = (int)sp.Attribute("colSpan"), rs = (int)sp.Attribute("rowSpan");
                    for (int r = r0; r < r0 + rs; r++)
                        for (int c = c0; c < c0 + cs; c++)
                        {
                            if (r < 0 || r >= nr || c < 0 || c >= nc) { E($"{sec} 표 {(string)tbl.Attribute("id")}: 칸 ({r0},{c0}) 병합이 표 밖으로 나감"); goto next; }
                            grid[r, c]++;
                        }
                    next:;
                }
                for (int r = 0; r < nr; r++)
                    for (int c = 0; c < nc; c++)
                        if (grid[r, c] != 1) { E($"{sec} 표 {(string)tbl.Attribute("id")}: 칸 ({r},{c})가 {grid[r, c]}번 덮임(1번이어야 함)"); r = nr; break; }
            }
            foreach (var pic in sd.Descendants(HP + "pic"))
            {
                pics++;
                var img = pic.Element(HC + "img");
                string bid = (string)img?.Attribute("binaryItemIDRef");
                if (bid == null || !manifest.ContainsKey(bid)) E($"{sec} 그림 {(string)pic.Attribute("id")}: 그림 자료 {bid} 가 content.hpf에 없음");
            }
        }

        // ---------------------------------------------------------------- 남은 마크업
        var (leftMsgs, left) = Leftover.Find(paraTexts);

        foreach (var e in errs.Take(40)) o.WriteLine("오류 " + e);
        if (errs.Count > 40) o.WriteLine($"… 오류 {errs.Count - 40}개 더");
        foreach (var m in leftMsgs) o.WriteLine(m);
        o.WriteLine($"HWPX 구조 오류 {errs.Count}; 구역 {sections.Count}; 문단 {paras}; 표 {tables}; 그림 {pics}; 그림 자료 {entries.Keys.Count(k => k.StartsWith("BinData/"))}; 글자 수 {chars}");
        if (ids.TryGetValue("charPr", out var cps)) o.WriteLine($"서식: 글자 모양 {cps.Count}, 문단 모양 {ids["paraPr"].Count}, 테두리 {ids["borderFill"].Count}, 스타일 {ids["style"].Count}");
        return errs.Count == 0 && left == 0 ? 0 : 1;
    }
}

/// <summary>
/// 조립 결과에 남은 원고 마크업 찾기(DOCX·HWPX 공통). 병합 기호 <c>^^</c>·<c>&lt;&lt;</c>는 셀 내용 전체일 때만 마크업이므로
/// 문단 전체가 그 기호일 때만 센다(코드의 <c>1&lt;&lt;0</c> 같은 본문 내용은 세지 않는다). 쪽 나눔은 <c>[[pagebreak]]</c>.
/// </summary>
static class Leftover
{
    static readonly string[] Order = { "**", "``", "<br>", "{w=", "{kv", "{fig=", "^^", "<<", "[[pagebreak", "{{F:", "{{E:", "{{S:", "{{LLM", "@@ISSUES", "그림 없음" };
    static readonly HashSet<string> WholeParagraph = new() { "^^", "<<" };

    public static (List<string> Messages, int Total) Find(IEnumerable<string> paragraphs)
    {
        var n = Order.ToDictionary(x => x, _ => 0);
        foreach (var p in paragraphs)
        {
            if (string.IsNullOrEmpty(p)) continue;
            string trimmed = p.Trim();
            foreach (var bad in Order)
            {
                if (WholeParagraph.Contains(bad)) { if (trimmed == bad) n[bad]++; continue; }
                int k = 0; while ((k = p.IndexOf(bad, k, StringComparison.Ordinal)) >= 0) { n[bad]++; k += bad.Length; }
            }
        }
        var msgs = Order.Where(b => n[b] > 0).Select(b => $"남은 마크업 '{b}' {n[b]}개").ToList();
        return (msgs, n.Values.Sum());
    }
}
