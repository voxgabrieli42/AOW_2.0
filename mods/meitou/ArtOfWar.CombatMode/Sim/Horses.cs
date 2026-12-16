// Horses in the running world: every horse (the race config/horses.json makes) gets its speed, strength and carrying from its age, youth and
// combat experience, plus a breed rolled from its lasting id. Horses never start fights, on their own or under a rider (the engagement filter).
// Twice a second each horse reads the danger around it (enemies it senses, fights nearby, a hit on it or its rider); fear turns danger into panic,
// eased by the rider's Beast Taming, and a panicked horse bolts, or throws its rider. Living through danger is its combat experience, kept in the
// save. Wild horses (Wildlife's) can be tamed: a character right-clicks one, walks up, calms it for a few seconds (shorter with skill) and the
// horse joins the player on a roll of Beast Taming against the horse's fear. Bought horses come through the game's "Buying animals" window.
// Meitou surfaces (MeitouClient docs/modding.md): "Stat modifiers", "Carry capacity", "Skills", "Character save fields", "Character ids",
// "Resolved combat", "Engagements", "Task bars", "Right-click menu rows".
using System.Numerics;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Perception;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// What the host shows for a horse: its panel lines.
/// </summary>
public readonly record struct HorseView(float Age, float Experience, HorseProfile Profile, HorseBreed Breed, float Panic, bool Wild, bool Bolting);

/// <summary>
/// A character starts taming a wild horse (the right-click row "Tame").
/// </summary>
public sealed record HorseTame(CharacterId Character, CharacterId Horse) : SimCommand;

/// <inheritdoc cref="CombatModeSetCodec"/>
sealed class HorseTameCodec : Meitou.Simulation.Network.ICommandCodec<HorseTame>
{
    public void Write(BinaryWriter writer, HorseTame command)
    {
        writer.Write(command.Character.Slot);
        writer.Write(command.Character.Generation);
        writer.Write(command.Horse.Slot);
        writer.Write(command.Horse.Generation);
    }

    public HorseTame Read(BinaryReader reader, long tick) =>
        new(new CharacterId(reader.ReadInt32(), reader.ReadInt32()), new CharacterId(reader.ReadInt32(), reader.ReadInt32())) { Tick = tick };
}

/// <summary>
/// The horse parts the system needs from the mod: the config, the formulas, the Beast Taming skill and the population data (for joining).
/// </summary>
public sealed record HorseSetup(HorseConfig Config, HorseRules Rules, ModSkill? Taming, PopulationData? Population);

partial class CombatModeSystem
{
    const string HorseKey = "artofwar.combatmode.horse";
    const string ExperienceKey = "aow horse battles";
    const int HorseTicks = 15, HorsePhase = 7;
    const ulong ThrowSalt = 0x7468726f77UL, TameSalt = 0x74616d65UL, BoltSalt = 0x626f6c74UL;

    sealed class HorseState(HorseBreed breed, float experience)
    {
        public HorseBreed Breed = breed;
        public float Experience = experience;
        public float SavedExperience = experience;
        public float Panic;
        public long BoltUntil = -1;
        public long LastHitTick = long.MinValue / 2;
        public bool Wild;
        public HorseProfile Profile;
        public (float Athletics, float Strength, float Carry) Applied = (float.NaN, float.NaN, float.NaN);
    }

    sealed class Taming(CharacterId horse, int seat)
    {
        public CharacterId Horse = horse;
        public int Seat = seat;
        public long Start = -1, End = -1;
    }

    readonly Dictionary<CharacterId, HorseState> _horses = [];
    readonly Dictionary<CharacterId, Taming> _tamings = [];
    volatile HashSet<CharacterId> _horseIds = [];

    HorseRules HorseFormulas => horses.Rules;

    /// <summary>
    /// Whether a character is a horse this system knows (engagement filter; any thread).
    /// </summary>
    bool IsHorse(CharacterId id) => _horseIds.Contains(id);

    void ResetHorses()
    {
        _horses.Clear();
        _tamings.Clear();
        _horseIds = [];
    }

    void HashHorses(ref Meitou.Simulation.StateHasher hasher)
    {
        foreach (var (id, h) in _horses.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            hasher.Add(id);
            hasher.Add(h.Experience);
            hasher.Add(h.Panic);
            hasher.Add(h.BoltUntil);
        }
        foreach (var (id, t) in _tamings.OrderBy(p => p.Key.Slot))
        {
            hasher.Add(id);
            hasher.Add(t.Horse);
            hasher.Add(t.End);
        }
    }

    bool Bolting(CharacterId horse, long tick) => _horses.TryGetValue(horse, out var h) && tick < h.BoltUntil;

    float TamingLevel(CharacterCold? cold) =>
        horses.Taming is { } skill && cold?.Stats is { } stats ? skill.Level(stats) : 0;

    void TrainTaming(CharacterCold? cold, float amount)
    {
        if (horses.Taming is { } skill && cold?.Stats is { } stats && amount > 0) skill.Gain(stats, amount);
    }

    CharacterId RiderOf(CharacterId horse)
    {
        foreach (var (rider, riding) in _riding)
        {
            if (riding.Mount == horse) return rider;
        }
        return CharacterId.None;
    }

    #region Horses

    /// <summary>
    /// Twice a second: finds the horses, works out each one's profile and gives it to the game, reads danger, and bolts or throws on panic.
    /// </summary>
    void HorseStep(World world, long tick)
    {
        var table = world.Characters;
        var seen = new HashSet<CharacterId>();
        int wildFaction = horses.Population?.WildlifeFaction ?? -1;
        var t = HorseFormulas.Tuning;
        float seconds = HorseTicks / (float)CombatRules.TicksPerSecond;

        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { Animal: not null } cold || !table.Previous[slot].Alive || cold.Medical is { Dead: true }) continue;
            if (!horses.Config.IsHorseRace(cold.Race?.Name)) continue;

            var id = table.IdOf(slot);
            seen.Add(id);
            if (!_horses.TryGetValue(id, out var h))
            {
                var seed = world.LastingIds.GetOrGive(id).Value;
                h = new HorseState(HorseFormulas.Breed(seed), world.SaveFields.Float(id, CharacterSaveRecord.Stats, ExperienceKey) ?? 0);
                _horses[id] = h;
            }
            h.Wild = cold.Faction == wildFaction;

            var riderId = RiderOf(id);
            CharacterCold? rider = WorldReads.Live(world, riderId, out int riderSlot) ? table.Cold(riderSlot) : null;
            var tamer = TamerOf(world, id);
            float calm = HorseFormulas.Calm(MathF.Max(TamingLevel(rider), TamingLevel(tamer)));

            var (danger, from) = DangerAround(world, slot, riderSlot: rider is null ? -1 : riderSlot, h, tick);
            h.Profile = HorseFormulas.Profile(cold.Age, h.Experience, h.Breed);
            h.Panic = HorseFormulas.Panic(h.Panic, danger, h.Profile.Fear, calm);
            if (danger > 0)
            {
                h.Experience += t.ExperiencePerDangerSecond * seconds * danger;
                TrainTaming(rider, t.RidingGainPerDangerSecond * seconds * danger);
            }

            if (HorseFormulas.Panicked(h.Panic) && tick >= h.BoltUntil && !CharacterFacts.Down(cold))
            {
                if (rider is not null && HorseRules.Roll(tick, slot, ThrowSalt) < HorseFormulas.ThrowChance(h.Panic, TamingLevel(rider)))
                    Throw(world, riderId, tick);
                Bolt(world, id, slot, h, from, tick);
            }

            ApplyProfile(cold, h);
            if (MathF.Abs(h.Experience - h.SavedExperience) >= 0.05f)
            {
                world.SaveFields.SetFloat(id, CharacterSaveRecord.Stats, ExperienceKey, h.Experience);
                h.SavedExperience = h.Experience;
            }
        }

        foreach (var gone in _horses.Keys.Where(k => !seen.Contains(k)).ToList()) _horses.Remove(gone);
        _horseIds = seen;
    }

    /// <summary>
    /// The danger a horse feels and where it comes from (the middle of the enemies and fights it sees; null when nothing).
    /// </summary>
    (float Danger, Vector3? From) DangerAround(World world, int slot, int riderSlot, HorseState h, long tick)
    {
        var table = world.Characters;
        var t = HorseFormulas.Tuning;
        var at = table.Previous[slot].Position;
        float range2 = t.FearRange * t.FearRange;
        var sum = Vector3.Zero;
        int sources = 0;

        var enemies = new HashSet<int>();
        foreach (int looker in (int[])[slot, riderSlot])
        {
            if (looker < 0 || CharacterFacts.Senses(world, looker) is not { } senses) continue;
            foreach (var e in senses.Entries)
            {
                if (!e.Now || !e.Tags.HasFlag(SenseTag.Enemy) || e.Tags.HasFlag(SenseTag.Ko) || e.Tags.HasFlag(SenseTag.Imprisoned)) continue;
                if (e.Target < 0 || e.Target >= table.HighWater || !table.Previous[e.Target].Alive) continue;
                if (table.Cold(e.Target) is not { InCombat: true }) continue; // a stranger walking up is no danger
                if (Vector3.DistanceSquared(at, table.Previous[e.Target].Position) <= range2 && enemies.Add(e.Target))
                {
                    sum += table.Previous[e.Target].Position;
                    sources++;
                }
            }
        }

        int fighters = 0;
        for (int other = 0; other < table.HighWater; other++)
        {
            if (other == slot || other == riderSlot || enemies.Contains(other)) continue;
            if (table.Cold(other) is not { InCombat: true } || !table.Previous[other].Alive) continue;
            if (Vector3.DistanceSquared(at, table.Previous[other].Position) > range2) continue;
            fighters++;
            sum += table.Previous[other].Position;
            sources++;
        }

        bool hit = tick - h.LastHitTick <= CombatRules.Ticks(t.HitMemorySeconds);
        float danger = HorseFormulas.Danger(enemies.Count, fighters, hit);
        return (danger, sources > 0 ? sum / sources : null);
    }

    /// <summary>
    /// The horse runs from the danger for a few seconds; a rider on it cannot steer until it calms.
    /// </summary>
    void Bolt(World world, CharacterId id, int slot, HorseState h, Vector3? from, long tick)
    {
        var t = HorseFormulas.Tuning;
        var at = world.Characters.Previous[slot].Position;
        var away = from is { } f ? at - f : Vector3.Zero;
        away.Y = 0;
        if (away.LengthSquared() < 1e-3f)
        {
            float angle = HorseRules.Roll(tick, slot, BoltSalt) * MathF.Tau;
            away = new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle));
        }
        world.GiveOrder(id, TaskType.MoveCusOrdered, point: at + Vector3.Normalize(away) * t.BoltDistance);
        h.BoltUntil = tick + CombatRules.Ticks(t.BoltSeconds);
        h.Panic *= 0.5f;
        view.Moment(id, CombatMoment.Bolted);
    }

    /// <summary>
    /// The rider is thrown: off the horse, out of breath and off balance.
    /// </summary>
    void Throw(World world, CharacterId riderId, long tick)
    {
        Dismount(world, riderId);
        if (!WorldReads.Live(world, riderId, out int slot)) return;

        var f = Ensure(world, riderId, slot);
        f.Poise = 0;
        f.PoiseRestAt = tick + CombatRules.Ticks(HorseFormulas.Tuning.ThrownSeconds);
        f.ExhaustedUntil = Math.Max(f.ExhaustedUntil, tick + CombatRules.Ticks(HorseFormulas.Tuning.ThrownSeconds));
        view.Moment(riderId, CombatMoment.Thrown);
    }

    /// <summary>
    /// Gives the game the horse's profile: athletics (its running speed), strength and carrying, under the mod's key.
    /// </summary>
    void ApplyProfile(CharacterCold cold, HorseState h)
    {
        if (cold.Stats is not { } stats) return;

        var (athletics, strength, carry) = HorseFormulas.StatChanges(h.Profile);
        var applied = h.Applied;
        if (MathF.Abs(applied.Athletics - athletics) < 0.25f && MathF.Abs(applied.Strength - strength) < 0.25f && MathF.Abs(applied.Carry - carry) < 0.005f)
            return;

        stats.Modifiers.Set(HorseKey, StatsEnumerated.Athletics, athletics);
        stats.Modifiers.Set(HorseKey, StatsEnumerated.Strength, strength);
        stats.CarryModifiers.Set(HorseKey, CarryTerm.Scale, carry);
        h.Applied = (athletics, strength, carry);
    }

    #endregion

    #region Taming

    void StartTaming(World world, HorseTame command)
    {
        if (!CombatCommandRules.Owns(world, command, command.Character)) return;
        if (!WorldReads.Live(world, command.Character, out int slot) || world.Characters.Cold(slot) is not { Animal: null } tamer) return;
        if (!_horses.TryGetValue(command.Horse, out var h) || !h.Wild || !WorldReads.Live(world, command.Horse, out _)) return;
        if (_tamings.Values.Any(other => other.Horse == command.Horse)) return;

        _tamings[command.Character] = new Taming(command.Horse, command.Seat);
        tamer.ModTaskBar = null;
    }

    CharacterCold? TamerOf(World world, CharacterId horse)
    {
        foreach (var (tamerId, taming) in _tamings)
        {
            if (taming.Horse == horse && taming.Start >= 0 && WorldReads.Live(world, tamerId, out int slot)) return world.Characters.Cold(slot);
        }
        return null;
    }

    /// <summary>
    /// Walks each tamer to its horse, holds the horse still while the bar fills, and rolls at the end: the horse joins the tamer's player, or bolts.
    /// </summary>
    void KeepTamings(World world, long tick)
    {
        if (_tamings.Count == 0) return;

        var table = world.Characters;
        var t = HorseFormulas.Tuning;
        foreach (var (tamerId, taming) in _tamings.OrderBy(p => p.Key.Slot).ToList())
        {
            bool tamerOk = WorldReads.Live(world, tamerId, out int slot) && table.Cold(slot) is { } c && !c.InCombat && !CharacterFacts.Down(c);
            bool horseOk = WorldReads.Live(world, taming.Horse, out int horseSlot) && _horses.TryGetValue(taming.Horse, out var h) && h.Wild
                && !Bolting(taming.Horse, tick);
            if (!tamerOk || !horseOk)
            {
                EndTaming(world, tamerId, null);
                continue;
            }

            var tamer = table.Cold(slot)!;
            var horse = _horses[taming.Horse];
            var at = table.Previous[slot].Position;
            var horseAt = table.Previous[horseSlot].Position;
            float d = Vector3.Distance(at, horseAt);

            if (taming.Start < 0)
            {
                if (d > t.TameReach)
                {
                    if (tick % HorseTicks == 0) world.GiveOrder(tamerId, TaskType.MoveCusOrdered, point: horseAt + Vector3.Normalize(at - horseAt) * (t.TameReach * 0.6f));
                    continue;
                }
                taming.Start = tick;
                taming.End = tick + CombatRules.Ticks(HorseFormulas.TameSeconds(TamingLevel(tamer)));
                world.GiveOrder(taming.Horse, TaskType.MoveCusOrdered, point: horseAt);
            }
            else if (d > t.TameReach * 3)
            {
                EndTaming(world, tamerId, null);
                continue;
            }

            float progress = (tick - taming.Start) / (float)Math.Max(1, taming.End - taming.Start);
            tamer.ModTaskBar = new Meitou.Simulation.TaskBar("Taming", Math.Clamp(progress, 0, 1));
            if (tick < taming.End) continue;

            float chance = HorseFormulas.TameChance(TamingLevel(tamer), horse.Profile.Fear);
            bool tamed = HorseRules.Roll(tick, horseSlot, TameSalt) < chance;
            EndTaming(world, tamerId, tamed);
            if (tamed)
            {
                var seat = world.Players.Seat(taming.Seat) ?? world.Player.Seat;
                if (horses.Population is { } population && DialogueSystem.JoinPlayer(world, population, horseSlot, seat, tamer))
                {
                    horse.Wild = false;
                    horse.Panic = 0;
                    TrainTaming(tamer, t.TameGain);
                    view.Moment(taming.Horse, CombatMoment.Tamed);
                }
            }
            else
            {
                TrainTaming(tamer, t.TameFailGain);
                Bolt(world, taming.Horse, horseSlot, horse, at, tick);
                view.Moment(tamerId, CombatMoment.TameFailed);
            }
        }
    }

    void EndTaming(World world, CharacterId tamerId, bool? tamed)
    {
        _tamings.Remove(tamerId);
        if (world.Characters.TryResolveNext(tamerId, out int slot) && world.Characters.Cold(slot) is { } tamer && tamer.ModTaskBar is { Text: "Taming" })
            tamer.ModTaskBar = null;
    }

    #endregion

    #region Hits

    /// <summary>
    /// A hit on a horse or its rider frightens the horse and counts toward its experience.
    /// </summary>
    public void HitResolved(World world, in CombatHit hit)
    {
        var horseId = _horses.ContainsKey(hit.Victim) ? hit.Victim : _riding.TryGetValue(hit.Victim, out var riding) ? riding.Mount : CharacterId.None;
        if (horseId.IsNone || !_horses.TryGetValue(horseId, out var h)) return;

        h.LastHitTick = hit.Tick;
        h.Experience += HorseFormulas.Tuning.ExperiencePerHit;
    }

    #endregion

    void PublishHorses(World world, long tick)
    {
        var table = world.Characters;
        var shown = new Dictionary<CharacterId, HorseView>(_horses.Count);
        foreach (var (id, h) in _horses)
        {
            float age = table.TryResolveNext(id, out int slot) && table.Cold(slot) is { } cold ? cold.Age : 1;
            shown[id] = new HorseView(age, h.Experience, h.Profile, h.Breed, h.Panic, h.Wild, tick < h.BoltUntil);
        }
        view.PublishHorses(shown);
    }
}
