using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Perception;
using Meitou.Simulation.Player;

namespace ArtOfWar.SquadTactics;

/// <summary>
/// An enemy a player squad senses: who it is, where it stands, how many of the squad fight it, and whether it fights one of the squad.
/// </summary>
sealed class Enemy(int slot, CharacterId id, Vector3 position, bool threat)
{
    /// <summary>
    /// Its slot.
    /// </summary>
    public int Slot { get; } = slot;

    /// <summary>
    /// Its id.
    /// </summary>
    public CharacterId Id { get; } = id;

    /// <summary>
    /// Where it stood at the last tick.
    /// </summary>
    public Vector3 Position { get; } = position;

    /// <summary>
    /// It fights a member of the squad.
    /// </summary>
    public bool Threat { get; } = threat;

    /// <summary>
    /// Members of the squad fighting it, or ordered to this scan.
    /// </summary>
    public int Attackers { get; set; }
}

/// <summary>
/// One player squad's side of a fight at a scan: the enemies its members sense now, the members free to be ordered, and each enemy's fair share.
/// </summary>
sealed class SquadFight
{
    /// <summary>
    /// The enemies, in slot order.
    /// </summary>
    public List<Enemy> Enemies { get; } = [];

    /// <summary>
    /// Members free to be ordered, in slot order.
    /// </summary>
    public List<int> Idle { get; } = [];

    /// <summary>
    /// Attackers per enemy the squad can field: its fighters (in a fight or idle) over its enemies, rounded up.
    /// </summary>
    public int Share { get; private set; } = 1;

    #region Reading

    /// <summary>
    /// The squad's side at this tick; null for a squad that is not the player's, that senses no enemy, or that has nobody to fight.
    /// </summary>
    public static SquadFight? Read(World world, CombatSystem combat, Squad squad)
    {
        var members = Members(world, squad);
        if (members.Count == 0) return null;

        var fight = new SquadFight();
        fight.ReadEnemies(world, combat, members);
        if (fight.Enemies.Count == 0) return null;

        int fighters = fight.ReadMembers(world, combat, members);
        if (fighters == 0) return null;

        fight.Share = (fighters + fight.Enemies.Count - 1) / fight.Enemies.Count;
        return fight;
    }

    /// <summary>
    /// The squad's living player characters, in slot order.
    /// </summary>
    static List<int> Members(World world, Squad squad)
    {
        var table = world.Characters;
        var slots = new List<int>();
        foreach (var id in squad.Members)
        {
            if (!table.TryResolveNext(id, out int slot)) continue;
            if (table.Cold(slot) is not { IsPlayer: true } cold || CharacterFacts.Down(cold)) continue;

            slots.Add(slot);
        }

        slots.Sort();
        return slots;
    }

    /// <summary>
    /// Every enemy a member senses now (seen or heard at its last look, tagged enemy, not down or imprisoned), once each.
    /// </summary>
    void ReadEnemies(World world, CombatSystem combat, List<int> members)
    {
        var table = world.Characters;
        var seen = new SortedSet<int>();
        foreach (int member in members)
        {
            if (CharacterFacts.Senses(world, member) is not { } senses) continue;

            foreach (var entry in senses.Entries)
                if (Hostile(entry)) seen.Add(entry.Target);
        }

        foreach (int slot in seen)
        {
            var id = table.IdOf(slot);
            if (!table.TryResolveNext(id, out _) || table.Cold(slot) is not { } cold || CharacterFacts.Down(cold)) continue;

            var (target, generation) = combat.TargetOf(slot, id.Generation);
            bool threat = target >= 0 && members.BinarySearch(target) >= 0 && table.IdOf(target).Generation == generation;
            Enemies.Add(new Enemy(slot, id, table.Previous[slot].Position, threat));
        }
    }

    /// <summary>
    /// A sensed entry the squad should fight: sensed now, tagged enemy, not knocked out and not imprisoned.
    /// </summary>
    static bool Hostile(in SenseEntry entry) =>
        entry.Now && entry.Tags.HasFlag(SenseTag.Enemy) && !entry.Tags.HasFlag(SenseTag.Ko) && !entry.Tags.HasFlag(SenseTag.Imprisoned);

    /// <summary>
    /// Counts each enemy's attackers among the members, lists the idle ones, and answers how many can fight.
    /// </summary>
    int ReadMembers(World world, CombatSystem combat, List<int> members)
    {
        var table = world.Characters;
        int fighters = 0;
        foreach (int member in members)
        {
            var cold = table.Cold(member)!;
            var (target, _) = combat.TargetOf(member, table.Previous[member].Generation);
            if (Find(target) is { } enemy) enemy.Attackers++;

            if (cold.InCombat || target >= 0)
            {
                fighters++;
                continue;
            }

            if (!Free(world, member, cold)) continue;

            Idle.Add(member);
            fighters++;
        }

        return fighters;
    }

    /// <summary>
    /// A member the squad may order: no order of the player's queued, not Passive or sneaking, standing and conscious, not fleeing, caged,
    /// carried, carrying someone or manning a turret.
    /// </summary>
    static bool Free(World world, int member, CharacterCold cold)
    {
        if (cold.OrderQueue.Count > 0) return false;
        if ((cold.Orders & (CharacterOrders.Passive | CharacterOrders.Sneak)) != 0) return false;
        if (cold.Fleeing || cold.IsImprisoned || cold.Gunning is not null) return false;
        if (!cold.CarriedBy.IsNone || !cold.Carrying.IsNone) return false;

        return CharacterFacts.Conscious(cold) && CharacterFacts.Standing(cold);
    }

    /// <summary>
    /// The enemy in <paramref name="slot"/>, if the squad senses it.
    /// </summary>
    Enemy? Find(int slot)
    {
        if (slot < 0) return null;

        foreach (var enemy in Enemies)
            if (enemy.Slot == slot) return enemy;
        return null;
    }

    #endregion

    #region Choice

    /// <summary>
    /// The index of the enemy a member at <paramref name="from"/> should attack within <paramref name="reach"/>: one under its share first, then
    /// one fighting a squad mate, then fewer attackers, then the nearest; -1 when none is in reach.
    /// </summary>
    public int Pick(Vector3 from, float reach)
    {
        int best = -1;
        (int, int, int, float) bestKey = default;
        for (int i = 0; i < Enemies.Count; i++)
        {
            var enemy = Enemies[i];
            float distance = Vector3.Distance(from, enemy.Position);
            if (distance > reach) continue;

            var key = (enemy.Attackers >= Share ? 1 : 0, enemy.Threat ? 0 : 1, enemy.Attackers, distance);
            if (best >= 0 && key.CompareTo(bestKey) >= 0) continue;

            best = i;
            bestKey = key;
        }

        return best;
    }

    #endregion
}
