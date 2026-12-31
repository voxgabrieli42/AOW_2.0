namespace ArtOfWar.Core.Hosting;

/// <summary>
/// A point on a nation's border, just inside its land: <paramref name="X"/> and <paramref name="Y"/> are 0 to 1 across the game's map. The
/// <paramref name="Fine"/> ones lie between the others, for a map that is zoomed in.
/// </summary>
public readonly record struct BorderPoint(double X, double Y, int Nation, bool Fine);

/// <summary>
/// The nations' borders. A place holds the land that is nearer to it than to any other, up to <see cref="Reach"/> away; a nation's land is that of its
/// places, and the land round a place nobody owns is nobody's. Where two nations meet, each has a line of its own along the border.
/// </summary>
public sealed class Borders
{
    /// <summary>
    /// How far a place's land reaches, how far a nation's line lies from the border itself, and how many steps the map is looked at in.
    /// </summary>
    public const double Reach = 0.075, Inside = 0.0018;
    const int Steps = 384;

    readonly (double X, double Y)[] _places;

    /// <summary>
    /// For each crossing of the grid the place whose land it is, or -1.
    /// </summary>
    readonly short[] _land = new short[(Steps + 1) * (Steps + 1)];

    Borders((double X, double Y)[] places)
    {
        _places = places;
        for (int j = 0; j <= Steps; j++)
        {
            for (int i = 0; i <= Steps; i++) _land[j * (Steps + 1) + i] = (short)Nearest(i / (double)Steps, j / (double)Steps);
        }
    }

    /// <summary>
    /// The borders between these places; <paramref name="before"/>, the last ones made, is used again while the places stand where they stood.
    /// </summary>
    public static Borders Between(IReadOnlyList<PlaceView> places, Borders? before = null)
    {
        var at = places.Select(p => (p.MapX, p.MapY)).ToArray();
        return before is not null && before._places.AsSpan().SequenceEqual(at) ? before : new Borders(at);
    }

    int Nearest(double x, double y)
    {
        int best = -1;
        double least = Reach * Reach;
        for (int k = 0; k < _places.Length; k++)
        {
            double dx = _places[k].X - x, dy = _places[k].Y - y, d = dx * dx + dy * dy;
            if (d < least) (best, least) = (k, d);
        }
        return best;
    }

    /// <param name="owners">The owner of each place, in the order of the places.</param>
    public List<BorderPoint> Points(IReadOnlyList<int?> owners)
    {
        var points = new List<BorderPoint>();
        for (int j = 0; j <= Steps; j++)
        {
            for (int i = 0; i <= Steps; i++)
            {
                int here = _land[j * (Steps + 1) + i];
                if (i < Steps) Crossing(here, _land[j * (Steps + 1) + i + 1], i, j, 1, 0, j % 2 != 0);
                if (j < Steps) Crossing(here, _land[(j + 1) * (Steps + 1) + i], i, j, 0, 1, i % 2 != 0);
            }
        }
        return points;

        void Crossing(int a, int b, int i, int j, int right, int down, bool fine)
        {
            if (a == b) return;
            int? from = a < 0 ? null : owners[a], to = b < 0 ? null : owners[b];
            if (from == to) return;

            // The border crosses this step: where, by halves. Only the two places at its ends matter.
            double lo = 0, hi = 1;
            for (int k = 0; k < 8; k++)
            {
                double mid = (lo + hi) / 2;
                if (Closer(a, b, (i + right * mid) / Steps, (j + down * mid) / Steps)) lo = mid;
                else hi = mid;
            }
            double x = (i + right * lo) / Steps, y = (j + down * lo) / Steps;

            // Straight across the border, from a's side to b's.
            var (nx, ny) = a < 0 ? (_places[b].X - x, _places[b].Y - y) : b < 0 ? (x - _places[a].X, y - _places[a].Y) : (_places[b].X - _places[a].X, _places[b].Y - _places[a].Y);
            double length = Math.Max(1e-9, Math.Sqrt(nx * nx + ny * ny));
            (nx, ny) = (nx / length * Inside, ny / length * Inside);
            if (from is int f) points.Add(new(x - nx, y - ny, f, fine));
            if (to is int t) points.Add(new(x + nx, y + ny, t, fine));
        }
    }

    /// <summary>
    /// Whether a point is <paramref name="a"/>'s rather than <paramref name="b"/>'s; -1 is the land out of every place's reach.
    /// </summary>
    bool Closer(int a, int b, double x, double y)
    {
        double Away(int k) => k < 0 ? Reach * Reach : (_places[k].X - x) * (_places[k].X - x) + (_places[k].Y - y) * (_places[k].Y - y);
        return Away(a) < Away(b);
    }
}
