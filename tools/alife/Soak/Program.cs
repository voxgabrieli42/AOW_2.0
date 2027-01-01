using System.Diagnostics;
using ArtOfWar.ALife;
using ArtOfWar.ALife.Hosting;
using ArtOfWar.Core;
using Doing = ArtOfWar.ALife.Activity;

string mode = args.Length > 0 ? args[0] : "synthetic";
ulong seed = args.Length > 1 ? ulong.Parse(args[1]) : 1;
int days = args.Length > 2 ? int.Parse(args[2]) : 100;
int places = args.Length > 3 ? int.Parse(args[3]) : 120;

Life life;
var living = new Stopwatch();
var strategy = new Stopwatch();
int report = Math.Max(1, days / 10);
long peak = 0;

if (mode == "strategic")
{
    // days are strategic days here: twenty-four of them to a day of the people.
    var w = Sim.CreateWorld(new WorldOptions(Seed: seed, Sites: places));
    var people = Inhabitants.Of(w);
    life = people.Life;
    Head(life);
    for (int day = 1; day <= days; day++)
    {
        strategy.Start();
        Sim.Step(w);
        strategy.Stop();
        living.Start();
        people.Follow(w);
        living.Stop();
        peak = Math.Max(peak, life.Count);
        if (day % report == 0) Line(life);
    }
    Console.WriteLine($"\nstrategic world: day {w.Tick}, {w.Factions.Size} nations, {w.Armies.Size} armies, {strategy.Elapsed.TotalMilliseconds / days:0.000} ms a strategic day");
}
else
{
    var g = SyntheticGraph.Make(seed, places);
    var state = g.Places.Select(p => new PlaceState(Keyed.Between(Keyed.Hash(seed, p.Id, 0, Purpose.Graph, 99), 100, 900), p.Id % 6, g.Regions[p.Region].Threat)).ToArray();
    var full = state.Select(s => s.Population).ToArray(); // what each place holds when it is left in peace
    var until = new int[places]; // the day each place's trouble ends
    life = Life.Create(new LifeSettings { Seed = seed }, g, state);
    Head(life);
    for (int day = 1; day <= days; day++)
    {
        // Trouble made up for the run: now and then a place is in danger for some days and loses people; in peace it fills again.
        for (int i = 0; i < places; i++)
        {
            var was = state[i];
            if (until[i] == 0 && Keyed.Happens(Keyed.Hash(seed, i, day, Purpose.Graph, 100), 8))
            {
                until[i] = day + Keyed.Between(Keyed.Hash(seed, i, day, Purpose.Graph, 101), 2, 6);
                int threat = Keyed.Between(Keyed.Hash(seed, i, day, Purpose.Graph, 102), 450, 950);
                state[i] = was with { Threat = threat, Population = threat >= 850 ? was.Population / 20 : was.Population * 4 / 5 }; // the worst is a sack
            }
            else if (until[i] != 0 && day >= until[i])
            {
                until[i] = 0;
                state[i] = was with { Threat = g.Regions[g.Places[i].Region].Threat };
            }
            else if (until[i] == 0 && was.Population < full[i])
            {
                state[i] = was with { Population = Math.Min(full[i], was.Population + 1 + (full[i] - was.Population) / 40) };
            }
            if (state[i] != was) life.Apply(Command.SetPlace((long)(day - 1) * Rules.Day + 1, i, state[i], tag: day));
        }
        living.Start();
        life.AdvanceTo((long)day * Rules.Day);
        living.Stop();
        peak = Math.Max(peak, life.Count);
        if (day % report == 0) Line(life);
    }
}

var c = life.TakeCensus();
using var saved = new MemoryStream();
life.Write(saved);
Console.WriteLine($"\nafter {c.Minute / Rules.Day} days of the people ({c.Minute} minutes):");
Console.WriteLine($"  people {c.People} (most at once {peak}), nameless {c.Nameless}, {life.NextEvent - 1} events, {c.Decisions} decisions, mean age {c.MeanAgeDays} days");
Console.WriteLine($"  by role: {string.Join(", ", c.ByRole.Select(kv => $"{kv.Key} {kv.Value}"))}");
Console.WriteLine($"  events: {string.Join(", ", c.ByEvent.Select(kv => $"{kv.Key} {kv.Value}"))}");
double ms = living.Elapsed.TotalMilliseconds;
Console.WriteLine($"  cost: {ms:0} ms in all, {ms / Math.Max(1, c.Minute / (double)Rules.Day):0.000} ms a day of the people, {ms * 1000 / Math.Max(1, c.Decisions):0.00} us a decision");
Console.WriteLine($"  save: {saved.Length} bytes ({saved.Length / Math.Max(1, c.People)} a person), hash {life.Hash():x16}");

Console.WriteLine("\nthe last things that happened:");
foreach (var e in life.Chronicle().Where(e => e.Actor >= 0).TakeLast(12))
{
    var why = life.Because(e.Id);
    Console.WriteLine($"  {life.Tell(e)}{(why.Count > 0 ? $"  <- {life.Tell(why[0])}" : "")}");
}
Console.WriteLine("\nthree of them, and why they do what they do:");
foreach (int id in life.People().Where((_, i) => i % Math.Max(1, life.Count / 3) == 1).Take(3)) Console.WriteLine($"  {life.Why(id)}");

static void Head(Life life) => Console.WriteLine($"{life.Graph.Places.Count} places, {life.Graph.Edges.Count} ways, {life.Count} people to begin with\n   day people  road away refugees  asleep  work tavern  coin/head   decisions");

static void Line(Life life)
{
    var c = life.TakeCensus();
    Console.WriteLine($"{c.Minute / Rules.Day,6} {c.People,6} {c.OnRoad,5} {c.AwayFromHome,4} {c.Refugees,8} {c.ByActivity.GetValueOrDefault(Doing.Sleep),7} {c.ByActivity.GetValueOrDefault(Doing.Work),5} {c.ByActivity.GetValueOrDefault(Doing.Tavern),6} {c.Coin / Math.Max(1, c.People),10} {c.Decisions,11}");
}
