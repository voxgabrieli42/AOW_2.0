using SolarSystem;

/// <summary>
/// Fits the locked moon to the original sky: its period so it does not drift over a year (the other bodies change its mean motion), then
/// its starting place so it stands at the original's elevation on the original's side.
/// </summary>
static class Tune
{
    const string MoonName = "Moon", SecondName = "Moon2";
    const double TargetElevation = 12.0, SecondElevation = 6.5, Days = 100;

    public static void Run(SystemDefinition definition)
    {
        double period = 0, anomaly = 0;
        for (int round = 0; round < 3; round++)
        {
            anomaly = FitAnomaly(definition, MoonName, TargetElevation);
            definition = WithMoon(definition, o => o with { MeanAnomaly = anomaly });
            double second = FitAnomaly(definition, SecondName, SecondElevation);
            definition = With(definition, SecondName, o => o with { MeanAnomaly = second });
            Console.WriteLine($"  {SecondName} meanAnomaly {second:F3}");
            period = FitPeriod(definition);
            definition = WithMoon(definition, o => o with { PeriodDays = period });
            Console.WriteLine($"round {round}: period {period:R} anomaly {anomaly:F3} elevation now {Deg(Math.Asin(At(definition, 0).Bodies[0].Direction.Y)):F2}");
        }

        Console.WriteLine($"Moon periodDays {period:R}  meanAnomaly {anomaly:F3}");
        Console.WriteLine($"drift over {Days} days: {Drift(definition) * Days:F2} degrees");
        var view = At(definition, 0);
        foreach (var b in view.Bodies)
            Console.WriteLine($"  {b.Name}: el {Deg(Math.Asin(b.Direction.Y)):F2} across {2 * Deg(b.AngularRadius):F2}");
    }

    static double FitPeriod(SystemDefinition definition)
    {
        double a = definition.Bodies.Single(b => b.Name == MoonName).Orbit!.PeriodDays, b = a * 0.995;
        double fa = Drift(WithMoon(definition, o => o with { PeriodDays = a }));
        for (int i = 0; i < 12 && Math.Abs(fa) > 1e-4; i++)
        {
            double fb = Drift(WithMoon(definition, o => o with { PeriodDays = b }));
            double next = b - fb * (b - a) / (fb - fa);
            (a, fa, b) = (b, fb, next);
        }

        return a;
    }

    /// <summary>
    /// The mean anomaly whose sky at hour 0 puts the moon at the target elevation east of the meridian.
    /// </summary>
    static double FitAnomaly(SystemDefinition definition, string name, double elevation)
    {
        double best = 0, bestError = double.MaxValue;
        for (double m = 0; m < 360; m += 0.05)
        {
            var body = At(With(definition, name, o => o with { MeanAnomaly = m }), 0).Bodies.Single(b => b.Name == name).Direction;
            if (body.X <= 0) continue;
            double error = Math.Abs(Deg(Math.Asin(body.Y)) - elevation);
            if (error < bestError) (best, bestError) = (m, error);
        }

        return best;
    }

    /// <summary>
    /// Mean degrees a day the moon turns about the planet's axis relative to the observer's meridian, from one noon to the next.
    /// </summary>
    static double Drift(SystemDefinition definition)
    {
        var state = SystemBuilder.Build(definition);
        var integrator = new Integrator(0);
        double total = 0, last = HourAngle(state, definition, 0);
        for (int day = 1; day <= Days; day++)
        {
            double hours = day * 24;
            integrator.AdvanceTo(state, hours * definition.SecondsPerGameHour);
            double now = HourAngle(state, definition, hours);
            total += Math.IEEERemainder(now - last, 360);
            last = now;
        }

        return total / Days;
    }

    static double HourAngle(SystemState state, SystemDefinition definition, double hours)
    {
        var frame = Observer.Frame(state, definition, hours);
        var (planet, axis) = Observer.Planet(state, definition);
        var moon = state.Bodies[state.IndexOf(MoonName)].Position - planet.Position;
        var up = frame.Up - axis * frame.Up.Dot(axis);
        var m = moon - axis * moon.Dot(axis);
        return Deg(Math.Atan2(axis.Dot(up.Cross(m)), up.Dot(m)));
    }

    static SkyView At(SystemDefinition definition, double hours)
    {
        var state = SystemBuilder.Build(definition);
        new Integrator(0).AdvanceTo(state, hours * definition.SecondsPerGameHour);
        return SkyView.Compute(state, definition, hours);
    }

    static SystemDefinition WithMoon(SystemDefinition d, Func<OrbitDefinition, OrbitDefinition> change) => With(d, MoonName, change);

    static SystemDefinition With(SystemDefinition d, string name, Func<OrbitDefinition, OrbitDefinition> change) => d with
    {
        Bodies = d.Bodies.Select(b => b.Name == name ? b with { Orbit = change(b.Orbit!) } : b).ToList(),
    };

    static double Deg(double r) => r * 180 / Math.PI;
}
