namespace SolarSystem;

public static class Constants
{
    public const double G = 6.67430e-11;
    public const double C = 299_792_458;
    public const double SolarMass = 1.98847e30;
    public const double SolarLuminosity = 3.828e26;
}

/// <summary>
/// A point mass with a radius, SI units. <see cref="ClockLag"/> is how many seconds its own clock has fallen behind coordinate time
/// (gravitational and velocity time dilation), kept apart from the time itself so nanosecond-scale effects survive in a double.
/// </summary>
public sealed class Body
{
    public required string Name { get; init; }

    public required double Mass { get; init; }

    public required double Radius { get; init; }

    public Vec3d Position { get; set; }

    public Vec3d Velocity { get; set; }

    public double ClockLag { get; set; }

    public double Mu => Constants.G * Mass;

    public Body Clone() => new()
    {
        Name = Name,
        Mass = Mass,
        Radius = Radius,
        Position = Position,
        Velocity = Velocity,
        ClockLag = ClockLag,
    };
}

/// <summary>
/// The system at <see cref="Time"/>. Time is a step count times a fixed step, never a running sum, so every machine reaches the same state
/// for the same game time.
/// </summary>
public sealed class SystemState(Body[] bodies, double stepSeconds, long stepCount = 0)
{
    public Body[] Bodies { get; } = bodies;

    public double StepSeconds { get; } = stepSeconds;

    public long StepCount { get; set; } = stepCount;

    public double Time => StepCount * StepSeconds;

    public int IndexOf(string name) => Array.FindIndex(Bodies, b => b.Name == name);

    public SystemState Clone() => new(Bodies.Select(b => b.Clone()).ToArray(), StepSeconds, StepCount);
}
