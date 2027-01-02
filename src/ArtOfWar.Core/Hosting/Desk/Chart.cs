namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// The part of the game's map (0 to 1 on each axis) a frame of so many pixels shows. At zoom 1 the whole map is in the frame, with some room round it for
/// what stands at its edge.
/// </summary>
public sealed class Chart
{
    public const double Most = 12, Step = 1.25, Room = 0.93;

    double _x = 0.5, _y = 0.5;

    public double Width { get; private set; } = 1;

    public double Height { get; private set; } = 1;

    public double Zoom { get; private set; } = 1;

    /// <summary>
    /// How many pixels the whole map measures now.
    /// </summary>
    public double Scale => Math.Min(Width, Height) * Room * Zoom;

    public void Frame(double width, double height)
    {
        (Width, Height) = (Math.Max(1, width), Math.Max(1, height));
        Keep();
    }

    public (double X, double Y) ToScreen(double x, double y) => ((x - _x) * Scale + Width / 2, (y - _y) * Scale + Height / 2);

    public (double X, double Y) ToMap(double x, double y) => ((x - Width / 2) / Scale + _x, (y - Height / 2) / Scale + _y);

    public void Fit() => (Zoom, _x, _y) = (1, 0.5, 0.5);

    public void Focus(double x, double y, double zoom)
    {
        Zoom = Math.Clamp(zoom, 1, Most);
        (_x, _y) = (x, y);
    }

    public void Drag(double dx, double dy)
    {
        (_x, _y) = (_x - dx / Scale, _y - dy / Scale);
        Keep();
    }

    /// <summary>
    /// Closer (above 0) or farther by <paramref name="steps"/>; the point of the map under the pointer stays there, unless the frame would leave the map.
    /// </summary>
    public void Wheel(double x, double y, double steps)
    {
        var under = ToMap(x, y);
        Zoom = Math.Clamp(Zoom * Math.Pow(Step, Math.Clamp(steps, -50, 50)), 1, Most);
        var now = ToMap(x, y);
        (_x, _y) = (_x + under.X - now.X, _y + under.Y - now.Y);
        Keep();
    }

    /// <summary>
    /// The middle of the frame stays on the map; the whole map stays in the middle.
    /// </summary>
    void Keep() => (_x, _y) = Zoom <= 1 ? (0.5, 0.5) : (Math.Clamp(_x, 0, 1), Math.Clamp(_y, 0, 1));
}
