using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SddCheck;

namespace SddRun;

public sealed record LlmResult(string Text, string Finish, int PromptTokens, int CompletionTokens, double Seconds);

/// <summary>OpenAI 호환 Chat Completions 호출(Ollama, vLLM, llama.cpp server, LM Studio). endpoint가 "mock"이면 골격을 기계적으로 채운다.</summary>
public sealed class LlmClient
{
    readonly RunConfig cfg;
    readonly HttpClient http;

    public LlmClient(RunConfig cfg)
    {
        this.cfg = cfg;
        http = new HttpClient { Timeout = TimeSpan.FromSeconds(cfg.TimeoutS) };
        if (cfg.ApiKey != null) http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);
    }

    public bool IsMock => cfg.Endpoint.StartsWith("mock", StringComparison.OrdinalIgnoreCase);
    readonly HashSet<string> seen = new();

    public LlmResult Chat(string system, string user, double temperature, string skeletonForMock)
    {
        var t0 = DateTime.Now;
        if (IsMock)
        {
            string mock = Mock(skeletonForMock);
            // mock-flaky: 단위마다 첫 응답을 일부러 망가뜨려 재작성 흐름을 시험한다
            bool first; lock (seen) first = seen.Add(skeletonForMock);
            if (cfg.Endpoint.Equals("mock-flaky", StringComparison.OrdinalIgnoreCase) && first) mock = Flaky(mock);
            return new LlmResult(mock, "stop", 0, 0, 0);
        }
        if (cfg.Model.Length == 0) throw new ArgumentException("project.yaml의 llm.model(또는 환경변수 SDD_LLM_MODEL)이 비어 있음");
        var req = new JsonObject
        {
            ["model"] = cfg.Model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = user }),
            ["temperature"] = temperature,
            ["top_p"] = cfg.TopP,
            ["max_tokens"] = cfg.MaxOutput,
            ["stop"] = new JsonArray("@@END"),
            ["stream"] = false,
        };
        if (cfg.Seed != null) req["seed"] = cfg.Seed;
        foreach (var (k, v) in cfg.Extra) req[k] = v?.DeepClone();   // 서버별 추가 인자(repeat_penalty, chat_template_kwargs 등)

        string url = cfg.Endpoint.TrimEnd('/') + "/chat/completions";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https"))
            throw new IOException($"llm.endpoint 형식 오류: '{cfg.Endpoint}' (예: http://localhost:11434/v1, 시험용 mock)");
        using var content = new StringContent(req.ToJsonString(), Encoding.UTF8, "application/json");
        HttpResponseMessage resp;
        try { resp = http.PostAsync(url, content).GetAwaiter().GetResult(); }
        catch (HttpRequestException e) { throw new IOException($"LLM 서버 연결 실패({url}): {e.Message}. 서버가 켜져 있는지, llm.endpoint가 맞는지 확인"); }
        catch (TaskCanceledException) { throw new IOException($"LLM 응답 시간 초과({cfg.TimeoutS}초): llm.timeout_s를 늘리거나 작업 단위를 줄인다"); }
        string body = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        if (!resp.IsSuccessStatusCode) throw new IOException($"LLM 서버 오류 {(int)resp.StatusCode}: {Short(body)}");
        var j = JsonNode.Parse(body);
        var ch = j?["choices"]?[0];
        string text = ch?["message"]?["content"]?.GetValue<string>() ?? ch?["text"]?.GetValue<string>() ?? "";
        string finish = ch?["finish_reason"]?.GetValue<string>() ?? "";
        int pt = (int)(JsonExt.Num(j?["usage"]?["prompt_tokens"]) ?? 0), ct = (int)(JsonExt.Num(j?["usage"]?["completion_tokens"]) ?? 0);
        return new LlmResult(text, finish, pt, ct, (DateTime.Now - t0).TotalSeconds);
    }

    /// <summary>로컬 모델이 흔히 내는 응답 꼴: 사고 과정, 잡담, 전체 코드 펜스, 표 칸 공백 변경, kv 행 누락.</summary>
    static string Flaky(string good)
    {
        var lines = good.Split('\n').ToList();
        int kv = lines.FindIndex(l => l.StartsWith("| ") && !l.StartsWith("| ##") && !l.StartsWith("|---"));
        if (kv >= 0 && kv + 1 < lines.Count && lines[kv + 1].StartsWith("| ")) lines.RemoveAt(kv + 1);   // 행 하나 빠뜨림
        for (int i = 0; i < lines.Count; i++) if (lines[i].StartsWith("| ")) lines[i] = lines[i].Replace(" | ", "|");  // 공백 변경(복원 대상)
        return "<think>골격을 채우자.</think>\n알겠습니다. 아래는 요청하신 원고입니다.\n```markdown\n" + string.Join("\n", lines) + "\n```\n";
    }

    static string Short(string s) => s.Length > 400 ? s.Substring(0, 400) + "…" : s;

    /// <summary>
    /// 모의 응답: {{LLM…}} 자리를 "추후결정"으로 채운다. 하네스·검증·조립 흐름을 LLM 없이 시험하는 용도(내용은 의미 없음).
    /// </summary>
    public static string Mock(string skeleton)
    {
        var sb = new StringBuilder();
        foreach (var line in skeleton.Split('\n'))
        {
            var whole = Regex.Match(line.Trim(), @"^\{\{LLM(?::\s*(?<h>.*))?\}\}$");
            if (whole.Success)
            {
                string h = whole.Groups["h"].Value;
                if (h.Contains("상자")) { sb.Append("입력 수신 | 추후결정\n처리 수행 | 추후결정\n결과 출력 | 추후결정\n"); continue; }
                if (h.Contains("없으면 지움") || h.Contains("변수 행")) continue;
                var cols = Regex.Match(h, @"열 (\d+)개");
                if (cols.Success) { sb.Append("| " + string.Join(" | ", Enumerable.Repeat("추후결정", int.Parse(cols.Groups[1].Value))) + " |\n"); continue; }
                sb.Append("추후결정.\n");
                continue;
            }
            sb.Append(Regex.Replace(line, @"\{\{LLM(?::[^}]*)?\}\}", "추후결정")).Append('\n');
        }
        return sb.ToString().TrimEnd() + "\n\n@@ISSUES\n- [근거부족] 모의 응답(mock): 내용 없음\n";
    }
}
