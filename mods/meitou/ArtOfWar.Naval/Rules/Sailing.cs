// How a boat moves: a flat-water model on the ground plane, deterministic so every machine of a one-world server reaches the same place.
// Thrust is a share of the hull's top speed from its sails (by the angle to the wind) and its oars (by the benches manned and the rowers'
// strength); quadratic drag holds it at its top speed; the rudder turns it only while water flows past it. Water is the game's flat level
// (Y 100); a keel that meets the ground runs aground.
using System.Numerics;

namespace ArtOfWar.Naval.Rules;

/// <summary>
/// The wind over the sea at a moment: where it blows toward (a yaw, as the game's: facing (sin, cos)) and its strength, 0 calm to 1 a gale.
/// </summary>
public readonly record struct Wind(float Toward, float Strength)
{
    /// <summary>
    /// The wind of the world at <paramref name="seconds"/> of game time: a slow veer round a prevailing way and gusts, from the seed alone, so
    /// no machine needs it sent.
    /// </summary>
    public static Wind At(double seconds, float prevailing, ulong seed)
    {
        double phase = (seed % 10007) * 0.001;
        double h = seconds / 3600; // game hours
        float veer = (float)(0.6 * Math.Sin(h * 0.37 + phase) + 0.25 * Math.Sin(h * 1.9 + phase * 3));
        float strength = (float)(0.55 + 0.25 * Math.Sin(h * 0.53 + phase * 2) + 0.1 * Math.Sin(seconds / 47.0 + phase));
        return new Wind(Sailing.Wrap(prevailing + veer), Math.Clamp(strength, 0.1f, 1));
    }
}

/// <summary>
/// What the helm asks of a boat: throttle (oars, and the sails set when above 0; backing water below 0) and rudder (-1 to port, +1 to
/// starboard), each -1 to 1.
/// </summary>
public readonly record struct HelmOrder(float Throttle, float Rudder)
{
    public static HelmOrder Idle => default;

    public HelmOrder Clamped => new(Math.Clamp(Throttle, -1, 1), Math.Clamp(Rudder, -1, 1));
}

/// <summary>
/// Who works the boat this tick: whether someone holds the helm and how well (seamanship 0 to 100), and how many rowers pull and how strong
/// they are (mean of strength and athletics, 0 to 100).
/// </summary>
public readonly record struct Crew(bool Helmed, float Seamanship, int Rowers, float RowerStrength)
{
    public static Crew None => default;
}

/// <summary>
/// A boat's motion state on the water.
/// </summary>
public struct Motion
{
    public Vector2 Position;
    public float Yaw;
    public float Speed;
    public float TurnRate;
    public float Heel;
    public bool Aground;

    public readonly Vector2 Forward => Sailing.Forward(Yaw);
}

public static class Sailing
{
    public const float WaterLevel = 100;

    public static Vector2 Forward(float yaw) => new(MathF.Sin(yaw), MathF.Cos(yaw));

    public static Vector2 Starboard(float yaw)
    {
        var f = Forward(yaw);
        return new(-f.Y, f.X);
    }

    public static float Wrap(float angle)
    {
        angle %= MathF.Tau;
        if (angle > MathF.PI) angle -= MathF.Tau;
        if (angle < -MathF.PI) angle += MathF.Tau;
        return angle;
    }

    /// <summary>
    /// The yaw that faces from <paramref name="from"/> to <paramref name="to"/>.
    /// </summary>
    public static float YawTo(Vector2 from, Vector2 to) => MathF.Atan2(to.X - from.X, to.Y - from.Y);

    /// <summary>
    /// The share of a sail's power at <paramref name="offWind"/>, the angle between the bow and the way the wind blows toward (0: running
    /// before it, pi: head to wind). A junk's battened sail points high: nothing inside 40 degrees of the wind's eye, best on a beam reach.
    /// </summary>
    public static float PointOfSail(float offWind)
    {
        float a = MathF.Abs(Wrap(offWind)) * 180 / MathF.PI; // 0 running .. 180 in irons
        if (a > 140) return 0;                                  // in irons
        if (a > 115) return 0.45f * (140 - a) / 25;             // pinching up to close-hauled
        if (a > 70) return 0.45f + 0.55f * (115 - a) / 45;      // close-hauled to beam reach
        if (a > 30) return 1 - 0.15f * (70 - a) / 40;           // beam to broad reach
        return 0.85f - 0.15f * (30 - a) / 30;                   // dead run
    }

    /// <summary>
    /// The oars' share: benches manned and how hard they pull. A hull without benches (Rowers 0) is poled or sculled by its helmsman alone.
    /// </summary>
    public static float OarShare(HullKind hull, Crew crew)
    {
        if (hull.Oars <= 0) return 0;
        if (hull.Rowers == 0) return crew.Helmed ? hull.Oars : 0;

        float manned = Math.Clamp(crew.Rowers / (float)hull.Rowers, 0, 1);
        float strength = 0.6f + 0.8f * Math.Clamp(crew.RowerStrength / 100, 0, 1); // 0.6 for novices, 1.4 for the strongest
        return hull.Oars * manned * strength;
    }

    /// <summary>
    /// The thrust as a share of top speed (its square balances the drag at that speed).
    /// </summary>
    public static float Thrust(HullKind hull, Crew crew, HelmOrder order, Wind wind, float yaw)
    {
        order = order.Clamped;
        float oars = OarShare(hull, crew) * order.Throttle;
        float sail = 0;
        if (hull.Sail > 0 && order.Throttle > 0 && crew.Helmed)
        {
            float trim = 0.75f + 0.25f * Math.Clamp(crew.Seamanship / 100, 0, 1);
            sail = hull.Sail * PointOfSail(yaw - wind.Toward) * wind.Strength * trim * order.Throttle;
        }
        return Math.Clamp(oars + sail, -0.5f, 1.4f);
    }

    /// <summary>
    /// One step of <paramref name="dt"/> seconds. <paramref name="depth"/> says how deep the water is at a point (the water level less the
    /// ground; null where unknown, taken as deep).
    /// </summary>
    public static Motion Step(Motion m, HullKind hull, Crew crew, HelmOrder order, Wind wind, float dt, Func<Vector2, float?> depth)
    {
        order = order.Clamped;
        float top = hull.TopSpeed;
        float thrust = Thrust(hull, crew, order, wind, m.Yaw);

        // v' = k (T |T| - v |v| / top^2) top: settles at v = T top.
        float k = 2.2f / MathF.Max(hull.SpeedUpSeconds, 0.5f);
        float target = thrust * MathF.Abs(thrust);
        float now = m.Speed * MathF.Abs(m.Speed) / (top * top);
        m.Speed += k * (target - now) * top * dt;
        if (!crew.Helmed && thrust == 0) m.Speed *= MathF.Max(0, 1 - 0.15f * dt); // adrift: wash off speed
        if (MathF.Abs(m.Speed) < 0.05f && thrust == 0) m.Speed = 0;

        // The rudder bites with the flow past it.
        float flow = Math.Clamp(MathF.Abs(m.Speed) / (0.35f * top), 0, 1);
        float skill = crew.Helmed ? 0.7f + 0.3f * Math.Clamp(crew.Seamanship / 100, 0, 1) : 0;
        float want = (crew.Helmed ? order.Rudder : 0) * hull.TurnRate * MathF.Max(flow, 0.12f) * skill * MathF.Sign(m.Speed == 0 ? 1 : m.Speed);
        m.TurnRate += (want - m.TurnRate) * Math.Clamp(dt * 2.5f, 0, 1);
        m.Yaw = Wrap(m.Yaw + m.TurnRate * dt);

        // Heel: the wind on the beam and the turn lean it a little (drawn only).
        float beamWind = hull.Sail > 0 && crew.Helmed && order.Throttle > 0 ? MathF.Sin(Wrap(m.Yaw - wind.Toward)) * wind.Strength * hull.Sail : 0;
        float heel = 0.12f * beamWind + 0.6f * m.TurnRate * flow;
        m.Heel += (Math.Clamp(heel, -0.25f, 0.25f) - m.Heel) * Math.Clamp(dt * 1.5f, 0, 1);

        // Move, unless the keel would meet the ground at the bow or stern ahead of the move.
        var next = m.Position + m.Forward * m.Speed * dt;
        var probe = next + m.Forward * (hull.Length * 0.5f * MathF.Sign(m.Speed));
        float? d = depth(probe);
        float need = hull.Beaches ? 0.5f : hull.Draft;
        if (d is { } deep && deep < need && m.Speed != 0)
        {
            m.Aground = true;
            m.Speed = 0;
            return m;
        }
        m.Aground = false;
        m.Position = next;
        return m;
    }

    /// <summary>
    /// Hull damage from running aground at <paramref name="speed"/> (a beaching hull takes none under a third of its top speed).
    /// </summary>
    public static float GroundingDamage(HullKind hull, float speed)
    {
        float s = MathF.Abs(speed) / hull.TopSpeed;
        if (hull.Beaches) s -= 0.33f;
        return s <= 0.1f ? 0 : hull.Hull * 0.25f * s * s;
    }

    /// <summary>
    /// Damage of a ram at <paramref name="closing"/> speed (units a second) by <paramref name="rammer"/> on <paramref name="victim"/>, and to
    /// the rammer itself.
    /// </summary>
    public static (float Victim, float Rammer) RamDamage(HullKind rammer, HullKind victim, float closing)
    {
        float mass = rammer.Length * rammer.Beam / MathF.Max(1, victim.Length * victim.Beam);
        float hit = MathF.Max(0, closing - 10) * 2.5f * MathF.Sqrt(mass) * (rammer.Ram ? 2 : 1);
        return (hit, hit * (rammer.Ram ? 0.33f : 1) * 0.5f);
    }

    /// <summary>
    /// The hull's frame: where it floats this tick (with a small swell bob) and its turn, heel as a roll about the keel.
    /// </summary>
    public static (Vector3 Position, Quaternion Rotation) Frame(Motion m, double seconds, int seed)
    {
        float bob = 0.6f * MathF.Sin((float)(seconds * 0.9 + seed * 1.7)) + 0.3f * MathF.Sin((float)(seconds * 1.7 + seed));
        var position = new Vector3(m.Position.X, WaterLevel + bob, m.Position.Y);
        float pitch = 0.012f * MathF.Sin((float)(seconds * 1.1 + seed * 0.3));
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, m.Yaw)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, m.Heel)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
        return (position, rotation);
    }
}
