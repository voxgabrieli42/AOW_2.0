// The paddocks of the stables. The game makes everybody of a resident squad at a spot of the squad's house, its horses too, upstairs as well as down;
// a stable's horses belong outside, in the paddock the mod's level data puts up beside the house. leveldata/stables.json says where each one is
// (tools/meitou/Stables writes it with the pieces). A stable whose house is the town's own (a swamp town) has no paddock: its horses stand round it.
using System.Numerics;
using System.Text.Json;

namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// What is done about where a stable's horse stands.
/// </summary>
public enum YardStep : byte
{
    Stay,

    /// <summary>It walks into the paddock.</summary>
    Lead,

    /// <summary>It is put outside: it stands under a roof, perhaps upstairs.</summary>
    Put,
}

/// <summary>
/// A stable's paddock: a fenced rectangle beside its house.
/// </summary>
/// <param name="Turned">Degrees its long side is turned from the map's x.</param>
public sealed record HorseYard(string Town, Vector2 House, Vector2 Middle, float Turned, float Width, float Depth)
{
    /// <summary>
    /// How near its house's middle a dealer is who lives there.
    /// </summary>
    const float AtHome = 250;

    IReadOnlyList<Vector2>? _stalls;

    (float Sin, float Cos) Turn => MathF.SinCos(Turned * MathF.PI / 180);

    /// <summary>
    /// The paddocks a file names; none without the file or with one that cannot be read.
    /// </summary>
    public static IReadOnlyList<HorseYard> Load(string path, Action<string>? log = null)
    {
        if (!File.Exists(path)) return [];
        try
        {
            using var file = JsonDocument.Parse(File.ReadAllText(path));
            static Vector2 At(JsonElement e) => new(e.GetProperty("x").GetSingle(), e.GetProperty("z").GetSingle());
            return [.. file.RootElement.GetProperty("stables").EnumerateArray().Select(s =>
            {
                var paddock = s.GetProperty("paddock");
                return new HorseYard(s.GetProperty("town").GetString() ?? "", At(s.GetProperty("house")), At(paddock), s.GetProperty("turned").GetSingle(),
                    paddock.GetProperty("width").GetSingle(), paddock.GetProperty("depth").GetSingle());
            })];
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"horses: {Path.GetFileName(path)} not read ({e.Message}); the stables' horses stand where the game puts them");
            return [];
        }
    }

    /// <summary>
    /// Whether that spot lies between the fences, and <paramref name="fromTheFence"/> within them.
    /// </summary>
    public bool Holds(Vector2 at, float fromTheFence = 0)
    {
        var (sin, cos) = Turn;
        var d = at - Middle;
        return MathF.Abs(d.X * cos - d.Y * sin) <= Width / 2 - fromTheFence && MathF.Abs(d.X * sin + d.Y * cos) <= Depth / 2 - fromTheFence;
    }

    /// <summary>
    /// Where its horses stand, the row under the awnings first: more places than a stable takes horses, as a post or the feeder may be in the way.
    /// </summary>
    public IReadOnlyList<Vector2> Stalls => _stalls ??= MakeStalls();

    List<Vector2> MakeStalls()
    {
        const float Edge = 26, Apart = 46;
        static (int Count, float Step) Places(float length) =>
            (int)((length - 2 * Edge) / Apart) is var more and > 0 ? (more + 1, (length - 2 * Edge) / more) : (1, 0);

        var (columns, across) = Places(Width);
        var (rows, along) = Places(Depth);
        var (sin, cos) = Turn;
        var stalls = new List<Vector2>();
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                var p = new Vector2((c - (columns - 1) / 2f) * across, (r - (rows - 1) / 2f) * along);
                stalls.Add(Middle + new Vector2(p.X * cos + p.Y * sin, -p.X * sin + p.Y * cos));
            }
        }
        return stalls;
    }

    /// <summary>
    /// The paddock of a dealer who stands there: that of the house they live in; null for one who lives elsewhere.
    /// </summary>
    public static HorseYard? Of(IReadOnlyList<HorseYard> yards, Vector2 dealer) =>
        yards.Where(y => Vector2.Distance(y.House, dealer) <= AtHome).OrderBy(y => Vector2.DistanceSquared(y.House, dealer)).FirstOrDefault();

    /// <summary>
    /// Spots round a house, nearest first: where the horses of a stable without a paddock stand.
    /// </summary>
    public static IEnumerable<Vector2> Round(Vector2 house)
    {
        for (int ring = 0; ring < 7; ring++)
        {
            for (int i = 0; i < 12; i++)
            {
                var (sin, cos) = MathF.SinCos((i + ring % 2 * .5f) * MathF.Tau / 12);
                yield return house + (90 + 30 * ring) * new Vector2(sin, cos);
            }
        }
    }

    /// <summary>
    /// Whether a town's stable stands empty, so that its people move in: the town has the house, and no squad of <paramref name="people"/> (the
    /// template of the stable's) is among its <paramref name="squads"/>, loaded or not. So it is in a world that made the town before the stable
    /// stood there.
    /// </summary>
    public static bool MovesIn(bool hasHouse, string people, IEnumerable<string?> squads) => hasHouse && people.Length > 0 && !squads.Contains(people);

    /// <summary>
    /// What is done about a stable's horse: one under a roof is put outside, as no horse climbs down a stair; one outside its paddock (sold to the
    /// dealer, or back after it bolted) walks in. One that is not <paramref name="free"/> (ridden, down, in a fight, bolting) is left alone.
    /// </summary>
    public static YardStep Step(bool free, bool indoors, bool inYard, bool hasYard) =>
        !free ? YardStep.Stay : indoors ? YardStep.Put : hasYard && !inYard ? YardStep.Lead : YardStep.Stay;
}
