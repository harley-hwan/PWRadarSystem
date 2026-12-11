using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace SddGen;

/// Millimetre-based drawing canvas rendered at PX px/mm.
class Canvas : IDisposable
{
    public const float PX = 8f;          // 8 px/mm ~ 203 dpi
    public readonly Bitmap Bmp;
    public readonly Graphics G;
    public readonly float Wmm, Hmm;
    public const string FontName = "맑은 고딕";

    public static readonly Color Ink = Color.FromArgb(30, 30, 30);
    public static readonly Color Line = Color.FromArgb(60, 60, 60);
    public static readonly Color Blue = Color.FromArgb(222, 235, 247);
    public static readonly Color BlueD = Color.FromArgb(46, 84, 150);
    public static readonly Color Green = Color.FromArgb(226, 239, 218);
    public static readonly Color GreenD = Color.FromArgb(56, 118, 29);
    public static readonly Color Amber = Color.FromArgb(255, 242, 204);
    public static readonly Color AmberD = Color.FromArgb(191, 144, 0);
    public static readonly Color Gray = Color.FromArgb(242, 242, 242);
    public static readonly Color GrayD = Color.FromArgb(118, 118, 118);
    public static readonly Color Rose = Color.FromArgb(252, 228, 214);
    public static readonly Color RoseD = Color.FromArgb(197, 90, 17);
    public static readonly Color Violet = Color.FromArgb(234, 226, 244);
    public static readonly Color VioletD = Color.FromArgb(112, 48, 160);
    public static readonly Color White = Color.White;

    public Canvas(float wmm, float hmm)
    {
        Wmm = wmm; Hmm = hmm;
        Bmp = new Bitmap((int)Math.Ceiling(wmm * PX), (int)Math.Ceiling(hmm * PX));
        Bmp.SetResolution(PX * 25.4f, PX * 25.4f);
        G = Graphics.FromImage(Bmp);
        G.SmoothingMode = SmoothingMode.AntiAlias;
        G.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        G.PixelOffsetMode = PixelOffsetMode.HighQuality;
        G.Clear(Color.White);
    }

    public void Dispose() { G.Dispose(); Bmp.Dispose(); }

    public void Save(string path) => Bmp.Save(path, ImageFormat.Png);

    static float P(float mm) => mm * PX;
    public static Font F(float pt, bool bold = false) =>
        new Font(FontName, pt * PX * 25.4f / 72f, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);

    public List<string> Wrap(string text, Font f, float maxmm)
    {
        var res = new List<string>();
        foreach (var para in text.Split('\n'))
        {
            var words = para.Split(' ');
            string cur = "";
            foreach (var w in words)
            {
                string trial = cur.Length == 0 ? w : cur + " " + w;
                if (G.MeasureString(trial, f, 100000, StringFormat.GenericTypographic).Width <= P(maxmm)) { cur = trial; continue; }
                if (cur.Length > 0) { res.Add(cur); cur = ""; }
                // word longer than the line: break by characters
                string rest = w;
                while (G.MeasureString(rest, f, 100000, StringFormat.GenericTypographic).Width > P(maxmm) && rest.Length > 1)
                {
                    int n = rest.Length - 1;
                    while (n > 1 && G.MeasureString(rest.Substring(0, n), f, 100000, StringFormat.GenericTypographic).Width > P(maxmm)) n--;
                    res.Add(rest.Substring(0, n)); rest = rest.Substring(n);
                }
                cur = rest;
            }
            res.Add(cur);
        }
        return res;
    }

    public float LineH(Font f) => f.GetHeight(G) / PX * 1.08f;

    /// Draws wrapped text centred (or left) inside a rectangle; returns used height in mm.
    public void TextIn(float x, float y, float w, float h, string text, float pt, bool bold = false, Color? col = null, bool left = false, bool top = false)
    {
        using var f = F(pt, bold);
        var lines = Wrap(text, f, w - 2.4f);
        float lh = LineH(f);
        float total = lines.Count * lh;
        float yy = top ? y + 1.2f : y + (h - total) / 2f;
        using var br = new SolidBrush(col ?? Ink);
        foreach (var l in lines)
        {
            var sz = G.MeasureString(l, f, 100000, StringFormat.GenericTypographic);
            float xx = left ? x + 1.6f : x + (w - sz.Width / PX) / 2f;
            G.DrawString(l, f, br, P(xx), P(yy), StringFormat.GenericTypographic);
            yy += lh;
        }
    }

    public float TextHeight(string text, float pt, float w, bool bold = false)
    {
        using var f = F(pt, bold);
        return Wrap(text, f, w - 2.4f).Count * LineH(f);
    }

    public void Text(float x, float y, string text, float pt, bool bold = false, Color? col = null, StringAlignment align = StringAlignment.Near)
    {
        using var f = F(pt, bold);
        using var br = new SolidBrush(col ?? Ink);
        var sz = G.MeasureString(text, f, 100000, StringFormat.GenericTypographic);
        float xx = align switch { StringAlignment.Center => x - sz.Width / PX / 2f, StringAlignment.Far => x - sz.Width / PX, _ => x };
        G.DrawString(text, f, br, P(xx), P(y), StringFormat.GenericTypographic);
    }

    public void Box(float x, float y, float w, float h, string text, Color fill, Color edge, float pt = 9f, bool bold = false, float radius = 1.6f, bool dashed = false, float edgeW = 0.3f, bool left = false, bool top = false, Color? textCol = null)
    {
        using var path = Round(x, y, w, h, radius);
        using (var br = new SolidBrush(fill)) G.FillPath(br, path);
        using (var pen = new Pen(edge, P(edgeW)))
        {
            if (dashed) pen.DashPattern = new[] { 4f, 3f };
            G.DrawPath(pen, path);
        }
        if (!string.IsNullOrEmpty(text)) TextIn(x, y, w, h, text, pt, bold, textCol, left, top);
    }

    /// Box with a title strip on top and free text body.
    public void TitledBox(float x, float y, float w, float h, string title, string body, Color fill, Color edge, float pt = 8.5f)
    {
        Box(x, y, w, h, null, fill, edge);
        float th = 6.2f;
        using (var br = new SolidBrush(edge)) using (var path = RoundTop(x, y, w, th, 1.6f)) G.FillPath(br, path);
        TextIn(x, y, w, th, title, pt + 0.5f, true, Color.White);
        if (!string.IsNullOrEmpty(body)) TextIn(x + 0.6f, y + th + 0.6f, w - 1.2f, h - th - 1.2f, body, pt, false, null, true, true);
    }

    public void Group(float x, float y, float w, float h, string title, Color edge, Color? fill = null)
    {
        if (fill.HasValue) using (var br = new SolidBrush(fill.Value)) G.FillRectangle(br, P(x), P(y), P(w), P(h));
        using var pen = new Pen(edge, P(0.35f)) { DashPattern = new[] { 6f, 3f } };
        G.DrawRectangle(pen, P(x), P(y), P(w), P(h));
        if (!string.IsNullOrEmpty(title))
        {
            using var f = F(8.5f, true);
            var sz = G.MeasureString(title, f, 100000, StringFormat.GenericTypographic);
            using var bg = new SolidBrush(Color.White);
            G.FillRectangle(bg, P(x + 2f), P(y - 2.2f), sz.Width + P(2f), P(4.4f));
            using var br = new SolidBrush(edge);
            G.DrawString(title, f, br, P(x + 3f), P(y - 2.1f), StringFormat.GenericTypographic);
        }
    }

    public void Diamond(float cx, float cy, float w, float h, string text, Color fill, Color edge, float pt = 8.5f)
    {
        var pts = new[] { new PointF(P(cx), P(cy - h / 2)), new PointF(P(cx + w / 2), P(cy)), new PointF(P(cx), P(cy + h / 2)), new PointF(P(cx - w / 2), P(cy)) };
        using (var br = new SolidBrush(fill)) G.FillPolygon(br, pts);
        using (var pen = new Pen(edge, P(0.3f))) G.DrawPolygon(pen, pts);
        TextIn(cx - w * 0.36f, cy - h / 2, w * 0.72f, h, text, pt);
    }

    public void Ellipse(float x, float y, float w, float h, string text, Color fill, Color edge, float pt = 9f, bool bold = true)
    {
        using (var br = new SolidBrush(fill)) G.FillEllipse(br, P(x), P(y), P(w), P(h));
        using (var pen = new Pen(edge, P(0.35f))) G.DrawEllipse(pen, P(x), P(y), P(w), P(h));
        TextIn(x, y, w, h, text, pt, bold);
    }

    public void Arrow(float[] pts, Color? col = null, bool dashed = false, bool head = true, bool both = false, float width = 0.3f)
    {
        var c = col ?? Line;
        using var pen = new Pen(c, P(width));
        if (dashed) pen.DashPattern = new[] { 5f, 3f };
        var p = new PointF[pts.Length / 2];
        for (int k = 0; k < p.Length; k++) p[k] = new PointF(P(pts[2 * k]), P(pts[2 * k + 1]));
        G.DrawLines(pen, p);
        if (head) Head(p[^2], p[^1], c);
        if (both) Head(p[1], p[0], c);
    }

    public void Arrow(float x1, float y1, float x2, float y2, Color? col = null, bool dashed = false, bool both = false, float width = 0.3f)
        => Arrow(new[] { x1, y1, x2, y2 }, col, dashed, true, both, width);

    void Head(PointF a, PointF b, Color c)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-3) return;
        dx /= len; dy /= len;
        float L = P(2.2f), W = P(1.0f);
        var p1 = new PointF(b.X - dx * L + dy * W, b.Y - dy * L - dx * W);
        var p2 = new PointF(b.X - dx * L - dy * W, b.Y - dy * L + dx * W);
        using var br = new SolidBrush(c);
        G.FillPolygon(br, new[] { b, p1, p2 });
    }

    public void Label(float x, float y, string text, float pt = 7.5f, Color? col = null, StringAlignment align = StringAlignment.Center, bool bg = true)
    {
        using var f = F(pt);
        var sz = G.MeasureString(text, f, 100000, StringFormat.GenericTypographic);
        float w = sz.Width / PX, h = sz.Height / PX;
        float xx = align switch { StringAlignment.Center => x - w / 2f, StringAlignment.Far => x - w, _ => x };
        if (bg) using (var b = new SolidBrush(Color.White)) G.FillRectangle(b, P(xx - 0.6f), P(y - 0.2f), P(w + 1.2f), P(h + 0.4f));
        using var br = new SolidBrush(col ?? GrayD);
        G.DrawString(text, f, br, P(xx), P(y), StringFormat.GenericTypographic);
    }

    public void HLine(float x1, float x2, float y, Color c, float w = 0.25f, bool dashed = false)
    {
        using var pen = new Pen(c, P(w));
        if (dashed) pen.DashPattern = new[] { 5f, 3f };
        G.DrawLine(pen, P(x1), P(y), P(x2), P(y));
    }
    public void VLine(float x, float y1, float y2, Color c, float w = 0.25f, bool dashed = false)
    {
        using var pen = new Pen(c, P(w));
        if (dashed) pen.DashPattern = new[] { 5f, 3f };
        G.DrawLine(pen, P(x), P(y1), P(x), P(y2));
    }
    public void Rect(float x, float y, float w, float h, Color edge, float lw = 0.4f, Color? fill = null)
    {
        if (fill.HasValue) using (var br = new SolidBrush(fill.Value)) G.FillRectangle(br, P(x), P(y), P(w), P(h));
        using var pen = new Pen(edge, P(lw));
        G.DrawRectangle(pen, P(x), P(y), P(w), P(h));
    }

    static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        var gp = new GraphicsPath();
        float X = P(x), Y = P(y), W = P(w), H = P(h), R = P(r) * 2;
        if (R <= 0.5f) { gp.AddRectangle(new RectangleF(X, Y, W, H)); return gp; }
        gp.AddArc(X, Y, R, R, 180, 90); gp.AddArc(X + W - R, Y, R, R, 270, 90);
        gp.AddArc(X + W - R, Y + H - R, R, R, 0, 90); gp.AddArc(X, Y + H - R, R, R, 90, 90);
        gp.CloseFigure(); return gp;
    }
    static GraphicsPath RoundTop(float x, float y, float w, float h, float r)
    {
        var gp = new GraphicsPath();
        float X = P(x), Y = P(y), W = P(w), H = P(h), R = P(r) * 2;
        gp.AddArc(X, Y, R, R, 180, 90); gp.AddArc(X + W - R, Y, R, R, 270, 90);
        gp.AddLine(X + W, Y + R / 2, X + W, Y + H); gp.AddLine(X + W, Y + H, X, Y + H);
        gp.CloseFigure(); return gp;
    }
}

static class FlowRender
{
    /// Renders a linear flow block (vertical or horizontal) to a PNG; returns width in mm.
    public static float Render(Block b, string png)
    {
        bool horiz = b.Dir.StartsWith("가로");
        return horiz ? Horizontal(b, png) : Vertical(b, png);
    }

    static float Vertical(Block b, string png)
    {
        bool notes = b.Items.Any(it => it.note.Length > 0);
        float W = 150f, boxW = notes ? 74f : 92f, gap = 6.5f;
        float bx = notes ? 10f : (W - boxW) / 2f;
        float noteX = bx + boxW + 7f, noteW = W - noteX - 2f;
        var hs = new List<float>();
        using (var probe = new Canvas(10, 10))
            foreach (var it in b.Items)
            {
                bool dia = it.box.StartsWith("? ");
                float th = probe.TextHeight(dia ? it.box.Substring(2) : it.box, 9f, dia ? boxW * 0.7f : boxW);
                float nh = it.note.Length > 0 ? probe.TextHeight(it.note, 7.5f, noteW) : 0;
                hs.Add(Math.Max(dia ? Math.Max(15f, th + 8f) : Math.Max(9.5f, th + 3.2f), nh + 1f));
            }
        float H = 4f + hs.Sum() + gap * (hs.Count - 1) + 4f;
        using var c = new Canvas(W, H);
        float y = 4f;
        for (int k = 0; k < b.Items.Count; k++)
        {
            var it = b.Items[k];
            float h = hs[k];
            bool first = k == 0, last = k == b.Items.Count - 1;
            if (it.box.StartsWith("? "))
                c.Diamond(bx + boxW / 2, y + h / 2, boxW * 0.95f, h, it.box.Substring(2), Canvas.Amber, Canvas.AmberD);
            else
                c.Box(bx, y, boxW, h, it.box, first || last ? Canvas.Blue : Canvas.Gray, first || last ? Canvas.BlueD : Canvas.GrayD, 9f, first || last);
            if (it.note.Length > 0)
            {
                c.HLine(bx + boxW + 1f, noteX - 0.5f, y + h / 2, Canvas.GrayD, 0.2f, true);
                c.TextIn(noteX, y, noteW, h, it.note, 7.5f, false, Canvas.GrayD, true);
            }
            if (!last) c.Arrow(bx + boxW / 2, y + h, bx + boxW / 2, y + h + gap - 0.3f);
            y += h + gap;
        }
        c.Save(png);
        return W;
    }

    static float Horizontal(Block b, string png)
    {
        int n = b.Items.Count;
        float W = 155f, gap = 6f;
        float boxW = (W - 4f - gap * (n - 1)) / n;
        float boxH = 0, noteH = 0;
        using (var probe = new Canvas(10, 10))
            foreach (var it in b.Items)
            {
                boxH = Math.Max(boxH, probe.TextHeight(it.box.TrimStart('?', ' '), 8.5f, boxW) + 4f);
                if (it.note.Length > 0) noteH = Math.Max(noteH, probe.TextHeight(it.note, 7f, boxW + gap - 1f));
            }
        boxH = Math.Max(boxH, 14f);
        float H = 4f + boxH + (noteH > 0 ? noteH + 4f : 0) + 4f;
        using var c = new Canvas(W, H);
        float x = 2f, y = 4f;
        for (int k = 0; k < n; k++)
        {
            var it = b.Items[k];
            bool edge = k == 0 || k == n - 1;
            if (it.box.StartsWith("? ")) c.Diamond(x + boxW / 2, y + boxH / 2, boxW, boxH, it.box.Substring(2), Canvas.Amber, Canvas.AmberD, 8f);
            else c.Box(x, y, boxW, boxH, it.box, edge ? Canvas.Blue : Canvas.Gray, edge ? Canvas.BlueD : Canvas.GrayD, 8.5f, edge);
            if (it.note.Length > 0) c.TextIn(x - gap / 2 + 0.5f, y + boxH + 1.5f, boxW + gap - 1f, noteH + 1f, it.note, 7f, false, Canvas.GrayD, false, true);
            if (k < n - 1) c.Arrow(x + boxW, y + boxH / 2, x + boxW + gap - 0.3f, y + boxH / 2);
            x += boxW + gap;
        }
        c.Save(png);
        return W;
    }
}
