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
/// <param name="standby">The strategic world of this game is another one (a server that reports its players to the strategic server,
/// <see cref="PresenceSystem"/>): none is made, run or shown here, so there are never two. One the save already holds is kept as it is.</param>
public sealed class StrategicSystem(HostSettings settings, Action<string> logError, bool standby = false) : ISnapshotSource, IStateHashed, IModSaveData
{
    readonly StrategicHost _host = new(settings);

    public StrategicHost Host => _host;

    /// <summary>
    /// Whether this game runs no strategic world because another one is in charge.
    /// </summary>
    public bool Standby => standby;

    public void SlowWorld(World world)
    {
        if (!standby) _host.Advance(world.GameHours, world.Seed);
    }

    public object? Publish(World world) => standby ? null : _host.View();

    public void Hash(ref StateHasher hasher)
    {
        foreach (double part in _host.HashParts()) hasher.Add(part);
    }

    public void Write(Stream stream) => _host.Write(stream);

    public void Read(Stream stream)
    {
        try
        {
            _host.Read(stream);
        }
        catch (InvalidDataException e)
        {
            logError($"the save's strategic world could not be read ({e.Message}); a new one starts with the next tick");
        }
    }
}
