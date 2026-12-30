using System.Text.Json.Nodes;

namespace ArtOfWar.Core;

/// <summary>
/// A place of the game's world: a town, a village, a ruin. <paramref name="X"/> and <paramref name="Y"/> are 0 to 1 across the game's map.
/// </summary>
/// <param name="Rank">0 a town, 1 a village, an outpost or a camp, 2 a ruin.</param>
/// <param name="Buildings">How many buildings stand there.</param>
public sealed record RealPlace(string Name, double X, double Y, int Rank, int Buildings)
{
    /// <summary>
    /// What the land round the place carries for horses, 0 to 1, as the game's own data has it (<see cref="Hosting.Grazing"/>); null when the
    /// game says nothing of it, and the place's terrain decides.
    /// </summary>
    public double? Pasture { get; init; }
}

/// <summary>
/// Puts the strategic world on the game's: its places, made up by <see cref="WorldGen"/>, become towns that stand in Kenshi, under their own names.
/// No counterpart in the Node server, which knows no game data. Everything else of a place stays: who owns it, its people, its garrison and ground.
/// </summary>
public static class Anchoring
{
    const string Done = "anchored";

    /// <summary>
    /// Whether <paramref name="w"/> stands on the game's towns (<see cref="Anchor"/> has put it there).
    /// </summary>
    public static bool Is(World w) => w.Extra?.ContainsKey(Done) == true;

    /// <summary>
    /// Each place of a world that stands on the game's towns takes what the game says its land carries for horses
    /// (<see cref="RealPlace.Pasture"/>; null where it says nothing, and the terrain decides again): how many changed. A world not on the
    /// game's towns keeps its own.
    /// </summary>
    public static int Graze(World w, IReadOnlyList<RealPlace> places)
    {
        if (!Is(w)) return 0;

        var at = new Dictionary<(double X, double Y), RealPlace>();
        foreach (var p in places) at.TryAdd((p.X * w.Size, p.Y * w.Size), p);
        int changed = 0;
        foreach (var s in w.Sites)
        {
            if (!at.TryGetValue((s.X, s.Y), out var place) || s.Pasture == place.Pasture) continue;

            s.Pasture = place.Pasture;
            changed++;
        }
        return changed;
    }

    /// <summary>
    /// Moves <paramref name="w"/> onto <paramref name="places"/>, once; false when it was already, or when there are fewer of them than it needs. Each
    /// of its places goes to one near it, with little way for all together, and those of a nation stay together. The links between the places are made
    /// anew, and whoever is on the way somewhere takes the new roads there.
    /// </summary>
    public static bool Anchor(World w, IReadOnlyList<RealPlace> places)
    {
        if (Is(w) || places.Count < w.Sites.Count) return false;

        var chosen = places.OrderBy(p => p.Rank).ThenByDescending(p => p.Buildings).ThenBy(p => p.X).ThenBy(p => p.Y).Take(w.Sites.Count).ToList();
        var names = NamesOf(chosen);
        var links = chosen.Select((p, i) => new Site { Id = i, X = p.X * w.Size, Y = p.Y * w.Size, Terrain = "" }).ToList();
        WorldGen.Link(links);
        double Way(int s, int p) => Square(w.Sites[s].X / w.Size - chosen[p].X) + Square(w.Sites[s].Y / w.Size - chosen[p].Y);
        int[] goes = Assign(w.Sites.Count, Way);
        Gather(goes, [.. links.Select(l => l.Neighbors)], s => w.Sites[s].Owner, Way);
        foreach (var s in w.Sites)
        {
            int p = goes[s.Id];
            (s.X, s.Y, s.Name) = (chosen[p].X * w.Size, chosen[p].Y * w.Size, names[p]);
            w.UsedNames.Add(names[p]);
        }
        foreach (var s in w.Sites)
        {
            s.Neighbors.Clear();
            s.Neighbors.AddRange(links[goes[s.Id]].Neighbors.Select(p => Array.IndexOf(goes, p)));
        }

        foreach (var a in w.Armies.Values)
        {
            if (a.Path.Count > 0) (a.Path, a.Progress) = (Armies.FindPath(w, a, a.Path[^1], a.Cross == true) ?? Road(w, a.Site, a.Path[^1]), 0);
        }
        foreach (var m in w.Messengers.Values)
        {
            if (m.Path.Count == 0) continue;
            var way = Road(w, m.Site, m.Path[^1]);
            m.Path.Clear();
            m.Path.AddRange(way);
            m.Progress = 0;
        }
        foreach (var r in w.Routes.Values)
        {
            if (r.Path.Count < 2) continue;
            var (from, way) = (r.Path[0], Road(w, r.Path[0], r.Path[^1]));
            r.Path.Clear();
            r.Path.Add(from);
            r.Path.AddRange(way);
        }
        (w.Extra ??= [])[Done] = true;
        return true;
    }

    /// <summary>
    /// Keeps nations together: two places change where they go when that gives more links within a nation than it costs in way.
    /// </summary>
    static void Gather(int[] goes, List<int>[] links, Func<int, int?> owner, Func<int, int, double> way)
    {
        const double LinkWorth = 0.02; // as much as going a seventh of the map from where it was
        var at = new int[goes.Length]; // who goes to each place
        for (int s = 0; s < goes.Length; s++) at[goes[s]] = s;
        double Good(int p) => links[p].Count(n => owner(at[n]) is int o && o == owner(at[p])) * LinkWorth;
        for (bool better = true; better;)
        {
            better = false;
            for (int p = 0; p < at.Length; p++)
            {
                for (int q = p + 1; q < at.Length; q++)
                {
                    if (owner(at[p]) == owner(at[q])) continue;
                    double before = Good(p) + Good(q) - way(at[p], p) - way(at[q], q);
                    (at[p], at[q]) = (at[q], at[p]);
                    if (Good(p) + Good(q) - way(at[p], p) - way(at[q], q) > before + 1e-9) better = true;
                    else (at[p], at[q]) = (at[q], at[p]);
                }
            }
        }
        for (int p = 0; p < at.Length; p++) goes[at[p]] = p;
    }

    static double Square(double d) => d * d;

    /// <summary>
    /// A name of its own for each: Kenshi has eight places called Hive Village, so those are told apart by the town they are near.
    /// </summary>
    public static List<string> NamesOf(IReadOnlyList<RealPlace> places)
    {
        var count = places.CountBy(p => p.Name).ToDictionary(x => x.Key, x => x.Value);
        var known = places.Where(p => p.Rank == 0 && count[p.Name] == 1).ToList();
        var names = new List<string>();
        var used = new HashSet<string>();
        foreach (var p in places)
        {
            var near = count[p.Name] == 1 ? null : known.MinBy(k => Square(k.X - p.X) + Square(k.Y - p.Y));
            string name = near is null ? p.Name : $"{p.Name} near {near.Name}", one = name;
            for (int n = 2; !used.Add(one); n++) one = near is null ? $"{p.Name} {n}" : $"{p.Name} {n} near {near.Name}";
            names.Add(one);
        }
        return names;
    }

    /// <summary>
    /// The shortest way over the links, without the place it begins at.
    /// </summary>
    static List<int> Road(World w, int from, int to)
    {
        var before = new Dictionary<int, int> { [from] = from };
        var next = new Queue<int>([from]);
        while (next.TryDequeue(out int at) && at != to)
        {
            foreach (int n in w.Sites[at].Neighbors)
            {
                if (before.TryAdd(n, at)) next.Enqueue(n);
            }
        }
        var way = new List<int>();
        for (int at = to; at != from; at = before[at]) way.Insert(0, at); // the links join every place with every other
        return way;
    }

    /// <summary>
    /// For each of <paramref name="n"/> rows a column of its own, at the least cost in all (the Hungarian method, with potentials).
    /// </summary>
    public static int[] Assign(int n, Func<int, int, double> cost)
    {
        var (u, v, row, way) = (new double[n + 1], new double[n + 1], new int[n + 1], new int[n + 1]); // counted from 1; column 0 holds the row being placed
        for (int i = 1; i <= n; i++)
        {
            var least = Enumerable.Repeat(double.PositiveInfinity, n + 1).ToArray();
            var seen = new bool[n + 1];
            int at = 0;
            row[0] = i;
            do
            {
                seen[at] = true;
                int r = row[at], to = 0;
                double delta = double.PositiveInfinity;
                for (int j = 1; j <= n; j++)
                {
                    if (seen[j]) continue;
                    double c = cost(r - 1, j - 1) - u[r] - v[j];
                    if (c < least[j]) (least[j], way[j]) = (c, at);
                    if (least[j] < delta) (delta, to) = (least[j], j);
                }
                for (int j = 0; j <= n; j++)
                {
                    if (seen[j]) (u[row[j]], v[j]) = (u[row[j]] + delta, v[j] - delta);
                    else least[j] -= delta;
                }
                at = to;
            }
            while (row[at] != 0);
            for (; at != 0; at = way[at]) row[at] = row[way[at]];
        }
        var result = new int[n];
        for (int j = 1; j <= n; j++) result[row[j] - 1] = j - 1;
        return result;
    }
}
