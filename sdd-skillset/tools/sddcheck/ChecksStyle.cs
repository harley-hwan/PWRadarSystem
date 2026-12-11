using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SddCheck;

public sealed partial class Verifier
{
    static readonly Regex Speculative = new(@"아마(도)?\s|(으)?로 보인다|(일|할|될|있을|없을) 것이다|것 같다|듯하다|듯 하다|것으로 추측");
    static readonly Regex Numbered = new(@"(?<![가-힣A-Za-z0-9])(표|그림)\s*\d+(?![\d.]*\s*(개|종|건|장|쪽))(?![\d.]*\s*[×x*]\s*\d)");
    static readonly Regex Hype = new(@"매우 효율적|강력한|완벽한|완벽하게|획기적|탁월한|혁신적");
    static readonly Regex FirstPerson = new(@"(^|[\s(“""'])(우리|저희)(는|가|의|를|도|$|\s)");
    static readonly Regex Polite = new(@"(습니다|합니다|입니다|해요|에요|예요|세요)(\.|$|\s|<br>)");
    static readonly Regex[] Sensitive =
    {
        new(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}"),
        new(@"(?<!\d)01[016789]-?\d{3,4}-?\d{4}(?!\d)"),
        new(@"(?i)(password|passwd|pwd|비밀번호|api[_-]?key|secret|token)\s*[:=]\s*\S+"),
        new(@"-----BEGIN [A-Z ]*PRIVATE KEY-----"),
        new(@"\bAKIA[0-9A-Z]{16}\b"),
    };
    // 로컬 다국어 모델이 한국어 문장 중간에 중국어 한자·일본어 가나를 섞는 실패를 잡는다(코드 스팬 안은 제외).
    static readonly Regex ForeignScript = new(@"[぀-ヿ㐀-䶿一-鿿豈-﫿]+");
    static readonly string[] DefaultPlaceholders = { "D-AAA", "XXX", "… …", "... ...", "YYYY.MM.DD", "YYYY-MM-DD", "A11 CSU", "A1 CSC", "OO 다이어그램", "OOO" };

    void CheckStyle()
    {
        var placeholders = DefaultPlaceholders.Concat(ws.ExtraPlaceholders)
            .Concat(ws.Spec?["removed"].StrList("placeholders") ?? new()).Where(p => p.Length >= 2).Distinct().ToList();
        foreach (var t in Texts)
        {
            string plain = Inline.Plain(t.Text);
            var m1 = Speculative.Match(plain);
            if (m1.Success) Add("V-STY-01", Severity.Error, t.Block, t.Line, $"추측 표현 '{m1.Value.Trim()}'");
            if (t.Block.Kind != BK.Heading)
            {
                var m2 = Numbered.Match(plain);
                if (m2.Success) Add("V-STY-02", Severity.Error, t.Block, t.Line, $"표·그림 번호 직접 기재 '{m2.Value}'('아래 표', '앞 절의 그림'처럼 씀)");
            }
            foreach (var p in placeholders)
                if (Placeholder(t.Text, p)) { Add("V-STY-03", Severity.Error, t.Block, t.Line, $"템플릿 예시 문자열 '{p}' 잔존"); break; }
            var m4 = Hype.Match(plain);
            if (m4.Success) Add("V-STY-04", Severity.Warning, t.Block, t.Line, $"근거 없는 평가어 '{m4.Value}'");
            if (FirstPerson.IsMatch(plain)) Add("V-STY-05", Severity.Warning, t.Block, t.Line, "1인칭 표현");
            var m6 = Polite.Match(plain);
            if (m6.Success && t.Block.Kind != BK.Code) Add("V-STY-06", Severity.Warning, t.Block, t.Line, $"평서형(~한다, ~이다)이 아님: '{m6.Groups[1].Value}'");
            foreach (var kv in ws.Terms)
                if (plain.Contains(kv.Key)) Add("V-STY-07", Severity.Warning, t.Block, t.Line, $"용어 '{kv.Key}' 대신 '{kv.Value}'", kv.Value);
            if (t.Block.Kind != BK.Code)
            {
                var m9 = ForeignScript.Match(Inline.Code.Replace(t.Text, ""));
                if (m9.Success) Add("V-STY-09", Severity.Error, t.Block, t.Line, $"한자·가나 문자 '{m9.Value}' 혼입(한국어로 쓴다. 원문 인용이면 코드 표기)");
            }
            // 따옴표로 감싼 "추후결정"은 표기 규칙 설명이므로 미결 항목이 아니다
            if (Regex.IsMatch(t.Text, @"(?<![""“'‘])추후결정")) Tbd.Add(($"{t.Block.File}:{t.Line}", Short(t.Text)));
        }
        foreach (var b in Blocks)
        {
            foreach (var s in BlockTexts(b))
                if (Sensitive.Any(rx => rx.IsMatch(s))) { Add("V-STY-08", Severity.Error, b, b.Line, "민감정보로 보이는 값(이메일·전화번호·비밀번호·키)"); break; }
        }
    }

    static bool Placeholder(string text, string p)
    {
        if (p.All(c => char.IsLetter(c) && c < 128) && p.Length <= 3)
            return Regex.IsMatch(text, $@"(?<![A-Za-z0-9_]){Regex.Escape(p)}(?![A-Za-z0-9_])");
        return text.Contains(p, StringComparison.Ordinal);
    }

    static string Short(string s) { s = Inline.StripTags(s); return s.Length > 80 ? s.Substring(0, 80) + "…" : s; }

    void CheckFigures()
    {
        var d = ws.Design;
        string figDir = Path.Combine(ws.WorkDir, "60_figures");
        var captions = new Dictionary<string, Block>();
        foreach (var b in Blocks)
        {
            if (b.HasCaption && b.Text.Length > 0 && b.Kind is BK.Table or BK.Figure or BK.Flow)
            {
                string key = (b.Kind == BK.Table ? "표:" : "그림:") + Norm(b.Text);
                if (captions.TryGetValue(key, out var prev)) Add("V-FIG-04", Severity.Warning, b, b.Line, $"캡션 중복(앞: {prev.Loc}): {b.Text}");
                else captions[key] = b;
            }
            if (b.Kind is not (BK.Figure or BK.Flow)) continue;
            string? png = b.Img != null
                ? new[] { Path.Combine(ws.WorkDir, b.Img), Path.Combine(ws.ManuscriptDir, b.Img) }.FirstOrDefault(File.Exists)
                : Path.Combine(figDir, "png", b.FigureKey() + ".png");
            if (png == null || !File.Exists(png))
            {
                Add("V-FIG-01", Severity.Error, b, b.Line, $"그림 파일 없음: {(b.Img ?? $"60_figures/png/{b.FigureKey()}.png")}");
            }
            else if (PngSize(png) is (int w, int h, double dpi))
            {
                double mm = b.Mm > 0 ? b.Mm : b.Kind == BK.Flow ? (b.Dir.StartsWith("가로") ? 155 : 140) : Math.Min(ws.BodyWidthMm, w / (dpi > 0 ? dpi : 150) * 25.4);
                if (mm > ws.BodyWidthMm + 0.5) Add("V-FIG-02", Severity.Warning, b, b.Line, $"그림 너비 {mm:0} mm가 본문 폭 {ws.BodyWidthMm:0} mm를 넘음");
                double effDpi = w / (Math.Min(mm, ws.BodyWidthMm) / 25.4);
                if (effDpi < 150) Add("V-FIG-02", Severity.Warning, b, b.Line, $"그림 해상도 {effDpi:0} dpi(150 dpi 미만, {w}×{h} px)");
            }
            if (d != null && b.Kind == BK.Flow)
                foreach (var it in b.Items) FigureNames(it.Box + " " + it.Note, b, it.Line);
        }
        if (d != null && Directory.Exists(Path.Combine(figDir, "src")))
            foreach (var f in Directory.GetFiles(Path.Combine(figDir, "src")))
            {
                var lines = File.ReadAllLines(f, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++) FigureNames(lines[i], null, i + 1, "60_figures/src/" + Path.GetFileName(f));
            }
    }

    void FigureNames(string s, Block? b, int line, string? file = null)
    {
        var d = ws.Design!;
        foreach (Match m in Regex.Matches(s, @"(?<![A-Za-z0-9_.+-])([CU]\d{1,3})(?![A-Za-z0-9_.])"))
            if (!d.CscById.ContainsKey(m.Value) && !d.CsuById.ContainsKey(m.Value))
                F.Add(new Finding("V-FIG-03", Severity.Error, file ?? b!.File, line, $"그림 속 구성요소 {m.Value}이(가) 설계 지도에 없음"));
        foreach (Match m in IdRx.Matches(s))
            if (!d.Ids.ContainsKey(m.Value) && !m.Value.Contains("AAA"))
                F.Add(new Finding("V-FIG-03", Severity.Error, file ?? b!.File, line, $"그림 속 식별자 {m.Value}이(가) 설계 지도에 없음"));
    }

    static (int, int, double)? PngSize(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 24 || bytes[0] != 0x89 || bytes[1] != (byte)'P') return null;
            int w = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), h = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20));
            double dpi = 0;
            for (int p = 8; p + 12 <= bytes.Length;)
            {
                int len = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p));
                string type = Encoding.ASCII.GetString(bytes, p + 4, 4);
                if (type == "pHYs" && len >= 9 && bytes[p + 16] == 1) dpi = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p + 8)) * 0.0254;
                if (type == "IDAT" || type == "IEND") break;
                p += 12 + len;
            }
            return (w, h, dpi);
        }
        catch (IOException) { return null; }
    }

    void CheckIssues()
    {
        foreach (var d in Docs)
            foreach (var i in d.Issues)
            {
                OpenIssues.Add($"[{i.Kind}] {i.Text} ({d.Name}:{i.Line})");
                Add("V-ISS-01", Severity.Warning, d.Name, i.Line, $"@@ISSUES 항목: [{i.Kind}] {i.Text}");
            }
        int n = 0;
        // 단위 검사는 그 응답의 @@ISSUES만 본다(다른 단위가 남긴 issues.jsonl 항목이 연쇄 실패를 만들지 않게)
        foreach (var o in unit ? Enumerable.Empty<System.Text.Json.Nodes.JsonObject>() : ws.IssuesJsonl)
        {
            n++;
            string status = o.Str("status") ?? "open";
            if (status is "closed" or "resolved" or "accepted" or "처리" or "수용") continue;
            string kind = o.Str("kind") ?? "기타", text = o.Str("text") ?? "", file = o.Str("file") ?? "issues.jsonl";
            OpenIssues.Add($"[{kind}] {text} ({file})");
            bool retry = kind is "재시도초과" or "retry_exceeded";
            Add(retry ? "V-ISS-03" : "V-ISS-01", retry ? Severity.Error : Severity.Warning, file, (int)(JsonExt.Num(o["line"]) ?? n), $"미처리 이슈: [{kind}] {text}");
        }
        foreach (var (loc, text) in Tbd)
        {
            int c = loc.LastIndexOf(':');
            Add("V-ISS-02", Severity.Warning, loc.Substring(0, c), int.Parse(loc.Substring(c + 1)), $"추후결정: {text}");
        }
    }
}
