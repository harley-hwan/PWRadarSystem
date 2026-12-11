using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SddCheck;

public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try { return Cli.Run(args, Console.Out, out _); }
        catch (Yaml.YamlException e) { Console.Error.WriteLine("sddcheck: " + e.Message); return 2; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException or FormatException || e.GetType() == typeof(Exception))
        { Console.Error.WriteLine("sddcheck: " + e.Message); return 2; }
    }
}

public static class Cli
{
    const string Usage = """
        사용법:
          sddcheck parse  <원고.md>                         원고를 블록 JSON으로 출력(조립기·그림 생성기 입력)
          sddcheck lint   <원고.md|폴더>...                  형식·문체만 검사(작업 폴더 불필요)
          sddcheck verify --work <work> [옵션]               전체 검증 → work/70_verify/report.json, report.md
                 --unit <응답.md> [--scope <절 번호>,…]       단위 검증(LLM 응답 하나) → 표준 출력 JSON
                                                            (절 번호 뒤 '='는 그 제목만, 하위 절 제외)
                 --manuscript <폴더>  --source <소스 루트>...  --out <폴더>  --waivers <파일>  --quiet
          sddcheck index  --root <소스 루트>... --out <폴더> [--exclude <glob>]...
                                                            C/C++·Python 간이 색인(files/symbols/calls.jsonl)
          sddcheck test   <tests 폴더>                       시험 사례 실행
        종료 코드: 0 오류 없음, 1 오류 있음(또는 시험 실패), 2 사용법·입력 오류
        """;

    public static int Run(string[] args, TextWriter o, out List<Finding> findings)
    {
        findings = new();
        if (args.Length == 0) { o.WriteLine(Usage); return 2; }
        var rest = args.Skip(1).ToList();
        string? Opt(string name) { int i = rest.IndexOf(name); if (i < 0) return null; if (i + 1 >= rest.Count) throw new ArgumentException($"{name} 값 없음"); var v = rest[i + 1]; rest.RemoveRange(i, 2); return v; }
        List<string> Opts(string name) { var l = new List<string>(); string? v; while ((v = Opt(name)) != null) l.Add(v); return l; }
        bool Flag(string name) => rest.Remove(name);

        switch (args[0])
        {
            case "parse":
            {
                if (rest.Count != 1) throw new ArgumentException("parse <원고.md>");
                var doc = Manuscript.ParseFile(rest[0]);
                o.WriteLine(ToJson(doc).ToJsonString(Report.Json));
                findings = doc.ParseFindings;
                return doc.ParseFindings.Any(f => f.Sev == Severity.Error) ? 1 : 0;
            }
            case "lint":
            {
                if (rest.Count == 0) throw new ArgumentException("lint <원고.md|폴더>...");
                var files = new List<string>();
                foreach (var p in rest)
                {
                    if (Directory.Exists(p))
                    {
                        string order = Path.Combine(p, "order.txt");
                        files.AddRange(File.Exists(order)
                            ? File.ReadAllLines(order).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).Select(l => Path.Combine(p, l)).Where(File.Exists)
                            : Directory.GetFiles(p, "*.md").OrderBy(x => x, StringComparer.Ordinal));
                    }
                    else if (File.Exists(p)) files.Add(p);
                    else throw new ArgumentException($"없음: {p}");
                }
                foreach (var f in files)
                {
                    var v = new Verifier(Workspace.Empty(Path.GetDirectoryName(Path.GetFullPath(f))!), new VerifyOptions { Unit = f });
                    v.RunLint();
                    findings.AddRange(v.F);
                }
                foreach (var f in Report.Sorted(findings)) o.WriteLine(f);
                o.WriteLine($"files {files.Count}, errors {findings.Count(f => f.Sev == Severity.Error)}, warnings {findings.Count(f => f.Sev == Severity.Warning)}");
                return findings.Any(f => f.Sev == Severity.Error) ? 1 : 0;
            }
            case "verify":
            {
                var opt = new VerifyOptions
                {
                    Work = Opt("--work") ?? throw new ArgumentException("--work 필요"),
                    ManuscriptDir = Opt("--manuscript"), Unit = Opt("--unit"), Scope = Opt("--scope"), Out = Opt("--out"),
                    Sources = Opts("--source"),
                };
                string? waivers = Opt("--waivers");
                bool quiet = Flag("--quiet");
                if (rest.Count > 0) throw new ArgumentException($"알 수 없는 인자: {string.Join(" ", rest)}");
                if (!Directory.Exists(opt.Work)) throw new ArgumentException($"작업 폴더 없음: {opt.Work}");
                var ws = Workspace.Load(opt.Work, opt.ManuscriptDir, opt.Sources);
                var v = new Verifier(ws, opt);
                v.Run();
                findings = v.F;
                Report.ApplyWaivers(findings, Report.LoadWaivers(waivers ?? Path.Combine(ws.WorkDir, "70_verify", "waivers.yaml")));
                var summary = Report.Summary(findings, v.Tbd.Count, v.OpenIssues.Count);
                int errors = (int)summary["errors"]!;
                if (opt.Unit != null)
                {
                    var extra = new JsonObject
                    {
                        ["unit"] = opt.Unit, ["scope"] = opt.Scope,
                        ["issues"] = new JsonArray(v.Docs.SelectMany(d => d.Issues).Select(i => (JsonNode)new JsonObject { ["kind"] = i.Kind, ["text"] = i.Text }).ToArray()),
                        ["tbd"] = new JsonArray(v.Tbd.Select(t => (JsonNode)JsonValue.Create($"{t.Loc} {t.Text}")!).ToArray()),
                    };
                    var root = Report.ToJson(findings.Where(f => f.Sev != Severity.Info || f.Id != "V-INPUT").ToList(), summary, extra);
                    root["ok"] = errors == 0;
                    o.WriteLine(root.ToJsonString(Report.Json));
                    if (opt.Out != null) WriteReports(opt.Out, findings, summary, v, Path.GetFileName(opt.Unit));
                }
                else
                {
                    string outDir = opt.Out ?? Path.Combine(ws.WorkDir, "70_verify");
                    WriteReports(outDir, findings, summary, v, ws.Project["project"].Str("system_name") ?? Path.GetFileName(ws.WorkDir));
                    if (!quiet)
                        foreach (var f in Report.Sorted(findings.Where(f => f.Sev == Severity.Error)).Take(20)) o.WriteLine(f);
                    o.WriteLine($"blocks {v.Blocks.Count}, headings {v.Blocks.Count(b => b.Kind == BK.Heading)}, tables {v.Blocks.Count(b => b.Kind == BK.Table)}, figures {v.Blocks.Count(b => b.Kind is BK.Figure or BK.Flow)}");
                    o.WriteLine($"errors {errors}, warnings {summary["warnings"]} (+{summary["warnings_waived"]} waived), infos {summary["infos"]}, tbd {v.Tbd.Count}, issues {v.OpenIssues.Count} → {Path.Combine(outDir, "report.md")}");
                }
                return errors > 0 ? 1 : 0;
            }
            case "index":
            {
                var roots = Opts("--root");
                string outDir = Opt("--out") ?? throw new ArgumentException("--out 필요");
                var ex = Opts("--exclude");
                if (roots.Count == 0) throw new ArgumentException("--root 필요");
                return Indexer.Run(roots, outDir, ex);
            }
            case "test":
                if (rest.Count != 1) throw new ArgumentException("test <tests 폴더>");
                return Tests.Run(rest[0], o);
            default:
                o.WriteLine(Usage);
                return 2;
        }
    }

    static void WriteReports(string outDir, List<Finding> fs, JsonObject summary, Verifier v, string title)
    {
        Directory.CreateDirectory(outDir);
        var json = Report.ToJson(fs, summary, new JsonObject
        {
            ["tbd"] = new JsonArray(v.Tbd.Select(t => (JsonNode)new JsonObject { ["loc"] = t.Loc, ["text"] = t.Text }).ToArray()),
            ["issues_open"] = new JsonArray(v.OpenIssues.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray()),
        });
        File.WriteAllText(Path.Combine(outDir, "report.json"), json.ToJsonString(Report.Json), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "report.md"), Report.ToMarkdown(fs, summary, v.Tbd, v.OpenIssues, title), new UTF8Encoding(false));
    }

    public static JsonObject ToJson(Doc d)
    {
        var blocks = new JsonArray();
        foreach (var b in d.Blocks)
        {
            var o = new JsonObject { ["kind"] = b.Kind.ToString().ToLowerInvariant(), ["line"] = b.Line };
            switch (b.Kind)
            {
                case BK.Heading: o["level"] = b.Level; o["number"] = b.Number; o["title"] = b.Title; break;
                case BK.Bullet: o["level"] = b.Level; o["text"] = b.Text; break;
                case BK.Para: case BK.Note: case BK.Equation: o["text"] = b.Text; break;
                case BK.Box: case BK.Code: o["lines"] = new JsonArray(b.Lines.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray()); break;
                case BK.Table:
                    o["caption"] = b.HasCaption ? b.Text : null; o["kv"] = b.Kv; o["header_rows"] = b.HeaderRows;
                    if (b.Widths != null) o["widths"] = new JsonArray(b.Widths.Select(w => (JsonNode)JsonValue.Create(w)!).ToArray());
                    o["rows"] = new JsonArray(b.Rows.Select(r => (JsonNode)new JsonArray(r.Select(c =>
                        (JsonNode)(c.Key ? new JsonObject { ["text"] = c.Text, ["key"] = true } : JsonValue.Create(c.Text)!)).ToArray())).ToArray());
                    break;
                case BK.Figure: o["caption"] = b.Text; o["fig"] = b.FigId; o["img"] = b.Img; if (b.Mm > 0) o["mm"] = b.Mm; o["figure_id"] = b.FigureKey(); break;
                case BK.Flow:
                    o["caption"] = b.Text; o["direction"] = b.Dir; o["figure_id"] = b.FigureKey(); if (b.Mm > 0) o["mm"] = b.Mm;
                    o["items"] = new JsonArray(b.Items.Select(i => (JsonNode)new JsonObject { ["box"] = i.Box, ["note"] = i.Note, ["decision"] = i.Box.StartsWith("? ") }).ToArray());
                    break;
            }
            blocks.Add(o);
        }
        return new JsonObject
        {
            ["file"] = d.Name, ["blocks"] = blocks,
            ["issues"] = new JsonArray(d.Issues.Select(i => (JsonNode)new JsonObject { ["kind"] = i.Kind, ["text"] = i.Text, ["line"] = i.Line }).ToArray()),
            ["parse_findings"] = new JsonArray(d.ParseFindings.Select(f => (JsonNode)JsonValue.Create(f.ToString())!).ToArray()),
        };
    }
}

/// <summary>tests/cases/&lt;사례&gt;/args.txt + expect.txt를 실행해 검사 ID별 건수를 비교한다.</summary>
public static class Tests
{
    public static int Run(string dir, TextWriter o)
    {
        string root = Path.GetFullPath(dir);
        int fail = 0, n = 0;
        foreach (var c in Directory.GetDirectories(Path.Combine(root, "cases")).OrderBy(x => x, StringComparer.Ordinal))
        {
            string argsFile = Path.Combine(c, "args.txt"), expFile = Path.Combine(c, "expect.txt");
            if (!File.Exists(argsFile) || !File.Exists(expFile)) continue;
            n++;
            var args = File.ReadAllLines(argsFile).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#"))
                .Select(l => l.Replace("{case}", c).Replace("{tests}", root)).ToArray();
            var sw = new StringWriter();
            int code; List<Finding> fs;
            try { code = Cli.Run(args, sw, out fs); }
            catch (Exception e) { code = 2; fs = new(); sw.WriteLine("EXCEPTION " + e.Message); }
            var problems = new List<string>();
            bool only = false;
            var listed = new List<string>();
            foreach (var raw in File.ReadAllLines(expFile))
            {
                string l = raw.Split('#')[0].Trim();
                if (l.Length == 0) continue;
                if (l == "only") { only = true; continue; }
                var m = Regex.Match(l, @"^(\S+)\s+(\d+)$");
                if (!m.Success) { problems.Add($"expect.txt 형식 오류: {l}"); continue; }
                string id = m.Groups[1].Value; int want = int.Parse(m.Groups[2].Value);
                if (id == "exit") { if (code != want) problems.Add($"종료 코드 {code}(기대 {want})"); continue; }
                if (id == "waived") { int w = fs.Count(f => f.Waived != null); if (w != want) problems.Add($"수용 {w}건(기대 {want})"); continue; }
                listed.Add(id);
                int got = fs.Count(f => id.EndsWith("*") ? f.Id.StartsWith(id.TrimEnd('*')) : f.Id == id);
                if (got != want) problems.Add($"{id} {got}건(기대 {want})");
            }
            if (only)
                foreach (var g in fs.Where(f => f.Sev != Severity.Info).GroupBy(f => f.Id))
                    if (!listed.Any(id => id.EndsWith("*") ? g.Key.StartsWith(id.TrimEnd('*')) : g.Key == id))
                        problems.Add($"예상하지 않은 {g.Key} {g.Count()}건");
            string name = Path.GetFileName(c);
            if (problems.Count == 0) o.WriteLine($"PASS {name}");
            else
            {
                fail++;
                o.WriteLine($"FAIL {name}: {string.Join("; ", problems)}");
                foreach (var f in Report.Sorted(fs).Take(40)) o.WriteLine("     " + f);
                string outText = sw.ToString();
                if (outText.Contains("EXCEPTION")) o.WriteLine("     " + outText.Trim());
            }
        }
        o.WriteLine($"{n - fail}/{n} passed");
        return fail == 0 && n > 0 ? 0 : 1;
    }
}
