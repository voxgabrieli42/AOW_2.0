using ArtOfWar.Core.Hosting;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The strategic world in the game's tick: serial, after every standard system. It runs the strategic days the game's clock makes due, enters
/// the game's state hash, goes into the mod's part of each save (persist.js's format, gzipped) and publishes a view with every snapshot
/// (<c>WorldSnapshot.Extra&lt;StrategicView&gt;()</c>), which the map and the notices read on the host's thread.
/// </summary>
/// <param name="settings">Which world, how fast, and what is shown of it.</param>
/// <param name="logError">The mod's error log.</param>
/// <param name="standby">The strategic world of this game is another one, in the strategic server: none is made or run here, so there are never two.
/// One the save already holds is kept as it is.</param>
/// <param name="elsewhere">With <paramref name="standby"/>: the latest view of that other world (<see cref="Bridge.MapFeed"/>), shown in place of one
/// of our own. Null shows none.</param>
/// <param name="shared">This game is a server whose nations everybody shares, also from the desktop client: the world is there from the start, before
/// anybody plays, and one that cannot be read is never replaced.</param>
/// <param name="beginWith">With <paramref name="shared"/>: the world to begin with, <see cref="StrategicHost.BeginWith"/>.</param>
public sealed class StrategicSystem(HostSettings settings, Action<string> logError, bool standby = false, Func<StrategicView?>? elsewhere = null, bool shared = false, string? beginWith = null)
    : ISnapshotSource, IStateHashed, IModSaveData, IWorldReady
{
    readonly StrategicHost _host = new(settings) { Careful = shared, BeginWith = beginWith };

    string? _told;

    public StrategicHost Host => _host;

    /// <summary>
    /// Whether this game runs no strategic world because another one is in charge.
    /// </summary>
    public bool Standby => standby;

    public void SlowWorld(World world)
    {
        if (!standby) Advance(world);
    }

    /// <summary>
    /// A server stands still while nobody plays, also from its start; its nations are asked for all the same.
    /// </summary>
    public void Ready(World world, bool fromSave)
    {
        if (shared && !standby) Advance(world);
    }

    void Advance(World world)
    {
        lock (_host.Gate) _host.Advance(world.GameHours, world.Seed);
        if (_host.Trouble == _told) return;

        _told = _host.Trouble;
        if (_told is not null) logError($"{_told}. There are no nations until this is mended, and the save keeps what it held");
    }

    public object? Publish(World world) => standby ? elsewhere?.Invoke() : View();

    StrategicView? View()
    {
        lock (_host.Gate) return _host.View();
    }

    public void Hash(ref StateHasher hasher)
    {
        lock (_host.Gate)
        {
            foreach (double part in _host.HashParts()) hasher.Add(part);
        }
    }

    public void Write(Stream stream)
    {
        lock (_host.Gate) _host.Write(stream);
    }

    public void Read(Stream stream)
    {
        try
        {
            lock (_host.Gate) _host.Read(stream);
        }
        catch (InvalidDataException e)
        {
            if (!shared) logError($"the save's strategic world could not be read ({e.Message}); a new one starts with the next tick");
        }
    }
}
