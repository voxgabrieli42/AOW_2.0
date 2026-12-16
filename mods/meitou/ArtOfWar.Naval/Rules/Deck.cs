// Where people stand on a boat: spots spread over the deck rectangles, rowers on the benches first (amidships, both sides), then passengers.
// Everything here is in the hull's own frame (x across, y up from the waterline, z along with the bow at +z).
using System.Numerics;

namespace ArtOfWar.Naval.Rules;

public static class Deck
{
    /// <summary>
    /// Room each standing character takes (units: about 0.9 m).
    /// </summary>
    public const float Spacing = 9;

    /// <summary>
    /// The spots of <paramref name="hull"/>, as many as it carries: the first <see cref="HullKind.Rowers"/> are the benches.
    /// </summary>
    public static IReadOnlyList<Vector3> Spots(HullKind hull)
    {
        var all = new List<(Vector3 At, float Score)>();
        foreach (var (min, max, height) in hull.DeckAreas)
        {
            for (float z = min.Y + Spacing / 2; z <= max.Y - Spacing / 2 + 0.01f; z += Spacing)
            for (float x = min.X + Spacing / 2; x <= max.X - Spacing / 2 + 0.01f; x += Spacing)
            {
                var at = new Vector3(x, height, z);
                if (Vector2.Distance(new(x, z), new(hull.HelmAt.X, hull.HelmAt.Z)) < Spacing) continue; // the helm's own room
                // Benches: amidships and at the rails first.
                float score = MathF.Abs(z) / MathF.Max(1, hull.Length) - MathF.Abs(x) / MathF.Max(1, hull.Beam);
                all.Add((at, score));
            }
        }

        var ordered = all.OrderBy(s => s.Score).ThenBy(s => s.At.Z).ThenBy(s => s.At.X).Select(s => s.At).ToList();
        if (ordered.Count == 0) ordered.Add(new Vector3(0, hull.DeckHeight, 0));
        // A small hull packs people closer than the spacing rather than refuse its stated load.
        while (ordered.Count < hull.Capacity) ordered.Add(ordered[ordered.Count % Math.Max(1, all.Count)] + new Vector3(0, 0, 2.5f * (ordered.Count / Math.Max(1, all.Count))));
        return ordered.Take(hull.Capacity).ToList();
    }

    public static Vector3 ToWorld(Vector3 local, Vector3 position, Quaternion rotation) => position + Vector3.Transform(local, rotation);

    public static Vector3 ToLocal(Vector3 world, Vector3 position, Quaternion rotation) =>
        Vector3.Transform(world - position, Quaternion.Conjugate(rotation));

    /// <summary>
    /// Whether <paramref name="world"/> is close enough to board: within <paramref name="reach"/> of the hull's side on the flat, whatever the
    /// height (from a pier, a beach or the water).
    /// </summary>
    public static bool InReach(HullKind hull, Vector3 world, Vector3 position, Quaternion rotation, float reach)
    {
        var local = ToLocal(world, position, rotation);
        float dx = MathF.Max(0, MathF.Abs(local.X) - hull.Beam / 2);
        float dz = MathF.Max(0, MathF.Abs(local.Z) - hull.Length / 2);
        return dx * dx + dz * dz <= reach * reach;
    }
}
