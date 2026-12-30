using SolarSystem;

if (args.Length < 1)
{
    Console.WriteLine("usage: SolarSystem.Tool <system.json> [sky <hour>...] | [year]");
    return 1;
}

var definition = SystemDefinition.Load(args[0]);
var state = SystemBuilder.Build(definition);
var integrator = new Integrator(definition.RelativityScale);
string command = args.Length > 1 ? args[1] : "sky";

if (command == "year") Year();
else if (command == "tune") Tune.Run(definition);
else if (command == "eclipses") Eclipses();
else Sky(args.Skip(2).Select(double.Parse).DefaultIfEmpty(0));
return 0;

void Sky(IEnumerable<double> hours)
{
    foreach (double h in hours)
    {
        integrator.AdvanceTo(state, h * definition.SecondsPerGameHour);
        var view = SkyView.Compute(state, definition, h);
        Console.WriteLine($"hour {h}: season {view.Insolation.Season:F3}, day {view.Insolation.DayHours:F1} h, sun visible {view.SunVisible:F3}");
        Print(view.Sun);
        foreach (var b in view.Bodies) Print(b);
    }
}

void Eclipses()
{
    double? start = null, least = 1;
    for (double h = 0; h <= 100 * 24; h += 1.0 / 12)
    {
        integrator.AdvanceTo(state, h * definition.SecondsPerGameHour);
        var view = SkyView.Compute(state, definition, h);
        bool shown = view.SunVisible < 1 && view.Sun.Direction.Y > 0;
        if (shown) { start ??= h; least = Math.Min(least.Value, view.SunVisible); }
        else if (start is not null)
        {
            Console.WriteLine($"day {Math.Floor(start.Value / 24),3} {start.Value % 24,5:F2}h to {h % 24,5:F2}h, least visible {least:F2}");
            (start, least) = (null, 1);
        }
    }
}

void Year()
{
    for (int day = 0; day <= 100; day += 5)
    {
        double h = day * 24 + 12;
        integrator.AdvanceTo(state, h * definition.SecondsPerGameHour);
        var view = SkyView.Compute(state, definition, h);
        var moon = view.Bodies[0];
        var i = view.Insolation;
        Console.WriteLine($"day {day,3}: season {i.Season:F3} decl {Deg(i.Declination),6:F1} day {i.DayHours,5:F1} h mean {i.DailyMean,6:F0} W/m2 "
            + $"| {moon.Name} el {Deg(Elevation(moon.Direction)),5:F1} az {Deg(Azimuth(moon.Direction)),6:F1}");
    }
}

void Print(SkyBody b) => Console.WriteLine(
    $"  {b.Name,-6} dir ({b.Direction.X,7:F3} {b.Direction.Y,7:F3} {b.Direction.Z,7:F3}) el {Deg(Elevation(b.Direction)),6:F1} "
    + $"az {Deg(Azimuth(b.Direction)),6:F1}  across {2 * Deg(b.AngularRadius),5:F2}°  phase {Deg(b.PhaseAngle),5:F0}°  {b.Distance / 1000,12:F0} km");

static double Deg(double r) => r * 180 / Math.PI;

static double Elevation(Vec3d d) => Math.Asin(d.Y);

// Azimuth from north (-Z) through east (+X).
static double Azimuth(Vec3d d) => (Math.Atan2(d.X, -d.Z) + 2 * Math.PI) % (2 * Math.PI);
