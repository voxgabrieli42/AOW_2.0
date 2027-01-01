namespace ArtOfWar.ALife;

/// <summary>
/// A map out of a seed, for tests, long runs and a world with no game under it: places scattered on a square, each joined to its nearest three,
/// the pieces joined into one country. A game's real geography comes in through <see cref="WorldGraph.FromJson"/> instead.
/// </summary>
public static class SyntheticGraph
{
    static readonly string[] s_first = ["Ash", "Bar", "Cor", "Dun", "Esk", "Fal", "Gor", "Hol", "Ir", "Kel", "Lor", "Mar", "Nor", "Os", "Pel", "Rim", "Sor", "Tal", "Ul", "Ver"];
    static readonly string[] s_last = ["by", "dale", "ford", "gate", "ham", "holm", "mere", "mouth", "rock", "stead", "ton", "wick"];

    public static WorldGraph Make(ulong seed, int places = 120, int size = 1000)
    {
        if (places < 1) throw new ArgumentOutOfRangeException(nameof(places));
        const int cells = 3;
        var regions = new List<Region>();
        for (int i = 0; i < cells * cells; i++)
        {
            regions.Add(new Region(i, $"Region {i + 1}", Keyed.Between(Keyed.Hash(seed, i, 0, Purpose.Graph, 1), 0, 180)));
        }

        var at = new List<(int X, int Y)>();
        long apart = (long)size * size / (places * 6L); // squared: places keep some country between them
        for (int n = 0; at.Count < places; n++)
        {
            int x = Keyed.Below(Keyed.Hash(seed, n, 0, Purpose.Graph, 2), size);
            int y = Keyed.Below(Keyed.Hash(seed, n, 0, Purpose.Graph, 3), size);
            if (n < places * 50 && at.Any(p => Square(p, (x, y)) < apart)) continue;
            at.Add((x, y));
        }

        var list = new List<Place>();
        for (int i = 0; i < places; i++)
        {
            int big = Keyed.Between(Keyed.Hash(seed, i, 0, Purpose.Graph, 4), 1, 3);
            int land = Keyed.Below(Keyed.Hash(seed, i, 0, Purpose.Graph, 5), 3); // farmland, ore, or both
            var posts = new int[WorldGraph.PostKinds];
            posts[(int)PostKind.Bed] = 2 * big;
            posts[(int)PostKind.Field] = land == 1 ? 2 : 5 * big;
            posts[(int)PostKind.Mine] = land == 0 ? 0 : 3 * big;
            posts[(int)PostKind.Workshop] = 2 * big;
            posts[(int)PostKind.Market] = big == 1 ? 1 : 2 * big;
            posts[(int)PostKind.Gate] = 2 * big;
            posts[(int)PostKind.Tavern] = 4 * big;
            string name = s_first[Keyed.Below(Keyed.Hash(seed, i, 0, Purpose.Name, 1), s_first.Length)]
                + s_last[Keyed.Below(Keyed.Hash(seed, i, 0, Purpose.Name, 2), s_last.Length)];
            int region = Math.Min(cells - 1, at[i].X * cells / size) + cells * Math.Min(cells - 1, at[i].Y * cells / size);
            list.Add(new Place(i, name, big == 3 ? PlaceKind.Town : PlaceKind.Village, region, at[i].X, at[i].Y, posts));
        }

        var joined = new SortedSet<(int, int)>();
        for (int i = 0; i < places; i++)
        {
            foreach (int j in Enumerable.Range(0, places).Where(j => j != i).OrderBy(j => Square(at[i], at[j])).ThenBy(j => j).Take(3))
            {
                joined.Add((Math.Min(i, j), Math.Max(i, j)));
            }
        }
        JoinPieces(places, at, joined);

        var ways = new List<Edge>();
        foreach (var (a, b) in joined)
        {
            int id = ways.Count;
            int kind = Keyed.Below(Keyed.Hash(seed, id, 0, Purpose.Graph, 6), 10);
            var road = kind < 6 ? RoadKind.Road : kind < 9 ? RoadKind.Track : RoadKind.Wild;
            int danger = road switch
            {
                RoadKind.Road => Keyed.Between(Keyed.Hash(seed, id, 0, Purpose.Graph, 7), 1, 4),
                RoadKind.Track => Keyed.Between(Keyed.Hash(seed, id, 0, Purpose.Graph, 7), 3, 9),
                _ => Keyed.Between(Keyed.Hash(seed, id, 0, Purpose.Graph, 7), 6, 18),
            };
            ways.Add(new Edge(id, a, b, Math.Max(1, Root(Square(at[a], at[b]) * 100)), road, danger));
        }
        return new WorldGraph(regions, list, ways);
    }

    /// <summary>
    /// Joins the nearest two places of different pieces until the country is one piece.
    /// </summary>
    static void JoinPieces(int places, List<(int X, int Y)> at, SortedSet<(int, int)> joined)
    {
        var piece = new int[places];
        while (true)
        {
            for (int i = 0; i < places; i++) piece[i] = i;
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var (a, b) in joined)
                {
                    int low = Math.Min(piece[a], piece[b]);
                    if (piece[a] != low || piece[b] != low)
                    {
                        piece[a] = piece[b] = low;
                        changed = true;
                    }
                }
            }
            (long D, int A, int B) best = (long.MaxValue, -1, -1);
            for (int a = 0; a < places; a++)
            {
                for (int b = a + 1; b < places; b++)
                {
                    if (piece[a] == piece[b]) continue;
                    long d = Square(at[a], at[b]);
                    if (d < best.D) best = (d, a, b);
                }
            }
            if (best.A < 0) return;
            joined.Add((best.A, best.B));
        }
    }

    static long Square((int X, int Y) a, (int X, int Y) b) => (long)(a.X - b.X) * (a.X - b.X) + (long)(a.Y - b.Y) * (a.Y - b.Y);

    /// <summary>
    /// The whole square root, with no floating point: the same on every machine.
    /// </summary>
    public static int Root(long v)
    {
        if (v <= 0) return 0;
        long r = (long)Math.Sqrt(v);
        while (r * r > v) r--;
        while ((r + 1) * (r + 1) <= v) r++;
        return (int)r;
    }
}
