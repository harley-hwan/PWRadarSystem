// Minimal HWP 5.0 structure dumper: OLE compound file reader + HWP record parser.
using System.IO.Compression;
using System.Text;

class Cfb
{
    byte[] d; int ss; int mss = 64; uint miniCutoff; List<uint> fat = new(); List<uint> minifat = new();
    public List<(string name, int type, uint start, ulong size, int left, int right, int child)> Dir = new();
    byte[] ministream = Array.Empty<byte>();
    public Cfb(byte[] data)
    {
        d = data;
        ss = 1 << BitConverter.ToUInt16(d, 30);
        mss = 1 << BitConverter.ToUInt16(d, 32);
        uint nFat = BitConverter.ToUInt32(d, 44);
        uint dirStart = BitConverter.ToUInt32(d, 48);
        miniCutoff = BitConverter.ToUInt32(d, 56);
        uint miniFatStart = BitConverter.ToUInt32(d, 60);
        uint difatStart = BitConverter.ToUInt32(d, 68);
        var fatSectors = new List<uint>();
        for (int i = 0; i < 109; i++) { uint s = BitConverter.ToUInt32(d, 76 + i * 4); if (s < 0xFFFFFFFA) fatSectors.Add(s); }
        uint ds = difatStart;
        while (ds < 0xFFFFFFFA)
        {
            int off = (int)((ds + 1) * ss);
            for (int i = 0; i < ss / 4 - 1; i++) { uint s = BitConverter.ToUInt32(d, off + i * 4); if (s < 0xFFFFFFFA) fatSectors.Add(s); }
            ds = BitConverter.ToUInt32(d, off + ss - 4);
        }
        foreach (var fs in fatSectors) { int off = (int)((fs + 1) * ss); for (int i = 0; i < ss / 4; i++) fat.Add(BitConverter.ToUInt32(d, off + i * 4)); }
        var dirBytes = Chain(dirStart);
        for (int i = 0; i + 128 <= dirBytes.Length; i += 128)
        {
            int nl = BitConverter.ToUInt16(dirBytes, i + 64);
            string name = nl >= 2 ? Encoding.Unicode.GetString(dirBytes, i, nl - 2) : "";
            int type = dirBytes[i + 66];
            Dir.Add((name, type, BitConverter.ToUInt32(dirBytes, i + 116), BitConverter.ToUInt64(dirBytes, i + 120),
                     BitConverter.ToInt32(dirBytes, i + 68), BitConverter.ToInt32(dirBytes, i + 72), BitConverter.ToInt32(dirBytes, i + 76)));
        }
        if (miniFatStart < 0xFFFFFFFA) { var mf = Chain(miniFatStart); for (int i = 0; i + 4 <= mf.Length; i += 4) minifat.Add(BitConverter.ToUInt32(mf, i)); }
        if (Dir.Count > 0) ministream = Chain(Dir[0].start);
    }
    byte[] Chain(uint start)
    {
        var ms = new MemoryStream(); uint s = start; int guard = 0;
        while (s < 0xFFFFFFFA && guard++ < 1000000) { ms.Write(d, (int)((s + 1) * ss), ss); s = fat[(int)s]; }
        return ms.ToArray();
    }
    public byte[] Read(int idx)
    {
        var e = Dir[idx];
        if (e.size < miniCutoff && idx != 0)
        {
            var ms = new MemoryStream(); uint s = e.start;
            while (s < 0xFFFFFFFA) { ms.Write(ministream, (int)(s * mss), mss); s = minifat[(int)s]; }
            return ms.ToArray().Take((int)e.size).ToArray();
        }
        return Chain(e.start).Take((int)e.size).ToArray();
    }
    // Build full paths by walking the red-black tree from root.
    public Dictionary<string, int> Paths()
    {
        var res = new Dictionary<string, int>();
        void Walk(int node, string prefix)
        {
            if (node < 0 || node >= Dir.Count) return;
            var e = Dir[node];
            Walk(e.left, prefix); Walk(e.right, prefix);
            string p = prefix + e.name;
            res[p] = node;
            if (e.type == 1) Walk(e.child, p + "/");
        }
        Walk(Dir[0].child, "");
        return res;
    }
}

static class P
{
    static byte[] Inflate(byte[] b)
    {
        using var ds = new DeflateStream(new MemoryStream(b), CompressionMode.Decompress);
        var o = new MemoryStream(); ds.CopyTo(o); return o.ToArray();
    }
    static IEnumerable<(int tag, int level, byte[] data)> Records(byte[] b)
    {
        int p = 0;
        while (p + 4 <= b.Length)
        {
            uint h = BitConverter.ToUInt32(b, p); p += 4;
            int tag = (int)(h & 0x3FF), level = (int)((h >> 10) & 0x3FF), size = (int)(h >> 20);
            if (size == 0xFFF) { size = BitConverter.ToInt32(b, p); p += 4; }
            if (p + size > b.Length) size = b.Length - p;
            var data = new byte[size]; Array.Copy(b, p, data, 0, size); p += size;
            yield return (tag, level, data);
        }
    }
    static string ParaText(byte[] b)
    {
        var sb = new StringBuilder(); int i = 0;
        while (i + 2 <= b.Length)
        {
            char c = (char)BitConverter.ToUInt16(b, i);
            if (c < 32)
            {
                bool single = c == 0 || c == 10 || c == 13 || (c >= 24 && c <= 31);
                if (c == 9) sb.Append("\\t");
                else if (c == 10) sb.Append("\\n");
                else if (c == 13) { }
                else if (!single)
                {
                    string id = i + 6 <= b.Length ? Encoding.ASCII.GetString(b, i + 2, 4) : "";
                    var arr = id.ToCharArray(); Array.Reverse(arr);
                    sb.Append("{" + (int)c + ":" + new string(arr).Trim('\0') + "}");
                }
                else if (c == 24) sb.Append("-"); else if (c == 30 || c == 31) sb.Append(" ");
                i += single ? 2 : 16;
            }
            else { sb.Append(c); i += 2; }
        }
        return sb.ToString();
    }
    static string Ctrl(byte[] b) { if (b.Length < 4) return "?"; var a = Encoding.ASCII.GetString(b, 0, 4).ToCharArray(); Array.Reverse(a); return new string(a); }
    static string Wstr(byte[] b, ref int p) { int n = BitConverter.ToUInt16(b, p); p += 2; var s = Encoding.Unicode.GetString(b, p, n * 2); p += n * 2; return s; }

    static void Main(string[] args)
    {
        var data = File.ReadAllBytes(args[0]);
        string outDir = args[1]; Directory.CreateDirectory(outDir);
        var cfb = new Cfb(data);
        var paths = cfb.Paths();
        var o = new StringBuilder();
        o.AppendLine("== streams ==");
        foreach (var kv in paths.OrderBy(k => k.Key)) o.AppendLine($"{kv.Key}  size={cfb.Dir[kv.Value].size} type={cfb.Dir[kv.Value].type}");
        var fh = cfb.Read(paths["FileHeader"]);
        uint ver = BitConverter.ToUInt32(fh, 32), prop = BitConverter.ToUInt32(fh, 36);
        bool comp = (prop & 1) != 0;
        o.AppendLine($"version={ver >> 24}.{(ver >> 16) & 0xFF}.{(ver >> 8) & 0xFF}.{ver & 0xFF} props=0x{prop:X} compressed={comp} password={(prop & 2) != 0} distribution={(prop & 4) != 0}");
        if (paths.TryGetValue("PrvText", out int pt)) File.WriteAllText(Path.Combine(outDir, "prvtext.txt"), Encoding.Unicode.GetString(cfb.Read(pt)));
        if (paths.TryGetValue("PrvImage", out int pi)) File.WriteAllBytes(Path.Combine(outDir, "prvimage.bin"), cfb.Read(pi));
        foreach (var kv in paths.Where(k => k.Key.StartsWith("BinData/")))
        {
            var raw = cfb.Read(kv.Value); byte[] bin;
            try { bin = comp ? Inflate(raw) : raw; } catch { bin = raw; }
            File.WriteAllBytes(Path.Combine(outDir, kv.Key.Replace("/", "_")), bin);
        }
        // ---- DocInfo ----
        var di = cfb.Read(paths["DocInfo"]); if (comp) di = Inflate(di);
        var faces = new List<string>(); var charShapes = new List<string>(); var paraShapes = new List<string>(); var styles = new List<string>();
        var numberings = new List<string>();
        foreach (var r in Records(di))
        {
            var b = r.data;
            switch (r.tag)
            {
                case 19: { int p = 1; faces.Add(Wstr(b, ref p)); break; }
                case 21:
                    {
                        int baseSize = BitConverter.ToInt32(b, 42); uint cp = BitConverter.ToUInt32(b, 46);
                        int f0 = BitConverter.ToUInt16(b, 0);
                        uint color = b.Length >= 56 ? BitConverter.ToUInt32(b, 52) : 0;
                        charShapes.Add($"size={baseSize / 100.0}pt bold={(cp >> 1) & 1} italic={cp & 1} underline={(cp >> 2) & 3} hangulFace={f0} ratio={b[14]} spacing={(sbyte)b[21]} color=#{color & 0xFF:X2}{(color >> 8) & 0xFF:X2}{(color >> 16) & 0xFF:X2}");
                        break;
                    }
                case 25:
                    {
                        uint p1 = BitConverter.ToUInt32(b, 0);
                        int left = BitConverter.ToInt32(b, 4), right = BitConverter.ToInt32(b, 8), indent = BitConverter.ToInt32(b, 12),
                            top = BitConverter.ToInt32(b, 16), bottom = BitConverter.ToInt32(b, 20), ls = BitConverter.ToInt32(b, 24);
                        int numId = BitConverter.ToUInt16(b, 30);
                        string[] al = { "justify", "left", "right", "center", "distribute", "split", "?", "?" };
                        uint lsType = b.Length >= 46 ? BitConverter.ToUInt32(b, 42) & 0x1F : p1 & 3;
                        paraShapes.Add($"align={al[(p1 >> 2) & 7]} left={left / 200.0}pt right={right / 200.0}pt indent={indent / 200.0}pt before={top / 200.0}pt after={bottom / 200.0}pt line={ls} lsType={p1 & 3} head={(p1 >> 23) & 3} lvl={(p1 >> 25) & 7} num={numId}");
                        break;
                    }
                case 26:
                    {
                        int p = 0; string ln = Wstr(b, ref p); string en = Wstr(b, ref p);
                        int sprop = b[p]; int next = b[p + 1]; int ps = BitConverter.ToUInt16(b, p + 4); int cs = BitConverter.ToUInt16(b, p + 6);
                        styles.Add($"'{ln}' / '{en}' type={sprop & 7} next={next} para={ps} char={cs}");
                        break;
                    }
                case 23:
                    {
                        // numbering: 7 levels of (para head info 8 bytes + WSTR format)
                        var sbn = new StringBuilder(); int p = 0;
                        try { for (int lv = 0; lv < 7; lv++) { p += 12; sbn.Append($"[{lv + 1}]'{Wstr(b, ref p)}' "); } } catch { }
                        numberings.Add(sbn.ToString());
                        break;
                    }
            }
        }
        o.AppendLine("\n== faces =="); for (int i = 0; i < faces.Count; i++) o.AppendLine($"{i}: {faces[i]}");
        o.AppendLine("\n== char shapes =="); for (int i = 0; i < charShapes.Count; i++) o.AppendLine($"C{i}: {charShapes[i]}");
        o.AppendLine("\n== para shapes =="); for (int i = 0; i < paraShapes.Count; i++) o.AppendLine($"P{i}: {paraShapes[i]}");
        o.AppendLine("\n== numberings =="); for (int i = 0; i < numberings.Count; i++) o.AppendLine($"N{i + 1}: {numberings[i]}");
        o.AppendLine("\n== styles =="); for (int i = 0; i < styles.Count; i++) o.AppendLine($"S{i}: {styles[i]}");
        File.WriteAllText(Path.Combine(outDir, "docinfo.txt"), o.ToString());

        // ---- Body ----
        var body = new StringBuilder();
        foreach (var kv in paths.Where(k => k.Key.StartsWith("BodyText/")).OrderBy(k => k.Key.Length).ThenBy(k => k.Key))
        {
            var sec = cfb.Read(kv.Value); if (comp) sec = Inflate(sec);
            body.AppendLine($"######## {kv.Key} ########");
            string pendingPara = "";
            foreach (var r in Records(sec))
            {
                string ind = new string(' ', r.level * 2);
                var b = r.data;
                switch (r.tag)
                {
                    case 66:
                        pendingPara = $"P#{BitConverter.ToUInt16(b, 8)} S#{b[10]}" + (b[11] != 0 ? $" brk={b[11]}" : "") + $" cs={BitConverter.ToUInt16(b, 12)}";
                        body.AppendLine($"{ind}[para {pendingPara}]");
                        break;
                    case 67: body.AppendLine($"{ind}  \"{ParaText(b)}\""); break;
                    case 68:
                        {
                            var sbc = new StringBuilder();
                            for (int i = 0; i + 8 <= b.Length; i += 8) sbc.Append($"{BitConverter.ToUInt32(b, i)}:C{BitConverter.ToUInt32(b, i + 4)} ");
                            body.AppendLine($"{ind}  charshapes {sbc}");
                            break;
                        }
                    case 71:
                        {
                            string id = Ctrl(b); string extra = "";
                            if (id == "tbl " || id == "gso ")
                            {
                                if (b.Length >= 28) { uint w = BitConverter.ToUInt32(b, 16), h = BitConverter.ToUInt32(b, 20); extra = $" w={w / 7200.0 * 25.4:F1}mm h={h / 7200.0 * 25.4:F1}mm"; }
                            }
                            body.AppendLine($"{ind}<CTRL '{id}'{extra}>");
                            break;
                        }
                    case 72:
                        {
                            if (b.Length >= 34)
                            {
                                int col = BitConverter.ToUInt16(b, 8), row = BitConverter.ToUInt16(b, 10), cspan = BitConverter.ToUInt16(b, 12), rspan = BitConverter.ToUInt16(b, 14);
                                uint w = BitConverter.ToUInt32(b, 16), h = BitConverter.ToUInt32(b, 20); int bf = BitConverter.ToUInt16(b, 32);
                                body.AppendLine($"{ind}<CELL r{row} c{col} span={rspan}x{cspan} w={w / 7200.0 * 25.4:F1}mm h={h / 7200.0 * 25.4:F1}mm bf={bf}>");
                            }
                            else body.AppendLine($"{ind}<LIST len={b.Length}>");
                            break;
                        }
                    case 73:
                        {
                            double mm(int o2) => BitConverter.ToUInt32(b, o2) / 7200.0 * 25.4;
                            body.AppendLine($"{ind}<PAGE {mm(0):F1}x{mm(4):F1}mm L{mm(8):F1} R{mm(12):F1} T{mm(16):F1} B{mm(20):F1} hdr{mm(24):F1} ftr{mm(28):F1} gut{mm(32):F1} prop={BitConverter.ToUInt32(b, 36)}>");
                            break;
                        }
                    case 77:
                        {
                            int rows = BitConverter.ToUInt16(b, 4), cols = BitConverter.ToUInt16(b, 6);
                            body.AppendLine($"{ind}<TABLE {rows}x{cols}>");
                            break;
                        }
                    case 76: body.AppendLine($"{ind}<SHAPE {Ctrl(b)}>"); break;
                    case 85: body.AppendLine($"{ind}<PICTURE>"); break;
                }
            }
        }
        File.WriteAllText(Path.Combine(outDir, "body.txt"), body.ToString());
        Console.WriteLine(o.ToString().Split("\n== faces")[0]);
        Console.WriteLine($"body chars={body.Length}");
    }
}
