// The horse census: what a server writes, when asked, of the horses of its world, for whoever keeps it and wants to know where horses live and how
// they do. Set AOW_HORSE_CENSUS to a file's path in the server's environment: every ten seconds the file says which zones are loaded, how horses
// do in every biome of the map (the data the herds are spread by), every squad with horses in the world, loaded or not, and every horse of the
// loaded world with its age, speed, strength, fear, battles and the game's own stats, whose it is and who keeps it, and everybody about who has the
// horse trainer's trade. The rows are plain values; Sim/Horses.cs reads them from the game.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// How horses do in one biome group of the map, as the game's merged data has it.
/// </summary>
/// <param name="Land">None, Few, Some or Many (<see cref="Rules.HorseLand"/>).</param>
/// <param name="HerdWeight">The weight of the wild herd among the biome's roaming squads in the game's data, 0 with none.</param>
/// <param name="Weights">The sum of the weights of all its roaming squads, the herd's included.</param>
/// <param name="SpawnAmount">Its <c>homeless spawn amount</c>: about how many roaming squads each of its zones holds.</param>
/// <param name="ZoneNames">Which of the map's 64 x 64 zones are this biome's.</param>
/// <param name="OtherSquads">How many kinds of roaming squad it has besides the herd.</param>
public sealed record CensusBiome(string Name, string Land, float Suitability, int HerdWeight, int Weights, float SpawnAmount, IReadOnlyList<string> ZoneNames, int OtherSquads)
{
    /// <summary>
    /// How many zones are this biome's.
    /// </summary>
    public int Zones => ZoneNames.Count;

    /// <summary>
    /// The share of this land's roaming squads that are herds.
    /// </summary>
    public float HerdShare => HorseCensus.Round(Weights > 0 ? HerdWeight / (float)Weights : 0);
}

/// <summary>
/// A squad with horses, loaded or not: a wild herd, the horse traders, or a caravan that leads horses.
/// </summary>
/// <param name="Kind">"wild", "stable", "caravan", "trainer" or "string" (<see cref="HorseConfig.SquadKind"/>); "army" a squad the game marks as
/// roaming military that has horses with it, "other" any other squad with horses.</param>
/// <param name="Members">Everybody in it: of a herd, its horses; of the others, people and animals together.</param>
public sealed record CensusSquad(string Kind, string Template, string Zone, string Biome, string Faction, int Members, bool Loaded);

/// <summary>
/// One horse of the loaded world.
/// </summary>
/// <param name="Wild">It is Wildlife's: nobody's.</param>
/// <param name="Squad">Its squad's template.</param>
/// <param name="Speed">Its speed, strength and fear as the mod works them out (1 a grown average horse).</param>
/// <param name="Athletics">The game's own stats of the animal, with the mod's changes.</param>
/// <param name="Keeper">The trainer who broke it in and keeps it, as that character's id while they are in the world; empty for a horse nobody keeps.</param>
/// <param name="Rider">Who sits on it now, as that character's id; empty for a horse nobody rides.</param>
public sealed record CensusHorse(string Id, string Name, string Zone, string Biome, string Faction, bool Wild, string Squad, float Age, string AgeWord,
    float Speed, float Strength, float Fear, float Seasoned, float Battles, float Panic, float Athletics, float StrengthStat, float Toughness, bool Alive,
    string Keeper = "", string Rider = "");

/// <summary>
/// Somebody of the loaded world who has the horse trainer's trade: who may break in a wild horse.
/// </summary>
/// <param name="BeastTaming">Their Beast Taming, at the trade's level or over it.</param>
/// <param name="Player">A player's character; the others go about the trade themselves.</param>
/// <param name="Taming">The horse they are after or calming now, as its id; empty when they are at none.</param>
public sealed record CensusTrainer(string Id, string Name, string Zone, string Biome, string Faction, float BeastTaming, bool Player, string Taming);

/// <summary>
/// The census of one moment.
/// </summary>
/// <param name="LoadedZones">The zones whose characters are in the world now, and those asked for.</param>
/// <param name="Trainers">Everybody of the loaded world with the horse trainer's trade.</param>
/// <param name="BrokenIn">How many wild horses trainers who are no player's have broken in since this world was started or loaded.</param>
/// <param name="Mounted">How many times somebody who is no player's has got on a horse since then.</param>
public sealed record HorseCensus(long Tick, double GameHours, IReadOnlyList<string> LoadedZones, IReadOnlyList<string> RequestedZones,
    IReadOnlyList<CensusBiome> Biomes, IReadOnlyList<CensusSquad> Squads, IReadOnlyList<CensusHorse> Horses, IReadOnlyList<CensusTrainer>? Trainers = null,
    int BrokenIn = 0, int Mounted = 0)
{
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    /// <summary>
    /// The document: version 1.
    /// </summary>
    public string Json() => JsonSerializer.Serialize(
        new { V = 1, Tick, GameHours, LoadedZones, RequestedZones, Biomes, Squads, Horses, Trainers = Trainers ?? [], BrokenIn, Mounted }, Options);

    /// <summary>
    /// A figure as the census writes it: to three places; one the game could not give (not a number) is 0.
    /// </summary>
    public static float Round(float v) => float.IsFinite(v) ? MathF.Round(v, 3) : 0;

    /// <summary>
    /// A zone as the game names it: its column and row on the 64 x 64 grid.
    /// </summary>
    public static string ZoneName(int x, int y) => FormattableString.Invariant($"{x}.{y}");
}
