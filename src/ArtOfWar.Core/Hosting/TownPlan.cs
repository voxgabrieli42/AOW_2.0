namespace ArtOfWar.Core.Hosting;

/// <summary>
/// What to do about the magistrate who stands in a game town (<see cref="TownPlan.Keeper"/>).
/// </summary>
public enum KeeperStep
{
    /// <summary>As it is.</summary>
    Leave,

    /// <summary>Nobody stands there and somebody should: they come.</summary>
    Seat,

    /// <summary>Somebody stands there and nobody should: they go.</summary>
    Unseat,

    /// <summary>Somebody else keeps the place now: the one who stands there goes and the new one comes.</summary>
    Change,
}

/// <summary>
/// A town gate as the game's data has it: where it stands, and the bearing along the wall it stands in (the game's yaw of the gate, in radians: 0
/// along +Z, a quarter turn along +X). The road through the gate crosses that at right angles.
/// </summary>
public readonly record struct TownGate(double X, double Z, double Yaw);

/// <summary>
/// The strategic world's towns in the game (docs/mechanics/CITIES.md "In the game"), as far as it can be decided without the game: who should stand in a
/// town as its magistrate, and where its works go. The game mod's <c>TownSystem</c> asks here and does it with the game's own means; the game's
/// world is the only record of what stands there, so nothing here keeps any.
/// </summary>
public static class TownPlan
{
    /// <summary>
    /// Strategic days a town is without its magistrate in the game after the one who stood there was killed, unless somebody else keeps the place
    /// before that.
    /// </summary>
    public const int Mourning = 10;

    /// <summary>
    /// Of a town's works, how many stand in the game at most: a town gets crowded, and a work nobody mans is for show.
    /// </summary>
    public const int MostWorks = 6;

    const string Prefix = "magistrate:";

    /// <summary>
    /// The tag of the squad that is place <paramref name="site"/>'s magistrate, <paramref name="name"/>, in the game: it says whose it is after a
    /// load, when the game has given every squad a new number.
    /// </summary>
    public static string Tag(int site, string name) => $"{Prefix}{site}:{name}";

    /// <summary>
    /// The place and the name in a <see cref="Tag"/>; null for anything else.
    /// </summary>
    public static (int Site, string Name)? Read(string? tag)
    {
        if (tag is null || !tag.StartsWith(Prefix, StringComparison.Ordinal)) return null;

        int colon = tag.IndexOf(':', Prefix.Length);
        if (colon < 0 || !int.TryParse(tag.AsSpan(Prefix.Length, colon - Prefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int site)) return null;

        return (site, tag[(colon + 1)..]);
    }

    /// <summary>
    /// What to do about a town's magistrate in the game. <paramref name="wanted"/> is the name of who keeps the place (null: nobody does, or a
    /// player's own character does), <paramref name="standing"/> the name the one in the game goes by (null: nobody stands there),
    /// <paramref name="fell"/> who was killed there last and on which strategic day, and <paramref name="today"/> the day it is. One who was
    /// killed is not there again the next morning: the town is without them for <see cref="Mourning"/> days, or until somebody else keeps it.
    /// </summary>
    public static KeeperStep Keeper(string? wanted, string? standing, (string Name, int Day)? fell, int today)
    {
        if (wanted is null) return standing is null ? KeeperStep.Leave : KeeperStep.Unseat;
        if (standing is not null) return standing == wanted ? KeeperStep.Leave : KeeperStep.Change;

        return fell is { } f && f.Name == wanted && today - f.Day < Mourning ? KeeperStep.Leave : KeeperStep.Seat;
    }

    /// <summary>
    /// How many of a town's works to raise in the game (above 0) or to take down (below): <paramref name="wanted"/> of a kind stand in the
    /// strategic world, <paramref name="standing"/> in the game, and <paramref name="others"/> works of other kinds stand or will stand there.
    /// </summary>
    public static int Works(int wanted, int standing, int others = 0) => Math.Clamp(wanted, 0, Math.Max(0, MostWorks - others)) - standing;

    /// <summary>
    /// Units (a tenth of a metre) from a gate to a work beside it: into the town, and along the wall to a side of the gate.
    /// </summary>
    public const double Inside = 100, Flank = 200;

    /// <summary>
    /// Half the width of the road through a gate that no work may stand on, and how far that road is kept clear outside and inside the gate.
    /// </summary>
    public const double Lane = 80, LaneOut = 350, LaneIn = 450;

    /// <summary>
    /// The least distance between two works, how far from where it was meant a work may be put to find free ground, and the step of that search.
    /// </summary>
    public const double Apart = 110, Reach = 180, Step = 30;

    /// <summary>
    /// The ring round the middle of a town without gates on which its works go; one with gates has it at six tenths of the way to them, and never
    /// nearer than <see cref="LeastRing"/> nor farther than <see cref="MostRing"/>.
    /// </summary>
    public const double Ring = 420, LeastRing = 200, MostRing = 900;

    /// <summary>
    /// A work stands against something: ground that is not free within <see cref="Hug"/> on one side, and free ground <see cref="Open"/> and twice
    /// that away on the other and <see cref="Open"/> to both hands, so that whoever walks there passes. Where nothing stands near, it takes open
    /// ground: free <see cref="Room"/> away all round.
    /// </summary>
    public const double Hug = 35, Open = 45, Room = 60;

    /// <summary>
    /// Where <paramref name="count"/> more works go in a town whose middle is (<paramref name="cx"/>, <paramref name="cz"/>), the middle of its
    /// buildings: first beside its <paramref name="gates"/>, inside the walls and to a side of each along its wall, one at every gate before a
    /// second at any; then on a ring round the middle, inside the gates when there are any. The road through a gate runs across its wall, whatever
    /// the middle of the town lies like, and inside is the side of the wall the middle is on. Each work is put near where it was meant, on ground
    /// that is <paramref name="free"/> (the game says: walkable, under no roof), off every gate's road and at least <see cref="Apart"/> from the
    /// works already <paramref name="taken"/> and from one another: by choice against a wall or a house with the way past it open
    /// (<see cref="Hug"/>), else on open ground (<see cref="Room"/>), and never where it would stand in a lane. A place where a work stands
    /// already, or within <see cref="Reach"/> of it (it may have been put aside for want of ground), has its work and gets no second. Fewer than
    /// asked when the town has no such ground; the same answer for the same town every time.
    /// </summary>
    public static List<(double X, double Z)> Spots(double cx, double cz, IReadOnlyList<TownGate> gates, int count, Func<double, double, bool> free,
        IReadOnlyList<(double X, double Z)>? taken = null)
    {
        var chosen = new List<(double X, double Z)>();
        if (count <= 0) return chosen;

        // Each gate with the way along its wall (W) and the way into the town across it (U).
        var lanes = new List<(double X, double Z, double Wx, double Wz, double Ux, double Uz)>();
        foreach (var g in gates)
        {
            double wx = Math.Sin(g.Yaw), wz = Math.Cos(g.Yaw), ux = wz, uz = -wx;
            if (ux * (cx - g.X) + uz * (cz - g.Z) < 0) (ux, uz) = (-ux, -uz);
            lanes.Add((g.X, g.Z, wx, wz, ux, uz));
        }

        var wished = new List<(double X, double Z)>();
        foreach (int side in new[] { 1, -1 })
            foreach (var l in lanes) wished.Add((l.X + l.Ux * Inside + l.Wx * Flank * side, l.Z + l.Uz * Inside + l.Wz * Flank * side));
        double ring = lanes.Count > 0 ? Math.Clamp(0.6 * lanes.Average(l => Math.Sqrt(Square(cx - l.X) + Square(cz - l.Z))), LeastRing, MostRing) : Ring;
        for (int i = 0; i < 8; i++) wished.Add((cx + ring * Math.Cos(i * Math.PI / 4), cz + ring * Math.Sin(i * Math.PI / 4)));

        bool OnRoad(double x, double z) => lanes.Any(l =>
        {
            double along = (x - l.X) * l.Ux + (z - l.Z) * l.Uz, across = Math.Abs((x - l.X) * l.Wx + (z - l.Z) * l.Wz);
            return across < Lane && along > -LaneOut && along < LaneIn;
        });
        IEnumerable<(double X, double Z)> Works() => (taken ?? []).Concat(chosen);
        bool Good(double x, double z) => !OnRoad(x, z) && Works().All(t => Square(t.X - x) + Square(t.Z - z) >= Apart * Apart) && free(x, z);
        bool Against(double x, double z) => Around.Any(d => !free(x + d.X * Hug, z + d.Z * Hug) && free(x - d.X * Open, z - d.Z * Open) && free(x - d.X * Open * 2, z - d.Z * Open * 2)
            && free(x - d.Z * Open, z + d.X * Open) && free(x + d.Z * Open, z - d.X * Open));
        bool InTheOpen(double x, double z) => Around.All(d => free(x + d.X * Room, z + d.Z * Room));

        foreach (var (wx, wz) in wished)
        {
            if (chosen.Count >= count) break;
            if (Works().Any(t => Square(t.X - wx) + Square(t.Z - wz) <= Reach * Reach)) continue; // this place has its work

            // Where it was meant, then round it, farther and farther.
            var near = new List<(double X, double Z)> { (wx, wz) };
            for (double r = Step; r <= Reach; r += Step) near.AddRange(Around.Select(d => (wx + d.X * r, wz + d.Z * r)));
            near.RemoveAll(p => !Good(p.X, p.Z));
            int at = near.FindIndex(p => Against(p.X, p.Z));
            if (at < 0) at = near.FindIndex(p => InTheOpen(p.X, p.Z));
            if (at >= 0) chosen.Add(near[at]);
        }
        return chosen;
    }

    /// <summary>
    /// The eight ways round a point.
    /// </summary>
    static readonly (double X, double Z)[] Around = [.. Enumerable.Range(0, 8).Select(i => (Math.Cos(i * Math.PI / 4), Math.Sin(i * Math.PI / 4)))];

    static double Square(double v) => v * v;
}
