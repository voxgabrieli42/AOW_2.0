namespace ArtOfWar.Core.Hosting;

/// <summary>
/// What a game shows of the strategic world on one day, made on the thread that runs it and read on any other: nothing in it changes after
/// it is made. Map points are fractions of the game's world map (0 to 1 on each axis, the map's own orientation), already inset.
/// </summary>
/// <param name="Epoch">Changes whenever the host's world is another one (made, or loaded from a save), so a reader knows the news is not a
/// continuation of what it saw.</param>
/// <param name="Served">Made from a strategic server's map (<see cref="MapDocument"/>), where the days run by the server's clock and not the game's.</param>
public sealed record StrategicView(int Epoch, int Day, IReadOnlyList<NationView> Nations, IReadOnlyList<PlaceView> Places, IReadOnlyList<ArmyView> Armies,
    IReadOnlyList<BattleView> Battles, IReadOnlyList<NewsView> News, int LastSeq, int Wars, int Alliances, bool Served = false)
{
    public NationView? Nation(int? id) => id is int i ? Nations.FirstOrDefault(n => n.Id == i) : null;
}

/// <param name="Colour">The nation's colour on the map: red, green and blue from 0 to 1.</param>
public sealed record NationView(int Id, string Name, string Leader, string Kind, bool Empire, bool Ai, int Places, int Members, double Treasury,
    double Cohesion, int Capital, int? Lord, (double R, double G, double B) Colour)
{
    /// <summary>
    /// How it stands among the nations, as the public map tells it.
    /// </summary>
    public NationStanding Standing { get; init; } = NationStanding.None;

    /// <summary>The banner its founder chose; null: none (<see cref="Desk.BannerFace"/> says what such a nation flies).</summary>
    public Banner? Banner { get; init; }
}

/// <summary>
/// A nation's power (at most 1000: 300 of arms, 250 of land, 200 of wealth, 150 of diplomacy, 100 of trade, each against the strongest of the day), its
/// troops, and whom it is allied and at war with.
/// </summary>
public sealed record NationStanding(int Score, int Military, int Territory, int Economy, int Diplomacy, int Trade, int Troops, IReadOnlyList<int> Allies, IReadOnlyList<int> Wars)
{
    public static readonly NationStanding None = new(0, 0, 0, 0, 0, 0, 0, [], []);

    public bool Equals(NationStanding? o) => o is not null && (Score, Military, Territory, Economy, Diplomacy, Trade, Troops) == (o.Score, o.Military, o.Territory, o.Economy, o.Diplomacy, o.Trade, o.Troops)
        && Allies.SequenceEqual(o.Allies) && Wars.SequenceEqual(o.Wars);

    public override int GetHashCode() => HashCode.Combine(Score, Military, Territory, Economy, Diplomacy, Trade, Troops);
}

/// <param name="Tier">The settlement's size: camp, outpost, village, town or city.</param>
/// <param name="People">Null when it is not told: a strategic server's map leaves it out.</param>
public sealed record PlaceView(int Id, string Name, double MapX, double MapY, string Tier, int? Owner, bool Capital, double? People, double Garrison,
    string Terrain, string? Colony, bool Besieged);

/// <param name="Mission">What the army is doing (the strategic world's word: idle, march, siege, raid...).</param>
public sealed record ArmyView(int Id, int Faction, string Name, double MapX, double MapY, int Site, int? Next, double Troops, double Morale,
    string Mission, bool InBattle);

public sealed record BattleView(int Id, int Site, double MapX, double MapY, string Stage, IReadOnlyList<int> Sides, int Start);

public sealed record NewsView(int Seq, int Day, string Type, string Category, string Text, int? Faction, int? Site);
