using ArtOfWar.Core.Hosting;
using Meitou.Modding;
using RealPlace = ArtOfWar.Core.RealPlace;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Population;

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
/// <param name="feed">Where to write, each strategic day, what the magistrates of the game's towns need to know (<see cref="CityFeed"/>): the
/// mod's cities.json, which its KenshiLua magistrate reads. Null writes nothing.</param>
public sealed class StrategicSystem(HostSettings settings, Action<string> logError, bool standby = false, Func<StrategicView?>? elsewhere = null, bool shared = false, string? beginWith = null,
    string? feed = null)
    : ISnapshotSource, IStateHashed, IModSaveData, IWorldReady
{
    readonly StrategicHost _host = new(settings) { Careful = shared, BeginWith = beginWith };

    string? _told;

    /// <summary>
    /// The strategic day the feed was last written for, and whether writing it failed (told once).
    /// </summary>
    int _fed = -1;
    bool _feedFailed;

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

    /// <summary>
    /// What each biome group of the game's map carries for horses (<see cref="Grazing"/>), by the group's number: the share of its roaming
    /// squads that are the wild herds the settings name. Null when no biome has any such herd (no mod spreads horses here): the game then says
    /// nothing of pasture.
    /// </summary>
    double[]? Pastures(PopulationData data)
    {
        if (settings.HerdSquads.Length == 0 || data.Biomes is not { } map) return null;

        var pasture = new double[map.Groups.Count];
        bool any = false;
        for (int g = 0; g < pasture.Length; g++)
        {
            double herds = 0, all = 0;
            foreach (var spawn in map.Groups[g].HomelessSpawns)
            {
                double weight = Math.Max(0, spawn.V0);
                all += weight;
                if (spawn.Id.StartsWith(settings.HerdSquads, StringComparison.Ordinal)) herds += weight;
            }
            pasture[g] = Grazing.Pasture(herds, all, settings.HerdShareAtBest);
            any |= herds > 0;
        }
        return any ? pasture : null;
    }

    /// <summary>
    /// The towns, villages, outposts, camps and ruins that stand in this world, where the game's data has them, each with what its biome carries
    /// for horses where the game says so.
    /// </summary>
    RealPlace[]? Towns(World world)
    {
        if (world.SystemOf<PopulationSystem>()?.Data is not { } data) return null;

        var pastures = Pastures(data);
        double? PastureAt(System.Numerics.Vector3 at)
        {
            if (pastures is null) return null;

            var zone = Meitou.Data.World.WorldLayout.ZoneOf(at.X, at.Z);
            int group = data.Biomes!.GroupOf(zone.X, zone.Y);
            return group >= 0 && group < pastures.Length ? pastures[group] : 0;
        }

        static int? Rank(TownType type) => type switch
        {
            TownType.Town => 0,
            TownType.Village or TownType.Outpost or TownType.SlaveCamp or TownType.Military or TownType.Prison => 1,
            TownType.Ruins => 2,
            _ => null, // nests and single houses
        };
        return [.. from town in data.Sites
                   let rank = Rank(town.Record.Type)
                   where rank is not null
                   let at = town.Position
                   select new RealPlace(town.Record.Name, (at.X / WarMap.MapExtent + 1) / 2, (at.Z / WarMap.MapExtent + 1) / 2, rank.Value, town.Buildings.Count)
                   {
                       Pasture = PastureAt(at),
                   }];
    }

    void Advance(World world)
    {
        lock (_host.Gate)
        {
            _host.Places ??= Towns(world);
            _host.Advance(world.GameHours, world.Seed);
            if (feed is not null && _host.World is { } w && w.Tick != _fed) Feed(w);
        }
        if (_host.Trouble == _told) return;

        _told = _host.Trouble;
        if (_told is not null) logError($"{_told}. There are no nations until this is mended, and the save keeps what it held");
    }

    /// <summary>
    /// Writes the day's <see cref="CityFeed"/> whole or not at all: a reader never finds half of it.
    /// </summary>
    void Feed(ArtOfWar.Core.World w)
    {
        _fed = w.Tick;
        try
        {
            string tmp = feed + ".tmp";
            File.WriteAllText(tmp, CityFeed.Json(w, WarMap.MapExtent));
            File.Move(tmp, feed!, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_feedFailed) logError($"the magistrates' cities.json could not be written ({e.Message}); the game's gates are left as they are");
            _feedFailed = true;
        }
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
