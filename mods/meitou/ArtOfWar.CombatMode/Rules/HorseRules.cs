// Horses: each one is its own animal. Its speed, strength and fear of danger come from three things it carries: its age (the game's animal age,
// 0 a foal, 1 a grown horse, 1.5 an old one), how young it still is (a young horse is quick but skittish, an old one steady but slow) and its
// combat experience (battles it lived through). A per-horse breed roll, fixed by the horse's lasting id, makes two horses of one age differ. The
// rider's Beast Taming skill calms a frightened horse and is what tames a wild one. config/horses.json overrides any default here.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// A horse's breed: three factors near 1 that never change, rolled from its lasting id (<see cref="HorseRules.Breed"/>).
/// </summary>
public readonly record struct HorseBreed(float Speed, float Strength, float Spirit)
{
    public static HorseBreed Average { get; } = new(1, 1, 1);
}

/// <summary>
/// What a horse is now, worked out from its age, experience and breed (<see cref="HorseRules.Profile"/>).
/// </summary>
/// <param name="Speed">Multiplier on its running speed (1 a grown average horse).</param>
/// <param name="Strength">Multiplier on its strength and carrying (1 a grown average horse).</param>
/// <param name="Fear">How easily it panics: 1 an average grown horse, 1.5 a foal, under 0.4 a war-hardened one.</param>
/// <param name="Seasoned">0 to 1: how much its battles count (1 - e^(-experience / scale)).</param>
public readonly record struct HorseProfile(float Speed, float Strength, float Fear, float Seasoned);

/// <summary>
/// Every tunable horse figure, with its default.
/// </summary>
public sealed record HorseTuning
{
    // Age (the game's animal age: 0 newborn, 1 grown, 1.5 the oldest a spawn makes).
    public float AdultAge { get; init; } = 0.8f;
    public float PrimeEndAge { get; init; } = 1.15f;
    public float OldAge { get; init; } = 1.5f;

    // Speed by age: a foal is slow, a young horse (just grown) is the fastest, an old one slows down.
    public float FoalSpeed { get; init; } = 0.7f;
    public float YouthSpeedBonus { get; init; } = 0.1f;
    public float OldSpeed { get; init; } = 0.75f;

    // Strength by age: grows until grown, holds through its prime, fades a little when old.
    public float FoalStrength { get; init; } = 0.45f;
    public float OldStrength { get; init; } = 0.8f;

    // Fear by age: a foal panics at anything, a grown horse less, an old one least.
    public float FoalFear { get; init; } = 1.6f;
    public float OldFear { get; init; } = 0.85f;

    // Experience: battle points; at ExperienceScale points a horse is 63% seasoned.
    public float ExperienceScale { get; init; } = 20;
    public float SeasonedSpeed { get; init; } = 0.05f;
    public float SeasonedStrength { get; init; } = 0.15f;
    public float SeasonedFearCut { get; init; } = 0.7f;
    public float ExperiencePerDangerSecond { get; init; } = 0.05f;
    public float ExperiencePerHit { get; init; } = 0.5f;

    // Breed spread: each factor is 1 +- this.
    public float BreedSpread { get; init; } = 0.15f;

    // How the profile reaches the game: athletics points per 1.0 of speed, strength points per 1.0 of strength, carry share per 1.0.
    public float AthleticsPerSpeed { get; init; } = 60;
    public float StrengthPerStrength { get; init; } = 40;
    public float CarryPerStrength { get; init; } = 1;

    // Danger, read twice a second within FearRange (world units, 10 a metre).
    public float FearRange { get; init; } = 300;
    public float DangerPerEnemy { get; init; } = 0.2f;
    public float DangerPerFighter { get; init; } = 0.08f;
    public float DangerFromHit { get; init; } = 0.7f;
    public float HitMemorySeconds { get; init; } = 3;

    // Panic: each read keeps PanicKeep of the last and adds danger x fear. Past PanicThreshold the horse bolts (unridden: flees) or throws its rider.
    public float PanicKeep { get; init; } = 0.75f;
    public float PanicThreshold { get; init; } = 1;
    public float ThrowChance { get; init; } = 0.35f;
    public float BoltSeconds { get; init; } = 4;
    public float BoltDistance { get; init; } = 450;
    public float ThrownSeconds { get; init; } = 1.5f;

    // Beast Taming (0 to 100): how much a rider calms its horse, and taming wild ones.
    public float CalmAtFullSkill { get; init; } = 0.75f;
    public float TameSecondsBase { get; init; } = 8;
    public float TameSecondsAtFullSkill { get; init; } = 3;
    public float TameChanceBase { get; init; } = 0.25f;
    public float TameChancePerSkill { get; init; } = 0.0065f;
    public float TameReach { get; init; } = 30;
    public float TameGain { get; init; } = 2;
    public float TameFailGain { get; init; } = 0.6f;
    public float RidingGainPerDangerSecond { get; init; } = 0.04f;
}

/// <summary>
/// The horse formulas. Pure: no game state, so the tests run them directly.
/// </summary>
public sealed class HorseRules(HorseTuning tuning)
{
    public HorseTuning Tuning { get; } = tuning;

    /// <summary>
    /// The breed of the horse with lasting id <paramref name="seed"/>: the same id always gives the same breed.
    /// </summary>
    public HorseBreed Breed(ulong seed)
    {
        ulong h = Mix(seed ^ 0x9e3779b97f4a7c15UL);
        float Next()
        {
            h = Mix(h + 0x632be59bd9b4e019UL);
            return (h >> 40) / (float)(1 << 24);
        }
        float s = Tuning.BreedSpread;
        return new HorseBreed(1 + s * (2 * Next() - 1), 1 + s * (2 * Next() - 1), 1 + s * (2 * Next() - 1));
    }

    /// <summary>
    /// What the horse is now: its speed, strength and fear from age, experience and breed.
    /// </summary>
    public HorseProfile Profile(float age, float experience, HorseBreed breed)
    {
        var t = Tuning;
        float seasoned = Seasoned(experience);
        float speed = SpeedByAge(age) * breed.Speed * (1 + t.SeasonedSpeed * seasoned);
        float strength = StrengthByAge(age) * breed.Strength * (1 + t.SeasonedStrength * seasoned);
        float fear = FearByAge(age) * (2 - breed.Spirit) * (1 - t.SeasonedFearCut * seasoned);
        return new HorseProfile(speed, strength, Math.Clamp(fear, 0.05f, 2), seasoned);
    }

    public float Seasoned(float experience) => experience <= 0 ? 0 : 1 - MathF.Exp(-experience / MathF.Max(Tuning.ExperienceScale, 1e-3f));

    /// <summary>
    /// Speed by age alone: rises from a foal's to its best just after growing up, then falls through old age.
    /// </summary>
    public float SpeedByAge(float age)
    {
        var t = Tuning;
        float best = 1 + t.YouthSpeedBonus;
        if (age <= t.AdultAge) return Lerp(t.FoalSpeed, best, age / t.AdultAge);
        if (age <= t.PrimeEndAge) return Lerp(best, 1, (age - t.AdultAge) / (t.PrimeEndAge - t.AdultAge));
        return Lerp(1, t.OldSpeed, (age - t.PrimeEndAge) / (t.OldAge - t.PrimeEndAge));
    }

    /// <summary>
    /// Strength by age alone: grows until grown, holds through the prime, fades when old.
    /// </summary>
    public float StrengthByAge(float age)
    {
        var t = Tuning;
        if (age <= t.AdultAge) return Lerp(t.FoalStrength, 1, age / t.AdultAge);
        if (age <= t.PrimeEndAge) return 1;
        return Lerp(1, t.OldStrength, (age - t.PrimeEndAge) / (t.OldAge - t.PrimeEndAge));
    }

    /// <summary>
    /// Fear by age alone: the younger, the more skittish.
    /// </summary>
    public float FearByAge(float age)
    {
        var t = Tuning;
        if (age <= t.AdultAge) return Lerp(t.FoalFear, 1, age / t.AdultAge);
        return Lerp(1, t.OldFear, (age - t.AdultAge) / (t.OldAge - t.AdultAge));
    }

    /// <summary>
    /// The athletics, strength and carry-share changes that give the game the horse's profile.
    /// </summary>
    public (float Athletics, float Strength, float CarryScale) StatChanges(HorseProfile p) =>
        ((p.Speed - 1) * Tuning.AthleticsPerSpeed, (p.Strength - 1) * Tuning.StrengthPerStrength, (p.Strength - 1) * Tuning.CarryPerStrength);

    /// <summary>
    /// How much danger a horse feels this read: enemies it senses, fights around it, a recent hit on it or its rider. 0 to 2.
    /// </summary>
    public float Danger(int enemies, int fighters, bool recentHit) =>
        Math.Clamp(enemies * Tuning.DangerPerEnemy + fighters * Tuning.DangerPerFighter + (recentHit ? Tuning.DangerFromHit : 0), 0, 2);

    /// <summary>
    /// How much a rider (or tamer) with <paramref name="beastTaming"/> takes off the horse's fear: 0 to <see cref="HorseTuning.CalmAtFullSkill"/>.
    /// </summary>
    public float Calm(float beastTaming) => Math.Clamp(beastTaming, 0, 100) / 100 * Tuning.CalmAtFullSkill;

    /// <summary>
    /// The next panic level: the last one fading, plus this read's danger through the horse's fear and its rider's calm.
    /// </summary>
    public float Panic(float last, float danger, float fear, float calm) =>
        MathF.Max(0, last * Tuning.PanicKeep + danger * fear * (1 - calm));

    public bool Panicked(float panic) => panic >= Tuning.PanicThreshold;

    /// <summary>
    /// The chance a panicked horse throws its rider rather than bolting with it: higher the further past the threshold, lower with the rider's
    /// skill.
    /// </summary>
    public float ThrowChance(float panic, float beastTaming) =>
        Math.Clamp(Tuning.ThrowChance * (panic / Tuning.PanicThreshold) * (1 - Calm(beastTaming)), 0, 0.95f);

    /// <summary>
    /// Seconds a tamer of <paramref name="beastTaming"/> spends calming a wild horse.
    /// </summary>
    public float TameSeconds(float beastTaming) =>
        Lerp(Tuning.TameSecondsBase, Tuning.TameSecondsAtFullSkill, Math.Clamp(beastTaming, 0, 100) / 100);

    /// <summary>
    /// The chance a taming works: skill against the horse's fear (a foal or a skittish breed is harder, a battle-worn one easier).
    /// </summary>
    public float TameChance(float beastTaming, float fear) =>
        Math.Clamp((Tuning.TameChanceBase + Tuning.TameChancePerSkill * Math.Clamp(beastTaming, 0, 100)) / MathF.Max(fear, 0.3f), 0.02f, 0.97f);

    /// <summary>
    /// A deterministic roll in [0, 1) for one decision: the same inputs give the same roll on every machine.
    /// </summary>
    public static float Roll(long tick, int slot, ulong salt) =>
        (Mix((ulong)tick * 0x9e3779b97f4a7c15UL ^ (ulong)(uint)slot * 0xc2b2ae3d27d4eb4fUL ^ salt) >> 40) / (float)(1 << 24);

    static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL;
        z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL;
        return z ^ (z >> 31);
    }

    /// <summary>
    /// A word for a horse's age (the game's animal age: 0 newborn, 1 grown, 1.5 the oldest a spawn makes).
    /// </summary>
    public static string AgeWord(float age) => age switch { < 0.4f => "foal", < 0.8f => "young", < 1.15f => "prime", < 1.35f => "mature", _ => "old" };

    static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0, 1);
}
