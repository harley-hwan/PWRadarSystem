namespace SddGen;

/// <summary>원고 블록을 문서 형식 하나로 쓰는 쪽. DOCX(DocWriter)와 HWPX(HwpxWriter)가 같은 순서로 불린다.</summary>
interface ISddWriter
{
    string Kind { get; }
    string OutPath { get; }
    void Front(DocInfo info, List<(string Style, string Text)> toc, List<(string Style, string Text)> tables, List<(string Style, string Text)> figs);
    void Heading(int level, string text, bool firstH1);
    void Body(string text);
    void Bullet(int level, string text);
    void Note(string text);
    void Equation(string text);
    void Code(List<string> lines);
    void Box(List<string> lines);
    void PageBreak();
    void Caption(string kind, int num, string text, bool table);
    void Table(Block b);
    void Image(string png, double widthMm, bool keepNext = true);
    void Save();
}

/// <summary>기존 DOCX 조립기(DocWriter + Front)를 ISddWriter로 감싼다.</summary>
sealed class DocxOut : ISddWriter
{
    readonly DocWriter w;
    public string Kind => "DOCX";
    public string OutPath { get; }

    public DocxOut(string path, Dictionary<string, string> refs, DocInfo info)
    {
        OutPath = path;
        w = new DocWriter(path) { Refs = refs, DocNo = info.DocNo, System = info.System, Version = "Ver " + info.Version, Title = info.Title, Org = info.Org };
    }

    public void Front(DocInfo info, List<(string, string)> toc, List<(string, string)> tables, List<(string, string)> figs) => global::Front.Write(w, info, toc, tables, figs);
    public void Heading(int level, string text, bool firstH1) => w.Heading(level, text, firstH1);
    public void Body(string text) => w.P("Body", text);
    public void Bullet(int level, string text) => w.Bullet(level, text);
    public void Note(string text) => w.Note(text);
    public void Equation(string text) => w.Equation(text);
    public void Code(List<string> lines) => w.Code(lines);
    public void Box(List<string> lines) => w.Box(lines);
    public void PageBreak() => w.PageBreak();
    public void Caption(string kind, int num, string text, bool table) => w.Caption(kind, num, text, table);
    public void Table(Block b) => w.Table(b);
    public void Image(string png, double widthMm, bool keepNext = true) => w.Image(png, widthMm, keepNext);
    public void Save() => w.Save();
}
