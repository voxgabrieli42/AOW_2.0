using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Hosting;

/// <summary>
/// The strategic server's public map (GET /v1/map, strategic-server/src/mapapi.js) as the view a game shows, for a game server whose nations live in
/// that server: the same nations, places, armies and battles the players see in the desktop client. The map does not say everything a world of our
/// own knows (a place's people, its colony): what it leaves out stays unknown.
/// </summary>
public static class MapDocument
{
    /// <summary>
    /// Half the width of Kenshi's world in its units: the game's world map spans this much to each side (Meitou's <c>WorldMap.MapExtent</c>).
    /// </summary>
    internal const double Extent = 147456;

    static readonly string[] Tiers = ["camp", "outpost", "village", "town", "city"];

    /// <summary>
    /// The view in a map document. Something else throws <see cref="InvalidDataException"/>.
    /// </summary>
    /// <param name="json">The document, in UTF-8.</param>
    /// <param name="news">The latest events the view keeps.</param>
    /// <param name="epoch">Which world it is, <see cref="StrategicView.Epoch"/>.</param>
    public static StrategicView Read(ReadOnlyMemory<byte> json, int news = 40, int epoch = 0)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Read(document.RootElement, news, epoch);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
        {
            throw new InvalidDataException($"not the map of an Art of War server: {e.Message}", e);
        }
    }

    static StrategicView Read(JsonElement map, int news, int epoch)
    {
        double size = map.GetProperty("size").GetDouble();
        var game = map.TryGetProperty("game", out var g) && g.ValueKind == JsonValueKind.Object ? g : (JsonElement?)null;
        double Along(double at, string low, string high)
        {
            double part = size > 0 ? Math.Clamp(at / size, 0, 1) : 0.5;
            if (game is not { } bounds) return part;
            double from = bounds.GetProperty(low).GetDouble(), to = bounds.GetProperty(high).GetDouble();
            return Math.Clamp(((from + part * (to - from)) / Extent + 1) / 2, 0, 1);
        }
        (double X, double Y) Point(JsonElement at) => (Along(at.GetProperty("x").GetDouble(), "minX", "maxX"), Along(at.GetProperty("y").GetDouble(), "minZ", "maxZ"));

        var nations = new List<NationView>();
        var capitals = new HashSet<int>();
        foreach (var f in map.GetProperty("factions").EnumerateArray())
        {
            if (Number(f, "capital") is int capital) capitals.Add(capital);
            nations.Add(new NationView(f.GetProperty("id").GetInt32(), Text(f, "name") ?? "?", f.TryGetProperty("ruler", out var ruler) ? Text(ruler, "name") ?? "" : "",
                Text(f, "kind") ?? "npc", Text(f, "rank") == "empire", f.TryGetProperty("open", out var open) && open.ValueKind == JsonValueKind.True,
                Number(f, "places") ?? 0, 0, Number(f, "cats") ?? 0, Number(f, "cohesion") ?? 0, Number(f, "capital") ?? -1, Number(f, "lord"), Colour(Text(f, "colour"))) { Standing = StandingOf(f), Banner = f.TryGetProperty("banner", out var banner) && banner.ValueKind == JsonValueKind.Object ? Banners.Read(JsonObject.Create(banner)) : null });
        }

        var armies = new List<ArmyView>();
        var besieged = new HashSet<int>();
        var open_ = map.GetProperty("battles").EnumerateArray().Where(b => !b.TryGetProperty("result", out var r) || r.ValueKind == JsonValueKind.Null).ToList();
        var fighting = open_.SelectMany(b => Sides(b).Select(side => (Site: b.GetProperty("site").GetInt32(), Side: side))).ToHashSet();
        var names = nations.ToDictionary(n => n.Id, n => n.Name);
        foreach (var a in map.GetProperty("assets").EnumerateArray().Where(a => Text(a, "kind") == "army"))
        {
            int faction = a.GetProperty("faction").GetInt32(), site = a.GetProperty("site").GetInt32();
            string id = Text(a, "id") ?? "", mission = Text(a, "mission") ?? "idle", unit = Text(a, "unit") ?? "army";
            var (x, y) = Point(a);
            if (mission == "siege") besieged.Add(site);
            armies.Add(new ArmyView(int.TryParse(id.AsSpan(id.LastIndexOf('-') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0, faction,
                Text(a, "general") is { Length: > 0 } general ? $"{general}'s {unit}" : $"{names.GetValueOrDefault(faction, "?")}, a {unit}", x, y, site, null,
                a.GetProperty("troops").GetDouble(), Number(a, "morale") ?? 0, mission, fighting.Contains((site, faction))));
        }

        var places = new List<PlaceView>();
        foreach (var s in map.GetProperty("sites").EnumerateArray())
        {
            int id = s.GetProperty("id").GetInt32(), tier = Number(s, "tier") ?? 0;
            var (x, y) = Point(s);
            places.Add(new PlaceView(id, Text(s, "name") ?? $"Place {id}", x, y, Tiers[Math.Clamp(tier, 0, Tiers.Length - 1)], Number(s, "owner"), capitals.Contains(id), null,
                Number(s, "garrison") ?? 0, Text(s, "terrain") ?? "", null, besieged.Contains(id)));
        }
        var where = places.ToDictionary(p => p.Id);

        var battles = open_.Where(b => where.ContainsKey(b.GetProperty("site").GetInt32())).Select(b =>
        {
            var place = where[b.GetProperty("site").GetInt32()];
            return new BattleView(b.GetProperty("id").GetInt32(), place.Id, place.MapX, place.MapY, Text(b, "stage") ?? "", [.. Sides(b)], Number(b, "start") ?? 0);
        }).ToList();

        var latest = map.GetProperty("events").EnumerateArray().Take(news).Select(e => new NewsView(e.GetProperty("id").GetInt32(), Number(e, "day") ?? 0, Text(e, "type") ?? "",
            Text(e, "category") ?? "", Text(e, "title") ?? "", e.TryGetProperty("factions", out var f) && f.GetArrayLength() > 0 ? f[0].GetInt32() : null, Number(e, "site"))).ToList();
        latest.Reverse(); // the document has the newest first

        return new StrategicView(epoch, map.GetProperty("day").GetInt32(), nations, places, armies, battles, latest, map.GetProperty("seq").GetInt32(),
            map.GetProperty("wars").GetArrayLength(), map.GetProperty("alliances").GetArrayLength(), Served: true);
    }

    static NationStanding StandingOf(JsonElement f)
    {
        var power = f.TryGetProperty("power", out var p) && p.ValueKind == JsonValueKind.Object ? p : (JsonElement?)null;
        int Part(string name) => power is { } o ? Number(o, name) ?? 0 : 0;
        List<int> Ids(string name) => f.TryGetProperty(name, out var l) && l.ValueKind == JsonValueKind.Array ? [.. l.EnumerateArray().Select(x => x.GetInt32())] : [];
        return new NationStanding(Number(f, "score") ?? 0, Part("military"), Part("territory"), Part("economy"), Part("diplomacy"), Part("trade"), Number(f, "troops") ?? 0, Ids("allies"), Ids("wars"));
    }

    static IEnumerable<int> Sides(JsonElement battle) => battle.GetProperty("sides").EnumerateArray().Select(s => s.GetProperty("faction").GetInt32());

    static string? Text(JsonElement of, string name) => of.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static int? Number(JsonElement of, string name) => of.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Clamp(v.GetDouble(), int.MinValue, int.MaxValue) : null;

    /// <summary>
    /// <c>#rrggbb</c> as red, green and blue from 0 to 1; anything else is grey.
    /// </summary>
    static (double R, double G, double B) Colour(string? hex) =>
        hex is { Length: 7 } && hex[0] == '#' && int.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int c)
            ? ((c >> 16 & 255) / 255.0, (c >> 8 & 255) / 255.0, (c & 255) / 255.0) : (0.6, 0.6, 0.6);
}
