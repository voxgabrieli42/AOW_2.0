using System.Globalization;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// The world map (strategic-server/src/world.js <c>generateWorld</c>): sites scattered with a minimum spacing, terrain and names drawn, each
/// linked to its three nearest, then the separate pieces joined by their closest pair.
/// </summary>
public static class WorldGen
{
    public static readonly Terrain[] Terrains =
    [
        new("plains", 1.0, 0.5, 0.9, 0, 0.3),
        new("forest", 1.2, 0.4, 0.7, 0, 0.3),
        new("desert", 1.0, 0.05, 0.3, 0.1, 0.5),
        new("hills", 1.4, 0.2, 0.5, 0.3, 0.8),
        new("swamp", 1.1, 0.2, 0.5, 0, 0.2),
        new("mountain", 1.6, 0.05, 0.25, 0.5, 1.0),
    ];

    public static readonly Tier[] Tiers =
    [
        new("camp", 0, 2),
        new("outpost", 20, 4),
        new("village", 50, 6),
        new("town", 110, 9),
        new("city", 240, 13),
    ];

    public static World Generate(double seed = 1, int sites = 120, double size = 1000)
    {
        var rng = new Rng(seed);
        var points = Scatter(rng, sites, size);
        var list = MakeSites(rng, points);
        var used = NameSites(rng, list);
        LinkNearest(list);
        JoinPieces(list);
        return new World { Seed = seed, Size = size, Rng = rng, Sites = list, UsedNames = new JsSet<string>(used) };
    }

    static List<(double X, double Y)> Scatter(Rng rng, int sites, double size)
    {
        var points = new List<(double X, double Y)>();
        double minDist = size * 0.7 / Math.Sqrt(sites);
        for (int tries = 0; points.Count < sites && tries < sites * 80; tries++)
        {
            double x = rng.Range(0, size), y = rng.Range(0, size);
            if (points.All(p => JsMath.Hypot(p.X - x, p.Y - y) >= minDist)) points.Add((x, y));
        }
        return points;
    }

    static List<Site> MakeSites(Rng rng, List<(double X, double Y)> points)
    {
        var list = new List<Site>(points.Count);
        for (int id = 0; id < points.Count; id++)
        {
            var t = rng.Pick(Terrains);
            double fertility = rng.Range(t.FertilityLo, t.FertilityHi);
            double ore = rng.Range(t.OreLo, t.OreHi);
            list.Add(new Site
            {
                Id = id, X = points[id].X, Y = points[id].Y, Terrain = t.Name, Defense = t.Defense, Fertility = fertility, Ore = ore,
                Herd = JsMath.Round(JsMath.Round(HorseRules.Cap * HorseRules.Pasture(t.Name)) * HorseRules.Start), // wild horses round the place
            });
        }
        return list;
    }

    static JsSet<string> NameSites(Rng rng, List<Site> list)
    {
        var used = new JsSet<string>();
        foreach (var site in list)
        {
            for (int k = 0; k < 20; k++)
            {
                string n = Names.PlaceName(rng, site.Terrain);
                if (used.Has(n)) continue;
                used.Add(n);
                site.Name = n;
                break;
            }
            if (string.IsNullOrEmpty(site.Name)) site.Name = "Site " + site.Id.ToString(CultureInfo.InvariantCulture);
        }
        return used;
    }

    /// <summary>
    /// Links the places anew, after they moved (<see cref="Anchoring"/>).
    /// </summary>
    internal static void Link(List<Site> list)
    {
        LinkNearest(list);
        JoinPieces(list);
    }

    static void LinkNearest(List<Site> list)
    {
        foreach (var site in list)
        {
            var others = list.Select(o => o.Id).Where(i => i != site.Id).ToList();
            others.SortJs((a, b) => Distance(list, site.Id, a) - Distance(list, site.Id, b));
            foreach (int n in others.Take(3)) Link(list, site.Id, n);
        }
    }

    static void JoinPieces(List<Site> list)
    {
        while (true)
        {
            var (piece, count) = Pieces(list);
            if (count == 1) return;

            (int A, int B, double D)? best = null;
            foreach (var a in list)
            {
                foreach (var b in list)
                {
                    if (piece[a.Id] >= piece[b.Id]) continue;
                    double d = Distance(list, a.Id, b.Id);
                    if (best is null || d < best.Value.D) best = (a.Id, b.Id, d);
                }
            }
            Link(list, best!.Value.A, best.Value.B);
        }
    }

    /// <summary>
    /// Each site's piece number, found depth first from the sites in order with an explicit stack, as world.js labels them.
    /// </summary>
    static (int[] Piece, int Count) Pieces(List<Site> list)
    {
        var piece = Enumerable.Repeat(-1, list.Count).ToArray();
        int count = 0;
        foreach (var site in list)
        {
            if (piece[site.Id] != -1) continue;

            var stack = new Stack<int>();
            stack.Push(site.Id);
            piece[site.Id] = count;
            while (stack.Count > 0)
            {
                foreach (int n in list[stack.Pop()].Neighbors)
                {
                    if (piece[n] != -1) continue;
                    piece[n] = count;
                    stack.Push(n);
                }
            }
            count++;
        }
        return (piece, count);
    }

    static void Link(List<Site> list, int a, int b)
    {
        if (a == b || list[a].Neighbors.Contains(b)) return;

        list[a].Neighbors.Add(b);
        list[b].Neighbors.Add(a);
    }

    static double Distance(List<Site> list, int a, int b) => JsMath.Hypot(list[a].X - list[b].X, list[a].Y - list[b].Y);
}
