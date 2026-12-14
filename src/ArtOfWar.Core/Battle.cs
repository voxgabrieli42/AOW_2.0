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

public sealed class Duel
{
    /// <summary>
    /// The side (0 or 1) that challenged.
    /// </summary>
    public int By { get; init; }

    public int From { get; init; }

    public int To { get; init; }

    public DuelAnswer Answer { get; set; }

    public int Day { get; init; }

    public int? Winner { get; set; }

    public int? Loser { get; set; }

    public string? Fate { get; set; }

    public bool? Kept { get; set; }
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
    /// wounded, down, revived, maimed or dead.
    /// </summary>
    public required string State { get; set; }

    public int? Since { get; set; }

    public int? Died { get; set; }

    public string? Cause { get; set; }

    public int? Revived { get; set; }
}

public sealed record Wound(int Day, string Type);
