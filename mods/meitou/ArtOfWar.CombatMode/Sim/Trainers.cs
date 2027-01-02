// Horse trainers in the running world. Among those who are no player's, breaking in a wild horse is a trade (Rules/HorseRules.cs "The trade");
// the players' people tame by sneaking up and riding the horse out (Sim/Whisperer.cs), and learn a little by standing near while somebody of
// the trade works. Those who are no player's and have the trade (the leader of the horse traders, a lone Horse Trainer another mod put
// somewhere, anybody whose Horse Whisperer is high enough) go about it themselves:
// every two seconds each one that is free looks for the nearest wild horse in sight, walks up, calms it and rolls as a player's character does;
// the horse they break in leaves Wildlife for their faction, into their own squad where the game lets a newcomer in, else into a squad of its own
// beside them (a "string"), and keeps near them. Every town or village of a people that rides, on land where horses live, keeps a trainer of its
// own: a lone Horse Trainer of the town's faction, put there when the town first loads and found again by the squad's tag. Meitou surfaces:
// "World hooks" (PopulationSystem.SpawnPlatoon, Defect), "Placed-town lifecycle", "Ordering characters", "Character tags", "Skills" (MeitouClient
// docs/modding.md).
using System.Numerics;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace ArtOfWar.CombatMode.Sim;

partial class CombatModeSystem
{
    /// <summary>
    /// The mod's id: it names the tag a broken-in horse carries (its keeper's lasting id), saved with the horse.
    /// </summary>
    const string ModId = "artofwar.combatmode";

    const string KeeperPrefix = "keeper:";

    /// <summary>
    /// Trainers who are no player's look about every two seconds.
    /// </summary>
    const int TrainerTicks = 2 * CombatRules.TicksPerSecond, TrainerPhase = 23;

    /// <summary>
    /// How far from its keeper a horse of a string strays before it is called back, and how near it comes.
    /// </summary>
    const float StrayAt = 220, ComeTo = 90;

    /// <summary>
    /// A trainer who is no player's gives a horse up when it has not let them near in this long.
    /// </summary>
    const int ChaseTicks = 60 * CombatRules.TicksPerSecond;

    /// <summary>The tick until which a trainer who is no player's rests. Hashed.</summary>
    readonly Dictionary<CharacterId, long> _trainerRest = [];

    /// <summary>The string each trainer's horses go into in this session (a saved squad takes no newcomer). Hashed.</summary>
    readonly Dictionary<CharacterId, int> _strings = [];

    /// <summary>The horse each trainer who is no player's could not come near, and the tick until which they let it be. Hashed.</summary>
    readonly Dictionary<CharacterId, (CharacterId Horse, long Until)> _gaveUp = [];

    /// <summary>How many wild horses trainers who are no player's have broken in since the world started.</summary>
    public int BrokenIn { get; private set; }

    /// <summary>The towns that loaded and wait to be looked at for their trainer, and the land of every biome group (made once).</summary>
    readonly SortedSet<int> _townsDue = [];
    HorseLand[]? _groupLand;

    void ResetTrainers()
    {
        _trainerRest.Clear();
        _strings.Clear();
        _gaveUp.Clear();
        _townsDue.Clear();
        _groupLand = null;
        BrokenIn = 0;
    }

    public void TownLoaded(World world, in TownSiteNotice notice) => _townsDue.Add(notice.Site);

    public void TownUnloading(World world, in TownSiteNotice notice) => _townsDue.Remove(notice.Site);

    /// <summary>
    /// One town a look: a town that should keep a trainer (<see cref="HorseTrainers.KeepsAt"/>) and has none gets one, a lone Horse Trainer of
    /// the town's faction, held in the town. The squad's tag says whose it is after a load.
    /// </summary>
    void KeepTownTrainers(World world)
    {
        if (_townsDue.Count == 0 || world.SystemOf<PopulationSystem>() is not { } population) return;

        int town = _townsDue.Min;
        _townsDue.Remove(town);
        FillStable(world, population, town);
        var data = population.Data;
        var trainers = horses.Config.Trainers;
        if ((uint)town >= (uint)data.Sites.Count || trainers.Trainer.Id.Length == 0 || data.Db.Find(trainers.Trainer.Id) is null) return;

        var site = data.Sites[town];
        int faction = data.FactionOfSite(town);
        bool isTown = site.Town.Type is TownType.Town or TownType.Village or TownType.Outpost or TownType.Military;
        bool rides = faction >= 0 && faction < data.Factions.Count && horses.Config.Armies.Rides(data.ShownFactionName(faction));
        if (!trainers.KeepsAt(isTown, LandAt(data, site.Position.X, site.Position.Z), rides, faction >= 0 && data.IsPlayerFaction(world, faction))) return;

        string tag = HorseTrainers.TownTag(site.Town.Name, site.Position.X, site.Position.Z);
        if (world.Platoons.FindByTag(ModId, tag) is not null) return; // the town has its trainer, here or not yet loaded

        var houses = site.Buildings.Where(b => !b.IsWall && !b.IsGate).ToList();
        var middle = houses.Count == 0 ? new Vector2(site.Position.X, site.Position.Z) : new Vector2(houses.Average(b => b.Position.X), houses.Average(b => b.Position.Z));
        int id = population.SpawnPlatoon(world, faction, trainers.Trainer.Id, town, middle, 0, 150, 0, 1);
        if (id < 0 || world.Platoons.Find(id) is not { } made) return; // no ground to stand on yet: when the town next loads

        made.ModTags[ModId] = tag;
        PopulationSystem.HoldPlatoon(world, id, ModId, true);
        log($"horses: a horse trainer of {data.ShownFactionName(faction)} keeps at {site.Town.Name}");
    }

    /// <summary>
    /// How horses do in the biome at a point of the map (None off the painted map).
    /// </summary>
    HorseLand LandAt(PopulationData data, float x, float z)
    {
        if (data.Biomes is not { } map) return HorseLand.None;

        _groupLand ??= [.. map.Groups.Select(g => data.Db.Find(g.Id) is { } record ? horses.Config.BiomeOf(data.Db, record).Land : HorseLand.None)];
        var zone = WorldLayout.ZoneOf(x, z);
        int group = map.GroupOf(zone.X, zone.Y);
        return group >= 0 && group < _groupLand.Length ? _groupLand[group] : HorseLand.None;
    }

    void HashTrainers(ref Meitou.Simulation.StateHasher hasher)
    {
        foreach (var (id, until) in _trainerRest.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            hasher.Add(id);
            hasher.Add(until);
        }
        foreach (var (id, squad) in _strings.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            hasher.Add(id);
            hasher.Add(squad);
        }
        foreach (var (id, (horse, until)) in _gaveUp.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
        {
            hasher.Add(id);
            hasher.Add(horse);
            hasher.Add(until);
        }
    }

    /// <summary>
    /// Whether the character leads a squad whose leader has the trade by the config (the horse traders, a lone horse trainer).
    /// </summary>
    bool LeadsTradeSquad(World world, CharacterCold cold, CharacterId id) =>
        world.Squads.Find(cold.SquadId) is { Dead: false } squad && squad.Leader == id && horses.Config.IsTradeSquad(squad.TemplateId);

    /// <summary>
    /// Every two seconds: each trainer who is no player's and is free goes for the nearest wild horse in sight, and the horses of the strings
    /// are called back to their keepers.
    /// </summary>
    void TrainerStep(World world, long tick)
    {
        if (tick % TrainerTicks != TrainerPhase || horses.Taming is null) return;

        KeepTownTrainers(world);

        var table = world.Characters;
        var t = HorseFormulas.Tuning;
        var wild = new List<(int Slot, CharacterId Id, Vector3 At)>();
        var kept = new List<(int Squad, CharacterId Keeper)>(); // each horse that is somebody's: the squad it is in, and who broke it in
        var claimed = _tamings.Values.Select(x => x.Horse).ToHashSet();
        foreach (var (id, h) in _horses.OrderBy(p => p.Key.Slot))
        {
            if (!WorldReads.Live(world, id, out int slot) || table.Cold(slot) is not { } horse) continue;

            if (!h.Wild) kept.Add((horse.SquadId, KeeperOf(world, id)));
            else if (!Bolting(id, tick)) wild.Add((slot, id, table.Previous[slot].Position));
        }

        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { Animal: null, IsPlayer: false } cold || !table.Previous[slot].Alive || cold.Medical is { Dead: true }) continue;
            if (cold.Stats is null) continue;

            var id = table.IdOf(slot);

            // Somebody whose trade it is knows it: their own level, set once and kept with them; a lone trainer goes by the trade's name.
            if (LeadsTradeSquad(world, cold, id) && !HorseFormulas.IsTrainer(TamingLevel(cold)))
            {
                horses.Taming.Set(cold.Stats, HorseFormulas.TradeLevel(world.LastingIds.GetOrGive(id).Value));
                string title = horses.Config.Trainers.Trainer.Name;
                if (title.Length > 0 && world.Squads.Find(cold.SquadId)?.TemplateId == horses.Config.Trainers.Trainer.Id) cold.Name = title;
            }
            if (wild.Count == 0 || !HorseFormulas.IsTrainer(TamingLevel(cold))) continue;
            if (cold.InCombat || CharacterFacts.Down(cold) || cold.IsImprisoned || _tamings.ContainsKey(id) || world.Squads.Find(cold.SquadId) is null) continue;

            // The horses a trainer keeps: those of their own squad, and those they broke in.
            var here = table.Previous[slot].Position;
            int own = kept.Count(k => k.Squad == cold.SquadId || k.Keeper == id);
            if (!HorseFormulas.TrainerGoes(own, tick, _trainerRest.GetValueOrDefault(id, long.MinValue))) continue;

            var letBe = _gaveUp.TryGetValue(id, out var gave) && tick < gave.Until ? gave.Horse : CharacterId.None;
            if (HorseFormulas.PickHorse(wild.Select(w => (w.Slot, Vector3.Distance(here, w.At), !claimed.Contains(w.Id) && w.Id != letBe))) is not int pick) continue;

            var horseId = table.IdOf(pick);
            _tamings[id] = new Taming(horseId, -1) { Asked = tick };
            claimed.Add(horseId);
        }
        CallStrings(world, tick);
    }

    /// <summary>
    /// The trainer who broke the horse in and keeps it, while they are in the world; none for a horse nobody keeps or whose keeper is away.
    /// </summary>
    CharacterId KeeperOf(World world, CharacterId horse)
    {
        if (world.CharacterTags.Get(horse, ModId) is not { } tag || !tag.StartsWith(KeeperPrefix, StringComparison.Ordinal)) return CharacterId.None;
        if (!ulong.TryParse(tag.AsSpan(KeeperPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ulong lasting))
            return CharacterId.None;

        return world.LastingIds.Find(new LastingId(lasting));
    }

    /// <summary>
    /// The horses a trainer broke in that stand in a squad of their own keep near their keeper while the keeper is about.
    /// </summary>
    void CallStrings(World world, long tick)
    {
        var table = world.Characters;
        foreach (var (id, h) in _horses.OrderBy(p => p.Key.Slot))
        {
            if (h.Wild || Bolting(id, tick) || !WorldReads.Live(world, id, out int slot) || table.Cold(slot) is not { IsPlayer: false } horse) continue;

            var keeperId = KeeperOf(world, id);
            if (keeperId.IsNone || !WorldReads.Live(world, keeperId, out int keeperSlot) || table.Cold(keeperSlot) is not { } keeper) continue;
            if (keeper.Faction != horse.Faction || keeper.SquadId == horse.SquadId || horse.InCombat || CharacterFacts.Down(horse)) continue;

            var at = table.Previous[slot].Position;
            var to = table.Previous[keeperSlot].Position;
            if (Vector3.Distance(at, to) <= StrayAt) continue;

            var back = at - to;
            back.Y = 0;
            world.GiveOrder(id, TaskType.MoveCusOrdered, point: to + (back.LengthSquared() > 1e-3f ? Vector3.Normalize(back) : Vector3.UnitX) * ComeTo);
        }
    }

    /// <summary>
    /// A trainer who is no player's broke the horse in: it leaves Wildlife for the trainer's faction. Into the trainer's own squad where the game
    /// lets a newcomer in (a squad made in this session), else into the trainer's string. False when the game refuses both.
    /// </summary>
    bool JoinFaction(World world, CharacterId horseId, int horseSlot, CharacterId tamerId, CharacterCold tamer)
    {
        if (!TakeIn(world, horseId, horseSlot, tamerId, tamer, out string where) || world.SystemOf<PopulationSystem>() is not { } population) return false;

        BrokenIn++;
        string faction = population.Data is { } data && tamer.Faction >= 0 && tamer.Faction < data.Factions.Count ? data.ShownFactionName(tamer.Faction) : $"faction {tamer.Faction}";
        log($"horses: {tamer.Name} of {faction} broke in a wild horse (c:{horseId.Slot}.{horseId.Generation}): it is {faction}'s now, in {where}");
        return true;
    }

    /// <summary>
    /// A horse of no player's goes to somebody who is no player's, a trainer or a dealer: into their own squad, else into their string; and it is theirs
    /// to keep (the tag). False when the game refuses both.
    /// </summary>
    bool TakeIn(World world, CharacterId horseId, int horseSlot, CharacterId keeperId, CharacterCold keeper, out string where)
    {
        where = "their own squad";
        if (world.SystemOf<PopulationSystem>() is not { } population || world.Squads.Find(keeper.SquadId) is not { Dead: false } own) return false;

        if (!population.Defect(world, horseId, keeper.Faction, own.Id))
        {
            var strings = StringOf(world, keeperId, keeper, own, world.Characters.Previous[horseSlot].Position);
            where = $"their string (squad {strings.Id})";
            if (!population.Defect(world, horseId, keeper.Faction, strings.Id)) return false;
        }
        world.CharacterTags.Set(horseId, ModId, KeeperPrefix + world.LastingIds.GetOrGive(keeperId).Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>
    /// The string a trainer's horses go into: the one made for them in this session, else a new squad of the trainer's faction where the horse
    /// stands, with the trainer's squad's home. The game saves it as any squad that roams on its own.
    /// </summary>
    Squad StringOf(World world, CharacterId tamerId, CharacterCold tamer, Squad own, Vector3 at)
    {
        if (_strings.TryGetValue(tamerId, out int known) && world.Squads.Find(known) is { Dead: false } there && there.Faction == tamer.Faction
            && there.Members.Any(world.Characters.IsAlive))
            return there;

        var strings = horses.Config.Trainers.Strings;
        var squad = new Squad
        {
            Id = world.Squads.NextId(), TemplateId = strings.Id, Name = strings.Name, Faction = tamer.Faction, Position = at,
            HomeCentre = own.HomeCentre, HomeRadius = MathF.Max(100, own.HomeRadius), SpawnSize = 1,
        };
        world.Squads.Add(squad);
        _strings[tamerId] = squad.Id;
        return squad;
    }

    /// <summary>
    /// Whoever of the players' stood near while the wild horse was broken in learns a little of the trade (<see cref="HorseRules.Watched"/>).
    /// </summary>
    void TeachWatchers(World world, Vector3 at, CharacterId tamer)
    {
        if (horses.Taming is not { } skill) return;

        var table = world.Characters;
        float range = HorseFormulas.Tuning.WatchRange;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { IsPlayer: true, Animal: null, Stats: { } stats } cold || !table.Previous[slot].Alive || table.IdOf(slot) == tamer) continue;
            if (CharacterFacts.Down(cold) || Vector3.Distance(table.Previous[slot].Position, at) > range) continue;

            float level = skill.Level(stats), learnt = HorseFormulas.Watched(level);
            if (learnt > level) skill.Set(stats, learnt);
        }
    }
}
