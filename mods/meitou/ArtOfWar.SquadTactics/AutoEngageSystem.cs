using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Player;

namespace ArtOfWar.SquadTactics;

/// <summary>
/// Squads that fight on their own. Every <see cref="ScanTicks"/> ticks, in its serial step, it looks at each of the player's squads: the enemies
/// its members sense now, who of the squad fights whom, and each enemy's fair share of attackers (the squad's fighters over the enemies, rounded
/// up). Idle members are ordered to attack, each the enemy that most needs attackers: one under its share first, then one fighting a squad mate,
/// then the nearest. The shares are published to <see cref="Score"/>, which steers the game's own re-picks of members already fighting away from
/// enemies that have more than their share. Deterministic: squads in id order, members and enemies in slot order, no randomness.
/// </summary>
sealed class AutoEngageSystem : ITickSystem, ITargetScoreFilter, IModSaveData, IStateHashed
{
    #region Option

    /// <summary>
    /// The system's name, under which the option is saved.
    /// </summary>
    public const string Name = "squad-tactics";

    /// <summary>
    /// The option as the interface sees it.
    /// </summary>
    readonly TacticsToggle _toggle;

    /// <summary>
    /// Whether the player's squads fight on their own (saved; off in a new game).
    /// </summary>
    bool _on;

    /// <summary>
    /// A system for a new world: the option off until a save says otherwise.
    /// </summary>
    public AutoEngageSystem(TacticsToggle toggle)
    {
        _toggle = toggle;
        _toggle.On = false;
    }

    /// <summary>
    /// Applies the AI tab's presses.
    /// </summary>
    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var command in commands)
        {
            if (command is not SetTactics set) continue;

            _on = set.On;
            _toggle.On = set.On;
            if (!_on) _shares = NoShares;
        }
    }

    /// <summary>
    /// Saves the option.
    /// </summary>
    public void Write(Stream stream) => stream.WriteByte(_on ? (byte)1 : (byte)0);

    /// <summary>
    /// Loads the option.
    /// </summary>
    public void Read(Stream stream)
    {
        _on = stream.ReadByte() == 1;
        _toggle.On = _on;
    }

    /// <summary>
    /// The option and the published shares enter the world's state hash.
    /// </summary>
    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_on);
        foreach (var (squad, share) in _shares.OrderBy(p => p.Key))
        {
            hasher.Add(squad);
            hasher.Add(share);
        }
    }

    #endregion

    #region Scan

    /// <summary>
    /// How often the squads are looked at: every half second at the game's 30 ticks a second.
    /// </summary>
    const int ScanTicks = 15;

    /// <summary>
    /// How far from a member an enemy may be for the member to go for it: the game's own limit for a player character's choice of target
    /// (MeitouClient <c>TargetScore.PlayerRange</c>).
    /// </summary>
    const float EngageRange = 400;

    /// <summary>
    /// How far a member on Hold reaches: the game's own close-threat distance.
    /// </summary>
    const float HoldRange = 40;

    /// <summary>
    /// No squad published.
    /// </summary>
    static readonly Dictionary<int, int> NoShares = [];

    /// <summary>
    /// Each scanned squad's fair share of attackers per enemy, by squad id; replaced whole at each scan, read by <see cref="Score"/> on any thread.
    /// </summary>
    volatile Dictionary<int, int> _shares = NoShares;

    /// <summary>
    /// Looks at the player's squads every <see cref="ScanTicks"/> ticks while the option is on.
    /// </summary>
    public void Schedule(World world)
    {
        if (!_on || world.Tick % ScanTicks != 0) return;
        if (world.SystemOf<CombatSystem>() is not { } combat) return;

        var shares = new Dictionary<int, int>();
        foreach (var squad in world.Squads.All.OrderBy(s => s.Id))
        {
            var fight = SquadFight.Read(world, combat, squad);
            if (fight is null) continue;

            shares[squad.Id] = fight.Share;
            OrderIdle(world, fight);
        }

        _shares = shares;
    }

    /// <summary>
    /// Orders each idle member of the squad to attack the enemy that most needs attackers within its reach.
    /// </summary>
    static void OrderIdle(World world, SquadFight fight)
    {
        var table = world.Characters;
        foreach (int member in fight.Idle)
        {
            var cold = table.Cold(member)!;
            float reach = cold.Orders.HasFlag(CharacterOrders.Hold) ? HoldRange : EngageRange;
            int pick = fight.Pick(table.Previous[member].Position, reach);
            if (pick < 0) continue;

            var verdict = world.GiveOrder(table.IdOf(member), TaskType.MeleeAttack, fight.Enemies[pick].Id);
            if (verdict.CanRun) fight.Enemies[pick].Attackers++;
        }
    }

    #endregion

    #region Re-picks

    /// <summary>
    /// How much each attacker over an enemy's share takes off its score; the game's own crowd term is 1 an attacker (MANLINESS), the current
    /// target's stubbornness 5, so a fighter keeps its target but a re-pick spreads.
    /// </summary>
    const float CrowdWeight = 2;

    /// <summary>
    /// A member's choice of whom to fight next, or which attacker of a squad mate to take on: an enemy that already has its share is scored down by
    /// <see cref="CrowdWeight"/> for each attacker over it. The current target, other choices and characters outside a scanned squad keep the
    /// game's score. A pure read of the shares the last serial step published and of the chooser's squad.
    /// </summary>
    public float Score(World world, in TargetScoreAsk ask)
    {
        if (ask.Kind is not (TargetChoiceKind.Fight or TargetChoiceKind.Join) || ask.Candidate.Current) return ask.Score;
        if (world.Characters.Cold(ask.Chooser.Slot) is not { IsPlayer: true } chooser) return ask.Score;
        if (!_shares.TryGetValue(chooser.SquadId, out int share)) return ask.Score;

        int others = ask.Candidate.Attackers - (ask.Candidate.ChooserAttacks ? 1 : 0);
        int over = others - share + 1;
        return over > 0 ? ask.Score - CrowdWeight * over : ask.Score;
    }

    #endregion
}
