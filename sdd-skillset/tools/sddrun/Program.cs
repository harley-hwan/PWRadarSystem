using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SddCheck;

namespace SddRun;

public static class Program
{
    const string Usage = """
        sddrun — SDD 작성 하네스(로컬 LLM 호출 + 골격 채우기 + 검증 + 재작성)

        사용법:
          sddrun init   --work <폴더> --source <소스 루트>... [--name <시스템명>] [--abbr <약어>] [--template <template_spec.json>]
                                             작업 폴더와 project.yaml, 템플릿 사양을 만든다
          sddrun index  --work <폴더>          project.yaml의 소스 폴더를 색인한다(20_code/files·symbols·calls.jsonl)
          sddrun facts  --work <폴더>          코드 색인의 숫자 매크로를 사실 DB(25_facts/facts.jsonl)로 옮긴다
          sddrun design-draft --work <폴더> [--force]
                                             코드 색인으로 설계 지도 초안(40_design/design_map.yaml)을 만든다(G2에서 사람이 고침)
          sddrun plan   --work <폴더>          작성 단위 목록(45_units/units.json)을 만들고 보여 준다
          sddrun ping   --work <폴더>          LLM 서버 연결·응답을 확인한다
          sddrun prompt --work <폴더> [--unit <id>]...
                                             골격과 프롬프트를 파일로 내보낸다(수동 모드: 채팅 도구에 붙여 넣기)
          sddrun write  --work <폴더> [--unit <id>]... [--from <id>] [--redo] [--dry-run] [--parallel <N>]
                                             LLM으로 원고를 작성·검증·재작성한다(완료된 단위는 건너뜀)
                                             --parallel: 동시에 보낼 단위 수(기본 writer.parallel, 환경변수 SDD_PARALLEL)
          sddrun accept --work <폴더> --unit <id> [--response <파일>]
                                             수동 모드: 45_units/<id>/response.md를 검사해 통과하면 원고로 저장
          sddrun status --work <폴더>          단위별 진행 상태
        공통 옵션: --skills <스킬 세트 폴더>(기본: 실행 파일 위쪽에서 찾음)
        LLM 설정: project.yaml의 llm: 절. 환경변수 SDD_LLM_ENDPOINT, SDD_LLM_MODEL, SDD_LLM_API_KEY가 우선. endpoint를 mock으로 두면 LLM 없이 흐름만 시험
        종료 코드: 0 정상, 1 실패한 단위 있음, 2 사용법·입력 오류
        """;

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try { return Run(args, Console.Out); }
        catch (Yaml.YamlException e) { Console.Error.WriteLine("sddrun: " + e.Message); return 2; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException or FormatException)
        { Console.Error.WriteLine("sddrun: " + e.Message); return 2; }
    }

    public static int Run(string[] args, TextWriter o)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help") { o.WriteLine(Usage); return args.Length == 0 ? 2 : 0; }
        var rest = args.Skip(1).ToList();
        string? Opt(string name) { int i = rest.IndexOf(name); if (i < 0) return null; if (i + 1 >= rest.Count) throw new ArgumentException($"{name} 값 없음"); var v = rest[i + 1]; rest.RemoveRange(i, 2); return v; }
        List<string> Opts(string name) { var l = new List<string>(); string? v; while ((v = Opt(name)) != null) l.Add(v); return l; }
        bool Flag(string name) => rest.Remove(name);
        string Work() => Path.GetFullPath(Opt("--work") ?? throw new ArgumentException("--work <작업 폴더> 필요"));
        void NoRest() { if (rest.Count > 0) throw new ArgumentException($"알 수 없는 인자: {string.Join(" ", rest)}"); }
        string? skills = Opt("--skills");

        switch (args[0])
        {
            case "init":
            {
                string work = Work();
                var src = Opts("--source");
                string? name = Opt("--name"), abbr = Opt("--abbr"), tpl = Opt("--template");
                NoRest();
                return Init.Run(work, src, name, abbr, tpl, skills, o);
            }
            case "index":
            {
                string work = Work(); NoRest();
                var ws = Workspace.Load(work, null, new());
                var roots = ws.SourceRoots.Where(Directory.Exists).ToList();
                if (roots.Count == 0) throw new ArgumentException("project.yaml의 inputs.source_roots에 있는 소스 폴더를 찾지 못함");
                var a = new List<string> { "index" };
                foreach (var r0 in roots) { a.Add("--root"); a.Add(r0); }
                a.Add("--out"); a.Add(Path.Combine(work, "20_code"));
                foreach (var x in ws.Project["inputs"].StrList("exclude")) { a.Add("--exclude"); a.Add(x); }
                return Cli.Run(a.ToArray(), o, out _);
            }
            case "facts": { string work = Work(); NoRest(); return Init.Facts(work, o); }
            case "design-draft": { string work = Work(); bool force = Flag("--force"); NoRest(); return Init.DesignDraft(work, force, o); }
            case "plan":
            {
                string work = Work(); NoRest();
                var r = new Runner(work, skills, o);
                r.SavePlan();
                foreach (var u in r.Plan) o.WriteLine($"{u.Id,-22} {u.Kind,-15} {(u.UsesLlm ? "LLM" : "스크립트"),-6} 범위 {u.ScopeArg}{(u.Funcs.Count > 0 ? $"  함수 내역 {u.Funcs.Count}개" : "")}");
                o.WriteLine($"작성 단위 {r.Plan.Count}개(LLM {r.Plan.Count(u => u.UsesLlm)}개, 스크립트 {r.Plan.Count(u => !u.UsesLlm)}개) → {Path.Combine(r.UnitsDir, "units.json")}");
                return 0;
            }
            case "ping":
            {
                string work = Work(); NoRest();
                var ws = Workspace.Load(work, null, new());
                var cfg = RunConfig.Load(ws, skills);
                var llm = new LlmClient(cfg);
                o.WriteLine($"endpoint {cfg.Endpoint}, model {(cfg.Model.Length > 0 ? cfg.Model : "(비어 있음)")}");
                var res = llm.Chat("너는 한국어로 답한다.", "다음 문장을 그대로 출력하라: 연결 확인 완료", 0, "# 확인\n");
                o.WriteLine($"응답({res.Seconds:F1}초, 입력 {res.PromptTokens} / 출력 {res.CompletionTokens} 토큰, finish={res.Finish}): {res.Text.Trim()}");
                if (res.PromptTokens > 0) o.WriteLine($"토큰 추정 확인: 하네스 추정 {cfg.EstTokens("너는 한국어로 답한다.다음 문장을 그대로 출력하라: 연결 확인 완료")} / 서버 집계 {res.PromptTokens}(대화 틀 토큰 포함)");
                return 0;
            }
            case "prompt":
            {
                string work = Work(); var ids = Opts("--unit"); NoRest();
                var r = new Runner(work, skills, o);
                r.SavePlan();
                foreach (var u in Select(r, ids, null)) r.ExportPrompt(u);
                return 0;
            }
            case "write":
            {
                string work = Work(); var ids = Opts("--unit"); string? from = Opt("--from");
                string? parS = Opt("--parallel");
                int? par = null;
                if (parS != null) { if (!int.TryParse(parS, out int pv) || pv < 1) throw new ArgumentException("--parallel 값은 1 이상의 정수"); par = pv; }
                bool redo = Flag("--redo"), dry = Flag("--dry-run"); NoRest();
                var r = new Runner(work, skills, o);
                r.SavePlan();
                int rc = r.Write(Select(r, ids, from), redo, dry, par);
                if (!dry) { o.WriteLine(); r.PrintStatus(); }
                return rc;
            }
            case "accept":
            {
                string work = Work(); var ids = Opts("--unit"); string? resp = Opt("--response"); NoRest();
                if (ids.Count != 1) throw new ArgumentException("--unit <id> 하나 필요");
                var r = new Runner(work, skills, o);
                var u = Select(r, ids, null).Single();
                string path = resp ?? Path.Combine(r.UnitsDir, u.Id, "response.md");
                if (!File.Exists(path)) throw new ArgumentException($"응답 파일 없음: {path}");
                return r.Accept(u, path) ? 0 : 1;
            }
            case "status":
            {
                string work = Work(); NoRest();
                new Runner(work, skills, o).PrintStatus();
                return 0;
            }
            default:
                o.WriteLine(Usage);
                return 2;
        }
    }

    public static List<Unit> Select(Runner r, List<string> ids, string? from)
    {
        if (ids.Count > 0)
        {
            var res = new List<Unit>();
            foreach (var id in ids)
            {
                var hit = r.Plan.Where(u => u.Id == id || u.Id.StartsWith(id + "-p")).ToList();
                if (hit.Count == 0) hit = r.Plan.Where(u => u.Id.StartsWith(id + ".") || u.Id.StartsWith(id + "-")).ToList();
                if (hit.Count == 0) throw new ArgumentException($"작성 단위 없음: {id} ('sddrun plan'으로 목록 확인)");
                res.AddRange(hit);
            }
            return res.Distinct().ToList();
        }
        if (from != null)
        {
            int i = r.Plan.FindIndex(u => u.Id == from);
            if (i < 0) throw new ArgumentException($"작성 단위 없음: {from}");
            return r.Plan.Skip(i).ToList();
        }
        return r.Plan;
    }
}
