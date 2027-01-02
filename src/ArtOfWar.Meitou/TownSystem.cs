using System.Numerics;
using ArtOfWar.Core.Hosting;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using World = Meitou.Simulation.World;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The strategic world's towns in the game (docs/mechanics/CITIES.md "In the game"): in each town a nation holds, its magistrate stands as a person, under
/// the magistrate's own name, and the place's archers' towers and harpoon turrets stand as buildings of the town. Serial, in the tick, after the
/// strategic world's own step; only where this game runs the nations itself (a joined game has no world, and a game whose nations are a
/// strategic server's knows too little of them).
/// </summary>
/// <remarks>
/// <para>The game's world is the record of what stands where: a magistrate is a squad of one, made with the game's own
/// <c>PopulationSystem.SpawnPlatoon</c> in the town's faction, tagged with its place and name (<see cref="TownPlan.Tag"/>) and held in its town; a
/// work is a building placed as a town's own (<c>PlannedBuilding.TownOwned</c>, the game's admin placement), found again by its town and record.
/// Both are saved by the game and sent to every joined player as any squad and building are. What this system keeps of its own is who was killed
/// where (the game tells of every death), so that a magistrate who fell is not back the next morning (<see cref="TownPlan.Mourning"/>).</para>
/// <para>A town is looked at when it loads and once a strategic day while it is loaded: only then is there ground to stand on (the navmesh of a
/// town nobody is near is not built). Squads whose place is no longer theirs are taken away wherever they are.</para>
/// </remarks>
/// <param name="settings">Which squad stands for a magistrate and which buildings for the works; an empty id leaves that out.</param>
/// <param name="mod">The mod's id, which names its tags and its holds.</param>
public sealed class TownSystem(HostSettings settings, string mod, Action<string> log, Action<string> logError)
    : IPlatoonObserver, ICharacterDeathObserver, ITownLifecycleObserver, IModSaveData, IStateHashed
{
    /// <summary>Towns looked at in one step of the slow world, so a day's work never stalls a tick.</summary>
    const int TownsAStep = 2;

    /// <summary>Units round a town's middle within which its magistrate comes to stand.</summary>
    const float Round = 150;

    /// <summary>Units a work keeps from every building's own place, and under which a roof counts as over it.</summary>
    const float Clear = 60, Roof = 40;

    /// <summary>Ticks after works were asked for in a town before it is counted again: the game raises them at the next tick's start.</summary>
    const int Settle = 4;

    /// <summary>
    /// The environment variable that, set to 1, has the log say where each work was put and from which gates and centre it was reckoned: for
    /// whoever keeps a server and wants to look at them (the console's <c>tp</c> takes the same numbers).
    /// </summary>
    public const string LogVariable = "AOW_TOWNS_LOG";

    readonly bool _detail = Environment.GetEnvironmentVariable(LogVariable) == "1";

    /// <summary>The strategic day the places were last read for, and those places by the game's town.</summary>
    int _day = -1;
    readonly Dictionary<int, TownState> _stateOf = [];

    /// <summary>The towns that are loaded, and those to look at.</summary>
    readonly HashSet<int> _loaded = [];
    readonly SortedSet<int> _due = [];

    /// <summary>Squads that loaded and wait for their name, and the tick from which a town's works are counted again.</summary>
    readonly List<int> _toName = [];
    readonly Dictionary<int, long> _worksFrom = [];

    /// <summary>By place: who was killed there as its magistrate, and on which strategic day. Saved and hashed.</summary>
    readonly SortedDictionary<int, (string Name, int Day)> _fell = [];

    readonly HashSet<string> _told = [];

    public void SlowWorld(World world)
    {
        if (world.SystemOf<StrategicSystem>() is not { Standby: false } strategic || world.SystemOf<PopulationSystem>() is not { } population) return;

        bool newDay = ReadDay(strategic, population.Data);
        if (newDay)
        {
            Sweep(world, population);
            foreach (int town in _loaded) _due.Add(town);
            if (_detail) log($"day {_day}: {_loaded.Count} town(s) loaded [{string.Join(", ", _loaded.Order().Select(t => NameOf(population.Data, t)))}]");
        }
        NameLoaded(world);

        for (int n = 0; n < TownsAStep && _due.Count > 0; n++)
        {
            int town = _due.Min;
            _due.Remove(town);
            if ((uint)town >= (uint)population.Data.Sites.Count) continue;

            Keeper(world, population, town);
            Works(world, population.Data, town);
        }
    }

    /// <summary>
    /// The day's places, when the strategic day has changed: each with the game's town it stands on, the nearest of those the strategic world
    /// was put on (<see cref="StrategicSystem"/>'s towns), which is the very one but for rounding.
    /// </summary>
    bool ReadDay(StrategicSystem strategic, PopulationData data)
    {
        List<TownState> places;
        int pastured, barren;
        lock (strategic.Host.Gate)
        {
            if (strategic.Host.World is not { } w || w.Tick == _day || !ArtOfWar.Core.Anchoring.Is(w)) return false; // a world not on the game's towns says nothing of them

            _day = w.Tick;
            places = CityFeed.Places(w, WarMap.MapExtent);
            (pastured, barren) = (w.Sites.Count(s => s.Pasture is not null), w.Sites.Count(s => s.Pasture == 0));
        }
        _stateOf.Clear();
        foreach (var place in places)
        {
            (int town, float best) = (-1, 200f * 200f);
            foreach (var site in data.Sites)
            {
                if (!Static(site)) continue;

                float d = Square(site.Position.X - (float)place.X) + Square(site.Position.Z - (float)place.Z);
                if (d < best) (town, best) = (site.Index, d);
            }
            if (town >= 0) _stateOf.TryAdd(town, place);
        }
        if (_told.Add("towns"))
        {
            log($"{_stateOf.Count} of the nations' {places.Count} places stand on towns of the game: their magistrates and works are kept there as the towns load");
            log(pastured > 0
                ? $"horses: the game's biomes say what the land round {pastured} places carries ({barren} of them carry none): the herds, trainers and stables follow it"
                : "horses: the game's biomes hold no wild herds, so the land round each place carries horses by its terrain");
        }
        return true;
    }

    static string NameOf(PopulationData data, int town) => (uint)town < (uint)data.Sites.Count ? $"{data.Sites[town].Town.Name} #{town}" : $"#{town}";

    /// <summary>
    /// The middle of a town: of its buildings that are no walls or gates, where the game's own place for the town (its marker, which often
    /// stands near one edge) is only where it is named from. A town of walls alone has its marker for its middle.
    /// </summary>
    static Vector2 Middle(TownSite site)
    {
        var houses = site.Buildings.Where(b => !b.IsWall && !b.IsGate).ToList();
        return houses.Count == 0 ? new Vector2(site.Position.X, site.Position.Z) : new Vector2(houses.Average(b => b.Position.X), houses.Average(b => b.Position.Z));
    }

    /// <summary>A town that stands for good: no nest, and nothing the game only marks.</summary>
    static bool Static(TownSite site) => site.Town.Type is not (TownType.Nest or TownType.NestMarker or TownType.Null);

    // ───────────── Magistrates ─────────────

    /// <summary>Our squads by the place each is the magistrate of: the first in id order; any other of the same place is one too many.</summary>
    Dictionary<int, (Platoon Squad, string Name)> Seated(World world, List<Platoon>? spare = null)
    {
        var seated = new Dictionary<int, (Platoon, string)>();
        foreach (var p in world.Platoons.All.OrderBy(p => p.Id))
        {
            if (!p.ModTags.TryGetValue(mod, out string? tag) || TownPlan.Read(tag) is not { } who) continue;
            if (!seated.TryAdd(who.Site, (p, who.Name))) spare?.Add(p);
        }
        return seated;
    }

    /// <summary>
    /// The place a town stands for and the name of who should stand in it as its magistrate; no name when nobody should, with why: nobody keeps
    /// the place, a player does, or the town in the game is nobody's (a ruin) or a player's, so that nobody could stand there as one of its own.
    /// </summary>
    (TownState? Place, string? Wanted, string? Why) WantedIn(World world, PopulationData data, int town)
    {
        if (!_stateOf.TryGetValue(town, out var place)) return (null, null, "no nation holds it");
        if (settings.MagistrateSquad.Length == 0) return (place, null, "magistrateSquad is empty");
        if (place.Magistrate is null) return (place, null, "nobody keeps the place");
        if (place.Played) return (place, null, $"{place.Magistrate}, who keeps it, is a player's character");
        if (data.Db.Find(settings.MagistrateSquad) is null)
        {
            if (_told.Add("squad")) logError($"no magistrate stands in any town: the game has no squad template '{settings.MagistrateSquad}' (magistrateSquad)");
            return (place, null, "no such squad template");
        }
        int faction = data.FactionOfSite(town);
        if (faction < 0) return (place, null, "the town is nobody's in the game");
        return data.IsPlayerFaction(world, faction) ? (place, null, "the town is a player's in the game") : (place, place.Magistrate, null);
    }

    /// <summary>
    /// Once a day, wherever they are: the squads of places nobody keeps any more, or somebody else does, leave. Whoever keeps the place now
    /// comes when its town is next looked at.
    /// </summary>
    void Sweep(World world, PopulationSystem population)
    {
        var places = _stateOf.Values.ToDictionary(p => p.Id);
        var spare = new List<Platoon>();
        foreach (var (site, (squad, name)) in Seated(world, spare))
            if (!places.TryGetValue(site, out var place) || place.Magistrate != name || place.Played || settings.MagistrateSquad.Length == 0) spare.Add(squad);
        foreach (var squad in spare) population.DespawnPlatoon(world, squad.Id);
        foreach (int site in _fell.Keys.Where(s => !places.ContainsKey(s)).ToList()) _fell.Remove(site); // nobody holds it: nobody is mourned there
    }

    void Keeper(World world, PopulationSystem population, int town)
    {
        var data = population.Data;
        var (place, wanted, why) = WantedIn(world, data, town);
        if (_detail && why is not null) log($"{NameOf(data, town)}: no magistrate stands here: {why}");
        if (place is null) return; // no nation's place: the sweep has taken away whoever stood for it

        Seated(world).TryGetValue(place.Id, out var seated);
        var (squad, name) = seated;
        int faction = data.FactionOfSite(town);
        string? standing = squad is null ? null : squad.Faction == faction ? name : ""; // one of a faction the town is no longer of is somebody else
        // A fall is forgotten when the next one is seated, so a squad that goes by the name of the one who fell is that one: it lies dead there.
        bool mourned = _fell.TryGetValue(place.Id, out var gone) && gone.Name == name;
        if (squad is not null && standing == wanted && (mourned || Dead(world, squad)))
        {
            Fell(place.Id, name);
            standing = null;
        }

        var step = TownPlan.Keeper(wanted, standing, _fell.TryGetValue(place.Id, out var fell) ? fell : null, _day);
        if (_detail && step == KeeperStep.Leave && wanted is not null && standing is null) log($"{NameOf(data, town)}: {wanted} fell on day {fell.Day}; nobody stands here until day {fell.Day + TownPlan.Mourning}");
        if (step == KeeperStep.Leave) return;

        if (squad is not null) population.DespawnPlatoon(world, squad.Id);
        if (step == KeeperStep.Unseat) return;

        int id = population.SpawnPlatoon(world, faction, settings.MagistrateSquad, town, Middle(data.Sites[town]), 0, Round, 0, 1);
        if (id < 0 || world.Platoons.Find(id) is not { } made)
        {
            if (_detail) log($"{NameOf(data, town)}: the game found no ground for {wanted} to stand on ({id}); tomorrow");
            return;
        }

        made.ModTags[mod] = TownPlan.Tag(place.Id, wanted!);
        PopulationSystem.HoldPlatoon(world, id, mod, true);
        _fell.Remove(place.Id);
        _toName.Add(id);
        log($"{wanted} keeps {place.Name} for {place.Nation}: they stand in the town as its magistrate");
    }

    /// <summary>
    /// Whether a squad has nobody left alive: the game says so of it, or it is loaded with no member, or none that lives. One that is not loaded
    /// is taken to live.
    /// </summary>
    static bool Dead(World world, Platoon squad) =>
        squad.Dead || (squad.State == PlatoonState.Loaded && world.Squads.Find(squad.SquadId) is { } s && s.Members.TrueForAll(m => !world.Characters.IsAlive(m)));

    /// <summary>The squads that have loaded since: each one's leader goes by the magistrate's name.</summary>
    void NameLoaded(World world)
    {
        foreach (int id in _toName)
        {
            if (world.Platoons.Find(id) is not { State: PlatoonState.Loaded } p || !p.ModTags.TryGetValue(mod, out string? tag) || TownPlan.Read(tag) is not { } who) continue;
            if (world.Squads.Find(p.SquadId) is not { } squad) continue;

            var leader = !squad.Leader.IsNone ? squad.Leader : squad.Members.Count > 0 ? squad.Members[0] : CharacterId.None;
            if (leader.IsNone || !world.Characters.TryResolveNext(leader, out int slot) || world.Characters.Cold(slot) is not { } cold) continue;

            cold.Name = $"Magistrate {who.Name}";
            squad.Name = "Magistrate";
            if (_detail) log($"Magistrate {who.Name} of place {who.Site} is c:{leader.Slot}.{leader.Generation}, squad {squad.Id}, platoon {p.Id}");
        }
        _toName.Clear();
    }

    /// <summary>
    /// A magistrate was killed, in sight or far away (the game tells of every death): the town is without them for a while
    /// (<see cref="TownPlan.Mourning"/>).
    /// </summary>
    public void Died(World world, in CharacterDeath death)
    {
        if (death.Platoon < 0 || world.Platoons.Find(death.Platoon) is not { } p || !p.ModTags.TryGetValue(mod, out string? tag) || TownPlan.Read(tag) is not { } who) return;
        if (!Fell(who.Site, who.Name)) return;

        string where = _stateOf.Values.FirstOrDefault(s => s.Id == who.Site)?.Name ?? $"place {who.Site}";
        log($"{who.Name}, who kept {where}, was killed: nobody stands in the town as its magistrate for {TownPlan.Mourning} days, unless somebody else keeps the place before");
    }

    /// <summary>
    /// Notes that the magistrate <paramref name="name"/> of a place fell today; false when that was known already (the day stays the first).
    /// </summary>
    bool Fell(int site, string name)
    {
        if (_fell.TryGetValue(site, out var f) && f.Name == name) return false;

        _fell[site] = (name, _day);
        return true;
    }

    /// <summary>
    /// A squad of ours loaded: its leader is named at the next step. One the game took away because nobody of it was left fell, should no death
    /// have told of it.
    /// </summary>
    public void PlatoonChanged(World world, in PlatoonNotice notice)
    {
        if (!notice.Platoon.ModTags.TryGetValue(mod, out string? tag) || TownPlan.Read(tag) is not { } who) return;

        if (notice.Kind == PlatoonEvent.Loaded) _toName.Add(notice.Platoon.Id);
        else if (notice.Kind == PlatoonEvent.Removed && notice.Gone is PlatoonGone.LostFight or PlatoonGone.NoMembers) Fell(who.Site, who.Name);
    }

    public void TownLoaded(World world, in TownSiteNotice notice)
    {
        _loaded.Add(notice.Site);
        _due.Add(notice.Site);
        if (_detail) log($"town #{notice.Site} loaded");
    }

    public void TownUnloading(World world, in TownSiteNotice notice)
    {
        _loaded.Remove(notice.Site);
        if (_detail) log($"town #{notice.Site} unloading");
    }

    // ───────────── Works ─────────────

    /// <summary>The buildings of <paramref name="record"/> that stand in <paramref name="town"/> as the town's own, in the order of their ids.</summary>
    static List<BuildSite> Standing(World world, int town, string record) =>
        [.. world.Buildings.All.Where(s => s.TownBuilt && s.TownSiteIndex == town && s.LevelPlacement is null && s.Record == record).OrderBy(s => s.Id, StringComparer.Ordinal)];

    /// <summary>
    /// A seat the game takes a town's building from: its own, the host's, where that has a faction, else a player's who is at the world. The
    /// building is the town's whoever asks; none while nobody has ever played here.
    /// </summary>
    static int? Seat(World world)
    {
        foreach (int id in world.Players.Seats.Select(s => s.Id).Prepend(0).Distinct())
            if (world.Players.SeatOf(new DebugRemovePlayerBuilding("") { Tick = world.Tick, Seat = id }) is { Faction.Index: >= 0 }) return id;

        return null;
    }

    void Works(World world, PopulationData data, int town)
    {
        if (_worksFrom.TryGetValue(town, out long from) && world.Tick < from)
        {
            _due.Add(town); // asked for a moment ago: counted once the game has raised them
            return;
        }
        _stateOf.TryGetValue(town, out var place);
        var kinds = new[] { (Record: settings.TurretBuilding, Wanted: place?.Turrets ?? 0, What: "harpoon turret"), (Record: settings.TowerBuilding, Wanted: place?.Towers ?? 0, What: "archers' tower") }
            .Where(k => k.Record.Length > 0).DistinctBy(k => k.Record).ToList();
        if (kinds.Count == 0) return;

        var standing = kinds.Select(k => Standing(world, town, k.Record)).ToList();
        var change = new int[kinds.Count];
        for (int i = 0, others = 0; i < kinds.Count; i++)
        {
            change[i] = TownPlan.Works(kinds[i].Wanted, standing[i].Count, others);
            others += standing[i].Count + change[i]; // as many of this kind will stand
        }
        if (change.All(c => c == 0)) return;
        if (Seat(world) is not int seat)
        {
            if (_detail) log($"{NameOf(data, town)}: no seat to raise or take down works from yet");
            return;
        }

        var site = data.Sites[town];
        string where = place?.Name ?? site.Town.Name;
        for (int i = 0; i < kinds.Count; i++)
        {
            foreach (var down in standing[i].TakeLast(Math.Max(0, -change[i]))) world.Commands.Enqueue(new DebugRemovePlayerBuilding(down.Id) { Tick = world.Tick + 1, Seat = seat });
            if (change[i] < 0) log($"{-change[i]} {kinds[i].What}(s) of {where} taken down in the town");
        }

        bool asked = change.Any(c => c < 0);
        if (change.Any(c => c > 0) && _loaded.Contains(town))
        {
            string raised = Raise(world, data, site, [.. kinds.Select((k, i) => (k.Record, Math.Max(0, change[i])))], [.. standing.SelectMany(s => s)], seat);
            if (raised.Length > 0) log($"{raised} raised in {where}{(place is not null ? $" for {place.Nation}" : "")}");
            asked |= raised.Length > 0;
        }
        if (asked) _worksFrom[town] = world.Tick + Settle;
    }

    /// <summary>
    /// Raises the works asked for, as many as the town has ground for: what was raised, in words; empty when nothing was. The ground is the
    /// game's to judge: walkable, its navmesh built, under no roof, off every building's own place, and nearer this town than any other, so that
    /// the game makes the building this town's.
    /// </summary>
    string Raise(World world, PopulationData data, TownSite site, List<(string Record, int Count)> kinds, List<BuildSite> there, int seat)
    {
        foreach (var (record, _) in kinds.Where(k => data.Db.Find(k.Record) is null))
            if (_told.Add(record)) logError($"no such building '{record}' in the game's data (towerBuilding, turretBuilding): the towns get none of it");
        kinds = [.. kinds.Where(k => data.Db.Find(k.Record) is not null)];
        var walk = world.Walkability;
        var (centre, middle) = (site.Position, Middle(site));
        bool Free(double x, double z)
        {
            float fx = (float)x, fz = (float)z;
            if (walk.AwaitsMesh(fx, fz) || !walk.IsWalkable(fx, fz)) return false;

            var at = new Vector3(fx, walk.GroundHeight(fx, fz), fz);
            if (walk.InteriorNear(at, Roof) is not null || site.Buildings.Any(b => Square(b.Position.X - fx) + Square(b.Position.Z - fz) < Clear * Clear)) return false;

            float own = Square(centre.X - fx) + Square(centre.Z - fz);
            return !data.Sites.Any(o => o.Index != site.Index && Static(o) && Square(o.Position.X - fx) + Square(o.Position.Z - fz) <= own);
        }
        var gates = site.Buildings.Where(b => b.IsGate && !b.Destroyed).OrderBy(b => b.Key, StringComparer.Ordinal).Select(b => new TownGate(b.Position.X, b.Position.Z, b.Yaw)).ToList();
        var spots = TownPlan.Spots(middle.X, middle.Y, gates, kinds.Sum(k => k.Count), Free, [.. there.Select(s => ((double)s.Position.X, (double)s.Position.Z))]);

        var plans = new List<PlannedBuilding>();
        var raised = new List<string>();
        int next = 0;
        foreach (var (record, count) in kinds)
        {
            int got = 0;
            for (; got < count && next < spots.Count; got++, next++)
            {
                float x = (float)spots[next].X, z = (float)spots[next].Z;
                var outward = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(x - middle.X, z - middle.Y));
                plans.Add(new PlannedBuilding(record, new Vector3(x, walk.GroundHeight(x, z), z), outward) { TownOwned = true });
            }
            if (got > 0) raised.Add($"{got} {data.Db.Find(record)!.Name}");
        }
        if (plans.Count > 0) world.Commands.Enqueue(new DebugPlacePlayerBuildings(plans) { Tick = world.Tick + 1, Seat = seat });
        if (_detail)
        {
            static string At(double x, double z) => FormattableString.Invariant($"{x:0} {z:0}");
            log($"{site.Town.Name}: middle {At(middle.X, middle.Y)}, {gates.Count} gate(s) [{string.Join("; ", gates.Select(g => $"{At(g.X, g.Z)} along {g.Yaw * 180 / Math.PI:0} deg"))}], {there.Count} work(s) there already, seat {seat}; "
                + (plans.Count > 0 ? "put at " + string.Join("; ", plans.Select(p => $"{data.Db.Find(p.Record)!.Name} {At(p.Position.X, p.Position.Z)}")) : "no ground for any"));
        }
        return string.Join(" and ", raised);
    }

    // ───────────── What the system keeps ─────────────

    public void Hash(ref StateHasher hasher)
    {
        foreach (var (site, (name, day)) in _fell)
        {
            hasher.Add(site);
            hasher.Add(day);
            ulong h = 14695981039346656037;
            foreach (char c in name) h = (h ^ c) * 1099511628211;
            hasher.Add(h);
        }
    }

    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write((byte)1);
        writer.Write(_fell.Count);
        foreach (var (site, (name, day)) in _fell)
        {
            writer.Write(site);
            writer.Write(day);
            writer.Write(name);
        }
    }

    public void Read(Stream stream)
    {
        _fell.Clear();
        try
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            if (reader.ReadByte() != 1) throw new InvalidDataException("another format");
            for (int n = reader.ReadInt32(); n > 0; n--)
            {
                int site = reader.ReadInt32(), day = reader.ReadInt32();
                _fell[site] = (reader.ReadString(), day);
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            _fell.Clear();
            logError($"the save's fallen magistrates could not be read ({e.Message}): nobody is mourned");
        }
    }

    static float Square(float v) => v * v;
}
