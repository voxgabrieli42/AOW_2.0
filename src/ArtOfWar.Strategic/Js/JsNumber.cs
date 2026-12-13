using System.Globalization;
using System.Numerics;

namespace ArtOfWar.Strategic.Js;

/// <summary>
/// JavaScript's number-to-string conversions, which the strategic server uses in every event text and name it builds.
/// </summary>
public static class JsNumber
{
    /// <summary>
    /// ECMAScript Number::toString in base 10: the shortest digits that round-trip, decimal notation for 1e-7 &lt; |x| &lt; 1e21, otherwise
    /// <c>1.5e+21</c> / <c>1e-7</c>; <c>-0</c> gives "0".
    /// </summary>
    public static string ToString(double v)
    {
        if (double.IsNaN(v)) return "NaN";
        if (v == 0) return "0";
        if (double.IsInfinity(v)) return v > 0 ? "Infinity" : "-Infinity";
        if (v < 0) return "-" + ToString(-v);

        var (digits, n) = ShortestDigits(v);
        return Format(digits, n);
    }

    /// <summary>
    /// ECMAScript Number.prototype.toFixed: rounds the double's exact value to <paramref name="fractionDigits"/> decimals, a tie going to the
    /// larger magnitude; |x| &gt;= 1e21 falls back to <see cref="ToString(double)"/>.
    /// </summary>
    public static string ToFixed(double x, int fractionDigits)
    {
        if (double.IsNaN(x)) return "NaN";
        if (Math.Abs(x) >= 1e21) return ToString(x);

        string sign = "";
        if (x < 0)
        {
            sign = "-";
            x = -x;
        }

        string m = RoundScaled(x, fractionDigits).ToString(CultureInfo.InvariantCulture);
        if (fractionDigits == 0) return sign + m;
        if (m.Length <= fractionDigits) m = new string('0', fractionDigits + 1 - m.Length) + m;
        int point = m.Length - fractionDigits;
        return sign + m[..point] + "." + m[point..];
    }

    /// <summary>
    /// The digits d1..dk (no leading or trailing zeros) and the exponent n with v = 0.d1..dk × 10^n. .NET's round-trip format gives the
    /// shortest digits closest to the exact value, as ECMAScript requires.
    /// </summary>
    static (string Digits, int N) ShortestDigits(double v)
    {
        string r = v.ToString("R", CultureInfo.InvariantCulture);
        int e = r.IndexOfAny(['E', 'e']);
        string mantissa = e < 0 ? r : r[..e];
        int exponent = e < 0 ? 0 : int.Parse(r[(e + 1)..], CultureInfo.InvariantCulture);

        int dot = mantissa.IndexOf('.');
        string all = dot < 0 ? mantissa : mantissa.Remove(dot, 1);
        int intDigits = dot < 0 ? mantissa.Length : dot;
        int lead = 0;
        while (lead < all.Length - 1 && all[lead] == '0') lead++;
        string digits = all[lead..].TrimEnd('0');
        return (digits, intDigits - lead + exponent);
    }

    static string Format(string digits, int n)
    {
        int k = digits.Length;
        if (k <= n && n <= 21) return digits + new string('0', n - k);
        if (0 < n && n <= 21) return digits[..n] + "." + digits[n..];
        if (-6 < n && n <= 0) return "0." + new string('0', -n) + digits;

        int e = n - 1;
        string exp = (e < 0 ? "e-" : "e+") + Math.Abs(e).ToString(CultureInfo.InvariantCulture);
        return k == 1 ? digits + exp : digits[0] + "." + digits[1..] + exp;
    }

    /// <summary>
    /// The integer n nearest to x × 10^f, computed exactly from the double's bits, with a tie going to the larger n.
    /// </summary>
    static BigInteger RoundScaled(double x, int f)
    {
        long bits = BitConverter.DoubleToInt64Bits(x);
        int exp = (int)((bits >> 52) & 0x7FF);
        long frac = bits & 0xFFFFFFFFFFFFFL;
        BigInteger mantissa = exp == 0 ? frac : frac | (1L << 52);
        int e = (exp == 0 ? 1 : exp) - 1075;

        BigInteger num = mantissa * BigInteger.Pow(10, f);
        if (e >= 0) return num << e;

        BigInteger den = BigInteger.One << -e;
        BigInteger n = BigInteger.DivRem(num, den, out BigInteger rem);
        return rem * 2 >= den ? n + 1 : n;
    }
}
