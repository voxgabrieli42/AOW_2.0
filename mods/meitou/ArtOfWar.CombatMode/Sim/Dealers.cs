// Horse dealers in the running world. Two kinds (config/horses.json "stable"): a stable in a town, whose people live in a house with the animals' sign
// and whose horses stand in the paddock beside it (Rules/HorseYard.cs: the game would have them in the house), and nomads who lead a few horses for
// sale behind their wagon, the livestock caravans among them. A dealer's horses
// are those of their squad and those they took in this session. Every horse has its own price (Rules/HorseTrade.cs), in the right-click menu and in
// the game's own "Buying Animals" window alike. A player sells by bringing the horse to a dealer; it goes into the dealer's squad, or keeps near them
// as a trainer's horses do (Sim/Trainers.cs).
// Meitou surfaces: "World hooks" (PopulationSystem.Defect), "Character tags", "Right-click menu rows", "Commands" (MeitouClient docs/modding.md);
// SquadManagement.Dismiss, DialogueSystem.JoinPlayer and OpenAnimalEditor, CharacterTrading (docs/game/animals.md "Buying animals").
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using ArtOfWar.CombatMode.Rules;
using HarmonyLib;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// One of a player's people buys a horse from a dealer or sells one to them, at the price the player was shown.
/// </summary>
public sealed record HorseDeal(CharacterId Character, CharacterId Horse, CharacterId Dealer, bool Sells, long Shown) : SimCommand;

/// <inheritdoc cref="CombatModeSetCodec"/>
sealed class HorseDealCodec : Meitou.Simulation.Network.ICommandCodec<HorseDeal>
{
    public void Write(BinaryWriter writer, HorseDeal command)
    {
        foreach (var id in (CharacterId[])[command.Character, command.Horse, command.Dealer])
        {
            writer.Write(id.Slot);
            writer.Write(id.Generation);
        }
        writer.Write(command.Sells);
        writer.Write(command.Shown);
    }

    public HorseDeal Read(BinaryReader reader, long tick)
    {
        CharacterId Id() => new(reader.ReadInt32(), reader.ReadInt32());
        return new(Id(), Id(), Id(), reader.ReadBoolean(), reader.ReadInt64()) { Tick = tick };
    }
}

partial class CombatModeSystem
{
    /// <summary>
    /// A horse is under a roof with an inside floor this near; its ground is dry with the terrain no further than that under its hooves; two stand this
    /// far apart; and one on its way to the paddock is told again after so many looks (<see cref="LookForDealers"/>).
    /// </summary>
    const float UnderRoof = 12, Dry = 12, Elbow = 30;
    const int LeadEvery = 20;

    /// <summary>A horse dealer of the loaded world, and how many horses they have.</summary>
    sealed record HorseDealer(CharacterId Leader, int Slot, DealerKind Kind, int Squad, string Name, int Has);

    readonly List<HorseDealer> _dealers = [];

    /// <summary>The dealer who has each horse for sale: their index in <see cref="_dealers"/>.</summary>
    readonly Dictionary<CharacterId, int> _forSale = [];

    /// <summary>The horses that draw a wagon.</summary>
    readonly HashSet<CharacterId> _drawing = [];

    const string WagonKey = "artofwar.combatmode.wagon";

    void ResetDealers()
    {
        _dealers.Clear();
        _forSale.Clear();
    }

    /// <summary>
    /// Twice a second, after the horses: who deals in horses here, which horses they have, and what each costs (the game's buying window asks).
    /// </summary>
    void LookForDealers(World world)
    {
        ResetDealers();
        var drawing = new HashSet<CharacterId>();
        var table = world.Characters;
        var data = world.SystemOf<PopulationSystem>()?.Data ?? horses.Population;
        foreach (var squad in world.Squads.All.OrderBy(s => s.Id))
        {
            if (squad.Dead || squad.Leader.IsNone || horses.Config.DealerOf(squad.TemplateId, data?.Db.Find(squad.TemplateId)?.BaseName, squad.Town >= 0) is not { } kind) continue;
            if (!WorldReads.Live(world, squad.Leader, out int slot) || table.Cold(slot) is not { Animal: null, IsPlayer: false } leader) continue;

            var theirs = new List<(CharacterId Id, HorseState State, CharacterCold Cold)>();
            foreach (var (id, h) in _horses.OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Generation))
            {
                if (h.Wild || _forSale.ContainsKey(id) || !WorldReads.Live(world, id, out int horseSlot) || table.Cold(horseSlot) is not { IsPlayer: false } horse) continue;
                if (horse.SquadId == squad.Id || KeeperOf(world, id) == squad.Leader) theirs.Add((id, h, horse));
            }

            // One of the string draws the wagon and is not for sale; the others are, each at its own price.
            ulong? draft = horses.Config.DrawsWagon(squad.TemplateId, squad.Town >= 0)
                ? HorseRules.DraftHorse(theirs.Where(t => t.Cold.SquadId == squad.Id && !CharacterFacts.Down(t.Cold)).Select(t => (t.State.Seed, t.Cold.Age))) : null;
            int index = _dealers.Count, has = 0;
            foreach (var (id, h, horse) in theirs)
            {
                if (h.Seed == draft)
                {
                    drawing.Add(id);
                    HorseWindow.Keep(horse);
                    continue;
                }
                _forSale[id] = index;
                has++;
                HorseWindow.Offer(horse, squad.Leader, id, HorseFormulas.Ask(h.Worth, kind), h.Profile, h.Size, h.Beauty);
            }
            _dealers.Add(new HorseDealer(squad.Leader, slot, kind, squad.Id, leader.Name is { Length: > 0 } name ? name : squad.Name ?? "", has));
            if (kind == DealerKind.Stable) KeepOutside(world, table.Previous[slot].Position, theirs);
        }
        Hitch(world, drawing);
    }

    /// <summary>
    /// A world that made a town before its stable stood there has the house now and nobody in it (<see cref="HorseYard.MovesIn"/>): the stable's people
    /// move in, as residents of the town like any other shop's. The game makes them into their house from the squad's template, as it makes a town
    /// squad afresh that was wiped out.
    /// </summary>
    void FillStable(World world, PopulationSystem population, int town)
    {
        var data = population.Data;
        var stable = horses.Config.Stable.House;
        if ((uint)town >= (uint)data.Sites.Count || data.Db.Find(stable.Id) is not { } squad) return;

        var site = data.Sites[town];
        var house = site.Buildings.FirstOrDefault(b => b.BuildingId == stable.House.Id);
        var squads = world.Platoons.All.Where(p => p.Origin == town).Select(p => p.TemplateId).Concat(world.Squads.All.Where(s => s.Town == town).Select(s => s.TemplateId));
        if (house is null || !HorseYard.MovesIn(true, stable.Id, squads)) return;

        int own = squad.GetReferences("faction").Select(f => data.FactionIndex(f.TargetStringId)).FirstOrDefault(-1);
        int id = population.SpawnPlatoon(world, own >= 0 ? own : data.FactionOfSite(town), stable.Id, town, new(house.Position.X, house.Position.Z), 0, 200);
        if (id < 0 || world.Platoons.Find(id) is not { } made) return; // no ground to stand on yet: when the town next loads

        made.Stored = new StoredSquad { Name = stable.Name, HomeBuilding = house, Pinned = true };
        made.Regenerate = true;
        made.ModSpawned = false; // they live here now: a squad a mod made travels after a load, and would have no home any more
        log($"horses: the people of the stable move in at {site.Town.Name}");
    }

    /// <summary>
    /// The horses of a stable stand outside: in the paddock beside the house, or round a house without one.
    /// </summary>
    void KeepOutside(World world, Vector3 dealer, List<(CharacterId Id, HorseState State, CharacterCold Cold)> theirs)
    {
        var walk = world.Walkability;
        var table = world.Characters;
        var house = new Vector2(dealer.X, dealer.Z);
        var yard = HorseYard.Of(horses.Yards, house);
        List<Vector2>? taken = null;
        foreach (var (id, h, horse) in theirs)
        {
            if (!WorldReads.Live(world, id, out int slot)) continue;

            var at = table.Previous[slot].Position;
            bool free = !horse.InCombat && !CharacterFacts.Down(horse) && world.Tick >= h.BoltUntil && horse.ModHold is null && RiderOf(id).IsNone;
            var step = HorseYard.Step(free, walk.InteriorNear(at, UnderRoof) is not null, yard?.Holds(new(at.X, at.Z)) == true, yard is not null);
            if (step == YardStep.Stay || (step == YardStep.Lead && (world.Tick / HorseTicks + slot) % LeadEvery != 0)) continue;

            taken ??= [.. theirs.Where(t => WorldReads.Live(world, t.Id, out _)).Select(t => WorldReads.Live(world, t.Id, out int s) ? table.Previous[s].Position : default).Select(p => new Vector2(p.X, p.Z))];
            if (FreeSpot(walk, yard?.Stalls ?? HorseYard.Round(house), taken) is not { } to) continue;

            taken.Add(new(to.X, to.Z));
            if (step == YardStep.Put) table.Place(slot, to, h.Seed % 628 / 100f);
            else world.GiveOrder(id, TaskType.MoveCusOrdered, point: to);
        }
    }

    /// <summary>
    /// The first of those spots that is dry ground under the open sky with nobody of <paramref name="taken"/> on it.
    /// </summary>
    static Vector3? FreeSpot(IWalkability walk, IEnumerable<Vector2> spots, List<Vector2> taken)
    {
        foreach (var p in spots)
        {
            if (walk.AwaitsMesh(p.X, p.Y) || taken.Any(t => Vector2.Distance(t, p) < Elbow)) continue;
            if (WalkableSpots.GroundLevel(walk, p) is not { } y || y > walk.TerrainHeight(p.X, p.Y) + Dry) continue;

            var at = new Vector3(p.X, y, p.Y);
            if (walk.InteriorNear(at, UnderRoof) is null) return at;
        }
        return null;
    }

    /// <summary>
    /// The wagons: drawn behind the horses of <paramref name="drawing"/>, and no longer behind one that stopped.
    /// </summary>
    void Hitch(World world, HashSet<CharacterId> drawing)
    {
        var wagon = horses.Config.Stable.Wagon;
        foreach (var id in _drawing.Where(d => !drawing.Contains(d)).ToList())
        {
            _drawing.Remove(id);
            if (world.Characters.TryResolveNext(id, out int slot)) world.Characters.Cold(slot)?.RemoveBoneMesh(WagonKey);
        }
        foreach (var id in drawing)
        {
            if (!_drawing.Add(id) || !WorldReads.Live(world, id, out int slot)) continue;

            world.Characters.Cold(slot)!.SetBoneMesh(new BoneMesh(WagonKey, wagon.Mesh, wagon.Bone, wagon.HitchedAt, Quaternion.Identity));
        }
    }

    /// <summary>
    /// Closes a deal, or tells the player why not (<see cref="HorseRules.NoDeal"/>).
    /// </summary>
    void Deal(World world, HorseDeal command)
    {
        if (!CombatCommandRules.Owns(world, command, command.Character)) return;
        if (!WorldReads.Live(world, command.Character, out int slot) || world.Characters.Cold(slot) is not { Animal: null, IsPlayer: true } person) return;

        long tick = world.Tick;
        var table = world.Characters;
        int index = _dealers.FindIndex(d => d.Leader == command.Dealer);
        if (!_horses.TryGetValue(command.Horse, out var h) || !WorldReads.Live(world, command.Horse, out int horseSlot) || table.Cold(horseSlot) is not { } horse)
        {
            Tell(tick, command.Character, HorseMoment.Gone, command.Horse);
            return;
        }
        if (index < 0 || !WorldReads.Live(world, command.Dealer, out int dealerSlot) || table.Cold(dealerSlot) is not { InCombat: false } dealerCold || CharacterFacts.Down(dealerCold))
        {
            Tell(tick, command.Character, HorseMoment.TooFar, command.Horse);
            return;
        }

        // A horse is sold by whom it belongs to, and bought from whom it is for sale with.
        bool mine = horse.IsPlayer && horse.Faction == person.Faction;
        if (h.Wild || command.Sells != mine || (!command.Sells && _forSale.GetValueOrDefault(command.Horse, -1) != index))
        {
            Tell(tick, command.Character, HorseMoment.NotWild, command.Horse);
            return;
        }

        var dealer = _dealers[index];
        long price = command.Sells ? HorseFormulas.Pays(h.Worth, dealer.Kind) : HorseFormulas.Ask(h.Worth, dealer.Kind);
        var (at, stands, to) = (table.Previous[slot].Position, table.Previous[horseSlot].Position, table.Previous[dealerSlot].Position);
        bool near = HorseRules.NearEnough(Vector3.Distance(at, to), Vector3.Distance(at, stands), Vector3.Distance(stands, to));
        var player = world.Players.OfCharacter(person);
        if (player is null || horses.Population is not { } population) return;
        if (HorseRules.NoDeal(near, HorseFormulas.Room(dealer.Kind, dealer.Has), player.Money, price, command.Shown, command.Sells) is { } why)
        {
            Tell(tick, command.Character, why, command.Horse);
            return;
        }

        if (command.Sells)
        {
            if (RiderOf(command.Horse) is { IsNone: false } rider) Dismount(world, rider);
            SquadManagement.Dismiss(world, player, population, command.Horse);
            if (horse.IsPlayer) return; // the game keeps the last one of a faction, and says so

            TakeIn(world, command.Horse, horseSlot, command.Dealer, dealerCold, out _);
            player.Money += price;
            Tell(tick, command.Character, HorseMoment.Sold, command.Horse, price);
            log(string.Create(CultureInfo.InvariantCulture, $"horses: c:{command.Horse.Slot}.{command.Horse.Generation} sold to {dealer.Name} for c.{price}"));
        }
        else
        {
            var seat = world.Players.Seat(command.Seat) ?? world.Players.SeatFor(person) ?? world.Player.Seat;
            if (!DialogueSystem.JoinPlayer(world, population, horseSlot, seat, person))
            {
                Tell(tick, command.Character, HorseMoment.NoPlace, command.Horse);
                return;
            }
            world.CharacterTags.Set(command.Horse, ModId, null);
            player.Money -= price;
            Tell(tick, command.Character, HorseMoment.Bought, command.Horse, price);
            world.SystemOf<DialogueSystem>()?.OpenAnimalEditor(seat.Id, command.Dealer, [command.Horse]);
            log(string.Create(CultureInfo.InvariantCulture, $"horses: c:{command.Horse.Slot}.{command.Horse.Generation} bought from {dealer.Name} for c.{price}"));
        }
        LookForDealers(world);
        _boardDue = true;
    }
}

/// <summary>
/// The game's own "Buying Animals" window, for horses: each at its own price, with what it is like, and bought as it is. The game cuts a bought animal's
/// athletics and eight more stats to a quarter; a horse keeps its own, or its speed would count for nothing.
/// </summary>
static class HorseWindow
{
    sealed class Row(CharacterId dealer, CharacterId horse, long price, (string, string)[] lines)
    {
        public readonly CharacterId Dealer = dealer, Horse = horse;
        public readonly long Price = price;
        public readonly (string, string)[] Lines = lines;
    }

    static readonly ConditionalWeakTable<CharacterCold, Row> Rows = [];

    /// <summary>Horses a dealer has and does not sell.</summary>
    static readonly ConditionalWeakTable<CharacterCold, object> Kept = [];
    static readonly AccessTools.FieldRef<StatsEnumerated[]>? Tamed = AccessTools.StaticFieldRefAccess<StatsEnumerated[]>(AccessTools.Field(typeof(CharacterTrading), "TamedStats")) is { } f ? () => ref f() : null;

    /// <summary>
    /// A horse that <paramref name="dealer"/> has for sale, and what the window shows of it.
    /// </summary>
    public static void Offer(CharacterCold cold, CharacterId dealer, CharacterId horse, long price, HorseProfile profile, float size, float beauty)
    {
        Kept.Remove(cold);
        if (Rows.TryGetValue(cold, out var known) && known.Price == price && known.Dealer == dealer && known.Horse == horse) return;

        static string N(string format, float value) => value.ToString(format, CultureInfo.InvariantCulture);
        Rows.AddOrUpdate(cold, new Row(dealer, horse, price, [("Speed:", "x" + N("0.00", profile.Speed)), ("Strength:", "x" + N("0.00", profile.Strength)),
            ("Size:", "x" + N("0.00", size)), ("Beauty:", N("0", beauty))]));
    }

    /// <summary>
    /// A horse its dealer does not sell: the one that draws their wagon.
    /// </summary>
    public static void Keep(CharacterCold cold)
    {
        Rows.Remove(cold);
        Kept.AddOrUpdate(cold, cold);
    }

    public static void Patch(Harmony harmony, Action<string> log)
    {
        void Hook(string method, string? prefix, string? postfix)
        {
            try
            {
                var target = AccessTools.Method(typeof(CharacterTrading), method) ?? throw new MissingMethodException(nameof(CharacterTrading), method);
                harmony.Patch(target, prefix is null ? null : new HarmonyMethod(typeof(HorseWindow), prefix), postfix is null ? null : new HarmonyMethod(typeof(HorseWindow), postfix));
            }
            catch (Exception e)
            {
                log($"horses: the game's buying window keeps its own way for horses ({method}: {e.Message})");
            }
        }
        Hook("AnimalPrice", null, nameof(Price));
        Hook("AnimalPanel", null, nameof(Panel));
        Hook("AnimalsForSale", null, nameof(ForSale));
        Hook("BuyAnimals", nameof(BeforeBuying), nameof(AfterBuying));
    }

    static void Price(CharacterCold c, ref long __result)
    {
        if (Rows.TryGetValue(c, out var row)) __result = row.Price;
    }

    static void Panel(CharacterCold c, ref (string, string)[] __result)
    {
        if (Rows.TryGetValue(c, out var row)) __result = row.Lines;
    }

    /// <summary>The horses a dealer took in that stand in a squad of their own are for sale as well, and one they keep is not.</summary>
    static void ForSale(World world, int seller, List<(CharacterId Id, CharacterCold Cold)> __result)
    {
        __result.RemoveAll(r => Kept.TryGetValue(r.Cold, out _));
        var table = world.Characters;
        var dealer = table.IdOf(seller);
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { Animal: not null, IsPlayer: false } cold || !table.Next[slot].Alive || !Rows.TryGetValue(cold, out var row) || row.Dealer != dealer) continue;
            if (!__result.Exists(r => r.Id == row.Horse)) __result.Add((row.Horse, cold));
        }
    }

    static void BeforeBuying(object chosen, out List<(CharacterCold Cold, StatsEnumerated Stat, float Value)> __state)
    {
        __state = [];
        if (Tamed is null || chosen is not List<(int Slot, CharacterCold Cold, long Price)> rows) return;
        foreach (var (_, cold, _) in rows)
        {
            if (cold.Stats is not { } stats || !Rows.TryGetValue(cold, out _)) continue;
            foreach (var stat in Tamed()) __state.Add((cold, stat, stats.Stored(stat)));
        }
    }

    static void AfterBuying(List<(CharacterCold Cold, StatsEnumerated Stat, float Value)> __state)
    {
        foreach (var (cold, stat, value) in __state)
        {
            if (cold.IsPlayer && cold.Stats is { } stats) stats[stat] = value;
        }
    }
}
