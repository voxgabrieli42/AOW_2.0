using System.Reflection;
using ArtOfWar.Together.Wire;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Player;

namespace ArtOfWar.Together.Guests;

/// <summary>
/// Registers the creators' commands for the network. Their mods queue them with <c>Enqueue</c> as always: in a joined game the engine sends those
/// somebody registered and drops the rest, so this is all it takes for their windows and menus to reach the server.
/// </summary>
static class Commands
{
    public static int Register(ModContext context, Guest guest, Assembly code)
    {
        int n = 0;
        foreach (var rule in guest.Commands)
        {
            try
            {
                var type = code.GetType(rule.Type) is { } t && t.IsSubclassOf(typeof(SimCommand)) ? t : throw new WireException("there is no such command");
                typeof(Commands).GetMethod(nameof(RegisterOne), BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(type)
                    .Invoke(null, BindingFlags.DoNotWrapExceptions, null, [context, $"{guest.Id}.{type.Name}", rule], null);
                n++;
            }
            catch (Exception e) when (e is WireException or InvalidOperationException) // the second: that mod carries it itself by now
            {
                context.LogError($"{guest.Id}: {rule.Type} does not cross to the server: {e.Message}");
            }
        }
        return n;
    }

    static void RegisterOne<T>(ModContext context, string name, CommandRule rule) where T : SimCommand =>
        context.RegisterCommand(name, new CommandCodec<T>(), new Ownership<T>(rule).Allows);
}

/// <summary>
/// Whether a command that came from a player's game names only what is that player's clan's.
/// </summary>
sealed class Ownership<T> where T : SimCommand
{
    /// <summary>
    /// More characters than anybody has in a window.
    /// </summary>
    const int Most = 256;

    readonly PropertyInfo[] _own, _sites;

    public Ownership(CommandRule rule)
    {
        _own = [.. rule.Own.Select(Named)];
        _sites = [.. rule.Sites.Select(Named)];
        if (_own.Length + _sites.Length == 0) throw new WireException("nothing says whose it is");
        if (_own.FirstOrDefault(p => p.PropertyType != typeof(CharacterId) && !typeof(IEnumerable<CharacterId>).IsAssignableFrom(p.PropertyType)) is { } odd) throw new WireException($"{odd.Name} names no character");
        if (_sites.FirstOrDefault(p => p.PropertyType != typeof(string)) is { } other) throw new WireException($"{other.Name} names no building");
    }

    static PropertyInfo Named(string name) => typeof(T).GetProperty(name) ?? throw new WireException($"it has no {name}");

    public bool Allows(World world, T command)
    {
        if (world.Players.SeatOf(command) is not { } seat) return false;
        return _own.All(p => p.GetValue(command) switch
        {
            CharacterId one => Owns(world, seat, one),
            IEnumerable<CharacterId> many => many.Take(Most + 1).ToArray() is { Length: > 0 and <= Most } all && all.All(id => Owns(world, seat, id)),
            _ => false,
        }) && _sites.All(p => p.GetValue(command) is string id && world.Buildings.Find(id) is { } site && site.Owner == seat.Faction.Index);
    }

    static bool Owns(World world, PlayerSeat seat, CharacterId id) =>
        world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { } cold && seat.Faction.Includes(cold);
}
