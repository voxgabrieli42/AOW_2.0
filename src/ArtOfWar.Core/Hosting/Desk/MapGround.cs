using System.Text.Json;

namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// Where the strategic map lies on the game's: the map API and the war tables speak in points of 0 to <see cref="Size"/>, a view in 0 to 1 across the
/// game's whole map.
/// </summary>
public sealed record MapGround(double Size, GameBounds Game)
{
    const double Extent = MapDocument.Extent;

    /// <summary>
    /// The ground a map document (GET /v1/map) tells of, or null when it is not one.
    /// </summary>
    public static MapGround? Read(string map)
    {
        try
        {
            using var document = JsonDocument.Parse(map);
            var root = document.RootElement;
            double size = root.GetProperty("size").GetDouble();
            var g = root.TryGetProperty("game", out var game) && game.ValueKind == JsonValueKind.Object
                ? new GameBounds(game.GetProperty("minX").GetDouble(), game.GetProperty("maxX").GetDouble(), game.GetProperty("minZ").GetDouble(), game.GetProperty("maxZ").GetDouble())
                : new GameBounds(-Extent, Extent, -Extent, Extent);
            return size > 0 && g.MaxX > g.MinX && g.MaxZ > g.MinZ ? new MapGround(size, g) : null;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    static double To(double at, double size, double low, double high) => ((low + at / size * (high - low)) / Extent + 1) / 2;

    static double From(double at, double size, double low, double high) => Math.Clamp(((at * 2 - 1) * Extent - low) / (high - low), 0, 1) * size;

    public (double X, double Y) ToMap(double x, double y) => (To(x, Size, Game.MinX, Game.MaxX), To(y, Size, Game.MinZ, Game.MaxZ));

    public (double X, double Y) FromMap(double x, double y) => (From(x, Size, Game.MinX, Game.MaxX), From(y, Size, Game.MinZ, Game.MaxZ));
}
