using ArtOfWar.Core.Hosting;
using ArtOfWar.MeitouMod;
using Meitou.Simulation;

// The mod's system in a Meitou world, ticked by the engine: days follow the game clock, the view reaches the snapshot the host draws from,
// the state hash takes the strategic world, a save brings it back, and the map markers are made from the view. Exit code 0 when all hold.
if (args is ["preview", var to]) return await Preview.Run(to); // pictures of the war window, for tools/meitou/theme/preview.js
var failures = new List<string>();
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
    if (!ok) failures.Add(what);
}

var settings = new HostSettings { DaysPerGameHour = 4, MaxDaysPerTick = 2 };
var errors = new List<string>();
var system = new StrategicSystem(settings, errors.Add);
var world = new World(new WorldSettings { Seed = 0xA0F_2026UL }, new OpenGroundWalkability((_, _) => 0), [system]);
world.RunTick();
var first = world.Snapshot.Extra<StrategicView>();
Check(first is not null && first.Day == 0, $"the first tick made the strategic world and published it (day {first?.Day})");
Check(system.Host.World?.Seed == StrategicHost.SeedFor(settings, world.Seed), $"its seed comes from the game world's ({system.Host.World?.Seed})");

ulong hashBefore = world.StateHash();
double start = world.GameHours;
for (int i = 1; i <= 300; i++)
{
    world.GameHours = start + i * 0.5; // two strategic days due a tick
    world.RunTick();
}
var view = world.Snapshot.Extra<StrategicView>();
Check(view?.Day == 600, $"300 ticks at half a game hour each ran 600 strategic days (day {view?.Day})");
Check(world.StateHash() != hashBefore, "the state hash follows the strategic world");
Check(view is not null && view.Places.Count == settings.Sites && view.Nations.Count > 0, $"the view shows {view?.Places.Count} places and {view?.Nations.Count} nations");

using var save = new MemoryStream();
system.Write(save);
var loaded = new StrategicSystem(settings, errors.Add);
save.Position = 0;
loaded.Read(save);
var other = new World(new WorldSettings { Seed = 0xA0F_2026UL }, new OpenGroundWalkability((_, _) => 0), [loaded]) { GameHours = world.GameHours };
for (int i = 1; i <= 20; i++)
{
    world.GameHours += 0.5;
    other.GameHours = world.GameHours;
    world.RunTick();
    other.RunTick();
}
Check(system.Host.HashParts().SequenceEqual(loaded.Host.HashParts()), $"a saved and loaded system goes on the same ({save.Length} bytes saved, day {loaded.Host.World?.Tick})");
Check(errors.Count == 0, $"no errors logged ({string.Join("; ", errors)})");

var markers = WarMap.Make(world.Snapshot.Extra<StrategicView>()!);
string[] groups = ["Town", "Village", "Outpost", "Ruin", "Camp", "Nest", "Workcamp", "SmallPlace", "Character", "Movement", "NewDiscovered"];
Check(markers.Count >= settings.Sites && markers.All(m => groups.Contains(m.Group) && float.IsFinite(m.At.X) && Math.Abs(m.At.X) <= 147456 && Math.Abs(m.At.Y) <= 147456),
    $"{markers.Count} map markers, all of the game's marker set and on the map");
var shown = world.Snapshot.Extra<StrategicView>()!;
var borders = Borders.Between(shown.Places).Points([.. shown.Places.Select(p => p.Owner)]);
Check(borders.Count > 100 && borders.Select(b => b.Nation).Distinct().Count() == shown.Nations.Count(n => n.Places > 0), $"{borders.Count} points of borders, round every nation");
Console.WriteLine(StrategicHost.Report(world.Snapshot.Extra<StrategicView>()!));

Caravaneer.Run(Check);
Network.Run(Check);
Orders.Run(Check);
Menu.Run(Check);
Challenge.Run(Check);
await Presence.Run(Check);
return failures.Count == 0 ? 0 : 1;
