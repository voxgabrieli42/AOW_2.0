// Riding: a combat-mode character mounts one of its faction's animals with a hotkey, steers it with the stick or WASD, strikes enemies on its
// left or right from the saddle and shoots a bow. The rider is held by the mod (CharacterCold.ModHold) at the mount's place each tick and drawn on
// the mount's bone (DrawAnchor); the mount walks on the player's move orders. Strikes and arrows are the game's bolts fired in the rider's name
// (CombatSystem.ModShot), so armour, hit filters, XP, crime and relations apply as to a crossbow bolt; a saddle strike is a fast, short, unseen
// bolt along the swing. Meitou surfaces: "Carriers", "Bone anchors", "Bone meshes", "Shots" (MeitouClient docs/modding.md).
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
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
/// Mounts and dismounts the character (the mount hotkey).
/// </summary>
public sealed record CombatMountToggle(CharacterId Character) : SimCommand;

/// <inheritdoc cref="CombatModeSetCodec"/>
sealed class CombatMountToggleCodec : Meitou.Simulation.Network.ICommandCodec<CombatMountToggle>
{
    public void Write(BinaryWriter writer, CombatMountToggle command)
    {
        writer.Write(command.Character.Slot);
        writer.Write(command.Character.Generation);
    }

    public CombatMountToggle Read(BinaryReader reader, long tick) => new(new CharacterId(reader.ReadInt32(), reader.ReadInt32())) { Tick = tick };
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

    bool Mounted(CharacterId rider) => _riding.ContainsKey(rider);

    void ToggleMount(World world, CombatMountToggle command)
    {
        if (!_controlled.TryGetValue(command.Character, out var control) || control.Seat != command.Seat) return;
        if (_riding.ContainsKey(command.Character))
        {
            Dismount(world, command.Character);
            return;
        }
        if (!WorldReads.Live(world, command.Character, out int slot)) return;

        var table = world.Characters;
        var rider = table.Cold(slot)!;
        var at = WorldReads.Position(world, slot);
        var taken = _riding.Values.Select(r => r.Mount).ToHashSet();
        (CharacterId Id, MountKind Kind, float Dist) best = (CharacterId.None, null!, float.MaxValue);
        for (int other = 0; other < table.HighWater; other++)
        {
            if (other == slot || table.Cold(other) is not { Animal: not null } animal || !table.Previous[other].Alive) continue;
            if (animal.Faction != rider.Faction || animal.Medical is { Dead: true } || taken.Contains(table.IdOf(other))) continue;
            if (mounts.For(animal.Race?.Name) is not { } kind) continue;

            float d = Vector3.Distance(at, table.Previous[other].Position);
            if (d <= rules.Tuning.MountRange && d < best.Dist) best = (table.IdOf(other), kind, d);
        }
        if (best.Id.IsNone) return;

        _riding[command.Character] = new Riding(best.Id, best.Kind);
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
            world.Characters.Cold(mountSlot)?.RemoveBoneMesh(SaddleKey);
            var mount = world.Characters.Previous[mountSlot];
            var side = MountRules.Right(mount.Yaw) * 12;
            world.Characters.Place(slot, mount.Position + new Vector3(side.X, 0, side.Y), mount.Yaw);
        }
        view.Moment(riderId, CombatMoment.Dismounted);
    }

    /// <summary>
    /// Keeps each rider in its saddle: at its mount's place, drawn on the mount's bone, playing the riding clip. A rider whose mount died or went
    /// down, or who left combat mode, gets off.
    /// </summary>
    void KeepRiders(World world, long tick)
    {
        foreach (var (riderId, riding) in _riding.OrderBy(p => p.Key.Slot).ToList())
        {
            bool riderOk = WorldReads.Live(world, riderId, out int slot) && _controlled.ContainsKey(riderId);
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
            if (riding.Kind.SaddleMesh.Length > 0)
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
