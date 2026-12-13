using ArtOfWar.Strategic.Js;

namespace ArtOfWar.Strategic;

/// <summary>
/// A terrain kind of world.js's TERRAINS: its defense and the ranges fertility and ore are drawn from.
/// </summary>
public sealed record Terrain(string Name, double Defense, double FertilityLo, double FertilityHi, double OreLo, double OreHi);

/// <summary>
/// A tier of world.js's TIERS: the population a site needs for it and its building slots.
/// </summary>
public sealed record Tier(string Name, double MinPop, int Slots);

/// <summary>
/// A place on the strategic map (world.js <c>generateWorld</c>'s site objects). Coordinates are map units, 0..<see cref="World.Size"/>.
/// </summary>
public sealed class Site
{
    public static readonly string[] BuildingKinds = ["farm", "housing", "mine", "market", "wall", "barracks", "temple", "fort"];

    public int Id { get; init; }

    public double X { get; init; }

    public double Y { get; init; }

    public required string Terrain { get; init; }

    public double Defense { get; init; }

    public double Fertility { get; init; }

    public double Ore { get; init; }

    public string? Name { get; set; }

    public List<int> Neighbors { get; } = [];

    public int? Owner { get; set; }

    public double Pop { get; set; }

    public int Tier { get; set; }

    public double Garrison { get; set; }

    /// <summary>
    /// Building levels by kind, in the order of <see cref="BuildingKinds"/> (a plain JavaScript object, so its keys keep insertion order).
    /// </summary>
    public JsMap<string, double> Buildings { get; } = NewBuildings();

    static JsMap<string, double> NewBuildings()
    {
        var b = new JsMap<string, double>();
        foreach (var kind in BuildingKinds) b.Set(kind, 0);
        return b;
    }
}

/// <summary>
/// The strategic world (world.js <c>generateWorld</c>'s return value). It grows a field for each module as that module is ported.
/// </summary>
public sealed class World
{
    public double Seed { get; init; }

    public double Size { get; init; }

    public required Rng Rng { get; init; }

    public int Tick { get; set; }

    public required List<Site> Sites { get; init; }

    public JsSet<string> UsedNames { get; init; } = new();

    public int NextFactionId { get; set; } = 1;
}
