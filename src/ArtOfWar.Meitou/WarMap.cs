using System.Numerics;
using ArtOfWar.Core.Hosting;
using Meitou.Game.Ui;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The strategic world on the game's world map (Overview's Map tab): the nations' borders, every place in its nation's colour, the armies and the battles being fought,
/// with names from the first zoom level and the details in their tooltips. Read from the snapshot on the host's thread.
/// </summary>
sealed class WarMap(string id) : IUiExtension
{
    /// <summary>
    /// Half the game world's width in units: the map spans -147456 to 147456 on X and Z (Meitou's <c>WorldMap.MapExtent</c>).
    /// </summary>
    internal const float MapExtent = 147456;

    /// <summary>
    /// How far above its place an army stands, and each further nation's above that: clear of the place's picture and of the names under both.
    /// </summary>
    const float ArmyAbove = 4800, NextAbove = 3000;

    /// <summary>
    /// A border point's size: 4 pixels on the whole map, 8 closer in.
    /// </summary>
    const float FarPoint = 0.24f, NearPoint = 0.3f;

    static readonly Vector4 Unowned = new(0.62f, 0.6f, 0.56f, 0.85f), Battle = new(0.95f, 0.18f, 0.12f, 1);

    StrategicView? _shown;
    List<UiMapMarker> _markers = [], _far = [], _near = [];
    Borders? _borders;
    int?[] _owners = [];
    Vector2[] _places = [];

    public string Id => id;

    public void Register(UiRegistration registration)
    {
        registration.AddMapMarkers(Markers);
        registration.AddMapMarkerFilter(Others);
    }

    /// <summary>
    /// The game's own mark of a town is left out where ours stands.
    /// </summary>
    Vector4? Others(UiMapMarkerAsk mark) => mark.Kind == UiMapMarkerKind.Place && Array.Exists(_places, p => Vector2.DistanceSquared(p, mark.At) < 200 * 200) ? null : mark.Colour;

    IEnumerable<UiMapMarker> Markers(UiMapContext map)
    {
        var view = map.Snapshot.Extra<StrategicView>();
        if (view is null)
        {
            (_shown, _places) = (null, []);
            return [];
        }
        if (!ReferenceEquals(view, _shown)) // a view changes once a strategic day
        {
            (_shown, _markers) = (view, Make(view));
            _places = [.. view.Places.Select(p => At(p.MapX, p.MapY))];
            Draw(view);
        }
        return (map.Level == 0 ? _far : _near).Concat(_markers);
    }

    /// <summary>
    /// The borders, again only after a place changed hands.
    /// </summary>
    void Draw(StrategicView view)
    {
        var borders = Borders.Between(view.Places, _borders);
        int?[] owners = [.. view.Places.Select(p => view.Nation(p.Owner) is null ? null : p.Owner)];
        if (ReferenceEquals(borders, _borders) && owners.AsSpan().SequenceEqual(_owners)) return;

        (_borders, _owners) = (borders, owners);
        var points = borders.Points(owners);
        _near = [.. points.Select(p => new UiMapMarker(At(p.X, p.Y), "", Tint(view.Nation(p.Nation)!), null, null, 0, NearPoint) { Image = "border.png" })];
        _far = [.. _near.Where((_, i) => !points[i].Fine).Select(m => m with { Scale = FarPoint })];
    }

    internal static List<UiMapMarker> Make(StrategicView v)
    {
        var markers = new List<UiMapMarker>(v.Places.Count + v.Armies.Count + v.Battles.Count);
        foreach (var p in v.Places)
        {
            var nation = v.Nation(p.Owner);
            string group = p.Tier switch { "city" or "town" => "Town", "village" => "Village", "outpost" => "Outpost", _ => "SmallPlace" };
            float scale = p.Tier == "city" || p.Capital ? 0.85f : 0.65f; // a hundred and twenty of them share the whole map
            var rows = new List<string> { $"Nation\t{nation?.Name ?? "nobody"}", $"Size\t{p.Tier}", $"Garrison\t{Math.Round(p.Garrison)}", $"Ground\t{p.Terrain}" };
            if (p.People is { } people) rows.Insert(2, $"People\t{Math.Round(people)}");
            if (p.Capital) rows.Add("Capital\tyes");
            if (p.Colony is not null) rows.Add($"Colony\t{p.Colony}");
            if (p.Besieged) rows.Add("Under siege\tyes");
            markers.Add(new UiMapMarker(At(p.MapX, p.MapY), group, nation is null ? Unowned : Tint(nation), p.Name, string.Join('\n', rows), 0, scale));
        }
        foreach (var here in v.Armies.GroupBy(a => (a.MapX, a.MapY)))
        {
            float above = ArmyAbove;
            foreach (var camp in here.GroupBy(a => a.Faction)) // one mark for what a nation has there: a capital may have a dozen companies
            {
                var nation = v.Nation(camp.Key);
                var armies = camp.OrderByDescending(a => a.Troops).ToList();
                string group = armies.Any(a => a.Mission is "march" or "attack" or "return") ? "Movement" : "Camp";
                var rows = new List<string> { $"Nation\t{nation?.Name ?? "?"}" };
                foreach (var a in armies.Take(6)) rows.Add($"{a.Name}\t{Math.Round(a.Troops)} troops, morale {Math.Round(a.Morale)}, {(a.InBattle ? "in battle" : a.Mission)}");
                if (armies.Count > 6) rows.Add($"And more\t{armies.Count - 6}");
                var at = At(here.Key.MapX, here.Key.MapY) - new Vector2(0, above);
                markers.Add(new UiMapMarker(at, group, nation is null ? Unowned : Tint(nation), armies.Count == 1 ? armies[0].Name : $"{armies.Count} armies", string.Join('\n', rows), 1, 0.8f));
                above += NextAbove;
            }
        }
        foreach (var b in v.Battles) // around its place, whose name stays readable
        {
            string sides = string.Join(" against ", b.Sides.Select(f => v.Nation(f)?.Name ?? "?"));
            markers.Add(new UiMapMarker(At(b.MapX, b.MapY), "NewDiscovered", Battle, null, $"Battle\t{sides}\nSince day\t{b.Start}\nStage\t{b.Stage}", 0, 1.2f));
        }
        return markers;
    }

    static Vector2 At(double mapX, double mapY) => new((float)(mapX * 2 - 1) * MapExtent, (float)(mapY * 2 - 1) * MapExtent);

    static Vector4 Tint(NationView n) => new((float)n.Colour.R, (float)n.Colour.G, (float)n.Colour.B, 1);
}
