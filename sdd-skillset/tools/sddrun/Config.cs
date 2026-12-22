using System.Text;
using System.Text.Json.Nodes;
using SddCheck;

namespace SddRun;

/// <summary>project.yaml의 llm:, writer: 절과 스킬 세트 위치.</summary>
public sealed class RunConfig
{
    // llm
    public string Endpoint = "http://localhost:11434/v1";
    public string Model = "";
    public string? ApiKey;
    public double Temperature = 0.2, RetryTemperature = 0.3, TopP = 0.9;
    public long? Seed = 42;
    public int MaxContext = 32768, MaxOutput = 6144, Retries = 3, TimeoutS = 900;
    public double CharsPerToken = 3.5, HangulPerToken = 1.2;   // 토큰 추정(모델 토크나이저로 한 번 재서 고친다)
    public bool IncludeAgents = true;
    public JsonObject Extra = new();
    // writer
    public int FunctionsPerCall = 6, MaxMajorFunctions = 20, LongFunctionLines = 40, MaxFacts = 60, MaxEvidence = 30;
    public int Parallel = 1;                                   // 동시에 LLM에 보낼 작성 단위 수(서버의 동시 처리 수에 맞춘다)
    public List<string> Docs = new();
    public string Baseline = "";
    public string SkillsDir = "";

    public static RunConfig Load(Workspace ws, string? skillsOverride)
    {
        var c = new RunConfig();
        var l = ws.Project["llm"];
        c.Endpoint = Env("SDD_LLM_ENDPOINT") ?? l.Str("endpoint") ?? c.Endpoint;
        c.Model = Env("SDD_LLM_MODEL") ?? l.Str("model") ?? "";
        c.ApiKey = Env("SDD_LLM_API_KEY");                 // 키는 project.yaml에 두지 않는다
        c.Temperature = Num(l, "temperature") ?? c.Temperature;
        c.RetryTemperature = Num(l, "retry_temperature") ?? c.RetryTemperature;
        c.TopP = Num(l, "top_p") ?? c.TopP;
        if (l is JsonObject lo && lo.ContainsKey("seed")) c.Seed = (long?)Num(l, "seed");
        c.MaxContext = (int)(Num(l, "max_context_tokens") ?? c.MaxContext);
        c.MaxOutput = (int)(Num(l, "max_output_tokens") ?? c.MaxOutput);
        c.Retries = (int)(Num(l, "retries") ?? c.Retries);
        c.TimeoutS = (int)(Num(l, "timeout_s") ?? c.TimeoutS);
        c.CharsPerToken = Num(l, "chars_per_token") ?? c.CharsPerToken;
        c.HangulPerToken = Num(l, "hangul_per_token") ?? c.HangulPerToken;
        if (l?["extra"] is JsonObject ex) c.Extra = (JsonObject)ex.DeepClone();
        // 문서에 적힌 이름(repeat_penalty)은 서버마다 다르므로 extra로 넘긴다
        if (Num(l, "repeat_penalty") is double rp && !c.Extra.ContainsKey("repeat_penalty")) c.Extra["repeat_penalty"] = rp;

        var w = ws.Project["writer"];
        c.FunctionsPerCall = Math.Max(1, (int)(Num(w, "functions_per_call") ?? c.FunctionsPerCall));
        c.MaxMajorFunctions = (int)(Num(w, "max_major_functions") ?? c.MaxMajorFunctions);
        c.LongFunctionLines = (int)(Num(w, "long_function_lines") ?? c.LongFunctionLines);
        c.MaxFacts = (int)(Num(w, "max_facts") ?? c.MaxFacts);
        c.Parallel = Math.Clamp((int)(Num(w, "parallel") ?? c.Parallel), 1, 32);
        if (int.TryParse(Env("SDD_PARALLEL"), out int envPar)) c.Parallel = Math.Clamp(envPar, 1, 32);
        c.Docs = ws.Project["inputs"].StrList("docs");
        c.Baseline = ws.Project["project"].Str("baseline") ?? ws.Project["project"].Str("version") ?? "";
        c.IncludeAgents = c.MaxContext >= 32000;
        c.SkillsDir = FindSkills(skillsOverride ?? Env("SDD_SKILLSET") ?? ws.Project.Str("skillset_dir"), ws.WorkDir);
        return c;
    }

    static string? Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v; }
    static double? Num(JsonNode? n, string k) => n is JsonObject o && o.TryGetPropertyValue(k, out var v) ? JsonExt.Num(v) : null;

    /// <summary>skills/sdd-section-writer가 있는 폴더(스킬 세트 루트)를 찾는다.</summary>
    public static string FindSkills(string? hint, string work)
    {
        var tried = new List<string>();
        IEnumerable<string> Starts()
        {
            if (hint != null) yield return Path.IsPathRooted(hint) ? hint : Path.GetFullPath(Path.Combine(work, hint));
            yield return AppContext.BaseDirectory;
            yield return Environment.CurrentDirectory;
            yield return work;
        }
        foreach (var s in Starts())
        {
            for (var d = new DirectoryInfo(s); d != null; d = d.Parent)
            {
                tried.Add(d.FullName);
                if (Directory.Exists(Path.Combine(d.FullName, "skills", "sdd-section-writer", "prompts"))) return d.FullName;
                if (hint != null && s == Starts().First()) break;   // 지정한 경로는 위로 올라가지 않는다
            }
        }
        throw new ArgumentException("스킬 세트 폴더(skills/sdd-section-writer/prompts)를 찾지 못함. --skills <폴더> 또는 환경변수 SDD_SKILLSET로 지정");
    }

    public string Skill(params string[] rel) => Path.Combine(new[] { SkillsDir }.Concat(rel).ToArray());

    /// <summary>대략의 토큰 수(한글 음절과 그 밖의 글자를 따로 센다).</summary>
    public int EstTokens(string s)
    {
        int h = 0;
        foreach (char ch in s) if (ch >= '가' && ch <= '힣') h++;
        return (int)Math.Ceiling(h / HangulPerToken + (s.Length - h) / CharsPerToken);
    }
}

public static class Txt
{
    public static readonly UTF8Encoding U8 = new(false);
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, text.Replace("\r\n", "\n"), U8);
    }
    public static string Read(string path) => File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n");
    public static string Nfc(string s) { try { return s.Normalize(NormalizationForm.FormC); } catch (PlatformNotSupportedException) { return s; } }
}
