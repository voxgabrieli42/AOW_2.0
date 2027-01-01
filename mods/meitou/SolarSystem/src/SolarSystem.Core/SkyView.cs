namespace SolarSystem;

/// <summary>
/// One body as the observer sees it: direction in the game's sky frame, angular radius and phase angle (0 full, π new), all radians.
/// </summary>
public readonly record struct SkyBody(string Name, Vec3d Direction, double AngularRadius, double PhaseAngle, double Distance);

/// <summary>
/// The sky at one game time: the sun (<see cref="SunVisible"/> is the share of its disc not hidden by a body), the other bodies, and the
/// insolation at the observer.
/// </summary>
public sealed record SkyView(SkyBody Sun, double SunVisible, IReadOnlyList<SkyBody> Bodies, Insolation Insolation)
{
    public static SkyView Compute(SystemState state, SystemDefinition definition, double gameHours)
    {
        var frame = Observer.Frame(state, definition, gameHours);
        var star = state.Bodies[0];
        var sun = See(frame, star, star);

        var others = state.Bodies
            .Skip(1)
            .Where(b => b.Name != definition.Observer.Body)
            .Select(b => See(frame, b, star))
            .ToList();

        double covered = others.Select(b => Eclipse.CoveredFraction(sun, b)).DefaultIfEmpty(0).Max();
        var insolation = Insolation.At(state, definition);
        return new SkyView(sun, 1 - covered, others, insolation);
    }

    static SkyBody See(SkyFrame frame, Body body, Body star)
    {
        var towards = body.Position - frame.Position;
        double distance = towards.Length;
        double phase = body == star ? 0 : Vec3d.Angle(star.Position - body.Position, frame.Position - body.Position);
        return new SkyBody(body.Name, frame.ToSky(towards / distance), Math.Asin(Math.Min(1, body.Radius / distance)), phase, distance);
    }
}

public static class Eclipse
{
    /// <summary>
    /// The share of the sun's disc that <paramref name="body"/> hides, if the body is nearer: the overlap of two discs on the sky.
    /// </summary>
    public static double CoveredFraction(SkyBody sun, SkyBody body)
    {
        if (body.Distance >= sun.Distance) return 0;

        double d = Vec3d.Angle(sun.Direction, body.Direction);
        double r = sun.AngularRadius, R = body.AngularRadius;
        if (d >= r + R) return 0;
        if (d <= R - r) return 1;
        if (d <= r - R) return R * R / (r * r);

        double a = r * r * Math.Acos((d * d + r * r - R * R) / (2 * d * r));
        double b = R * R * Math.Acos((d * d + R * R - r * r) / (2 * d * R));
        double c = 0.5 * Math.Sqrt((-d + r + R) * (d + r - R) * (d - r + R) * (d + r + R));
        return (a + b - c) / (Math.PI * r * r);
    }
}
