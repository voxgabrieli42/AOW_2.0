using System.Reflection;
using ArtOfWar.Together.Guests;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.Together.Views;

/// <summary>
/// In a joined player's game: there is no world, so the creators' mods have none of the systems their windows and menus ask, and show nothing. This
/// makes each one with its mod's own factory, as a world would, never runs it, and puts into it what the server's has.
/// </summary>
sealed class StandIns(ModContext context, IReadOnlyList<(Guest Guest, Assembly Code)> guests, IReadOnlyList<Watch> watches)
{
    readonly Dictionary<Type, ITickSystem> _made = [];
    readonly HashSet<Watch> _broken = [];
    Carried? _shown;
    int _world = -1;

    public void Frame(ModFrame frame)
    {
        if (frame.Snapshot.Extra<Carried>() is not { Here: false } carried || ReferenceEquals(carried, _shown) && frame.WorldNumber == _world) return;
        if (frame.WorldNumber != _world) Make(); // another server, or the same one again after a game of one's own
        (_shown, _world) = (carried, frame.WorldNumber);
        foreach (var watch in watches)
        {
            if (_broken.Contains(watch) || !_made.TryGetValue(watch.System, out var standIn) || !carried.Things.TryGetValue(watch.Name, out byte[]? bytes)) continue;
            try { watch.Show(standIn, bytes); }
            catch (Exception e)
            {
                _broken.Add(watch);
                context.LogError($"{watch.Name} is not shown: {e.Message}");
            }
        }
    }

    void Make()
    {
        _made.Clear();
        var build = new SystemBuildContext(context.Population, []);
        foreach (var factory in Factories().Where(f => guests.Any(g => g.Guest.Id == f.Owner)))
        {
            try
            {
                if (factory.Create(build) is not { } system) continue;
                _made[system.GetType()] = system;
                foreach (var (type, field) in guests.Where(g => g.Guest.Id == factory.Owner).SelectMany(g => g.Guest.Latest.Select(l => (g.Code.GetType(l[..l.LastIndexOf('.')]), l[(l.LastIndexOf('.') + 1)..]))))
                    if (type?.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) is { } latest && latest.FieldType.IsInstanceOfType(system)) latest.SetValue(null, system);
            }
            catch (Exception e)
            {
                context.LogError($"{factory.Owner}: no stand-in for '{factory.Name}', so its windows stay empty here: {e.Message}");
            }
        }
    }

    /// <summary>
    /// The factories of every mod's systems: the engine keeps them where a mod cannot ask for them.
    /// </summary>
    IReadOnlyList<SystemFactory> Factories()
    {
        object? registry = typeof(ModContext).GetField("_registry", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(context);
        if (registry?.GetType().GetProperty("Simulation")?.GetValue(registry) is SimulationExtensions extensions) return extensions.Systems;
        context.LogError("this Meitou keeps the mods' systems elsewhere: the creators' windows stay empty in a joined game");
        return [];
    }
}
