using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ArtOfWar.Core.Js;

/// <summary>
/// What JavaScript does with a parsed JSON value (a request body, a document): truthiness, <c>String(v)</c>, <c>Number(v)</c>. A C#
/// <c>null</c> node is JSON <c>null</c>; a missing property reads as <c>null</c> too, which differs from <c>undefined</c> only where noted.
/// </summary>
public static class JsValue
{
    static readonly Regex DecimalLiteral = new(@"\A[+-]?(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][+-]?[0-9]+)?\z", RegexOptions.CultureInvariant);

    public static bool IsString(JsonNode? v, out string s)
    {
        if (v is JsonValue x && x.GetValueKind() == JsonValueKind.String)
        {
            s = x.GetValue<string>();
            return true;
        }
        s = "";
        return false;
    }

    public static bool IsNumber(JsonNode? v, out double d)
    {
        if (v is JsonValue x && x.GetValueKind() == JsonValueKind.Number)
        {
            d = NumberOf(x);
            return true;
        }
        d = 0;
        return false;
    }

    /// <summary>
    /// JavaScript truthiness: null, false, 0, NaN and "" are false; arrays and objects are true.
    /// </summary>
    public static bool Truthy(JsonNode? v) => v switch
    {
        null => false,
        JsonValue x => x.GetValueKind() switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => NumberOf(x) is var d && d != 0 && !double.IsNaN(d),
            JsonValueKind.String => x.GetValue<string>().Length > 0,
            _ => false,
        },
        _ => true,
    };

    /// <summary>
    /// <c>String(v)</c>: "null" for null, numbers as JavaScript prints them, arrays joined by commas (null elements empty), objects as
    /// "[object Object]".
    /// </summary>
    public static string ToJsString(JsonNode? v) => v switch
    {
        null => "null",
        JsonArray a => string.Join(",", a.Select(e => e is null ? "" : ToJsString(e))),
        JsonObject => "[object Object]",
        JsonValue x => x.GetValueKind() switch
        {
            JsonValueKind.String => x.GetValue<string>(),
            JsonValueKind.Number => JsNumber.ToString(NumberOf(x)),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => "null",
        },
        _ => "null",
    };

    /// <summary>
    /// <c>Number(v)</c>; JSON null gives 0 (<c>undefined</c> would give NaN: callers that can see a missing value say so).
    /// </summary>
    public static double ToNumber(JsonNode? v) => v switch
    {
        null => 0,
        JsonArray or JsonObject => v is JsonObject ? double.NaN : StringToNumber(ToJsString(v)),
        JsonValue x => x.GetValueKind() switch
        {
            JsonValueKind.Number => NumberOf(x),
            JsonValueKind.String => StringToNumber(x.GetValue<string>()),
            JsonValueKind.True => 1,
            JsonValueKind.False => 0,
            _ => 0,
        },
        _ => double.NaN,
    };

    /// <summary>
    /// ECMAScript StringToNumber: trimmed, empty is 0, decimal or 0x/0o/0b integers or (signed) Infinity, anything else NaN.
    /// </summary>
    public static double StringToNumber(string s)
    {
        s = JsString.Trim(s);
        if (s.Length == 0) return 0;
        if (s is "Infinity" or "+Infinity") return double.PositiveInfinity;
        if (s == "-Infinity") return double.NegativeInfinity;
        if (s.Length > 2 && s[0] == '0' && char.ToLowerInvariant(s[1]) is 'x' or 'o' or 'b')
        {
            int radix = char.ToLowerInvariant(s[1]) switch { 'x' => 16, 'o' => 8, _ => 2 };
            double n = 0;
            foreach (char c in s[2..])
            {
                int digit = c switch
                {
                    >= '0' and <= '9' => c - '0',
                    >= 'a' and <= 'z' => c - 'a' + 10,
                    >= 'A' and <= 'Z' => c - 'A' + 10,
                    _ => 99,
                };
                if (digit >= radix) return double.NaN;
                n = n * radix + digit;
            }
            return n;
        }
        return DecimalLiteral.IsMatch(s) ? double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture) : double.NaN;
    }

    static double NumberOf(JsonValue x)
    {
        if (x.TryGetValue(out double d)) return d;
        if (x.TryGetValue(out JsonElement e)) return e.GetDouble();
        if (x.TryGetValue(out int i)) return i;
        if (x.TryGetValue(out long l)) return l;
        return double.Parse(x.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
