using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// A battle as an event (battle.js <c>joinBattle</c>): two sides over a place, a stage (parley, orders, fight, over), the minutes, the named
/// wounded and fallen, a duel, and how it ended.
/// </summary>
public sealed class Battle
{
    public int Id { get; init; }

    public int Site { get; init; }

    public int Start { get; init; }

    /// <summary>
    /// The attacker, then the defender.
    /// </summary>
    public required List<BattleSide> Sides { get; init; }

    public string Stage { get; set; } = "fight";

    public int Until { get; set; }

    public List<BattleNote> Notes { get; init; } = [];

    public List<Fallen> Fallen { get; init; } = [];

    public Duel? Duel { get; set; }

    /// <summary>
    /// The duels of this battle before the last one, at most eight.
    /// </summary>
    public List<Duel>? Duels { get; set; }

    public BattleResult? Result { get; set; }

    public bool? Begun { get; set; }

    /// <summary>
    /// Days a player gets to give orders, or null before the battle begins.
    /// </summary>
    public int? Orders { get; set; }
}

public sealed class BattleSide
{
    public int Faction { get; init; }

    public List<int> Armies { get; init; } = [];

    /// <summary>
    /// The dead by cause, in battle.js CAUSES order.
    /// </summary>
    public required JsMap<string, double> Dead { get; init; }

    public double Wounded { get; set; }

    public int Panics { get; set; }

    public double Punished { get; set; }

    public bool Cried { get; set; }

    public int? CriedOn { get; set; }

    public SideLeader? Leader { get; set; }

    /// <summary>
    /// Who fell or fled in single combat: away for the rest of this battle.
    /// </summary>
    public List<int>? Out { get; set; }

    /// <summary>
    /// Until which day the troops fight better, because their weaker champion held out.
    /// </summary>
    public int? Heart { get; set; }

    /// <summary>
    /// Whether those who serve here may fight alone without asking, as their commander said; null: they ask.
    /// </summary>
    public bool? Leave { get; set; }
}

public sealed class SideLeader
{
    public int Id { get; init; }

    public required string Name { get; init; }

    public required string Rank { get; init; }

    public bool Player { get; init; }

    public double Legend { get; init; }

    public string? Horse { get; set; }

    public bool? Umbrella { get; set; }

    public double? Guard { get; set; }
}

/// <summary>
/// A duel's answer: none yet (null), refused (false), accepted (true), or fought ("fought"), as battle.js writes it.
/// </summary>
public enum DuelAnswer
{
    None,
    No,
    Yes,
    Fought,
}

/// <summary>
/// Single combat between two of a battle (duel.js). Who fights is numbered 0, who called, and 1, who was called; what belongs to each of them
/// is kept in pairs. The fields of the fight are null until it begins.
/// </summary>
public sealed class Duel
{
    /// <summary>
    /// The side (0 or 1) that challenged.
    /// </summary>
    public int By { get; init; }

    public int From { get; init; }

    public int To { get; init; }

    public string?[]? Names { get; init; }

    public DuelAnswer Answer { get; set; }

    public int Day { get; init; }

    /// <summary>
    /// In the fight, for the two alone; otherwise agreed before it, with terms for both armies.
    /// </summary>
    public bool? Amid { get; init; }

    /// <summary>
    /// The day until which the other may answer.
    /// </summary>
    public int? Until { get; init; }

    public int? Winner { get; set; }

    public int? Loser { get; set; }

    /// <summary>
    /// killed, maimed or taken.
    /// </summary>
    public string? Fate { get; set; }

    /// <summary>
    /// Whether the beaten side kept the terms.
    /// </summary>
    public bool? Kept { get; set; }

    /// <summary>
    /// The exchanges fought.
    /// </summary>
    public int? Exchange { get; set; }

    public int? Began { get; set; }

    /// <summary>
    /// What each could take at the start, and can still take.
    /// </summary>
    public int[]? Full { get; set; }

    public int[]? Marks { get; set; }

    public bool? Mounted { get; set; }

    /// <summary>
    /// Who was thrown in the charge.
    /// </summary>
    public int? Thrown { get; set; }

    /// <summary>
    /// The clearly weaker of the two, or null.
    /// </summary>
    public int? Weaker { get; set; }

    public List<Blow>? Blows { get; set; }

    /// <summary>
    /// Up to five choices, an exchange each, or null to fight by temper.
    /// </summary>
    public string?[]? Plans { get; set; }

    /// <summary>
    /// When each leaves by himself (<see cref="Duels.Wills"/>), or "now".
    /// </summary>
    public string?[]? Wills { get; set; }

    /// <summary>
    /// What each does with the other if he falls (<see cref="Duels.Mercies"/>).
    /// </summary>
    public string?[]? Mercies { get; set; }

    /// <summary>
    /// The exchange at which each one's troops cheered.
    /// </summary>
    public int?[]? Cheers { get; set; }

    /// <summary>
    /// Whose troops have orders to break in.
    /// </summary>
    public int? Strike { get; set; }

    /// <summary>
    /// Whose troops broke in.
    /// </summary>
    public int? Foul { get; set; }

    public int? Over { get; set; }

    /// <summary>
    /// refused, unanswered, fall, fled, honour, night, broken off or broken in.
    /// </summary>
    public string? End { get; set; }
}

/// <summary>
/// One exchange: who struck (null: nobody), how many marks it cost the other, and what each did (p press, g guard, f feint; null in the
/// charge).
/// </summary>
public sealed record Blow(int? By, int Marks, string? A, string? B)
{
    public string? Choice(int k) => k == 0 ? A : B;
}

public sealed record BattleNote(int Day, string Text);

public sealed record BattleResult(int? Winner, int Day, string How);

/// <summary>
/// A named person wounded or fallen in a battle.
/// </summary>
public sealed class Fallen
{
    public int Id { get; init; }

    public required string Name { get; init; }

    public int Faction { get; init; }

    public bool Player { get; init; }

    public required string Rank { get; init; }

    public List<Wound> Wounds { get; init; } = [];

    public int First { get; init; }

    /// <summary>
    /// wounded, down, revived, maimed, taken or dead.
    /// </summary>
    public required string State { get; set; }

    public int? Since { get; set; }

    public int? Died { get; set; }

    public string? Cause { get; set; }

    public int? Revived { get; set; }
}

public sealed record Wound(int Day, string Type);
