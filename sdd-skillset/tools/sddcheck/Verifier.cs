using System.Text.RegularExpressions;

namespace SddCheck;

public sealed class VerifyOptions
{
    public string Work = "";
    public string? ManuscriptDir;
    public string? Unit;          // 단위 모드: LLM 응답(원고 조각) 파일
    public string? Scope;         // 단위 모드: 요청한 절 번호(예: 4.1.4.1). 생략하면 첫 제목 번호
    public bool Semantic;         // 예약(의미 검토는 파이프라인이 LLM으로 수행)
    public List<string> Sources = new();
    public string? Out;
    /// <summary>아직 저장하지 않은 원고 내용(전체 경로 → 글). 고치기 전에 검증 결과가 나빠지는지 볼 때 쓴다(sddmcp manuscript_edit).</summary>
    public Dictionary<string, string>? Overlay;
}

/// <summary>문단·셀·캡션 등 검사 대상 텍스트 한 조각.</summary>
public sealed record TextItem(string Text, Block Block, int Line, string Where, int Row = -1, int Col = -1);

public sealed partial class Verifier
{
    readonly Workspace ws;
    readonly VerifyOptions opt;
    readonly bool unit;
    public readonly List<Doc> Docs = new();
    public readonly List<Block> Blocks = new();
    public readonly List<Finding> F = new();
    public List<Expected>? Outline;
    readonly Dictionary<Block, Expected> expOf = new();
    int[] parentHeading = Array.Empty<int>();
    public readonly List<TextItem> Texts = new();
    public readonly List<(string Loc, string Text)> Tbd = new();
    public readonly List<string> OpenIssues = new();

    public Verifier(Workspace ws, VerifyOptions opt)
    {
        this.ws = ws; this.opt = opt; unit = opt.Unit != null;
    }

    void Add(string id, Severity s, Block b, int line, string msg, string? expected = null, string? suggest = null) =>
        F.Add(new Finding(id, s, b.File, line, msg).With(expected, suggest));
    void Add(string id, Severity s, string file, int line, string msg, string? expected = null, string? suggest = null) =>
        F.Add(new Finding(id, s, file, line, msg).With(expected, suggest));

    public void Run()
    {
        F.AddRange(ws.LoadFindings);
        LoadDocs();
        Index();
        CheckFormat();
        CheckStructure();
        CheckIds();
        CheckCode();
        CheckFacts();
        CheckStyle();
        if (!unit) CheckFigures();
        CheckIssues();
    }

    /// <summary>작업 폴더 없이 형식·문체만(작성 중 빠른 점검).</summary>
    public void RunLint()
    {
        LoadDocs();
        Index();
        CheckFormat();
        CheckStyle();
        CheckIssues();
    }

    void LoadDocs()
    {
        if (unit)
        {
            Docs.Add(Manuscript.ParseFile(opt.Unit!));
        }
        else
        {
            string order = Path.Combine(ws.ManuscriptDir, "order.txt");
            if (!File.Exists(order)) throw new Exception($"원고 순서 파일 없음: {order}");
            int n = 0;
            foreach (var l in File.ReadAllLines(order))
            {
                n++;
                string f = l.Trim();
                if (f.Length == 0 || f.StartsWith("#")) continue;
                string p = Path.Combine(ws.ManuscriptDir, f);
                if (!File.Exists(p)) { Add("V-STR-01", Severity.Error, "order.txt", n, $"원고 파일 없음: {f}"); continue; }
                Docs.Add(opt.Overlay != null && opt.Overlay.TryGetValue(Path.GetFullPath(p), out var ov) ? Manuscript.Parse(ov, p) : Manuscript.ParseFile(p));
            }
        }
        foreach (var d in Docs) { F.AddRange(d.ParseFindings); foreach (var b in d.Blocks) { b.Index = Blocks.Count; Blocks.Add(b); } }
    }

    void Index()
    {
        parentHeading = new int[Blocks.Count];
        int last = -1;
        for (int i = 0; i < Blocks.Count; i++) { parentHeading[i] = last; if (Blocks[i].Kind == BK.Heading) last = i; }
        foreach (var b in Blocks)
        {
            string where = SectionOf(b.Index);
            switch (b.Kind)
            {
                case BK.Heading: Texts.Add(new TextItem(b.Text, b, b.Line, where)); break;
                case BK.Para: case BK.Bullet: case BK.Note: case BK.Equation: Texts.Add(new TextItem(b.Text, b, b.Line, where)); break;
                case BK.Box: for (int k = 0; k < b.Lines.Count; k++) Texts.Add(new TextItem(b.Lines[k], b, b.Line + k, where)); break;
                case BK.Figure: Texts.Add(new TextItem(b.Text, b, b.Line, where)); break;
                case BK.Flow:
                    Texts.Add(new TextItem(b.Text, b, b.Line, where));
                    foreach (var it in b.Items) Texts.Add(new TextItem(it.Box + (it.Note.Length > 0 ? " | " + it.Note : ""), b, it.Line, where));
                    break;
                case BK.Table:
                    if (b.HasCaption) Texts.Add(new TextItem(b.Text, b, b.Line, where));
                    for (int r = 0; r < b.Rows.Count; r++)
                        for (int c = 0; c < b.Rows[r].Count; c++)
                        {
                            var cell = b.Rows[r][c];
                            if (cell.MergeUp || cell.MergeLeft) continue;
                            Texts.Add(new TextItem(cell.Text, b, cell.Line, where, r, c));
                        }
                    break;
            }
        }
    }

    /// <summary>블록이 속한 절(가장 가까운 제목의 번호 또는 제목).</summary>
    public string SectionOf(int i)
    {
        int h = Blocks[i].Kind == BK.Heading ? i : parentHeading[i];
        return h < 0 ? "" : Blocks[h].Number ?? Blocks[h].Title;
    }

    /// <summary>블록을 감싸는 제목들(가까운 것부터).</summary>
    public IEnumerable<Block> Ancestors(int i)
    {
        int h = Blocks[i].Kind == BK.Heading ? i : parentHeading[i];
        int lv = int.MaxValue;
        while (h >= 0)
        {
            var hb = Blocks[h];
            if (hb.Level < lv) { yield return hb; lv = hb.Level; }
            h = parentHeading[h];
        }
    }

    public Csu? CsuOf(int i)
    {
        foreach (var h in Ancestors(i)) if (expOf.TryGetValue(h, out var e) && e.Csu != null) return e.Csu;
        return null;
    }

    /// <summary>제목 블록의 하위 범위(다음 같은·상위 수준 제목 전까지).</summary>
    public IEnumerable<Block> Subtree(Block h)
    {
        for (int i = h.Index + 1; i < Blocks.Count; i++)
        {
            var b = Blocks[i];
            if (b.Kind == BK.Heading && b.Level <= h.Level) yield break;
            yield return b;
        }
    }

    public static IEnumerable<string> CellSegments(string s) => s.Split("<br>");
    public static string Norm(string s) => Regex.Replace(s.Trim(), @"\s+", " ");
}
