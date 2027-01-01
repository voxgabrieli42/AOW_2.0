using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// Reads what the server told as JSON. Every reading checks the kind, so odd data only leaves a gap.
/// </summary>
static class Told
{
    public static JsonElement At(this JsonElement of, string name) => of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var v) ? v : default;

    public static JsonElement At(this JsonElement? of, string name) => of is { } e ? e.At(name) : default;

    public static IEnumerable<JsonElement> List(this JsonElement of, string name) => of.At(name) is { ValueKind: JsonValueKind.Array } l ? l.EnumerateArray() : [];

    public static IEnumerable<JsonElement> List(this JsonElement? of, string name) => of is { } e ? e.List(name) : [];

    public static double Amount(this JsonElement of, string name) => of.At(name) is { ValueKind: JsonValueKind.Number } n && n.TryGetDouble(out double d) && double.IsFinite(d) ? d : 0;

    public static int? Whole(this JsonElement of, string name) => of.At(name).ValueKind == JsonValueKind.Number ? (int)Math.Clamp(Math.Round(of.Amount(name)), int.MinValue, int.MaxValue) : null;

    public static int Num(this JsonElement of, string name) => of.Whole(name) ?? 0;

    /// <summary>The <c>id</c>, or -1.</summary>
    public static int Id(this JsonElement of) => of.Whole("id") ?? -1;

    public static string Str(this JsonElement of, string name) => of.At(name) is { ValueKind: JsonValueKind.String } s ? s.GetString() ?? "" : "";

    public static bool Is(this JsonElement of, string name) => of.At(name).ValueKind == JsonValueKind.True;

    /// <summary>Whether something is there: not null, not an empty text, not false.</summary>
    public static bool Has(this JsonElement of, string name) => of.At(name) switch
    {
        { ValueKind: JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False } => false,
        { ValueKind: JsonValueKind.String } s => s.GetString() is { Length: > 0 },
        _ => true,
    };

    public static bool IsObject(this JsonElement of) => of.ValueKind == JsonValueKind.Object;

    public static string N(double v) => Math.Round(v).ToString("N0", CultureInfo.InvariantCulture);

    public static string Cats(double v) => $"{N(v)} cats";

    /// <summary>
    /// An order as the server takes it.
    /// </summary>
    public static JsonObject Order(string type, params (string Key, object? Value)[] fields)
    {
        var o = new JsonObject { ["type"] = type };
        foreach (var (k, v) in fields) Put(o, k, v);
        return o;
    }

    public static void Put(JsonObject o, string key, object? value) => o[key] = value switch
    {
        null => null,
        int i => JsonValue.Create(i),
        bool b => JsonValue.Create(b),
        string s => JsonValue.Create(s),
        _ => throw new ArgumentException($"no value of an order: {value.GetType()}", nameof(value)),
    };
}
