namespace SolarSystem;

/// <summary>
/// Classical orbital elements, angles in radians, relative to the reference frame whose basis is (<see cref="Frame.X"/>, <see cref="Frame.Y"/>,
/// <see cref="Frame.Z"/>): inclination from its X-Y plane, the node measured from X.
/// </summary>
public readonly record struct OrbitElements(
    double SemiMajorAxis,
    double Eccentricity,
    double Inclination,
    double Node,
    double Periapsis,
    double MeanAnomaly);

public readonly record struct Frame(Vec3d X, Vec3d Y, Vec3d Z)
{
    public static readonly Frame Ecliptic = new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    /// <summary>
    /// The equatorial frame of a body whose north pole is <paramref name="axis"/>: Z the pole, X the ascending node of the equator on the
    /// ecliptic (any equatorial direction when the pole is the ecliptic's).
    /// </summary>
    public static Frame Equatorial(Vec3d axis)
    {
        var node = Ecliptic.Z.Cross(axis);
        var x = node.LengthSquared < 1e-24 ? Ecliptic.X : node.Normalized();
        return new Frame(x, axis.Cross(x), axis);
    }

    public Vec3d ToWorld(Vec3d v) => X * v.X + Y * v.Y + Z * v.Z;
}

public static class Kepler
{
    public static double SemiMajorAxis(double mu, double periodSeconds) =>
        Math.Cbrt(mu * periodSeconds * periodSeconds / (4 * Math.PI * Math.PI));

    public static double Period(double mu, double semiMajorAxis) =>
        2 * Math.PI * Math.Sqrt(semiMajorAxis * semiMajorAxis * semiMajorAxis / mu);

    /// <summary>
    /// Position and velocity relative to the focus for gravitational parameter <paramref name="mu"/>.
    /// </summary>
    public static (Vec3d Position, Vec3d Velocity) State(OrbitElements o, double mu, Frame frame)
    {
        double e = o.Eccentricity;
        double eAnomaly = EccentricAnomaly(o.MeanAnomaly, e);
        double cosE = Math.Cos(eAnomaly), sinE = Math.Sin(eAnomaly);
        double b = o.SemiMajorAxis * Math.Sqrt(1 - e * e);
        double rate = Math.Sqrt(mu / Math.Pow(o.SemiMajorAxis, 3)) / (1 - e * cosE);

        var p = new Vec3d(o.SemiMajorAxis * (cosE - e), b * sinE, 0);
        var v = new Vec3d(-o.SemiMajorAxis * sinE * rate, b * cosE * rate, 0);
        return (frame.ToWorld(Orient(p, o)), frame.ToWorld(Orient(v, o)));
    }

    static double EccentricAnomaly(double mean, double e)
    {
        double ea = e < 0.8 ? mean : Math.PI;
        for (int i = 0; i < 50; i++)
        {
            double delta = (ea - e * Math.Sin(ea) - mean) / (1 - e * Math.Cos(ea));
            ea -= delta;
            if (Math.Abs(delta) < 1e-15) break;
        }

        return ea;
    }

    static Vec3d Orient(Vec3d v, OrbitElements o)
    {
        v = RotateZ(v, o.Periapsis);
        v = RotateX(v, o.Inclination);
        return RotateZ(v, o.Node);
    }

    static Vec3d RotateZ(Vec3d v, double a) =>
        new(v.X * Math.Cos(a) - v.Y * Math.Sin(a), v.X * Math.Sin(a) + v.Y * Math.Cos(a), v.Z);

    static Vec3d RotateX(Vec3d v, double a) =>
        new(v.X, v.Y * Math.Cos(a) - v.Z * Math.Sin(a), v.Y * Math.Sin(a) + v.Z * Math.Cos(a));
}
