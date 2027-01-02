// Hull classes as config/hulls.json gives them, in metres and metres a second as a shipwright would state them; the rules read them in world
// units (10 a metre). Stand-in hulls come from the Three Kingdoms pipeline (aow_boat_*): waterline at height 0, bow along +Z in Kenshi.
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArtOfWar.Naval.Rules;

/// <summary>
/// One class of boat.
/// </summary>
public sealed record HullKind
{
    public const float UnitsPerMetre = 10;

    public string Id { get; init; } = "";
    public string Name { get; init; } = "";

    /// <summary>
    /// The hull's Kenshi mesh (assets/), and the mesh it leaves when it sinks or breaks up.
    /// </summary>
    public string Mesh { get; init; } = "";
    public string Wreck { get; init; } = "";

    public float LengthM { get; init; } = 8;
    public float BeamM { get; init; } = 3;

    /// <summary>
    /// Height of the main deck over the waterline, and how deep the keel goes under it (metres).
    /// </summary>
    public float DeckM { get; init; } = 0.6f;
    public float DraftM { get; init; } = 0.5f;

    /// <summary>
    /// Top speed through still water with everything pulling (metres a second), and how quickly it gets there (seconds to most of it).
    /// </summary>
    public float TopSpeedMs { get; init; } = 4;
    public float SpeedUpSeconds { get; init; } = 8;

    /// <summary>
    /// Fastest turn at speed, degrees a second.
    /// </summary>
    public float TurnDegrees { get; init; } = 12;

    /// <summary>
    /// What drives it, as shares of its top speed: sails with a good wind, oars with every bench manned. A raft's pole and a sampan's sculling
    /// oar count as oars.
    /// </summary>
    public float Sail { get; init; }
    public float Oars { get; init; } = 1;

    /// <summary>
    /// Rowers for full oar power (0: no benches; the helmsman alone poles or sculls).
    /// </summary>
    public int Rowers { get; init; }

    /// <summary>
    /// Characters it carries besides its helmsman, rowers included.
    /// </summary>
    public int Capacity { get; init; } = 6;

    public float Hull { get; init; } = 300;

    /// <summary>
    /// Whether it may run up on a beach to land people (rafts, sampans, barges); others stop at a dock or anchor off and send people over
    /// the side.
    /// </summary>
    public bool Beaches { get; init; }

    /// <summary>
    /// Whether it is built to ram (mengchong): it takes a third of the damage a ram deals.
    /// </summary>
    public bool Ram { get; init; }

    /// <summary>
    /// Explicit deck rectangles in metres (x across, z along, bow +z): [minX, minZ, maxX, maxZ, heightM]. Empty: one deck over most of the hull.
    /// </summary>
    public float[][] Decks { get; init; } = [];

    /// <summary>
    /// Where the helmsman stands, metres (x, y, z) in the hull's frame. Empty: on the deck at the stern.
    /// </summary>
    public float[] Helm { get; init; } = [];

    public float Length => LengthM * UnitsPerMetre;
    public float Beam => BeamM * UnitsPerMetre;
    public float DeckHeight => DeckM * UnitsPerMetre;
    public float Draft => DraftM * UnitsPerMetre;
    public float TopSpeed => TopSpeedMs * UnitsPerMetre;
    public float TurnRate => TurnDegrees * MathF.PI / 180;

    /// <summary>
    /// The deck rectangles in world units: (min x, min z, max x, max z) and the deck height.
    /// </summary>
    public IReadOnlyList<(Vector2 Min, Vector2 Max, float Height)> DeckAreas =>
        field ??= Decks.Length > 0
            ? [.. Decks.Where(d => d.Length >= 5).Select(d => (new Vector2(d[0], d[1]) * UnitsPerMetre, new Vector2(d[2], d[3]) * UnitsPerMetre, d[4] * UnitsPerMetre))]
            : [(new Vector2(-Beam * 0.38f, -Length * 0.42f), new Vector2(Beam * 0.38f, Length * 0.42f), DeckHeight)];

    public Vector3 HelmAt => Helm.Length >= 3
        ? new Vector3(Helm[0], Helm[1], Helm[2]) * UnitsPerMetre
        : new Vector3(0, DeckHeight, -Length * 0.4f);
}

/// <summary>
/// The hull classes, read once per session.
/// </summary>
public sealed class HullList(IReadOnlyList<HullKind> kinds)
{
    sealed record File
    {
        public List<HullKind> Hulls { get; init; } = [];
    }

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public IReadOnlyList<HullKind> Kinds { get; } = kinds;

    public HullKind? For(string id) => Kinds.FirstOrDefault(k => string.Equals(k.Id, id, StringComparison.OrdinalIgnoreCase));

    public static HullList Load(string path, Action<string>? log = null)
    {
        if (!System.IO.File.Exists(path)) return new([]);
        try
        {
            var file = JsonSerializer.Deserialize<File>(System.IO.File.ReadAllText(path), Json) ?? new File();
            return new([.. file.Hulls.Where(k => k.Id.Length > 0 && k.LengthM > 0 && k.TopSpeedMs > 0)]);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"hulls {Path.GetFileName(path)} not read ({e.Message}); no boats");
            return new([]);
        }
    }
}
