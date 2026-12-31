// The numbers of combat mode, kept apart from the game so they can be tested and tuned without it. Every figure that ties stamina, poise and the
// timing windows to a character's main stats is here; config/tuning.json overrides any of the defaults without a rebuild.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// The stats combat mode reads, as the game has them (0 to 100 for a human, past 100 with training or race bonuses), already through injuries.
/// </summary>
public readonly record struct MainStats(float Strength, float Toughness, float Dexterity, float Athletics, float MeleeAttack, float MeleeDefence)
{
    /// <summary>
    /// A fresh human: every stat at 1, as a new character starts.
    /// </summary>
    public static MainStats Novice { get; } = new(1, 1, 1, 1, 1, 1);
}

/// <summary>
/// What a character wears that combat mode cares about: the stand-in items' bonuses (config/stand-ins.json), summed.
/// </summary>
public readonly record struct GearBonus(float Poise, float StaminaRegen, float ParryWindowSeconds)
{
    public static GearBonus None { get; } = default;

    public static GearBonus operator +(GearBonus a, GearBonus b) =>
        new(a.Poise + b.Poise, a.StaminaRegen + b.StaminaRegen, a.ParryWindowSeconds + b.ParryWindowSeconds);
}

/// <summary>
/// Every tunable figure, with its default. Seconds are converted to ticks with <see cref="CombatRules.TicksPerSecond"/>.
/// </summary>
public sealed record CombatTuning
{
    // Stamina: the pool every action spends.
    public float StaminaBase { get; init; } = 60;
    public float StaminaPerAthletics { get; init; } = 0.8f;
    public float StaminaPerToughness { get; init; } = 0.4f;
    public float StaminaRegenBase { get; init; } = 14;
    public float StaminaRegenPerAthletics { get; init; } = 0.22f;
    public float StaminaRegenDelaySeconds { get; init; } = 0.8f;
    public float StaminaRegenWhileBlocking { get; init; } = 0.35f;
    public float ExhaustedSeconds { get; init; } = 1.6f;

    // Costs, before the stat discount.
    public float LightAttackCost { get; init; } = 12;
    public float HeavyAttackCost { get; init; } = 26;
    public float DodgeCost { get; init; } = 20;
    public float BlockCostBase { get; init; } = 6;
    public float BlockCostPerStagger { get; init; } = 0.12f;
    public float ParryCost { get; init; } = 4;
    public float SprintCostPerSecond { get; init; } = 10;

    // Poise: how much stagger a fighter shrugs off before it breaks.
    public float PoiseBase { get; init; } = 30;
    public float PoisePerStrength { get; init; } = 0.5f;
    public float PoisePerToughness { get; init; } = 0.7f;
    public float PoiseRegenPerSecond { get; init; } = 10;
    public float PoiseRegenDelaySeconds { get; init; } = 2;
    public float HeavyPoiseDamage { get; init; } = 1.8f;
    public float RipostePoiseDamage { get; init; } = 3;
    public float ParryPoiseDamage { get; init; } = 25;

    // Timing windows.
    public float ParryWindowBaseSeconds { get; init; } = 0.15f;
    public float ParryWindowPerDexterity { get; init; } = 0.003f;
    public float DodgeIFrameBaseSeconds { get; init; } = 0.25f;
    public float DodgeIFramePerDexterity { get; init; } = 0.002f;
    public float RiposteWindowBaseSeconds { get; init; } = 1.0f;
    public float RiposteWindowPerDexterity { get; init; } = 0.01f;
    public float OpenAfterParrySeconds { get; init; } = 1.2f;
    public float AttackIntentSeconds { get; init; } = 0.9f;
    public float HeavyHoldSeconds { get; init; } = 0.35f;

    // Damage and speed.
    public float HeavyDamage { get; init; } = 1.5f;
    public float RiposteDamageBase { get; init; } = 1.6f;
    public float RiposteDamagePerStrength { get; init; } = 0.006f;
    public float ExhaustedDamage { get; init; } = 0.8f;
    public float HeavySwingRate { get; init; } = 0.75f;
    public float ExhaustedSwingRate { get; init; } = 0.6f;
    public float OpenSwingRate { get; init; } = 0.5f;
    public float SwingRatePerDexterity { get; init; } = 0.0025f;

    // Movement and reach.
    public float MoveLead { get; init; } = 45;
    public float DodgeDistance { get; init; } = 35;
    public float LockOnRange { get; init; } = 300;
    public float TrackRange { get; init; } = 600;

    // Riding.
    public float MountRange { get; init; } = 40;
    public float MountedMoveLead { get; init; } = 90;
    public float MountedReach { get; init; } = 32;
    public float MountedStrikeDamage { get; init; } = 22;
    public float MountedStrikeDamagePerStrength { get; init; } = 0.01f;
    public float MountedStrikeCooldownSeconds { get; init; } = 0.9f;
    public float MountedStrikeCost { get; init; } = 14;
    public float BowRange { get; init; } = 600;
    public float BowSpeed { get; init; } = 900;
    public float BowDamage { get; init; } = 28;
    public float BowDamagePerDexterity { get; init; } = 0.008f;
    public float BowCooldownSeconds { get; init; } = 1.4f;
    public float BowCost { get; init; } = 10;

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    /// <summary>
    /// The defaults with a JSON file's values over them (a missing or unreadable file gives the defaults and says why).
    /// </summary>
    public static CombatTuning Load(string path, Action<string>? log = null)
    {
        if (!File.Exists(path)) return new();
        try
        {
            return JsonSerializer.Deserialize<CombatTuning>(File.ReadAllText(path), Json) ?? new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"tuning {Path.GetFileName(path)} not read ({e.Message}); using the defaults");
            return new();
        }
    }
}

/// <summary>
/// Stats to pools, costs and windows. Pure functions of the tuning and the stats.
/// </summary>
public sealed class CombatRules(CombatTuning tuning)
{
    /// <summary>
    /// The game's simulation rate.
    /// </summary>
    public const int TicksPerSecond = 30;

    public CombatTuning Tuning { get; } = tuning;

    public static int Ticks(float seconds) => Math.Max(0, (int)MathF.Round(seconds * TicksPerSecond));

    static float Clamp100(float stat) => Math.Clamp(stat, 0, 150);

    // Pools.

    /// <summary>
    /// Maximum stamina: athletes run longer, tough fighters take longer to tire (60 for a novice, about 180 at 100/100).
    /// </summary>
    public float MaxStamina(in MainStats s) =>
        Tuning.StaminaBase + Tuning.StaminaPerAthletics * Clamp100(s.Athletics) + Tuning.StaminaPerToughness * Clamp100(s.Toughness);

    /// <summary>
    /// Stamina regained per second once the regen delay has passed.
    /// </summary>
    public float StaminaRegen(in MainStats s, in GearBonus gear, bool blocking)
    {
        float rate = Tuning.StaminaRegenBase + Tuning.StaminaRegenPerAthletics * Clamp100(s.Athletics) + gear.StaminaRegen;
        return blocking ? rate * Tuning.StaminaRegenWhileBlocking : rate;
    }

    /// <summary>
    /// Maximum poise: strong and tough fighters keep their feet (30 for a novice, about 150 at 100/100), plus worn gear.
    /// </summary>
    public float MaxPoise(in MainStats s, in GearBonus gear) =>
        Tuning.PoiseBase + Tuning.PoisePerStrength * Clamp100(s.Strength) + Tuning.PoisePerToughness * Clamp100(s.Toughness) + gear.Poise;

    // Costs: skill makes each action cheaper, never below half.

    static float Discount(float stat) => 1 - Math.Clamp(stat, 0, 125) / 250;

    public float LightAttackCost(in MainStats s) => Tuning.LightAttackCost * Discount(s.Strength);

    public float HeavyAttackCost(in MainStats s) => Tuning.HeavyAttackCost * Discount(s.Strength);

    public float DodgeCost(in MainStats s) => Tuning.DodgeCost * Discount(s.Dexterity);

    public float ParryCost(in MainStats s) => Tuning.ParryCost * Discount(s.Dexterity);

    /// <summary>
    /// A blocked blow's cost: a base plus a share of the blow's stagger, less with melee defence.
    /// </summary>
    public float BlockCost(in MainStats s, float stagger) =>
        (Tuning.BlockCostBase + Tuning.BlockCostPerStagger * MathF.Max(0, stagger)) * Discount(s.MeleeDefence);

    // Windows, in ticks.

    public int ParryWindowTicks(in MainStats s, in GearBonus gear) =>
        Ticks(Tuning.ParryWindowBaseSeconds + Tuning.ParryWindowPerDexterity * Clamp100(s.Dexterity) + gear.ParryWindowSeconds);

    public int DodgeIFrameTicks(in MainStats s) =>
        Ticks(Tuning.DodgeIFrameBaseSeconds + Tuning.DodgeIFramePerDexterity * Clamp100(s.Dexterity));

    public int RiposteWindowTicks(in MainStats s) =>
        Ticks(Tuning.RiposteWindowBaseSeconds + Tuning.RiposteWindowPerDexterity * Clamp100(s.Dexterity));

    public int OpenAfterParryTicks => Ticks(Tuning.OpenAfterParrySeconds);

    public int ExhaustedTicks => Ticks(Tuning.ExhaustedSeconds);

    public int StaminaRegenDelayTicks => Ticks(Tuning.StaminaRegenDelaySeconds);

    public int PoiseRegenDelayTicks => Ticks(Tuning.PoiseRegenDelaySeconds);

    public int AttackIntentTicks => Ticks(Tuning.AttackIntentSeconds);

    // Riding.

    public int MountedStrikeCooldownTicks => Ticks(Tuning.MountedStrikeCooldownSeconds);

    public int BowCooldownTicks => Ticks(Tuning.BowCooldownSeconds);

    public float MountedStrikeDamage(in MainStats s) =>
        Tuning.MountedStrikeDamage * (1 + Tuning.MountedStrikeDamagePerStrength * Clamp100(s.Strength));

    public float BowDamage(in MainStats s) => Tuning.BowDamage * (1 + Tuning.BowDamagePerDexterity * Clamp100(s.Dexterity));

    public float MountedStrikeCost(in MainStats s) => Tuning.MountedStrikeCost * Discount(s.Strength);

    public float BowCost(in MainStats s) => Tuning.BowCost * Discount(s.Dexterity);

    // Damage and speed.

    public float RiposteDamage(in MainStats s) => Tuning.RiposteDamageBase + Tuning.RiposteDamagePerStrength * Clamp100(s.Strength);

    /// <summary>
    /// The swing rate multiplier: dexterity quickens it a little; heavy, exhausted and parried (open) fighters swing slower.
    /// </summary>
    public float SwingRate(in MainStats s, bool heavy, bool exhausted, bool open)
    {
        float rate = 1 + Tuning.SwingRatePerDexterity * Clamp100(s.Dexterity);
        if (heavy) rate *= Tuning.HeavySwingRate;
        if (exhausted) rate *= Tuning.ExhaustedSwingRate;
        if (open) rate *= Tuning.OpenSwingRate;
        return rate;
    }
}
