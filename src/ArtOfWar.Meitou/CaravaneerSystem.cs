using System.Numerics;
using ArtOfWar.Core.Hosting;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;
using World = Meitou.Simulation.World;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The Red Caravaneer in the game's world (docs/mechanics/TRADE.md "In the world"): one caravan of <see cref="CaravaneerData"/>'s, led by him. The game walks
/// it from town to town as it does its own wandering traders, also where nobody is near, stocks it, opens its trade window to players, saves it and
/// sends it to everybody. This system sees that there is one of him, brings him back some days after he was killed, and lets the people around him
/// trade with him, which the game's own shoppers do only at a building's counter. Serial, in the tick; a joined game has no population and does
/// nothing.
/// </summary>
/// <param name="mod">The mod's id, which names the caravan's tag.</param>
public sealed class CaravaneerSystem(CaravaneerSettings settings, string mod, Action<string> log, Action<string> logError)
    : ICharacterDeathObserver, IPlatoonObserver, IModSaveData, IStateHashed
{
    /// <summary>The tag of the caravan he leads, and of one that has lost him.</summary>
    public const string Tag = "red-caravaneer", Leaderless = "red-caravaneer:gone";

    /// <summary>Ticks between two looks; how far somebody comes from to trade, how near they deal, and how far he may move before they turn to him again.</summary>
    const int Every = 15;
    const float Round = 300, Near = 40, Strayed = 30;

    /// <summary>Units he moves between two looks from which he is on his way: nobody runs after him then, but who he passes may deal.</summary>
    const float OnHisWay = 2;

    /// <summary>Seconds somebody has to reach him, and hours between two tries to find him a place in the world.</summary>
    const double Patience = 60, Retry = 1;

    /// <summary>Of three who come, one sells and the others buy, when they can.</summary>
    const int SellsOneIn = 3;

    static readonly string[] Thanks = ["Good goods. The caravan always arrives.", "A fair price. Crimson Caravan thanks you.", "Take care of it. The road was long."];
    static readonly string[] Bought = ["I will find somebody who wants this.", "Cats for you, goods for the road."];

    /// <summary>The hour of the game from which he may be in the world (again). Saved and hashed.</summary>
    double _from;

    /// <summary>Who is on the way to him, where they were sent, and until when; the tick of the next deal.</summary>
    CharacterId _customer = CharacterId.None;
    Vector3 _sent, _was;
    long _until, _next;

    bool _told;

    public void SlowWorld(World world)
    {
        if (world.Tick % Every != 0 || world.SystemOf<PopulationSystem>() is not { } population) return;

        var caravan = world.Platoons.FindByTag(mod, Tag);
        if (caravan is null)
        {
            _customer = CharacterId.None;
            if (settings.Enabled && world.GameHours >= _from) SetOut(world, population);
            return;
        }
        if (!settings.Enabled)
        {
            population.DespawnPlatoon(world, caravan.Id);
            return;
        }
        if (caravan.Dead)
        {
            Lost(world, caravan);
            return;
        }
        if (caravan.State != PlatoonState.Loaded || world.Squads.Find(caravan.SquadId) is not { Members.Count: > 0 } squad) return;

        int slot = Him(world, squad);
        if (slot < 0)
        {
            Lost(world, caravan); // dead, or no longer of his own caravan
            return;
        }
        var cold = world.Characters.Cold(slot)!;
        if (cold.Name != settings.Name) (cold.Name, squad.Name) = (settings.Name, settings.Squad);
        if (settings.DealEvery > 0) Deal(world, squad, slot);
    }

    /// <summary>
    /// The slot of the caravaneer among the living of his squad; -1 without him. Read from the state this tick makes: on the tick his caravan
    /// loads its people are not in the last one yet.
    /// </summary>
    static int Him(World world, Squad squad)
    {
        foreach (var member in squad.Members)
            if (world.Characters.TryResolveNext(member, out int slot) && world.Characters.Cold(slot) is { RecordId: CaravaneerData.CharacterId, Medical: not { Dead: true } }) return slot;
        return -1;
    }

    // ───────────── One of him ─────────────

    /// <summary>He sets out from a town that is not at war with his faction, a different one each time.</summary>
    void SetOut(World world, PopulationSystem population)
    {
        var data = population.Data;
        if (data.Db.Find(CaravaneerData.SquadId) is not { } record) return; // the log said why when the game loaded

        _from = world.GameHours + Retry;
        int faction = record.GetReferences("faction") is [var f, ..] ? data.FactionIndex(f.TargetStringId) : -1;
        if (faction < 0)
        {
            if (!_told) logError($"{settings.Name} belongs to no faction of the game (caravaneer.factions): he stays away");
            _told = true;
            return;
        }

        var towns = data.Sites.Where(s => s.Town is { IsPublic: true, Type: TownType.Town or TownType.Village }).Where(s =>
        {
            int owner = data.FactionOfSite(s.Index);
            return owner >= 0 && !data.IsPlayerFaction(world, owner) && !data.Relations.IsHostile(faction, owner);
        }).ToList();
        if (towns.Count == 0) return;

        if (world.Platoons.FindByTag(mod, Leaderless) is { } old) population.DespawnPlatoon(world, old.Id);
        var site = towns[Rng.Int(Rng.Mix(world.Seed ^ (ulong)world.Tick), towns.Count)];
        int id = population.SpawnPlatoon(world, faction, CaravaneerData.SquadId, site.Index, new Vector2(site.Position.X, site.Position.Z), 100, 1500);
        if (id < 0 || world.Platoons.Find(id) is not { } made) return; // no ground there: from another town, an hour later

        made.ModTags[mod] = Tag;
        log($"{settings.Name} set out from {site.Town.Name} ({made.Position.X:0} {made.Position.Y:0})");
    }

    /// <summary>He is gone: what is left of his caravan goes its way, and he is back some days later.</summary>
    void Lost(World world, Platoon caravan)
    {
        if (!caravan.ModTags.TryGetValue(mod, out string? tag) || tag != Tag) return;

        caravan.ModTags[mod] = Leaderless;
        _customer = CharacterId.None;
        _from = world.GameHours + settings.DaysAway * 24;
        log($"{settings.Name} was lost: he is back in {settings.DaysAway:0.#} day(s)");
    }

    public void Died(World world, in CharacterDeath death)
    {
        if (death.Record == CaravaneerData.CharacterId && world.Platoons.Find(death.Platoon) is { } caravan) Lost(world, caravan);
    }

    public void PlatoonChanged(World world, in PlatoonNotice notice)
    {
        if (notice.Kind == PlatoonEvent.Removed && notice.Gone is PlatoonGone.LostFight or PlatoonGone.NoMembers) Lost(world, notice.Platoon);
    }

    // ───────────── The people around him ─────────────

    void Deal(World world, Squad caravan, int him)
    {
        var table = world.Characters;
        var here = table.Previous[him].Position;
        bool walks = Vector3.Distance(here, _was) > OnHisWay;
        _was = here;
        if (world.SystemOf<TradeSystem>() is not { } trades || caravan.Shop is not { } shop || !Free(table.Cold(him)!) || WithPlayer(world, trades, caravan))
        {
            _customer = CharacterId.None; // a player comes first: the window shows the goods as they were when it opened
            return;
        }

        if (!_customer.IsNone)
        {
            if (world.Tick >= _until || !table.IsAlive(_customer) || !table.TryResolveNext(_customer, out int slot) || !Free(table.Cold(slot)!))
            {
                _customer = CharacterId.None;
                return;
            }
            if (Vector3.Distance(table.Previous[slot].Position, here) > Near)
            {
                if (walks) _customer = CharacterId.None;
                else if (Vector3.Distance(_sent, here) > Strayed) Send(world, here);
                return;
            }
            _customer = CharacterId.None;
            Trade(world, trades.Market(world), caravan, shop, him, slot);
            return;
        }

        if (world.Tick < _next) return;

        _next = world.Tick + (long)(settings.DealEvery / world.TickSeconds);
        var market = trades.Market(world);
        float reach = walks ? Near : Round;
        var willing = new List<CharacterId>();
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { } cold || !table.Previous[slot].Alive || Vector3.Distance(table.Previous[slot].Position, here) > reach) continue;
            if (!Comes(world, cold, caravan) || !(Wares(market, caravan, shop, cold, world).Any() || Offers(market, caravan, shop, cold).Any())) continue;

            willing.Add(table.IdOf(slot));
        }
        if (willing.Count == 0) return;

        _customer = willing[Rng.Int(Roll(world, 1), willing.Count)];
        _until = world.Tick + (long)(Patience / world.TickSeconds);
        if (!walks) Send(world, here);
    }

    void Send(World world, Vector3 here)
    {
        _sent = here;
        world.GiveOrder(_customer, TaskType.MoveCusOrdered, point: here);
    }

    static ulong Roll(World world, ulong what) => Rng.Mix(world.Seed ^ (ulong)world.Tick << 8 ^ what);

    /// <summary>On their feet, awake, at peace and free to go where they like.</summary>
    static bool Free(CharacterCold cold) => !cold.InCombat && !cold.IsImprisoned && !CharacterFacts.TargetDown(cold);

    /// <summary>Whether somebody may come to trade: a person of no player's, no trader who would leave a shop alone, and no enemy of his.</summary>
    static bool Comes(World world, CharacterCold cold, Squad caravan)
    {
        if (cold.IsPlayer || cold.Animal is not null || cold.SquadId == caravan.Id || cold.Inventory is null || !Free(cold)) return false;
        if (world.Squads.Find(cold.SquadId) is not { Shop: null } || world.Players.Of(cold.Faction) is not null) return false;

        return world.SystemOf<PopulationSystem>() is { } population && !population.Data.Relations.IsHostile(caravan.Faction, cold.Faction);
    }

    static bool WithPlayer(World world, TradeSystem trades, Squad caravan) =>
        world.Players.Seats.Any(seat => trades.PublishTrade(world, seat) is { } open && world.Characters.TryResolveNext(open.Trader, out int slot) && world.Characters.Cold(slot)?.SquadId == caravan.Id);

    static bool IsMoney(Market market, ItemInstance item) => market.Items.Info(item.Record)?.BaseName == Market.MoneyItemName;

    /// <summary>The goods he has that somebody can pay for and carry, each with the price of one.</summary>
    static IEnumerable<(ItemInstance Item, long Price)> Wares(Market market, Squad caravan, Shop shop, CharacterCold buyer, World world)
    {
        long purse = world.Squads.Find(buyer.SquadId)?.Money ?? 0;
        foreach (var item in shop.Stock.Items)
        {
            if (item.Unique || item.Contents is not null || IsMoney(market, item)) continue; // his one-of-a-kind things and bags are kept for players

            var one = item.WithQuantity(1);
            long price = market.StackPrice(one, false, shop.Terms, caravan.Faction);
            if (price > 0 && price <= purse && buyer.Inventory!.HasRoomFor(one)) yield return (item, price);
        }
    }

    /// <summary>What somebody carries that he can pay for and take along: goods of their own, no food, nothing stolen, nothing they wear.</summary>
    static IEnumerable<(ItemInstance Item, long Price)> Offers(Market market, Squad caravan, Shop shop, CharacterCold seller)
    {
        foreach (var item in seller.Inventory!.Items)
        {
            if (item.Section != "main" || item.Type != Meitou.Data.Fcs.FcsRecordType.Item || item.Unique || item.IsFood || item.StolenFrom >= 0 || item.Contents is not null || IsMoney(market, item)) continue;

            var one = item.WithQuantity(1);
            long price = market.StackPrice(one, true, shop.Terms, seller.Faction);
            if (price > 0 && price <= caravan.Money && shop.Stock.HasRoomFor(one)) yield return (item, price);
        }
    }

    /// <summary>
    /// One thing changes hands between him and somebody of no player's, for its price: what one side loses the other gains, goods and cats alike.
    /// </summary>
    void Trade(World world, Market market, Squad caravan, Shop shop, int him, int customer)
    {
        var cold = world.Characters.Cold(customer)!;
        if (cold.Inventory is null || world.Squads.Find(cold.SquadId) is not { } squad || !Comes(world, cold, caravan)) return;

        var wares = Wares(market, caravan, shop, cold, world).ToList();
        var offers = Offers(market, caravan, shop, cold).ToList();
        bool sells = offers.Count > 0 && (wares.Count == 0 || Rng.Int(Roll(world, 2), SellsOneIn) == 0);
        var choice = sells ? offers : wares;
        if (choice.Count == 0) return;

        var (item, price) = choice[Rng.Int(Roll(world, 3), choice.Count)];
        var (from, to) = sells ? (cold.Inventory, shop.Stock) : (shop.Stock, cold.Inventory);
        if (!to.Add(item.WithQuantity(1))) return;

        from.RemoveOne(item);
        var (payer, paid) = sells ? (caravan, squad) : (squad, caravan);
        payer.Money -= price;
        paid.Money += price;

        string[] words = sells ? Bought : Thanks;
        world.SystemOf<DialogueSystem>()?.Say(world, world.Characters.IdOf(him), words[Rng.Int(Roll(world, 4), words.Length)], new SpeechOptions { OnlyWhenFree = true });
    }

    // ───────────── What the system keeps ─────────────

    public void Hash(ref StateHasher hasher) => hasher.Add(BitConverter.DoubleToInt64Bits(_from));

    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write((byte)1);
        writer.Write(_from);
    }

    public void Read(Stream stream)
    {
        (_from, _customer, _next) = (0, CharacterId.None, 0);
        try
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            if (reader.ReadByte() != 1) throw new InvalidDataException("another format");
            if (reader.ReadDouble() is var from && double.IsFinite(from)) _from = from;
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            logError($"the save does not say when {settings.Name} is back ({e.Message}): he may be at once");
        }
    }
}
