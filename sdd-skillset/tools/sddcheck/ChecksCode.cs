using System.Text.RegularExpressions;

namespace SddCheck;

public sealed partial class Verifier
{
    static readonly Regex FuncSpan = new(@"^(?:struct\s+)?([A-Za-z_]\w*)\s*\(.*\)$");
    static readonly Regex MemberSpan = new(@"^([A-Za-z_]\w*)((?:\s*(?:->|\.)\s*[A-Za-z_]\w*(?:\[[^\]]*\])?)+)$");
    static readonly Regex IdentSpan = new(@"^(?:(?:struct|enum|union)\s+)?([A-Za-z_]\w*)\s*\**(?:\[[^\]]*\])?$");
    static readonly Regex PathSpan = new(@"^[\w.\-/\\]+\.(?:c|h|cc|cpp|cxx|hpp|hh|hxx|inl|cs|py|java|rs|go|cmake|txt|md|json|ya?ml|toml|ini|sh|ps1|bat|in)$", RegexOptions.IgnoreCase);

    void CheckCode()
    {
        bool haveCode = ws.HasSymbols || ws.SourceTokens.Count > 0;
        bool haveFiles = ws.HasFiles;
        if (!haveCode && !haveFiles) return;
        foreach (var t in Texts)
        {
            if (t.Block.Kind == BK.Code) continue;
            string? prevFunc = null;   // 약칭(`_stop()`)을 풀 때 쓰는 같은 문단·칸의 앞 함수
            foreach (Match m in Inline.Code.Matches(Inline.StripTags(t.Text)))
            {
                string s = m.Groups[1].Value.Trim();
                if (s.Length == 0 || s.Contains('*') && s.Contains('/') ) continue;
                // "ui_ppi.c/.h": 같은 이름의 소스·헤더 쌍 약기
                var pair = Regex.Match(s, @"^(?<base>.+)\.(?<ext>c|cc|cpp|cxx)/\.(?:h|hh|hpp|hxx)$", RegexOptions.IgnoreCase);
                if (pair.Success) s = pair.Groups["base"].Value + "." + pair.Groups["ext"].Value;
                if (PathSpan.IsMatch(s))
                {
                    if (haveFiles && (s.Contains('/') || s.Contains('\\') || IsSourceExt(s)) && ws.FindFiles(s).Count == 0)
                        Add("V-CODE-08", Severity.Error, t.Block, t.Line, $"색인에 없는 파일 `{m.Groups[1].Value.Trim()}`", null, SuggestFile(s));
                    continue;
                }
                if (!haveCode) continue;
                Match fm = FuncSpan.Match(s);
                if (fm.Success)
                {
                    string name = fm.Groups[1].Value;
                    if (ws.Functions(name).Count > 0 || ws.KnownIdent(name)) { prevFunc = name; continue; }
                    string? full = ResolveShorthand(name, prevFunc);
                    if (full != null)
                    {
                        Add("V-CODE-01", Severity.Warning, t.Block, t.Line, $"함수 약칭 `{name}()` — 전체 이름 {full}()으로 쓴다", full + "()", full);
                        prevFunc = full;
                    }
                    else
                        Add("V-CODE-01", Severity.Error, t.Block, t.Line, $"함수 {name}()이(가) 소스에 없음", null, Sug(ws.Suggest(name, x => x.IsFunction)));
                    continue;
                }
                Match mm = MemberSpan.Match(s);
                if (mm.Success)
                {
                    foreach (Match part in Regex.Matches(mm.Groups[2].Value, @"[A-Za-z_]\w*"))
                        if (!Known(part.Value))
                        { Add("V-CODE-07", Severity.Error, t.Block, t.Line, $"필드 {part.Value}(`{s}`)이(가) 소스에 없음", null, Sug(ws.Suggest(part.Value))); break; }
                    continue;
                }
                Match im = IdentSpan.Match(s);
                if (im.Success)
                {
                    string name = im.Groups[1].Value;
                    if (name.Length > 1 && !Known(name))
                        Add("V-CODE-07", Severity.Error, t.Block, t.Line, $"식별자 {name}이(가) 소스에 없음", null, Sug(ws.Suggest(name)));
                }
            }
        }
    }

    /// <summary>알려진 식별자. "ui_", "PWR_ERR_"처럼 '_'로 끝나면 접두어로 본다.</summary>
    bool Known(string name) => ws.KnownIdent(name) || name.Length >= 3 && name.EndsWith('_') && ws.KnownPrefix(name);

    /// <summary>
    /// 약칭을 전체 함수 이름으로 푼다. "pwr_engine_start()/_stop()"의 _stop → pwr_engine_stop,
    /// "pwr_engine_set_cfar/cluster()"의 cluster → pwr_engine_set_cluster. 앞 함수 이름의 '_' 위치마다 접두를 바꿔 끼워 본다.
    /// </summary>
    string? ResolveShorthand(string tok, string? prev)
    {
        if (prev == null || tok.Length == 0) return null;
        string suf = tok.TrimStart('_');
        if (suf.Length == 0) return null;
        for (int i = prev.Length - 1; i > 0; i--)
            if (prev[i] == '_')
            {
                string cand = prev[..(i + 1)] + suf;
                if (cand != prev && ws.Functions(cand).Count > 0) return cand;
            }
        return null;
    }

    /// <summary>글 속 함수 참조 "a()", "a()/_b()", "a/b/c()"를 (쓴 이름, 푼 이름) 목록으로.</summary>
    List<(string written, string name)> FuncRefs(string text)
    {
        var res = new List<(string, string)>();
        string? prev = null;
        foreach (Match m in Regex.Matches(text, @"(?<![\w])(?<first>_?[A-Za-z_]\w*)(?<rest>(?:\s*(?:\(\))?\s*/\s*_?[A-Za-z]\w*)*)\s*\(\)"))
        {
            var names = new List<(string w, bool grouped)> { (m.Groups["first"].Value, false) };
            foreach (Match r in Regex.Matches(m.Groups["rest"].Value, @"/\s*(_?[A-Za-z]\w*)")) names.Add((r.Groups[1].Value, true));
            foreach (var (w, grouped) in names)
            {
                string n = w;
                // "a/update()"의 update처럼 '/' 묶음 안이거나 '_'로 시작하면, 함수가 아닐 때 약칭으로 본다(같은 이름의 변수가 있어도)
                if (ws.Functions(w).Count == 0 && (grouped || w.StartsWith('_') || !ws.KnownIdent(w)))
                    n = ResolveShorthand(w, prev) ?? w;
                res.Add((w, n));
                prev = n;
            }
        }
        return res;
    }

    static bool IsSourceExt(string s) => Regex.IsMatch(s, @"\.(c|h|cc|cpp|cxx|hpp|hh|hxx|inl|cs|py)$", RegexOptions.IgnoreCase);
    static string? Sug(string? s) => s;
    static readonly Regex PathTok = new(@"[\w.\-/\\]+\.(?:c|h|cc|cpp|cxx|hpp|hh|hxx|inl|cs|py)\b", RegexOptions.IgnoreCase);

    string? SuggestFile(string s)
    {
        string name = Path.GetFileName(s.Replace('\\', '/'));
        var exact = ws.Files.Keys.FirstOrDefault(k => k.EndsWith("/" + name) || k == name);
        if (exact != null) return exact;
        return ws.Files.Keys.Select(k => (k, d: Workspace.Lev(Path.GetFileName(k), name))).Where(x => x.d <= 2).OrderBy(x => x.d).Select(x => x.k).FirstOrDefault();
    }

    /// <summary>변수·함수 목록 표(구분 | 형식(반환 값) | 이 름 | 기 능).</summary>
    void CheckFunctionList(Block t, Csu? csu)
    {
        if (t.HeaderRows == 0) return;
        var head = t.Rows[t.HeaderRows - 1].Select(c => c.Text.Replace(" ", "")).ToList();
        int kindC = head.FindIndex(h => h.Contains("구분")), typeC = head.FindIndex(h => h.StartsWith("형식")), nameC = head.FindIndex(h => h.Contains("이름"));
        if (kindC < 0 || nameC < 0) return;
        string kind = "";
        var listed = new HashSet<string>();
        foreach (var r in t.Rows.Skip(t.HeaderRows))
        {
            if (r.Count <= Math.Max(kindC, nameC)) continue;
            if (!r[kindC].MergeUp) kind = r[kindC].Text;
            if (!kind.Contains("함수")) continue;
            // 한 칸에 여러 함수를 묶어 쓸 수 있다("ui_panel(), ui_group(), ui_label()"). 백틱이 있으면 백틱 단위, 없으면 , / · <br>로 나눈다.
            var codes = Inline.Code.Matches(r[nameC].Text).Select(m => m.Groups[1].Value).ToList();
            var parts = codes.Count > 0 ? codes : Regex.Split(Inline.StripTags(r[nameC].Text), @"\s*(?:,|/|·|<br>)\s*").ToList();
            var names = parts.Select(n => Regex.Match(n.Trim(), @"^([A-Za-z_]\w*)").Groups[1].Value).Where(n => n.Length > 0).Distinct().ToList();
            foreach (var name in names)
            {
                listed.Add(name);
                var syms = ws.Functions(name);
                if (csu != null && ws.Design != null && !csu.Functions.Contains(name))
                {
                    string owner = ws.Design.FuncOwner.TryGetValue(name, out var o) ? $"(설계 지도상 {o.Id} 소속)" : "(설계 지도에 없음)";
                    Add("V-CODE-02", Severity.Error, t, r[nameC].Line, $"{csu.Id} 함수 목록의 {name}()이(가) 이 CSU 함수가 아님{owner}");
                }
                if (typeC >= 0 && syms.Count > 0 && !r[typeC].MergeUp)
                {
                    string cell = r[typeC].Text;
                    // 이 CSU 파일의 정의를 우선(플랫폼별 구현이면 여러 개)
                    var mine = syms.Where(x => csu == null || csu.Files.Count == 0 || csu.Files.Any(f => x.Path.EndsWith(f) || f.EndsWith(x.Path))).ToList();
                    if (mine.Count == 0) mine = syms;
                    var rets = mine.Select(x => NormType(x.Return)).Where(x => x.Length > 0).ToHashSet();
                    foreach (var x in rets.ToList()) rets.Add(Regex.Replace(x, @"\[.*\]$", ""));   // Python 주석형 tuple[...] → tuple
                    if (rets.Count == 0) continue;   // 반환형 정보 없음(Python 등)
                    // 한 칸에 여러 형식("void / UI_Rect", "static unsigned __stdcall / static void*")이면 하나라도 맞으면 된다. 괄호 주석은 뺀다.
                    var raw = Regex.Split(Regex.Replace(Inline.StripTags(cell), @"\([^()]*\)", ""), @"\s*(?:/|,|<br>)\s*").Where(x => NormType(x).Length > 0).ToList();
                    var alts = raw.Select(NormType).ToList();
                    if (alts.Count > 0) alts.Add(NormType(Inline.StripTags(cell)));   // 쉼표가 든 형식(Python tuple[a, b]) 전체
                    if (alts.Count == 0)
                        Add("V-CODE-04", Severity.Warning, t, r[typeC].Line, $"{name}() 형식 칸에 반환형이 없음: '{cell}'", string.Join(" / ", mine.Select(x => x.Return).Distinct()));
                    else if (!alts.Any(rets.Contains))
                        Add("V-CODE-04", Severity.Warning, t, r[typeC].Line, $"{name}() 형식 '{cell}'이(가) 시그니처 반환형 '{string.Join(" / ", mine.Select(x => x.Return).Distinct())}'과 다름", mine[0].Return);
                    // 묶은 행("int / static void")은 이 함수의 반환형과 맞는 형식이 모두 static일 때만 따진다.
                    else if (raw.Where(x => rets.Contains(NormType(x))).All(x => Regex.IsMatch(x, @"\bstatic\b")) && !mine.Any(x => x.Static))
                        Add("V-CODE-04", Severity.Warning, t, r[typeC].Line, $"{name}()은(는) 정적 함수가 아님(형식 칸에 static)");
                }
            }
        }
        if (csu != null)
        {
            var missing = csu.Functions.Where(f => !listed.Contains(f)).ToList();
            if (missing.Count > 0)
                Add("V-CODE-03", Severity.Error, t, t.Line, $"{csu.Id} 함수 목록에 설계 지도 함수 {missing.Count}개 없음: {string.Join(", ", missing.Take(10))}{(missing.Count > 10 ? " …" : "")}");
        }
    }

    /// <summary>반환형 비교용: 저장 부류·호출 규약·내보내기 매크로·struct를 지우고 공백을 없앤다.</summary>
    static string NormType(string s) =>
        Regex.Replace(Regex.Replace(Inline.StripTags(s).Replace("`", ""),
            @"\b(static|inline|extern|__inline|__forceinline|struct|WINAPI|CALLBACK|APIENTRY|WINAPIV|__cdecl|__stdcall|__fastcall|[A-Z][A-Z0-9]*_(API|CALL|EXPORT|IMPORT|INLINE))\b", ""), @"\s+", "");

    /// <summary>함수 내역 kv 표(기능, 모함수명, 소스파일명, 입 력, 출 력, 처 리).</summary>
    void CheckFunctionDetail(Block t, string func, Csu? csu)
    {
        var syms = ws.Functions(func);
        if (syms.Count == 0)
        {
            if (ws.HasSymbols) Add("V-CODE-01", Severity.Error, t, t.Line, $"함수 내역의 {func}()이(가) 심볼에 없음", null, ws.Suggest(func, x => x.IsFunction));
            return;
        }
        if (csu != null && !csu.Functions.Contains(func))
        {
            string owner = ws.Design != null && ws.Design.FuncOwner.TryGetValue(func, out var o) ? $"(설계 지도상 {o.Id} 소속)" : "(설계 지도에 없음)";
            Add("V-CODE-02", Severity.Error, t, t.Line, $"{csu.Id}에 {func}() 함수 내역이 있음{owner}");
        }
        string? Cell(string key)
        {
            foreach (var r in t.Rows)
                for (int c = 0; c + 1 < r.Count; c++)
                    if (r[c].Key && r[c].Text.Replace(" ", "") == key.Replace(" ", "")) return r[c + 1].Text;
            return null;
        }
        int Line(string key) => t.Rows.FirstOrDefault(r => r.Count > 0 && r[0].Text.Replace(" ", "") == key.Replace(" ", ""))?[0].Line ?? t.Line;

        string? src = Cell("소스파일명");
        if (src != null)
        {
            string path = Inline.StripTags(src).Replace("`", "").Trim();
            // "pwr_engine.c(선언 pwr_core.h)"처럼 주석이 붙으면 경로 모양 토큰 중 하나라도 정의 위치면 된다
            var toks = PathTok.Matches(path).Select(x => x.Value).DefaultIfEmpty(path).ToList();
            bool Same(Sym s, string p) => s.Path == p || s.Path.EndsWith("/" + p) || p.EndsWith("/" + s.Path);
            if (!toks.Any(p => syms.Any(s => Same(s, p))))
                Add("V-CODE-06", Severity.Error, t, Line("소스파일명"), $"{func}() 소스파일명 '{path}'이(가) 정의 위치와 다름", string.Join(", ", syms.Select(s => s.Path).Distinct()));
        }
        string? parents = Cell("모함수명");
        if (parents != null && ws.HasCalls)
        {
            foreach (var (w, p) in FuncRefs(Inline.StripTags(parents).Replace("`", "")))
            {
                if (ws.Calls.Contains((p, func))) continue;
                if (ws.Functions(p).Count == 0 && !ws.KnownIdent(p))
                    Add("V-CODE-01", Severity.Error, t, Line("모함수명"), $"모함수 {w}()이(가) 소스에 없음", null, ws.Suggest(p, x => x.IsFunction));
                else
                    Add("V-CODE-05", Severity.Warning, t, Line("모함수명"), $"{p}() → {func}() 호출 관계가 calls.jsonl에 없음(함수 포인터·콜백·간접 호출이면 수용 처리)");
            }
        }
    }
}
