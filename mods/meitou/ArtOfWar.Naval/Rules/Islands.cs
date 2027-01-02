// Islands raised out of the sea (config/islands.json) with Meitou terrain patches (MeitouClient docs/game/terrain-patches.md): each island is a
// patch of raw heightmap samples (18 units apart, height = raw x 9800 / 65535) over its square, owning only the samples it raises, so the sea
// floor round it and any land it touches stay as they were. Kenshi's water is a flat level at Y 100, so ground above 100 is dry.
using System.Text.Json;

namespace ArtOfWar.Naval.Rules;

public sealed record IslandShape
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// The island's centre (world x, z), its radius at the waterline and its highest point above the water (units: 10 a metre).
    /// </summary>
    public float X { get; init; }
    public float Z { get; init; }
    public float Radius { get; init; } = 600;
    public float Peak { get; init; } = 120;

    /// <summary>
    /// How wide the beach is (units, the flat band just over the water) and how ragged the coast (0 round, 1 deeply cut).
    /// </summary>
    public float Beach { get; init; } = 60;
    public float Ragged { get; init; } = 0.35f;

    /// <summary>
    /// How far the underwater slope reaches past the waterline, as a share of the radius.
    /// </summary>
    public float Shelf { get; init; } = 0.4f;

    public int Seed { get; init; } = 1;
}

public sealed class IslandList(IReadOnlyList<IslandShape> islands)
{
    sealed record File
    {
        public List<IslandShape> Islands { get; init; } = [];
    }

    public IReadOnlyList<IslandShape> Islands { get; } = islands;

    public static IslandList Load(string path, Action<string>? log = null)
    {
        if (!System.IO.File.Exists(path)) return new([]);
        try
        {
            var file = JsonSerializer.Deserialize<File>(System.IO.File.ReadAllText(path), HullList.Json) ?? new File();
            return new([.. file.Islands.Where(i => i.Id.Length > 0 && i.Radius > 0)]);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"islands {Path.GetFileName(path)} not read ({e.Message}); no islands raised");
            return new([]);
        }
    }
}

/// <summary>
/// An island's samples: the rectangle (first column and row, size) and the raw values with the mask of samples it owns.
/// </summary>
public sealed record IslandSamples(int Column0, int Row0, int Columns, int Rows, ushort[] Raw, bool[] Owned)
{
    public int OwnedCount => Owned.Count(o => o);
}

public static class Islands
{
    /// <summary>
    /// Kenshi's heightmap: samples per side, spacing, half the world's width, and the raw scale.
    /// </summary>
    public const int HeightmapSize = 64 * 256 + 1;
    public const float SampleSpacing = 18, HalfWorld = 147456, MaxHeight = 9800;

    public static float ToHeight(ushort raw) => raw * MaxHeight / 65535f;

    public static ushort ToRaw(float height) => (ushort)Math.Clamp(MathF.Round(height * 65535f / MaxHeight), 0, 65535);

    /// <summary>
    /// The sample rectangle the island covers (with its shelf), clipped to the map; null when it lies off the map or is too big for one patch.
    /// </summary>
    public static (int Column0, int Row0, int Columns, int Rows)? Box(IslandShape island)
    {
        float reach = island.Radius * (1 + island.Shelf + island.Ragged * 0.5f);
        int c0 = (int)MathF.Floor((island.X - reach + HalfWorld) / SampleSpacing);
        int r0 = (int)MathF.Floor((island.Z - reach + HalfWorld) / SampleSpacing);
        int c1 = (int)MathF.Ceiling((island.X + reach + HalfWorld) / SampleSpacing);
        int r1 = (int)MathF.Ceiling((island.Z + reach + HalfWorld) / SampleSpacing);
        c0 = Math.Max(c0, 0);
        r0 = Math.Max(r0, 0);
        c1 = Math.Min(c1, HeightmapSize - 1);
        r1 = Math.Min(r1, HeightmapSize - 1);
        int columns = c1 - c0 + 1, rows = r1 - r0 + 1;
        if (columns < 2 || rows < 2 || columns > 2049 || rows > 2049) return null;
        return (c0, r0, columns, rows);
    }

    /// <summary>
    /// The height the island wants at a world point: a dome with a flat beach band at the waterline, its coast cut by a few lobes of noise,
    /// falling under the water over its shelf. NaN outside its reach.
    /// </summary>
    public static float Want(IslandShape island, float x, float z)
    {
        float dx = x - island.X, dz = z - island.Z;
        float r = MathF.Sqrt(dx * dx + dz * dz);
        float angle = MathF.Atan2(dz, dx);
        float s = island.Seed * 0.618f;
        float lobes = 1 + island.Ragged * 0.5f * (0.6f * MathF.Sin(3 * angle + s) + 0.3f * MathF.Sin(5 * angle + 2.1f * s) + 0.1f * MathF.Sin(11 * angle + 3.3f * s));
        float coast = island.Radius * lobes;
        float d = r / coast; // 0 centre, 1 waterline
        float shelf = 1 + island.Shelf;
        if (d >= shelf) return float.NaN;

        if (d >= 1)
        {
            // Under water: from the waterline down to a sea floor 30 m down at the shelf's edge.
            float t = (d - 1) / island.Shelf;
            return Sailing.WaterLevel - 300 * t * t * (3 - 2 * t) - 2;
        }

        float beachShare = Math.Clamp(island.Beach / coast, 0, 0.5f);
        if (d >= 1 - beachShare)
        {
            float t = (1 - d) / MathF.Max(beachShare, 1e-3f); // 0 at the water, 1 at the beach's top
            return Sailing.WaterLevel - 2 + 10 * t;
        }

        float inland = (1 - beachShare - d) / MathF.Max(1 - beachShare, 1e-3f); // 0 behind the beach, 1 at the centre
        float hill = inland * inland * (3 - 2 * inland);
        float knolls = 0.12f * MathF.Sin(dx * 0.004f + s) * MathF.Sin(dz * 0.005f + 2 * s);
        return Sailing.WaterLevel + 8 + (island.Peak - 8) * Math.Clamp(hill + knolls * inland, 0, 1.1f);
    }

    /// <summary>
    /// The island's patch over <paramref name="baseRaw"/>, the ground as the world was made in the box (row by row). It owns a sample only where
    /// it raises the ground, so it never digs into land already there.
    /// </summary>
    public static IslandSamples Samples(IslandShape island, (int Column0, int Row0, int Columns, int Rows) box, ReadOnlySpan<ushort> baseRaw)
    {
        var raw = new ushort[box.Columns * box.Rows];
        var owned = new bool[raw.Length];
        for (int j = 0; j < box.Rows; j++)
        for (int i = 0; i < box.Columns; i++)
        {
            int k = j * box.Columns + i;
            ushort under = k < baseRaw.Length ? baseRaw[k] : (ushort)0;
            raw[k] = under;
            float x = (box.Column0 + i) * SampleSpacing - HalfWorld;
            float z = (box.Row0 + j) * SampleSpacing - HalfWorld;
            float want = Want(island, x, z);
            if (float.IsNaN(want) || want <= ToHeight(under)) continue;

            raw[k] = ToRaw(want);
            owned[k] = true;
        }
        return new IslandSamples(box.Column0, box.Row0, box.Columns, box.Rows, raw, owned);
    }
}
