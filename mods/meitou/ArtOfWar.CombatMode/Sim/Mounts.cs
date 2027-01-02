// Riding: a combat-mode character mounts one of its faction's animals with a hotkey, steers it with the stick or WASD, strikes enemies on its
// left or right from the saddle and shoots a bow. The rider is held by the mod (CharacterCold.ModHold) at the mount's place each tick and drawn on
// the mount's bone (DrawAnchor); the mount walks on the player's move orders. Strikes and arrows are the game's bolts fired in the rider's name
// (CombatSystem.ModShot), so armour, hit filters, XP, crime and relations apply as to a crossbow bolt; a saddle strike is a fast, short, unseen
// bolt along the swing. Those who are no player's ride too: the people of a squad that has horses (an army with its war horses, a caravan) get
// on them while the squad travels in peace, each on a free horse near it, and get off at the first danger to fight on foot, when the squad has
// stood a while, or when their horse falls behind; the squad's leader walks, and the horses follow the leader as any animal of a squad does.
// Meitou surfaces: "Carriers", "Bone anchors", "Bone meshes", "Shots" (MeitouClient docs/modding.md).
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Carriers;
using Meitou.Simulation.Combat;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// One kind of mount as config/mounts.json gives it.
/// </summary>
public sealed record MountKind
{
    /// <summary>
    /// Matched against the animal's race name, any case, as a part of it ("Bull" matches "Pack Bull").
    /// </summary>
    public string Race { get; init; } = "";

    public string Bone { get; init; } = "Bip01 Spine1";
    public float[] Offset { get; init; } = [0, 6, 0];
    public string RiderClip { get; init; } = "";
    public string SaddleMesh { get; init; } = "";

    /// <summary>
    /// Where the saddle hangs in the bone's frame.
    /// </summary>
    public float[] SaddleOffset { get; init; } = [0, 0, 0];

    public Vector3 Seat => Offset.Length >= 3 ? new(Offset[0], Offset[1], Offset[2]) : Vector3.Zero;

    public Vector3 SaddleAt => SaddleOffset.Length >= 3 ? new(SaddleOffset[0], SaddleOffset[1], SaddleOffset[2]) : Vector3.Zero;
}

/// <summary>
/// The mountable kinds, read once per session.
/// </summary>
public sealed class MountList(IReadOnlyList<MountKind> kinds, string arrowMesh = "")
{
    /// <summary>
    /// The mesh an arrow from the saddle flies as (empty: the game's bolt).
    /// </summary>
    public string ArrowMesh { get; } = arrowMesh;

    sealed record File
    {
        public List<MountKind> Mounts { get; init; } = [];
        public string ArrowMesh { get; init; } = "";
    }

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public IReadOnlyList<MountKind> Kinds { get; } = kinds;

    public static MountList Load(string path, Action<string>? log = null)
    {
        if (!System.IO.File.Exists(path)) return new([]);
        try
        {
            var file = JsonSerializer.Deserialize<File>(System.IO.File.ReadAllText(path), Json) ?? new File();
            return new([.. file.Mounts.Where(k => k.Race.Length > 0)], file.ArrowMesh);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"mounts {Path.GetFileName(path)} not read ({e.Message}); nothing can be ridden");
            return new([]);
        }
    }

    /// <summary>
    /// The kind for a race name, or null when it cannot be ridden.
    /// </summary>
    public MountKind? For(string? raceName) =>
        string.IsNullOrEmpty(raceName) ? null : Kinds.FirstOrDefault(k => raceName.Contains(k.Race, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Mounts and dismounts the character: onto <paramref name="Mount"/> (the right-click row), or the nearest it can ride when that is none (the mount
/// key).
/// </summary>
public sealed record CombatMountToggle(CharacterId Character, CharacterId Mount) : SimCommand;

/// <inheritdoc cref="CombatModeSetCodec"/>
sealed class CombatMountToggleCodec : Meitou.Simulation.Network.ICommandCodec<CombatMountToggle>
{
    public void Write(BinaryWriter writer, CombatMountToggle command)
    {
        foreach (var id in (CharacterId[])[command.Character, command.Mount])
        {
            writer.Write(id.Slot);
            writer.Write(id.Generation);
        }
    }

    public CombatMountToggle Read(BinaryReader reader, long tick)
    {
        CharacterId Id() => new(reader.ReadInt32(), reader.ReadInt32());
        return new(Id(), Id()) { Tick = tick };
    }
}

partial class CombatModeSystem
{
    /// <summary>
    /// Height of a rider's chest above its mount's root, where strikes and arrows start.
    /// </summary>
    const float SaddleChest = 22;

    const string SaddleKey = "artofwar.combatmode.saddle";

    sealed record Riding(CharacterId Mount, MountKind Kind);

    readonly Dictionary<CharacterId, Riding> _riding = [];

    /// <summary>Riders who are no player's, each with the ticks their squad has stood still. Hashed.</summary>
    readonly Dictionary<CharacterId, int> _npcRiders = [];

    /// <summary>Where the leader of each squad with horses stood at the last look, when, and how long the squad has marched. Hashed.</summary>
    readonly Dictionary<int, (Vector3 At, long Tick, int Marched)> _leaderAt = [];

    /// <summary>Every town of the world as a circle round its buildings, within which nobody rides (made once a world).</summary>
    List<(Vector2 Centre, float Radius)>? _townCircles;

    /// <summary>
    /// Whether a point lies in a town: within <see cref="HorseTuning.NpcTownRange"/> of the circle round a town's buildings.
    /// </summary>
    bool InTown(World world, Vector3 at)
    {
        if (_townCircles is null)
        {
            _townCircles = [];
            foreach (var site in world.SystemOf<Meitou.Simulation.Population.PopulationSystem>()?.Data.Sites ?? [])
            {
                if (site.Town.Type is Meitou.Data.Gameplay.TownType.Nest or Meitou.Data.Gameplay.TownType.NestMarker or Meitou.Data.Gameplay.TownType.Null) continue;

                var houses = site.Buildings.Where(b => !b.IsWall && !b.IsGate).ToList();
                var centre = houses.Count == 0 ? new Vector2(site.Position.X, site.Position.Z) : new Vector2(houses.Average(b => b.Position.X), houses.Average(b => b.Position.Z));
                float reach = site.Buildings.Count == 0 ? 0 : site.Buildings.Max(b => Vector2.Distance(centre, new Vector2(b.Position.X, b.Position.Z)));
                _townCircles.Add((centre, reach + HorseFormulas.Tuning.NpcTownRange));
            }
        }
        var point = new Vector2(at.X, at.Z);
        foreach (var (centre, radius) in _townCircles)
        {
            if (Vector2.DistanceSquared(point, centre) <= radius * radius) return true;
        }
        return false;
    }

    /// <summary>How many times somebody who is no player's got on a horse since the world started.</summary>
    public int NpcMounted { get; private set; }

    bool Mounted(CharacterId rider) => _riding.ContainsKey(rider);

    /// <summary>
    /// After a load nobody rides: whoever the mod still holds on a horse is let go, so nobody is left sitting in the air.
    /// </summary>
    void ResetRiders(World world)
    {
        _riding.Clear();
        _npcRiders.Clear();
        _leaderAt.Clear();
        _townCircles = null;
        NpcMounted = 0;
        var table = world.Characters;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { ModHold: { } hold } cold || hold.By != carrier) continue;

            cold.ModHold = null;
            cold.DrawAnchor = null;
            cold.ModClip = null;
        }
    }

    void HashRiders(ref Meitou.Simulation.StateHasher hasher)
    {
        foreach (var (rider, stood) in _npcRiders.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            hasher.Add(rider);
            hasher.Add(stood);
        }
        foreach (var (squad, (at, tick, marched)) in _leaderAt.OrderBy(p => p.Key))
        {
            hasher.Add(squad);
            hasher.Add(at.X);
            hasher.Add(at.Z);
            hasher.Add(tick);
            hasher.Add(marched);
        }
    }

    /// <summary>
    /// Twice a second, for those who are no player's: riders get off at danger, when their squad has stood, or when their horse fell behind; and
    /// each free horse of a squad on the move takes one of the squad's people who stands near it.
    /// </summary>
    void NpcRidingStep(World world, long tick)
    {
        var table = world.Characters;
        var t = HorseFormulas.Tuning;

        // Each squad's leader: how fast it went since the last look, how long the squad has marched, and whether it is in a town (where it
        // stood at the last look and its march are kept from look to look).
        var looked = new Dictionary<int, (int Slot, float Speed, Vector3 At, int Marched, bool InTown)?>();
        (int Slot, float Speed, int Marched, bool InTown)? LeaderOf(int squadId)
        {
            if (!looked.TryGetValue(squadId, out var found))
            {
                found = null;
                if (world.Squads.Find(squadId) is { Dead: false } squad && !squad.Leader.IsNone && WorldReads.Live(world, squad.Leader, out int slot))
                {
                    var at = table.Previous[slot].Position;
                    float speed = 0;
                    int marched = 0;
                    if (_leaderAt.TryGetValue(squadId, out var last) && tick > last.Tick)
                    {
                        float dx = at.X - last.At.X, dz = at.Z - last.At.Z;
                        speed = MathF.Sqrt(dx * dx + dz * dz) * CombatRules.TicksPerSecond / (tick - last.Tick);
                        marched = HorseFormulas.Marched(last.Marched, speed, (int)(tick - last.Tick));
                    }
                    found = (slot, speed, at, marched, InTown(world, at));
                }
                looked[squadId] = found;
            }
            return found is { } f ? (f.Slot, f.Speed, f.Marched, f.InTown) : null;
        }
        void Remember()
        {
            _leaderAt.Clear();
            foreach (var (squadId, found) in looked)
            {
                if (found is { } f) _leaderAt[squadId] = (f.At, tick, f.Marched);
            }
        }

        foreach (var (riderId, stood) in _npcRiders.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation).ToList())
        {
            if (!_riding.TryGetValue(riderId, out var riding) || !WorldReads.Live(world, riderId, out int slot) || !WorldReads.Live(world, riding.Mount, out int mountSlot))
            {
                Dismount(world, riderId);
                _npcRiders.Remove(riderId);
                continue;
            }

            var rider = table.Cold(slot)!;
            float danger = _horses.TryGetValue(riding.Mount, out var h) ? h.Danger : 0;
            var leader = LeaderOf(rider.SquadId);
            int now = leader is { Speed: var speed } && speed >= t.NpcMoveSpeed ? 0 : stood + HorseTicks;
            float away = leader is { Slot: var leaderSlot } ? Vector3.Distance(table.Previous[mountSlot].Position, table.Previous[leaderSlot].Position) : float.MaxValue;
            if (!t.NpcRiding || rider.InCombat || Bolting(riding.Mount, tick) || HorseFormulas.NpcGetsOff(danger, now, away, leader is { InTown: true }))
            {
                Dismount(world, riderId);
                _npcRiders.Remove(riderId);
            }
            else _npcRiders[riderId] = now;
        }
        if (!t.NpcRiding)
        {
            Remember();
            return;
        }

        var taken = _riding.Values.Select(r => r.Mount).ToHashSet();
        var riders = _riding.Keys.ToHashSet();
        foreach (var (horseId, h) in _horses.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            if (h.Wild || !HorseRules.MayRide(horse: true, h.Saddle) || taken.Contains(horseId) || Bolting(horseId, tick) || !WorldReads.Live(world, horseId, out int horseSlot)) continue;
            if (table.Cold(horseSlot) is not { IsPlayer: false, ModHold: null } horse || CharacterFacts.Down(horse)) continue;
            if (mounts.For(horse.Race?.Name) is not { } kind) continue;
            if (world.Squads.Find(horse.SquadId) is not { Dead: false } squad || LeaderOf(squad.Id) is not { } leader) continue;

            var at = table.Previous[horseSlot].Position;
            (CharacterId Id, int Slot, float Distance) best = (CharacterId.None, -1, float.MaxValue);
            foreach (var member in squad.Members)
            {
                if (riders.Contains(member) || _tamings.ContainsKey(member) || !WorldReads.Live(world, member, out int slot)) continue;
                if (table.Cold(slot) is not { Animal: null, IsPlayer: false } who) continue;

                bool fit = !who.InCombat && !CharacterFacts.Down(who) && !who.IsImprisoned && who.SlaveState == 0 && who.ModHold is null && who.CarriedBy.IsNone;
                if (!HorseFormulas.NpcMounts(member == squad.Leader, fit, h.Danger, leader.Marched, leader.InTown)) continue;

                float d = Vector3.Distance(at, table.Previous[slot].Position);
                if (d <= t.NpcMountRange && (d < best.Distance || (d == best.Distance && slot < best.Slot))) best = (member, slot, d);
            }
            if (best.Id.IsNone) continue;

            _riding[best.Id] = new Riding(horseId, kind);
            _npcRiders[best.Id] = 0;
            table.Cold(best.Slot)!.ModHold = new CharacterHold(carrier);
            riders.Add(best.Id);
            taken.Add(horseId);
            NpcMounted++;
        }
        Remember();
    }

    void ToggleMount(World world, CombatMountToggle command)
    {
        if (!_controlled.TryGetValue(command.Character, out var control) || control.Seat != command.Seat) return;
        _boardDue = true; // who is on which horse is on the board
        if (_riding.TryGetValue(command.Character, out var riding))
        {
            // Off the mount; and from it onto another when that other one was named.
            Dismount(world, command.Character);
            if (command.Mount.IsNone || command.Mount == riding.Mount) return;
        }
        if (!WorldReads.Live(world, command.Character, out int slot)) return;

        var table = world.Characters;
        var rider = table.Cold(slot)!;
        var at = WorldReads.Position(world, slot);
        var taken = _riding.Values.Select(r => r.Mount).ToHashSet();
        var near = new List<(CharacterId Id, MountKind Kind, float Distance, bool Horse, SaddleKind Saddle)>();
        for (int other = 0; other < table.HighWater; other++)
        {
            if (other == slot || table.Cold(other) is not { Animal: not null } animal || !table.Previous[other].Alive) continue;
            if (animal.Faction != rider.Faction || animal.Medical is { Dead: true } || taken.Contains(table.IdOf(other))) continue;
            if (mounts.For(animal.Race?.Name) is not { } kind) continue;

            float d = Vector3.Distance(at, table.Previous[other].Position);
            var id = table.IdOf(other);
            if (!command.Mount.IsNone && id != command.Mount) continue;
            if (d <= rules.Tuning.MountRange) near.Add((id, kind, d, _horses.TryGetValue(id, out var h), h?.Saddle ?? SaddleKind.None));
        }
        int best = HorseRules.Mount([.. near.Select(n => (n.Distance, n.Horse, n.Saddle))], rules.Tuning.MountRange);
        if (best < 0)
        {
            // Only horses without a saddle here: the player is told what is missing.
            if (near.Count > 0) Tell(world.Tick, command.Character, HorseMoment.NoSaddle, near.MinBy(n => n.Distance).Id);
            return;
        }

        _riding[command.Character] = new Riding(near[best].Id, near[best].Kind);
        rider.ModHold = new CharacterHold(carrier);
        view.Moment(command.Character, CombatMoment.Mounted);
    }

    void Dismount(World world, CharacterId riderId)
    {
        if (!_riding.Remove(riderId, out var riding)) return;
        if (!world.Characters.TryResolveNext(riderId, out int slot) || world.Characters.Cold(slot) is not { } rider) return;

        rider.ModHold = null;
        rider.DrawAnchor = null;
        rider.ModClip = null;
        if (WorldReads.Live(world, riding.Mount, out int mountSlot))
        {
            if (!_horses.ContainsKey(riding.Mount)) world.Characters.Cold(mountSlot)?.RemoveBoneMesh(SaddleKey);
            var mount = world.Characters.Previous[mountSlot];
            var side = MountRules.Right(mount.Yaw) * 12;
            world.Characters.Place(slot, mount.Position + new Vector3(side.X, 0, side.Y), mount.Yaw);
        }
        view.Moment(riderId, CombatMoment.Dismounted);
    }

    /// <summary>
    /// What a horse wears, read from its pack slot. A riding saddle is drawn as the pack it is; barding covers the horse's flanks only, so the saddle on
    /// top of it hangs on the horse's back as a mesh of its own, whether somebody rides it or not.
    /// </summary>
    void Saddled(CharacterCold horse, HorseState h)
    {
        var wears = horses.Config.SaddleOf(horse.Inventory?.Backpack?.Record);
        if (HorseRules.ShedsSaddle(h.Wild, wears))
        {
            horse.Inventory!.Remove(horse.Inventory.Backpack!);
            wears = SaddleKind.None;
        }
        if (wears == h.Saddle) return;

        h.Saddle = wears;
        if (wears == SaddleKind.War && mounts.For(horse.Race?.Name) is { SaddleMesh.Length: > 0 } kind)
            horse.SetBoneMesh(new BoneMesh(SaddleKey, kind.SaddleMesh, kind.Bone, kind.SaddleAt, Quaternion.Identity));
        else horse.RemoveBoneMesh(SaddleKey);
    }

    /// <summary>
    /// Keeps each rider in its saddle: at its mount's place, drawn on the mount's bone, playing the riding clip. A rider whose mount died or went
    /// down, or who left combat mode, gets off; somebody riding a wild horse out stays on until that ends.
    /// </summary>
    void KeepRiders(World world, long tick)
    {
        foreach (var (riderId, riding) in _riding.OrderBy(p => p.Key.Slot).ToList())
        {
            bool riderOk = WorldReads.Live(world, riderId, out int slot)
                && (_controlled.ContainsKey(riderId) || _npcRiders.ContainsKey(riderId) || (_tamings.TryGetValue(riderId, out var taming) && taming.Riding));
            bool mountOk = WorldReads.Live(world, riding.Mount, out int mountSlot)
                && world.Characters.Cold(mountSlot) is { } m && m.Medical is not { Dead: true } && m.ModHold is null;
            if (!riderOk || !mountOk)
            {
                Dismount(world, riderId);
                continue;
            }

            var rider = world.Characters.Cold(slot)!;
            var mount = world.Characters.Previous[mountSlot];
            world.Characters.Place(slot, mount.Position, mount.Yaw);
            rider.ModHold ??= new CharacterHold(carrier);
            rider.DrawAnchor = new DrawAnchor(riding.Mount, riding.Kind.Bone, riding.Kind.Seat, Quaternion.Identity);
            if (riding.Kind.RiderClip.Length > 0) rider.ModClip = new ModClip(riding.Kind.RiderClip, tick + 1);
            if (!_horses.ContainsKey(riding.Mount) && riding.Kind.SaddleMesh.Length > 0) // a horse wears its own (Saddled)
                world.Characters.Cold(mountSlot)!.SetBoneMesh(new BoneMesh(SaddleKey, riding.Kind.SaddleMesh, riding.Kind.Bone, riding.Kind.SaddleAt, Quaternion.Identity));
        }
    }

    /// <summary>
    /// The slot that walks for a controlled character: its mount while it rides.
    /// </summary>
    int Walker(World world, CharacterId rider, int riderSlot, out CharacterId walker)
    {
        walker = rider;
        if (!_riding.TryGetValue(rider, out var riding) || !WorldReads.Live(world, riding.Mount, out int mountSlot)) return riderSlot;

        walker = riding.Mount;
        return mountSlot;
    }

    /// <summary>
    /// Strikes and arrows from the saddle (the intent's presses while riding).
    /// </summary>
    void SaddleActions(World world, CombatIntent intent, FighterState f, int slot)
    {
        if (!_riding.TryGetValue(intent.Character, out var riding) || !WorldReads.Live(world, riding.Mount, out int mountSlot)) return;
        if (world.SystemOf<CombatSystem>() is not { } combat) return;

        long tick = world.Tick;
        var mount = world.Characters.Previous[mountSlot];
        var chest = mount.Position + new Vector3(0, SaddleChest, 0);

        foreach (var side in new[] { StrikeSide.Left, StrikeSide.Right })
        {
            var press = side == StrikeSide.Left ? CombatPress.StrikeLeft : CombatPress.StrikeRight;
            if ((intent.Pressed & press) == 0 || tick < f.NextStrikeAt) continue;

            int target = StrikeTarget(world, slot, mount.Position, mount.Yaw, side);
            if (target < 0 || !f.Spend(rules, rules.MountedStrikeCost(f.Stats), tick)) continue;

            var aim = world.Characters.Previous[target].Position + new Vector3(0, 12, 0) - chest;
            float reach = rules.Tuning.MountedReach + 15;
            int bolt = combat.ModShot(world, new ModBolt(slot, target, chest, Vector3.Normalize(aim), 2500, reach, rules.MountedStrikeDamage(f.Stats)));
            if (bolt >= 0)
            {
                f.NextStrikeAt = tick + rules.MountedStrikeCooldownTicks;
                view.Moment(intent.Character, side == StrikeSide.Left ? CombatMoment.StrikeLeft : CombatMoment.StrikeRight);
            }
        }

        if ((intent.Pressed & CombatPress.Shoot) != 0 && tick >= f.NextShotAt && WorldReads.Live(world, intent.Target, out int shotAt)
            && Vector3.Distance(mount.Position, world.Characters.Previous[shotAt].Position) <= rules.Tuning.BowRange
            && f.Spend(rules, rules.BowCost(f.Stats), tick))
        {
            float speed = rules.Tuning.BowSpeed;
            var point = CombatSystem.GunAim(world, shotAt, chest, speed) ?? world.Characters.Previous[shotAt].Position + new Vector3(0, 12, 0);
            var dir = point - chest;
            if (dir.LengthSquared() > 1e-4f)
            {
                combat.ModShot(world, new ModBolt(slot, shotAt, chest, Vector3.Normalize(dir), speed, rules.Tuning.BowRange, rules.BowDamage(f.Stats))
                {
                    Mesh = bowArrowMesh,
                });
                f.NextShotAt = tick + rules.BowCooldownTicks;
                view.Moment(intent.Character, CombatMoment.Shot);
            }
        }
    }

    int StrikeTarget(World world, int riderSlot, Vector3 at, float yaw, StrikeSide side)
    {
        var table = world.Characters;
        int faction = table.Cold(riderSlot)!.Faction;
        int best = -1;
        float bestScore = float.MaxValue;
        for (int other = 0; other < table.HighWater; other++)
        {
            if (other == riderSlot || table.Cold(other) is not { } cold || cold.Faction == faction || !table.Previous[other].Alive) continue;
            if (cold.Medical is { Dead: true } || _riding.Values.Any(r => r.Mount.Slot == other)) continue;
            if (!MountRules.InStrike(at, yaw, table.Previous[other].Position, side, rules.Tuning.MountedReach, out float score)) continue;
            if (score < bestScore)
            {
                bestScore = score;
                best = other;
            }
        }
        return best;
    }
}
