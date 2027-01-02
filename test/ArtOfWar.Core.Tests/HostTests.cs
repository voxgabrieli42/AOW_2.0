using System.IO.Compression;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The strategic world as a game hosts it (the Meitou mod): on the game's clock, saved in the game's save, and shown without being disturbed.
/// </summary>
public class HostTests
{
    static readonly HostSettings Fast = new() { Seed = 7, DaysPerGameHour = 2, MaxDaysPerTick = 3 };

    static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void The_shipped_settings_are_the_defaults()
    {
        var shipped = HostSettings.Load(Path.Combine(Root(), "src", "ArtOfWar.Meitou", "mod", "artofwar.json"));
        var defaults = new HostSettings();
        Assert.Equal(defaults with { Notices = shipped.Notices, ServedNotices = shipped.ServedNotices, Caravaneer = shipped.Caravaneer }, shipped);
        Assert.Equal(defaults.Notices, shipped.Notices);
        Assert.Equal(defaults.ServedNotices, shipped.ServedNotices);
        Assert.Equivalent(defaults.Caravaneer, shipped.Caravaneer, strict: true);
    }

    [Fact]
    public void Settings_refuse_what_they_do_not_know()
    {
        Assert.Throws<System.Text.Json.JsonException>(() => HostSettings.Parse("{\"daysPerHour\": 2}"));
        Assert.Throws<InvalidDataException>(() => HostSettings.Parse("{\"daysPerGameHour\": 0}"));
        Assert.Throws<InvalidDataException>(() => HostSettings.Parse("{\"seed\": 1.5}"));
        Assert.Throws<InvalidDataException>(() => HostSettings.Parse("{\"mapInset\": 0.5}"));
        Assert.Throws<InvalidDataException>(() => HostSettings.Parse("{\"caravaneer\": {\"cloth\": \"red\"}}"));
        Assert.Throws<InvalidDataException>(() => HostSettings.Parse("{\"caravaneer\": {\"skill\": 0}}"));
        Assert.Equal(3, HostSettings.Parse("// a comment\n{\"maxDaysPerTick\": 3,}").MaxDaysPerTick);
    }

    [Fact]
    public void The_seed_comes_from_the_settings_or_the_game()
    {
        Assert.Equal(7, StrategicHost.SeedFor(Fast, 12345));
        Assert.Equal(12345, StrategicHost.SeedFor(new HostSettings(), 12345));
        Assert.Equal((double)(0x89ABCDEFu ^ 0x01234567u), StrategicHost.SeedFor(new HostSettings(), 0x0123456789ABCDEFUL));
        Assert.Equal(1, StrategicHost.SeedFor(new HostSettings(), 0));
    }

    [Fact]
    public void Days_follow_the_game_clock_and_catch_up_a_few_a_tick()
    {
        var host = new StrategicHost(Fast);
        Assert.Null(host.World);
        Assert.Equal(0, host.Advance(37.0, 99));
        Assert.Equal(0, host.World!.Tick);
        Assert.Equal(37.0, host.StartHours);
        Assert.Equal(0, host.Advance(37.4, 99)); // 0.8 days due
        Assert.Equal(1, host.Advance(37.5, 99)); // one day due
        Assert.Equal(3, host.Advance(42.0, 99)); // ten due: three a tick
        Assert.Equal(4, host.World.Tick);
        int ticks = 0;
        while (host.Advance(42.0, 99) > 0) ticks++;
        Assert.Equal(10, host.World.Tick);
        Assert.Equal(2, ticks);
        Assert.Equal(0, host.Advance(41.0, 99)); // the clock never runs the world back
        Assert.Equal(0, host.Advance(double.NaN, 99));
    }

    [Fact]
    public void A_hosted_world_is_the_world_the_server_would_run()
    {
        var host = new StrategicHost(Fast);
        var plain = Sim.CreateWorld(new WorldOptions(Seed: 7));
        int last = 0;
        for (int tick = 0; tick <= 1600; tick++)
        {
            host.Advance(10 + tick * 0.25, 1);
            Assert.NotNull(host.View()); // views are made every tick and must not disturb the world
            while (plain.Tick < host.World!.Tick) Sim.Step(plain);
        }
        Assert.Equal(800, host.World!.Tick);
        Assert.Equal(WorldJson.DayText(plain, last), WorldJson.DayText(host.World, last));
    }

    [Fact]
    public void A_game_save_carries_the_world_and_its_clock()
    {
        var host = new StrategicHost(Fast);
        for (int tick = 0; tick < 400; tick++) host.Advance(5 + tick * 0.5, 1);
        using var saved = new MemoryStream();
        host.Write(saved);

        var loaded = new StrategicHost(Fast);
        saved.Position = 0;
        loaded.Read(saved);
        Assert.Equal(saved.Length, saved.Position);
        Assert.Equal(host.StartHours, loaded.StartHours);
        Assert.Equal(Persist.Serialize(host.World!), Persist.Serialize(loaded.World!));
        Assert.NotEqual(0, host.View()!.Epoch);

        for (int tick = 400; tick < 600; tick++)
        {
            int a = host.Advance(5 + tick * 0.5, 1), b = loaded.Advance(5 + tick * 0.5, 1);
            Assert.Equal(a, b);
        }
        Assert.Equal(host.HashParts(), loaded.HashParts());
        Assert.Equal(WorldJson.DayText(host.World!, 0), WorldJson.DayText(loaded.World!, 0));
    }

    [Fact]
    public void Every_world_hosted_publishes_an_epoch_of_its_own()
    {
        // A game makes a new host for each new game and each load, and the notices that read the views live on: two worlds must never look
        // like one, or the loaded world's past would be announced as news.
        var played = new StrategicHost(Fast);
        played.Advance(0, 1);
        played.Advance(3, 1);
        using var saved = new MemoryStream();
        played.Write(saved);
        var other = new StrategicHost(Fast);
        other.Advance(0, 1);
        var loaded = new StrategicHost(Fast);
        saved.Position = 0;
        loaded.Read(saved);
        int[] epochs = [played.View()!.Epoch, other.View()!.Epoch, loaded.View()!.Epoch];
        Assert.Equal(3, epochs.Distinct().Count());
        int before = loaded.View()!.Epoch;
        saved.Position = 0;
        loaded.Read(saved); // loading the same save again is another world too
        Assert.NotEqual(before, loaded.View()!.Epoch);
    }

    [Fact]
    public void A_game_saved_before_its_first_tick_loads_without_a_world()
    {
        using var saved = new MemoryStream();
        new StrategicHost(Fast).Write(saved);
        var host = new StrategicHost(Fast);
        host.Advance(1, 1);
        saved.Position = 0;
        host.Read(saved);
        Assert.Null(host.World);
        Assert.Null(host.View());
        Assert.Empty(host.HashParts());
    }

    [Fact]
    public void Damaged_saves_are_refused_and_change_nothing()
    {
        var host = new StrategicHost(Fast);
        host.Advance(3, 1);
        host.Advance(6, 1);
        string before = Persist.Serialize(host.World!);
        using var good = new MemoryStream();
        host.Write(good);
        byte[] bytes = good.ToArray();

        Assert.Throws<InvalidDataException>(() => host.Read(new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8, 9])));
        Assert.Throws<InvalidDataException>(() => host.Read(new MemoryStream(bytes[..^40])));
        var garbled = (byte[])bytes.Clone();
        garbled[^30] ^= 0x5A;
        Assert.Throws<InvalidDataException>(() => host.Read(new MemoryStream(garbled)));
        Assert.Equal(before, Persist.Serialize(host.World!));
    }

    [Fact]
    public void A_world_from_the_node_server_can_be_carried_into_a_game()
    {
        byte[] node = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "golden", "save.json.gz"));
        using var envelope = new MemoryStream();
        using (var writer = new BinaryWriter(envelope, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(0x31576F41);
            writer.Write(1);
            writer.Write(true);
            writer.Write(100.0);
            writer.Write(node.Length);
            writer.Write(node);
        }
        var host = new StrategicHost(new HostSettings { DaysPerGameHour = 5, MaxDaysPerTick = 50 });
        envelope.Position = 0;
        host.Read(envelope);
        Assert.Equal(500, host.World!.Tick);
        Assert.Equal(0, host.Advance(100 + 500 / 5.0, 1)); // the save's day 500 is now: nothing is due
        Assert.Equal(5, host.Advance(100 + 505 / 5.0, 1));
        using var gz = new GZipStream(new MemoryStream(node), CompressionMode.Decompress);
        var again = Persist.Deserialize(new StreamReader(gz).ReadToEnd());
        Sim.Run(again, 5);
        Assert.Equal(WorldJson.DayText(again, 0), WorldJson.DayText(host.World, 0));
    }

    [Fact]
    public void A_world_with_a_market_is_not_hosted()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 3));
        Sim.Run(w, 20);
        w.Trade = new System.Text.Json.Nodes.JsonObject { ["next"] = 1 };
        byte[] packed;
        using (var buffer = new MemoryStream())
        {
            using (var gz = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true)) gz.Write(System.Text.Encoding.UTF8.GetBytes(Persist.Serialize(w)));
            packed = buffer.ToArray();
        }
        using var envelope = new MemoryStream();
        using (var writer = new BinaryWriter(envelope, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(0x31576F41);
            writer.Write(1);
            writer.Write(true);
            writer.Write(0.0);
            writer.Write(packed.Length);
            writer.Write(packed);
        }
        var host = new StrategicHost(Fast);
        envelope.Position = 0;
        var e = Assert.Throws<InvalidDataException>(() => host.Read(envelope));
        Assert.Contains("market", e.Message);
        Assert.Null(host.World);
    }

    /// <summary>
    /// A view of a world some way into its history.
    /// </summary>
    internal static StrategicView SomeView()
    {
        var host = new StrategicHost(new HostSettings { Seed = 7 });
        for (int hour = 0; hour <= 500; hour++) host.Advance(hour, 1);
        return host.View()!;
    }

    [Fact]
    public void The_view_shows_the_world_on_the_map()
    {
        var settings = new HostSettings { Seed = 42, MapInset = 0.1, News = 25 };
        var host = new StrategicHost(settings);
        for (int tick = 0; tick <= 2400; tick++) host.Advance(tick * 0.25, 1);
        var w = host.World!;
        var v = host.View()!;
        Assert.Same(v, host.View()); // made once a day
        Assert.Equal(w.Tick, v.Day);
        Assert.Equal(w.Sites.Count, v.Places.Count);
        Assert.Equal(w.Factions.Size, v.Nations.Count);
        Assert.Equal(w.Armies.Size, v.Armies.Count);
        Assert.Equal(w.Seq, v.LastSeq);
        Assert.Equal(25, v.News.Count);
        Assert.Equal(w.Events[^1].Seq, v.News[^1].Seq);
        Assert.All(v.Places.Concat<object>(v.Armies), x =>
        {
            var (mx, my) = x switch { PlaceView p => (p.MapX, p.MapY), ArmyView a => (a.MapX, a.MapY), _ => (0.0, 0.0) };
            Assert.InRange(mx, 0.1, 0.9);
            Assert.InRange(my, 0.1, 0.9);
        });
        Assert.All(v.Nations, n =>
        {
            Assert.InRange(n.Colour.R, 0, 1);
            Assert.InRange(n.Colour.G, 0, 1);
            Assert.InRange(n.Colour.B, 0, 1);
            Assert.Equal(Sim.SitesOf(w, w.Factions.Get(n.Id)!).Count, n.Places);
        });
        Assert.All(v.Places.Where(p => p.Capital), p => Assert.Equal(p.Id, v.Nation(p.Owner)!.Capital));
        Assert.Contains(v.Places, p => p.Tier is "town" or "city");
        Assert.Matches(@"^Day 600: \d+ nations?, \d+ wars?\. Largest: .+ \(\d+\)", StrategicHost.Report(v));
        Assert.NotEqual(StrategicHost.ColourOf(1), StrategicHost.ColourOf(2));
    }
}
