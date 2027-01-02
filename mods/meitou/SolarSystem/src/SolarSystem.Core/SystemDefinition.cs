using System.Text.Json;
using System.Text.Json.Serialization;

namespace SolarSystem;

/// <summary>
/// The system as written in <c>system.json</c>: SI units, angles in degrees, periods in game days.
/// </summary>
public sealed record SystemDefinition
{
    public double StepSeconds { get; init; } = 60;

    /// <summary>
    /// Multiplies every relativistic effect: 1 is the real (and invisible, ~1e-9) size, larger values show them.
    /// </summary>
    public double RelativityScale { get; init; } = 1;

    /// <summary>
    /// Simulated seconds per game hour: 3600 makes a game day a 24-hour day of the planet.
    /// </summary>
    public double SecondsPerGameHour { get; init; } = 3600;

    public required List<BodyDefinition> Bodies { get; init; }

    public required ObserverDefinition Observer { get; init; }

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static SystemDefinition Load(string path) => Parse(File.ReadAllText(path));

    public static SystemDefinition Parse(string json) =>
        JsonSerializer.Deserialize<SystemDefinition>(json, Options) ?? throw new InvalidDataException("system.json is empty");
}

public sealed record BodyDefinition
{
    public required string Name { get; init; }

    public required double Mass { get; init; }

    public required double Radius { get; init; }

    /// <summary>
    /// Watts; only the star has one.
    /// </summary>
    public double Luminosity { get; init; }

    /// <summary>
    /// Degrees between the north pole and the ecliptic's.
    /// </summary>
    public double AxialTilt { get; init; }

    /// <summary>
    /// Ecliptic longitude, in degrees, towards which the north pole leans.
    /// </summary>
    public double AxisLongitude { get; init; }

    public OrbitDefinition? Orbit { get; init; }
}

public sealed record OrbitDefinition
{
    /// <summary>
    /// Bodies defined earlier whose common centre of mass this body orbits.
    /// </summary>
    public required List<string> Around { get; init; }

    public required double PeriodDays { get; init; }

    public double Eccentricity { get; init; }

    public double Inclination { get; init; }

    public double Node { get; init; }

    public double Periapsis { get; init; }

    public double MeanAnomaly { get; init; }

    /// <summary>
    /// A body whose equator is the reference plane of the elements (a tidally locked moon orbits in it); none for the ecliptic.
    /// </summary>
    public string? EquatorOf { get; init; }
}

/// <summary>
/// Where the game's camera stands: on <see cref="Body"/> at <see cref="Latitude"/> degrees (negative south), its sky turning with the game's
/// clock so the sun crosses the meridian at noon.
/// </summary>
public sealed record ObserverDefinition
{
    public required string Body { get; init; }

    public required double Latitude { get; init; }
}
