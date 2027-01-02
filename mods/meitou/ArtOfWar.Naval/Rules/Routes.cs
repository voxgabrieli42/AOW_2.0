// Ferry routes between islands (config/routes.json): a hull sails its stops in a loop, waits at each, and anyone may step aboard while it is
// docked. The autopilot is the same helm a player uses (throttle and rudder), so a ferry obeys the same sailing rules and runs aground the same.
using System.Numerics;
using System.Text.Json;

namespace ArtOfWar.Naval.Rules;

public sealed record FerryStop
{
    public string Name { get; init; } = "";

    /// <summary>
    /// Where the ferry lies at the stop (world x, z) and the way its bow points there (degrees, the game's yaw).
    /// </summary>
    public float X { get; init; }
    public float Z { get; init; }
    public float Heading { get; init; }

    /// <summary>
    /// Points it steers through on the way to this stop from the one before, round a headland ([x, z] each).
    /// </summary>
    public float[][] Via { get; init; } = [];

    public Vector2 At => new(X, Z);
}

public sealed record FerryRoute
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Hull { get; init; } = "";

    /// <summary>
    /// The faction that runs it (a name from the game's data; empty: none, a neutral ferry no one attacks).
    /// </summary>
    public string Faction { get; init; } = "";

    public float WaitSeconds { get; init; } = 60;

    /// <summary>
    /// Fare per passenger and stop (cats). Shown on the ferry; not yet taken.
    /// </summary>
    public int Fare { get; init; }

    public bool Enabled { get; init; } = true;
    public List<FerryStop> Stops { get; init; } = [];
}

public sealed class RouteList(IReadOnlyList<FerryRoute> routes)
{
    sealed record File
    {
        public List<FerryRoute> Routes { get; init; } = [];
    }

    public IReadOnlyList<FerryRoute> Routes { get; } = routes;

    public static RouteList Load(string path, Action<string>? log = null)
    {
        if (!System.IO.File.Exists(path)) return new([]);
        try
        {
            var file = JsonSerializer.Deserialize<File>(System.IO.File.ReadAllText(path), HullList.Json) ?? new File();
            return new([.. file.Routes.Where(r => r.Id.Length > 0 && r.Stops.Count >= 2)]);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"routes {Path.GetFileName(path)} not read ({e.Message}); no ferries");
            return new([]);
        }
    }
}

/// <summary>
/// Where a ferry is in its loop.
/// </summary>
public enum FerryPhase : byte
{
    Docked,
    Sailing,
}

/// <summary>
/// A ferry's place in its route: the stop it is bound for (or lies at), the waypoint of the way there, and how long it has waited.
/// </summary>
public struct FerryLeg
{
    public int Stop;
    public int Via;
    public FerryPhase Phase;
    public float Waited;
}

public static class Autopilot
{
    /// <summary>
    /// How near a waypoint counts as passed, and a stop as reached (units).
    /// </summary>
    public const float ViaReach = 60, DockReach = 25;

    /// <summary>
    /// The point the ferry steers for now.
    /// </summary>
    public static Vector2 Aim(FerryRoute route, FerryLeg leg)
    {
        var stop = route.Stops[leg.Stop];
        return leg.Via < stop.Via.Length && stop.Via[leg.Via].Length >= 2 ? new Vector2(stop.Via[leg.Via][0], stop.Via[leg.Via][1]) : stop.At;
    }

    /// <summary>
    /// The helm for a boat at <paramref name="m"/> making for <paramref name="aim"/>: full ahead, slowing to dock at a final aim, the rudder
    /// toward it (hard over when it lies far off the bow).
    /// </summary>
    public static HelmOrder Steer(Motion m, HullKind hull, Vector2 aim, bool final)
    {
        float distance = Vector2.Distance(m.Position, aim);
        float off = Sailing.Wrap(Sailing.YawTo(m.Position, aim) - m.Yaw);
        float rudder = Math.Clamp(off * 2.5f, -1, 1);
        float throttle = 1;
        if (final)
        {
            float slowFrom = MathF.Max(hull.Length * 3, 150);
            throttle = Math.Clamp(distance / slowFrom, 0.15f, 1);
        }
        if (MathF.Abs(off) > 1.6f) throttle = MathF.Min(throttle, 0.35f); // turn short before running on
        return new HelmOrder(throttle, rudder);
    }

    /// <summary>
    /// Advances the leg for a ferry at <paramref name="m"/> and gives its helm: waits at a stop, then sails through the vias to the next.
    /// </summary>
    public static HelmOrder Advance(FerryRoute route, ref FerryLeg leg, Motion m, HullKind hull, float dt)
    {
        if (route.Stops.Count == 0) return HelmOrder.Idle;
        leg.Stop %= route.Stops.Count;

        if (leg.Phase == FerryPhase.Docked)
        {
            leg.Waited += dt;
            if (leg.Waited < route.WaitSeconds) return HelmOrder.Idle;
            leg = new FerryLeg { Stop = (leg.Stop + 1) % route.Stops.Count, Via = 0, Phase = FerryPhase.Sailing };
        }

        var stop = route.Stops[leg.Stop];
        bool final = leg.Via >= stop.Via.Length;
        var aim = Aim(route, leg);
        float distance = Vector2.Distance(m.Position, aim);
        if (!final && distance < ViaReach)
        {
            leg.Via++;
            return Steer(m, hull, Aim(route, leg), leg.Via >= stop.Via.Length);
        }
        if (final && distance < DockReach)
        {
            leg.Phase = FerryPhase.Docked;
            leg.Waited = 0;
            return HelmOrder.Idle;
        }
        return Steer(m, hull, aim, final);
    }
}
