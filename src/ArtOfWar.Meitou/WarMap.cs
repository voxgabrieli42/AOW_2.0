using System.Numerics;
using ArtOfWar.Core.Hosting;
using Meitou.Game.Ui;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The strategic world on the game's world map (Overview's Map tab): every place in its nation's colour, the armies and the battles being fought,
/// with names from the first zoom level and the details in their tooltips. Read from the snapshot on the host's thread.
/// </summary>
sealed class WarMap(string id) : IUiExtension
{
    /// <summary>
    /// Half the game world's width in units: the map spans -147456 to 147456 on X and Z (Meitou's <c>WorldMap.MapExtent</c>).
    /// </summary>
    const float MapExtent = 147456;

    static readonly Vector4 Unowned = new(0.62f, 0.6f, 0.56f, 0.85f), Battle = new(0.95f, 0.18f, 0.12f, 1);

    StrategicView? _shown;
    List<UiMapMarker> _markers = [];

    public string Id => id;

    public void Register(UiRegistration registration) => registration.AddMapMarkers(Markers);

    IEnumerable<UiMapMarker> Markers(UiMapContext map)
    {
        var view = map.Snapshot.Extra<StrategicView>();
        if (view is null) return [];
        if (!ReferenceEquals(view, _shown)) (_shown, _markers) = (view, Make(view)); // a view changes once a strategic day
        return _markers;
    }

    internal static List<UiMapMarker> Make(StrategicView v)
    {
        var markers = new List<UiMapMarker>(v.Places.Count + v.Armies.Count + v.Battles.Count);
        foreach (var p in v.Places)
        {
            var nation = v.Nation(p.Owner);
            string group = p.Tier switch { "city" or "town" => "Town", "village" => "Village", "outpost" => "Outpost", _ => "SmallPlace" };
            float scale = p.Tier == "city" ? 1.3f : p.Capital ? 1.15f : 1;
            var rows = new List<string> { $"Nation\t{nation?.Name ?? "nobody"}", $"Size\t{p.Tier}", $"People\t{Math.Round(p.People)}", $"Garrison\t{Math.Round(p.Garrison)}", $"Ground\t{p.Terrain}" };
            if (p.Capital) rows.Add("Capital\tyes");
            if (p.Colony is not null) rows.Add($"Colony\t{p.Colony}");
            if (p.Besieged) rows.Add("Under siege\tyes");
            markers.Add(new UiMapMarker(At(p.MapX, p.MapY), group, nation is null ? Unowned : Tint(nation), p.Name, string.Join('\n', rows), 0, scale));
        }
        foreach (var a in v.Armies)
        {
            var nation = v.Nation(a.Faction);
            string group = a.Mission is "march" or "attack" or "return" ? "Movement" : "Camp";
            string tooltip = $"Nation\t{nation?.Name ?? "?"}\nTroops\t{Math.Round(a.Troops)}\nMorale\t{Math.Round(a.Morale)}\nOrders\t{a.Mission}" + (a.InBattle ? "\nIn battle\tyes" : "");
            markers.Add(new UiMapMarker(At(a.MapX, a.MapY), group, nation is null ? Unowned : Tint(nation), a.Name, tooltip, 1, 0.8f));
        }
        foreach (var b in v.Battles)
        {
            string sides = string.Join(" against ", b.Sides.Select(f => v.Nation(f)?.Name ?? "?"));
            markers.Add(new UiMapMarker(At(b.MapX, b.MapY), "NewDiscovered", Battle, "Battle", $"Battle\t{sides}\nSince day\t{b.Start}\nStage\t{b.Stage}", 0, 1.2f));
        }
        return markers;
    }

    static Vector2 At(double mapX, double mapY) => new((float)(mapX * 2 - 1) * MapExtent, (float)(mapY * 2 - 1) * MapExtent);

    static Vector4 Tint(NationView n) => new((float)n.Colour.R, (float)n.Colour.G, (float)n.Colour.B, 1);
}
