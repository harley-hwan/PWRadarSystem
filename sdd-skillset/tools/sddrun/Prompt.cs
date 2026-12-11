using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SddCheck;

namespace SddRun;

/// <summary>prompts/의 틀에 작업 단위의 입력 자료와 골격을 채운다(prompts/README.md 2·3절).</summary>
public sealed class PromptBuilder
{
    readonly Facts fx;
    readonly RunConfig cfg;
    readonly Library lib;
    readonly Guidance guide;
    public readonly string System;

    public PromptBuilder(Facts fx, RunConfig cfg, Library lib, Guidance guide)
    {
        this.fx = fx; this.cfg = cfg; this.lib = lib; this.guide = guide;
        var sys = new StringBuilder(Txt.Read(cfg.Skill("skills", "sdd-section-writer", "prompts", "system.md")).Trim());
        string agents = cfg.Skill("AGENTS.md");
        if (cfg.IncludeAgents && File.Exists(agents)) sys.Append("\n\n# 공통 규칙(AGENTS.md)\n\n").Append(Txt.Read(agents).Trim());
        System = sys.ToString() + "\n";
    }

    public static string TemplateFor(string kind) => kind switch
    {
        "csu_detail" => "unit-csu-detail.md",
        "csc_concept" => "unit-csc-concept.md",
        "interface_ext" => "unit-interface-ext.md",
        "interface_int" => "unit-interface-int.md",
        _ => "unit-narrative.md",
    };

    string Tpl(string file) => Regex.Replace(Txt.Read(cfg.Skill("skills", "sdd-section-writer", "prompts", file)), @"<!--.*?-->\s*", "", RegexOptions.Singleline).Trim() + "\n";

    public static string FirstHeading(string skeleton) => skeleton.Split('\n').First(l => l.StartsWith('#'));

    public string SelfCheck(string first) => Tpl("self-check.md").Replace("${first_heading}", first).Trim();

    /// <summary>작성 프롬프트. truncated: 입력 자료를 예산 때문에 잘랐는지.</summary>
    public (string User, Dictionary<string, string> Vars, bool Truncated) Build(Unit u, string skeleton)
    {
        string first = FirstHeading(skeleton);
        var v = new Dictionary<string, string>
        {
            ["first_heading"] = first,
            ["skeleton"] = skeleton.TrimEnd(),
            ["self_check"] = SelfCheck(first),
            ["baseline"] = cfg.Baseline.Length > 0 ? cfg.Baseline : "추후결정",
            ["design_item"] = DesignItem(u),
            ["signatures"] = Signatures(u),
            ["facts"] = FactLines(u),
            ["evidence"] = EvidenceLines(u),
            ["confirmed_defects"] = Defects(u),
            ["summaries"] = Summaries(u),
            ["guidance"] = GuidanceFor(u),
            ["fewshot"] = lib.Fewshot(u.Kind) is { Length: > 0 } f ? f : "없음",
            ["cautions"] = lib.Cautions(u.Kind),
            ["code_excerpts"] = "",
        };
        string tpl = Tpl(TemplateFor(u.Kind));
        int budget = cfg.MaxContext - cfg.MaxOutput - 512;
        int Used() => cfg.EstTokens(System) + cfg.EstTokens(Fill(tpl, v));
        // 예산이 모자라면 퓨샷 → 주의 목록 → 근거 순으로 뺀다(local-llm-operation.md 2절)
        foreach (var drop in new[] { "fewshot", "cautions", "evidence", "summaries" })
            if (Used() > budget) v[drop] = "없음";
        int left = budget - Used();
        var (code, cut) = Excerpts(u, left);
        v["code_excerpts"] = code.Length > 0 ? code : "없음";
        return (Fill(tpl, v), v, cut || Used() > budget);
    }

    public string Repair(Unit u, Dictionary<string, string> v, string previous, string errors, bool addFewshot)
    {
        string inputs = $"[설계 지도]\n{v["design_item"]}\n\n[시그니처·호출 관계]\n{v["signatures"]}\n\n[소스 발췌]\n{v["code_excerpts"]}\n\n[사실]\n{v["facts"]}\n{v["evidence"]}\n\n[확정된 결함]\n{v["confirmed_defects"]}";
        var r = new Dictionary<string, string>(v)
        {
            ["inputs"] = inputs, ["previous"] = previous.TrimEnd(), ["errors"] = errors,
            ["fewshot"] = addFewshot && lib.Fewshot(u.Kind).Length > 0 ? "[예시 — 형식만 참고]\n" + lib.Fewshot(u.Kind) : "",
        };
        // 재작성은 입력이 두 배(원래 자료 + 직전 원고)이므로 소스 발췌를 줄인다
        int budget = cfg.MaxContext - cfg.MaxOutput - 512;
        string tpl = Tpl("repair.md");
        string text = Fill(tpl, r);
        while (cfg.EstTokens(System + text) > budget && r["inputs"].Length > 2000)
        {
            r["inputs"] = r["inputs"].Substring(0, r["inputs"].Length * 3 / 4) + "\n…(예산 때문에 줄임)";
            text = Fill(tpl, r);
        }
        return text;
    }

    static string Fill(string tpl, Dictionary<string, string> v)
    {
        string s = Regex.Replace(tpl, @"\$\{(\w+)\}", m => v.TryGetValue(m.Groups[1].Value, out var x) ? x : m.Value);
        var left = Regex.Match(s, @"\$\{\w+\}");
        if (left.Success) throw new InvalidOperationException($"프롬프트 틀의 자리표시 {left.Value}를 채우지 못함(하네스 오류)");
        return s;
    }

    // ------------------------------------------------------------------ 입력 자료

    List<Csu> CsusOf(Unit u) => u.Kind switch
    {
        "csu_detail" => new() { u.Root.E.Csu! },
        "csc_concept" => u.Root.E.Csc?.Csus.ToList() ?? new(),
        "interface_user" => u.Root.E.Ieir?.Items.Select(i => fx.D.CsuById.GetValueOrDefault(i.Csu)).Where(c => c != null).Distinct().ToList()! ?? new(),
        _ => new(),
    };

    HashSet<string> FilesOf(Unit u)
    {
        var f = CsusOf(u).SelectMany(c => c.Files).ToHashSet();
        if (u.Root.E.Csc is Csc csc) foreach (var x in csc.Json.StrList("files")) f.Add(x);
        if (u.Root.E.Ieir is Ieir ie) foreach (var x in ie.Json.StrList("files")) f.Add(x);
        return f;
    }

    string DesignItem(Unit u)
    {
        var sb = new StringBuilder();
        var d = fx.D;
        switch (u.Kind)
        {
            case "csu_detail":
            {
                var c = u.Root.E.Csu!;
                sb.AppendLine($"CSCI: {c.Csc.Csci.Id} {c.Csc.Csci.Name}");
                sb.AppendLine($"CSC: {c.Csc.Id} {c.Csc.Name}({c.Csc.Abbr})");
                sb.AppendLine($"CSU: {c.Id} {c.Name} — 설계 식별자 {c.DesignId}, 기능구분 {c.Json.Str("kind") ?? "-"}");
                Kv(sb, c.Json, "id", "name", "design_id", "kind", "functions");
                sb.AppendLine($"함수({c.Functions.Count}개): {string.Join(", ", c.Functions)}");
                if (u.Funcs.Count > 0) sb.AppendLine($"이 요청에서 함수 내역을 쓸 함수: {string.Join(", ", u.Funcs)}");
                if (u.Parts > 1) sb.AppendLine($"(함수 내역을 {u.Parts}회로 나누어 쓰는 중 {u.Part}회차)");
                break;
            }
            case "csc_concept":
            {
                var c = u.Root.E.Csc!;
                sb.AppendLine($"CSCI: {c.Csci.Id} {c.Csci.Name}");
                sb.AppendLine($"CSC: {c.Id} {c.Name}({c.Abbr}), 파일: {string.Join(", ", c.Json.StrList("files"))}");
                foreach (var x in c.Csus)
                    sb.AppendLine($"- CSU {x.Id} {x.Name}({x.DesignId}), 파일 {string.Join(", ", x.Files)}, 함수 {x.Functions.Count}개: {string.Join(", ", x.Functions.Take(25))}{(x.Functions.Count > 25 ? " …" : "")}");
                break;
            }
            case "interface_ext": case "interface_int": case "interface_user":
            {
                var ie = u.Root.E.Ieir!;
                sb.AppendLine($"인터페이스: {ie.Id} {ie.Name} ({(ie.Kind == "external" ? "외부" : ie.Kind == "internal" ? "내부" : "사용자")})");
                Kv(sb, ie.Json, "ieir", "name");
                foreach (var it in ie.Items)
                    sb.AppendLine($"- {it.U} {it.Name}, 담당 CSU {it.Csu}{(d.CsuById.TryGetValue(it.Csu, out var cu) ? " " + cu.Name : "")}");
                break;
            }
            default:
            {
                var sys = fx.DesignRaw["system"];
                sb.AppendLine($"시스템: {sys.Str("name")} ({sys.Str("abbr")}), 버전 {sys.Str("version")}, 기준선 {sys.Str("baseline")}");
                foreach (var ci in d.Cscis)
                {
                    sb.AppendLine($"CSCI {ci.Id} {ci.Name}: CSC {ci.Cscs.Count}개, CSU {ci.Cscs.Sum(c => c.Csus.Count)}개");
                    foreach (var c in ci.Cscs)
                        sb.AppendLine($"  - {c.Id} {c.Name}({c.Abbr}): " + string.Join(", ", c.Csus.Select(x => $"{x.Id} {x.Name}({x.DesignId})")));
                }
                foreach (var ie in d.Ieirs) sb.AppendLine($"인터페이스 {ie.Id} {ie.Name} ({ie.Kind})" + (ie.Subs.Count > 0 ? ": " + string.Join(", ", ie.Subs.Values) : ""));
                var req = fx.DesignRaw["requirements"];
                if (req.Objs("items").Any())
                {
                    sb.AppendLine($"요구사항{(req.Bool("provisional") ? "(잠정)" : "")}:");
                    foreach (var r in req.Objs("items")) sb.AppendLine($"  - {r.Str("id")} {r.Str("name")}: {r.Str("summary")}");
                }
                break;
            }
        }
        return sb.ToString().TrimEnd();
    }

    static void Kv(StringBuilder sb, JsonObject o, params string[] skip)
    {
        foreach (var (k, val) in o)
        {
            if (skip.Contains(k) || val == null || k == "csu" || k == "items") continue;
            string s = val is JsonValue ? JsonExt.ScalarText(val) ?? "" : val.ToJsonString(Report.Json).Replace("\n", " ");
            if (s.Length > 0 && s != "null") sb.AppendLine($"{k}: {Regex.Replace(s, @"\s+", " ")}");
        }
    }

    string Signatures(Unit u)
    {
        var csus = CsusOf(u);
        if (csus.Count == 0) return "없음";
        var sb = new StringBuilder();
        foreach (var c in csus)
            foreach (var f in c.Functions.Distinct())
            {
                var s = fx.Fn(f, c);
                if (s == null) { sb.AppendLine($"- {f}: 색인에 없음"); continue; }
                var callers = fx.CallersOf(f); var callees = fx.CalleesOf(f);
                sb.AppendLine($"- {Regex.Replace(s.Signature, @"\s+", " ")} — {s.Path}:{s.Line}-{s.End}" +
                              (callers.Count > 0 ? $"; 호출자: {string.Join(", ", callers.Take(8))}{(callers.Count > 8 ? " …" : "")}" : "; 호출자 없음") +
                              (callees.Count > 0 ? $"; 호출: {string.Join(", ", callees.Take(10))}{(callees.Count > 10 ? " …" : "")}" : ""));
            }
        return sb.ToString().TrimEnd();
    }

    string FactLine(Fact f) => $"{f.Key} = {JsonExt.ScalarText(f.Value) ?? f.Value?.ToJsonString()} {f.Unit}".TrimEnd() + (f.SrcPath != null ? $" ({f.SrcPath}:{f.SrcLine})" : "");

    string FactLines(Unit u)
    {
        var files = FilesOf(u);
        IEnumerable<Fact> pick = fx.Ws.Facts.Values.Where(f => f.Verified);
        pick = files.Count > 0
            ? pick.Where(f => f.SrcPath != null && files.Contains(f.SrcPath))
            : pick.Where(f => Regex.IsMatch(f.Key, @"^(build|env|cfg\.default|limit|status|cli|doc|abi)\."));
        var l = pick.Take(cfg.MaxFacts).Select(FactLine).ToList();
        return l.Count > 0 ? "인용 태그 {{F:키}}:\n" + string.Join("\n", l) : "없음";
    }

    string EvidenceLines(Unit u)
    {
        var keys = CsusOf(u).SelectMany(c => c.Functions.Append(c.Id.ToLowerInvariant())).ToHashSet();
        var all = fx.Ws.Evidence.Values.ToList();
        var pick = all.OrderByDescending(e => keys.Any(k => e.Key.Contains(k, StringComparison.OrdinalIgnoreCase)) ? 1 : 0).Take(cfg.MaxEvidence).Select(FactLine).ToList();
        return pick.Count > 0 ? "인용 태그 {{E:키}}:\n" + string.Join("\n", pick) : "없음";
    }

    string Defects(Unit u)
    {
        var ids = CsusOf(u).Select(c => c.Id).ToHashSet();
        string? num = u.Root.Number;
        var l = fx.Ws.Defects.Where(x => x.Document && (ids.Contains(x.Csu) || (num != null && x.Sections.Any(s => s == num || s.StartsWith(num + ".")))))
            .Select(x => $"- {x.Id} ({x.Csu}): {x.Title}" + (x.Sections.Count > 0 ? $" — 기재 절 {string.Join(", ", x.Sections)}" : "")).ToList();
        return l.Count > 0 ? string.Join("\n", l) : "없음";
    }

    string Summaries(Unit u)
    {
        var dir = Path.Combine(fx.Ws.WorkDir, "25_facts", "summaries");
        if (!Directory.Exists(dir)) return "없음";
        var sb = new StringBuilder();
        foreach (var f in FilesOf(u))
        {
            string p = Path.Combine(dir, f.Replace('/', '_') + ".md");
            if (File.Exists(p)) sb.AppendLine($"■ {f}").AppendLine(Txt.Read(p).Trim());
        }
        return sb.Length > 0 ? sb.ToString().TrimEnd() : "없음";
    }

    string GuidanceFor(Unit u)
    {
        var heads = new List<Inst> { u.Root };
        if (!u.ExactRoot) heads.AddRange(u.Root.Desc());
        else heads.AddRange(u.Included.SelectMany(i => i.Desc().Prepend(i)));
        var sb = new StringBuilder();
        foreach (var h in heads)
        {
            string? g = h.Node.Str("guidance") ?? guide.Get(h.E.NodeId);
            if (g != null) sb.AppendLine($"- {h.Number ?? ""} {h.E.TitlePattern}: {g}".Trim());
        }
        return sb.Length > 0 ? sb.ToString().TrimEnd() : "없음";
    }

    (string, bool) Excerpts(Unit u, int tokens)
    {
        var parts = new List<string>();
        switch (u.Kind)
        {
            case "csu_detail":
            {
                var c = u.Root.E.Csu!;
                var order = u.Funcs.Concat(u.Part == 1 ? c.Functions.Except(u.Funcs) : Enumerable.Empty<string>()).Distinct();
                foreach (var f in order) if (fx.Fn(f, c) is Sym s) parts.Add(fx.FunctionExcerpt(s, 300));
                break;
            }
            case "csc_concept":
                foreach (var c in u.Root.E.Csc!.Csus)
                    foreach (var f in fx.MajorFunctions(c, cfg).Take(3))
                        if (fx.Fn(f, c) is Sym s) parts.Add(fx.FunctionExcerpt(s, 120));
                break;
            case "interface_ext": case "interface_int":
            {
                var ie = u.Root.E.Ieir!;
                foreach (var st in ie.Json.StrList("data_elements")) if (fx.HasStruct(st)) parts.Add(fx.StructExcerpt(st));
                foreach (var f in ie.Json.StrList("functions")) if (fx.Fn(f, null) is Sym s) parts.Add(fx.FunctionExcerpt(s, 200));
                break;
            }
            case "interface_user":
                foreach (var c in CsusOf(u))
                    foreach (var f in fx.MajorFunctions(c, cfg).Take(2))
                        if (fx.Fn(f, c) is Sym s) parts.Add(fx.FunctionExcerpt(s, 120));
                break;
            default:
                foreach (var doc in DocFiles())
                    parts.Add($"■ 개발 문서 {Path.GetFileName(doc)}\n" + Txt.Read(doc).Trim());
                break;
        }
        var sb = new StringBuilder();
        bool cut = false;
        foreach (var p in parts)
        {
            if (cfg.EstTokens(sb.ToString() + p) > tokens)
            {
                cut = true;
                int room = (int)((tokens - cfg.EstTokens(sb.ToString())) * cfg.CharsPerToken * 0.9);
                if (room > 800) sb.AppendLine(p.Substring(0, Math.Min(p.Length, room))).AppendLine("…(예산 때문에 뒷부분 생략)");
                break;
            }
            sb.AppendLine(p);
        }
        return (sb.ToString().TrimEnd(), cut);
    }

    IEnumerable<string> DocFiles()
    {
        foreach (var pat in cfg.Docs)
        {
            foreach (var root in fx.Ws.SourceRoots.Append(fx.Ws.WorkDir))
            {
                string full = Path.IsPathRooted(pat) ? pat : Path.Combine(root, pat);
                string dir = Path.GetDirectoryName(full)!, mask = Path.GetFileName(full);
                if (!Directory.Exists(dir)) continue;
                var hits = Directory.GetFiles(dir, mask).Where(f => Regex.IsMatch(f, @"\.(md|txt|rst)$", RegexOptions.IgnoreCase)).OrderBy(f => f).ToList();
                foreach (var h in hits) yield return h;
                if (hits.Count > 0) break;
            }
        }
    }
}
