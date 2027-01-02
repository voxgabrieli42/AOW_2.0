// Boats in the simulation. Each boat is one Meitou carrier (MeitouClient docs/modding.md "Carriers"): the mod moves it, publishes its deck as a
// closed carrier floor (no walk from land reaches it; the mod puts people on it), keeps everyone aboard on their deck spot each tick
// (CharacterCold.Aboard), holds the helmsman at the helm (CharacterCold.ModHold) and sweeps a lane ahead of a moving hull so swimmers get out
// of its way. Ferries sail their routes on the same helm a player uses; a move order given to a helmsman sails the boat there (an order taker).
// Hulls run aground, ram, sink and leave a wreck; anyone aboard a sinking boat goes into the water and swims.
//
// Serial work in Schedule; nothing here runs in a parallel phase. Saved with the game (IModSaveData) and hashed for the one-world server.
using System.Numerics;
using System.Text.Json;
using ArtOfWar.Naval.Rules;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Carriers;
using Meitou.Simulation.Player;

namespace ArtOfWar.Naval.Sim;

/// <summary>
/// The parts the system needs from the mod: config, the Seamanship skill, how to read the ground, and how to raise the islands.
/// </summary>
public sealed record NavalSetup(string ModId, HullList Hulls, RouteList Routes, NavalTuning Tuning, ModSkill? Seamanship,
    Func<float, float, float?> GroundHeight, Action<World> RaiseIslands, Action<string> Log);

/// <summary>
/// Numbers of play (config/tuning.json).
/// </summary>
public sealed record NavalTuning
{
    /// <summary>
    /// The prevailing wind's way (degrees, the game's yaw: 0 blows toward +z).
    /// </summary>
    public float PrevailingWindDegrees { get; init; } = 60;

    /// <summary>
    /// How near a boat's side a character steps aboard, and how far off it looks for land to step onto (units).
    /// </summary>
    public float BoardReach { get; init; } = 25;
    public float LandReach { get; init; } = 90;

    /// <summary>
    /// Seamanship gained a second at a moving helm.
    /// </summary>
    public float SeamanshipPerSecond { get; init; } = 0.02f;

    /// <summary>
    /// How long a wreck stays on the water (seconds).
    /// </summary>
    public float WreckSeconds { get; init; } = 300;

    /// <summary>
    /// Whether a player may put a boat on the water without a shipwright (the launch key). On for now: the shipwright is not in yet.
    /// </summary>
    public bool FreeLaunch { get; init; } = true;

    public static NavalTuning Load(string path, Action<string>? log = null)
    {
        if (!File.Exists(path)) return new();
        try
        {
            return JsonSerializer.Deserialize<NavalTuning>(File.ReadAllText(path), HullList.Json) ?? new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"tuning {Path.GetFileName(path)} not read ({e.Message}); defaults used");
            return new();
        }
    }
}

sealed class Boat
{
    public int Number;
    public HullKind Kind = null!;
    public Motion Motion;
    public float HullHp;
    public int Faction = -1;
    public CharacterId Helmsman = CharacterId.None;
    public HelmOrder Order;
    public Vector2? Destination;
    public string Route = "";
    public FerryLeg Leg;
    public bool Sunk;
    public float SunkFor;
    public IReadOnlyList<Vector3> Spots = [];

    /// <summary>
    /// Everyone aboard but the helmsman, by the deck spot each holds.
    /// </summary>
    public readonly SortedDictionary<int, CharacterId> Aboard = [];

    public Vector3 Position;
    public Quaternion Rotation = Quaternion.Identity;

    public int FreeSpot()
    {
        for (int i = 0; i < Spots.Count; i++)
            if (!Aboard.ContainsKey(i)) return i;
        return -1;
    }

    public bool Holds(CharacterId id) => Helmsman == id || Aboard.ContainsValue(id);
}

sealed class NavalSystem(NavalSetup setup) : ITickSystem, IWorldReady, IStateHashed, IModSaveData, ISnapshotSource, IOrderTaker
{
    public const string Name = "naval";

    /// <summary>
    /// How often a character walking to a boat has its walk renewed (ticks).
    /// </summary>
    const int WalkRenewTicks = 60;

    readonly List<Boat> _boats = [];
    readonly Dictionary<CharacterId, (int Boat, long Since)> _walkingTo = [];
    int _next = 1;
    uint Owner => CarrierId.OwnerOf(setup.ModId);
    NavalView _view = NavalView.Empty;

    CarrierId CarrierOf(Boat b) => CarrierId.Of(setup.ModId, b.Number);

    Boat? BoatOf(CharacterId id) => _boats.FirstOrDefault(b => b.Holds(id));

    #region World

    public void Ready(World world, bool fromSave)
    {
        if (!fromSave)
        {
            _boats.Clear();
            _walkingTo.Clear();
            _next = 1;
        }
        try
        {
            setup.RaiseIslands(world);
        }
        catch (Exception e)
        {
            setup.Log($"islands not raised ({e.GetType().Name}: {e.Message})");
        }
        SpawnFerries();
        Publish(world);
    }

    void SpawnFerries()
    {
        foreach (var route in setup.Routes.Routes.Where(r => r.Enabled))
        {
            if (_boats.Any(b => b.Route == route.Id && !b.Sunk)) continue;
            if (setup.Hulls.For(route.Hull) is not { } hull)
            {
                setup.Log($"ferry {route.Id}: no hull {route.Hull}");
                continue;
            }
            var first = route.Stops[0];
            var boat = Launch(hull, first.At, first.Heading * MathF.PI / 180, -1);
            boat.Route = route.Id;
            boat.Leg = new FerryLeg { Stop = 0, Phase = FerryPhase.Docked };
        }
    }

    Boat Launch(HullKind hull, Vector2 at, float yaw, int faction)
    {
        var boat = new Boat
        {
            Number = _next++,
            Kind = hull,
            Motion = new Motion { Position = at, Yaw = Sailing.Wrap(yaw) },
            HullHp = hull.Hull,
            Faction = faction,
            Spots = Deck.Spots(hull),
        };
        _boats.Add(boat);
        return boat;
    }

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_next);
        foreach (var b in _boats)
        {
            hasher.Add(b.Number);
            hasher.Add(b.Motion.Position);
            hasher.Add(b.Motion.Yaw);
            hasher.Add(b.Motion.Speed);
            hasher.Add(b.HullHp);
            hasher.Add(b.Sunk);
            hasher.Add(b.Helmsman);
            foreach (var (spot, id) in b.Aboard)
            {
                hasher.Add(spot);
                hasher.Add(id);
            }
        }
    }

    #endregion

    #region Commands

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var command in commands)
        {
            switch (command)
            {
                case NavalLaunch launch:
                    DoLaunch(world, launch);
                    break;
                case NavalBoard board:
                    Board(world, board.Character, board.Boat);
                    break;
                case NavalLeave leave:
                    Leave(world, leave.Character, toLand: true);
                    break;
                case NavalHelm helm:
                    Helm(world, helm.Character, helm.Take);
                    break;
                case NavalSteer steer:
                    if (BoatOf(steer.Character) is { } b && b.Helmsman == steer.Character)
                    {
                        b.Order = new HelmOrder(steer.Throttle, steer.Rudder).Clamped;
                        b.Destination = null;
                    }
                    break;
                case NavalLand land:
                    Land(world, land);
                    break;
            }
        }
    }

    /// <summary>
    /// A move order to a helmsman sails the boat there; one to anyone else aboard is dropped (they stay aboard until told to leave).
    /// </summary>
    public IReadOnlyList<SimCommand> Take(World world, IReadOnlyList<SimCommand> commands)
    {
        if (_boats.Count == 0) return commands;

        List<SimCommand>? left = null;
        for (int i = 0; i < commands.Count; i++)
        {
            var command = commands[i];
            if (command is MoveOrder move && move.Characters.Any(c => BoatOf(c) is not null))
            {
                left ??= [.. commands.Take(i)];
                var rest = new List<CharacterId>();
                foreach (var c in move.Characters)
                {
                    if (BoatOf(c) is not { } boat) rest.Add(c);
                    else if (boat.Helmsman == c) boat.Destination = new Vector2(move.Target.X, move.Target.Z);
                }
                if (rest.Count > 0) left.Add(move with { Characters = rest });
                continue;
            }
            left?.Add(command);
        }
        return left ?? commands;
    }

    void DoLaunch(World world, NavalLaunch launch)
    {
        if (!setup.Tuning.FreeLaunch || setup.Hulls.For(launch.Hull) is not { } hull) return;
        if (!Live(world, launch.By, out int slot)) return;
        var at = new Vector2(launch.X, launch.Z);
        var by = world.Characters.Previous[slot].Position;
        if (Vector2.Distance(at, new Vector2(by.X, by.Z)) > hull.Length + setup.Tuning.LandReach) return;
        if (Depth(at) is { } d && d < hull.Draft) return; // not on dry land or in the shallows
        Launch(hull, at, launch.Yaw, world.Characters.Cold(slot)!.Faction);
    }

    void Board(World world, CharacterId who, int number)
    {
        if (_boats.FirstOrDefault(b => b.Number == number && !b.Sunk) is not { } boat || !Live(world, who, out int slot)) return;
        if (BoatOf(who) is { } already)
        {
            if (already == boat) return;
            Leave(world, who, toLand: false);
        }

        var at = world.Characters.Previous[slot].Position;
        if (!Deck.InReach(boat.Kind, at, boat.Position, boat.Rotation, setup.Tuning.BoardReach))
        {
            _walkingTo[who] = (number, world.Tick);
            WalkToSide(world, who, boat, at);
            return;
        }
        int spot = boat.FreeSpot();
        if (spot < 0) return; // full
        _walkingTo.Remove(who);
        boat.Aboard[spot] = who;
        var cold = world.Characters.Cold(slot)!;
        cold.Aboard = new CarrierPlace(CarrierOf(boat));
        PlaceOnDeck(world, slot, boat, boat.Spots[spot]);
    }

    void WalkToSide(World world, CharacterId who, Boat boat, Vector3 from)
    {
        var local = Deck.ToLocal(from, boat.Position, boat.Rotation);
        float side = local.X < 0 ? -1 : 1;
        var target = Deck.ToWorld(new Vector3(side * (boat.Kind.Beam / 2 + setup.Tuning.BoardReach * 0.5f), 0,
            Math.Clamp(local.Z, -boat.Kind.Length * 0.4f, boat.Kind.Length * 0.4f)), boat.Position, boat.Rotation);
        world.GiveOrder(who, TaskType.MoveCusOrdered, point: target with { Y = Sailing.WaterLevel });
    }

    void Helm(World world, CharacterId who, bool take)
    {
        if (BoatOf(who) is not { } boat || !Live(world, who, out int slot)) return;
        var cold = world.Characters.Cold(slot)!;
        if (!take)
        {
            if (boat.Helmsman != who) return;
            boat.Helmsman = CharacterId.None;
            boat.Order = HelmOrder.Idle;
            boat.Destination = null;
            cold.ModHold = null;
            int spot = boat.FreeSpot();
            if (spot < 0)
            {
                Leave(world, who, toLand: false);
                return;
            }
            boat.Aboard[spot] = who;
            cold.Aboard = new CarrierPlace(CarrierOf(boat));
            return;
        }
        if (!boat.Helmsman.IsNone || boat.Route.Length > 0) return; // taken, or a ferry with its own crew
        foreach (var (spot, id) in boat.Aboard.ToList())
            if (id == who) boat.Aboard.Remove(spot);
        boat.Helmsman = who;
        cold.Aboard = null;
        cold.ModHold = new CharacterHold(CarrierOf(boat));
    }

    void Land(World world, NavalLand land)
    {
        if (_boats.FirstOrDefault(b => b.Number == land.Boat) is not { } boat || !Live(world, land.By, out int bySlot)) return;
        int faction = world.Characters.Cold(bySlot)!.Faction;
        foreach (var id in boat.Aboard.Values.ToList())
        {
            if (Live(world, id, out int slot) && world.Characters.Cold(slot)!.Faction == faction && LandingPoint(boat, slot, world) is not null)
                Leave(world, id, toLand: true);
        }
    }

    /// <summary>
    /// Takes a character off its boat: to the nearest dry ground in reach, else (or when <paramref name="toLand"/> is false) over the side.
    /// </summary>
    void Leave(World world, CharacterId who, bool toLand)
    {
        _walkingTo.Remove(who);
        if (BoatOf(who) is not { } boat) return;
        if (boat.Helmsman == who)
        {
            boat.Helmsman = CharacterId.None;
            boat.Order = HelmOrder.Idle;
            boat.Destination = null;
        }
        foreach (var (spot, id) in boat.Aboard.ToList())
            if (id == who) boat.Aboard.Remove(spot);

        if (!world.Characters.TryResolveNext(who, out int slot) || world.Characters.Cold(slot) is not { } cold) return;
        cold.Aboard = null;
        cold.ModHold = null;
        if (!world.Characters.IsAlive(who)) return;

        var point = toLand ? LandingPoint(boat, slot, world) : null;
        if (point is null)
        {
            var at = world.Characters.Previous[slot].Position;
            var local = Deck.ToLocal(at, boat.Position, boat.Rotation);
            float side = local.X < 0 ? -1 : 1;
            var over = Deck.ToWorld(new Vector3(side * (boat.Kind.Beam / 2 + 8), 0, local.Z), boat.Position, boat.Rotation);
            point = over with { Y = Sailing.WaterLevel };
        }
        world.Characters.Place(slot, point.Value, boat.Motion.Yaw);
    }

    /// <summary>
    /// The nearest dry point round the boat within the landing reach, looked for on rings out from the hull's sides, bow and stern.
    /// </summary>
    Vector3? LandingPoint(Boat boat, int slot, World world)
    {
        var at = world.Characters.Previous[slot].Position;
        Vector3? best = null;
        float bestDistance = float.MaxValue;
        float half = boat.Kind.Length / 2, beam = boat.Kind.Beam / 2;
        for (float out_ = 8; out_ <= setup.Tuning.LandReach; out_ += 12)
        {
            for (int k = 0; k < 16; k++)
            {
                float a = k * MathF.Tau / 16;
                var local = new Vector3(MathF.Cos(a) * (beam + out_), 0, MathF.Sin(a) * (half + out_));
                var world_ = Deck.ToWorld(local, boat.Position, boat.Rotation);
                if (setup.GroundHeight(world_.X, world_.Z) is not { } ground || ground < Sailing.WaterLevel + 1) continue;

                float d = Vector3.Distance(world_, at);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = world_ with { Y = ground };
                }
            }
            if (best is not null) return best;
        }
        return best;
    }

    #endregion

    #region Tick

    public void Schedule(World world)
    {
        float dt = world.Settings.TickSeconds;
        double seconds = world.Tick * (double)dt;
        var wind = Wind.At(world.GameHours * 3600, setup.Tuning.PrevailingWindDegrees * MathF.PI / 180, world.Seed);

        KeepWalkers(world);
        foreach (var boat in _boats)
        {
            if (boat.Sunk)
            {
                boat.SunkFor += dt;
                continue;
            }
            DropGone(world, boat);
            var crew = CrewOf(world, boat);
            var order = Orders(boat, crew, dt);
            float before = boat.Motion.Speed;
            boat.Motion = Sailing.Step(boat.Motion, boat.Kind, crew, order, wind, dt, Depth);
            if (boat.Motion.Aground && before != 0) Hurt(world, boat, Sailing.GroundingDamage(boat.Kind, before));
            (boat.Position, boat.Rotation) = Sailing.Frame(boat.Motion, seconds, boat.Number);
            Train(world, boat, dt);
        }
        Collide(world);
        foreach (var boat in _boats.Where(b => !b.Sunk)) KeepAboard(world, boat);
        _boats.RemoveAll(b => b.Sunk && b.SunkFor > setup.Tuning.WreckSeconds);
        PublishSpaces(world);
        _view = View(wind);
    }

    /// <summary>
    /// Who works the boat: the helmsman's seamanship, and the rowers on the benches (the first spots) with their strength and athletics. A
    /// ferry has its own crew.
    /// </summary>
    Crew CrewOf(World world, Boat boat)
    {
        if (boat.Route.Length > 0) return new Crew(true, 50, boat.Kind.Rowers, 50);

        float seamanship = 0;
        bool helmed = Live(world, boat.Helmsman, out int helmSlot);
        if (helmed && world.Characters.Cold(helmSlot)?.Stats is { } hs && setup.Seamanship is { } skill) seamanship = skill.Level(hs);

        int rowers = 0;
        float strength = 0;
        foreach (var (spot, id) in boat.Aboard)
        {
            if (spot >= boat.Kind.Rowers) break;
            if (!Live(world, id, out int slot) || world.Characters.Cold(slot)?.Stats is not { } stats) continue;
            rowers++;
            strength += (stats[StatsEnumerated.Strength] + stats[StatsEnumerated.Athletics]) / 2;
        }
        return new Crew(helmed, seamanship, rowers, rowers > 0 ? strength / rowers : 0);
    }

    HelmOrder Orders(Boat boat, Crew crew, float dt)
    {
        if (boat.Route.Length > 0 && setup.Routes.Routes.FirstOrDefault(r => r.Id == boat.Route) is { } route)
        {
            var order = Autopilot.Advance(route, ref boat.Leg, boat.Motion, boat.Kind, dt);
            if (boat.Leg.Phase == FerryPhase.Docked) Moor(boat, route.Stops[boat.Leg.Stop], dt);
            return order;
        }
        if (!crew.Helmed) return HelmOrder.Idle;
        if (boat.Destination is { } aim)
        {
            if (Vector2.Distance(boat.Motion.Position, aim) < Autopilot.DockReach)
            {
                boat.Destination = null;
                return HelmOrder.Idle;
            }
            return Autopilot.Steer(boat.Motion, boat.Kind, aim, final: true);
        }
        return boat.Order;
    }

    /// <summary>
    /// A docked ferry warps in to its berth: settles onto the stop and turns to its heading.
    /// </summary>
    static void Moor(Boat boat, FerryStop stop, float dt)
    {
        float k = Math.Clamp(dt * 0.8f, 0, 1);
        boat.Motion.Speed *= 1 - k;
        boat.Motion.Position = Vector2.Lerp(boat.Motion.Position, stop.At, k);
        boat.Motion.Yaw = Sailing.Wrap(boat.Motion.Yaw + Sailing.Wrap(stop.Heading * MathF.PI / 180 - boat.Motion.Yaw) * k);
        boat.Motion.TurnRate = 0;
    }

    void Train(World world, Boat boat, float dt)
    {
        if (setup.Seamanship is not { } skill || MathF.Abs(boat.Motion.Speed) < 5 || !Live(world, boat.Helmsman, out int slot)) return;
        if (world.Characters.Cold(slot)?.Stats is { } stats) skill.Gain(stats, setup.Tuning.SeamanshipPerSecond * dt);
    }

    /// <summary>
    /// Boats that touch push apart; the one closing faster deals a ram (a mengchong deals double and takes a third).
    /// </summary>
    void Collide(World world)
    {
        for (int i = 0; i < _boats.Count; i++)
        for (int j = i + 1; j < _boats.Count; j++)
        {
            var a = _boats[i];
            var b = _boats[j];
            if (a.Sunk || b.Sunk) continue;

            var (pa, pb) = Closest(a, b);
            float reach = (a.Kind.Beam + b.Kind.Beam) / 2;
            var d = pb - pa;
            float distance = d.Length();
            if (distance >= reach || distance < 1e-3f) continue;

            var normal = d / distance;
            var va = a.Motion.Forward * a.Motion.Speed;
            var vb = b.Motion.Forward * b.Motion.Speed;
            float closing = Vector2.Dot(va - vb, normal);
            if (closing > 0)
            {
                bool aRams = Vector2.Dot(va, normal) >= -Vector2.Dot(vb, normal);
                var (rammer, victim) = aRams ? (a, b) : (b, a);
                var (hit, back) = Sailing.RamDamage(rammer.Kind, victim.Kind, closing);
                Hurt(world, victim, hit);
                Hurt(world, rammer, back);
                a.Motion.Speed *= 0.3f;
                b.Motion.Speed *= 0.3f;
            }
            float push = (reach - distance) / 2 + 0.5f;
            a.Motion.Position -= normal * push;
            b.Motion.Position += normal * push;
        }
    }

    /// <summary>
    /// The nearest points of two hulls' keel lines.
    /// </summary>
    static (Vector2, Vector2) Closest(Boat a, Boat b)
    {
        var a0 = a.Motion.Position - a.Motion.Forward * a.Kind.Length / 2;
        var a1 = a.Motion.Position + a.Motion.Forward * a.Kind.Length / 2;
        var b0 = b.Motion.Position - b.Motion.Forward * b.Kind.Length / 2;
        var b1 = b.Motion.Position + b.Motion.Forward * b.Kind.Length / 2;
        (Vector2, Vector2) best = (a.Motion.Position, b.Motion.Position);
        float bestD = float.MaxValue;
        for (int k = 0; k <= 8; k++)
        {
            var p = Vector2.Lerp(a0, a1, k / 8f);
            var q = OnSegment(p, b0, b1);
            float d = Vector2.DistanceSquared(p, q);
            if (d < bestD) (bestD, best) = (d, (p, q));
        }
        return best;
    }

    static Vector2 OnSegment(Vector2 p, Vector2 s0, Vector2 s1)
    {
        var s = s1 - s0;
        float t = s.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - s0, s) / s.LengthSquared(), 0, 1);
        return s0 + s * t;
    }

    void Hurt(World world, Boat boat, float damage)
    {
        if (damage <= 0 || boat.Sunk) return;
        boat.HullHp -= damage;
        if (boat.HullHp > 0) return;

        boat.HullHp = 0;
        boat.Sunk = true;
        boat.Motion.Speed = 0;
        foreach (var id in boat.Aboard.Values.ToList()) Leave(world, id, toLand: false);
        if (!boat.Helmsman.IsNone) Leave(world, boat.Helmsman, toLand: false);
    }

    void DropGone(World world, Boat boat)
    {
        foreach (var (spot, id) in boat.Aboard.ToList())
            if (!Live(world, id, out _)) Leave(world, id, toLand: false);
        if (!boat.Helmsman.IsNone && !Live(world, boat.Helmsman, out _)) Leave(world, boat.Helmsman, toLand: false);
    }

    /// <summary>
    /// Keeps everyone aboard on their spot and the helmsman at the helm, leaning with the hull.
    /// </summary>
    void KeepAboard(World world, Boat boat)
    {
        var carrier = CarrierOf(boat);
        foreach (var (spot, id) in boat.Aboard)
        {
            if (!world.Characters.TryResolveNext(id, out int slot) || world.Characters.Cold(slot) is not { } cold) continue;
            cold.Aboard ??= new CarrierPlace(carrier);
            PlaceOnDeck(world, slot, boat, boat.Spots[spot]);
        }
        if (Live(world, boat.Helmsman, out int helmSlot))
        {
            var cold = world.Characters.Cold(helmSlot)!;
            cold.ModHold ??= new CharacterHold(carrier);
            cold.ModHold.Lean = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, boat.Motion.Heel);
            PlaceOnDeck(world, helmSlot, boat, boat.Kind.HelmAt);
        }
    }

    static void PlaceOnDeck(World world, int slot, Boat boat, Vector3 local) =>
        world.Characters.Place(slot, Deck.ToWorld(local, boat.Position, boat.Rotation), boat.Motion.Yaw);

    /// <summary>
    /// Renews the walk of characters on their way to a boat, and puts them aboard once in reach.
    /// </summary>
    void KeepWalkers(World world)
    {
        foreach (var (who, (number, since)) in _walkingTo.ToList())
        {
            var boat = _boats.FirstOrDefault(b => b.Number == number && !b.Sunk);
            if (boat is null || !Live(world, who, out int slot))
            {
                _walkingTo.Remove(who);
                continue;
            }
            var at = world.Characters.Previous[slot].Position;
            if (Deck.InReach(boat.Kind, at, boat.Position, boat.Rotation, setup.Tuning.BoardReach)) Board(world, who, number);
            else if ((world.Tick - since) % WalkRenewTicks == WalkRenewTicks - 1) WalkToSide(world, who, boat, at);
        }
    }

    void PublishSpaces(World world)
    {
        var floors = new List<CarrierFloor>();
        var lanes = new List<CarrierLane>();
        foreach (var boat in _boats.Where(b => !b.Sunk))
        {
            foreach (var group in boat.Kind.DeckAreas.GroupBy(a => a.Height))
                floors.Add(new CarrierFloor(CarrierOf(boat), boat.Position, boat.Rotation, group.Key,
                    [.. group.Select(a => new FloorArea(new Vector2(a.Min.X, a.Min.Y), new Vector2(a.Max.X, a.Max.Y)))]) { Closed = true });
            if (MathF.Abs(boat.Motion.Speed) > 3)
                lanes.Add(new CarrierLane(boat.Position, boat.Rotation, new Vector3(boat.Kind.Beam / 2, boat.Kind.DeckHeight, boat.Kind.Length / 2),
                    MathF.Sign(boat.Motion.Speed), MathF.Abs(boat.Motion.Speed) * 1.5f));
        }
        world.CarrierSpaces.SetFloors(Owner, floors);
        world.CarrierSpaces.SetLanes(Owner, lanes);
    }

    #endregion

    #region View and save

    NavalView View(Wind wind) => new([.. _boats.Select(b => new BoatView(b.Number, b.Kind.Id, b.Kind.Name, b.Sunk ? b.Kind.Wreck : b.Kind.Mesh,
        b.Position, b.Rotation, b.Motion.Speed, b.HullHp, b.Kind.Hull, b.Sunk, b.Motion.Aground, b.Faction, b.Helmsman, b.Aboard.Count,
        b.Kind.Capacity, RouteName(b), Status(b)) { People = [.. b.Aboard.Values] })], wind.Toward, wind.Strength);

    string RouteName(Boat b) => b.Route.Length == 0 ? "" : setup.Routes.Routes.FirstOrDefault(r => r.Id == b.Route)?.Name ?? b.Route;

    string Status(Boat b)
    {
        if (b.Sunk) return "Wrecked";
        if (b.Motion.Aground) return "Aground";
        if (b.Route.Length > 0 && setup.Routes.Routes.FirstOrDefault(r => r.Id == b.Route) is { } route)
        {
            var stop = route.Stops[b.Leg.Stop % route.Stops.Count];
            return b.Leg.Phase == FerryPhase.Docked ? $"Docked at {stop.Name}" : $"Bound for {stop.Name}";
        }
        if (b.Destination is not null) return "Sailing to a point";
        return b.Helmsman.IsNone ? (MathF.Abs(b.Motion.Speed) > 1 ? "Adrift" : "Moored") : "Under way";
    }

    void Publish(World world) => _view = View(Wind.At(world.GameHours * 3600, setup.Tuning.PrevailingWindDegrees * MathF.PI / 180, world.Seed));

    object? ISnapshotSource.Publish(World world) => _view;

    sealed record SavedBoat(int Number, string Hull, float X, float Z, float Yaw, float Speed, float HullHp, int Faction, bool Sunk, float SunkFor,
        string Route, int Stop, int Via, int Phase, float Waited, int[] Helmsman, Dictionary<int, int[]> Aboard);

    sealed record SavedNaval(int Next, List<SavedBoat> Boats);

    public void Write(Stream stream)
    {
        var saved = new SavedNaval(_next, [.. _boats.Select(b => new SavedBoat(b.Number, b.Kind.Id, b.Motion.Position.X, b.Motion.Position.Y,
            b.Motion.Yaw, b.Motion.Speed, b.HullHp, b.Faction, b.Sunk, b.SunkFor, b.Route, b.Leg.Stop, b.Leg.Via, (int)b.Leg.Phase, b.Leg.Waited,
            [b.Helmsman.Slot, b.Helmsman.Generation], b.Aboard.ToDictionary(p => p.Key, p => new[] { p.Value.Slot, p.Value.Generation })))]);
        JsonSerializer.Serialize(stream, saved);
    }

    public void Read(Stream stream)
    {
        _boats.Clear();
        _walkingTo.Clear();
        var saved = JsonSerializer.Deserialize<SavedNaval>(stream);
        if (saved is null) return;
        _next = saved.Next;
        foreach (var s in saved.Boats)
        {
            if (setup.Hulls.For(s.Hull) is not { } hull) continue;
            var boat = new Boat
            {
                Number = s.Number,
                Kind = hull,
                Motion = new Motion { Position = new Vector2(s.X, s.Z), Yaw = s.Yaw, Speed = s.Speed },
                HullHp = s.HullHp,
                Faction = s.Faction,
                Sunk = s.Sunk,
                SunkFor = s.SunkFor,
                Route = s.Route,
                Leg = new FerryLeg { Stop = s.Stop, Via = s.Via, Phase = (FerryPhase)s.Phase, Waited = s.Waited },
                Helmsman = s.Helmsman.Length == 2 ? new CharacterId(s.Helmsman[0], s.Helmsman[1]) : CharacterId.None,
                Spots = Deck.Spots(hull),
            };
            foreach (var (spot, id) in s.Aboard)
                if (id.Length == 2 && spot < boat.Spots.Count) boat.Aboard[spot] = new CharacterId(id[0], id[1]);
            (boat.Position, boat.Rotation) = Sailing.Frame(boat.Motion, 0, boat.Number);
            _boats.Add(boat);
            _next = Math.Max(_next, boat.Number + 1);
        }
    }

    #endregion

    float? Depth(Vector2 at) => setup.GroundHeight(at.X, at.Y) is { } ground ? Sailing.WaterLevel - ground : null;

    static bool Live(World world, CharacterId id, out int slot)
    {
        slot = -1;
        return !id.IsNone && world.Characters.TryResolveNext(id, out slot) && world.Characters.Cold(slot) is not null && world.Characters.IsAlive(id);
    }
}
