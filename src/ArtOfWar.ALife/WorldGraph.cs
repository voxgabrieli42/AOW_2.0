using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArtOfWar.ALife;

/// <summary>
/// What a place offers somebody to do. A place says how many of each it has (<see cref="Place.Posts"/>).
/// </summary>
public enum PostKind : byte
{
    /// <summary>
    /// A bed for a stranger. People sleep at home without one.
    /// </summary>
    Bed,
    Field,
    Mine,
    Workshop,
    Market,
    Gate,

    /// <summary>
    /// A seat for a guest.
    /// </summary>
    Tavern,
}

public enum PlaceKind : byte
{
    Town,
    Village,
    Camp,
    Crossing,
    Ruin,
}

public enum RoadKind : byte
{
    Road,
    Track,
    Wild,
}

/// <summary>
/// A stretch of country: places belong to one. <paramref name="Threat"/> is how dangerous it is when nothing in particular happens, 0 to 1000.
/// </summary>
public sealed record Region(int Id, string Name, int Threat);

/// <summary>
/// Somewhere people can be. <paramref name="X"/> and <paramref name="Y"/> are only for drawing and for a game to find the place: nothing in
/// the simulation measures with them. <paramref name="Posts"/> holds a count for each <see cref="PostKind"/>, in its order.
/// </summary>
public sealed record Place(int Id, string Name, PlaceKind Kind, int Region, int X, int Y, int[] Posts)
{
    public int PostsOf(PostKind kind) => Posts[(int)kind];
}

/// <summary>
/// A way between two places, walked in either direction. <paramref name="Length"/> is in paces; <paramref name="Danger"/> is the chance in a
/// thousand that somebody walking it alone is set upon when the country is quiet.
/// </summary>
public sealed record Edge(int Id, int A, int B, int Length, RoadKind Kind, int Danger)
{
    /// <summary>
    /// What walking it costs: its length, more for a track and more again across open country. Ten times the paces of a road.
    /// </summary>
    public long Cost => (long)Length * Kind switch { RoadKind.Road => 10, RoadKind.Track => 15, _ => 25 };

    public int Other(int place) => place == A ? B : A;
}

/// <summary>
/// The map everything in a world stands on: regions, places and the ways between them, in whole numbers. Armies, caravans and single people
/// can ask it the same three questions (where something is, what is there, what it costs to get there), and a game answers the fourth, how to
/// walk the last metres, itself. It is data: a generator makes one, an exporter reads one out of a game, and the simulation only reads it.
/// What changes while a world runs (a road cut, who holds a town) is state of the world, not of the map.
/// </summary>
public sealed class WorldGraph
{
    /// <summary>
    /// The version of the format written by <see cref="ToJson"/>.
    /// </summary>
    public const int Format = 1;

    public const int PostKinds = 7;

    readonly List<int>[] _ways;

    public IReadOnlyList<Region> Regions { get; }

    public IReadOnlyList<Place> Places { get; }

    public IReadOnlyList<Edge> Edges { get; }

    /// <summary>
    /// A number that changes when anything of the map does. A save keeps it, and is only read back onto the same map.
    /// </summary>
    public ulong Hash { get; }

    public WorldGraph(IEnumerable<Region> regions, IEnumerable<Place> places, IEnumerable<Edge> edges)
    {
        Regions = [.. regions];
        Places = [.. places];
        Edges = [.. edges];
        for (int i = 0; i < Regions.Count; i++)
        {
            if (Regions[i].Id != i) throw new ArgumentException($"region {i} has id {Regions[i].Id}: ids count from 0 without gaps");
        }
        _ways = new List<int>[Places.Count];
        for (int i = 0; i < Places.Count; i++)
        {
            var p = Places[i];
            if (p.Id != i) throw new ArgumentException($"place {i} has id {p.Id}: ids count from 0 without gaps");
            if (p.Region < 0 || p.Region >= Regions.Count) throw new ArgumentException($"place {i} is in region {p.Region}, which is not on the map");
            if (p.Posts.Length != PostKinds) throw new ArgumentException($"place {i} has {p.Posts.Length} post counts, not {PostKinds}");
            if (p.Posts.Any(n => n < 0)) throw new ArgumentException($"place {i} has a negative post count");
            _ways[i] = [];
        }
        var seen = new HashSet<(int, int)>();
        for (int i = 0; i < Edges.Count; i++)
        {
            var e = Edges[i];
            if (e.Id != i) throw new ArgumentException($"way {i} has id {e.Id}: ids count from 0 without gaps");
            if (e.A < 0 || e.A >= Places.Count || e.B < 0 || e.B >= Places.Count) throw new ArgumentException($"way {i} joins a place that is not on the map");
            if (e.A == e.B) throw new ArgumentException($"way {i} joins place {e.A} to itself");
            if (e.Length <= 0) throw new ArgumentException($"way {i} has no length");
            if (e.Danger is < 0 or > 1000) throw new ArgumentException($"way {i} has a danger of {e.Danger}, outside 0 to 1000");
            if (!seen.Add((Math.Min(e.A, e.B), Math.Max(e.A, e.B)))) throw new ArgumentException($"way {i} joins two places already joined");
            _ways[e.A].Add(i);
            _ways[e.B].Add(i);
        }
        Hash = HashOf();
    }

    /// <summary>
    /// The ways that leave a place, lowest id first.
    /// </summary>
    public IReadOnlyList<int> WaysFrom(int place) => _ways[place];

    /// <summary>
    /// True when every place can be reached from every other.
    /// </summary>
    public bool Connected => Places.Count == 0 || Tree(0).Count(e => e >= 0) == Places.Count - 1;

    /// <summary>
    /// For each place, the way by which the cheapest route from <paramref name="from"/> arrives at it: -1 for <paramref name="from"/> itself
    /// and for a place that cannot be reached. Ways marked in <paramref name="closed"/> are not walked. Equal routes are settled by the ids of
    /// places, so the same map always gives the same tree.
    /// </summary>
    public int[] Tree(int from, bool[]? closed = null)
    {
        var by = new int[Places.Count];
        var cost = new long[Places.Count];
        Array.Fill(by, -1);
        Array.Fill(cost, long.MaxValue);
        cost[from] = 0;
        var open = new PriorityQueue<int, (long, int)>();
        open.Enqueue(from, (0, from));
        while (open.TryDequeue(out int at, out var was))
        {
            if (was.Item1 != cost[at]) continue; // a dearer way to a place already settled
            foreach (int id in _ways[at])
            {
                if (closed is not null && closed[id]) continue;
                var e = Edges[id];
                int to = e.Other(at);
                long c = cost[at] + e.Cost;
                if (c >= cost[to]) continue;
                cost[to] = c;
                by[to] = id;
                open.Enqueue(to, (c, to));
            }
        }
        return by;
    }

    /// <summary>
    /// The ways to walk from <paramref name="from"/> to <paramref name="to"/> on a tree made by <see cref="Tree"/> from <paramref name="from"/>,
    /// in order; empty when they are the same place, null when there is no way.
    /// </summary>
    public int[]? Follow(int[] tree, int from, int to)
    {
        if (from == to) return [];
        if (tree[to] < 0) return null;
        var back = new List<int>();
        for (int at = to; at != from; at = Edges[tree[at]].Other(at)) back.Add(tree[at]);
        back.Reverse();
        return [.. back];
    }

    public int[]? Route(int from, int to, bool[]? closed = null) => Follow(Tree(from, closed), from, to);

    ulong HashOf()
    {
        var h = new Fnv();
        h.Add(Format);
        h.Add(Regions.Count);
        foreach (var r in Regions)
        {
            h.Add(r.Name);
            h.Add(r.Threat);
        }
        h.Add(Places.Count);
        foreach (var p in Places)
        {
            h.Add(p.Name);
            h.Add((int)p.Kind);
            h.Add(p.Region);
            h.Add(p.X);
            h.Add(p.Y);
            foreach (int n in p.Posts) h.Add(n);
        }
        h.Add(Edges.Count);
        foreach (var e in Edges)
        {
            h.Add(e.A);
            h.Add(e.B);
            h.Add(e.Length);
            h.Add((int)e.Kind);
            h.Add(e.Danger);
        }
        return h.Value;
    }

    static readonly JsonSerializerOptions s_json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    sealed record PlaceDoc(int Id, string Name, PlaceKind Kind, int Region, int X, int Y, Dictionary<PostKind, int> Posts);

    sealed record Doc(int Format, List<Region> Regions, List<PlaceDoc> Places, List<Edge> Ways);

    /// <summary>
    /// The map as a document a person can read and an exporter can write: the format a game's own geography is brought in with.
    /// </summary>
    public string ToJson()
    {
        var places = Places.Select(p => new PlaceDoc(p.Id, p.Name, p.Kind, p.Region, p.X, p.Y,
            Enumerable.Range(0, PostKinds).Where(k => p.Posts[k] > 0).ToDictionary(k => (PostKind)k, k => p.Posts[k]))).ToList();
        return JsonSerializer.Serialize(new Doc(Format, [.. Regions], places, [.. Edges]), s_json);
    }

    public static WorldGraph FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<Doc>(json, s_json) ?? throw new InvalidDataException("the map is empty");
        if (doc.Format != Format) throw new InvalidDataException($"the map is in format {doc.Format}; this reads format {Format}");
        if (doc.Regions is null || doc.Places is null || doc.Ways is null) throw new InvalidDataException("the map lacks regions, places or ways");
        try
        {
            return new WorldGraph(doc.Regions, doc.Places.Select(p =>
            {
                var posts = new int[PostKinds];
                foreach (var (kind, n) in p.Posts ?? []) posts[(int)kind] = n;
                return new Place(p.Id, p.Name ?? "", p.Kind, p.Region, p.X, p.Y, posts);
            }), doc.Ways);
        }
        catch (ArgumentException e)
        {
            throw new InvalidDataException(e.Message, e);
        }
    }
}

/// <summary>
/// FNV-1a over 64 bits, fed whole numbers and text: the hash of maps and of saved worlds.
/// </summary>
public struct Fnv
{
    ulong _h;
    bool _begun;

    public readonly ulong Value => _begun ? _h : 0xcbf29ce484222325UL;

    public void Add(byte b)
    {
        if (!_begun)
        {
            _h = 0xcbf29ce484222325UL;
            _begun = true;
        }
        _h = (_h ^ b) * 0x100000001b3UL;
    }

    public void Add(int v)
    {
        for (int i = 0; i < 4; i++) Add((byte)(v >> (8 * i)));
    }

    public void Add(long v)
    {
        for (int i = 0; i < 8; i++) Add((byte)(v >> (8 * i)));
    }

    public void Add(string s)
    {
        Add(s.Length);
        foreach (char c in s) Add((int)c);
    }

    public void Add(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes) Add(b);
    }
}
