using System.IO.Compression;
using System.Text;

namespace SddGen;

/// <summary>HWP 5.0 파일(OLE 복합 문서)에서 스트림과 레코드를 읽는다. 서식 정의(DocInfo)와 첫 구역의 용지 설정만 쓴다.</summary>
sealed class Hwp5File
{
    public readonly bool Compressed;
    public readonly uint Version;            // 0xMMnnPPrr
    public readonly List<Rec> DocInfo;
    public readonly List<Rec> Section0;

    public sealed record Rec(int Tag, int Level, byte[] Data);

    public Hwp5File(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 512 || BitConverter.ToUInt64(data, 0) != 0xE11AB1A1E011CFD0)
            throw new ArgumentException($"HWP 5.0 파일이 아님(OLE 서명 없음): {path}. HWPX·HWP 3.x는 지원하지 않는다");
        var cfb = new Cfb(data);
        var paths = cfb.Paths();
        if (!paths.TryGetValue("FileHeader", out int fhIdx)) throw new ArgumentException($"HWP FileHeader 스트림 없음: {path}");
        var fh = cfb.Read(fhIdx);
        if (Encoding.ASCII.GetString(fh, 0, 17) != "HWP Document File") throw new ArgumentException($"HWP 문서 서명이 다름: {path}");
        Version = BitConverter.ToUInt32(fh, 32);
        uint prop = BitConverter.ToUInt32(fh, 36);
        Compressed = (prop & 1) != 0;
        if ((prop & 2) != 0) throw new ArgumentException($"암호가 걸린 HWP는 읽을 수 없다: {path}");
        if ((prop & 4) != 0) throw new ArgumentException($"배포용 HWP는 읽을 수 없다(원본 문서 필요): {path}");
        DocInfo = Records(Stream(cfb, paths, "DocInfo"));
        Section0 = paths.ContainsKey("BodyText/Section0") ? Records(Stream(cfb, paths, "BodyText/Section0")) : new();
    }

    byte[] Stream(Cfb cfb, Dictionary<string, int> paths, string name)
    {
        if (!paths.TryGetValue(name, out int i)) throw new ArgumentException($"HWP 스트림 없음: {name}");
        var raw = cfb.Read(i);
        if (!Compressed) return raw;
        using var ds = new DeflateStream(new MemoryStream(raw), CompressionMode.Decompress);
        var o = new MemoryStream(); ds.CopyTo(o); return o.ToArray();
    }

    static List<Rec> Records(byte[] b)
    {
        var res = new List<Rec>();
        int p = 0;
        while (p + 4 <= b.Length)
        {
            uint h = BitConverter.ToUInt32(b, p); p += 4;
            int tag = (int)(h & 0x3FF), level = (int)((h >> 10) & 0x3FF), size = (int)(h >> 20);
            if (size == 0xFFF) { size = BitConverter.ToInt32(b, p); p += 4; }
            if (size < 0 || p + size > b.Length) size = Math.Max(0, b.Length - p);
            var d = new byte[size]; Array.Copy(b, p, d, 0, size); p += size;
            res.Add(new Rec(tag, level, d));
        }
        return res;
    }

    /// <summary>OLE 복합 문서(Compound File Binary) 최소 판독기.</summary>
    sealed class Cfb
    {
        readonly byte[] d; readonly int ss, mss; readonly uint miniCutoff;
        readonly List<uint> fat = new(), minifat = new();
        readonly List<(string name, int type, uint start, ulong size, int left, int right, int child)> dir = new();
        readonly byte[] ministream = Array.Empty<byte>();

        public Cfb(byte[] data)
        {
            d = data;
            ss = 1 << BitConverter.ToUInt16(d, 30);
            mss = 1 << BitConverter.ToUInt16(d, 32);
            uint dirStart = BitConverter.ToUInt32(d, 48);
            miniCutoff = BitConverter.ToUInt32(d, 56);
            uint miniFatStart = BitConverter.ToUInt32(d, 60);
            uint difatStart = BitConverter.ToUInt32(d, 68);
            var fatSectors = new List<uint>();
            for (int i = 0; i < 109; i++) { uint s = BitConverter.ToUInt32(d, 76 + i * 4); if (s < 0xFFFFFFFA) fatSectors.Add(s); }
            uint ds = difatStart; int guard = 0;
            while (ds < 0xFFFFFFFA && guard++ < 100000)
            {
                int off = (int)((ds + 1) * ss);
                for (int i = 0; i < ss / 4 - 1; i++) { uint s = BitConverter.ToUInt32(d, off + i * 4); if (s < 0xFFFFFFFA) fatSectors.Add(s); }
                ds = BitConverter.ToUInt32(d, off + ss - 4);
            }
            foreach (var fs in fatSectors) { int off = (int)((fs + 1) * ss); for (int i = 0; i < ss / 4 && off + i * 4 + 4 <= d.Length; i++) fat.Add(BitConverter.ToUInt32(d, off + i * 4)); }
            var dirBytes = Chain(dirStart);
            for (int i = 0; i + 128 <= dirBytes.Length; i += 128)
            {
                int nl = BitConverter.ToUInt16(dirBytes, i + 64);
                string name = nl >= 2 ? Encoding.Unicode.GetString(dirBytes, i, Math.Min(nl, 64) - 2) : "";
                dir.Add((name, dirBytes[i + 66], BitConverter.ToUInt32(dirBytes, i + 116), BitConverter.ToUInt64(dirBytes, i + 120),
                         BitConverter.ToInt32(dirBytes, i + 68), BitConverter.ToInt32(dirBytes, i + 72), BitConverter.ToInt32(dirBytes, i + 76)));
            }
            if (miniFatStart < 0xFFFFFFFA) { var mf = Chain(miniFatStart); for (int i = 0; i + 4 <= mf.Length; i += 4) minifat.Add(BitConverter.ToUInt32(mf, i)); }
            if (dir.Count > 0) ministream = Chain(dir[0].start);
        }

        byte[] Chain(uint start)
        {
            var ms = new MemoryStream(); uint s = start; int guard = 0;
            while (s < 0xFFFFFFFA && s < fat.Count && guard++ < 10000000) { ms.Write(d, (int)((s + 1) * ss), ss); s = fat[(int)s]; }
            return ms.ToArray();
        }

        public byte[] Read(int idx)
        {
            var e = dir[idx];
            if (e.size < miniCutoff && idx != 0)
            {
                var ms = new MemoryStream(); uint s = e.start; int guard = 0;
                while (s < 0xFFFFFFFA && s < minifat.Count && guard++ < 10000000) { ms.Write(ministream, (int)(s * mss), mss); s = minifat[(int)s]; }
                return ms.ToArray().Take((int)e.size).ToArray();
            }
            return Chain(e.start).Take((int)e.size).ToArray();
        }

        public Dictionary<string, int> Paths()
        {
            var res = new Dictionary<string, int>();
            var seen = new HashSet<int>();
            void Walk(int node, string prefix)
            {
                if (node < 0 || node >= dir.Count || !seen.Add(node)) return;
                var e = dir[node];
                Walk(e.left, prefix); Walk(e.right, prefix);
                string p = prefix + e.name;
                res[p] = node;
                if (e.type == 1) Walk(e.child, p + "/");
            }
            if (dir.Count > 0) Walk(dir[0].child, "");
            return res;
        }
    }
}

/// <summary>레코드 데이터를 앞에서부터 읽는다. 모자란 끝부분(버전별로 없는 필드)은 기본값을 돌려준다.</summary>
sealed class RecReader
{
    readonly byte[] b; public int P;
    public RecReader(byte[] data) { b = data; }
    public int Left => b.Length - P;
    public bool Has(int n) => P + n <= b.Length;
    public byte U8() { if (!Has(1)) { P = b.Length; return 0; } return b[P++]; }
    public sbyte S8() => unchecked((sbyte)U8());
    public ushort U16() { if (!Has(2)) { P = b.Length; return 0; } var v = BitConverter.ToUInt16(b, P); P += 2; return v; }
    public short S16() { if (!Has(2)) { P = b.Length; return 0; } var v = BitConverter.ToInt16(b, P); P += 2; return v; }
    public uint U32() { if (!Has(4)) { P = b.Length; return 0; } var v = BitConverter.ToUInt32(b, P); P += 4; return v; }
    public int S32() { if (!Has(4)) { P = b.Length; return 0; } var v = BitConverter.ToInt32(b, P); P += 4; return v; }
    public string WStr()
    {
        int n = U16();
        if (!Has(n * 2)) { P = b.Length; return ""; }
        var s = Encoding.Unicode.GetString(b, P, n * 2); P += n * 2; return s;
    }
    public byte[] Bytes(int n) { n = Math.Max(0, Math.Min(n, Left)); var r = new byte[n]; Array.Copy(b, P, r, 0, n); P += n; return r; }
    public void Skip(int n) => P = Math.Min(b.Length, P + n);
}
