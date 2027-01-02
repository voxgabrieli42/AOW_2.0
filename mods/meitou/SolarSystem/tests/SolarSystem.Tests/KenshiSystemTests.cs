using SolarSystem;

namespace SolarSystem.Tests;

public class KenshiSystemTests
{
    static readonly SystemDefinition Definition = SystemDefinition.Load(Path.Combine(AppContext.BaseDirectory, "system.json"));

    static SkyView SkyAt(double gameHours)
    {
        var state = SystemBuilder.Build(Definition);
        new Integrator(Definition.RelativityScale).AdvanceTo(state, gameHours * Definition.SecondsPerGameHour);
        return SkyView.Compute(state, Definition, gameHours);
    }

    static double Degrees(double radians) => radians * 180 / Math.PI;

    [Fact]
    public void Solstices_and_equinoxes_fall_where_the_year_puts_them()
    {
        var midsummer = SkyAt(12).Insolation;
        var midwinter = SkyAt(50 * 24 + 12).Insolation;
        var autumn = SkyAt(25 * 24 + 12).Insolation;

        Assert.InRange(Degrees(midsummer.Declination), -27.5, -26.5);
        Assert.InRange(midsummer.DayHours, 17.5, 18.2);
        Assert.InRange(Degrees(midwinter.Declination), 26.5, 27.5);
        Assert.InRange(midwinter.DayHours, 5.8, 6.5);
        Assert.InRange(Math.Abs(Degrees(autumn.Declination)), 0, 4);
        Assert.InRange(autumn.Season, 0.45, 0.55);
    }

    [Fact]
    public void The_sun_crosses_the_meridian_at_noon_all_year()
    {
        for (int day = 0; day < 100; day += 10)
        {
            var sun = SkyAt(day * 24 + 12).Sun.Direction;
            Assert.True(Math.Abs(sun.X) < 1e-6, $"day {day}: the noon sun is {sun.X:E2} off the meridian");
        }
    }

    [Fact]
    public void The_locked_moon_stays_in_the_north_east_for_a_year()
    {
        for (int day = 0; day <= 100; day += 5)
        {
            var moon = SkyAt(day * 24).Bodies.Single(b => b.Name == "Moon").Direction;
            double azimuth = Degrees(Math.Atan2(moon.X, -moon.Z));
            Assert.InRange(azimuth, 45, 80);
            Assert.InRange(Degrees(Math.Asin(moon.Y)), 0, 20);
        }
    }

    [Fact]
    public void Runs_repeat_bit_for_bit_and_a_save_continues_unchanged()
    {
        var a = SystemBuilder.Build(Definition);
        var b = SystemBuilder.Build(Definition);
        var integrator = new Integrator(Definition.RelativityScale);
        integrator.AdvanceTo(a, 3 * 86400);
        integrator.AdvanceTo(b, 3 * 86400);

        using var file = new MemoryStream();
        StateFile.Write(a, file);
        file.Position = 0;
        var loaded = StateFile.Read(file, Definition)!;

        integrator.AdvanceTo(b, 5 * 86400);
        new Integrator(Definition.RelativityScale).AdvanceTo(loaded, 5 * 86400);
        for (int i = 0; i < b.Bodies.Length; i++)
        {
            Assert.Equal(b.Bodies[i].Position, loaded.Bodies[i].Position);
            Assert.Equal(b.Bodies[i].Velocity, loaded.Bodies[i].Velocity);
            Assert.Equal(b.Bodies[i].ClockLag, loaded.Bodies[i].ClockLag);
        }
    }
}
