using System.Globalization;
using System.Text.RegularExpressions;

namespace SddCheck;

/// <summary>원고 속 수치(단위 포함)를 읽고 사실 값과 비교한다.</summary>
public sealed record Qty(double Value, string? Unit, int Decimals, bool Approx, int Pos, int Len, string Raw, int Exp);

public static class Units
{
    // 단위 → (기준 단위, 배율들). 배율이 둘이면 둘 중 하나만 맞아도 같은 값으로 본다(KB 등).
    static readonly Dictionary<string, (string Base, double[] F)> Map = Build();

    static Dictionary<string, (string, double[])> Build()
    {
        var m = new Dictionary<string, (string, double[])>(StringComparer.Ordinal);
        void Add(string u, string b, params double[] f) => m[u] = (b, f);
        foreach (var (p, f) in new[] { ("", 1.0), ("k", 1e3), ("M", 1e6), ("G", 1e9), ("m", 1e-3), ("µ", 1e-6), ("μ", 1e-6), ("u", 1e-6), ("n", 1e-9) })
        {
            Add(p + "Hz", "Hz", f); Add(p + "s", "s", f); Add(p + "W", "W", f); Add(p + "V", "V", f);
            if (p != "M" && p != "G" && p != "u") Add(p + "m", "m", f);
            Add(p + "bps", "bps", f);
        }
        Add("cm", "m", 1e-2); Add("km/h", "m/s", 1 / 3.6); Add("m/s", "m/s", 1); Add("m/s²", "m/s²", 1);
        Add("B", "B", 1); Add("kB", "B", 1e3, 1024); Add("KB", "B", 1e3, 1024); Add("MB", "B", 1e6, 1048576); Add("GB", "B", 1e9, 1073741824.0);
        Add("KiB", "B", 1024); Add("MiB", "B", 1048576); Add("GiB", "B", 1073741824.0); Add("bit", "bit", 1);
        foreach (var d in new[] { "dB", "dBm", "dBi", "dBc", "dBsm", "dBFS" }) Add(d, d, 1);
        Add("%", "%", 1); Add("°", "deg", 1); Add("deg", "deg", 1); Add("rad", "rad", 1); Add("mrad", "rad", 1e-3);
        Add("rpm", "rpm", 1); Add("fps", "Hz", 1); Add("px", "px", 1); Add("σ", "σ", 1);
        Add("초", "s", 1); Add("밀리초", "s", 1e-3); Add("분", "s", 60); Add("바이트", "B", 1);
        return m;
    }

    static readonly string UnitAlt = string.Join("|", Map.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape));

    static readonly Regex Num = new(
        @"(?<approx>(?:약|대략|≈|~)\s*)?(?<![A-Za-z0-9_.,])(?<sign>[-−+]?)(?<num>\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?)(?![\d,]*\.\d)(?![\d])" +
        @"(?:[eE](?<e>[-+−]?\d+))?" +
        @"(?:\s*[×x]\s*10(?:\^\(?(?<e2>[-+−]?\d+)\)?|(?<sup>[⁻⁺]?[⁰¹²³⁴⁵⁶⁷⁸⁹]+)))?" +
        @"(?:\s?(?<unit>" + UnitAlt + @")(?![A-Za-z0-9]))?");

    public static List<Qty> Parse(string text)
    {
        var res = new List<Qty>();
        foreach (Match m in Num.Matches(text))
        {
            string num = m.Groups["num"].Value.Replace(",", "");
            if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) continue;
            int dec = num.Contains('.') ? num.Length - num.IndexOf('.') - 1 : 0;
            int exp = 0;
            if (m.Groups["e"].Success) exp = int.Parse(m.Groups["e"].Value.Replace('−', '-'), CultureInfo.InvariantCulture);
            else if (m.Groups["e2"].Success) exp = int.Parse(m.Groups["e2"].Value.Replace('−', '-'), CultureInfo.InvariantCulture);
            else if (m.Groups["sup"].Success) exp = Sup(m.Groups["sup"].Value);
            if (m.Groups["sign"].Value is "-" or "−") v = -v;
            string? unit = m.Groups["unit"].Success ? m.Groups["unit"].Value : null;
            res.Add(new Qty(v * Math.Pow(10, exp), unit, dec, m.Groups["approx"].Success, m.Index, m.Length, m.Value.Trim(), exp));
        }
        return res;
    }

    static int Sup(string s)
    {
        const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        int sign = 1, v = 0;
        foreach (char c in s) { if (c == '⁻') sign = -1; else if (c != '⁺') v = v * 10 + digits.IndexOf(c); }
        return sign * v;
    }

    public static bool IsPhysical(string? unit) => unit != null && Map.ContainsKey(unit);

    /// <summary>사실 값(factUnit 단위)이 원고 수치 q와 같은 값인가. 비교 불가(차원 다름)면 null.</summary>
    public static bool? Same(Qty q, double fact, string? factUnit)
    {
        double[] qf = { 1 }, ff = { 1 };
        if (q.Unit != null && !string.IsNullOrEmpty(factUnit))
        {
            bool qk = Map.TryGetValue(q.Unit, out var qm), fk = Map.TryGetValue(factUnit, out var fm);
            if (qk && fk) { if (qm.Base != fm.Base) return null; qf = qm.F; ff = fm.F; }
            else if (q.Unit != factUnit) return null;
        }
        foreach (double a in qf)
            foreach (double b in ff)
            {
                double fv = fact * b / a;                     // 원고 단위로 환산한 사실 값
                if (Close(q.Value, fv, 1e-9)) return true;
                double mant = fv / Math.Pow(10, q.Exp);       // 지수 표기면 가수부 자리수로 반올림
                double shown = q.Value / Math.Pow(10, q.Exp);
                if (Close(Math.Round(mant, Math.Min(q.Decimals, 15), MidpointRounding.AwayFromZero), shown, 1e-9)) return true;
                if (q.Approx && Math.Abs(q.Value - fv) <= 0.05 * Math.Abs(fv)) return true;
            }
        return false;
    }

    static bool Close(double a, double b, double rel) => Math.Abs(a - b) <= rel * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));
}
