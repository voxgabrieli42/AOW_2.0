// Where horses can live. A horse needs something to graze and water to drink, and it does not last where the ground, the water or the rain burn.
// The game's data says all of that of every biome: how green, arid or swampy its ground is and how much water it has (the biome's resources),
// whether its ground and water are acid, and what its weather does (acid rain, sandstorms). From those comes one figure, 0 to 1: how well a herd
// lives there. Rich grassland carries many and large herds, arid scrub some, deserts and swamps a few, and acid, ash and dead lands none.
// config/horses.json overrides any default here ("habitat").
namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// A biome's climate as the game's data has it.
/// </summary>
/// <param name="Green">How green its ground is, 0 to 1 (the resources' <c>green</c>).</param>
/// <param name="Arid">How much arid scrub, 0 to 1 (<c>arid</c>).</param>
/// <param name="Swamp">How swampy, 0 to 1 (<c>swamp</c>).</param>
/// <param name="Water">How much water it has (<c>water mult</c>: 0 none, 0.2 a desert, 1 and more plenty).</param>
/// <param name="AcidGround">Whether its ground burns the feet (<c>acidic ground</c>, 0 to 1).</param>
/// <param name="AcidWater">Whether its water is acid (<c>acidic water</c>, 0 to 1).</param>
/// <param name="AcidRain">The strongest acid rain of its seasons (a weather's <c>affect strength</c>), 0 none.</param>
/// <param name="Sandstorm">The strongest sandstorm of its seasons, 0 none.</param>
public readonly record struct BiomeClimate(float Green, float Arid, float Swamp, float Water, float AcidGround = 0, float AcidWater = 0, float AcidRain = 0, float Sandstorm = 0);

/// <summary>
/// How horses do in a land.
/// </summary>
public enum HorseLand
{
    /// <summary>No horse lives there.</summary>
    None,

    /// <summary>A few small herds, seldom met.</summary>
    Few,

    /// <summary>Herds are a common sight.</summary>
    Some,

    /// <summary>Many herds, and large ones.</summary>
    Many,
}

/// <summary>
/// Every tunable figure of where horses live, with its default.
/// </summary>
public sealed record HabitatTuning
{
    // Pasture: grass counts whole, arid scrub for most of it, swamp for little.
    public float AridPasture { get; init; } = 0.6f;
    public float SwampPasture { get; init; } = 0.2f;

    // Water: a land with none carries this share of what its pasture would; with WaterEnough or more, all of it.
    public float DryLand { get; init; } = 0.25f;
    public float WaterEnough { get; init; } = 1;

    // Acid: the ground and the rain count whole, the water for this share (a horse finds a clean pool).
    public float AcidWaterShare { get; init; } = 0.6f;

    // Sandstorms: the strongest takes this share away.
    public float StormCut { get; init; } = 0.35f;

    // The classes: below Few no horse lives there.
    public float Few { get; init; } = 0.15f;
    public float Some { get; init; } = 0.3f;
    public float Many { get; init; } = 0.6f;

    // A land whose data says nothing of its climate, but where cattle roam: horses do as well there as this.
    public float Unknown { get; init; } = 0.3f;

    // Herds beside a land's other roaming squads are never more than this share of them all.
    public float MostShare { get; init; } = 0.9f;

    // The weight of a herd in a land that has no other roaming squads: it is all there is.
    public int LoneWeight { get; init; } = 10;
}

/// <summary>
/// Where horses live. Pure: no game state, so the tests run it directly on the game's own numbers.
/// </summary>
public static class HorseHabitat
{
    /// <summary>
    /// How well a herd lives in a land of climate <paramref name="c"/>, 0 to 1: its pasture, times how far its water goes, less what acid and
    /// sandstorms take.
    /// </summary>
    public static float Suitability(BiomeClimate c, HabitatTuning t)
    {
        float pasture = MathF.Max(Clamp01(c.Green), MathF.Max(t.AridPasture * Clamp01(c.Arid), t.SwampPasture * Clamp01(c.Swamp)));
        float water = t.DryLand + (1 - t.DryLand) * Clamp01(c.Water / MathF.Max(t.WaterEnough, 1e-3f));
        float acid = Clamp01(MathF.Max(c.AcidGround, MathF.Max(c.AcidRain, t.AcidWaterShare * c.AcidWater)));
        float storm = 1 - t.StormCut * Clamp01(c.Sandstorm);
        return Clamp01(pasture * water * (1 - acid) * storm);
    }

    /// <summary>
    /// The class of a land of that suitability.
    /// </summary>
    public static HorseLand Land(float suitability, HabitatTuning t) =>
        suitability >= t.Many ? HorseLand.Many : suitability >= t.Some ? HorseLand.Some : suitability >= t.Few ? HorseLand.Few : HorseLand.None;

    /// <summary>
    /// The share of a land's roaming squads that are herds: <paramref name="shareAtBest"/> where the land is best, less as it gets poorer, and
    /// none where no horse lives.
    /// </summary>
    public static float Share(float suitability, float shareAtBest, HabitatTuning t) =>
        Land(suitability, t) == HorseLand.None ? 0 : Math.Clamp(shareAtBest * suitability, 0, t.MostShare);

    /// <summary>
    /// A herd's weight among a land's roaming squads, the others weighing <paramref name="others"/> together: what gives herds their
    /// <see cref="Share"/> of them all. None where no horse lives, else at least 1; a land with no other squads has only herds.
    /// </summary>
    public static int Weight(float suitability, int others, float shareAtBest, HabitatTuning t)
    {
        float share = Share(suitability, shareAtBest, t);
        if (share <= 0) return 0;
        return others <= 0 ? Math.Max(1, t.LoneWeight) : Math.Max(1, (int)MathF.Round(others * share / (1 - share)));
    }

    /// <summary>
    /// A WEATHER's <c>affect type</c> in the game's data: what it does to those out in it.
    /// </summary>
    public const int WeatherDust = 1, WeatherAcid = 2;

    /// <summary>
    /// A biome's climate from the figures of its resources and its own, and the <paramref name="weathers"/> of all its seasons, each with its
    /// <c>affect type</c> and <c>affect strength</c>: the strongest acid rain and the strongest sandstorm count.
    /// </summary>
    public static BiomeClimate Climate(float green, float arid, float swamp, float water, float acidGround, float acidWater, IEnumerable<(int Type, float Strength)> weathers)
    {
        float rain = 0, storm = 0;
        foreach (var (type, strength) in weathers)
        {
            if (type == WeatherAcid) rain = MathF.Max(rain, strength);
            else if (type == WeatherDust) storm = MathF.Max(storm, strength);
        }
        return new BiomeClimate(green, arid, swamp, water, acidGround, acidWater, rain, storm);
    }

    static float Clamp01(float v) => Math.Clamp(v, 0, 1);
}

/// <summary>
/// How horses do in one biome group: its climate as the data has it (null: the data says nothing), how well a herd lives there, the class that
/// makes, and the herd's weight among its roaming squads with the sum of all their weights (the herd's included).
/// </summary>
/// <param name="SpawnAmount">The biome's <c>homeless spawn amount</c>: about how many roaming squads each of its zones holds.</param>
public sealed record HorseBiome(string Id, string Name, BiomeClimate? Climate, float Suitability, HorseLand Land, int HerdWeight, int Weights, float SpawnAmount)
{
    /// <summary>
    /// The share of this land's roaming squads that are herds.
    /// </summary>
    public float HerdShare => Weights > 0 ? HerdWeight / (float)Weights : 0;
}
