using ArtOfWar.Core;

namespace ArtOfWar.ALife.Hosting;

/// <summary>
/// The strategic world read as a map for people to live on: each site a place, each link a way.
/// </summary>
public static class StrategicMap
{
    /// <summary>
    /// How dangerous each kind of country is when nothing happens, in the order of <see cref="WorldGen.Terrains"/>.
    /// </summary>
    static readonly int[] s_wild = [20, 60, 120, 60, 100, 100];

    /// <summary>
    /// The map of a strategic world as it stands: one region for each kind of terrain, the sites where they are, the links between them
    /// with their true lengths. What a site offers comes from its land, which does not change, so the map stays the same while the world
    /// runs. It changes if the sites are moved (anchored onto a game's towns), and then the people need a new map.
    /// </summary>
    public static WorldGraph Of(World w)
    {
        var regions = WorldGen.Terrains.Select((t, i) => new Region(i, t.Name, s_wild[i])).ToList();
        var places = new List<Place>();
        for (int i = 0; i < w.Sites.Count; i++)
        {
            var s = w.Sites[i];
            if (s.Id != i) throw new ArgumentException($"site {i} of the world has id {s.Id}");
            var posts = new int[WorldGraph.PostKinds];
            // Enough work for the forty people followed in a full town, shared out by what its land gives.
            posts[(int)PostKind.Bed] = 4;
            posts[(int)PostKind.Field] = 4 + (int)Math.Round(s.Fertility * 16);
            posts[(int)PostKind.Mine] = (int)Math.Round(s.Ore * 12);
            posts[(int)PostKind.Workshop] = 6;
            posts[(int)PostKind.Market] = 5;
            posts[(int)PostKind.Gate] = 5;
            posts[(int)PostKind.Tavern] = 10;
            places.Add(new Place(i, s.Name ?? $"Site {i}", PlaceKind.Village, Terrain(s), (int)Math.Round(s.X), (int)Math.Round(s.Y), posts));
        }
        var ways = new List<Edge>();
        foreach (var s in w.Sites)
        {
            foreach (int n in s.Neighbors.Where(n => n > s.Id).Order())
            {
                var a = places[s.Id];
                var b = places[n];
                long square = (long)(a.X - b.X) * (a.X - b.X) + (long)(a.Y - b.Y) * (a.Y - b.Y);
                int rough = (s_wild[a.Region] >= 100 ? 1 : 0) + (s_wild[b.Region] >= 100 ? 1 : 0);
                ways.Add(new Edge(ways.Count, s.Id, n, Math.Max(1, SyntheticGraph.Root(square * 100)), (RoadKind)rough,
                    2 + (s_wild[a.Region] + s_wild[b.Region]) / 24));
            }
        }
        return new WorldGraph(regions, places, ways);
    }

    static int Terrain(Site s)
    {
        int i = Array.FindIndex(WorldGen.Terrains, t => t.Name == s.Terrain);
        return i < 0 ? 0 : i;
    }

    /// <summary>
    /// What the strategic world says of a site now: its people, its owner and how dangerous it is to live there.
    /// </summary>
    public static PlaceState StateOf(World w, Site s) => new((int)Math.Floor(Math.Max(0, s.Pop)), s.Owner ?? -1, Threat(w, s));

    /// <summary>
    /// How dangerous a site is, 0 to 1000: an army of an enemy at the gates, a storm in progress, a conquest a few days old, a town about to
    /// rise. A first measure, to be set against what players find believable.
    /// </summary>
    public static int Threat(World w, Site s)
    {
        int threat = 0;
        foreach (var army in w.Armies.Values)
        {
            if (army.Site != s.Id || army.Faction == s.Owner) continue;
            if (army.Mission == "siege" && army.Target == s.Id) threat = Math.Max(threat, 800);
            else if (s.Owner is int owner && w.Wars.Has(Sim.Key(owner, army.Faction))) threat = Math.Max(threat, 450);
        }
        if (s.Conquered is int day && w.Tick - day <= 5) threat = Math.Max(threat, 500);
        if (s.Unrest is double unrest) threat += (int)(Math.Clamp(unrest / Cities.Rises, 0, 1) * 300);
        return Math.Min(1000, threat);
    }
}

/// <summary>
/// The people of a strategic world. The strategic layer says how many live in each place, who holds it and how dangerous it is; the people
/// live there accordingly. Nothing here writes to the strategic world: with or without its people it runs the same days, to the last bit.
/// What the people do that should matter to it (somebody of note killed on the road) is in their chronicle for the host to read.
/// </summary>
public sealed class Inhabitants
{
    /// <summary>
    /// A strategic day is an hour of the people's day: the game runs twenty-four strategic days in one day of its own.
    /// </summary>
    public const int MinutesPerDay = 60;

    /// <summary>
    /// How much the danger people feel in a place fades in a strategic day once its cause is gone. An army passes in a day; the fear of it
    /// lasts longer, or people would run out and back every hour of their own day.
    /// </summary>
    public const int Fade = 25;

    readonly PlaceState[] _told;
    readonly int _from;
    int _seen;

    public Life Life { get; }

    Inhabitants(Life life, PlaceState[] told, int from)
    {
        Life = life;
        _told = told;
        _from = _seen = from;
    }

    /// <summary>
    /// People for a strategic world as it stands today: their minute 0 is now.
    /// </summary>
    public static Inhabitants Of(World w, LifeSettings? settings = null)
    {
        var told = w.Sites.Select(s => StrategicMap.StateOf(w, s)).ToArray();
        settings ??= new LifeSettings { Seed = BitConverter.DoubleToUInt64Bits(w.Seed) };
        return new Inhabitants(Life.Create(settings, StrategicMap.Of(w), told), told, w.Tick);
    }

    /// <summary>
    /// The people's minute at the end of the strategic day the world is at.
    /// </summary>
    public long MinuteOf(World w) => (long)(w.Tick - _from) * MinutesPerDay;

    /// <summary>
    /// After the strategic world ran: tells the people what changed in each place, and lets them live up to now. True when they got there;
    /// false when <paramref name="budget"/> ran out first (call again, with or without a new day run).
    /// </summary>
    public bool Follow(World w, int budget = int.MaxValue)
    {
        long minute = MinuteOf(w);
        int days = w.Tick - _seen;
        _seen = w.Tick;
        for (int i = 0; i < _told.Length; i++)
        {
            var now = StrategicMap.StateOf(w, w.Sites[i]);
            now = now with { Threat = Math.Max(now.Threat, _told[i].Threat - Fade * days) };
            if (now == _told[i]) continue;
            _told[i] = now;
            Life.Apply(Command.SetPlace(minute + 1, i, now, tag: w.Tick)); // a minute still to come, however far behind the people run
        }
        return Life.AdvanceTo(minute, budget);
    }
}
