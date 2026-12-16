namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// How a fighter means to meet the next blow: the player's buttons for a controlled character, the Lua brain's answer for anyone else.
/// </summary>
public enum Guard : byte
{
    /// <summary>
    /// The game's own choice (an NPC without a brain answer); for a controlled character, no defence at all.
    /// </summary>
    Auto,
    None,
    Block,
    Parry,
    Dodge,
}

/// <summary>
/// One fighter's combat mode state: stamina, poise and the timing windows, all on the world's tick. Changed only in serial steps; the parallel
/// filters read it.
/// </summary>
public sealed class FighterState
{
    public float Stamina;
    public float MaxStamina;
    public float Poise;
    public float MaxPoise;
    public MainStats Stats;
    public GearBonus Gear;

    /// <summary>
    /// No stamina regen before this tick (set by every spend).
    /// </summary>
    public long StaminaRestAt;

    /// <summary>
    /// No poise regen before this tick (set by every poise hit).
    /// </summary>
    public long PoiseRestAt;

    /// <summary>
    /// Guard broken (stamina ran out): no defence, slow swings, until this tick.
    /// </summary>
    public long ExhaustedUntil = -1;

    /// <summary>
    /// The block button is held (controlled) or the brain wants to block (NPC).
    /// </summary>
    public bool Blocking;

    /// <summary>
    /// The last tick the block or parry button went down: a blocked blow landing within the parry window of it is a parry.
    /// </summary>
    public long GuardPressedAt = long.MinValue / 2;

    /// <summary>
    /// Dodge invulnerability until this tick.
    /// </summary>
    public long DodgeUntil = -1;

    /// <summary>
    /// Parried: no defence and slow swings until this tick (a riposte's opening).
    /// </summary>
    public long OpenUntil = -1;

    /// <summary>
    /// After a parry: a hit on <see cref="RiposteOn"/> before this tick is a riposte.
    /// </summary>
    public long RiposteUntil = -1;

    public int RiposteOnSlot = -1;
    public int RiposteOnGeneration = -1;

    /// <summary>
    /// The last blow this fighter paid stamina for (sequence and blow), so a blow is paid once whether it lands, is blocked or is dodged.
    /// </summary>
    public int PaidSequence = -1;
    public int PaidBlow = -1;

    /// <summary>
    /// Multiplier on the stagger of the hit being landed on this fighter (heavy blow, riposte), set as it lands and read by its reaction.
    /// </summary>
    public float PendingStagger = 1;

    /// <summary>
    /// From the saddle: no strike before this tick, no arrow before that one.
    /// </summary>
    public long NextStrikeAt;
    public long NextShotAt;

    /// <summary>
    /// A controlled character may start and keep swinging until this tick (the attack button renews it).
    /// </summary>
    public long AttackIntentUntil = -1;

    /// <summary>
    /// The next blow is a heavy one.
    /// </summary>
    public bool HeavyNext;

    /// <summary>
    /// The guard an NPC's brain chose last, or the controlled character's buttons.
    /// </summary>
    public Guard Guard = Guard.Auto;

    /// <summary>
    /// The brain's wish to back off (low stamina, broken poise).
    /// </summary>
    public bool Retreat;

    /// <summary>
    /// The last tick anything combat-related happened to this fighter; idle fighters are dropped.
    /// </summary>
    public long LastSeen;

    /// <summary>
    /// The next hit this fighter takes staggers it heavily (a riposte landed).
    /// </summary>
    public bool ForceHeavyReaction;

    public bool Exhausted(long tick) => tick < ExhaustedUntil;

    public bool Open(long tick) => tick < OpenUntil;

    public bool Dodging(long tick) => tick <= DodgeUntil;

    /// <summary>
    /// A fighter with full pools from its stats and gear.
    /// </summary>
    public static FighterState Fresh(CombatRules rules, in MainStats stats, in GearBonus gear, long tick)
    {
        var s = new FighterState { Stats = stats, Gear = gear, LastSeen = tick };
        s.MaxStamina = rules.MaxStamina(stats);
        s.MaxPoise = rules.MaxPoise(stats, gear);
        s.Stamina = s.MaxStamina;
        s.Poise = s.MaxPoise;
        return s;
    }

    /// <summary>
    /// Re-reads stats and gear (they change with training, injury and equipment), keeping the pools' fill fractions.
    /// </summary>
    public void Refresh(CombatRules rules, in MainStats stats, in GearBonus gear)
    {
        float staminaFill = MaxStamina > 0 ? Stamina / MaxStamina : 1;
        float poiseFill = MaxPoise > 0 ? Poise / MaxPoise : 1;
        Stats = stats;
        Gear = gear;
        MaxStamina = rules.MaxStamina(stats);
        MaxPoise = rules.MaxPoise(stats, gear);
        Stamina = staminaFill * MaxStamina;
        Poise = poiseFill * MaxPoise;
    }

    /// <summary>
    /// Spends stamina. Running out breaks the guard for a while. Answers whether there was any stamina to spend (an exhausted fighter cannot
    /// start a costly action).
    /// </summary>
    public bool Spend(CombatRules rules, float cost, long tick)
    {
        if (Exhausted(tick) || Stamina <= 0) return false;

        Stamina -= cost;
        StaminaRestAt = tick + rules.StaminaRegenDelayTicks;
        if (Stamina <= 0)
        {
            Stamina = 0;
            ExhaustedUntil = tick + rules.ExhaustedTicks;
            Blocking = false;
        }
        return true;
    }

    /// <summary>
    /// Takes stagger off poise. Answers true when poise breaks (it is then refilled: the stagger is the price).
    /// </summary>
    public bool TakePoise(CombatRules rules, float damage, long tick)
    {
        PoiseRestAt = tick + rules.PoiseRegenDelayTicks;
        Poise -= MathF.Max(0, damage);
        if (Poise > 0) return false;

        Poise = MaxPoise;
        return true;
    }

    /// <summary>
    /// One tick of regen.
    /// </summary>
    public void Regen(CombatRules rules, long tick)
    {
        const float dt = 1f / CombatRules.TicksPerSecond;
        if (tick >= StaminaRestAt && !Exhausted(tick))
            Stamina = MathF.Min(MaxStamina, Stamina + rules.StaminaRegen(Stats, Gear, Blocking) * dt);
        if (tick >= PoiseRestAt)
            Poise = MathF.Min(MaxPoise, Poise + rules.Tuning.PoiseRegenPerSecond * dt);
    }

    /// <summary>
    /// Whether a blow landing now on a blocking fighter is a parry: the guard went down within the parry window.
    /// </summary>
    public bool IsParry(CombatRules rules, long tick) => tick - GuardPressedAt <= rules.ParryWindowTicks(Stats, Gear);
}
