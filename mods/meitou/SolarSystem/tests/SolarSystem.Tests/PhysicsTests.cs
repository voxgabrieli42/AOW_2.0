using SolarSystem;

namespace SolarSystem.Tests;

public class PhysicsTests
{
    const double EarthMass = 5.972e24, SunMass = 1.98847e30, Year = 365.25 * 86400;

    static SystemState TwoBody(double eccentricity, double step)
    {
        var definition = new SystemDefinition
        {
            StepSeconds = step,
            SecondsPerGameHour = 3600,
            Bodies =
            [
                new BodyDefinition { Name = "Sun", Mass = SunMass, Radius = 7e8 },
                new BodyDefinition
                {
                    Name = "Earth", Mass = EarthMass, Radius = 6.4e6,
                    Orbit = new OrbitDefinition { Around = ["Sun"], PeriodDays = 365.25, Eccentricity = eccentricity },
                },
            ],
            Observer = new ObserverDefinition { Body = "Earth", Latitude = 0 },
        };
        return SystemBuilder.Build(definition);
    }

    [Fact]
    public void Energy_and_momentum_hold_over_a_thousand_orbits()
    {
        var state = TwoBody(0.2, 3 * 3600);
        var integrator = new Integrator(0);
        double e0 = Gravity.Energy(state.Bodies);
        double maxError = 0;

        for (int orbit = 1; orbit <= 1000; orbit++)
        {
            integrator.AdvanceTo(state, orbit * Year);
            maxError = Math.Max(maxError, Math.Abs((Gravity.Energy(state.Bodies) - e0) / e0));
        }

        double momentum = Gravity.Momentum(state.Bodies).Length / (EarthMass * 29_780);
        Assert.True(maxError < 1e-6, $"relative energy error {maxError:E2}");
        Assert.True(momentum < 1e-9, $"momentum drift {momentum:E2} of the planet's own");
    }

    [Fact]
    public void A_planet_returns_to_its_start_after_one_keplerian_period()
    {
        var state = TwoBody(0.1, 600);
        var start = state.Bodies[1].Position - state.Bodies[0].Position;
        new Integrator(0).AdvanceTo(state, Year);
        var end = state.Bodies[1].Position - state.Bodies[0].Position;

        double miss = (end - start).Length / start.Length;
        Assert.True(miss < 1e-5, $"missed its start by {miss:E2} of the orbit's radius");
    }

    [Fact]
    public void Relativity_precesses_a_mercury_orbit_by_43_arcseconds_a_century()
    {
        double precession = MercuryPerihelionShift(relativityScale: 1);
        double newtonOnly = MercuryPerihelionShift(relativityScale: 0);
        Assert.InRange(precession - newtonOnly, 40, 46);
    }

    static double MercuryPerihelionShift(double relativityScale)
    {
        var definition = new SystemDefinition
        {
            StepSeconds = 600,
            SecondsPerGameHour = 3600,
            Bodies =
            [
                new BodyDefinition { Name = "Sun", Mass = SunMass, Radius = 7e8 },
                new BodyDefinition
                {
                    Name = "Mercury", Mass = 3.3011e23, Radius = 2.44e6,
                    Orbit = new OrbitDefinition { Around = ["Sun"], PeriodDays = 87.9691, Eccentricity = 0.2056 },
                },
            ],
            Observer = new ObserverDefinition { Body = "Mercury", Latitude = 0 },
        };
        var state = SystemBuilder.Build(definition);
        var integrator = new Integrator(relativityScale);
        double before = PerihelionAngle(state);
        integrator.AdvanceTo(state, 100 * Year);
        return Math.IEEERemainder(PerihelionAngle(state) - before, 2 * Math.PI) * 180 / Math.PI * 3600;
    }

    /// <summary>
    /// The direction of the Laplace-Runge-Lenz vector, which points at the perihelion.
    /// </summary>
    static double PerihelionAngle(SystemState state)
    {
        var (sun, planet) = (state.Bodies[0], state.Bodies[1]);
        var r = planet.Position - sun.Position;
        var v = planet.Velocity - sun.Velocity;
        double mu = sun.Mu + planet.Mu;
        var lrl = v.Cross(r.Cross(v)) / mu - r.Normalized();
        return Math.Atan2(lrl.Y, lrl.X);
    }
}
