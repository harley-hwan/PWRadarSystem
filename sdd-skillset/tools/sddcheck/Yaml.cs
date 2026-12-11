using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace SddCheck;

/// <summary>
/// 이 세트의 YAML 파일(project.yaml, design_map.yaml, confirmed_defects.yaml, waivers.yaml)을 읽는 최소 구현.
/// 지원: 블록 매핑·시퀀스, "- key: v" 형태, 흐름 [..] {..}(여러 줄 가능), 따옴표 문자열, 주석, |·> 블록 문자열.
/// 미지원(만나면 오류): 앵커·별칭(&amp;, *), 태그(!), 여러 문서, 여러 줄 평문 스칼라.
/// </summary>
public static class Yaml
{
    public sealed class YamlException(string file, int line, string msg) : Exception($"{file}:{line}: YAML {msg}");

    record Line(int No, int Indent, string Text);

    public static JsonNode? Load(string path) => Parse(File.ReadAllText(path, Encoding.UTF8), Path.GetFileName(path));

    public static JsonNode? Parse(string text, string file = "<yaml>")
    {
        var lines = new List<Line>();
        var raw = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < raw.Length; i++)
        {
            string l = raw[i];
            if (l.Contains('\t') && l.TrimStart(' ').StartsWith('\t')) throw new YamlException(file, i + 1, "들여쓰기에 탭을 쓸 수 없음");
            string t = StripComment(l).TrimEnd();
            if (t.Trim().Length == 0) { lines.Add(new Line(i + 1, -1, "")); continue; }
            if (t == "---" || t == "...") { if (lines.Any(x => x.Indent >= 0)) throw new YamlException(file, i + 1, "여러 문서는 지원하지 않음"); continue; }
            int ind = t.Length - t.TrimStart(' ').Length;
            lines.Add(new Line(i + 1, ind, t.Substring(ind)));
        }
        var p = new P(lines, file, raw);
        p.SkipBlank();
        if (p.Eof) return null;
        var node = p.Node(p.Cur.Indent);
        p.SkipBlank();
        if (!p.Eof) throw new YamlException(file, p.Cur.No, $"예상하지 못한 들여쓰기: '{p.Cur.Text}'");
        return node;
    }

    static string StripComment(string l)
    {
        bool sq = false, dq = false;
        for (int i = 0; i < l.Length; i++)
        {
            char c = l[i];
            if (c == '\'' && !dq) sq = !sq;
            else if (c == '"' && !sq && (i == 0 || l[i - 1] != '\\')) dq = !dq;
            else if (c == '#' && !sq && !dq && (i == 0 || l[i - 1] == ' ')) return l.Substring(0, i);
        }
        return l;
    }

    sealed class P(List<Line> lines, string file, string[] raw)
    {
        int pos;
        public bool Eof => pos >= lines.Count;
        public Line Cur => lines[pos];
        public void SkipBlank() { while (pos < lines.Count && lines[pos].Indent < 0) pos++; }
        YamlException Err(string m) => new(file, Eof ? lines.Count : Cur.No, m);

        public JsonNode? Node(int indent)
        {
            SkipBlank();
            if (Eof) return null;
            var l = Cur;
            if (IsSeqItem(l.Text)) return Seq(l.Indent);
            if (FindKeyColon(l.Text) >= 0) return Map(l.Indent);
            // 단독 스칼라 또는 흐름
            pos++;
            if (l.Text.StartsWith('[') || l.Text.StartsWith('{')) return FlowFrom(l);
            return Scalar(l.Text, l.No);
        }

        static bool IsSeqItem(string t) => t == "-" || t.StartsWith("- ");

        JsonArray Seq(int indent)
        {
            var arr = new JsonArray();
            while (true)
            {
                SkipBlank();
                if (Eof || Cur.Indent != indent || !IsSeqItem(Cur.Text)) break;
                var l = Cur;
                string rest = l.Text.Length > 1 ? l.Text.Substring(2).TrimStart() : "";
                int restIndent = l.Indent + (l.Text.Length - l.Text.Substring(1).TrimStart().Length);
                if (rest.Length == 0)
                {
                    pos++; SkipBlank();
                    arr.Add(!Eof && Cur.Indent > indent ? Node(Cur.Indent) : null);
                }
                else if (!rest.StartsWith('[') && !rest.StartsWith('{') && !rest.StartsWith('"') && !rest.StartsWith('\'') && FindKeyColon(rest) >= 0)
                {
                    lines[pos] = new Line(l.No, restIndent, rest);   // "- key: v" → 들여쓴 매핑으로 다시 읽음
                    arr.Add(Map(restIndent));
                }
                else if (IsSeqItem(rest))
                {
                    lines[pos] = new Line(l.No, restIndent, rest);
                    arr.Add(Seq(restIndent));
                }
                else { pos++; arr.Add(Value(rest, l, indent)); }
            }
            return arr;
        }

        JsonObject Map(int indent)
        {
            var obj = new JsonObject();
            while (true)
            {
                SkipBlank();
                if (Eof || Cur.Indent != indent || IsSeqItem(Cur.Text)) break;
                var l = Cur;
                int c = FindKeyColon(l.Text);
                if (c < 0) throw Err($"매핑 키가 필요함: '{l.Text}'");
                string key = Unquote(l.Text.Substring(0, c).Trim(), l.No);
                string rest = l.Text.Substring(c + 1).Trim();
                if (obj.ContainsKey(key)) throw Err($"중복 키 '{key}'");
                pos++;
                if (rest.Length == 0)
                {
                    SkipBlank();
                    if (!Eof && Cur.Indent > indent) obj[key] = Node(Cur.Indent);
                    else if (!Eof && Cur.Indent == indent && IsSeqItem(Cur.Text)) obj[key] = Seq(indent);
                    else obj[key] = null;
                }
                else obj[key] = Value(rest, l, indent);
            }
            return obj;
        }

        JsonNode? Value(string rest, Line l, int parentIndent)
        {
            if (rest.StartsWith('&') || rest.StartsWith('*') || rest.StartsWith('!')) throw new YamlException(file, l.No, "앵커·별칭·태그는 지원하지 않음");
            if (rest.StartsWith('|') || rest.StartsWith('>'))
            {
                bool fold = rest[0] == '>';
                bool keep = rest.Contains('+'), strip = rest.Contains('-');
                var sb = new List<string>();
                int bi = -1;
                // 블록 문자열은 주석 제거 전 원문으로 읽는다
                while (pos < lines.Count)
                {
                    var x = lines[pos];
                    string orig = raw[x.No - 1];
                    int oi = orig.Length - orig.TrimStart(' ').Length;
                    if (orig.Trim().Length == 0) { sb.Add(""); pos++; continue; }
                    if (oi <= parentIndent) break;
                    if (bi < 0) bi = oi;
                    if (oi < bi) break;
                    sb.Add(orig.Substring(bi).TrimEnd());
                    pos++;
                }
                while (!keep && sb.Count > 0 && sb[^1].Length == 0) sb.RemoveAt(sb.Count - 1);
                string s = fold ? string.Join(" ", sb).Replace("  ", "\n") : string.Join("\n", sb);
                if (!strip) s += "\n";
                return JsonValue.Create(s);
            }
            if (rest.StartsWith('[') || rest.StartsWith('{')) return FlowFrom(new Line(l.No, l.Indent, rest), true);
            SkipBlank();
            if (!Eof && Cur.Indent > parentIndent && !IsSeqItem(Cur.Text) && FindKeyColon(Cur.Text) < 0 && rest[0] != '"' && rest[0] != '\'')
                throw Err("여러 줄 평문 스칼라는 지원하지 않음(따옴표 또는 | 사용)");
            return Scalar(rest, l.No);
        }

        JsonNode? FlowFrom(Line first, bool alreadyConsumed = false)
        {
            // 괄호가 닫힐 때까지 다음 줄을 붙인다
            var sb = new StringBuilder(first.Text);
            int depth = Depth(first.Text);
            while (depth > 0)
            {
                if (pos >= lines.Count) throw new YamlException(file, first.No, "흐름 컬렉션이 닫히지 않음");
                var x = lines[pos++];
                if (x.Indent < 0) continue;
                sb.Append(' ').Append(x.Text);
                depth = Depth(sb.ToString());
            }
            string s = sb.ToString();
            int i = 0;
            var n = Flow(s, ref i, first.No);
            while (i < s.Length && s[i] == ' ') i++;
            if (i < s.Length) throw new YamlException(file, first.No, $"흐름 컬렉션 뒤에 남은 글자: '{s.Substring(i)}'");
            return n;
        }

        static int Depth(string s)
        {
            int d = 0; bool sq = false, dq = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\'' && !dq) sq = !sq;
                else if (c == '"' && !sq && (i == 0 || s[i - 1] != '\\')) dq = !dq;
                else if (!sq && !dq && (c == '[' || c == '{')) d++;
                else if (!sq && !dq && (c == ']' || c == '}')) d--;
            }
            return d;
        }

        JsonNode? Flow(string s, ref int i, int no)
        {
            while (i < s.Length && s[i] == ' ') i++;
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '[')
            {
                i++; var arr = new JsonArray();
                while (true)
                {
                    while (i < s.Length && s[i] == ' ') i++;
                    if (i >= s.Length) throw new YamlException(file, no, "']' 없음");
                    if (s[i] == ']') { i++; break; }
                    arr.Add(Flow(s, ref i, no));
                    while (i < s.Length && s[i] == ' ') i++;
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; break; }
                    throw new YamlException(file, no, $"흐름 시퀀스 구문 오류 근처: '{Tail(s, i)}'");
                }
                return arr;
            }
            if (c == '{')
            {
                i++; var obj = new JsonObject();
                while (true)
                {
                    while (i < s.Length && s[i] == ' ') i++;
                    if (i >= s.Length) throw new YamlException(file, no, "'}' 없음");
                    if (s[i] == '}') { i++; break; }
                    string key;
                    if (s[i] == '"' || s[i] == '\'') key = ReadQuoted(s, ref i, no);
                    else
                    {
                        int st = i;
                        while (i < s.Length && s[i] != ':' && s[i] != ',' && s[i] != '}') i++;
                        key = s.Substring(st, i - st).Trim();
                    }
                    while (i < s.Length && s[i] == ' ') i++;
                    JsonNode? val = null;
                    if (i < s.Length && s[i] == ':') { i++; val = Flow(s, ref i, no); }
                    obj[key] = val;
                    while (i < s.Length && s[i] == ' ') i++;
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; break; }
                    throw new YamlException(file, no, $"흐름 매핑 구문 오류 근처: '{Tail(s, i)}'");
                }
                return obj;
            }
            if (c == '"' || c == '\'') return JsonValue.Create(ReadQuoted(s, ref i, no));
            int b = i, depth = 0;
            while (i < s.Length)
            {
                char x = s[i];
                if (depth == 0 && (x == ',' || x == ']' || x == '}')) break;
                if (x == '(') depth++; else if (x == ')') depth--;
                i++;
            }
            return Scalar(s.Substring(b, i - b).Trim(), no);
        }

        static string Tail(string s, int i) => s.Substring(i, Math.Min(20, s.Length - i));

        string ReadQuoted(string s, ref int i, int no)
        {
            char q = s[i++];
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (q == '\'' && c == '\'')
                {
                    if (i < s.Length && s[i] == '\'') { sb.Append('\''); i++; continue; }
                    return sb.ToString();
                }
                if (q == '"' && c == '"') return sb.ToString();
                if (q == '"' && c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    sb.Append(e switch { 'n' => '\n', 't' => '\t', '"' => '"', '\\' => '\\', '/' => '/', '0' => '\0', _ => e });
                    continue;
                }
                sb.Append(c);
            }
            throw new YamlException(file, no, "따옴표가 닫히지 않음");
        }

        string Unquote(string k, int no)
        {
            if (k.Length >= 2 && (k[0] == '"' || k[0] == '\'')) { int i = 0; return ReadQuoted(k, ref i, no); }
            return k;
        }

        JsonNode? Scalar(string t, int no)
        {
            t = t.Trim();
            if (t.Length == 0 || t == "~" || t == "null" || t == "Null" || t == "NULL") return null;
            if (t[0] == '"' || t[0] == '\'')
            {
                int i = 0; string v = ReadQuoted(t, ref i, no);
                if (t.Substring(i).Trim().Length > 0) throw new YamlException(file, no, $"따옴표 문자열 뒤에 남은 글자: '{t}'");
                return JsonValue.Create(v);
            }
            if (t[0] == '&' || t[0] == '*' || t[0] == '!') throw new YamlException(file, no, "앵커·별칭·태그는 지원하지 않음");
            if (t == "true" || t == "True") return JsonValue.Create(true);
            if (t == "false" || t == "False") return JsonValue.Create(false);
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^[-+]?\d+$") && long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out long iv)) return JsonValue.Create(iv);
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^[-+]?(\d+\.\d*|\.\d+|\d+)([eE][-+]?\d+)?$") && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv)) return JsonValue.Create(dv);
            return JsonValue.Create(t);
        }
    }

    /// <summary>"key: value"의 콜론 위치. 따옴표·괄호 안과 "http://" 같은 콜론 뒤 공백 없는 경우는 제외.</summary>
    static int FindKeyColon(string t)
    {
        bool sq = false, dq = false; int depth = 0;
        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (c == '\'' && !dq) sq = !sq;
            else if (c == '"' && !sq) dq = !dq;
            else if (sq || dq) continue;
            else if (c == '[' || c == '{') depth++;
            else if (c == ']' || c == '}') depth--;
            else if (c == ':' && depth == 0 && (i + 1 == t.Length || t[i + 1] == ' '))
                return i == 0 ? -1 : i;
        }
        return -1;
    }
}
