using Meitou.Simulation;

namespace ArtOfWar.Together.Views;

/// <summary>
/// On the server: twice a second, what changed of what the creators' windows read, published for the players' games.
/// </summary>
sealed class ViewSystem(IReadOnlyList<Watch> watches, Action<string> logError) : ITickSystem, ISnapshotSource
{
    const int EveryTicks = 15;

    readonly HashSet<Watch> _broken = [];
    Carried _now = Carried.Nothing;

    public void SlowWorld(World world)
    {
        if (world.Tick % EveryTicks != 0 || !world.Players.AnyPresent()) return;
        bool changed = false;
        foreach (var watch in watches)
        {
            if (_broken.Contains(watch)) continue;
            try { changed |= watch.Look(world); }
            catch (Exception e)
            {
                _broken.Add(watch);
                logError($"{watch.Name} is not shown to the players: {e.Message}");
            }
        }
        if (changed) _now = Carried.Of(watches.Where(w => w.Bytes.Length > 0).ToDictionary(w => w.Name, w => w.Bytes));
    }

    public object? Publish(World world) => _now;
}
