// Combat mode in the simulation: stamina and poise for the fighters around a controlled character, the player's dodge, block, parry and riposte,
// heavy blows, and the Lua brains' choices for NPCs. It changes nothing for fights far from a combat-mode player: only tracked fighters are touched.
//
// Meitou surfaces (MeitouClient docs/modding.md): a tick system ("Tick systems"), defence filter and observer ("Defences"), hit filter ("Hits before
// they land"), reaction filter ("Hit reactions"), speed filter ("Combat speed"), engagement filter ("Engagements"), orders ("Ordering characters").
using System.Numerics;
using ArtOfWar.CombatMode.Lua;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Combat;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carriers;
using Meitou.Simulation.Combat;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// What the host shows for a fighter: the HUD bars and the state words.
/// </summary>
public readonly record struct FighterView(float Stamina, float MaxStamina, float Poise, float MaxPoise, bool Exhausted, bool Open, bool Riposte,
    bool Blocking, bool Dodging, bool Mounted);

/// <summary>
/// Something the host may show as it happens (a spark, a sound, a word on screen).
/// </summary>
public enum CombatMoment : byte
{
    Parry,
    GuardBreak,
    Riposte,
    PoiseBreak,
    Dodge,
    Mounted,
    Dismounted,
    StrikeLeft,
    StrikeRight,
    Shot,
    Bolted,
    Thrown,
    Tamed,
    TameFailed,
}

/// <summary>
/// What the running world publishes for the host's thread: replaced whole each tick, read without locks.
/// </summary>
public sealed class CombatModeView
{
    volatile IReadOnlyDictionary<CharacterId, FighterView> _fighters = new Dictionary<CharacterId, FighterView>();
    volatile IReadOnlyList<CharacterId> _controlled = [];
    volatile IReadOnlyDictionary<CharacterId, HorseView> _horses = new Dictionary<CharacterId, HorseView>();
    readonly System.Collections.Concurrent.ConcurrentQueue<(CharacterId Who, CombatMoment What)> _moments = new();

    public IReadOnlyDictionary<CharacterId, FighterView> Fighters => _fighters;

    public IReadOnlyList<CharacterId> Controlled => _controlled;

    /// <summary>
    /// Every horse in the world, refreshed twice a second.
    /// </summary>
    public IReadOnlyDictionary<CharacterId, HorseView> Horses => _horses;

    internal void PublishHorses(IReadOnlyDictionary<CharacterId, HorseView> horses) => _horses = horses;

    volatile IReadOnlyDictionary<CharacterId, float> _tamers = new Dictionary<CharacterId, float>();

    /// <summary>
    /// The Beast Taming of every player's character, refreshed every two seconds: the host says who may break in a wild horse.
    /// </summary>
    public IReadOnlyDictionary<CharacterId, float> Tamers => _tamers;

    internal void PublishTamers(IReadOnlyDictionary<CharacterId, float> tamers) => _tamers = tamers;

    internal void Publish(IReadOnlyDictionary<CharacterId, FighterView> fighters, IReadOnlyList<CharacterId> controlled)
    {
        _fighters = fighters;
        _controlled = controlled;
    }

    internal void Moment(CharacterId who, CombatMoment what)
    {
        if (_moments.Count < 64) _moments.Enqueue((who, what));
    }

    public bool TryTakeMoment(out (CharacterId Who, CombatMoment What) moment) => _moments.TryDequeue(out moment);
}

sealed partial class CombatModeSystem(CombatRules rules, StandIns standIns, MountList mounts, CarrierId carrier, string bowArrowMesh,
    string brainFolder, HorseSetup horses, CombatModeView view, Action<string> log)
    : ITickSystem, IWorldReady, IStateHashed, ICombatDefenceFilter, ICombatDefenceObserver, ICombatHitFilter, IBlowReactionFilter,
        ICombatSpeedFilter, ICombatEngageFilter, ICombatHitObserver, Meitou.Simulation.Population.ITownLifecycleObserver
{
    public const string Name = "combat-mode";

    /// <summary>
    /// How often the fighters near a controlled character are looked for and their stats re-read: twice a second.
    /// </summary>
    const int ScanTicks = 15;

    /// <summary>
    /// How often the brains decide: five times a second.
    /// </summary>
    const int BrainTicks = 6;

    /// <summary>
    /// A fighter nobody fought for this long is dropped (its pools refill when it is next tracked).
    /// </summary>
    const int ForgetTicks = 10 * CombatRules.TicksPerSecond;

    /// <summary>
    /// Move orders are renewed at most this often while the stick keeps its direction.
    /// </summary>
    const int MoveRenewTicks = 5;

    /// <summary>
    /// The chance an NPC whose brain asked for a parry gets one, before dexterity.
    /// </summary>
    const float NpcParryBase = 0.3f, NpcParryPerDexterity = 0.004f;

    sealed class Control
    {
        public Vector2 Move;
        public Vector2 LastMoveSent;
        public long LastMoveTick = long.MinValue / 2;
        public CharacterId Target = CharacterId.None;
        public bool Stopping;
        public int Seat;
    }

    readonly Dictionary<CharacterId, FighterState> _fighters = [];
    readonly Dictionary<CharacterId, Control> _controlled = [];
    readonly List<(CharacterId Who, TaskType Row, CharacterId? Target, Vector3 Point)> _orders = [];
    volatile HashSet<CharacterId> _controlledIds = [];
    volatile HashSet<CharacterId> _ridingIds = [];
    IReadOnlyList<CombatTechnique> _techniques = [];
    int _blockTechnique = -1, _dodgeTechnique = -1;
    CombatBrains? _brains;

    #region World

    public void Ready(World world, bool fromSave)
    {
        _fighters.Clear();
        _controlled.Clear();
        _orders.Clear();
        ResetRiders(world);
        _controlledIds = [];
        ResetHorses();
        if (world.SystemOf<CombatSystem>() is { } combat)
        {
            _techniques = combat.Techniques;
            _blockTechnique = FirstIndex(t => t.IsBlock && !t.IsDodge);
            _dodgeTechnique = FirstIndex(t => t.IsDodge);
        }
        _brains = new CombatBrains(brainFolder, rules.Tuning, log);
        Publish(world.Tick);
    }

    int FirstIndex(Func<CombatTechnique, bool> pick)
    {
        for (int i = 0; i < _techniques.Count; i++)
        {
            if (pick(_techniques[i])) return i;
        }
        return -1;
    }

    public void Hash(ref StateHasher hasher)
    {
        foreach (var (id, f) in _fighters.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            hasher.Add(id);
            hasher.Add(f.Stamina);
            hasher.Add(f.Poise);
            hasher.Add(f.ExhaustedUntil);
            hasher.Add(f.OpenUntil);
            hasher.Add(f.DodgeUntil);
            hasher.Add(f.RiposteUntil);
            hasher.Add((int)f.Guard);
            hasher.Add(f.Blocking);
        }
        foreach (var id in _controlled.Keys.OrderBy(k => k.Slot)) hasher.Add(id);
        foreach (var (rider, riding) in _riding.OrderBy(p => p.Key.Slot))
        {
            hasher.Add(rider);
            hasher.Add(riding.Mount);
        }
        HashRiders(ref hasher);
        HashHorses(ref hasher);
    }

    FighterState Ensure(World world, CharacterId id, int slot)
    {
        if (_fighters.TryGetValue(id, out var f))
        {
            f.LastSeen = world.Tick;
            return f;
        }
        f = FighterState.Fresh(rules, WorldReads.Stats(world, slot), WorldReads.Gear(world, slot, standIns), world.Tick);
        _fighters[id] = f;
        return f;
    }

    FighterState? Tracked(World world, CharacterId id) =>
        _fighters.TryGetValue(id, out var f) ? f : null;

    bool Involved(CharacterId id) => _fighters.ContainsKey(id);

    #endregion

    #region Player input

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var command in commands)
        {
            switch (command)
            {
                case CombatModeSet set:
                    SetMode(world, set);
                    break;
                case CombatIntent intent:
                    Apply(world, intent);
                    break;
                case CombatMountToggle mount:
                    ToggleMount(world, mount);
                    break;
                case HorseTame tame:
                    StartTaming(world, tame);
                    break;
            }
        }
    }

    void SetMode(World world, CombatModeSet set)
    {
        if (!set.On)
        {
            _controlled.Remove(set.Character);
        }
        else if (WorldReads.Live(world, set.Character, out int slot) && world.Characters.Cold(slot) is { IsPlayer: true }
            && CombatCommandRules.Owns(world, set, set.Character))
        {
            // One controlled character a seat: taking another releases the seat's first.
            foreach (var mine in _controlled.Where(p => p.Value.Seat == set.Seat).Select(p => p.Key).ToList()) _controlled.Remove(mine);
            _controlled[set.Character] = new Control { Seat = set.Seat };
            Ensure(world, set.Character, slot);
        }
        _controlledIds = [.. _controlled.Keys];
    }

    void Apply(World world, CombatIntent intent)
    {
        if (!_controlled.TryGetValue(intent.Character, out var control) || control.Seat != intent.Seat) return;
        if (!WorldReads.Live(world, intent.Character, out int slot)) return;

        long tick = world.Tick;
        var f = Ensure(world, intent.Character, slot);
        var move = new Vector2(intent.MoveX, intent.MoveZ);
        if (move.LengthSquared() > 1) move = Vector2.Normalize(move);
        control.Move = move;
        control.Target = intent.Target;
        if (Mounted(intent.Character))
        {
            f.Blocking = false;
            f.Guard = Guard.None;
            SaddleActions(world, intent, f, slot);
            return;
        }
        f.Blocking = intent.GuardHeld && !f.Exhausted(tick);
        f.Guard = f.Blocking ? Guard.Block : Guard.None;

        if ((intent.Pressed & (CombatPress.Guard | CombatPress.Parry)) != 0) f.GuardPressedAt = tick;

        if ((intent.Pressed & CombatPress.Dodge) != 0 && f.Spend(rules, rules.DodgeCost(f.Stats), tick))
        {
            f.DodgeUntil = tick + rules.DodgeIFrameTicks(f.Stats);
            var away = move.LengthSquared() > 0.01f ? move : Backwards(world, slot, control);
            var at = WorldReads.Position(world, slot);
            _orders.Add((intent.Character, TaskType.MoveCusOrdered, null, at + new Vector3(away.X, 0, away.Y) * rules.Tuning.DodgeDistance));
            view.Moment(intent.Character, CombatMoment.Dodge);
        }

        if ((intent.Pressed & (CombatPress.Light | CombatPress.Heavy)) != 0 && !f.Exhausted(tick))
        {
            f.AttackIntentUntil = tick + rules.AttackIntentTicks;
            f.HeavyNext = (intent.Pressed & CombatPress.Heavy) != 0;
            var target = PickTarget(world, slot, control);
            if (!target.IsNone) _orders.Add((intent.Character, TaskType.MeleeAttack, target, default));
        }
    }

    /// <summary>
    /// Away from the locked target, or nothing.
    /// </summary>
    Vector2 Backwards(World world, int slot, Control control)
    {
        if (!WorldReads.Live(world, control.Target, out int target)) return Vector2.Zero;
        var d = WorldReads.Position(world, slot) - WorldReads.Position(world, target);
        var flat = new Vector2(d.X, d.Z);
        return flat.LengthSquared() > 0.01f ? Vector2.Normalize(flat) : Vector2.Zero;
    }

    /// <summary>
    /// The locked target when it is alive and in reach, else the nearest character in the move direction (or anywhere) the character's faction
    /// is not, within lock-on range.
    /// </summary>
    CharacterId PickTarget(World world, int slot, Control control)
    {
        var at = WorldReads.Position(world, slot);
        float range = rules.Tuning.LockOnRange;
        if (WorldReads.Live(world, control.Target, out int locked) && Vector3.Distance(at, WorldReads.Position(world, locked)) <= range)
            return control.Target;

        int faction = world.Characters.Cold(slot)!.Faction;
        var table = world.Characters;
        CharacterId best = CharacterId.None;
        float bestScore = float.MaxValue;
        for (int other = 0; other < table.HighWater; other++)
        {
            if (other == slot || table.Cold(other) is not { } cold || cold.Faction == faction || !table.Previous[other].Alive) continue;
            if (cold.Medical is { Dead: true }) continue;

            var d = table.Previous[other].Position - at;
            float dist = d.Length();
            if (dist > range) continue;

            float score = dist;
            if (control.Move.LengthSquared() > 0.01f && dist > 0.01f)
                score *= 1.5f - 0.5f * Vector2.Dot(Vector2.Normalize(new Vector2(d.X, d.Z)), Vector2.Normalize(control.Move));
            if (score < bestScore)
            {
                bestScore = score;
                best = table.IdOf(other);
            }
        }
        return best;
    }

    #endregion

    #region Serial step

    public void Schedule(World world)
    {
        long tick = world.Tick;
        GiveOrders(world);
        KeepRiders(world, tick);
        KeepTamings(world, tick);
        if (tick % HorseTicks == HorsePhase)
        {
            HorseStep(world, tick);
            NpcRidingStep(world, tick);
            PublishHorses(world, tick);
        }
        TrainerStep(world, tick);
        CensusStep(world, tick);
        Steer(world, tick);
        if (tick % ScanTicks == 0) Scan(world, tick);
        foreach (var f in _fighters.Values) f.Regen(rules, tick);
        if (tick % BrainTicks == 0) Think(world, tick);
        Publish(tick);
    }

    void GiveOrders(World world)
    {
        foreach (var (who, row, target, point) in _orders)
        {
            if (row == TaskType.MoveCusOrdered) world.GiveOrder(who, row, point: point);
            else world.GiveOrder(who, row, target);
        }
        _orders.Clear();
    }

    /// <summary>
    /// Walks each controlled character the way its stick points, renewing the move a few times a second; lets go when the stick does, and stops a
    /// fight the player no longer presses.
    /// </summary>
    void Steer(World world, long tick)
    {
        foreach (var (id, control) in _controlled.OrderBy(p => p.Key.Slot))
        {
            if (!WorldReads.Live(world, id, out int riderSlot) || _fighters.GetValueOrDefault(id) is not { } f) continue;

            int slot = Walker(world, id, riderSlot, out var walker);
            bool riding = walker != id;
            if (riding && Bolting(walker, tick)) continue;
            var at = WorldReads.Position(world, slot);
            bool attacking = !riding && tick <= f.AttackIntentUntil;
            if (!riding && tick == f.AttackIntentUntil + 1 && world.Characters.Cold(slot) is { InCombat: true } && control.Move.LengthSquared() < 0.01f)
            {
                world.GiveOrder(walker, TaskType.MoveCusOrdered, point: at);
                continue;
            }
            if (attacking || f.Dodging(tick)) continue;

            if (control.Move.LengthSquared() > 0.01f)
            {
                bool turned = Vector2.Dot(control.Move, control.LastMoveSent) < 0.94f * control.Move.Length() * MathF.Max(control.LastMoveSent.Length(), 1e-3f);
                if (!turned && tick - control.LastMoveTick < MoveRenewTicks) continue;

                var lead = new Vector3(control.Move.X, 0, control.Move.Y) * (riding ? rules.Tuning.MountedMoveLead : rules.Tuning.MoveLead);
                world.GiveOrder(walker, TaskType.MoveCusOrdered, point: at + lead);
                control.LastMoveSent = control.Move;
                control.LastMoveTick = tick;
                control.Stopping = true;
            }
            else if (control.Stopping)
            {
                world.GiveOrder(walker, TaskType.MoveCusOrdered, point: at);
                control.LastMoveSent = Vector2.Zero;
                control.Stopping = false;
            }
        }
    }

    /// <summary>
    /// Tracks the fighters in a fight near a controlled character, refreshes stats and gear, drops the forgotten and the dead.
    /// </summary>
    void Scan(World world, long tick)
    {
        var table = world.Characters;
        float range = rules.Tuning.TrackRange;
        foreach (var id in _controlled.Keys.OrderBy(k => k.Slot))
        {
            if (!WorldReads.Live(world, id, out int slot)) continue;

            var at = WorldReads.Position(world, slot);
            for (int other = 0; other < table.HighWater; other++)
            {
                if (table.Cold(other) is not { InCombat: true } || !table.Previous[other].Alive) continue;
                if (Vector3.Distance(at, table.Previous[other].Position) <= range) Ensure(world, table.IdOf(other), other);
            }
        }

        var gone = new List<CharacterId>();
        foreach (var (id, f) in _fighters.OrderBy(p => p.Key.Slot))
        {
            bool live = WorldReads.Live(world, id, out int slot);
            if (!live || (!_controlled.ContainsKey(id) && tick - f.LastSeen > ForgetTicks && table.Cold(slot) is not { InCombat: true }))
            {
                gone.Add(id);
                continue;
            }
            if (table.Cold(slot) is { InCombat: true }) f.LastSeen = tick;
            f.Refresh(rules, WorldReads.Stats(world, slot), WorldReads.Gear(world, slot, standIns));
        }
        foreach (var id in gone) _fighters.Remove(id);
    }

    /// <summary>
    /// Asks the brains how each tracked NPC in a fight meets the nearest controlled character.
    /// </summary>
    void Think(World world, long tick)
    {
        if (_brains is null || _controlled.Count == 0) return;

        foreach (var (id, f) in _fighters.OrderBy(p => p.Key.Slot).ToList())
        {
            if (_controlled.ContainsKey(id) || !WorldReads.Live(world, id, out int slot)) continue;
            if (world.Characters.Cold(slot) is not { InCombat: true }) continue;

            var at = WorldReads.Position(world, slot);
            (CharacterId Id, int Slot, float Dist) foe = (CharacterId.None, -1, float.MaxValue);
            foreach (var c in _controlled.Keys)
            {
                if (!WorldReads.Live(world, c, out int cs)) continue;
                float d = Vector3.Distance(at, WorldReads.Position(world, cs));
                if (d < foe.Dist) foe = (c, cs, d);
            }
            if (foe.Slot < 0 || !_fighters.TryGetValue(foe.Id, out var foeState)) continue;

            var answer = _brains.Decide(slot,
                new BrainFighter(f, tick <= f.AttackIntentUntil, 0, tick),
                new BrainFighter(foeState, tick <= foeState.AttackIntentUntil, foe.Dist, tick));
            f.Guard = f.Exhausted(tick) ? Guard.None : answer.Guard;
            f.Blocking = f.Guard is Guard.Block or Guard.Parry;
            f.HeavyNext = answer.Heavy;
            f.Retreat = answer.Retreat;
            if (answer.Retreat && tick % (BrainTicks * 5) == 0 && foe.Dist > 1)
            {
                var away = Vector3.Normalize(at - WorldReads.Position(world, foe.Slot) with { Y = at.Y });
                world.GiveOrder(id, TaskType.MoveCusOrdered, point: at + away * rules.Tuning.DodgeDistance * 2);
            }
        }
    }

    void Publish(long tick)
    {
        var fighters = new Dictionary<CharacterId, FighterView>(_fighters.Count);
        foreach (var (id, f) in _fighters)
        {
            fighters[id] = new(f.Stamina, f.MaxStamina, f.Poise, f.MaxPoise, f.Exhausted(tick), f.Open(tick), tick <= f.RiposteUntil, f.Blocking,
                f.Dodging(tick), _riding.ContainsKey(id));
        }
        view.Publish(fighters, [.. _controlled.Keys]);
        _ridingIds = [.. _riding.Keys];
    }

    #endregion

    #region Combat hooks

    /// <summary>
    /// How a tracked fighter meets a blow: a controlled character by its buttons (no defence without them), an NPC by its brain. Parallel: reads only.
    /// </summary>
    public int Defence(World world, in DefenceChoiceAsk ask)
    {
        if (!_fighters.TryGetValue(ask.Defender, out var f)) return ask.Technique;

        long tick = ask.Tick;
        if (f.Exhausted(tick) || f.Open(tick)) return -1;

        Guard guard;
        if (_controlledIds.Contains(ask.Defender))
        {
            guard = f.Dodging(tick) ? Guard.Dodge
                : f.Blocking || f.IsParry(rules, tick) ? Guard.Block
                : Guard.None;
        }
        else guard = f.Guard;

        return guard switch
        {
            Guard.None => -1,
            Guard.Block or Guard.Parry => BlockFor(ask),
            Guard.Dodge => DodgeFor(ask),
            _ => ask.Technique,
        };
    }

    int BlockFor(in DefenceChoiceAsk ask)
    {
        // A fighter that cannot block (unarmed) rolls the dodge instead, so its block chance is 0.
        if (ask.BlockChance <= 0) return DodgeFor(ask);
        if (ask.Technique >= 0 && _techniques[ask.Technique] is { IsBlock: true, IsDodge: false }) return ask.Technique;
        return _blockTechnique >= 0 ? _blockTechnique : ask.Technique;
    }

    int DodgeFor(in DefenceChoiceAsk ask)
    {
        if (ask.Technique >= 0 && _techniques[ask.Technique].IsDodge) return ask.Technique;
        return _dodgeTechnique >= 0 ? _dodgeTechnique : ask.Technique;
    }

    /// <summary>
    /// A blow met: the attacker pays for it; a block costs the defender stamina, a timed one is a parry that opens the attacker to a riposte.
    /// </summary>
    public void Defended(World world, in CombatDefence defence)
    {
        if (!Involved(defence.Attacker) && !Involved(defence.Defender)) return;
        if (!world.Characters.TryResolveNext(defence.Attacker, out int aSlot) || !world.Characters.TryResolveNext(defence.Defender, out int dSlot)) return;

        long tick = world.Tick;
        var attacker = Ensure(world, defence.Attacker, aSlot);
        var defender = Ensure(world, defence.Defender, dSlot);
        PayForBlow(attacker, defence.Sequence, defence.Blow, tick);
        bool heavy = attacker.HeavyNext;
        attacker.HeavyNext = false;

        if (defence.Kind == CombatDefenceKind.Dodged)
        {
            if (!_controlledIds.Contains(defence.Defender)) defender.Spend(rules, rules.DodgeCost(defender.Stats) * 0.5f, tick);
            return;
        }

        if (IsParry(defender, defence, dSlot, tick))
        {
            defender.Spend(rules, rules.ParryCost(defender.Stats), tick);
            attacker.OpenUntil = tick + rules.OpenAfterParryTicks;
            if (attacker.TakePoise(rules, rules.Tuning.ParryPoiseDamage, tick)) view.Moment(defence.Attacker, CombatMoment.PoiseBreak);
            defender.RiposteOnSlot = defence.Attacker.Slot;
            defender.RiposteOnGeneration = defence.Attacker.Generation;
            defender.RiposteUntil = tick + rules.RiposteWindowTicks(defender.Stats);
            view.Moment(defence.Defender, CombatMoment.Parry);
            return;
        }

        // The blow's stagger is not told for a block; estimate it from the attacker's strength, as the game's stagger grows with it.
        float stagger = (20 + 0.3f * attacker.Stats.Strength) * (heavy ? rules.Tuning.HeavyPoiseDamage : 1);
        defender.Spend(rules, rules.BlockCost(defender.Stats, stagger), tick);
        if (defender.Exhausted(tick))
        {
            defender.OpenUntil = tick + rules.OpenAfterParryTicks / 2;
            view.Moment(defence.Defender, CombatMoment.GuardBreak);
        }
    }

    bool IsParry(FighterState defender, in CombatDefence defence, int slot, long tick)
    {
        if (_controlledIds.Contains(defence.Defender)) return defender.IsParry(rules, tick);
        if (defender.Guard != Guard.Parry) return false;

        // An NPC asked for a parry: a repeatable roll on its dexterity (the brain decides to try, the stat decides how often it works).
        float chance = NpcParryBase + NpcParryPerDexterity * Math.Clamp(defender.Stats.Dexterity, 0, 100);
        ulong h = (ulong)tick * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)slot * 0xBF58476D1CE4E5B9UL ^ (ulong)(uint)defence.Blow;
        h ^= h >> 31;
        h *= 0x94D049BB133111EBUL;
        h ^= h >> 29;
        return (h >> 40) / (float)(1UL << 24) < chance;
    }

    void PayForBlow(FighterState attacker, int sequence, int blow, long tick)
    {
        if (attacker.PaidSequence == sequence && attacker.PaidBlow == blow) return;

        attacker.PaidSequence = sequence;
        attacker.PaidBlow = blow;
        attacker.Spend(rules, attacker.HeavyNext ? rules.HeavyAttackCost(attacker.Stats) : rules.LightAttackCost(attacker.Stats), tick);
    }

    /// <summary>
    /// A blow about to land: dodge invulnerability cancels it; heavy blows and ripostes hit harder; tired fighters hit softer.
    /// </summary>
    public void HitLanding(World world, ref PendingHit hit)
    {
        if (hit.Source == CombatHitSource.Execution) return;
        if (!Involved(hit.Attacker) && !Involved(hit.Victim)) return;

        long tick = hit.Tick;
        var victim = Tracked(world, hit.Victim);
        if (victim is not null && victim.Dodging(tick))
        {
            hit.Cancelled = true;
            return;
        }
        if (hit.Source != CombatHitSource.Melee || !world.Characters.TryResolveNext(hit.Attacker, out int aSlot)) return;

        var attacker = Ensure(world, hit.Attacker, aSlot);
        PayForBlow(attacker, hit.Sequence, hit.Blow, tick);
        float damage = 1, stagger = 1;
        if (attacker.HeavyNext)
        {
            damage *= rules.Tuning.HeavyDamage;
            stagger *= rules.Tuning.HeavyPoiseDamage;
            attacker.HeavyNext = false;
        }
        if (tick <= attacker.RiposteUntil && attacker.RiposteOnSlot == hit.Victim.Slot && attacker.RiposteOnGeneration == hit.Victim.Generation)
        {
            damage *= rules.RiposteDamage(attacker.Stats);
            stagger *= rules.Tuning.RipostePoiseDamage;
            attacker.RiposteUntil = -1;
            if (victim is not null) victim.ForceHeavyReaction = true;
            view.Moment(hit.Attacker, CombatMoment.Riposte);
        }
        if (attacker.Exhausted(tick)) damage *= rules.Tuning.ExhaustedDamage;
        if (victim is not null) victim.PendingStagger = stagger;
        if (damage == 1) return;

        var p = hit.Packet;
        hit.Packet = p with { Cut = p.Cut * damage, Blunt = p.Blunt * damage, Pierce = p.Pierce * damage, Stun = p.Stun * damage };
    }

    /// <summary>
    /// Poise: a tracked fighter shrugs off light staggers while it has poise and is knocked back when it breaks.
    /// </summary>
    public BlowReactionKind Reaction(World world, in BlowReactionAsk ask)
    {
        if (!_fighters.TryGetValue(ask.Victim, out var victim)) return ask.Kind;

        long tick = ask.Tick;
        float stagger = ask.StaggerDamage * victim.PendingStagger;
        victim.PendingStagger = 1;
        bool broken = victim.TakePoise(rules, stagger, tick);
        if (victim.ForceHeavyReaction)
        {
            victim.ForceHeavyReaction = false;
            return BlowReactionKind.Heavy;
        }
        if (broken)
        {
            view.Moment(ask.Victim, CombatMoment.PoiseBreak);
            return BlowReactionKind.Heavy;
        }
        return ask.Kind == BlowReactionKind.Heavy ? BlowReactionKind.Light : BlowReactionKind.None;
    }

    /// <summary>
    /// Swing and block speed from dexterity, heavy blows, exhaustion and an opening. Parallel: reads only.
    /// </summary>
    public float Rate(World world, in CombatSpeedAsk ask)
    {
        if (!_fighters.TryGetValue(ask.Character, out var f)) return ask.Rate;

        long tick = ask.Tick;
        return ask.Kind switch
        {
            CombatSpeedKind.Attack => ask.Rate * rules.SwingRate(f.Stats, f.HeavyNext, f.Exhausted(tick), f.Open(tick)),
            CombatSpeedKind.Block when f.Exhausted(tick) => ask.Rate * 0.5f,
            _ => ask.Rate,
        };
    }

    /// <summary>
    /// A controlled character starts a fight only when its player attacks; a horse never starts one. Parallel for choices: reads only.
    /// </summary>
    public bool Allows(World world, in EngageAsk ask)
    {
        if (IsHorse(ask.Attacker)) return false;
        if (!_controlledIds.Contains(ask.Attacker)) return true;
        if (_ridingIds.Contains(ask.Attacker)) return false;
        return _fighters.TryGetValue(ask.Attacker, out var f) && ask.Tick <= f.AttackIntentUntil;
    }

    #endregion

    #region Items

    /// <summary>
    /// A stand-in drink restores a share of stamina at once (called from the item use, in the world's serial step).
    /// </summary>
    public bool Drink(World world, CharacterId who, float share)
    {
        if (!world.Characters.TryResolveNext(who, out int slot)) return false;

        var f = Ensure(world, who, slot);
        f.Stamina = MathF.Min(f.MaxStamina, f.Stamina + share * f.MaxStamina);
        if (f.Exhausted(world.Tick)) f.ExhaustedUntil = world.Tick;
        return true;
    }

    #endregion
}
