using System.Text;
using System.Text.RegularExpressions;

namespace ArtOfWar.Core.Js;

/// <summary>
/// A JavaScript regular expression literal (without the <c>u</c> or <c>y</c> flags) as a .NET <see cref="Regex"/> that matches the same
/// strings. .NET's <c>\w</c>, <c>\b</c>, <c>\d</c> and <c>\s</c> are Unicode-aware and its <c>$</c> also matches before a final newline;
/// JavaScript's are ASCII (<c>\s</c>: its own whitespace list) and <c>$</c> is the end of the input, so each is spelled out here.
/// </summary>
public static class JsRegex
{
    const string Word = "A-Za-z0-9_";
    const string Space = "\\t\\n\\v\\f\\r \\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000\\ufeff";
    const string Boundary = "(?:(?<=[" + Word + "])(?![" + Word + "])|(?<![" + Word + "])(?=[" + Word + "]))";
    const string NotBoundary = "(?:(?<=[" + Word + "])(?=[" + Word + "])|(?<![" + Word + "])(?![" + Word + "]))";

    /// <summary>
    /// The .NET regex for a JavaScript pattern and flags (<c>i</c>, <c>m</c>, <c>s</c>, <c>g</c>; <c>g</c> changes nothing here: replace or
    /// match all at the call).
    /// </summary>
    public static Regex Create(string source, string flags = "")
    {
        bool multiline = flags.Contains('m'), dotAll = flags.Contains('s');
        var options = RegexOptions.CultureInvariant;
        if (flags.Contains('i')) options |= RegexOptions.IgnoreCase;
        return new Regex(Translate(source, multiline, dotAll), options);
    }

    static string Translate(string js, bool multiline, bool dotAll)
    {
        var sb = new StringBuilder(js.Length * 2);
        bool inClass = false;
        for (int i = 0; i < js.Length; i++)
        {
            char c = js[i];
            if (c == '\\' && i + 1 < js.Length)
            {
                char e = js[++i];
                string? swap = (e, inClass) switch
                {
                    ('w', false) => "[" + Word + "]",
                    ('W', false) => "[^" + Word + "]",
                    ('d', false) => "[0-9]",
                    ('D', false) => "[^0-9]",
                    ('s', false) => "[" + Space + "]",
                    ('S', false) => "[^" + Space + "]",
                    ('b', false) => Boundary,
                    ('B', false) => NotBoundary,
                    ('w', true) => Word,
                    ('d', true) => "0-9",
                    ('s', true) => Space,
                    ('W' or 'D' or 'S', true) => throw new NotSupportedException($"\\{e} inside a character class: {js}"),
                    _ => null,
                };
                sb.Append(swap ?? "\\" + e);
                continue;
            }
            if (inClass)
            {
                if (c == ']') inClass = false;
                sb.Append(c);
                continue;
            }
            switch (c)
            {
                case '[':
                    bool negated = i + 1 < js.Length && js[i + 1] == '^';
                    int close = i + (negated ? 2 : 1);
                    if (close < js.Length && js[close] == ']') // JavaScript's [] matches nothing and [^] anything
                    {
                        sb.Append(negated ? "[\\s\\S]" : "[^\\s\\S]");
                        i = close;
                        break;
                    }
                    inClass = true;
                    sb.Append(negated ? "[^" : "[");
                    if (negated) i++;
                    break;
                case '$':
                    sb.Append(multiline ? "(?=[\\n\\r\\u2028\\u2029]|\\z)" : "\\z");
                    break;
                case '^':
                    sb.Append(multiline ? "(?<=[\\n\\r\\u2028\\u2029]|\\A)" : "\\A");
                    break;
                case '.':
                    sb.Append(dotAll ? "[\\s\\S]" : "[^\\n\\r\\u2028\\u2029]");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }
}
