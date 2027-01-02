// Horses in the running world: every horse (the race config/horses.json makes) gets its speed, strength and carrying from its age, youth and
// combat experience, plus a breed rolled from its lasting id. Horses never start fights, on their own or under a rider (the engagement filter).
// Twice a second each horse reads the danger around it (enemies it senses, fights nearby, a hit on it or its rider); fear turns danger into panic,
// eased by the rider's Horse Whisperer skill, and a panicked horse bolts, or throws its rider. Living through danger is its combat experience,
// kept in the save. Wild horses (Wildlife's) are wary of the players' people and bolt from whoever they notice; a player's character tames one
// by sneaking up to it and riding it out (Sim/Whisperer.cs). A horse trainer who is no player's (Sim/Trainers.cs) walks up to one, calms it for
// a few seconds (shorter with skill) and it joins their faction on a roll of Horse Whisperer against the horse's fear. Bought horses come
// through the game's "Buying animals" window.
// Meitou surfaces (MeitouClient docs/modding.md): "Stat modifiers", "Carry capacity", "Skills", "Character save fields", "Character ids",
// "Resolved combat", "Engagements", "Task bars", "Right-click menu rows".
using System.Numerics;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Perception;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// A character sets out to tame a wild horse (the right-click row "Tame"); sent again while it is at one, it leaves that horse be.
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
/// The horse parts the system needs from the mod: the config, the formulas, the Horse Whisperer skill and the population data (for joining).
/// </summary>
public sealed record HorseSetup(HorseConfig Config, HorseRules Rules, ModSkill? Taming, PopulationData? Population, IReadOnlyList<HorseYard> Yards);

partial class CombatModeSystem
{
    const string HorseKey = "artofwar.combatmode.horse";
    const string ExperienceKey = "aow horse battles";
    const int HorseTicks = 15, HorsePhase = 7;
    const ulong ThrowSalt = 0x7468726f77UL, TameSalt = 0x74616d65UL, BoltSalt = 0x626f6c74UL;

    sealed class HorseState(ulong seed, HorseBreed breed, float size, float experience)
    {
        /// <summary>Its lasting id, which its breed, its size and its beauty are rolled from.</summary>
        public readonly ulong Seed = seed;
        public HorseBreed Breed = breed;
        public readonly float Size = size;

        /// <summary>How beautiful it is at its age (0 to 100), and what it is worth in cats.</summary>
        public float Beauty;
        public long Worth;
        public float Experience = experience;
        public float SavedExperience = experience;
        public float Panic;

        /// <summary>The danger it felt at its last look about (0 none).</summary>
        public float Danger;

        /// <summary>What a wild horse has noticed of the players' people near it: 0 nothing, 1 it bolts.</summary>
        public float Noticed;
        public long BoltUntil = -1;

        /// <summary>Its flight has it at full speed (<see cref="HorseRules.ForcedPace"/>).</summary>
        public bool Galloping;
        public long LastHitTick = long.MinValue / 2;
        public bool Wild;

        /// <summary>What it wears on its back: with nothing there nobody rides it.</summary>
        public SaddleKind Saddle;
        public HorseProfile Profile;
        public (float Athletics, float Strength, float Carry) Applied = (float.NaN, float.NaN, float.NaN);
    }

    sealed class Taming(CharacterId horse, int seat)
    {
        public CharacterId Horse = horse;

        /// <summary>The player's seat the horse joins; -1 for a trainer who is no player's, whose faction it joins.</summary>
        public int Seat = seat;
        public long Start = -1, End = -1;

        /// <summary>The tick such a trainer set out for the horse (-1: a player's character, who goes after it as long as told).</summary>
        public long Asked = -1;

        /// <summary>A player's character: it creeps up on the horse and rides it out (Sim/Whisperer.cs).</summary>
        public bool Player;

        /// <summary>It is on the horse's back.</summary>
        public bool Riding;

        /// <summary>Which try of riding it out this is (1 the first).</summary>
        public int Try;

        /// <summary>The mod put the character in sneak mode for this, and takes it out again.</summary>
        public bool SetSneak;

        /// <summary>The bucks so far, and the tick of the next.</summary>
        public long Bucks, NextBuck;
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
        _censusBiomes = null;
        ResetTrainers();
        ResetWhisperer();
        ResetDealers();
        _drawing.Clear();
    }

    void HashHorses(ref Meitou.Simulation.StateHasher hasher)
    {
        foreach (var (id, h) in _horses.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            hasher.Add(id);
            hasher.Add(h.Experience);
            hasher.Add(h.Panic);
            hasher.Add(h.Noticed);
            hasher.Add(h.BoltUntil);
        }
        foreach (var (id, t) in _tamings.OrderBy(p => p.Key.Slot))
        {
            hasher.Add(id);
            hasher.Add(t.Horse);
            hasher.Add(t.End);
            hasher.Add(t.Riding);
            hasher.Add(t.Try);
        }
        HashTrainers(ref hasher);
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
    /// Twice a second: finds the horses, works out each one's profile and gives it to the game, reads danger, and bolts or throws on panic;
    /// a wild horse looks at the players' people near it, and bolts from whoever it notices.
    /// </summary>
    void HorseStep(World world, long tick)
    {
        var table = world.Characters;
        var seen = new HashSet<CharacterId>();
        var startled = new List<(CharacterId Id, int Slot, Vector3? From, CharacterId Most)>();
        LookForPeople(world);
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
                h = new HorseState(seed, HorseFormulas.Breed(seed), HorseFormulas.Size(seed), world.SaveFields.Float(id, CharacterSaveRecord.Stats, ExperienceKey) ?? 0);
                _horses[id] = h;
            }
            h.Wild = cold.Faction == wildFaction;
            if (h.Galloping && tick >= h.BoltUntil) SetPace(cold, h, bolting: false);

            var riderId = RiderOf(id);
            CharacterCold? rider = WorldReads.Live(world, riderId, out int riderSlot) ? table.Cold(riderSlot) : null;
            var tamer = TamerOf(world, id);
            float calm = HorseFormulas.Calm(MathF.Max(TamingLevel(rider), TamingLevel(tamer)));

            var (danger, from) = DangerAround(world, slot, riderSlot: rider is null ? -1 : riderSlot, h, tick);
            h.Profile = HorseFormulas.Profile(cold.Age, h.Experience, h.Breed, h.Size);
            h.Beauty = HorseFormulas.Beauty(h.Seed, cold.Age);
            h.Worth = HorseFormulas.Worth(h.Profile, h.Size, h.Beauty, cold.Age);
            h.Danger = danger;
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

            // A wild horse is wary of the players' people; one that a trainer has in hand, or that runs already, looks at nobody.
            if (h.Wild && tick >= h.BoltUntil && !CharacterFacts.Down(cold) && !CalmedByTrainer(id))
            {
                var (rate, where, whom) = NoticeAround(world, slot, h, riderId);
                h.Noticed = HorseFormulas.Noticing(h.Noticed, seconds, rate);
                if (HorseFormulas.Noticed(h.Noticed)) startled.Add((id, slot, where, whom));
            }
            else h.Noticed = 0;

            ApplyProfile(cold, h);
            Saddled(cold, h);
            if (MathF.Abs(h.Experience - h.SavedExperience) >= 0.05f)
            {
                world.SaveFields.SetFloat(id, CharacterSaveRecord.Stats, ExperienceKey, h.Experience);
                h.SavedExperience = h.Experience;
            }
        }

        foreach (var gone in _horses.Keys.Where(k => !seen.Contains(k)).ToList()) _horses.Remove(gone);
        _horseIds = seen;

        var bolted = new List<(CharacterId, Vector3)>(startled.Count);
        foreach (var (id, slot, from, most) in startled)
        {
            bolted.Add((id, table.Previous[slot].Position));
            Startle(world, id, slot, _horses[id], from, most, tick);
        }
        Alarm(world, bolted, tick);
        LookForDealers(world);
        _boardDue = true;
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
    /// The horse gallops from the danger for a few seconds, by a way that is clear; a rider on it cannot steer until it calms.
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
        var (heading, share) = HorseRules.Flight(MathF.Atan2(away.X, away.Z), way => Clear(world.Walkability, at, way, t.BoltDistance));
        world.GiveOrder(id, TaskType.MoveCusOrdered, point: Along(world.Walkability, at, heading, t.BoltDistance * share));
        h.BoltUntil = tick + CombatRules.Ticks(t.BoltSeconds);
        if (world.Characters.Cold(slot) is { } cold) SetPace(cold, h, bolting: true);
        h.Panic *= 0.5f;
        view.Moment(id, CombatMoment.Bolted);
    }

    /// <summary>
    /// How much of a straight run of <paramref name="distance"/> from <paramref name="at"/> is clear, by quarters (cliffs, walls and fences end it).
    /// </summary>
    static float Clear(IWalkability walk, Vector3 at, float heading, float distance)
    {
        for (int quarters = 4; quarters > 0; quarters--)
        {
            if (walk.LineOfSight(at, Along(walk, at, heading, distance * quarters / 4))) return quarters / 4f;
        }
        return 0;
    }

    static Vector3 Along(IWalkability walk, Vector3 at, float heading, float distance)
    {
        float x = at.X + MathF.Sin(heading) * distance, z = at.Z + MathF.Cos(heading) * distance;
        return new Vector3(x, walk.GroundHeight(x, z, at.Y), z);
    }

    static void SetPace(CharacterCold cold, HorseState h, bool bolting)
    {
        cold.ModeOverride = HorseRules.ForcedPace(bolting, cold.ModeOverride, h.Galloping);
        h.Galloping = bolting;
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

        var (athletics, strength, carry) = HorseFormulas.StatChanges(h.Profile, stats.Stored(StatsEnumerated.Athletics), stats.Stored(StatsEnumerated.Strength));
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

    CharacterCold? TamerOf(World world, CharacterId horse)
    {
        foreach (var (tamerId, taming) in _tamings)
        {
            if (taming.Horse == horse && taming.Start >= 0 && WorldReads.Live(world, tamerId, out int slot)) return world.Characters.Cold(slot);
        }
        return null;
    }

    /// <summary>
    /// Each tick of every taming. A player's character creeps up and rides the horse out (Sim/Whisperer.cs). A trainer who is no player's walks
    /// up, holds the horse still while the bar fills, and rolls at the end: the horse joins the trainer's faction, or bolts.
    /// </summary>
    void KeepTamings(World world, long tick)
    {
        if (_tamings.Count == 0) return;

        var table = world.Characters;
        var t = HorseFormulas.Tuning;
        foreach (var (tamerId, taming) in _tamings.OrderBy(p => p.Key.Slot).ToList())
        {
            bool tamerOk = WorldReads.Live(world, tamerId, out int slot) && table.Cold(slot) is { } c && !c.InCombat && !CharacterFacts.Down(c);
            bool there = WorldReads.Live(world, taming.Horse, out int horseSlot) && _horses.TryGetValue(taming.Horse, out var h) && h.Wild;
            bool bolting = Bolting(taming.Horse, tick);
            bool horseOk = there && (taming.Player ? HorseRules.KeepsAtIt(taming.Riding, bolting) : !bolting);
            if (taming.Asked >= 0 && taming.Start < 0 && tick - taming.Asked > ChaseTicks)
            {
                horseOk = false; // it never let them near: they let it be for a while
                _gaveUp[tamerId] = (taming.Horse, tick + HorseFormulas.GiveUpTicks);
            }
            if (!tamerOk || !horseOk)
            {
                if (taming.Player)
                {
                    // Whoever is at a horse is told how it ended; off its back, if they were on it.
                    Tell(tick, tamerId, !there ? HorseMoment.Gone : !horseOk ? HorseMoment.Thrown : HorseMoment.BrokenOff, taming.Horse);
                    if (taming.Riding && !horseOk) Throw(world, tamerId, tick);
                    else if (taming.Riding) Dismount(world, tamerId);
                }
                EndTaming(world, tamerId, null);
                continue;
            }

            if (taming.Player)
            {
                KeepPlayerTaming(world, tick, tamerId, taming, slot, horseSlot);
                continue;
            }

            var tamer = table.Cold(slot)!;
            var horse = _horses[taming.Horse];
            var at = table.Previous[slot].Position;
            var horseAt = table.Previous[horseSlot].Position;
            var flat = new Vector3(at.X - horseAt.X, 0, at.Z - horseAt.Z);
            float d = flat.Length();

            if (taming.Start < 0)
            {
                if (!HorseFormulas.Reached(d, at.Y - horseAt.Y))
                {
                    // To the horse's own ground, a little to this side of it: the game finds the way there, round a wall or down a slope.
                    if (tick % HorseTicks == 0)
                        world.GiveOrder(tamerId, TaskType.MoveCusOrdered, point: horseAt + (d > 1e-3f ? flat / d : Vector3.UnitX) * (t.TameReach * 0.6f));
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
            tamer.ModTaskBar = new Meitou.Simulation.TaskBar(TameBar, Math.Clamp(progress, 0, 1));
            if (tick < taming.End) continue;

            float chance = HorseFormulas.TameChance(TamingLevel(tamer), horse.Profile.Fear);
            bool tamed = HorseRules.Roll(tick, horseSlot, TameSalt) < chance;
            EndTaming(world, tamerId, tamed);
            if (tamed)
            {
                // The horse is the trainer's faction's from now on (Sim/Trainers.cs).
                if (JoinFaction(world, taming.Horse, horseSlot, tamerId, tamer))
                {
                    horse.Wild = false;
                    horse.Panic = 0;
                    TrainTaming(tamer, t.TameGain);
                    view.Moment(taming.Horse, CombatMoment.Tamed);
                    TeachWatchers(world, horseAt, tamerId);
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
        if (!_tamings.Remove(tamerId, out var ended)) return;

        if (ended.Seat < 0 && !ended.Player) _trainerRest[tamerId] = world.Tick + HorseFormulas.RestTicks;
        _boardDue = true;
        if (!world.Characters.TryResolveNext(tamerId, out int slot) || world.Characters.Cold(slot) is not { } tamer) return;

        if (IsTamingBar(tamer.ModTaskBar?.Text)) tamer.ModTaskBar = null;
        if (ended.SetSneak) tamer.Orders &= ~Meitou.Simulation.Player.CharacterOrders.Sneak;
        if (ended.Riding && world.Characters.TryResolveNext(ended.Horse, out int horseSlot) && world.Characters.Cold(horseSlot) is { } horse) horse.ModClip = null;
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

    #region Census

    /// <summary>
    /// The environment variable that names the file the horse census is written to (Sim/HorseCensus.cs); unset, none is written.
    /// </summary>
    public const string CensusVariable = "AOW_HORSE_CENSUS";

    /// <summary>
    /// The census is written every ten seconds of the world.
    /// </summary>
    const int CensusTicks = 10 * CombatRules.TicksPerSecond, CensusPhase = 11;

    readonly string? _censusFile = Environment.GetEnvironmentVariable(CensusVariable) is { Length: > 0 } file ? file : null;
    bool _censusFailed;

    /// <summary>
    /// The census's rows of the map's biomes: the game's data does not change while a world runs.
    /// </summary>
    IReadOnlyList<CensusBiome>? _censusBiomes;

    /// <summary>
    /// Writes the census whole or not at all: a reader never finds half of it.
    /// </summary>
    void CensusStep(World world, long tick)
    {
        if (_censusFile is null || tick % CensusTicks != CensusPhase) return;

        try
        {
            string tmp = _censusFile + ".tmp";
            File.WriteAllText(tmp, TakeCensus(world, tick).Json());
            File.Move(tmp, _censusFile, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_censusFailed) log($"horses: the census could not be written ({e.Message})");
            _censusFailed = true;
        }
    }

    /// <summary>
    /// The census of this moment: the zones in the world, how horses do in every biome of the map, every squad with horses (loaded or not) and
    /// every horse of the loaded world.
    /// </summary>
    HorseCensus TakeCensus(World world, long tick)
    {
        var data = world.SystemOf<PopulationSystem>()?.Data ?? horses.Population;
        var map = data?.Biomes;
        var config = horses.Config;

        static string ZoneAt(float x, float z)
        {
            var zone = WorldLayout.ZoneOf(x, z);
            return HorseCensus.ZoneName(zone.X, zone.Y);
        }
        string BiomeAt(float x, float z)
        {
            var zone = WorldLayout.ZoneOf(x, z);
            int group = map?.GroupOf(zone.X, zone.Y) ?? -1;
            return group >= 0 && group < map!.Groups.Count ? map.Groups[group].Name : "";
        }
        string FactionName(int faction) => data is not null && faction >= 0 && faction < data.Factions.Count ? data.ShownFactionName(faction) : "";
        static List<string> Names(IReadOnlyCollection<ZoneCoordinate>? zones) =>
            zones is null ? [] : [.. zones.OrderBy(z => z.X).ThenBy(z => z.Y).Select(z => HorseCensus.ZoneName(z.X, z.Y))];
        static float R(float v) => HorseCensus.Round(v);

        _censusBiomes ??= data is null || map is null ? [] : BiomeRows(data, map);

        var table = world.Characters;
        var squads = new List<CensusSquad>();

        // The squads in the world: a wild squad a sector made is a squad of no platoon while it is loaded.
        foreach (var squad in world.Squads.All.OrderBy(s => s.Id))
        {
            if (squad.Dead) continue;

            var living = squad.Members.Where(table.IsAlive).ToList();
            if (living.Count == 0) continue;

            // A squad the config knows for its horses; else any squad of somebody's that has horses with it: an army's war horses, or another's.
            string? kind = SquadKindOf(squad.TemplateId);
            if (kind is null && squad.Faction != (data?.WildlifeFaction ?? -1) && living.Any(m => _horses.ContainsKey(m)))
                kind = data?.Db.Find(squad.TemplateId)?.GetBool("roaming military") == true ? "army" : "other";
            if (kind is null) continue;

            var at = table.TryResolveNext(living.Contains(squad.Leader) ? squad.Leader : living[0], out int first) ? table.Previous[first].Position : squad.Position;
            squads.Add(new CensusSquad(kind, squad.TemplateId, ZoneAt(at.X, at.Z), BiomeAt(at.X, at.Z), FactionName(squad.Faction), living.Count, Loaded: true));
        }

        // The stand-ins of the squads that are not: what the world keeps of them while nobody is near.
        foreach (var p in world.Platoons.All.OrderBy(p => p.Id))
        {
            if (p.State == PlatoonState.Loaded || SquadKindOf(p.TemplateId) is not { } kind) continue;

            squads.Add(new CensusSquad(kind, p.TemplateId, ZoneAt(p.Position.X, p.Position.Y), BiomeAt(p.Position.X, p.Position.Y), FactionName(p.Faction), p.Size, Loaded: false));
        }

        string? SquadKindOf(string? template) =>
            template is { Length: > 0 } ? config.SquadKind(template, data?.Db.Find(template)?.BaseName) : null;

        static string IdName(CharacterId id) => FormattableString.Invariant($"c:{id.Slot}.{id.Generation}");

        var rows = new List<CensusHorse>();
        int wildFaction = data?.WildlifeFaction ?? -1;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { Animal: not null } cold || !config.IsHorseRace(cold.Race?.Name)) continue;

            var id = table.IdOf(slot);
            var at = table.Previous[slot].Position;
            _horses.TryGetValue(id, out var h);
            var profile = h?.Profile ?? HorseFormulas.Profile(cold.Age, 0, HorseBreed.Average);
            rows.Add(new CensusHorse(FormattableString.Invariant($"c:{id.Slot}.{id.Generation}"), cold.Name ?? "", ZoneAt(at.X, at.Z), BiomeAt(at.X, at.Z), FactionName(cold.Faction),
                cold.Faction == wildFaction, world.Squads.Find(cold.SquadId)?.TemplateId ?? "", R(cold.Age), HorseRules.AgeWord(cold.Age), R(profile.Speed), R(profile.Strength),
                R(profile.Fear), R(profile.Seasoned), R(h?.Experience ?? 0), R(h?.Panic ?? 0), R(cold.Stats?.Athletics ?? 0), R(cold.Stats?.Strength ?? 0), R(cold.Stats?.Toughness ?? 0),
                table.Previous[slot].Alive && cold.Medical is not { Dead: true }, KeeperOf(world, id) is { IsNone: false } keeper ? IdName(keeper) : "",
                RiderOf(id) is { IsNone: false } rider ? IdName(rider) : ""));
        }

        // Everybody about who has the trade.
        var trainers = new List<CensusTrainer>();
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { Animal: null } cold || !table.Previous[slot].Alive || cold.Medical is { Dead: true }) continue;

            float level = TamingLevel(cold);
            if (horses.Taming is null || !HorseFormulas.IsTrainer(level)) continue;

            var id = table.IdOf(slot);
            var at = table.Previous[slot].Position;
            trainers.Add(new CensusTrainer(IdName(id), cold.Name ?? "", ZoneAt(at.X, at.Z), BiomeAt(at.X, at.Z), FactionName(cold.Faction), R(level), cold.IsPlayer,
                _tamings.TryGetValue(id, out var taming) ? IdName(taming.Horse) : ""));
        }

        return new HorseCensus(tick, world.GameHours, Names(world.LoadedZones), Names(world.RequestedZones), _censusBiomes, squads, rows, trainers, BrokenIn, NpcMounted);
    }

    /// <summary>
    /// How horses do in every biome group of the map: what the mod makes of its climate, the herd's weight as the game's merged data has it, and
    /// how many of the map's zones are the biome's.
    /// </summary>
    List<CensusBiome> BiomeRows(PopulationData data, BiomeMap map)
    {
        var zones = new List<string>[map.Groups.Count];
        for (int g = 0; g < zones.Length; g++) zones[g] = [];
        for (int x = 0; x < WorldLayout.ZoneCount; x++)
        {
            for (int y = 0; y < WorldLayout.ZoneCount; y++)
            {
                int group = map.GroupOf(x, y);
                if (group >= 0 && group < zones.Length) zones[group].Add(HorseCensus.ZoneName(x, y));
            }
        }

        var herd = horses.Config.Herd;
        var rows = new List<CensusBiome>(map.Groups.Count);
        for (int g = 0; g < map.Groups.Count; g++)
        {
            var group = map.Groups[g];
            var judged = data.Db.Find(group.Id) is { } record ? horses.Config.BiomeOf(data.Db, record) : null;
            rows.Add(new CensusBiome(group.Name, (judged?.Land ?? HorseLand.None).ToString(), HorseCensus.Round(judged?.Suitability ?? 0),
                group.HomelessSpawns.Where(s => herd.IsHerd(s.Id)).Sum(s => Math.Max(0, s.V0)), group.HomelessSpawns.Sum(s => Math.Max(0, s.V0)),
                group.HomelessSpawnAmount, zones[g], group.HomelessSpawns.Count(s => !herd.IsHerd(s.Id))));
        }
        return rows;
    }

    #endregion
}
