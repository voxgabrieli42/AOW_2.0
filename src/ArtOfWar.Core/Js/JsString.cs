using System.Globalization;
using System.Text;

namespace ArtOfWar.Core.Js;

/// <summary>
/// String methods whose JavaScript results differ from .NET's nearest equivalents.
/// </summary>
public static class JsString
{
    /// <summary>
    /// <c>String.prototype.trim</c>: JavaScript's WhiteSpace and LineTerminator characters, which are not .NET's <c>char.IsWhiteSpace</c>
    /// (U+FEFF is trimmed, U+0085 is not).
    /// </summary>
    public static string Trim(string s)
    {
        int start = 0, end = s.Length;
        while (start < end && IsSpace(s[start])) start++;
        while (end > start && IsSpace(s[end - 1])) end--;
        return s[start..end];
    }

    public static bool IsSpace(char c) => c switch
    {
        '\t' or '\n' or '\v' or '\f' or '\r' or ' ' or '\u00a0' or '\u1680' or '\u2028' or '\u2029' or '\u202f' or '\u205f' or '\u3000'
            or '\ufeff' => true,
        >= '\u2000' and <= '\u200a' => true,
        _ => false,
    };

    /// <summary>
    /// <c>String.prototype.toLowerCase</c>: .NET's invariant mapping plus the two context rules of Unicode's full mapping that JavaScript
    /// applies and .NET does not: U+0130 becomes U+0069 U+0307 (two characters) and a word-final capital sigma becomes U+03C2.
    /// </summary>
    public static string ToLowerCase(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\u0130') sb.Append("i\u0307");
            else if (c == '\u03a3') sb.Append(FinalSigma(s, i) ? '\u03c2' : '\u03c3');
            else sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>
    /// <c>String.prototype.toUpperCase</c>: .NET's invariant mapping plus the one-to-many mappings of Unicode's SpecialCasing that occur in
    /// Latin text (sharp s, n preceded by apostrophe, j with caron and the Latin ligatures).
    /// </summary>
    public static string ToUpperCase(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            sb.Append(c switch
            {
                '\u00df' => "SS",
                '\u0149' => "\u02bcN",
                '\u01f0' => "J\u030c",
                '\ufb00' => "FF",
                '\ufb01' => "FI",
                '\ufb02' => "FL",
                '\ufb03' => "FFI",
                '\ufb04' => "FFL",
                '\ufb05' or '\ufb06' => "ST",
                _ => char.ToUpperInvariant(c).ToString(),
            });
        }
        return sb.ToString();
    }

    /// <summary>
    /// Unicode's Final_Sigma: a cased letter before (skipping case-ignorable marks) and none after.
    /// </summary>
    static bool FinalSigma(string s, int i)
    {
        int b = i - 1;
        while (b >= 0 && Ignorable(s[b])) b--;
        if (b < 0 || !char.IsLetter(s[b])) return false;

        int a = i + 1;
        while (a < s.Length && Ignorable(s[a])) a++;
        return a >= s.Length || !char.IsLetter(s[a]);
    }

    static bool Ignorable(char c) =>
        char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format
            or UnicodeCategory.ModifierLetter or UnicodeCategory.ModifierSymbol
        || c is '\'' or '.' or ':' or '^' or '`' or '\u00ad' or '\u2019';
}
