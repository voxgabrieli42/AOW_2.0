using System.Reflection;
using System.Reflection.Emit;
using ArtOfWar.Together.Guests;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Player;

namespace ArtOfWar.Together.Clans;

/// <summary>
/// Makes a mod written for one player serve every clan, in the memory of the running game: its files stay as their creator made them. Each place
/// where its code asks for the player's faction, to compare an owner with it, asks <see cref="Acting.IsPlayers"/> instead, each other use of the
/// player asks <see cref="Acting.Player"/>, and its news goes through <see cref="Acting.Post"/>. The methods named in <see cref="Guest.Turns"/> run
/// for the clan of one of their parameters, and what they make of <see cref="Guest.Belongings"/> is that clan's. All of it is done where the mod's
/// code asks or makes: the game compiles small methods into those that call them, and one changed at its own place might never run.
/// </summary>
static class ClanPatches
{
    static readonly MethodInfo
        ThePlayer = AccessTools.PropertyGetter(typeof(World), nameof(World.Player)),
        TheFaction = AccessTools.PropertyGetter(typeof(PlayerState), nameof(PlayerState.Faction)),
        TheNews = AccessTools.Method(typeof(World), nameof(World.Post), [typeof(string)]),
        AnyPlayer = AccessTools.Method(typeof(Acting), nameof(Acting.Player)),
        IsPlayers = AccessTools.Method(typeof(Acting), nameof(Acting.IsPlayers)),
        Post = AccessTools.Method(typeof(Acting), nameof(Acting.Post)),
        Made = AccessTools.Method(typeof(Acting), nameof(Acting.Made));

    static readonly OpCode[] Comparisons = [OpCodes.Ceq, OpCodes.Beq, OpCodes.Beq_S, OpCodes.Bne_Un, OpCodes.Bne_Un_S];

    /// <summary>
    /// How many places now serve every clan.
    /// </summary>
    public static int Apply(ModContext context, Guest guest, Assembly code)
    {
        int places = 0;
        foreach (var method in Methods(code))
        {
            try
            {
                int uses = PatchProcessor.ReadMethodBody(method).Count(i => i.Value is MethodInfo m ? m == ThePlayer || m == TheNews : i.Key == OpCodes.Newobj && IsKept(i.Value));
                if (uses == 0) continue;
                context.Harmony.Patch(method, transpiler: new HarmonyMethod(typeof(ClanPatches), nameof(Rewrite)));
                places += uses;
            }
            catch (Exception e)
            {
                context.LogError($"{guest.Id}: {method.DeclaringType}.{method.Name} still serves one player only: {e.Message}");
            }
        }

        foreach (var turn in guest.Turns)
        {
            var found = code.GetType(turn.Type)?.GetMethods(AccessTools.all).Where(m => m.Name == turn.Method && Place.Of(m, turn) is not null).ToArray() ?? [];
            if (found.Length == 0) context.LogError($"{guest.Id}: there is no {turn.Type}.{turn.Method} for one {turn.Whose}: it works for all clans at once");
            foreach (var method in found)
            {
                lock (Places) Places[method] = Place.Of(method, turn)!;
                context.Harmony.Patch(method, prefix: new HarmonyMethod(typeof(ClanPatches), nameof(Begin)), finalizer: new HarmonyMethod(typeof(ClanPatches), nameof(End)));
            }
        }

        foreach (string type in guest.Belongings)
            if (code.GetType(type) is null) context.LogError($"{guest.Id}: there is no {type}: what it keeps for a player is nobody's");
        return places;
    }

    static IEnumerable<MethodBase> Methods(Assembly code) =>
        code.GetTypes().Where(t => !t.ContainsGenericParameters).SelectMany(t => t.GetMethods(AccessTools.allDeclared).Cast<MethodBase>().Concat(t.GetConstructors(AccessTools.allDeclared)))
            .Where(m => !m.IsAbstract && !m.ContainsGenericParameters && m.GetMethodBody() is not null);

    static bool IsKept(object? made) => made is ConstructorInfo { DeclaringType.FullName: { } type } && Known.All.Any(g => g.Belongings.Contains(type));

    static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        for (int i = 0; i < code.Count; i++)
        {
            if (code[i].opcode == OpCodes.Newobj && IsKept(code[i].operand)) code.InsertRange(i + 1, [new(OpCodes.Dup), new(OpCodes.Call, Made)]);
            if (code[i].Calls(TheNews)) (code[i].opcode, code[i].operand) = (OpCodes.Call, Post);
            if (!code[i].Calls(ThePlayer)) continue;

            // … owner, world → .Player → .Faction → compare: becomes … IsPlayers(owner, world) → 1 → compare.
            if (i + 2 < code.Count && code[i + 1].Calls(TheFaction) && Comparisons.Contains(code[i + 2].opcode) && code[i + 1].labels.Count + code[i + 2].labels.Count == 0)
            {
                (code[i].opcode, code[i].operand) = (OpCodes.Call, IsPlayers);
                (code[i + 1].opcode, code[i + 1].operand) = (OpCodes.Ldc_I4_1, null);
            }
            else (code[i].opcode, code[i].operand) = (OpCodes.Call, AnyPlayer);
        }
        return code;
    }

    static readonly Dictionary<MethodBase, Place> Places = [];

    static void Begin(MethodBase __originalMethod, object?[] __args, out Acting.Clan? __state)
    {
        Place at;
        lock (Places) at = Places[__originalMethod];
        __state = Acting.Begin(at.WorldIn(__args), at.WhoseIn(__args));
    }

    static void End(Acting.Clan? __state) => Acting.End(__state);
}
