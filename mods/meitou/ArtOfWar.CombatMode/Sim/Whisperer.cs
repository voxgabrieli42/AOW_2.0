// Taming a wild horse as a player's character does it (Rules/HorseTaming.cs). A wild horse is wary of the players' people: twice a second it
// looks at those within its range and what it has noticed grows (at once for somebody walking upright, slowly for somebody sneaking, by their
// Stealth, where they come from and how skittish the horse is); a horse that has noticed somebody bolts, and alarms the horses beside it. The
// character sent to tame one ("Tame" on the right-click menu) sneaks up to it; the bar over it shows how alarmed the horse is. Reaching it
// unnoticed, it gets on bareback: the horse bucks and jumps about, the bar shows the try, and each try ends with the horse tamed (it joins the
// player, and the game's own naming page opens on it), the rider thrown, or another try without getting off. Anybody else of the players' who
// comes near meanwhile spooks the horse, which throws its rider. Every try trains Horse Whisperer.
// The running world tells the interface through the horse board (Rules/HorseBoard.cs), which the game's snapshot carries to every player's game.
// Meitou surfaces: "Task bars", "Carriers", "Snapshot extras", "Ordering characters", "Skills" (MeitouClient docs/modding.md);
// DialogueSystem.OpenAnimalEditor (docs/game/animals.md "Buying animals").
using System.Numerics;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Carriers;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Player;

namespace ArtOfWar.CombatMode.Sim;

partial class CombatModeSystem : ISnapshotSource
{
    /// <summary>
    /// The captions of the bars over a character that is at a wild horse: creeping up (the fill is what the horse has noticed) and riding it
    /// out (the fill is the try).
    /// </summary>
    const string CreepBar = "Horse's alarm", TameBar = "Taming";

    /// <summary>
    /// The board keeps what happened for this long: every game has shown it by then.
    /// </summary>
    const int EventTicks = 5 * CombatRules.TicksPerSecond;

    const ulong BuckSalt = 0x6275636bUL;

    /// <summary>One of the players' people who is up and about: whom a wild horse is wary of.</summary>
    readonly record struct Person(int Slot, CharacterId Id, Vector3 At, bool Sneaking, float Stealth);

    readonly List<Person> _people = [];
    readonly List<BoardEvent> _events = [];
    long _eventSerial;
    bool _boardDue = true;
    volatile HorseBoard _board = HorseBoard.Empty;

    /// <summary>
    /// The horse board of the last tick that changed it (the game's snapshot takes it with every publish).
    /// </summary>
    public object Publish(World world) => _board;

    void ResetWhisperer()
    {
        _people.Clear();
        _events.Clear();
        _eventSerial = 0;
        _board = HorseBoard.Empty;
        _boardDue = true;
    }

    /// <summary>
    /// Puts something that happened on the board, for the notice line of whoever's character it is.
    /// </summary>
    void Tell(long tick, CharacterId who, HorseMoment what, CharacterId other, long amount = 0)
    {
        _events.Add(new BoardEvent(++_eventSerial, tick, who.Slot, who.Generation, what, other.IsNone ? -1 : other.Slot, other.IsNone ? -1 : other.Generation, amount));
        _boardDue = true;
    }

    static bool IsTamingBar(string? text) => text is not null && (text == CreepBar || text.StartsWith(TameBar, StringComparison.Ordinal));

    #region Wariness

    /// <summary>
    /// The players' people who are up and about, where they are, whether they sneak and how well.
    /// </summary>
    void LookForPeople(World world)
    {
        _people.Clear();
        var table = world.Characters;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { Animal: null, IsPlayer: true } cold || !table.Previous[slot].Alive || cold.Medical is { Dead: true }) continue;
            if (CharacterFacts.Down(cold) || !cold.CarriedBy.IsNone) continue;

            _people.Add(new Person(slot, table.IdOf(slot), table.Previous[slot].Position, CharacterFacts.StealthMode(world, slot, cold),
                cold.Stats?[StatsEnumerated.Stealth] ?? 0));
        }
    }

    /// <summary>
    /// How fast a wild horse notices the players' people round it at this look (the sum of one over the seconds each would take alone), the
    /// middle of those it has in range, and which of them it notices the most; its <paramref name="rider"/> is no news to it.
    /// </summary>
    (float Rate, Vector3? From, CharacterId Most) NoticeAround(World world, int slot, HorseState h, CharacterId rider)
    {
        var state = world.Characters.Previous[slot];
        var at = state.Position;
        var facing = MountRules.Forward(state.Yaw);
        float range = HorseFormulas.Tuning.WaryRange;
        float rate = 0, most = 0;
        var whom = CharacterId.None;
        var sum = Vector3.Zero;
        int near = 0;
        foreach (var p in _people)
        {
            if (p.Id == rider || MathF.Abs(p.At.Y - at.Y) > range) continue;

            float dx = p.At.X - at.X, dz = p.At.Z - at.Z;
            float d = MathF.Sqrt(dx * dx + dz * dz);
            float bearing = d > 1e-3f ? (dx * facing.X + dz * facing.Y) / d : 1;
            float seconds = HorseFormulas.NoticeSeconds(d, bearing, p.Sneaking, p.Stealth, h.Profile.Fear);
            if (!float.IsFinite(seconds)) continue;

            rate += 1 / seconds;
            if (1 / seconds > most) (most, whom) = (1 / seconds, p.Id);
            sum += p.At;
            near++;
        }
        return (rate, near > 0 ? sum / near : null, whom);
    }

    /// <summary>
    /// Whether a horse trainer who is no player's has the horse in hand: it stands for them, whoever looks on.
    /// </summary>
    bool CalmedByTrainer(CharacterId horse)
    {
        foreach (var taming in _tamings.Values)
        {
            if (taming.Horse == horse && !taming.Player && taming.Start >= 0) return true;
        }
        return false;
    }

    /// <summary>
    /// A wild horse that noticed somebody, <paramref name="most"/> of all: it bolts, whoever rode it is thrown, and whoever crept up on it is told
    /// whether it was them it saw.
    /// </summary>
    void Startle(World world, CharacterId id, int slot, HorseState h, Vector3? from, CharacterId most, long tick)
    {
        foreach (var (tamerId, taming) in _tamings.Where(p => p.Value.Horse == id && p.Value.Player).OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation).ToList())
        {
            Tell(tick, tamerId, HorseRules.WhenItBolts(taming.Riding, tamerId == most), id);
            if (taming.Riding) Throw(world, tamerId, tick);
            EndTaming(world, tamerId, null);
        }
        Bolt(world, id, slot, h, from, tick);
        h.Noticed = 0;
    }

    /// <summary>
    /// The wild horses beside one that bolted have noticed that much more.
    /// </summary>
    void Alarm(World world, IReadOnlyList<(CharacterId Id, Vector3 At)> bolted, long tick)
    {
        if (bolted.Count == 0) return;

        var table = world.Characters;
        float range2 = HorseFormulas.Tuning.AlarmRange * HorseFormulas.Tuning.AlarmRange;
        foreach (var (id, h) in _horses)
        {
            if (!h.Wild || tick < h.BoltUntil || !table.TryResolveNext(id, out int slot)) continue;

            var at = table.Previous[slot].Position;
            foreach (var (other, from) in bolted)
            {
                if (other == id || Vector3.DistanceSquared(at, from) > range2) continue;

                h.Noticed = HorseFormulas.Alarmed(h.Noticed);
                break;
            }
        }
    }

    #endregion

    #region A player's character at a wild horse

    /// <summary>
    /// The right-click row "Tame": a player's character sets out for a wild horse, sneaking; told again, it leaves the horse be.
    /// </summary>
    void StartTaming(World world, HorseTame command)
    {
        if (!CombatCommandRules.Owns(world, command, command.Character)) return;
        if (!WorldReads.Live(world, command.Character, out int slot) || world.Characters.Cold(slot) is not { Animal: null } tamer) return;

        if (_tamings.TryGetValue(command.Character, out var running))
        {
            if (!running.Player) return;

            LeaveHorse(world, command.Character, running, world.Tick);
            if (running.Horse == command.Horse) return; // told twice about the same horse: it stops
        }
        if (!HorseFormulas.MayTame(tamer.IsPlayer, TamingLevel(tamer))) return;

        bool there = _horses.TryGetValue(command.Horse, out var h) && WorldReads.Live(world, command.Horse, out _);
        var (otherId, other) = _tamings.FirstOrDefault(p => p.Value.Horse == command.Horse);
        var hands = other is null ? HorseHands.Free : other.Player ? HorseHands.PlayersPerson : other.Start >= 0 ? HorseHands.TrainerAtWork : HorseHands.TrainerComing;
        if (HorseRules.CannotSetOut(there, h is { Wild: true }, hands) is { } why)
        {
            Tell(world.Tick, command.Character, why, command.Horse);
            return;
        }
        if (other is not null) EndTaming(world, otherId, null); // the trainer makes way, and looks for another horse

        bool sneaks = (tamer.Orders & CharacterOrders.Sneak) != 0;
        if (!sneaks) tamer.Orders |= CharacterOrders.Sneak;
        _tamings[command.Character] = new Taming(command.Horse, command.Seat) { Player = true, SetSneak = !sneaks };
        tamer.ModTaskBar = null;
        _boardDue = true;
    }

    /// <summary>
    /// The character gives the horse up: off its back if it was on it (the horse runs), and no longer creeping.
    /// </summary>
    void LeaveHorse(World world, CharacterId tamerId, Taming taming, long tick)
    {
        bool rode = taming.Riding;
        if (rode) Dismount(world, tamerId);
        EndTaming(world, tamerId, null);
        Tell(tick, tamerId, HorseMoment.LetBe, taming.Horse);
        if (rode && WorldReads.Live(world, taming.Horse, out int horseSlot) && _horses.TryGetValue(taming.Horse, out var h))
            Bolt(world, taming.Horse, horseSlot, h, WorldReads.Live(world, tamerId, out int slot) ? world.Characters.Previous[slot].Position : null, tick);
    }

    /// <summary>
    /// One tick of a player's character at a wild horse: creeping up to it, getting on, and riding it out try after try.
    /// </summary>
    void KeepPlayerTaming(World world, long tick, CharacterId tamerId, Taming taming, int slot, int horseSlot)
    {
        var table = world.Characters;
        var t = HorseFormulas.Tuning;
        var tamer = table.Cold(slot)!;
        var horse = _horses[taming.Horse];
        var horseCold = table.Cold(horseSlot)!;
        var at = table.Previous[slot].Position;
        var horseAt = table.Previous[horseSlot].Position;
        float level = TamingLevel(tamer);

        if (!taming.Riding)
        {
            var flat = new Vector3(at.X - horseAt.X, 0, at.Z - horseAt.Z);
            float d = flat.Length();
            tamer.ModTaskBar = new TaskBar(CreepBar, Math.Clamp(horse.Noticed, 0, 1));
            if (!HorseRules.GetsOn(HorseFormulas.Reached(d, at.Y - horseAt.Y), Bolting(taming.Horse, tick)))
            {
                // To the horse's own ground, a little to this side of it: the game finds the way there.
                if (tick % HorseTicks == 0)
                    world.GiveOrder(tamerId, TaskType.MoveCusOrdered, point: horseAt + (d > 1e-3f ? flat / d : Vector3.UnitX) * (t.TameReach * 0.6f));
                return;
            }
            if (mounts.For(horseCold.Race?.Name) is not { } kind)
            {
                EndTaming(world, tamerId, null);
                return;
            }

            // On its back, with no saddle: the mod holds the rider there while the horse bucks.
            _riding[tamerId] = new Riding(taming.Horse, kind);
            tamer.ModHold = new CharacterHold(carrier);
            taming.Riding = true;
            taming.Try = 1;
            taming.Start = tick;
            taming.End = tick + HorseFormulas.RideTicks(level);
            TrainTaming(tamer, t.TameMountGain);
            Tell(tick, tamerId, HorseMoment.GotOn, taming.Horse);
        }
        else if (!_riding.ContainsKey(tamerId))
        {
            // Off its back some other way (the mount key): the ride is over and the horse runs.
            EndTaming(world, tamerId, null);
            Tell(tick, tamerId, HorseMoment.LetBe, taming.Horse);
            Bolt(world, taming.Horse, horseSlot, horse, at, tick);
            return;
        }

        if (tick >= taming.NextBuck) Buck(world, tick, taming, horseSlot, horseCold);
        float progress = (tick - taming.Start) / (float)Math.Max(1, taming.End - taming.Start);
        tamer.ModTaskBar = new TaskBar(taming.Try > 1 ? $"{TameBar} (try {taming.Try})" : TameBar, Math.Clamp(progress, 0, 1));
        if (tick < taming.End) return;

        switch (HorseFormulas.RideAttempt(level, horse.Profile.Fear, HorseRules.Roll(tick, horseSlot, TameSalt), HorseRules.Roll(tick, horseSlot, ThrowSalt)))
        {
            case RideOutcome.Again:
                TrainTaming(tamer, t.TameFailGain);
                taming.Try++;
                taming.Start = tick;
                taming.End = tick + HorseFormulas.RideTicks(TamingLevel(tamer));
                Tell(tick, tamerId, HorseMoment.TryAgain, taming.Horse);
                break;

            case RideOutcome.Thrown:
                TrainTaming(tamer, t.TameFailGain);
                Tell(tick, tamerId, HorseMoment.Thrown, taming.Horse);
                Throw(world, tamerId, tick);
                EndTaming(world, tamerId, false);
                Bolt(world, taming.Horse, horseSlot, horse, at, tick);
                view.Moment(tamerId, CombatMoment.TameFailed);
                break;

            default:
                Dismount(world, tamerId);
                EndTaming(world, tamerId, true);
                horseCold.ModClip = null;
                var seat = world.Players.Seat(taming.Seat) ?? world.Players.SeatFor(tamer) ?? world.Player.Seat;
                if (horses.Population is { } population && DialogueSystem.JoinPlayer(world, population, horseSlot, seat, tamer))
                {
                    horse.Wild = false;
                    horse.Panic = 0;
                    horse.Noticed = 0;
                    TrainTaming(tamer, t.TameGain);
                    Tell(tick, tamerId, HorseMoment.Tamed, taming.Horse);
                    view.Moment(taming.Horse, CombatMoment.Tamed);
                    TeachWatchers(world, horseAt, tamerId);

                    // The game's own page for a newly bought animal: the player names it there.
                    world.SystemOf<DialogueSystem>()?.OpenAnimalEditor(seat.Id, tamerId, [taming.Horse]);
                }
                else
                {
                    TrainTaming(tamer, t.TameFailGain);
                    Tell(tick, tamerId, HorseMoment.NoPlace, taming.Horse);
                    Bolt(world, taming.Horse, horseSlot, horse, at, tick);
                }
                break;
        }
    }

    /// <summary>
    /// The horse bucks under its rider: one of its bucking clips, and a jump to somewhere near.
    /// </summary>
    void Buck(World world, long tick, Taming taming, int horseSlot, CharacterCold horseCold)
    {
        var t = HorseFormulas.Tuning;
        var clips = horses.Config.Taming.BuckClips;
        int span = HorseFormulas.BuckTicks;
        if (clips.Count > 0) horseCold.ModClip = new ModClip(clips[(int)(taming.Bucks % clips.Count)], tick + span);
        if (t.BuckHop > 0)
        {
            float angle = HorseRules.Roll(tick, horseSlot, BuckSalt) * MathF.Tau;
            world.GiveOrder(taming.Horse, TaskType.MoveCusOrdered,
                point: world.Characters.Previous[horseSlot].Position + new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * t.BuckHop);
        }
        taming.Bucks++;
        taming.NextBuck = tick + span;
    }

    #endregion

    #region The board

    /// <summary>
    /// Makes the board of this tick: every horse, every one of the players' people, and what happened lately.
    /// </summary>
    void BuildBoard(World world, long tick)
    {
        var table = world.Characters;
        _events.RemoveAll(e => tick - e.Tick > EventTicks);

        var rows = new List<BoardHorse>(_horses.Count);
        foreach (var (id, h) in _horses.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            float age = table.TryResolveNext(id, out int slot) && table.Cold(slot) is { } cold ? cold.Age : 1;
            var rider = RiderOf(id);
            rows.Add(new BoardHorse(id.Slot, id.Generation, age, h.Experience, h.Profile.Speed, h.Profile.Strength, h.Profile.Fear, h.Profile.Seasoned,
                h.Breed.Speed, h.Breed.Strength, h.Wild, tick < h.BoltUntil, Math.Clamp(h.Noticed, 0, 1), h.Size, h.Beauty, h.Worth, h.Saddle, _forSale.GetValueOrDefault(id, -1),
                rider.IsNone ? -1 : rider.Slot, rider.IsNone ? -1 : rider.Generation));
        }

        var handlers = new List<BoardHandler>();
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { Animal: null, IsPlayer: true } cold || !table.Previous[slot].Alive || cold.Medical is { Dead: true }) continue;

            var id = table.IdOf(slot);
            _tamings.TryGetValue(id, out var taming);
            handlers.Add(new BoardHandler(id.Slot, id.Generation, TamingLevel(cold), cold.Stats?[StatsEnumerated.Stealth] ?? 0,
                taming?.Horse.Slot ?? -1, taming?.Horse.Generation ?? -1, taming?.Riding ?? false, taming?.Try ?? 0));
        }

        var dealers = _dealers.Select(d => new BoardDealer(d.Leader.Slot, d.Leader.Generation, d.Kind, d.Name, table.Previous[d.Slot].Position.X,
            table.Previous[d.Slot].Position.Z, HorseFormulas.Room(d.Kind, d.Has), d.Kind == DealerKind.Stable ? HorseFormulas.Tuning.StablePays : HorseFormulas.Tuning.NomadsPay)).ToList();
        _board = new HorseBoard(tick, rows, handlers, dealers, [.. _events]);
        _boardDue = false;
    }

    #endregion
}
