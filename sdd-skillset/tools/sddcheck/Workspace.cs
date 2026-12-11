using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SddCheck;

public sealed class Sym
{
    public string Id = "", Name = "", Kind = "", Path = "", Signature = "", Return = "", Parent = "";
    public int Line, End;
    public bool Static;
    public bool IsFunction => Kind is "function" or "inline_function" or "method" or "macro_function";
}

public sealed class Fact
{
    public string Key = "", Unit = "", Status = "";
    public JsonNode? Value;
    public bool Verified = true;
    public string? SrcPath;
    public int SrcLine;
}

public sealed class FileRec { public string Path = "", Role = "", Lang = ""; public int Lines; }

public sealed class Csci { public string Id = "", Name = ""; public JsonObject Json = new(); public List<Csc> Cscs = new(); }
public sealed class Csc { public string Id = "", Abbr = "", Name = ""; public Csci Csci = null!; public JsonObject Json = new(); public List<Csu> Csus = new(); }
public sealed class Csu
{
    public string Id = "", Name = "", DesignId = "";
    public Csc Csc = null!;
    public JsonObject Json = new();
    public List<string> Functions = new(), Files = new(), KnownDefects = new();
}
public sealed class Ieir
{
    public string Kind = "", Id = "", Name = "";
    public JsonObject Json = new();
    public Dictionary<string, string> Subs = new();     // ie/iec/iep/ii/iic/iip → 식별자
    public List<UItem> Items = new();
}
public sealed class UItem { public string U = "", Name = "", Csu = ""; public Ieir Ieir = null!; public JsonObject Json = new(); }
public sealed class Defect { public string Id = "", Csu = "", Title = ""; public bool Document = true; public List<string> Sections = new(); }

public sealed class Design
{
    public string Abbr = "";
    public List<Csci> Cscis = new();
    public List<Csc> Cscs = new();          // order.csc 순서
    public List<Csu> Csus = new();
    public List<Ieir> Ieirs = new();
    public List<UItem> UItems = new();
    public Dictionary<string, string> Ids = new();   // 식별자 → 종류(design, ieir, ie, …, u, req, test)
    public Dictionary<string, Csu> FuncOwner = new();
    public Dictionary<string, Csc> CscById = new();
    public Dictionary<string, Csu> CsuById = new();
}

public sealed class Workspace
{
    public string WorkDir = "";
    public string ManuscriptDir = "";
    public JsonObject Project = new();
    public List<string> SourceRoots = new();
    public Dictionary<string, FileRec> Files = new(StringComparer.Ordinal);
    public Dictionary<string, List<Sym>> SymByName = new(StringComparer.Ordinal);
    public HashSet<(string, string)> Calls = new();
    public bool HasFiles, HasSymbols, HasCalls;
    public Dictionary<string, Fact> Facts = new(), Evidence = new();
    public bool HasFacts, HasEvidence;
    public Design? Design;
    public List<Defect> Defects = new();
    public JsonObject? Spec;
    public HashSet<string> SourceTokens = new(StringComparer.Ordinal);
    public Dictionary<string, string> Terms = new();
    public HashSet<string> AllowIdents = new(StringComparer.Ordinal);
    public List<string> ExtraPlaceholders = new();
    public List<JsonObject> IssuesJsonl = new();
    public List<Finding> LoadFindings = new();
    public double BodyWidthMm = 160;
    readonly Dictionary<string, string[]?> fileCache = new();

    public static Workspace Empty(string dir) => new() { WorkDir = dir, ManuscriptDir = dir };

    public static Workspace Load(string work, string? manuscriptDir, List<string> extraRoots)
    {
        var ws = new Workspace { WorkDir = Path.GetFullPath(work) };
        ws.ManuscriptDir = manuscriptDir != null ? Path.GetFullPath(manuscriptDir) : Path.Combine(ws.WorkDir, "50_manuscript");
        string P(string rel) => Path.Combine(ws.WorkDir, rel);
        void Note(string msg) => ws.LoadFindings.Add(new Finding("V-INPUT", Severity.Info, "work", 0, msg));

        if (File.Exists(P("project.yaml")) && Yaml.Load(P("project.yaml")) is JsonObject pj) ws.Project = pj;
        var inputs = ws.Project["inputs"];
        foreach (var r in inputs.StrList("source_roots").Concat(extraRoots))
        {
            string full = Path.IsPathRooted(r) ? r : Path.GetFullPath(Path.Combine(ws.WorkDir, r));
            if (Directory.Exists(full)) ws.SourceRoots.Add(full); else Note($"소스 루트 없음: {r}");
        }
        var verify = ws.Project["verify"];
        if (verify is JsonObject vo)
        {
            if (vo["terms"] is JsonObject terms) foreach (var kv in terms) ws.Terms[kv.Key] = JsonExt.ScalarText(kv.Value) ?? "";
            foreach (var a in verify.StrList("allow_identifiers")) ws.AllowIdents.Add(a);
            ws.ExtraPlaceholders.AddRange(verify.StrList("placeholders"));
        }

        foreach (var o in ReadJsonl(P("20_code/files.jsonl"), ws, out ws.HasFiles))
        {
            var f = new FileRec { Path = o.Str("path") ?? "", Role = o.Str("role") ?? "", Lang = o.Str("lang") ?? "" };
            f.Lines = (int)(JsonExt.Num(o["lines"]) ?? 0);
            if (f.Path.Length > 0) ws.Files[f.Path] = f;
        }
        foreach (var o in ReadJsonl(P("20_code/symbols.jsonl"), ws, out ws.HasSymbols))
        {
            var s = new Sym
            {
                Id = o.Str("id") ?? "", Name = o.Str("name") ?? "", Kind = o.Str("kind") ?? "", Path = o.Str("path") ?? "",
                Signature = o.Str("signature") ?? "", Return = o.Str("return") ?? "", Parent = o.Str("parent") ?? "",
                Line = (int)(JsonExt.Num(o["line"]) ?? 0), End = (int)(JsonExt.Num(o["end"]) ?? 0), Static = o.Bool("static"),
            };
            if (s.Name.Length == 0) continue;
            if (!ws.SymByName.TryGetValue(s.Name, out var l)) ws.SymByName[s.Name] = l = new();
            l.Add(s);
        }
        foreach (var o in ReadJsonl(P("20_code/calls.jsonl"), ws, out ws.HasCalls))
            ws.Calls.Add((StripPrefix(o.Str("caller")), StripPrefix(o.Str("callee"))));
        foreach (var o in ReadJsonl(P("25_facts/facts.jsonl"), ws, out ws.HasFacts)) { var f = ToFact(o); if (f.Key.Length > 0) ws.Facts[f.Key] = f; }
        foreach (var o in ReadJsonl(P("30_evidence/evidence.jsonl"), ws, out ws.HasEvidence)) { var f = ToFact(o); if (f.Key.Length > 0) ws.Evidence[f.Key] = f; }
        foreach (var o in ReadJsonl(Path.Combine(ws.ManuscriptDir, "issues.jsonl"), ws, out _)) ws.IssuesJsonl.Add(o);

        if (File.Exists(P("40_design/design_map.yaml"))) ws.Design = LoadDesign(Yaml.Load(P("40_design/design_map.yaml")) as JsonObject ?? new JsonObject(), ws);
        else Note("40_design/design_map.yaml 없음: 식별자·구조 반복·CSU 귀속 검사를 건너뜀");
        if (File.Exists(P("25_facts/confirmed_defects.yaml")) && Yaml.Load(P("25_facts/confirmed_defects.yaml")) is JsonArray da)
            foreach (var d in da.OfType<JsonObject>())
                ws.Defects.Add(new Defect { Id = d.Str("id") ?? "", Csu = d.Str("csu") ?? "", Title = d.Str("title") ?? "", Document = d.Bool("document", true), Sections = d.StrList("sections") });
        if (File.Exists(P("10_template/template_spec.json")))
        {
            ws.Spec = JsonNode.Parse(File.ReadAllText(P("10_template/template_spec.json"), Encoding.UTF8)) as JsonObject;
            var mm = ws.Spec?["template"]?["page"]?["margin_mm"];
            double? l = JsonExt.Num(mm?["left"]), r = JsonExt.Num(mm?["right"]);
            string? size = ws.Spec?["template"]?["page"].Str("size");
            double pw = size == "A4" || size == null ? 210 : size == "B5" ? 182 : 210;
            if (l != null && r != null) ws.BodyWidthMm = pw - l.Value - r.Value;
        }
        else Note("10_template/template_spec.json 없음: 템플릿 구조 검사(V-STR)를 건너뜀");
        if (!ws.HasSymbols) Note("20_code/symbols.jsonl 없음: 코드 식별자 검사가 소스 토큰만으로 판정함");
        if (!ws.HasFacts) Note("25_facts/facts.jsonl 없음");

        // 소스 토큰(백틱 식별자의 실존 판정용)
        var codeExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".c", ".h", ".cc", ".cpp", ".cxx", ".hpp", ".hh", ".hxx", ".inl", ".cs", ".py", ".java", ".rs", ".go", ".m", ".mm", ".cmake", ".txt", ".in" };
        IEnumerable<string> paths = ws.HasFiles ? ws.Files.Keys : Enumerable.Empty<string>();
        foreach (var rel in paths)
        {
            if (!codeExt.Contains(Path.GetExtension(rel))) continue;
            var lines = ws.ReadSource(rel);
            if (lines == null) continue;
            foreach (var l in lines) foreach (Match m in Ident.Matches(l)) ws.SourceTokens.Add(m.Value);
        }
        if (ws.HasFiles && ws.SourceRoots.Count == 0) Note("소스 루트가 없어 소스 토큰·{{S:…}} 범위 내용 검사를 건너뜀(project.yaml inputs.source_roots 또는 --source)");
        return ws;
    }

    public static readonly Regex Ident = new(@"[A-Za-z_][A-Za-z0-9_]*");

    static string StripPrefix(string? id) { if (id == null) return ""; int c = id.IndexOf(':'); return c >= 0 ? id.Substring(c + 1) : id; }

    static Fact ToFact(JsonObject o) => new()
    {
        Key = o.Str("key") ?? "", Value = o["value"]?.DeepClone(), Unit = o.Str("unit") ?? "", Status = o.Str("status") ?? "",
        Verified = o["verified"] is not JsonValue v || !v.TryGetValue<bool>(out bool b) || b,
        SrcPath = o["src"].Str("path"), SrcLine = (int)(JsonExt.Num(o["src"]?["line"]) ?? 0),
    };

    static IEnumerable<JsonObject> ReadJsonl(string path, Workspace ws, out bool exists)
    {
        exists = File.Exists(path);
        var res = new List<JsonObject>();
        if (!exists) return res;
        int n = 0;
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            n++;
            if (line.Trim().Length == 0) continue;
            try { if (JsonNode.Parse(line) is JsonObject o) res.Add(o); }
            catch (JsonException e) { ws.LoadFindings.Add(new Finding("V-INPUT", Severity.Error, Path.GetFileName(path), n, $"JSON 형식 오류: {e.Message}")); }
        }
        return res;
    }

    static Design LoadDesign(JsonObject j, Workspace ws)
    {
        var d = new Design { Abbr = j["system"].Str("abbr") ?? "" };
        void Id(string? id, string kind, string where)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (d.Ids.TryGetValue(id, out var k0)) ws.LoadFindings.Add(new Finding("V-ID-01", Severity.Error, "design_map.yaml", 0, $"식별자 중복: {id}({k0}, {kind})"));
            else d.Ids[id] = kind;
        }
        foreach (var ci in j.Objs("csci"))
        {
            var csci = new Csci { Id = ci.Str("id") ?? "", Name = ci.Str("name") ?? "", Json = ci };
            d.Cscis.Add(csci);
            foreach (var co in ci.Objs("csc"))
            {
                var csc = new Csc { Id = co.Str("id") ?? "", Abbr = co.Str("abbr") ?? "", Name = co.Str("name") ?? "", Csci = csci, Json = co };
                csci.Cscs.Add(csc); d.CscById[csc.Id] = csc;
                foreach (var uo in co.Objs("csu"))
                {
                    var csu = new Csu
                    {
                        Id = uo.Str("id") ?? "", Name = uo.Str("name") ?? "", DesignId = uo.Str("design_id") ?? "", Csc = csc, Json = uo,
                        Functions = uo.StrList("functions"), Files = uo.StrList("files"), KnownDefects = uo.StrList("known_defects"),
                    };
                    csc.Csus.Add(csu); d.CsuById[csu.Id] = csu;
                    Id(csu.DesignId, "design", csu.Id);
                    foreach (var f in csu.Functions)
                    {
                        if (d.FuncOwner.TryGetValue(f, out var other))
                        {
                            // 플랫폼별 구현(같은 이름, 다른 파일)은 두 CSU의 files가 겹치지 않으면 허용한다
                            bool variant = other.Files.Count > 0 && csu.Files.Count > 0 && !other.Files.Intersect(csu.Files).Any();
                            if (!variant && other != csu)
                                ws.LoadFindings.Add(new Finding("V-ID-01", Severity.Error, "design_map.yaml", 0, $"함수 {f}가 두 CSU({other.Id}, {csu.Id})에 귀속됨"));
                        }
                        else d.FuncOwner[f] = csu;
                    }
                }
            }
        }
        var order = j["order"].StrList("csc");
        var all = d.Cscis.SelectMany(c => c.Cscs).ToList();
        d.Cscs = order.Count > 0 ? order.Where(d.CscById.ContainsKey).Select(x => d.CscById[x]).Concat(all.Where(c => !order.Contains(c.Id))).ToList() : all;
        d.Csus = d.Cscs.SelectMany(c => c.Csus).ToList();
        foreach (var (kind, key) in new[] { ("external", "external"), ("internal", "internal"), ("user", "user") })
            foreach (var io in j["interfaces"].Objs(key))
            {
                var ie = new Ieir { Kind = kind, Id = io.Str("ieir") ?? "", Name = io.Str("name") ?? "", Json = io };
                Id(ie.Id, "ieir", ie.Name);
                foreach (var sub in new[] { "ie", "iec", "iep", "ii", "iic", "iip" })
                    if (io.Str(sub) is string sv) { ie.Subs[sub] = sv; Id(sv, sub, ie.Id); }
                foreach (var it in io.Objs("items"))
                {
                    var u = new UItem { U = it.Str("u") ?? "", Name = it.Str("name") ?? "", Csu = it.Str("csu") ?? "", Ieir = ie, Json = it };
                    ie.Items.Add(u); d.UItems.Add(u); Id(u.U, "u", ie.Id);
                }
                d.Ieirs.Add(ie);
            }
        foreach (var r in j["requirements"].Objs("items")) Id(r.Str("id"), "req", "requirements");
        foreach (var t in j.Objs("tests")) Id(t.Str("id"), "test", "tests");
        return d;
    }

    public string[]? ReadSource(string rel)
    {
        if (fileCache.TryGetValue(rel, out var c)) return c;
        string[]? res = null;
        foreach (var root in SourceRoots)
        {
            string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(p)) { res = File.ReadAllLines(p, Encoding.UTF8); break; }
        }
        fileCache[rel] = res;
        return res;
    }

    /// <summary>원고에 쓴 경로(전체 또는 뒷부분)와 맞는 색인 파일들.</summary>
    public List<string> FindFiles(string span)
    {
        string s = span.Replace('\\', '/').TrimStart('.', '/');
        if (Files.ContainsKey(s)) return new() { s };
        return Files.Keys.Where(k => k.EndsWith("/" + s, StringComparison.Ordinal)).ToList();
    }

    public List<Sym> Functions(string name) => SymByName.TryGetValue(name, out var l) ? l.Where(s => s.IsFunction).ToList() : new();
    public bool KnownIdent(string name) => SymByName.ContainsKey(name) || SourceTokens.Contains(name) || AllowIdents.Contains(name) || CBuiltins.Contains(name);

    /// <summary>이 접두어로 시작하는 심볼·소스 토큰이 있는가("ui_", "PWR_ERR_" 같은 이름 규칙 표기).</summary>
    public bool KnownPrefix(string p)
    {
        if (prefixCache.TryGetValue(p, out var hit)) return hit;
        hit = SymByName.Keys.Any(k => k.Length > p.Length && k.StartsWith(p, StringComparison.Ordinal))
           || SourceTokens.Any(k => k.Length > p.Length && k.StartsWith(p, StringComparison.Ordinal))
           || AllowIdents.Any(k => k.Length > p.Length && k.StartsWith(p, StringComparison.Ordinal));
        return prefixCache[p] = hit;
    }
    readonly Dictionary<string, bool> prefixCache = new();

    /// <summary>C 언어 예약어·기본 형식과 자주 인용되는 C 표준 라이브러리·컴파일러 내장 이름(소스에 없어도 알려진 이름으로 본다).</summary>
    public static readonly HashSet<string> CBuiltins = new(StringComparer.Ordinal)
    {
        "void","char","short","int","long","float","double","signed","unsigned","bool","_Bool","size_t","ssize_t","ptrdiff_t",
        "int8_t","int16_t","int32_t","int64_t","uint8_t","uint16_t","uint32_t","uint64_t","intptr_t","uintptr_t",
        "NULL","true","false","const","static","inline","extern","volatile","struct","enum","union","typedef","sizeof",
        "return","if","else","for","while","do","switch","case","break","continue","goto","default","restrict","nullptr","this",
        "_Atomic","_Thread_local","_Alignas","_Noreturn","__atomic","__sync","__builtin","__declspec","__attribute__","__restrict",
        // math.h
        "isfinite","isnan","isinf","nan","NAN","INFINITY","HUGE_VAL","fabs","fabsf","sqrt","sqrtf","cbrt","exp","expf","exp2","expm1",
        "log","logf","log2","log10","log10f","log1p","pow","powf","sin","cos","tan","sinf","cosf","tanf","asin","acos","atan","atan2","atan2f",
        "sinh","cosh","tanh","floor","floorf","ceil","ceilf","fmod","fmodf","round","lround","lrint","trunc","hypot","hypotf","erf","erfc","tgamma","lgamma","fmin","fmax","copysign",
        // string.h, stdlib.h, stdio.h, time.h, signal.h, assert.h
        "memcpy","memset","memmove","memcmp","strlen","strcmp","strncmp","strcpy","strncpy","strcat","strchr","strrchr","strstr","strtok","strdup",
        "malloc","calloc","realloc","free","aligned_alloc","posix_memalign","_aligned_malloc","_aligned_free","qsort","bsearch","abs","labs","llabs",
        "atoi","atof","atol","strtod","strtof","strtol","strtoul","strtoll","strtoull","rand","srand","exit","atexit","abort","getenv","system",
        "printf","fprintf","sprintf","snprintf","vsnprintf","vfprintf","puts","fputs","fgets","fputc","fgetc","fopen","fclose","fread","fwrite","fflush","fseek","ftell","rewind","remove","rename",
        "stdin","stdout","stderr","FILE","EOF","va_list","va_start","va_end","va_arg","time","clock","clock_gettime","nanosleep","usleep","sleep","signal","raise","assert","errno","main",
        // threads (C11, POSIX)
        "thrd_create","thrd_join","mtx_lock","mtx_unlock","cnd_wait","cnd_signal","cnd_broadcast",
        "pthread_create","pthread_join","pthread_mutex_lock","pthread_mutex_unlock","pthread_mutex_init","pthread_mutex_destroy",
        "pthread_cond_wait","pthread_cond_timedwait","pthread_cond_signal","pthread_cond_broadcast","pthread_cond_init","pthread_cond_destroy",
    };

    /// <summary>가장 비슷한 이름(편집 거리) — 재작성 요청에 붙일 제안.</summary>
    public string? Suggest(string name, Func<Sym, bool>? filter = null)
    {
        string? best = null; int bd = int.MaxValue;
        foreach (var kv in SymByName)
        {
            if (filter != null && !kv.Value.Any(filter)) continue;
            if (Math.Abs(kv.Key.Length - name.Length) > 4) continue;
            int dd = Lev(kv.Key, name);
            if (dd < bd) { bd = dd; best = kv.Key; }
        }
        return best != null && bd <= Math.Max(2, name.Length / 4) ? best : null;
    }

    public static int Lev(string a, string b)
    {
        var p = new int[b.Length + 1]; var q = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) p[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            q[0] = i;
            for (int j = 1; j <= b.Length; j++) q[j] = Math.Min(Math.Min(q[j - 1] + 1, p[j] + 1), p[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (p, q) = (q, p);
        }
        return p[b.Length];
    }
}
