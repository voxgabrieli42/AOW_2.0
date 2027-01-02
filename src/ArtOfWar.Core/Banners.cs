using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// A nation's banner: a field, an emblem and its colour, and an optional stripe (colours as <c>#RRGGBB</c>, upper case).
/// </summary>
public sealed record Banner(string Id, string Field, string Emblem, string Color, string? Stripe);

/// <summary>
/// What a player's own town in Kenshi must have before its people can be a nation. <paramref name="Near"/>: Kenshi units around the town.
/// </summary>
public sealed record FoundingRules(int Buildings, int People, double Near);

/// <summary>
/// Banners of the nations players found (strategic-server/src/banners.js). A few are ready made, in the spirit of Kenshi's peoples
/// and of the five phases; any other is made of the same parts. The desktop client and the plugin show them.
/// </summary>
public static class Banners
{
    public static readonly IReadOnlyList<string> Emblems = ["sun", "skull", "fist", "tower", "swords", "moon", "eye", "hiver", "wheel", "horn", "crown", "spear", "dragon", "bird", "tiger", "tortoise"];

    public static readonly IReadOnlyList<Banner> Presets =
    [
        new("dawn", "#E8E2D0", "sun", "#C9962B", "#7A5A1E"), // the faithful of the sun
        new("ashlands", "#15110F", "eye", "#C42A1E", null), // what watches from the ashes
        new("horn", "#8E2B1F", "horn", "#E9DCC0", "#3B1610"), // the horned warriors of the stone desert
        new("dust", "#B79D6B", "skull", "#2A2118", null), // those who rule the dust roads
        new("hive", "#4B2C5E", "hiver", "#E8C33A", "#2A1835"), // a hive that left its queen
        new("chains", "#5D6268", "fist", "#141414", "#A22A22"), // the ones who broke the chains
        new("cities", "#24466E", "wheel", "#EDE6D2", "#C9A23A"), // traders and noble houses
        new("spears", "#3E0E0E", "spear", "#D8B24A", null), // a warband with nothing but spears
        new("azure-dragon", "#1F4A46", "dragon", "#E8D9A8", "#C9A24A"), // the dragon of the east: wood and spring
        new("vermilion-bird", "#9C2A1A", "bird", "#F0D48A", "#3E0E0E"), // the bird of the south: fire and summer
        new("white-tiger", "#DCD5C4", "tiger", "#1F1510", "#8A6A3A"), // the tiger of the west: metal and autumn
        new("black-tortoise", "#17191E", "tortoise", "#8FA6B8", "#4A72AA"), // the tortoise of the north: water and winter
        new("yellow-earth", "#C9A24A", "crown", "#5A1E12", "#7D1A10"), // the emperor's yellow: earth, and the centre
    ];

    public static readonly FoundingRules Founding = new(3, 10, 4000);

    static readonly Regex Hex = JsRegex.Create("^#[0-9A-Fa-f]{6}$");

    /// <summary>
    /// <c>cleanBanner</c>: a preset by its id (a string, or <c>{ preset }</c>), or a banner of the player's own made of valid parts; null for
    /// anything else. Throws <see cref="JsTypeError"/> where banners.js would: a colour that is not a string but reads as one (<c>["#AABBCC"]</c>).
    /// </summary>
    public static Banner? Clean(JsonNode? b)
    {
        if (JsValue.IsString(b, out string id)) return Preset(id);
        if (b is not JsonObject o) return null;
        if (o["preset"] is { } preset) return JsValue.IsString(preset, out string p) ? Preset(p) : null;

        JsonNode? field = o["field"], color = o["color"], emblem = o["emblem"], stripe = o["stripe"];
        if (!IsHex(field ?? "") || !IsHex(color ?? "") || !JsValue.IsString(emblem, out string e) || !Emblems.Contains(e)
            || (stripe is not null && !IsHex(stripe)))
            return null;

        return new Banner("own", Upper(field), e, Upper(color), JsValue.Truthy(stripe) ? Upper(stripe) : null);
    }

    /// <summary>
    /// A banner as a world or a server's map keeps it; null when there is none or it is something else.
    /// </summary>
    public static Banner? Read(JsonNode? kept)
    {
        if (kept is not JsonObject o) return null;
        string? Text(string name) => JsValue.IsString(o[name], out string s) ? s : null;
        return Text("field") is { } field && Text("emblem") is { } emblem && Text("color") is { } color ? new Banner(Text("id") ?? "own", field, emblem, color, Text("stripe")) : null;
    }

    static Banner? Preset(string id) => Presets.FirstOrDefault(x => x.Id == id);

    static bool IsHex(JsonNode? v) => Hex.IsMatch(JsValue.ToJsString(v));

    static string Upper(JsonNode? v) =>
        JsValue.IsString(v, out string s) ? JsString.ToUpperCase(s) : throw new JsTypeError("toUpperCase is not a function");
}

/// <summary>
/// Where the JavaScript would throw a TypeError (a method called on a value that does not have it).
/// </summary>
public sealed class JsTypeError(string message) : Exception(message);
