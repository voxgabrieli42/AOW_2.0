using System.IO.Compression;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core.Hosting;

/// <summary>
/// The strategic world run inside a game, on the game's clock: it is made the first time the game ticks (from the game world's seed unless the
/// settings name one), steps a day whenever the clock says one is due and catches up a few days a tick after a jump, saves into the game's
/// save and makes the views the game draws. Nothing here knows the game: a mod calls it from its own system, on the thread that ticks.
/// </summary>
public sealed class StrategicHost(HostSettings settings)
{
    /// <summary>
    /// The save's magic number ("AoW1" read as a little-endian integer) and format.
    /// </summary>
    const int Magic = 0x31576F41, Format = 1;

    /// <summary>
    /// Worlds hosted so far in this process: each world a host makes or loads takes the next number as its epoch, so views of two worlds never
    /// share one, even across hosts (a game makes a new host for every new game and every load, while what reads the views lives on).
    /// </summary>
    static int s_epochs;

    StrategicView? _view;
    int _epoch;
    byte[]? _unread;

    /// <summary>
    /// Held by whoever works with the world. A game runs it on one thread; a server also answers players from others (<see cref="MapApi"/>).
    /// </summary>
    public Lock Gate { get; } = new();

    /// <summary>
    /// A world to begin with in place of a new one, as the Node server saves it (<c>data/world.json</c>): its nations, its players and their keys go on
    /// here, at this game's pace. Null, the usual: a world of its own.
    /// </summary>
    public string? BeginWith { get; init; }

    /// <summary>
    /// On a server everybody shares, a world that cannot be read is never replaced by a new one: there is none until somebody has looked, and the save
    /// keeps what it held.
    /// </summary>
    public bool Careful { get; init; }

    /// <summary>
    /// The places of the game's world, which the strategic world's become (<see cref="Anchoring"/>), or null to leave those where they are. Set before
    /// <see cref="Advance"/>; a world is moved once, also one that was made or saved without this.
    /// </summary>
    public IReadOnlyList<RealPlace>? Places { get; set; }

    (World? World, IReadOnlyList<RealPlace>? Places) _grazed;

    /// <summary>
    /// Why there is no world (<see cref="Careful"/>), or null.
    /// </summary>
    public string? Trouble { get; private set; }

    public HostSettings Settings { get; } = settings;

    /// <summary>
    /// The strategic world, or null before the first tick of a game that was not loaded with one.
    /// </summary>
    public World? World { get; private set; }

    /// <summary>
    /// The game hour the strategic world's day 0 lies at: the clock is read against it, so a world keeps its pace across saves.
    /// </summary>
    public double StartHours { get; private set; }

    /// <summary>
    /// The number of the world held now: another one after a new world is made or loaded.
    /// </summary>
    public int Epoch => _epoch;

    /// <summary>
    /// Something other than a day changed the world (a player's order): the next view is made again.
    /// </summary>
    public void Changed() => _view = null;

    /// <summary>
    /// The strategic world's seed for a game world's seed: the settings' own if they name one, else one of the 2³² seeds the Node server takes
    /// (mulberry32 reads a seed as an unsigned 32-bit number), never 0.
    /// </summary>
    public static double SeedFor(HostSettings settings, ulong gameSeed)
    {
        if (settings.Seed != 0) return settings.Seed;
        uint folded = (uint)(gameSeed ^ (gameSeed >> 32));
        return folded == 0 ? 1 : folded;
    }

    /// <summary>
    /// The strategic days due at <paramref name="gameHours"/>.
    /// </summary>
    public long DaysDue(double gameHours) => (long)Math.Floor((gameHours - StartHours) * Settings.DaysPerGameHour + 1e-9);

    /// <summary>
    /// One game tick: makes the world if there is none yet (its day 0 is now), then runs the days due, at most
    /// <see cref="HostSettings.MaxDaysPerTick"/>. Returns the days run.
    /// </summary>
    public int Advance(double gameHours, ulong gameSeed)
    {
        if (!double.IsFinite(gameHours)) return 0;
        if (Trouble is not null) return 0;

        if (World is null)
        {
            if (BeginWith is not null)
            {
                try
                {
                    World = Sound(Persist.Deserialize(File.ReadAllText(BeginWith)));
                }
                catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
                {
                    Trouble = $"the world to begin with, {BeginWith}, could not be read: {e.Message}";
                    return 0;
                }
            }
            World ??= Sim.CreateWorld(new WorldOptions(Seed: SeedFor(Settings, gameSeed), Sites: Settings.Sites, StartFactions: Settings.StartFactions));
            StartHours = gameHours - World.Tick / Settings.DaysPerGameHour; // the day it is at is now
            _view = null;
            _epoch = Interlocked.Increment(ref s_epochs);
        }
        if (Places is not null && Anchoring.Anchor(World, Places))
        {
            _view = null;
            _epoch = Interlocked.Increment(ref s_epochs);
        }
        if (Places is not null && (!ReferenceEquals(_grazed.World, World) || !ReferenceEquals(_grazed.Places, Places)))
        {
            _grazed = (World, Places); // once for this world on these places: what the game says each one's land carries for horses
            if (Anchoring.Graze(World, Places) > 0) _view = null;
        }
        int ran = 0;
        while (ran < Settings.MaxDaysPerTick && World.Tick < DaysDue(gameHours))
        {
            Sim.Step(World);
            ran++;
        }
        if (ran > 0) _view = null;
        return ran;
    }

    /// <summary>
    /// The view of the world as it is now (made again only after a day ran or a load), or null with no world.
    /// </summary>
    public StrategicView? View() => World is null ? null : _view ??= MakeView(World, Settings, _epoch);

    // ───────────── Saving ─────────────

    /// <summary>
    /// Writes the strategic world (persist.js's format, gzipped, so a save can also be read by the Node server) and the game hour of its day 0.
    /// A game saved before the first tick writes no world.
    /// </summary>
    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (_unread is not null)
        {
            writer.Write(_unread);
            return;
        }
        writer.Write(Magic);
        writer.Write(Format);
        writer.Write(World is not null);
        if (World is null) return;
        writer.Write(StartHours);
        byte[] packed = Pack(Persist.Serialize(World));
        writer.Write(packed.Length);
        writer.Write(packed);
    }

    /// <summary>
    /// Reads what <see cref="Write"/> wrote. Something else (another mod's data, a damaged save) throws <see cref="InvalidDataException"/> and
    /// leaves the host as it was.
    /// </summary>
    public void Read(Stream stream)
    {
        if (!Careful)
        {
            Load(stream);
            return;
        }
        using var kept = new MemoryStream();
        stream.CopyTo(kept);
        kept.Position = 0;
        (_unread, Trouble) = (null, null);
        try
        {
            Load(kept);
        }
        catch (InvalidDataException e)
        {
            (_unread, World, _view) = (kept.ToArray(), null, null);
            Trouble = $"the save's strategic world could not be read: {e.Message}";
            throw;
        }
    }

    static World Sound(World world) =>
        world.Trade is null ? world : throw new InvalidDataException("the world has a players' market (trade.js), which the C# port does not run yet");

    void Load(Stream stream)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (reader.ReadInt32() != Magic || reader.ReadInt32() != Format) throw new InvalidDataException("not an Art of War save, or one of a newer format");
            if (!reader.ReadBoolean())
            {
                World = null;
                _view = null;
                _epoch = Interlocked.Increment(ref s_epochs);
                return;
            }
            double start = reader.ReadDouble();
            int length = reader.ReadInt32();
            if (!double.IsFinite(start) || length <= 0) throw new InvalidDataException("damaged Art of War save");
            byte[] packed = reader.ReadBytes(length);
            if (packed.Length != length) throw new InvalidDataException("truncated Art of War save");
            var world = Sound(Persist.Deserialize(Unpack(packed)));
            (World, StartHours, _view) = (world, start, null);
            _epoch = Interlocked.Increment(ref s_epochs);
        }
        catch (EndOfStreamException e)
        {
            throw new InvalidDataException("truncated Art of War save", e);
        }
    }

    static byte[] Pack(string text)
    {
        using var buffer = new MemoryStream();
        using (var gz = new GZipStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            gz.Write(System.Text.Encoding.UTF8.GetBytes(text));
        }
        return buffer.ToArray();
    }

    static string Unpack(byte[] packed)
    {
        try
        {
            using var gz = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
            using var reader = new StreamReader(gz, System.Text.Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            throw new InvalidDataException("damaged Art of War save", e);
        }
    }

    // ───────────── Views ─────────────

    /// <summary>
    /// The colour of a nation on the map: hues a golden angle apart by id, so neighbours rarely look alike, kept the same for the nation's life.
    /// </summary>
    public static (double R, double G, double B) ColourOf(int faction)
    {
        double hue = (faction * 0.618033988749895) % 1.0;
        return FromHsv(hue, 0.65, 0.95);
    }

    static (double, double, double) FromHsv(double h, double s, double v)
    {
        double i = Math.Floor(h * 6), f = h * 6 - i, p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s);
        return ((int)i % 6) switch
        {
            0 => (v, t, p),
            1 => (q, v, p),
            2 => (p, v, t),
            3 => (p, q, v),
            4 => (t, p, v),
            _ => (v, p, q),
        };
    }

    /// <summary>
    /// Where a point of the strategic map lies on the game's map (fractions of it), after the inset.
    /// </summary>
    public static (double X, double Y) MapPoint(World w, double x, double y, double inset)
    {
        double size = w.Size > 0 ? w.Size : 1;
        double span = 1 - 2 * inset;
        return (inset + Math.Clamp(x / size, 0, 1) * span, inset + Math.Clamp(y / size, 0, 1) * span);
    }

    /// <summary>
    /// The point of the strategic map that <see cref="MapPoint"/> draws at a place of the game's map; one in the margin falls on the edge.
    /// </summary>
    public static (double X, double Y) WorldPoint(World w, double mapX, double mapY, double inset)
    {
        double span = 1 - 2 * inset;
        return (Math.Clamp((mapX - inset) / span, 0, 1) * w.Size, Math.Clamp((mapY - inset) / span, 0, 1) * w.Size);
    }

    /// <summary>
    /// The view of <paramref name="w"/>. It only reads the world: making it draws no random number and changes nothing, so a game that makes views
    /// runs the same strategic world as one that does not.
    /// </summary>
    public static StrategicView MakeView(World w, HostSettings settings, int epoch = 0)
    {
        double inset = settings.MapInset;
        var lords = new Dictionary<int, int>();
        foreach (var (vassal, v) in w.Vassals) lords[vassal] = v.Lord;

        var standing = PublicMap.Standings(w);
        var nations = new List<NationView>();
        foreach (var f in w.Factions.Values)
        {
            nations.Add(new NationView(f.Id, f.Name, f.Leader, f.Kind, f.Empire is not null, f.Ai, Sim.SitesOf(w, f).Count, f.Members.Count, f.Treasury,
                f.Cohesion, f.Capital, lords.TryGetValue(f.Id, out int lord) ? lord : null, ColourOf(f.Id)) { Standing = standing[f.Id] });
        }

        var besieged = new HashSet<int>();
        var fighting = new HashSet<int>();
        foreach (var a in w.Armies.Values)
        {
            if (a.Mission == "siege") besieged.Add(a.Site);
        }
        foreach (var b in w.Battles?.Values ?? [])
        {
            if (b.Result is not null) continue;
            foreach (var side in b.Sides) fighting.UnionWith(side.Armies);
        }

        var places = new List<PlaceView>(w.Sites.Count);
        foreach (var s in w.Sites)
        {
            var (mx, my) = MapPoint(w, s.X, s.Y, inset);
            string tier = s.Tier >= 0 && s.Tier < WorldGen.Tiers.Length ? WorldGen.Tiers[s.Tier].Name : "camp";
            places.Add(new PlaceView(s.Id, s.Name ?? $"Place {s.Id}", mx, my, tier, s.Owner, s.Owner is int o && w.Factions.Get(o)?.Capital == s.Id, s.Pop,
                s.Garrison, s.Terrain, s.Colony?.Kind, besieged.Contains(s.Id)));
        }

        var armies = new List<ArmyView>();
        foreach (var a in w.Armies.Values)
        {
            var here = w.Sites[a.Site];
            double x = here.X, y = here.Y;
            int? next = a.Path.Count > 0 ? a.Path[0] : null;
            if (next is int n && n >= 0 && n < w.Sites.Count)
            {
                double cost = Math.Max(1, Armies.HopCost(w, a.Site, n));
                double along = Math.Clamp(a.Progress / cost, 0, 0.95);
                x += (w.Sites[n].X - x) * along;
                y += (w.Sites[n].Y - y) * along;
            }
            var (mx, my) = MapPoint(w, x, y, inset);
            string name = a.Name is { Length: > 0 } named ? named : $"{Sim.FactionName(w, a.Faction)} army {a.Id}";
            armies.Add(new ArmyView(a.Id, a.Faction, name, mx, my, a.Site, next, a.Troops, a.Morale, a.Mission, fighting.Contains(a.Id)));
        }

        var battles = new List<BattleView>();
        foreach (var b in w.Battles?.Values ?? [])
        {
            if (b.Result is not null) continue;
            var s = w.Sites[b.Site];
            var (mx, my) = MapPoint(w, s.X, s.Y, inset);
            battles.Add(new BattleView(b.Id, b.Site, mx, my, b.Stage, [.. b.Sides.Select(x => x.Faction)], b.Start));
        }

        var news = new List<NewsView>();
        for (int i = Math.Max(0, w.Events.Count - settings.News); i < w.Events.Count; i++)
        {
            var e = w.Events[i];
            news.Add(new NewsView(e.Seq, e.Tick, e.Type, e.Category, e.Text, e.Faction, e.Site));
        }

        return new StrategicView(epoch, w.Tick, nations, places, armies, battles, news, w.Seq, w.Wars.Size, w.Alliances.Size);
    }

    /// <summary>
    /// A short report of the world for a notice line: the day, how many nations and wars, and the three largest nations.
    /// </summary>
    public static string Report(StrategicView v)
    {
        var top = v.Nations.OrderByDescending(n => n.Places).ThenBy(n => n.Id).Take(3).Select(n => $"{n.Name} ({n.Places})");
        string wars = v.Wars == 1 ? "1 war" : $"{v.Wars} wars";
        string nations = v.Nations.Count == 1 ? "1 nation" : $"{v.Nations.Count} nations";
        return $"Day {v.Day}: {nations}, {wars}. Largest: {string.Join(", ", top)}.";
    }

    /// <summary>
    /// The numbers the game's state hash takes from the strategic world: they change with every day run and with any divergence.
    /// </summary>
    public IEnumerable<double> HashParts()
    {
        if (World is not { } w) yield break;
        yield return w.Tick;
        yield return w.Rng.State;
        yield return w.Seq;
        yield return w.Factions.Size;
        yield return w.Armies.Size;
        yield return StartHours;
        yield return JsMath.Round(w.Factions.Values.Sum(f => f.Treasury));
    }
}
