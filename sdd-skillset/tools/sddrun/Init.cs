using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SddCheck;

namespace SddRun;

/// <summary>작업 폴더 만들기, 사실 DB 기본 추출, 설계 지도 초안.</summary>
public static class Init
{
    static readonly string[] Dirs = { "10_template", "20_code", "25_facts", "30_evidence", "40_design", "45_units", "50_manuscript", "60_figures/png", "70_verify", "80_output" };

    public static int Run(string work, List<string> sources, string? name, string? abbr, string? template, string? skills, TextWriter o)
    {
        if (sources.Count == 0) throw new ArgumentException("--source <소스 루트>가 하나 이상 필요");
        foreach (var s in sources) if (!Directory.Exists(s)) throw new ArgumentException($"소스 폴더 없음: {s}");
        string skillDir = RunConfig.FindSkills(skills, work);
        string tpl = template ?? Path.Combine(skillDir, "templates", "dapa-sdd", "template_spec.json");
        if (!File.Exists(tpl)) throw new ArgumentException($"템플릿 사양 없음: {tpl}");
        foreach (var d in Dirs) Directory.CreateDirectory(Path.Combine(work, d));
        name ??= Path.GetFileName(Path.GetFullPath(sources[0]).TrimEnd('\\', '/'));
        abbr ??= new string(name.Where(char.IsUpper).Take(4).ToArray()) is { Length: >= 2 } a ? a : name.ToUpperInvariant().Substring(0, Math.Min(3, name.Length));

        string pj = Path.Combine(work, "project.yaml");
        if (File.Exists(pj)) o.WriteLine($"project.yaml이 이미 있어 그대로 둠: {pj}");
        else
        {
            string roots = string.Join(", ", sources.Select(s => "\"" + Path.GetFullPath(s).Replace('\\', '/') + "\""));
            Txt.Write(pj, ProjectYaml.Replace("{NAME}", name).Replace("{ABBR}", abbr).Replace("{ROOTS}", roots).Replace("{SKILLS}", skillDir.Replace('\\', '/')));
            o.WriteLine($"만듦: {pj}");
        }
        string spec = Path.Combine(work, "10_template", "template_spec.json");
        if (!File.Exists(spec)) { File.Copy(tpl, spec); o.WriteLine($"복사: {spec} ← {tpl}"); }
        string cd = Path.Combine(work, "25_facts", "confirmed_defects.yaml");
        if (!File.Exists(cd)) Txt.Write(cd, "# 사람이 확인한 결함만 적는다(G2). 형식은 skills/code-fact-extractor/references/facts-schema.md 6절.\n# - id: KD-01\n#   csu: C41\n#   title: …\n#   evidence: [\"src/a.c#L10-L20\"]\n#   document: true\n#   sections: [\"4.1.4.1.1\"]\n[]\n");
        string wv = Path.Combine(work, "70_verify", "waivers.yaml");
        if (!File.Exists(wv)) Txt.Write(wv, "# 검증 경고를 사람이 수용한 기록(skills/sdd-verifier/SKILL.md 2.3절)\n[]\n");
        o.WriteLine($"작업 폴더 준비 완료: {work}");
        o.WriteLine("다음: project.yaml의 llm.model 등을 채우고 → 코드 색인 → sddrun facts → sddrun design-draft");
        return 0;
    }

    const string ProjectYaml = """
        # SDD 작성 작업 설정(sddrun init이 만듦). 값을 고친 뒤 저장한다. 키는 바꾸지 않는다.
        skillset_dir: "{SKILLS}"        # 스킬 세트 폴더(프롬프트·지침을 읽는 곳)
        project:
          system_name: {NAME}           # 장비·시스템 이름
          abbr: {ABBR}                  # 설계 식별자 약어(D-<약어>-SFR-001)
          version: 1.0.0
          baseline: v1.0.0              # 문서가 근거로 삼는 소스 기준선(태그·커밋)
        inputs:
          source_roots: [{ROOTS}]       # 소스 코드 폴더(읽기만 한다)
          exclude: []                   # 색인에서 뺄 경로(glob), 예: ["third_party/**"]
          docs: []                      # 개발 문서(md·txt), 소스 루트 기준, 예: ["README.md", "docs/*.md"]
        llm:
          endpoint: http://localhost:11434/v1   # Ollama 기본값. vLLM http://서버:8000/v1, llama.cpp http://서버:8080/v1, LM Studio http://localhost:1234/v1, 시험용 mock
          model: ""                     # 서버에 올린 모델 이름(예: qwen2.5:32b-instruct)
          temperature: 0.2
          retry_temperature: 0.3
          top_p: 0.9
          seed: 42
          max_context_tokens: 32768     # 서버 컨텍스트 설정(Ollama num_ctx 등)과 같게
          max_output_tokens: 6144
          retries: 3
          timeout_s: 900
          extra: {}                     # 서버별 추가 인자(local-llm-operation.md 3절)
        writer:
          functions_per_call: 6         # CSU 하나의 함수 내역을 몇 개씩 나누어 쓸지(출력이 잘리면 줄인다)
          max_major_functions: 20       # CSU당 함수 내역을 쓸 최대 함수 수
          long_function_lines: 40       # 이 줄 수 이상이면 주요 함수로 본다
          parallel: 1                   # 동시에 LLM에 보낼 작성 단위 수. vLLM·SGLang이면 4~8, Ollama는 OLLAMA_NUM_PARALLEL과 같게
        document:                       # 표지·머리말(sddgen)
          doc_no: "{ABBR}-SDD-001"
          title: 소프트웨어설계기술서
          subtitle: "(Software Design Description)"
          system_desc: ""               # 표지의 시스템 설명 한 줄
          version: "1.0"
          date: ""                      # 비우면 오늘 날짜
          org: ""                       # 발행 주체(작성 조직). 발주기관 명의를 쓰지 않는다
          basis_note: ""                # 경고 쪽에 덧붙일 한 줄
          revision_note: ""             # 변경 이력 표 "신규 작성" 아래 괄호 문구(비우면 "소스코드 기준선 … 기준")
          cover_image: ""               # 표지 그림(작업 폴더 기준 경로). 비우면 그림 없음
          template_hwp: ""              # HWPX 서식을 가져올 HWP 템플릿(작업 폴더 기준). 비우면 스킬 세트 templates/dapa-sdd/*.hwp
        verify:
          terms: {레이더: 레이다, 쓰레드: 스레드}   # 틀린 표기: 바른 표기
          allow_identifiers: []         # 소스에 없지만 원고에 써도 되는 외부 API 이름
          placeholders: []              # 남으면 안 되는 템플릿 예시 문자열 추가
        """;

    // ------------------------------------------------------------------ 사실 DB 기본 추출

    public static int Facts(string work, TextWriter o)
    {
        string sym = Path.Combine(work, "20_code", "symbols.jsonl");
        if (!File.Exists(sym)) throw new ArgumentException("20_code/symbols.jsonl 없음: 먼저 코드 색인(sddcheck index)을 만든다");
        string outPath = Path.Combine(work, "25_facts", "facts.jsonl");
        var keep = new List<string>();
        if (File.Exists(outPath))
            foreach (var l in File.ReadAllLines(outPath, Encoding.UTF8))
                if (l.Trim().Length > 0 && (JsonNode.Parse(l) as JsonObject).Str("origin") != "extract") keep.Add(l);
        var seen = new HashSet<string>();
        var lines = new List<string>();
        foreach (var l in File.ReadLines(sym, Encoding.UTF8))
        {
            if (l.Trim().Length == 0 || JsonNode.Parse(l) is not JsonObject s || s.Str("kind") != "macro") continue;
            string name = s.Str("name") ?? "", val = (s.Str("value") ?? "").Trim();
            var m = Regex.Match(val, @"^\(*\s*(?:\(\s*[A-Za-z_][\w\s]*\)\s*)?(?<n>[-+]?(?:0[xX][0-9a-fA-F]+|\d+(?:\.\d+)?(?:[eE][-+]?\d+)?))\s*[uUlLfF]*\s*\)*$");
            if (!m.Success || !seen.Add(name)) continue;
            string n = m.Groups["n"].Value;
            double v = n.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToInt64(n, 16) : double.Parse(n, CultureInfo.InvariantCulture);
            var f = new JsonObject
            {
                ["key"] = "macro." + name, ["value"] = v, ["unit"] = "", ["type"] = "number", ["desc"] = $"매크로 {name}",
                ["src"] = new JsonObject { ["path"] = s.Str("path"), ["line"] = JsonExt.Num(s["line"]) }, ["origin"] = "extract", ["verified"] = true,
            };
            if (val != n) f["raw"] = val;
            lines.Add(f.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = Report.Json.Encoder }));
        }
        Txt.Write(outPath, string.Join("\n", keep.Concat(lines)) + "\n");
        o.WriteLine($"사실 {lines.Count}개(숫자 매크로) + 기존 수동·LLM 사실 {keep.Count}개 → {outPath}");
        o.WriteLine("설정 기본값·단위가 있는 사실은 code-fact-extractor 스킬 절차로 더한다(origin: llm|human, 단위 포함)");
        return 0;
    }

    // ------------------------------------------------------------------ 설계 지도 초안

    public static int DesignDraft(string work, bool force, TextWriter o)
    {
        string outPath = Path.Combine(work, "40_design", "design_map.yaml");
        if (File.Exists(outPath) && !force) throw new ArgumentException($"이미 있음: {outPath} (덮어쓰려면 --force. 사람이 고친 내용이 사라진다)");
        var ws = Workspace.Load(work, null, new());
        if (!ws.HasSymbols) throw new ArgumentException("20_code/symbols.jsonl 없음: 먼저 코드 색인을 만든다");
        string abbr = ws.Project["project"].Str("abbr") ?? "SYS";
        string sysName = ws.Project["project"].Str("system_name") ?? abbr;

        // 파일별 함수(정의 위치 기준)
        var byFile = ws.SymByName.Values.SelectMany(l => l).Where(s => s.IsFunction && s.Kind != "macro_function")
            .GroupBy(s => s.Path).ToDictionary(g => g.Key, g => g.OrderBy(s => s.Line).Select(s => s.Name).Distinct().ToList());
        if (byFile.Count == 0) throw new ArgumentException("색인에 함수가 없음");
        // 헤더의 inline 함수는 같은 이름의 소스 파일(CSC)에 붙인다
        var srcFiles = byFile.Keys.Where(p => !Regex.IsMatch(p, @"\.(h|hh|hpp|hxx|inl)$", RegexOptions.IgnoreCase)).OrderBy(p => p, StringComparer.Ordinal).ToList();
        var headers = byFile.Keys.Except(srcFiles).OrderBy(p => p, StringComparer.Ordinal).ToList();
        var groups = srcFiles.ToDictionary(p => p, p => new List<string> { p });
        foreach (var h in headers)
        {
            string stem = Path.GetFileNameWithoutExtension(h);
            var mate = srcFiles.FirstOrDefault(s => Path.GetFileNameWithoutExtension(s) == stem);
            if (mate != null) groups[mate].Add(h); else groups[h] = new() { h };
        }
        // CSCI: 첫 경로 마디(모두 같으면 하나)
        string Top(string p) => p.Contains('/') ? p.Split('/')[0] : sysName;
        var tops = groups.Keys.Select(Top).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("# sddrun design-draft가 코드 색인으로 만든 설계 지도 초안. 사람이 확정한다(G2).");
        sb.AppendLine("# 할 일: ① CSC·CSU 이름을 기능 이름으로 고친다 ② 큰 파일은 CSU를 여러 개로 나눈다(functions 목록을 나눠 옮김)");
        sb.AppendLine("#        ③ kind(SFR/IEIR/IDR/SSR/ECRR…)를 고친다 ④ interfaces·requirements를 채운다 ⑤ sddcheck verify로 귀속 오류가 없는지 확인");
        sb.AppendLine("# 형식: skills/design-decomposer/references/design-map-schema.md");
        sb.AppendLine("system:");
        sb.AppendLine($"  name: {Q(sysName)}");
        sb.AppendLine($"  abbr: {abbr}");
        sb.AppendLine($"  version: {Q(ws.Project["project"].Str("version") ?? "1.0.0")}");
        sb.AppendLine($"  baseline: {Q(ws.Project["project"].Str("baseline") ?? "")}");
        sb.AppendLine();
        sb.AppendLine("csci:");
        int seq = 1, total = 0;
        var usedLetters = new HashSet<char>();
        foreach (var top in tops)
        {
            string cid = Regex.Replace(new string(top.Where(char.IsUpper).ToArray()), @"[^A-Z]", "");
            if (cid.Length < 2) cid = Regex.Replace(top.ToUpperInvariant(), @"[^A-Z0-9]", "");
            if (cid.Length > 6) cid = cid.Substring(0, 6);
            if (cid.Length == 0) cid = "CSCI" + (tops.IndexOf(top) + 1);
            char letter = tops.Count == 1 ? 'C' : cid.FirstOrDefault(ch => char.IsLetter(ch) && !usedLetters.Contains(ch));   // CSCI가 하나면 관례대로 C1, C2…
            if (letter == default) letter = (char)('A' + tops.IndexOf(top));
            usedLetters.Add(letter);
            sb.AppendLine($"  - id: {cid}");
            sb.AppendLine($"    name: {Q(top)}");
            sb.AppendLine("    csc:");
            int k = 1;
            foreach (var (main, files) in groups.Where(g => Top(g.Key) == top).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                string stem = Path.GetFileNameWithoutExtension(main);
                var fns = files.SelectMany(f => byFile.GetValueOrDefault(f) ?? new()).Distinct().ToList();
                string csc = $"{letter}{k}";
                sb.AppendLine($"      - id: {csc}");
                string ab = Regex.Replace(stem.ToUpperInvariant(), @"[^A-Z0-9]", "");
                sb.AppendLine($"        abbr: {(ab.Length > 0 ? ab.Substring(0, Math.Min(4, ab.Length)) : "CSC")}");
                sb.AppendLine($"        name: {Q(stem)}            # TODO 기능 이름으로");
                sb.AppendLine($"        files: [{string.Join(", ", files.Select(Q))}]");
                sb.AppendLine("        csu:");
                sb.AppendLine($"          - id: {csc}1");
                sb.AppendLine($"            name: {Q(stem + " 기능")}   # TODO 기능 이름으로, 필요하면 CSU를 나눈다");
                sb.AppendLine("            kind: SFR");
                sb.AppendLine($"            design_id: D-{abbr}-SFR-{seq++:D3}");
                sb.AppendLine($"            files: [{string.Join(", ", files.Select(Q))}]");
                sb.AppendLine($"            functions: [{string.Join(", ", fns)}]");
                total += fns.Count;
                k++;
            }
        }
        sb.AppendLine();
        sb.AppendLine("interfaces:          # TODO 외부·내부·사용자 인터페이스(design-map-schema.md). 이름이 정해지면 ie_name/iec_name/… 도 적는다");
        sb.AppendLine("  external: []");
        sb.AppendLine("  internal: []");
        sb.AppendLine("  user: []");
        sb.AppendLine();
        sb.AppendLine("requirements:        # 정식 SRS가 없으면 잠정 요구사항(provisional: true)");
        sb.AppendLine("  provisional: true");
        sb.AppendLine("  items: []");
        sb.AppendLine();
        sb.AppendLine("tests: []");
        sb.AppendLine();
        sb.AppendLine("coverage:");
        sb.AppendLine($"  functions_total: {byFile.Values.Sum(l => l.Count)}");
        sb.AppendLine($"  functions_assigned: {total}");
        Txt.Write(outPath, sb.ToString());
        o.WriteLine($"설계 지도 초안: CSCI {tops.Count}개, CSC {groups.Count}개, 함수 {total}개 → {outPath}");
        o.WriteLine("초안은 파일 하나를 CSC·CSU 하나로 둔 것이다. 이름·분할·인터페이스·요구사항을 사람이 고친 뒤(G2) sddrun plan으로 넘어간다");
        return 0;
    }

    static string Q(string s) => "\"" + s.Replace("\\", "/").Replace("\"", "'") + "\"";
}
