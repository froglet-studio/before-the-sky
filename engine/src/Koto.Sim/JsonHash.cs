using System.Globalization;
using System.Text;

namespace Koto.Sim;

/// <summary>
/// The prototype's state hash (<c>TO.hash</c>): 32-bit FNV-1a over the JSON text of the state, with every number
/// rounded to 1e-6 and written the way JavaScript writes numbers. Kept so a C# state can be checked against a hash
/// the JS prototype printed. New code should use <see cref="StateHasher"/>, which hashes exact bits.
/// </summary>
public static class JsonHash
{
    /// <summary>FNV-1a 32 of a string's UTF-16 code units, as lower-case hex without leading zeros.</summary>
    /// <param name="s">The text.</param>
    public static string Fnv32Hex(string s)
    {
        uint h = 2166136261;
        unchecked
        {
            foreach (char ch in s)
            {
                h ^= ch;
                h *= 16777619;
            }
        }

        return h.ToString("x", CultureInfo.InvariantCulture);
    }

    /// <summary>A number rounded the way the prototype's hash rounds it: <c>Math.round(v * 1e6) / 1e6</c>.</summary>
    /// <param name="v">The value.</param>
    public static double Round6(double v) => Koto.Math.KMath.Round(v * 1e6) / 1e6;

    /// <summary>Append a JSON array of numbers, each rounded by <see cref="Round6"/> and written as JS writes it.</summary>
    /// <param name="sb">Where to write.</param>
    /// <param name="values">The numbers.</param>
    public static void AppendArray(StringBuilder sb, ReadOnlySpan<double> values)
    {
        sb.Append('[');
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(JsNumber(Round6(values[i])));
        }

        sb.Append(']');
    }

    /// <summary>A number as JavaScript's <c>Number.prototype.toString()</c> and <c>JSON.stringify</c> write it.</summary>
    /// <param name="v">The value. NaN and the infinities are written as JSON writes them: <c>null</c>.</param>
    public static string JsNumber(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v))
        {
            return "null";
        }

        if (v == 0)
        {
            return "0";
        }

        string sign = v < 0 ? "-" : "";
        // .NET's round-trip format gives the shortest digits that read back exactly, as JS does.
        string r = System.Math.Abs(v).ToString("R", CultureInfo.InvariantCulture);
        int e = 0;
        int ei = r.IndexOfAny(['E', 'e']);
        if (ei >= 0)
        {
            e = int.Parse(r.AsSpan(ei + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            r = r[..ei];
        }

        int dot = r.IndexOf('.');
        string digits = dot >= 0 ? r.Remove(dot, 1) : r;
        int intLen = dot >= 0 ? dot : r.Length;
        // value = 0.digits * 10^n, digits without leading zeros
        int lead = 0;
        while (lead < digits.Length - 1 && digits[lead] == '0')
        {
            lead++;
        }

        digits = digits[lead..].TrimEnd('0');
        if (digits.Length == 0)
        {
            return "0";
        }

        int n = intLen - lead + e;
        int k = digits.Length;
        var sb = new StringBuilder(sign);
        if (k <= n && n <= 21)
        {
            sb.Append(digits).Append('0', n - k);
        }
        else if (0 < n && n <= 21)
        {
            sb.Append(digits, 0, n).Append('.').Append(digits, n, k - n);
        }
        else if (-6 < n && n <= 0)
        {
            sb.Append("0.").Append('0', -n).Append(digits);
        }
        else
        {
            sb.Append(digits[0]);
            if (k > 1)
            {
                sb.Append('.').Append(digits, 1, k - 1);
            }

            int x = n - 1;
            sb.Append('e').Append(x < 0 ? '-' : '+').Append(System.Math.Abs(x).ToString(CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }
}
