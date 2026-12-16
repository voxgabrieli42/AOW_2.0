using System.Numerics;

namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// The side a strike from the saddle goes to.
/// </summary>
public enum StrikeSide : sbyte
{
    Left = -1,
    Right = 1,
}

/// <summary>
/// Geometry of fighting from the saddle, on the ground plane (x, z). The game's yaw faces (sin yaw, cos yaw); its world is right-handed with Y
/// up, so the right hand of a fighter facing (fx, fz) is (-fz, fx).
/// </summary>
public static class MountRules
{
    public static Vector2 Forward(float yaw) => new(MathF.Sin(yaw), MathF.Cos(yaw));

    public static Vector2 Right(float yaw)
    {
        var f = Forward(yaw);
        return new(-f.Y, f.X);
    }

    /// <summary>
    /// Whether a target at <paramref name="target"/> can be struck on <paramref name="side"/> from a mount at <paramref name="mount"/> facing
    /// <paramref name="yaw"/>: within reach, on that side of the mount's spine, and not far behind it. The score is lower for a better target.
    /// </summary>
    public static bool InStrike(Vector3 mount, float yaw, Vector3 target, StrikeSide side, float reach, out float score)
    {
        score = float.MaxValue;
        var d = new Vector2(target.X - mount.X, target.Z - mount.Z);
        float dist = d.Length();
        if (dist > reach || dist < 0.01f) return false;

        var dir = d / dist;
        float across = Vector2.Dot(dir, Right(yaw)) * (int)side;
        float ahead = Vector2.Dot(dir, Forward(yaw));
        if (across < 0.2f || ahead < -0.5f) return false;

        score = dist * (2 - across);
        return true;
    }
}
