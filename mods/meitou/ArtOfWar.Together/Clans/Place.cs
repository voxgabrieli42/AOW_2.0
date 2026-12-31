using System.Reflection;
using ArtOfWar.Together.Guests;
using HarmonyLib;
using Meitou.Simulation;

namespace ArtOfWar.Together.Clans;

/// <summary>
/// Where a creator's method says which world it works in and for whom (<see cref="Turn.Whose"/>).
/// </summary>
/// <param name="World">Its parameter with the world; -1: it has a line of dialogue, which knows its world.</param>
/// <param name="Whose">Its parameter that says for whom.</param>
/// <param name="On">The fields or properties from there to what says so.</param>
public sealed record Place(int World, int Whose, string[] On)
{
    /// <summary>
    /// Null when the method has no such parameter.
    /// </summary>
    public static Place? Of(MethodBase method, Turn turn)
    {
        var (has, way) = (method.GetParameters(), turn.Whose.Split('.'));
        int whose = Array.FindIndex(has, p => p.Name == way[0]), world = Array.FindIndex(has, p => p.ParameterType == typeof(World));
        return whose < 0 || (world < 0 && has[whose].ParameterType != typeof(DialogueAct)) ? null : new(world, whose, way[1..]);
    }

    public World WorldIn(object?[] given) => World >= 0 ? (World)given[World]! : ((DialogueAct)given[Whose]!).World;

    public object? WhoseIn(object?[] given)
    {
        object? at = given[Whose];
        foreach (string member in On)
        {
            if (at is null) return null;
            var type = at.GetType();
            at = AccessTools.Property(type, member) is { } property ? property.GetValue(at)
                : (AccessTools.Field(type, member) ?? throw new MissingMemberException(type.FullName, member)).GetValue(at);
        }
        return at;
    }
}
