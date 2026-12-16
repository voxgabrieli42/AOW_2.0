using System.Numerics;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// Reads of the world combat mode needs: a character's main stats through its injuries, its worn stand-in gear, where it stands.
/// </summary>
static class WorldReads
{
    /// <summary>
    /// The stats the combat rules use, each as the game applies it (stored value times body scale times the injury and hunger multiplier).
    /// </summary>
    public static MainStats Stats(World world, int slot)
    {
        var cold = world.Characters.Cold(slot);
        if (cold?.Stats is not { } stats) return MainStats.Novice;

        float Of(StatsEnumerated stat) => stats[stat] * stats.Scale * (cold.Medical?.StatMultiplier(stat) ?? 1);
        return new(Of(StatsEnumerated.Strength), Of(StatsEnumerated.Toughness), Of(StatsEnumerated.Dexterity), Of(StatsEnumerated.Athletics),
            Of(StatsEnumerated.MeleeAttack), Of(StatsEnumerated.MeleeDefence));
    }

    /// <summary>
    /// The combat bonuses of the stand-in items the character wears (anything outside its main grid and backpack).
    /// </summary>
    public static GearBonus Gear(World world, int slot, StandIns standIns)
    {
        if (world.Characters.Cold(slot)?.Inventory is not { } inventory) return GearBonus.None;

        var sum = GearBonus.None;
        foreach (var item in inventory.Items)
        {
            if (item.Section is "main" or "backpack_attach") continue;
            if (standIns.Bonus(item.Record) is { } bonus) sum += bonus;
        }
        return sum;
    }

    public static Vector3 Position(World world, int slot) => world.Characters.Previous[slot].Position;

    /// <summary>
    /// Whether the id still names a living character, and its slot.
    /// </summary>
    public static bool Live(World world, CharacterId id, out int slot) =>
        world.Characters.TryResolveNext(id, out slot) && world.Characters.Cold(slot) is not null && world.Characters.IsAlive(id);
}
