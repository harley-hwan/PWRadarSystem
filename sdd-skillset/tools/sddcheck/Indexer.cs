using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SddCheck;

/// <summary>
/// C/C++·Python 간이 색인기(ctags·libclang이 없을 때의 대체). files.jsonl, symbols.jsonl, calls.jsonl을 만든다.
/// 함수형 매크로 안의 호출(예: PWR_ALLOC_ARRAY → pwr_aligned_calloc)은 via 표시와 함께 호출 관계로 넣는다.
/// 한계: 매크로로 생성되는 함수, 함수 포인터·콜백 호출, C++ 클래스 멤버 함수, 조건부 컴파일의 양쪽 정의 구분은 다루지 않는다.
/// </summary>
public static class Indexer
{
    static readonly HashSet<string> CExt = new(StringComparer.OrdinalIgnoreCase) { ".c", ".h", ".cc", ".cpp", ".cxx", ".hpp", ".hh", ".hxx", ".inl" };
    static readonly Dictionary<string, string> Lang = new(StringComparer.OrdinalIgnoreCase)
    {
        [".c"] = "c", [".h"] = "c", [".cc"] = "cpp", [".cpp"] = "cpp", [".cxx"] = "cpp", [".hpp"] = "cpp", [".hh"] = "cpp", [".hxx"] = "cpp", [".inl"] = "cpp",
        [".cs"] = "csharp", [".py"] = "python", [".java"] = "java", [".rs"] = "rust", [".go"] = "go", [".cmake"] = "cmake", [".txt"] = "text",
        [".md"] = "markdown", [".json"] = "json", [".yaml"] = "yaml", [".yml"] = "yaml", [".toml"] = "toml", [".ini"] = "ini",
        [".sh"] = "shell", [".ps1"] = "powershell", [".bat"] = "batch", [".in"] = "text",
    };
    static readonly string[] DefaultExclude = { ".git", ".vs", ".vscode", ".idea", "build", "out", "bin", "obj", "node_modules", "_build", "cmake-build-debug", "cmake-build-release" };
    static readonly HashSet<string> Keywords = new() { "if", "for", "while", "switch", "return", "sizeof", "do", "else", "case", "_Alignof", "alignof", "defined", "_Static_assert", "static_assert", "__declspec", "__attribute__", "typeof", "_Generic" };

    sealed class Fn { public string Name = "", Path = "", Ret = "", Sig = "", Lang = "c"; public int Line, End, BodyStart, BodyEnd; public bool Static, Inline; }

    public static int Run(List<string> roots, string outDir, List<string> excludes)
    {
        Directory.CreateDirectory(outDir);
        var files = new List<(string root, string rel, string full)>();
        foreach (var r in roots)
        {
            string root = Path.GetFullPath(r);
            foreach (var f in Walk(root, root, excludes)) files.Add((root, Path.GetRelativePath(root, f).Replace('\\', '/'), f));
        }
        files = files.OrderBy(f => f.rel, StringComparer.Ordinal).ToList();
        var opts = Report.Json;
        var fl = new StringBuilder(); var sl = new StringBuilder(); var cl = new StringBuilder();
        var fns = new List<Fn>(); var texts = new Dictionary<string, (string masked, int[] lineStart)>();
        var macroBodies = new Dictionary<string, string>();   // 함수형 매크로 이름 → 본문(호출 관계 전개용)
        int nsym = 0;
        foreach (var (root, rel, full) in files)
        {
            byte[] bytes = File.ReadAllBytes(full);
            string text = Encoding.UTF8.GetString(bytes);
            int lines = text.Length == 0 ? 0 : text.Count(c => c == '\n') + (text.EndsWith('\n') ? 0 : 1);
            string ext = Path.GetExtension(rel);
            string role = Role(rel, text);
            var fo = new JsonObject { ["path"] = rel, ["lang"] = Lang.GetValueOrDefault(ext, "other"), ["role"] = role, ["lines"] = lines, ["sha256"] = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() };
            if (roots.Count > 1) fo["root"] = root;
            fl.AppendLine(fo.ToJsonString());
            if (ext.Equals(".py", StringComparison.OrdinalIgnoreCase))
            {
                string pm = MaskPy(text);
                var pls = LineStarts(text);
                texts[rel] = (pm, pls);
                foreach (var f in PyFunctions(pm, rel, pls))
                {
                    fns.Add(f);
                    sl.AppendLine(new JsonObject
                    {
                        ["id"] = "fn:" + f.Name, ["name"] = f.Name, ["kind"] = "function", ["path"] = rel, ["line"] = f.Line, ["end"] = f.End,
                        ["signature"] = f.Sig, ["return"] = f.Ret, ["static"] = false, ["exported"] = !f.Name.StartsWith('_'), ["lang"] = "python",
                    }.ToJsonString()); nsym++;
                }
                continue;
            }
            if (!CExt.Contains(ext)) continue;
            string masked = Mask(text, out var macros);
            var ls = LineStarts(text);
            texts[rel] = (masked, ls);
            int LineOf(int pos) { int i = Array.BinarySearch(ls, pos); return i >= 0 ? i + 1 : ~i; }
            foreach (var (name, isFn, pos, value, mbody) in macros)
            {
                if (isFn) macroBodies.TryAdd(name, mbody);
                sl.AppendLine(new JsonObject { ["id"] = "macro:" + name, ["name"] = name, ["kind"] = isFn ? "macro_function" : "macro", ["path"] = rel, ["line"] = LineOf(pos), ["value"] = value }.ToJsonString()); nsym++;
            }
            foreach (var f in Functions(masked, rel))
            {
                f.Line = LineOf(f.Line); f.End = LineOf(f.End);
                fns.Add(f);
                sl.AppendLine(new JsonObject
                {
                    ["id"] = "fn:" + f.Name, ["name"] = f.Name, ["kind"] = f.Inline ? "inline_function" : "function", ["path"] = rel, ["line"] = f.Line, ["end"] = f.End,
                    ["signature"] = f.Sig, ["return"] = f.Ret, ["static"] = f.Static, ["exported"] = !f.Static,
                }.ToJsonString()); nsym++;
            }
            foreach (var s in Types(masked))
            {
                var o = new JsonObject { ["id"] = $"{s.kind}:{(s.parent.Length > 0 ? s.parent + "." : "")}{s.name}", ["name"] = s.name, ["kind"] = s.kind, ["path"] = rel, ["line"] = LineOf(s.pos) };
                if (s.parent.Length > 0) o["parent"] = s.parent;
                sl.AppendLine(o.ToJsonString()); nsym++;
            }
        }
        // 호출 관계: 함수 본문 안의 "이름(" 중 색인된 함수(같은 언어만). 함수형 매크로는 본문을 한 단계 펼친다.
        var byName = fns.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.ToList());
        int ncall = 0;
        var callRx = new Regex(@"(?<![\w.>])([A-Za-z_]\w*)\s*\(");
        foreach (var f in fns)
        {
            var (masked, ls) = texts[f.Path];
            string body = masked.Substring(f.BodyStart, f.BodyEnd - f.BodyStart);
            var seen = new HashSet<string>();
            void Emit(string callee, int pos, string? via)
            {
                if (!byName.TryGetValue(callee, out var all)) return;
                var cands = all.Where(c => c.Lang == f.Lang && (f.Lang != "python" || c.Path == f.Path)).ToList();
                if (cands.Count == 0 || !seen.Add(callee)) return;
                var target = cands.FirstOrDefault(c => c.Path == f.Path) ?? cands.FirstOrDefault(c => !c.Static) ?? cands[0];
                int i = Array.BinarySearch(ls, pos); int line = i >= 0 ? i + 1 : ~i;
                var o = new JsonObject { ["caller"] = "fn:" + f.Name, ["callee"] = "fn:" + target.Name, ["path"] = f.Path, ["line"] = line, ["indirect"] = false, ["heuristic"] = via != null || target.Path != f.Path && cands.Count > 1 };
                if (via != null) o["via"] = via;
                cl.AppendLine(o.ToJsonString());
                ncall++;
            }
            foreach (Match m in callRx.Matches(body))
            {
                string callee = m.Groups[1].Value;
                if (Keywords.Contains(callee)) continue;
                int pos = f.BodyStart + m.Index;
                if (byName.ContainsKey(callee)) { Emit(callee, pos, null); continue; }
                if (f.Lang != "python" && macroBodies.TryGetValue(callee, out var mb))
                    foreach (Match mm in callRx.Matches(mb))
                        if (!Keywords.Contains(mm.Groups[1].Value)) Emit(mm.Groups[1].Value, pos, callee);
            }
        }
        File.WriteAllText(Path.Combine(outDir, "files.jsonl"), fl.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "symbols.jsonl"), sl.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "calls.jsonl"), cl.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"files {files.Count}, symbols {nsym} (functions {fns.Count}), calls {ncall} → {outDir}");
        return 0;
    }

    static IEnumerable<string> Walk(string root, string dir, List<string> excludes)
    {
        foreach (var f in Directory.EnumerateFiles(dir).OrderBy(x => x, StringComparer.Ordinal))
        {
            string rel = Path.GetRelativePath(root, f).Replace('\\', '/');
            if (Lang.ContainsKey(Path.GetExtension(f)) && !excludes.Any(x => Glob(rel, x))) yield return f;
        }
        foreach (var d in Directory.EnumerateDirectories(dir).OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(d);
            string rel = Path.GetRelativePath(root, d).Replace('\\', '/');
            if (DefaultExclude.Contains(name, StringComparer.OrdinalIgnoreCase) || name.StartsWith("build", StringComparison.OrdinalIgnoreCase) || excludes.Any(x => Glob(rel, x) || Glob(rel + "/", x))) continue;
            foreach (var f in Walk(root, d, excludes)) yield return f;
        }
    }

    /// <summary>간단한 glob: **는 임의 경로, *는 '/' 없는 임의 문자열.</summary>
    static bool Glob(string path, string pat)
    {
        string rx = "^" + Regex.Escape(pat.Replace('\\', '/')).Replace(@"\*\*/", "(.*/)?").Replace(@"\*\*", ".*").Replace(@"\*", "[^/]*").Replace(@"\?", ".") + "$";
        return Regex.IsMatch(path, rx, RegexOptions.IgnoreCase);
    }

    static string Role(string rel, string text)
    {
        string name = Path.GetFileName(rel).ToLowerInvariant(), ext = Path.GetExtension(rel).ToLowerInvariant();
        string head = text.Length > 400 ? text.Substring(0, 400) : text;
        if (Regex.IsMatch(head, @"(?i)\b(auto-?generated|generated by|do not edit)\b")) return "generated";
        if (name == "cmakelists.txt" || ext == ".cmake" || name == "makefile" || ext == ".in") return "build";
        if (ext is ".md" || rel.StartsWith("docs/", StringComparison.OrdinalIgnoreCase)) return "doc";
        if (Regex.IsMatch(rel, @"(?i)(^|/)(tests?|unittests?)/")) return "test";
        if (ext is ".h" or ".hpp" or ".hh" or ".hxx") return "header";
        if (ext is ".py" or ".sh" or ".ps1" or ".bat" && Regex.IsMatch(rel, @"(?i)(^|/)(tools?|scripts?)/")) return "tool";
        return CExt.Contains(ext) || ext is ".cs" or ".py" or ".java" or ".rs" or ".go" ? "src" : "other";
    }

    static int[] LineStarts(string s)
    {
        var l = new List<int> { 0 };
        for (int i = 0; i < s.Length; i++) if (s[i] == '\n') l.Add(i + 1);
        return l.ToArray();
    }

    /// <summary>주석·문자열·문자 상수·전처리 줄을 공백으로 바꾼다(줄바꿈과 위치 유지). #define은 따로 모은다.</summary>
    static string Mask(string s, out List<(string name, bool fn, int pos, string value, string full)> macros)
    {
        macros = new();
        var sb = new StringBuilder(s);
        int i = 0;
        bool lineStart = true;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '\n') { lineStart = true; i++; continue; }
            if (lineStart && (c == ' ' || c == '\t')) { i++; continue; }
            if (lineStart && c == '#')
            {
                int st = i;
                while (i < s.Length && !(s[i] == '\n' && s[i - 1] != '\\' && !(s[i - 1] == '\r' && i >= 2 && s[i - 2] == '\\'))) i++;
                string dir = s.Substring(st, i - st);
                // 함수형 매크로는 이름 바로 뒤 '('(공백 없음) — 인자 목록을 떼고 본문만 값으로 둔다
                var m = Regex.Match(dir, @"^#\s*define\s+([A-Za-z_]\w*)(?:(\()[^)]*\))?\s*(.*)", RegexOptions.Singleline);
                if (m.Success)
                {
                    string v = Regex.Replace(Regex.Replace(m.Groups[3].Value, @"/\*.*?\*/|//.*", "", RegexOptions.Singleline), @"\s*\\\r?\n\s*", " ").Trim();
                    macros.Add((m.Groups[1].Value, m.Groups[2].Success, st, v.Length > 120 ? v.Substring(0, 120) : v, v));
                }
                for (int k = st; k < i; k++) if (sb[k] != '\n' && sb[k] != '\r') sb[k] = ' ';
                continue;
            }
            lineStart = false;
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') sb[i++] = ' '; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                sb[i] = ' '; sb[i + 1] = ' '; i += 2;
                while (i < s.Length && !(s[i] == '*' && i + 1 < s.Length && s[i + 1] == '/')) { if (s[i] != '\n') sb[i] = ' '; i++; }
                if (i < s.Length) { sb[i] = ' '; sb[i + 1] = ' '; i += 2; }
                continue;
            }
            if (c == '"' || c == '\'')
            {
                char q = c; sb[i++] = ' ';
                while (i < s.Length && s[i] != q && s[i] != '\n') { if (s[i] == '\\' && i + 1 < s.Length) { sb[i++] = ' '; } if (s[i] != '\n') sb[i] = ' '; i++; }
                if (i < s.Length && s[i] == q) sb[i++] = ' ';
                continue;
            }
            i++;
        }
        return sb.ToString();
    }

    /// <summary>Python: 주석(#)과 문자열(따옴표 1·3개, r/b/f 접두 포함)을 공백으로 바꾼다(줄바꿈 유지).</summary>
    static string MaskPy(string s)
    {
        var sb = new StringBuilder(s);
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '#') { while (i < s.Length && s[i] != '\n') sb[i++] = ' '; continue; }
            if (c == '"' || c == '\'')
            {
                bool triple = i + 2 < s.Length && s[i + 1] == c && s[i + 2] == c;
                int st = i; i += triple ? 3 : 1;
                while (i < s.Length)
                {
                    if (s[i] == '\\') { i += 2; continue; }
                    if (!triple && s[i] == '\n') break;
                    if (s[i] == c && (!triple || i + 2 < s.Length && s[i + 1] == c && s[i + 2] == c)) { i += triple ? 3 : 1; break; }
                    i++;
                }
                for (int k = st; k < Math.Min(i, s.Length); k++) if (sb[k] != '\n' && sb[k] != '\r') sb[k] = ' ';
                continue;
            }
            i++;
        }
        return sb.ToString();
    }

    static readonly Regex PyDef = new(@"^(?<ind>[ \t]*)(?:async\s+)?def\s+(?<name>[A-Za-z_]\w*)\s*\((?<args>[^)]*)\)\s*(?:->\s*(?<ret>[^:\n]+?))?\s*:", RegexOptions.Multiline);

    static int IndentOf(string line) { int n = 0; foreach (char ch in line) { if (ch == ' ') n++; else if (ch == '\t') n += 4; else break; } return n; }

    /// <summary>Python def(최상위·메서드). 끝은 들여쓰기가 def 이하인 다음 비어 있지 않은 줄의 앞.</summary>
    static IEnumerable<Fn> PyFunctions(string m, string path, int[] ls)
    {
        int LineOf(int pos) { int i = Array.BinarySearch(ls, pos); return i >= 0 ? i + 1 : ~i; }
        foreach (Match d in PyDef.Matches(m))
        {
            int ind = IndentOf(d.Groups["ind"].Value);
            int bodyStart = d.Index + d.Length, end = m.Length;
            int lastLine = LineOf(bodyStart);   // 본문의 마지막 비어 있지 않은 줄(주석·문자열은 이미 공백)
            for (int li = LineOf(bodyStart); li < ls.Length; li++)
            {
                int s = ls[li], e = li + 1 < ls.Length ? ls[li + 1] : m.Length;
                string line = m.Substring(s, e - s);
                if (line.Trim().Length == 0) continue;
                if (IndentOf(line) <= ind) { end = s; break; }
                lastLine = li + 1;
            }
            string name = d.Groups["name"].Value, args = Regex.Replace(d.Groups["args"].Value, @"\s+", " ").Trim();
            yield return new Fn
            {
                Name = name, Path = path, Lang = "python", Ret = d.Groups["ret"].Success ? d.Groups["ret"].Value.Trim() : "",
                Sig = $"def {name}({args})", Line = LineOf(d.Index + d.Groups["ind"].Length), End = lastLine,
                BodyStart = bodyStart, BodyEnd = Math.Max(bodyStart, end),
            };
        }
    }

    static IEnumerable<Fn> Functions(string m, string path)
    {
        int depth = 0;
        var transparent = new Stack<bool>();
        int stmtStart = 0;
        for (int i = 0; i < m.Length; i++)
        {
            char c = m[i];
            if (c == '{')
            {
                bool trans = depth == 0 && Regex.IsMatch(m.Substring(stmtStart, i - stmtStart), @"\bextern\s*$");
                if (depth == 0 && !trans)
                {
                    var fn = TryFunction(m, stmtStart, i, path);
                    int end = Match(m, i);
                    if (fn != null) { fn.BodyStart = i; fn.BodyEnd = end; fn.End = end; yield return fn; }
                    i = end; stmtStart = end + 1;
                    continue;
                }
                transparent.Push(trans); if (!trans) depth++;
            }
            else if (c == '}')
            {
                bool trans = transparent.Count > 0 && transparent.Pop();
                if (!trans) depth = Math.Max(0, depth - 1);
                if (depth == 0) stmtStart = i + 1;
            }
            else if (c == ';' && depth == 0) stmtStart = i + 1;
        }
    }

    static int Match(string m, int open)
    {
        int d = 0;
        for (int i = open; i < m.Length; i++)
        {
            if (m[i] == '{') d++;
            else if (m[i] == '}' && --d == 0) return i;
        }
        return m.Length - 1;
    }

    static readonly Regex Decl = new(@"^(?<pre>[\w\s\*&:<>,]*?)\b(?<name>[A-Za-z_]\w*)\s*\((?<args>[^()]*(?:\([^()]*\)[^()]*)*)\)\s*(?:const\s*)?$", RegexOptions.Singleline);

    static Fn? TryFunction(string m, int st, int brace, string path)
    {
        string decl = m.Substring(st, brace - st).Trim();
        if (decl.Length == 0 || decl.Contains('=')) return null;
        // PWR_EXPORT(PWR_Status) name(...) 처럼 반환형을 감싼 내보내기 매크로를 푼다
        decl = Regex.Replace(decl, @"^((?:\s*[A-Za-z_]\w*\s+)*?)\b([A-Z][A-Z0-9_]{2,})\s*\(([^()]*)\)\s+(?=[A-Za-z_])", "$1$3 ");
        var d = Decl.Match(decl);
        if (!d.Success) return null;
        string name = d.Groups["name"].Value, pre = Regex.Replace(d.Groups["pre"].Value, @"\s+", " ").Trim();
        if (Keywords.Contains(name) || pre.Length == 0 || Regex.IsMatch(pre, @"\b(struct|union|enum|typedef)\s*$")) return null;
        bool isStatic = Regex.IsMatch(pre, @"\bstatic\b"), isInline = Regex.IsMatch(pre, @"\b(inline|__inline|__forceinline)\b");
        string ret = Regex.Replace(pre, @"\b(static|inline|extern|__inline|__forceinline|WINAPI|CALLBACK|APIENTRY|__cdecl|__stdcall|[A-Z][A-Z0-9]*_(API|CALL|EXPORT|IMPORT|INLINE))\b", " ");
        ret = Regex.Replace(Regex.Replace(ret, @"\s+", " ").Trim(), @"\s*\*", "*");
        string args = Regex.Replace(d.Groups["args"].Value, @"\s+", " ").Trim();
        return new Fn { Name = name, Path = path, Ret = ret.Length == 0 ? "int" : ret, Sig = $"{ret} {name}({args})".Trim(), Static = isStatic, Inline = isInline, Line = st + (m.Substring(st, brace - st).Length - m.Substring(st, brace - st).TrimStart().Length) };
    }

    static IEnumerable<(string kind, string name, string parent, int pos)> Types(string m)
    {
        foreach (Match t in Regex.Matches(m, @"\b(struct|union|enum)\s+([A-Za-z_]\w*)?\s*\{"))
        {
            int open = t.Index + t.Length - 1, close = Match(m, open);
            string tag = t.Groups[2].Value;
            // typedef 이름: 닫는 괄호 뒤 첫 식별자
            var after = Regex.Match(m.Substring(close + 1, Math.Min(200, m.Length - close - 1)), @"^\s*\**\s*([A-Za-z_]\w*)\s*[;,\[]");
            bool isTypedef = Regex.IsMatch(m.Substring(Math.Max(0, t.Index - 40), Math.Min(40, t.Index)), @"\btypedef\s*$");
            string name = tag.Length > 0 ? tag : (isTypedef && after.Success ? after.Groups[1].Value : "");
            string kind = t.Groups[1].Value;
            if (name.Length > 0) yield return (kind, name, "", t.Index);
            if (isTypedef && after.Success && after.Groups[1].Value != tag) yield return ("typedef", after.Groups[1].Value, "", close);
            string body = m.Substring(open + 1, close - open - 1);
            string parent = name.Length > 0 ? name : "(anonymous)";
            if (kind == "enum")
            {
                foreach (Match e in Regex.Matches(body, @"(?:^|,)\s*([A-Za-z_]\w*)"))
                    yield return ("enumerator", e.Groups[1].Value, parent, open + 1 + e.Groups[1].Index);
                continue;
            }
            // 필드: 중첩 괄호를 지운 뒤 ';' 단위
            string flat = FlattenNested(body);
            int off = 0;
            foreach (var stmt in flat.Split(';'))
            {
                var fp = Regex.Match(stmt, @"\(\s*\*\s*([A-Za-z_]\w*)\s*\)");
                if (fp.Success) yield return ("field", fp.Groups[1].Value, parent, open + 1 + off + fp.Groups[1].Index);
                else
                    foreach (var part in stmt.Split(','))
                    {
                        var f = Regex.Match(part, @"([A-Za-z_]\w*)\s*(\[[^\]]*\]\s*)*(:\s*\d+\s*)?$");
                        if (f.Success && Regex.IsMatch(stmt, @"[A-Za-z_]\w*[\s\*]+[A-Za-z_]") && !Keywords.Contains(f.Groups[1].Value))
                            yield return ("field", f.Groups[1].Value, parent, open + 1 + off + stmt.IndexOf(part) + f.Groups[1].Index);
                    }
                off += stmt.Length + 1;
            }
        }
        foreach (Match t in Regex.Matches(m, @"\btypedef\s+(?!struct\s*\w*\s*\{|union\s*\w*\s*\{|enum\s*\w*\s*\{)[^;{}]*?(?:\([^()]*?\*\s*([A-Za-z_]\w*)\s*\)\s*\([^;]*\)|([A-Za-z_]\w*)\s*(?:\[[^\]]*\])?)\s*;"))
        {
            var g = t.Groups[1].Success ? t.Groups[1] : t.Groups[2];
            yield return ("typedef", g.Value, "", g.Index);
        }
    }

    static string FlattenNested(string body)
    {
        var sb = new StringBuilder(body);
        int d = 0;
        for (int i = 0; i < body.Length; i++)
        {
            if (body[i] == '{') { d++; sb[i] = ' '; continue; }
            if (body[i] == '}') { d--; sb[i] = ' '; continue; }
            if (d > 0 && body[i] != '\n') sb[i] = body[i] == ';' ? ' ' : body[i];
        }
        return sb.ToString();
    }
}
