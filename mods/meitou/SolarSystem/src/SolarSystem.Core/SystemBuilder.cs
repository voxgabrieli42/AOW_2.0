namespace SolarSystem;

/// <summary>
/// Makes the bodies of a <see cref="SystemDefinition"/> at time 0. Each body is put on its orbit about the centre of mass of the bodies it
/// orbits, and those bodies are moved back so that centre of mass keeps its place and speed: adding the moon does not knock the planet off
/// its path round the star.
/// </summary>
public static class SystemBuilder
{
    const double Degrees = Math.PI / 180;

    public static SystemState Build(SystemDefinition definition)
    {
        var bodies = new List<Body>();
        foreach (var d in definition.Bodies)
        {
            var body = new Body { Name = d.Name, Mass = d.Mass, Radius = d.Radius };
            if (d.Orbit is not null) Place(body, d.Orbit, bodies, definition);
            bodies.Add(body);
        }

        var state = new SystemState([.. bodies], definition.StepSeconds);
        CentreOnMass(state.Bodies);
        return state;
    }

    public static Vec3d Axis(BodyDefinition body)
    {
        double tilt = body.AxialTilt * Degrees, lon = body.AxisLongitude * Degrees;
        return new Vec3d(Math.Sin(tilt) * Math.Cos(lon), Math.Sin(tilt) * Math.Sin(lon), Math.Cos(tilt));
    }

    public static double GameDaySeconds(SystemDefinition definition) => definition.SecondsPerGameHour * 24;

    static void Place(Body body, OrbitDefinition orbit, List<Body> placed, SystemDefinition definition)
    {
        var group = orbit.Around.Select(name => Find(placed, name)).ToList();
        double groupMass = group.Sum(b => b.Mass);
        double mu = Constants.G * (groupMass + body.Mass);

        var elements = Elements(orbit, mu, GameDaySeconds(definition));
        var (r, v) = Kepler.State(elements, mu, Reference(orbit, definition));
        var (centre, drift) = Barycentre(group);

        double total = groupMass + body.Mass;
        body.Position = centre + r * (groupMass / total);
        body.Velocity = drift + v * (groupMass / total);
        foreach (var member in group)
        {
            member.Position -= r * (body.Mass / total);
            member.Velocity -= v * (body.Mass / total);
        }
    }

    static OrbitElements Elements(OrbitDefinition o, double mu, double daySeconds) => new(
        Kepler.SemiMajorAxis(mu, o.PeriodDays * daySeconds),
        o.Eccentricity,
        o.Inclination * Degrees,
        o.Node * Degrees,
        o.Periapsis * Degrees,
        o.MeanAnomaly * Degrees);

    static Frame Reference(OrbitDefinition orbit, SystemDefinition definition)
    {
        if (orbit.EquatorOf is null) return Frame.Ecliptic;
        var owner = definition.Bodies.Single(b => b.Name == orbit.EquatorOf);
        return Frame.Equatorial(Axis(owner));
    }

    static (Vec3d Position, Vec3d Velocity) Barycentre(IReadOnlyList<Body> group)
    {
        double m = group.Sum(b => b.Mass);
        var p = group.Aggregate(Vec3d.Zero, (s, b) => s + b.Position * b.Mass) / m;
        var v = group.Aggregate(Vec3d.Zero, (s, b) => s + b.Velocity * b.Mass) / m;
        return (p, v);
    }

    static void CentreOnMass(Body[] bodies)
    {
        var (p, v) = Barycentre(bodies);
        foreach (var b in bodies)
        {
            b.Position -= p;
            b.Velocity -= v;
        }
    }

    static Body Find(List<Body> placed, string name) =>
        placed.Find(b => b.Name == name) ?? throw new InvalidDataException($"orbit around '{name}', which is not defined before it");
}
