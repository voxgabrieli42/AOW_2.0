using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArtOfWar.Core.Hosting;

/// <summary>
/// How a game hosts the strategic world (a mod's <c>data/artofwar.json</c>): which world, how fast it runs against the game's clock and where
/// its map lies on the game's.
/// </summary>
public sealed record HostSettings
{
    /// <summary>
    /// The strategic world's seed; 0 takes it from the game world's own seed, so each new game gets a world of its own.
    /// </summary>
    public double Seed { get; init; }

    /// <summary>
    /// Places on the strategic map (the Node server's default: 120).
    /// </summary>
    public int Sites { get; init; } = 120;

    /// <summary>
    /// Nations at the start (the Node server's default: 6).
    /// </summary>
    public int StartFactions { get; init; } = 6;

    /// <summary>
    /// Strategic days per game hour. One is a day about every 109 seconds at the game's normal speed; the Node server runs 6 a second.
    /// </summary>
    public double DaysPerGameHour { get; init; } = 1;

    /// <summary>
    /// Strategic days run at most in one game tick while the world catches up with the clock, so a long jump never stalls the game.
    /// </summary>
    public int MaxDaysPerTick { get; init; } = 1;

    /// <summary>
    /// The fraction of each edge of the game's world map the strategic map leaves out.
    /// </summary>
    public double MapInset { get; init; }

    /// <summary>
    /// Events shown on screen as they happen (the others are kept in the news).
    /// </summary>
    public IReadOnlyList<string> Notices { get; init; } =
        ["war", "peace", "empire", "empire_fell", "collapse", "civil_war", "secession", "succession", "captured", "razed", "battle_end", "player_faction", "challenge", "duel", "duel_foul", "revolt", "trespass", "treachery"];

    /// <summary>
    /// The events shown on screen when the nations live in a strategic server (<see cref="StrategicView.Served"/>), the weightiest first. Its days run
    /// many times faster than a game's own, so of all there are since the last one only the weightiest is shown, every <see cref="ServedEvery"/> seconds.
    /// </summary>
    public IReadOnlyList<string> ServedNotices { get; init; } = ["empire", "empire_fell", "collapse", "civil_war", "secession", "player_faction", "war", "peace"];

    /// <summary>
    /// Seconds between two of <see cref="ServedNotices"/>.
    /// </summary>
    public double ServedEvery { get; init; } = 120;

    /// <summary>
    /// The latest events a view carries.
    /// </summary>
    public int News { get; init; } = 40;

    /// <summary>
    /// In the game's towns (docs/mechanics/CITIES.md "In the game"): the SQUAD_TEMPLATE whose leader stands in a town as its magistrate, under the
    /// magistrate's own name, in the town's faction. Kenshi's "Civilian solo"; empty, nobody stands there, and those who did leave.
    /// </summary>
    public string MagistrateSquad { get; init; } = "1122-gamedata.base";

    /// <summary>
    /// The BUILDING that stands in a town for each archers' tower of the place. Kenshi's "Mounted Crossbow"; empty, none is raised any more
    /// (those that stand stay: without the id they are not known for ours).
    /// </summary>
    public string TowerBuilding { get; init; } = "2881-gamedata.base";

    /// <summary>
    /// The BUILDING that stands in a town for each harpoon turret of the place. Kenshi's "Harpoon Turret"; empty, none is raised any more.
    /// </summary>
    public string TurretBuilding { get; init; } = "2870-gamedata.base";

    /// <summary>
    /// Horses (docs/mechanics/HORSES.md "In the game"): the SQUAD_TEMPLATEs that are wild herds of horses, by how their ids begin (the Combat Mode mod's
    /// "aow_wild_horse_herd" and its "_few" and "_many"). Where the game's biomes hold such herds among their roaming squads, the land round
    /// each town carries horses by its biome's share of them, in place of the terrain the strategic world made up; empty, or with no such
    /// herd anywhere, the terrain decides.
    /// </summary>
    public string HerdSquads { get; init; } = "aow_wild_horse_herd";

    /// <summary>
    /// The share of a biome's roaming squads that are herds on the best land (the Combat Mode mod's <c>shareAtBest</c>): a biome with that
    /// share or more carries all the horses a place can have, one with half of it half as many.
    /// </summary>
    public double HerdShareAtBest { get; init; } = 0.3;

    /// <summary>
    /// The Red Caravaneer in person (docs/mechanics/TRADE.md "In the world").
    /// </summary>
    public CaravaneerSettings Caravaneer { get; init; } = new();

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>
    /// The settings of a file; a missing file gives the defaults. An unknown field or a value out of range is an error, not silently ignored.
    /// </summary>
    public static HostSettings Load(string file) => File.Exists(file) ? Parse(File.ReadAllText(file)) : new HostSettings();

    public static HostSettings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<HostSettings>(json, Options) ?? new HostSettings();
        s.Check();
        return s;
    }

    void Check()
    {
        static void Need(bool ok, string what)
        {
            if (!ok) throw new InvalidDataException($"artofwar settings: {what}");
        }
        Need(double.IsFinite(Seed) && Seed >= 0 && Seed <= uint.MaxValue, "seed must be a whole number from 0 to 4294967295");
        Need(Seed == Math.Floor(Seed), "seed must be a whole number from 0 to 4294967295");
        Need(Sites is >= 12 and <= 2000, "sites must be 12 to 2000");
        Need(StartFactions >= 1 && StartFactions <= Sites / 2, "startFactions must be at least 1 and at most half the sites");
        Need(double.IsFinite(DaysPerGameHour) && DaysPerGameHour > 0 && DaysPerGameHour <= 100, "daysPerGameHour must be above 0 and at most 100");
        Need(MaxDaysPerTick is >= 1 and <= 50, "maxDaysPerTick must be 1 to 50");
        Need(double.IsFinite(MapInset) && MapInset is >= 0 and < 0.5, "mapInset must be at least 0 and below 0.5");
        Need(News is >= 0 and <= 500, "news must be 0 to 500");
        Need(Notices is not null && Notices.All(n => !string.IsNullOrWhiteSpace(n)), "notices must be a list of event types");
        Need(ServedNotices is not null && ServedNotices.All(n => !string.IsNullOrWhiteSpace(n)), "servedNotices must be a list of event types");
        Need(double.IsFinite(ServedEvery) && ServedEvery is >= 0 and <= 86400, "servedEvery must be 0 to 86400 seconds");
        foreach (var (key, id) in new[] { ("magistrateSquad", MagistrateSquad), ("towerBuilding", TowerBuilding), ("turretBuilding", TurretBuilding), ("herdSquads", HerdSquads) })
            Need(id is not null && id.Length <= 200 && id == id.Trim(), $"{key} must be a record's id, or empty for none");
        Need(double.IsFinite(HerdShareAtBest) && HerdShareAtBest is > 0 and <= 1, "herdShareAtBest must be above 0 and at most 1");
        Need(Caravaneer is not null, "caravaneer must be an object");
        Caravaneer!.Check(Need);
    }
}
