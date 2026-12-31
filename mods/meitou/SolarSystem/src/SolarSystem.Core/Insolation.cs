namespace SolarSystem;

/// <summary>
/// The sun's effect on the observer's latitude at one moment: the sun's declination (radians, positive north), the day's length in hours,
/// the irradiance at the top of the air (W/m²) and its 24-hour mean at the latitude, and the season of the observer's hemisphere as a fraction
/// of the year (0 spring equinox, 0.25 midsummer, 0.5 autumn equinox, 0.75 midwinter).
/// </summary>
public readonly record struct Insolation(double Declination, double DayHours, double Irradiance, double DailyMean, double Season)
{
    public static Insolation At(SystemState state, SystemDefinition definition)
    {
        var (planet, axis) = Observer.Planet(state, definition);
        var star = state.Bodies[0];
        var towards = star.Position - planet.Position;
        var sun = towards.Normalized();
        double luminosity = definition.Bodies[0].Luminosity;

        double lat = definition.Observer.Latitude * Math.PI / 180;
        double declination = Math.Asin(Math.Clamp(sun.Dot(axis), -1, 1));
        double h0 = Math.Acos(Math.Clamp(-Math.Tan(lat) * Math.Tan(declination), -1, 1));
        double irradiance = luminosity / (4 * Math.PI * towards.LengthSquared);
        double daily = irradiance / Math.PI * (h0 * Math.Sin(lat) * Math.Sin(declination) + Math.Cos(lat) * Math.Cos(declination) * Math.Sin(h0));

        return new Insolation(declination, 24 * h0 / Math.PI, irradiance, daily, SeasonOf(sun, axis, lat));
    }

    /// <summary>
    /// The sun's longitude along the ecliptic from the northern spring equinox, as a fraction of a turn, shifted half a year in the south.
    /// The northern spring point is where the sun crosses the equator going north: minus the equator's ascending node.
    /// </summary>
    static double SeasonOf(Vec3d sun, Vec3d axis, double latitude)
    {
        var spring = -Frame.Equatorial(axis).X;
        var ahead = Frame.Ecliptic.Z.Cross(spring);
        double turn = Math.Atan2(sun.Dot(ahead), sun.Dot(spring)) / (2 * Math.PI);
        if (latitude < 0) turn += 0.5;
        return turn - Math.Floor(turn);
    }
}
