namespace SolarSystem;

/// <summary>
/// The game's sky frame at the camera: X east, Y up, Z south (right-handed), the frame of Meitou's <c>SkyClock.SunDirection</c>, whose noon sun
/// lies towards +Z.
/// </summary>
public readonly record struct SkyFrame(Vec3d Position, Vec3d East, Vec3d Up, Vec3d South)
{
    public Vec3d ToSky(Vec3d world) => new(world.Dot(East), world.Dot(Up), world.Dot(South));

    public Vec3d DirectionTo(Vec3d point) => ToSky((point - Position).Normalized());
}

/// <summary>
/// Stands the observer on its planet so that the local solar time is the game's clock: the planet's turn is not integrated but taken from the
/// clock, so day and night never drift from the hours the game's AI and schedules use. Everything else (the moons' places, the seasons, the
/// eclipses) follows from the integrated orbits.
/// </summary>
public static class Observer
{
    public static SkyFrame Frame(SystemState state, SystemDefinition definition, double gameHours)
    {
        var (planet, axis) = Planet(state, definition);
        var sun = (state.Bodies[0].Position - planet.Position).Normalized();
        var meridian = Meridian(sun, axis, gameHours);

        double lat = definition.Observer.Latitude * Math.PI / 180;
        var up = meridian * Math.Cos(lat) + axis * Math.Sin(lat);
        var east = axis.Cross(up).Normalized();
        var north = up.Cross(east);
        return new SkyFrame(planet.Position + up * planet.Radius, east, up, -north);
    }

    public static (Body Planet, Vec3d Axis) Planet(SystemState state, SystemDefinition definition)
    {
        var name = definition.Observer.Body;
        var planet = state.Bodies[state.IndexOf(name)];
        var axis = SystemBuilder.Axis(definition.Bodies.Single(b => b.Name == name));
        return (planet, axis);
    }

    /// <summary>
    /// The observer's meridian, a unit vector in the planet's equator: the sun's hour angle is 15° an hour from noon, and the ground turns east
    /// (anticlockwise about the north pole), so the meridian runs ahead of the sun by that angle.
    /// </summary>
    static Vec3d Meridian(Vec3d sun, Vec3d axis, double gameHours)
    {
        var inEquator = (sun - axis * sun.Dot(axis)).Normalized();
        double hour = ((gameHours % 24) + 24) % 24;
        double h = (hour - 12) * Math.PI / 12;
        return inEquator * Math.Cos(h) + axis.Cross(inEquator) * Math.Sin(h);
    }
}
