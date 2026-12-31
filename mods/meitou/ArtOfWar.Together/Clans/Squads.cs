using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace ArtOfWar.Together.Clans;

/// <summary>
/// Lets a mod put a character in any clan's squad. The game's two ways for a mod to do it (<see cref="PopulationSystem"/>'s SpawnIntoPlayerSquad and
/// JoinPlayerSquad) take only a squad of the first player (seen in Meitou 0.31.1), who on a server of clans is nobody: no pup was born there and no
/// beast came out of its capsule. Only that one question changes; that the squad and the clan have room is still the game's to say.
/// </summary>
static class Squads
{
    static readonly MethodInfo
        OfTheFirst = AccessTools.Method(typeof(SquadManagement), nameof(SquadManagement.PlayerSquads), [typeof(World)]),
        OfEveryone = AccessTools.Method(typeof(Squads), nameof(All));

    /// <summary>
    /// How many of the game's methods now take every clan's squads.
    /// </summary>
    public static int Open(ModContext context)
    {
        int opened = 0;
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(PopulationSystem)).Where(m => m.Name is "SpawnIntoPlayerSquad" or "JoinPlayerSquad"))
        {
            if (!PatchProcessor.ReadMethodBody(method).Any(i => i.Value is MethodInfo m && m == OfTheFirst)) continue;
            context.Harmony.Patch(method, transpiler: new HarmonyMethod(typeof(Squads), nameof(Rewrite)));
            opened++;
        }
        return opened;
    }

    public static List<Squad> All(World world) => [.. world.Players.Factions.SelectMany(f => SquadManagement.PlayerSquads(world, f))];

    static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var one in instructions)
        {
            if (one.Calls(OfTheFirst)) (one.opcode, one.operand) = (OpCodes.Call, OfEveryone);
            yield return one;
        }
    }
}
