// Puts up the stables of Combat Mode's horse dealers beside the towns of Kenshi's map, and writes them as the mod's level data
// (mods/meitou/ArtOfWar.CombatMode/leveldata). A stable is a house for its people and, beside it, a paddock of split-rail fence with an opening, an awning
// for the horses and a feeder. The ground is chosen for each town: inside the town's own circle, as near its middle as there is a flat and empty
// place, off the roads, and away from every building and rock of the map; where the land is hilly throughout, the flattest there is. The towns are
// "stable"."house"."towns" of the mod's config/horses.json. leveldata/stables.json says where each house and each paddock is: the mod keeps the stable's
// horses in theirs. Reads a Kenshi install and a Meitou release; opens no game.
//   dotnet run -p:MeitouLib=/path/to/MeitouClient -- <Kenshi> build <the mod's folder>
//   dotnet run -p:MeitouLib=/path/to/MeitouClient -- <Kenshi> houses         which houses a shop under the animals' sign can have
using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Ogre;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Game.Building;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var install = GameInstall.Open(args[0]);
var db = GameDatabase.Load(LoadOrder.BaseGame(install));
var levels = WorldLevelData.LoadBaseGame(install);
using var ground = TerrainHeightmap.Open(install);

if (args[1] == "houses")
{
    var interiors = WorldLevelData.LoadBaseGame(install, includeInteriors: true);
    var layouts = new BuildingLayouts(db, interiors.GetType().GetProperty("Interiors")?.GetValue(interiors) as GameDatabase);
    foreach (var record in db.OfType(FcsRecordType.Building).OrderBy(r => r.Name))
    {
        var inside = layouts.Names(record, exterior: false).ToList();
        var outside = layouts.Names(record, exterior: true).ToList();
        if (inside.Any(i => i is "Shop" or "General Shop") || outside.Any(o => o.Contains("Animal")))
            Console.WriteLine($"{record.StringId,-26} {record.Name,-26} inside [{string.Join(", ", inside)}] outside [{string.Join(", ", outside)}]");
    }
    return 0;
}

// How far each kind of building reaches from its middle, over the ground: from its parts' meshes.
var reach = new Dictionary<string, float>();
float Reach(string id)
{
    if (reach.TryGetValue(id, out float known)) return known;
    float far = 0;
    if (db.Find(id) is { } record)
    {
        foreach (var part in record.GetReferences("parts").Select(r => db.Find(r.TargetStringId)).Where(p => p is not null))
        {
            string file = part!.Filenames.GetValueOrDefault("phs or mesh", "").Replace('\\', '/').TrimStart('.', '/');
            string path = Path.Combine(args[0], file);
            if (!File.Exists(path)) path = Directory.Exists(Path.GetDirectoryName(path)) ? Directory.EnumerateFiles(Path.GetDirectoryName(path)!).FirstOrDefault(f => string.Equals(Path.GetFileName(f), Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)) ?? "" : "";
            if (path.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase) && OgreMeshReader.TryReadBounds(path, out var b))
                far = MathF.Max(far, new Vector2(MathF.Max(MathF.Abs(b.Min.X), MathF.Abs(b.Max.X)), MathF.Max(MathF.Abs(b.Min.Z), MathF.Abs(b.Max.Z))).Length());
        }
        far *= MathF.Max(0.1f, record.GetFloat("scale", 1));
    }
    return reach[id] = far > 0 ? MathF.Min(far, 600) : 120;
}

var standing = levels.Buildings().Select(b => (At: new Vector2(b.Position.X, b.Position.Z), b.BuildingId)).ToList();
var rocks = new List<(Vector2 At, float Far)>();
foreach (var (_, f) in MapFeatureFile.Open(install).All()) rocks.Add((new Vector2(f.Position.X, f.Position.Z), Reach(f.StringId) * MathF.Max(f.Scale.X, f.Scale.Z)));
var roads = levels.Roads().Select(r => (r.Width, Points: r.Points.Select(p => new Vector2(p.X, p.Z)).ToList())).ToList();
Console.WriteLine($"{standing.Count} buildings, {rocks.Count} rocks and {roads.Count} roads on the map");

static float ToSegment(Vector2 p, Vector2 a, Vector2 b)
{
    var ab = b - a;
    float t = ab.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
    return Vector2.Distance(p, a + ab * t);
}

// A stable in its own frame: +Z is its front, +X its right, units of the game (10 a metre). Every piece: what, where, turned how far.
const string House = "aow_stable_house", Awning = "12855-nodes_otto.mod", FenceA = "18912-Newwworld.mod", FenceB = "18916-Newwworld.mod", FenceC = "18917-Newwworld.mod", Feeder = "64596-rebirth.mod";
const float Rail = 76, Left = -10, Right = Left + 4 * Rail, Back = -84, Front = 84; // one length of fence, and the paddock's four sides
var pieces = new List<(string Record, Vector2 At, float Yaw)>
{
    (House, new(-155, 0), 0), (Awning, new(100, -42), 90), (Awning, new(185, -42), 90), (Feeder, new(60, 30), 0),
};
for (int i = 0; i < 4; i++)
{
    float x = Left + Rail * (i + .5f);
    pieces.Add((i % 2 == 0 ? FenceA : FenceB, new(x, Back), 0));
    if (i != 1) pieces.Add((i % 2 == 0 ? FenceB : FenceC, new(x, Front), 0)); // the opening is beside the house, to the front
}
for (int i = 0; i < 2; i++) { float z = Back + (Front - Back) / 2 * (i + .5f); pieces.Add((FenceC, new(Left, z), 90)); pieces.Add((FenceA, new(Right, z), 90)); }
Vector2 lowest = new(-270, -115), highest = new(305, 115);

string mod = args[2], folder = Path.Combine(mod, "leveldata");
using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(mod, "config", "horses.json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
var towns = config.RootElement.GetProperty("stable").GetProperty("house").GetProperty("towns").EnumerateArray().Select(t => t.GetString()!).ToList();
var edits = new LevelEdits();
var made = new List<object>();
foreach (string name in towns.Where(t => args.Length < 4 || args[3..].Contains(t)))
{
    var town = levels.Towns().Select(t => (t.Position, Data: db.Find(t.TownId) is { } r && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase) ? TownData.From(r) : null)).FirstOrDefault(t => t.Data is not null);
    if (town.Data is not { } data) { Console.WriteLine($"{name}: no such town on the map"); continue; }

    var middle = new Vector2(town.Position.X, town.Position.Z);
    float radius = data.Radius;
    var near = standing.Where(b => Vector2.Distance(b.At, middle) < radius + 900).Select(b => (b.At, Far: Reach(b.BuildingId))).Concat(rocks.Where(r => Vector2.Distance(r.At, middle) < radius + 2500)).ToList();
    var ways = roads.Where(r => r.Points.Any(p => Vector2.Distance(p, middle) < radius + 2500)).ToList();

    int tried = 0, free = 0;
    var flattest = (House: 1e6f, Yard: 1e6f, At: middle);

    // The best place where the ground rises no more than that under the house and under the paddock.
    (float Score, Vector2 At, float Yaw, float Rise)? Search(float mostHouse, float mostYard)
    {
        (float Score, Vector2 At, float Yaw, float Rise)? best = null;
        for (float r = 250; r <= radius * .92f; r += 50)
        {
            if (best is { } b0 && r > b0.Score + 250) break; // nothing further out can be better
            for (float a = 0; a < 360; a += MathF.Max(2, 2200 / r))
            {
                var at = middle + r * new Vector2(MathF.Sin(a * MathF.PI / 180), MathF.Cos(a * MathF.PI / 180));
                float home = MathF.Atan2(middle.X - at.X, middle.Y - at.Y) * 180 / MathF.PI; // its front to the town
                foreach (float turn in (float[])[0, 30, -30, 60, -60, 90, -90])
                {
                    tried++;
                    float yaw = home + turn, s = MathF.Sin(yaw * MathF.PI / 180), c = MathF.Cos(yaw * MathF.PI / 180);
                    Vector2 World(Vector2 p) => at + new Vector2(p.X * c + p.Y * s, -p.X * s + p.Y * c);
                    Vector2 Local(Vector2 w) { var d = w - at; return new(d.X * c - d.Y * s, d.X * s + d.Y * c); }
                    bool Clear(Vector2 where, float far)
                    {
                        var p = Local(where);
                        var q = new Vector2(Math.Clamp(p.X, lowest.X, highest.X), Math.Clamp(p.Y, lowest.Y, highest.Y));
                        return Vector2.Distance(p, q) > far + 45;
                    }
                    if (near.Any(b => !Clear(b.At, b.Far))) continue;
                    if (ways.Any(w => w.Points.Zip(w.Points.Skip(1)).Any(seg => Enumerable.Range(0, 9).Any(i => ToSegment(World(new(lowest.X + (highest.X - lowest.X) * i / 8, 0)), seg.First, seg.Second) < 150 + w.Width / 2)))) continue;
                    free++;

                    // Flat: the ground under the house, and under the paddock.
                    float Rise(float x0, float x1, float z0, float z1, float step)
                    {
                        float lo = float.MaxValue, hi = float.MinValue;
                        for (float x = x0; x <= x1; x += step) for (float z = z0; z <= z1; z += step) { var w = World(new(x, z)); float h = ground.HeightAt(w.X, w.Y); lo = MathF.Min(lo, h); hi = MathF.Max(hi, h); }
                        return hi - lo;
                    }
                    float house = Rise(-265, -45, -110, 110, 22), yard = Rise(-20, 305, -95, 100, 25);
                    if (house + yard < flattest.House + flattest.Yard) flattest = (house, yard, at);
                    if (house > mostHouse || yard > mostYard) continue;

                    float score = r + 6 * house + 5 * yard + MathF.Abs(turn) * 1.5f;
                    if (best is null || score < best.Value.Score) best = (score, at, yaw, MathF.Max(house, yard));
                }
            }
        }
        return best;
    }
    if ((Search(26, 34) ?? Search(40, 70)) is not { } spot) // the house's foundation reaches far enough down for the second
    {
        Console.WriteLine($"{name}: no flat and empty place among {free} free of {tried} tried, within {radius:0}; the flattest free one rises {flattest.House:0} under the house and {flattest.Yard:0} under the paddock, at {flattest.At.X:0} {flattest.At.Y:0}");
        continue;
    }

    float sin = MathF.Sin(spot.Yaw * MathF.PI / 180), cos = MathF.Cos(spot.Yaw * MathF.PI / 180);
    var zones = new SortedSet<string>(StringComparer.Ordinal);
    foreach (var (record, p, yaw) in pieces)
    {
        var w = spot.At + new Vector2(p.X * cos + p.Y * sin, -p.X * sin + p.Y * cos);
        float h = ground.HeightAt(w.X, w.Y);
        bool isHouse = record == House;
        zones.Add(WorldLayout.ZoneOf(w.X, w.Y).FileName);
        edits.Add(record, new Vector3(w.X, h, w.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, (spot.Yaw + yaw) * MathF.PI / 180), ground.BuildingGroundAt(w.X, w.Y), levels, isHouse ? "General Shop" : null, isHouse ? "Animal Sign" : null);
    }
    var houseAt = spot.At + new Vector2(-155 * cos, 155 * sin);
    float across = (Left + Right) / 2, along = (Back + Front) / 2;
    var yardAt = spot.At + new Vector2(across * cos + along * sin, -across * sin + along * cos);
    made.Add(new
    {
        town = name, turned = MathF.Round(spot.Yaw, 1), house = new { x = MathF.Round(houseAt.X), z = MathF.Round(houseAt.Y) },
        paddock = new { x = MathF.Round(yardAt.X), z = MathF.Round(yardAt.Y), width = Right - Left, depth = Front - Back }, zones,
    });
    Console.WriteLine($"{name}: a stable at {spot.At.X:0} {spot.At.Y:0}, {Vector2.Distance(spot.At, middle):0} from the middle (the town reaches {radius:0}), turned {spot.Yaw:0}, the ground rises {spot.Rise:0.0} units; house at {houseAt.X:0} {houseAt.Y:0}");
}
if (made.Count < towns.Count) return 1;
Directory.CreateDirectory(folder);
foreach (string old in Directory.EnumerateFiles(folder, "zone.*.zone")) File.Delete(old); // what an earlier run wrote: the edits below are all there is
var saved = edits.Save(folder, levels, id => db.Find(id)?.Name ?? "Horse Stable");

// A number for each house, as the map's own buildings have one: a save names a squad's home by it, and people whose house has none are homeless after a
// load. The game's own numbers go up to some forty thousand.
int number = 1_000_000;
foreach (var zone in saved)
{
    string path = Path.Combine(folder, zone.FileName);
    var level = LevelFile.ReadFile(path);
    foreach (var house in level.Data.Records.SelectMany(r => r.Instances).Where(i => i.Target == House).ToList())
        new Hand((int)FcsRecordType.Building, SaveZone.ContainerIdOf(zone), 11111, number++, 1).Write(level.Data.Records.Single(r => house.States.Contains(r.StringId)), "handle");
    File.WriteAllBytes(path, level.ToBytes());
}
File.WriteAllText(Path.Combine(folder, "stables.json"), JsonSerializer.Serialize(new { stables = made }, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
Console.WriteLine($"{edits.Added.Count} pieces in {saved.Count} zone file(s): {string.Join(" ", saved.Select(z => z.FileName))}");
return 0;
