using System.Numerics;
using ArtOfWar.Core.Hosting;
using ArtOfWar.MeitouMod;
using Meitou.Data;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

/// <summary>
/// The Red Caravaneer in a real Meitou world with all of the game's systems, on a small invented set of game data: his records, his clothes, his
/// walk between towns, a player's trade in the game's window, trades of the people around him, his death and his return. What the real game's
/// records look like it cannot say.
/// </summary>
static class Caravaneer
{
    const string Mod = "art-of-war";

    static FcsRecord Rec(string id, FcsRecordType type, string name, Action<FcsRecord>? fill = null)
    {
        var r = new FcsRecord { StringId = id, RecordType = type, Name = name, Flags = 0x10 };
        fill?.Invoke(r);
        return r;
    }

    static FcsReference Ref(string id, int a = 0, int b = 0, int c = 0) => new(id, a, b, c);

    static FcsRecord Person(string id, string name, string race, Action<FcsRecord>? more = null) => Rec(id, FcsRecordType.Character, name, r =>
    {
        r.References["race"] = [Ref(race, 100)];
        r.Ints["combat stats"] = 10;
        more?.Invoke(r);
    });

    static FcsRecord Clothing(string id, string name, AttachSlot slot, string material, Action<FcsRecord>? more = null) => Rec(id, FcsRecordType.Armour, name, r =>
    {
        r.Ints["slot"] = (int)slot;
        r.Bools["dont colorise"] = true;
        r.References["material"] = [Ref(material, 0, 100)];
        more?.Invoke(r);
    });

    static FcsRecord Race(string id, string name) => Rec(id, FcsRecordType.Race, name, r =>
    {
        r.Ints["speed min skill"] = 70;
        r.Ints["speed max skill"] = 120;
        r.Floats["walk speed"] = 15;
        r.References["combat anatomy"] = [Ref("chest", 140, 100), Ref("left", 80, 100), Ref("right", 80, 100)];
    });

    static FcsRecord Part(string id, int type, int collapse, bool vital) => Rec(id, FcsRecordType.LocationalDamage, id, r =>
    {
        r.Ints["body part type"] = type;
        r.Ints["collapse part"] = collapse;
        r.Bools["death"] = vital;
        r.Bools["collapses"] = true;
        r.Bools["severance"] = !vital;
    });

    static FcsRecord Goal(string id, TaskType task, TaskTargetType target) => Rec(id, FcsRecordType.AiTask, task.ToString(), r =>
    {
        r.Ints["enum"] = (int)task;
        r.Ints["classification"] = (int)TaskPriority.NonUrgent;
        r.Ints["targeting"] = (int)target;
    });

    static FcsRecord Town(string id, string name) => Rec(id, FcsRecordType.Town, name, r =>
    {
        r.Ints["type"] = 2;
        r.Bools["is public"] = true;
        r.Floats["size radius"] = 300;
        r.Floats["town radius mult"] = 1;
        r.References["faction"] = [Ref("folk")];
    });

    static GameDatabase Data(bool hiveTrader)
    {
        var file = new FcsFile();
        file.Records.AddRange([
            Part("chest", 0, 1, true), Part("left", 1, 0x20, false), Part("right", 1, 0x10, false),
            Race("human", "Greenlander"), Race("prince", "Hive Prince"),
            Rec("plain", FcsRecordType.MaterialSpecsClothing, "plain"), Rec("dyed", FcsRecordType.MaterialSpecsClothing, "dyed", r => r.Filenames["color map"] = "coat_c.dds"),
            Clothing("coat", "Dustcoat", AttachSlot.Body, "dyed"), Clothing("trousers", "Samurai Clothpants", AttachSlot.Legs, "dyed"),
            Clothing("rags", "Turban", AttachSlot.Hat, "plain"), Clothing("hat", "Hiver Hat", AttachSlot.Hat, "dyed", r => r.References["races"] = [Ref("prince")]),
            Clothing("boots", "Human Boots", AttachSlot.Boots, "dyed", r => r.References["races exclude"] = [Ref("prince")]),
            Rec("cloth", FcsRecordType.Item, "Cloth", r => { r.Ints["value"] = 50; r.Ints["stackable"] = 5; r.Bools["trade item"] = true; }),
            Rec("iron", FcsRecordType.Item, "Iron", r => { r.Ints["value"] = 80; r.Ints["stackable"] = 5; r.Bools["trade item"] = true; }),
            Rec("cats", FcsRecordType.Item, "Cats", r => { r.Ints["value"] = 1; r.Ints["stackable"] = 100; r.Ints["item function"] = 14; }),
            Rec("goods", FcsRecordType.VendorList, "Goods", r => r.References["items"] = [Ref("cloth", 100)]),
            Rec("walks", FcsRecordType.AiPackage, "Wandering trader", r =>
            {
                r.Ints["signal func"] = 16;
                r.References["Leader AI Goals"] = [Ref("travel", 0, 100)];
                r.References["Squad AI Goals"] = [Ref("follow", 0, 100)];
            }),
            Goal("travel", TaskType.WanderingTrader, TaskTargetType.Specific), Goal("follow", TaskType.FollowSquadleader, TaskTargetType.Leader),
            Person("boss", "Trader Boss", "human"), Person("guard", "Caravan Guard", "human"),
            Person("civilian", "Civilian", "human", r => r.References["inventory"] = [Ref("iron", 2)]),
            Person("hero", "Hero", "human"),
            Rec("204-gamedata.base", FcsRecordType.Faction, "Nameless"), Rec("guild", FcsRecordType.Faction, "Traders Guild"), Rec("folk", FcsRecordType.Faction, "Townsfolk"),
            Rec("caravan", FcsRecordType.SquadTemplate, "Caravan", r =>
            {
                r.References["leader"] = [Ref("boss", 1)];
                r.References["squad"] = [Ref("guard", 2)];
                r.References["vendors"] = [Ref("goods", 100)];
                r.References["AI packages"] = [Ref("walks")];
                r.References["faction"] = [Ref("guild")];
            }),
            Rec("civilians", FcsRecordType.SquadTemplate, "Civilians", r => r.References["leader"] = [Ref("civilian", 1)]),
            Town("east", "Eastgate"), Town("west", "Westgate"),
        ]);
        if (hiveTrader) file.Records.Add(Person("hiver", "Hive Trader", "prince", r => r.References["clothing"] = [Ref("rags", 1, 100)]));
        var db = new GameDatabase();
        db.Apply(file, "test.mod");
        return db;
    }

    /// <summary>The data with his records in it, as the game merges what a mod's data phase gives.</summary>
    static (GameDatabase Db, List<string> Errors) WithHim(bool hiveTrader = true, CaravaneerSettings? settings = null)
    {
        var (db, errors) = (Data(hiveTrader), new List<string>());
        var file = new FcsFile();
        file.Records.AddRange(CaravaneerData.Make(db, settings ?? new(), _ => { }, errors.Add));
        db.Apply(file, "ArtOfWar.mod");
        return (db, errors);
    }

    public static void Run(Action<bool, string> check)
    {
        var (db, errors) = WithHim();
        Records(check, db, errors);
        Settings(check);
        InTheWorld(check, db);
    }

    static void Records(Action<bool, string> check, GameDatabase db, List<string> errors)
    {
        var he = db.Find(CaravaneerData.CharacterId)!;
        var clothes = he.GetReferences("clothing").Select(c => db.Find(c.TargetStringId)!).ToList();
        check(errors.Count == 0 && he.Name == "Red Caravaneer" && he.GetReferences("race").Single().TargetStringId == "prince", "caravaneer: he is a hiver, made from the game's hive trader");
        check(clothes.Select(c => c.Name).Order().SequenceEqual(["Crimson Dustcoat", "Crimson Hiver Hat", "Crimson Samurai Clothpants"]),
            $"caravaneer: he wears what takes a dye and fits his race, nothing else ({string.Join(", ", clothes.Select(c => c.Name))})");
        check(clothes.All(c => !c.GetBool("dont colorise", true) && c.GetReferences("color").Single().TargetStringId == CaravaneerData.ColourId) && db.Find(CaravaneerData.ColourId)!.GetInt("color 1") == 0xE22222,
            "caravaneer: all of it is dyed crimson");
        check(db.Find("coat")!.GetReferences("color").Count == 0 && db.Find("coat")!.GetBool("dont colorise") && db.Find("caravan")!.GetReferences("leader").Single().TargetStringId == "boss", "caravaneer: the game's own clothes and caravans stay as they were");
        check(he.GetInt("combat stats") == 60, "caravaneer: he can hold his own");

        var (other, wrong) = WithHim(hiveTrader: false);
        check(wrong.Count == 0 && other.Find(CaravaneerData.CharacterId)!.GetReferences("race").Single().TargetStringId == "prince", "caravaneer: without a hive trader to copy he is a hiver all the same");

        var bare = new GameDatabase();
        var said = new List<string>();
        check(CaravaneerData.Make(bare, new(), _ => { }, said.Add).Count == 0 && said.Count == 1, "caravaneer: where the game has no wandering traders the log says why he is not there");
    }

    static void Settings(Action<bool, string> check)
    {
        static bool Refused(string json)
        {
            try { HostSettings.Parse(json); return false; }
            catch (InvalidDataException) { return true; }
        }
        check(HostSettings.Parse("""{ "caravaneer": { "cloth": "AA0000" } }""").Caravaneer is { Cloth: "AA0000", DaysAway: 3 }, "caravaneer: settings are read");
        check(Refused("""{ "caravaneer": { "cloth": "red" } }""") && Refused("""{ "caravaneer": null }""") && Refused("""{ "caravaneer": { "dealEvery": -1 } }"""), "caravaneer: settings that make no sense are refused");
    }

    static (World World, PopulationSystem Population, CaravaneerSystem System) Start(GameDatabase db, List<string> errors)
    {
        var data = PopulationData.Create(db, [new TownPlacement("i1", "east", new Vector3(1000, 300, 2000), null), new TownPlacement("i2", "west", new Vector3(5000, 300, 2000), null)],
            new GeneratedAppearances(db, Path.GetTempPath()));
        var walk = new OpenGroundWalkability((_, _) => 300);
        var parts = StandardSystems.Build(data, walk, new StandardSystemOptions { SynchronousPaths = true });
        var system = new CaravaneerSystem(new CaravaneerSettings { DealEvery = 5, DaysAway = 2 }, Mod, _ => { }, errors.Add);
        var world = new World(new WorldSettings { Seed = 7, Threads = 1 }, walk, [.. parts.Systems, system]);
        world.Player.Faction = data.PlayerFaction;
        world.Player.Money = 5000;
        return (world, parts.Population!, system);
    }

    static Platoon? His(World world) => world.Platoons.FindByTag(Mod, CaravaneerSystem.Tag);

    static bool Until(World world, int ticks, Func<bool> done)
    {
        for (int i = 0; i < ticks && !done(); i += 15) world.RunTicks(15);
        return done();
    }

    static CharacterId Find(World world, string record)
    {
        for (int slot = 0; slot < world.Characters.HighWater; slot++)
            if (world.Characters.Cold(slot)?.RecordId == record && world.Characters.Previous[slot].Alive) return world.Characters.IdOf(slot);
        return CharacterId.None;
    }

    static int Units(IEnumerable<ItemInstance> items, string record) => items.Where(i => i.Record == record).Sum(i => i.Quantity);

    static void InTheWorld(Action<bool, string> check, GameDatabase db)
    {
        var errors = new List<string>();
        var (world, population, system) = Start(db, errors);
        world.RunTicks(30);
        var caravan = His(world);
        check(caravan is not null && world.Platoons.All.Count(p => p.TemplateId == CaravaneerData.SquadId) == 1, "caravaneer: one of him sets out");
        if (caravan is null) return;

        world.Commands.Enqueue(new FocusCommand(new Vector3(caravan.Position.X, 300, caravan.Position.Y)) { Tick = world.Tick });
        bool met = Until(world, 900, () => caravan.State == PlatoonState.Loaded && world.Squads.Find(caravan.SquadId)?.Shop?.Stock.Items.Count > 0 && !Find(world, CaravaneerData.CharacterId).IsNone);
        check(met, "caravaneer: whoever comes near meets him, with goods to sell");
        if (!met) return;

        world.RunTicks(30);
        var him = Find(world, CaravaneerData.CharacterId);
        var cold = world.Characters.Cold(him.Slot)!;
        var squad = world.Squads.Find(caravan.SquadId)!;
        var worn = cold.Inventory!.Items.Where(i => i.Record.StartsWith("aow_crimson_", StringComparison.Ordinal)).ToList();
        check(cold.Name == "Red Caravaneer" && worn.Count == 3 && worn.All(i => i.ColourId == CaravaneerData.ColourId) && ReferenceEquals(His(world), caravan), $"caravaneer: he stands there in {worn.Count} red things under his own name ({cold.Name})");

        // He walks: the game's own package for wandering traders takes him to a town, where he stays some hours.
        Vector3 Where() => world.Characters.Previous[him.Slot].Position;
        var road = Where();
        bool came = Until(world, 12000, () => squad.Ai is { } mind && mind.InTown == mind.Destination);
        world.RunTicks(60);
        var there = Where();
        world.RunTicks(300);
        check(came && Vector3.Distance(road, there) > 200 && Vector3.Distance(there, Where()) < 5, $"caravaneer: he walks to a town by himself and stays there ({squad.Ai?.CurrentClass}, {Vector3.Distance(road, there):0} units)");

        Vector2 At() => new(world.Characters.Previous[him.Slot].Position.X, world.Characters.Previous[him.Slot].Position.Z);

        // The people around him.
        world.Commands.Enqueue(new DebugSpawnSquad("civilians", At() + new Vector2(60, 0), "folk", 1) { Tick = world.Tick });
        Until(world, 90, () => !Find(world, "civilian").IsNone);
        var buyer = Find(world, "civilian");
        var theirs = world.Squads.Find(world.Characters.Cold(buyer.Slot)!.SquadId)!;
        var bag = world.Characters.Cold(buyer.Slot)!.Inventory!;
        var stock = squad.Shop!.Stock;
        theirs.Money = 1000;
        long cats = theirs.Money + squad.Money;
        int cloth = Units(stock.All(), "cloth") + Units(bag.All(), "cloth"), iron = Units(stock.All(), "iron") + Units(bag.All(), "iron");
        check(cloth > 0 && iron == 2, $"caravaneer: before they deal he has {cloth} cloth, they have {iron} iron");
        bool dealt = Until(world, 6000, () => Units(bag.All(), "cloth") > 0 && Units(stock.All(), "iron") > 0);
        check(dealt, $"caravaneer: somebody of the town buys from him ({Units(bag.All(), "cloth")} cloth) and sells to him ({Units(stock.All(), "iron")} iron)");
        check(theirs.Money + squad.Money == cats && Units(stock.All(), "cloth") + Units(bag.All(), "cloth") == cloth && Units(stock.All(), "iron") + Units(bag.All(), "iron") == iron && theirs.Money != 1000,
            $"caravaneer: nothing is made or lost in it (they went from 1000 to {theirs.Money} cats, he has {squad.Money})");

        // A player, in the game's own trade window.
        world.Commands.Enqueue(new DebugSpawn("hero", At() + new Vector2(20, 0), "player") { Tick = world.Tick });
        Until(world, 90, () => !Find(world, "hero").IsNone);
        var hero = Find(world, "hero");
        world.Commands.Enqueue(new SelectCommand([hero]) { Tick = world.Tick });
        world.Commands.Enqueue(new OpenTrade(hero, him) { Tick = world.Tick });
        bool open = Until(world, 900, () => world.Snapshot.Trade is not null);
        check(open && world.Snapshot.Trade!.Trader == him && world.Snapshot.Trade.Stock.Count > 0, $"caravaneer: a player opens the trade window with him ({world.Snapshot.Trade?.Stock.Count} goods)");
        if (open)
        {
            var good = world.Snapshot.Trade!.Stock.First(i => i.Record == "cloth");
            long purse = world.Player.Money;
            int before = Units(bag.All(), "cloth");
            world.Commands.Enqueue(new BuyItem(good.Token, 1) { Tick = world.Tick });
            world.RunTicks(2);
            check(world.Player.Money == purse - good.UnitPrice && Units(world.Characters.Cold(hero.Slot)!.Inventory!.All(), "cloth") == 1, $"caravaneer: the player buys from him for {good.UnitPrice} cats");
            world.RunTicks(900);
            check(Units(bag.All(), "cloth") == before, "caravaneer: while he deals with a player the others wait");
            world.Commands.Enqueue(new CloseTrade { Tick = world.Tick });
            world.RunTicks(2);
        }

        world.GameHours = Math.Ceiling(world.GameHours / 24) * 24 + 10;
        there = Where();
        check(Until(world, 3000, () => Vector3.Distance(there, Where()) > 200), "caravaneer: some hours later he walks on");

        // Killed, he is away for the days of the settings, and then there is one of him again.
        world.Commands.Enqueue(new DebugKill([him]) { Tick = world.Tick });
        check(Until(world, 60, () => His(world) is null), "caravaneer: killed, he is gone");
        world.GameHours += 40;
        world.RunTicks(60);
        check(His(world) is null, "caravaneer: he is not back before his days are over");

        using var save = new MemoryStream();
        system.Write(save);
        save.Position = 0;
        var again = new CaravaneerSystem(new CaravaneerSettings(), Mod, _ => { }, errors.Add);
        again.Read(save);
        var (one, two) = (new StateHasher(), new StateHasher());
        system.Hash(ref one);
        again.Hash(ref two);
        check(one.Value == two.Value, "caravaneer: a save remembers how long he is away");

        world.GameHours += 10;
        world.RunTicks(60);
        check(His(world) is not null && world.Platoons.All.Count(p => p.TemplateId == CaravaneerData.SquadId) == 1, "caravaneer: then he is back, and there is one of him");
        check(errors.Count == 0, $"caravaneer: no errors logged ({string.Join("; ", errors)})");
    }
}
