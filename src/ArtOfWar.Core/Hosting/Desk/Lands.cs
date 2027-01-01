namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// A straight piece of a nation's border, from 0 to 1 across the game's map. Its nation's land is on the right of the way from 1 to 2, as seen on a
/// screen whose y grows downwards.
/// </summary>
public readonly record struct Stroke(double X1, double Y1, double X2, double Y2, int Nation);

/// <summary>
/// The nations' borders as strokes, for a map that is drawn with lines: the same lands as <see cref="Borders"/>, whose points suit the game's own map. A
/// place holds what is nearer to it than to any other place, up to <see cref="Reach"/>: a disc cut by the straight lines midway to its neighbours.
/// </summary>
public sealed class Lands
{
    public const double Reach = Borders.Reach;

    /// <summary>
    /// The sides of a disc.
    /// </summary>
    const int Round = 40;

    readonly record struct Side(double X1, double Y1, double X2, double Y2, int Beyond);

    readonly (double X, double Y)[] _places;
    readonly Side[][] _sides;

    Lands((double X, double Y)[] places)
    {
        _places = places;
        _sides = [.. places.Select((_, i) => SidesOf(i))];
    }

    /// <summary>
    /// The lands of these places; <paramref name="before"/>, the last ones made, is used again while the places stand where they stood.
    /// </summary>
    public static Lands Between(IReadOnlyList<PlaceView> places, Lands? before = null)
    {
        var at = places.Select(p => (p.MapX, p.MapY)).ToArray();
        return before is not null && before._places.AsSpan().SequenceEqual(at) ? before : new Lands(at);
    }

    Side[] SidesOf(int place)
    {
        var (px, py) = _places[place];
        var sides = new List<Side>(Round);
        for (int i = 0; i < Round; i++) // clockwise on a screen, so that the inside is on the right
        {
            var (s, c) = Math.SinCos(i * Math.Tau / Round);
            var (s2, c2) = Math.SinCos((i + 1) * Math.Tau / Round);
            sides.Add(new(px + c * Reach, py + s * Reach, px + c2 * Reach, py + s2 * Reach, -1));
        }
        for (int k = 0; k < _places.Length; k++)
        {
            double dx = _places[k].X - px, dy = _places[k].Y - py, far = dx * dx + dy * dy;
            if (k == place || far < 1e-14 || far > 4 * Reach * Reach) continue; // of two on one spot neither cuts the other
            double middle = far / 2;
            double Past(double x, double y) => (x - px) * dx + (y - py) * dy - middle; // above 0: nearer to k
            var kept = new List<Side>(sides.Count + 1);
            (double X, double Y)? leaves = null, enters = null;
            foreach (var s in sides)
            {
                double a = Past(s.X1, s.Y1), b = Past(s.X2, s.Y2);
                if (a <= 0 && b <= 0) kept.Add(s);
                else if (a <= 0 || b <= 0)
                {
                    double t = a / (a - b), x = s.X1 + (s.X2 - s.X1) * t, y = s.Y1 + (s.Y2 - s.Y1) * t;
                    if (a <= 0)
                    {
                        kept.Add(s with { X2 = x, Y2 = y });
                        leaves = (x, y);
                    }
                    else
                    {
                        kept.Add(s with { X1 = x, Y1 = y });
                        enters = (x, y);
                    }
                }
            }
            if (leaves is { } from && enters is { } to) kept.Add(new(from.X, from.Y, to.X, to.Y, k));
            sides = kept;
        }
        return [.. sides.Where(s => Math.Abs(s.X1 - s.X2) + Math.Abs(s.Y1 - s.Y2) > 1e-9)];
    }

    /// <param name="owners">The owner of each place, in the order of the places.</param>
    public List<Stroke> Strokes(IReadOnlyList<int?> owners)
    {
        var strokes = new List<Stroke>();
        for (int i = 0; i < _sides.Length; i++)
        {
            if (owners[i] is not int nation) continue;
            foreach (var s in _sides[i])
            {
                if (s.Beyond >= 0 && owners[s.Beyond] == nation) continue;
                strokes.Add(new(s.X1, s.Y1, s.X2, s.Y2, nation));
            }
        }
        return strokes;
    }
}
