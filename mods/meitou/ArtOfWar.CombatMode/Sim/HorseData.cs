// Horses in the game data (the data phase). config/horses.json says what to make: the horse race and animal (copies of a vanilla mount, drawn with
// the pipeline's stand-in horse), its barding, wild herds that roam the biomes whose climate lets a horse live (Rules/HorseHabitat.cs: many and
// large where the grass is rich, few and small in deserts and swamps, none where the land is acid or dead), horses in the livestock caravans'
// strings, and a horse traders' squad that roams with the caravans and keeps a stable in the towns named. Every record keeps its id when the real
// art replaces the stand-in, so saves keep their horses. Meitou surfaces: "Data phase" (MeitouClient docs/modding.md), SQUAD_TEMPLATE "animals"
// (docs/game/factions-squads-towns.md), BIOME_GROUP "homeless spawns", "Buying animals" (docs/game/animals.md).
using System.Text.Json;
using System.Text.Json.Serialization;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// One record config/horses.json makes as a copy of a vanilla one.
/// </summary>
public sealed record HorseRecord
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>
    /// Names (or ids) of the record to copy, first found wins.
    /// </summary>
    public List<string> Template { get; init; } = [];

    public Dictionary<string, string> Files { get; init; } = [];
    public Dictionary<string, float> Floats { get; init; } = [];
    public Dictionary<string, int> Ints { get; init; } = [];
    public Dictionary<string, bool> Bools { get; init; } = [];

    /// <summary>
    /// What one piece is made of at a bench (empty: the bench's own materials).
    /// </summary>
    public List<Ingredient> Ingredients { get; init; } = [];

    /// <summary>
    /// Reference lists emptied on the copy (a bull's fur would not fit the horse's skeleton).
    /// </summary>
    public List<string> ClearReferences { get; init; } = [];

    /// <summary>
    /// What the copy's reference lists leave out, by the id of what they name (a bull's horns are none of a horse's).
    /// </summary>
    public Dictionary<string, List<string>> Without { get; init; } = [];
}

/// <summary>
/// An item something is made of, and how many of it one piece takes.
/// </summary>
public sealed record Ingredient
{
    public string Item { get; init; } = "";
    public float Each { get; init; } = 1;
}

/// <summary>
/// Where horses appear: a count range per squad and the age base (percent; each horse adds a random share of the squad's age spread).
/// </summary>
public sealed record HorseGroup
{
    public int Min { get; init; } = 1;
    public int Max { get; init; } = 3;
    public int AgeBase { get; init; } = 30;
}

/// <summary>
/// The wild herds: squad templates of horses only, added to the roaming spawns of the biomes where a horse can live. Three sizes, by how well
/// the land carries them (<see cref="HorseLand"/>).
/// </summary>
public sealed record HorseHerd
{
    /// <summary>
    /// The herd of a land with some horses. Those of lands with few and with many are this id with "_few" and "_many".
    /// </summary>
    public string Id { get; init; } = "aow_wild_horse_herd";
    public string Name { get; init; } = "Wild Horses";
    public HorseGroup Horses { get; init; } = new() { Min = 3, Max = 7, AgeBase = 10 };

    /// <summary>
    /// The herds of a poor land and of a rich one.
    /// </summary>
    public HorseGroup Few { get; init; } = new() { Min = 2, Max = 4, AgeBase = 10 };
    public HorseGroup Many { get; init; } = new() { Min = 5, Max = 10, AgeBase = 10 };

    public float AgeRandom { get; init; } = 1.2f;

    /// <summary>
    /// The share of a land's roaming squads that are herds where the land is best (suitability 1); a poorer land has fewer in proportion
    /// (<see cref="HorseHabitat.Share"/>).
    /// </summary>
    public float ShareAtBest { get; init; } = 0.3f;

    /// <summary>
    /// Biome group names (any case) where horses live whatever the climate says: at least some.
    /// </summary>
    public List<string> Biomes { get; init; } = [];

    /// <summary>
    /// Biome group names (any case) where no horse lives, whatever the climate says.
    /// </summary>
    public List<string> Never { get; init; } = [];

    /// <summary>
    /// For a biome whose data says nothing of its climate: one whose roaming spawns already hold a squad with one of these animals (name
    /// contains, any case) carries horses as a middling land does (<see cref="HabitatTuning.Unknown"/>): where cattle graze, horses can.
    /// </summary>
    public List<string> BesideAnimals { get; init; } = [];

    /// <summary>
    /// The squad template of a land's herds.
    /// </summary>
    public string IdFor(HorseLand land) => land switch { HorseLand.Few => Id + "_few", HorseLand.Many => Id + "_many", _ => Id };

    public HorseGroup GroupFor(HorseLand land) => land switch { HorseLand.Few => Few, HorseLand.Many => Many, _ => Horses };

    /// <summary>
    /// Whether a squad template is one of the wild herds.
    /// </summary>
    public bool IsHerd(string? template) => Id.Length > 0 && template is not null && (template == Id || template == Id + "_few" || template == Id + "_many");
}

/// <summary>
/// Livestock caravans: existing squads that get horses in their animal strings (sold through their trader's "Buying animals" window).
/// </summary>
public sealed record HorseTraders
{
    public List<string> AddTo { get; init; } = [];
    public HorseGroup Horses { get; init; } = new();
}

/// <summary>
/// A stable with its house: a copy of a shop that sells animals in a town, whose people live in a house with the animals' sign and whose animals stand
/// outside. It keeps more horses than nomads lead. Beside the towns of <see cref="Towns"/> the mod's level data (leveldata/, made by
/// tools/meitou/Stables) puts up a house of its own kind for it, with a paddock, an awning and a feeder; in those of <see cref="SwampTowns"/> it moves
/// into one of the town's swamp houses.
/// </summary>
public sealed record StableHouse
{
    public string Id { get; init; } = "aow_horse_stable";
    public string SwampId { get; init; } = "aow_horse_stable_swamp";
    public string Name { get; init; } = "Horse Stable";
    public List<string> Template { get; init; } = ["63750-rebirth.mod", "Town Merchant Nomad shop"];

    /// <summary>
    /// The schedule its people keep (an AI package by id or name): the game's own shops', behind the counter by day and in bed at night. Empty: the
    /// template's, which gives its keeper a bedtime and nothing else, so that they never get up again.
    /// </summary>
    public List<string> Hours { get; init; } = [];

    /// <summary>
    /// The kind of house the level data puts up: a storm house under another name, which the stable's people choose before any other house.
    /// Who else lives in the town takes what is left.
    /// </summary>
    public HorseRecord House { get; init; } = new() { Id = "aow_stable_house", Name = "Horse Stable", Template = ["3384-TwoStorey.mod", "Storm House"] };

    public List<string> Towns { get; init; } = [];
    public List<string> SwampTowns { get; init; } = [];
    public HorseGroup Horses { get; init; } = new() { Min = 4, Max = 8, AgeBase = 30 };
    public float AgeRandom { get; init; } = 0.9f;
}

/// <summary>
/// The horse traders: nomads who lead a few horses for sale, a copy of a livestock caravan, roaming where that caravan roams; and the stables they keep
/// in the towns named, each with a house (<see cref="House"/>).
/// </summary>
public sealed record HorseStable
{
    /// <summary>
    /// The stable of a town. Where no house is free for it, the town keeps the horse traders without one, as before.
    /// </summary>
    public StableHouse House { get; init; } = new();

    public string Id { get; init; } = "aow_horse_traders";
    public string Name { get; init; } = "Horse Traders";
    public List<string> Template { get; init; } = [];
    public HorseGroup Horses { get; init; } = new() { Min = 3, Max = 6, AgeBase = 30 };
    public float AgeRandom { get; init; } = 0.9f;

    /// <summary>
    /// Town names (any case) that keep the horse traders as residents: the stables.
    /// </summary>
    public List<string> Towns { get; init; } = [];

    /// <summary>
    /// Who leads the nomads, on the road and in their camp, and who keeps a town's stable: the game's animal traders by a name of their own.
    /// </summary>
    public HorseRecord Trader { get; init; } = new() { Id = "aow_horse_trader", Name = "Horse Trader", Template = ["63538-rebirth.mod", "Nomad Animal Trader"] };
    public HorseRecord Dealer { get; init; } = new() { Id = "aow_horse_dealer", Name = "Horse Dealer", Template = ["63752-rebirth.mod", "Nomad Animal Trader Town"] };

    /// <summary>
    /// The goods a stable, a camp and a caravan of horse traders have beside their horses.
    /// </summary>
    public HorseGoods Goods { get; init; } = new();

    public HorseCamp Camp { get; init; } = new();
    public HorseWagon Wagon { get; init; } = new();
}

/// <summary>
/// What horse dealers sell beside horses: saddles and barding, the blueprints to make them, and what they are made of. Each weight is how often it
/// turns up in the stock against the others.
/// </summary>
public sealed record HorseGoods
{
    public string Id { get; init; } = "aow_horse_goods";
    public string Name { get; init; } = "Horse goods";
    public int Saddle { get; init; } = 60;
    public int Barding { get; init; } = 15;
    public int SaddleBlueprint { get; init; } = 100;
    public int BardingBlueprint { get; init; } = 40;
    public int Materials { get; init; } = 70;

    /// <summary>
    /// How much stock a stable, a camp and a caravan fill up with (the game's "vendors fill total amount"; the caravan they are a copy of has 200).
    /// </summary>
    public int InAStable { get; init; } = 24;
    public int InACamp { get; init; } = 30;
    public int OnTheRoad { get; init; } = 200;
}

/// <summary>
/// The horse traders' camp: a place of its own in the wilds, as the game's goat herders have, with tents, a fire, an awning for the horses and the
/// wagon. The game puts camps up when a world is made.
/// </summary>
public sealed record HorseCamp
{
    public bool Enabled { get; init; } = true;
    public string Id { get; init; } = "aow_horse_camp";
    public string SquadId { get; init; } = "aow_horse_camp_traders";
    public string Name { get; init; } = "Horse Traders' Camp";
    public List<string> Template { get; init; } = ["42096-rebirth.mod", "Goat Herder's Camp"];
    public List<string> SquadTemplate { get; init; } = ["62843-rebirth.mod", "goat herder camp"];
    public HorseGroup Horses { get; init; } = new() { Min = 2, Max = 5, AgeBase = 30 };

    /// <summary>
    /// The share of a land's camps and nests that are horse traders', where horses live well, and where few do.
    /// </summary>
    public float Share { get; init; } = 0.08f;
    public float ShareWhereFew { get; init; } = 0.04f;
}

/// <summary>
/// The nomads' wagon: a mesh of this mod's. In a camp it stands as a building's piece; on the road one of the caravan's horses draws it.
/// </summary>
public sealed record HorseWagon
{
    /// <summary>The mesh drawn behind a horse, whose origin is the ground under the horse (empty: no wagon on the road).</summary>
    public string Mesh { get; init; } = "aow_horse_wagon.mesh";

    /// <summary>The mesh that stands in a camp, its origin under its own middle (empty: none).</summary>
    public string CampMesh { get; init; } = "aow_horse_wagon_camp.mesh";

    public string BuildingId { get; init; } = "aow_horse_wagon";

    /// <summary>The bone it is hitched to, and where the ground under the horse lies in that bone's frame.</summary>
    public string Bone { get; init; } = "Bip01";
    public float[] Offset { get; init; } = [0, -12, 0.5f];

    public System.Numerics.Vector3 HitchedAt => Offset.Length >= 3 ? new(Offset[0], Offset[1], Offset[2]) : default;
}

/// <summary>
/// Horses at war: the game's armies (its squad templates marked "roaming military") take war horses along, a share of their people by how well
/// horses live where the army roams. An army of the rich grasslands has a horse for every two, one of the deserts a few, one of a land where no
/// horse lives none.
/// </summary>
public sealed record HorseArmies
{
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Horses for each person of an army, by the land it is of.
    /// </summary>
    public float Many { get; init; } = 0.5f;
    public float Some { get; init; } = 0.3f;
    public float Few { get; init; } = 0.15f;

    /// <summary>
    /// The age base of an army's horses (percent): grown ones.
    /// </summary>
    public int AgeBase { get; init; } = 60;

    /// <summary>
    /// Factions (names, any case) whose armies take no horses: those who do not ride.
    /// </summary>
    public List<string> Never { get; init; } = ["Fogmen", "Western Hive", "Southern Hive", "Skeletons"];

    /// <summary>
    /// Where a people is from, for a faction none of whose armies roams a biome of its own in the game's data: "many", "some", "few" or "none".
    /// </summary>
    public Dictionary<string, string> From { get; init; } = [];

    /// <summary>
    /// The land of an army of a faction whose armies' land nothing says.
    /// </summary>
    public string Else { get; init; } = "few";

    /// <summary>
    /// How many horses an army of <paramref name="minPeople"/> to <paramref name="maxPeople"/> takes, at least and at most.
    /// </summary>
    public (int Min, int Max) Horses(int minPeople, int maxPeople, HorseLand land)
    {
        float share = land switch { HorseLand.Many => Many, HorseLand.Some => Some, HorseLand.Few => Few, _ => 0 };
        if (!(share > 0) || maxPeople <= 0) return (0, 0);

        int min = (int)MathF.Round(Math.Max(0, minPeople) * share, MidpointRounding.AwayFromZero);
        int max = (int)MathF.Round(maxPeople * share, MidpointRounding.AwayFromZero);
        return (min, Math.Max(min, max));
    }

    /// <summary>
    /// Whether the armies of that faction ride. A squad of no faction is whoever puts it there's: left alone.
    /// </summary>
    public bool Rides(string? faction) => !string.IsNullOrEmpty(faction) && !Never.Contains(faction, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether an army takes the road, and so war horses: one that <paramref name="roams"/> a biome, or that no town keeps (a force sent
    /// against somebody). A garrison, a headquarters or a watchtower stays where it is and has none.
    /// </summary>
    public static bool TakesTheRoad(bool roams, bool ofATown) => roams || !ofATown;

    /// <summary>
    /// The best of some lands; null of none.
    /// </summary>
    public static HorseLand? Best(IEnumerable<HorseLand> lands)
    {
        HorseLand? best = null;
        foreach (var land in lands)
        {
            if (best is null || land > best) best = land;
        }
        return best;
    }

    /// <summary>
    /// The land an army is of: the best it roams itself (<paramref name="own"/>), else the best the faction's <paramref name="others"/> roam,
    /// else where the config says the people is from, else <see cref="Else"/>.
    /// </summary>
    public HorseLand LandOf(string faction, HorseLand? own, HorseLand? others)
    {
        if (own is { } o) return o;
        if (others is { } f) return f;

        string word = From.FirstOrDefault(p => string.Equals(p.Key, faction, StringComparison.OrdinalIgnoreCase)).Value ?? Else;
        return Enum.TryParse<HorseLand>(word, ignoreCase: true, out var land) ? land : HorseLand.Few;
    }
}

/// <summary>
/// The horse trainers: whose trade it is among those who are no player's, the lone trainer a nation's own stands as in its town, and the strings
/// of horses they break in.
/// </summary>
public sealed record HorseTrainers
{
    /// <summary>
    /// The squad of one who is a horse trainer and nothing else: a copy of a lone civilian. Another mod puts it where a trainer should stand
    /// (the Art of War mod, for each nation's own, in the nation's town and faction).
    /// </summary>
    public HorseRecord Trainer { get; init; } = new() { Id = "aow_horse_trainer", Name = "Horse Trainer", Template = ["1122-gamedata.base", "Civilian solo"] };

    /// <summary>
    /// The squad the horses a trainer broke in stand in when the trainer's own squad takes no newcomer: theirs, beside them.
    /// </summary>
    public HorseRecord Strings { get; init; } = new() { Id = "aow_faction_horses", Name = "Horses" };

    /// <summary>
    /// More squad templates whose leader has the trade, beside the lone trainer's and the horse traders'.
    /// </summary>
    public List<string> Squads { get; init; } = [];

    /// <summary>
    /// Whether the towns keep a trainer of their own: one lone Horse Trainer of the town's faction in every town or village of a people that
    /// rides, on land that carries horses. They break in the wild horses that come near, for the town's faction.
    /// </summary>
    public bool InTowns { get; init; } = true;

    /// <summary>
    /// Whether a place keeps a trainer: a <paramref name="town"/> (no camp, ruin or nest) on land where horses live, of a faction that
    /// <paramref name="rides"/> and is no player's (<paramref name="players"/>: a player's people are their town's trainers).
    /// </summary>
    public bool KeepsAt(bool town, HorseLand land, bool rides, bool players) => InTowns && town && land != HorseLand.None && rides && !players;

    /// <summary>
    /// The tag of the squad that is a town's trainer: the town's name and where it stands, to the unit.
    /// </summary>
    public static string TownTag(string town, float x, float z) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"trainer:{town}@{MathF.Round(x):0}.{MathF.Round(z):0}");
}

/// <summary>
/// Taming a wild horse: what the horse shows while somebody rides it out.
/// </summary>
public sealed record HorseTamingShow
{
    /// <summary>
    /// The clips of the horse's skeleton it plays one after the other while it bucks (none: it only jumps about).
    /// </summary>
    public List<string> BuckClips { get; init; } = ["attack2", "attack1"];
}

/// <summary>
/// config/horses.json.
/// </summary>
public sealed record HorseConfig
{
    public HorseRecord Race { get; init; } = new();
    public HorseRecord Animal { get; init; } = new();
    public HorseRecord Barding { get; init; } = new();

    /// <summary>
    /// The riding saddle: what a tamed horse needs to be ridden, worn as its pack.
    /// </summary>
    public HorseRecord Saddle { get; init; } = new();

    /// <summary>
    /// The same horse in barding: an army's. The plain one of <see cref="Animal"/> wears nothing.
    /// </summary>
    public string ArmouredId { get; init; } = "aow_warhorse_armoured";

    /// <summary>
    /// The benches (BUILDING_FUNCTIONALITY ids or names) that make saddles and barding, once their blueprint is known.
    /// </summary>
    public List<string> Benches { get; init; } = ["2219-gamedata.base", "armour leather"];
    public HorseHerd Herd { get; init; } = new();
    public HorseTraders Traders { get; init; } = new();
    public HorseStable Stable { get; init; } = new();
    public HorseTrainers Trainers { get; init; } = new();
    public HorseArmies Armies { get; init; } = new();
    public HorseTamingShow Taming { get; init; } = new();
    public HorseTuning Tuning { get; init; } = new();

    /// <summary>
    /// Where horses can live (Rules/HorseHabitat.cs).
    /// </summary>
    public HabitatTuning Habitat { get; init; } = new();

    /// <summary>
    /// Wildlife's faction, which the herd belongs to.
    /// </summary>
    public string WildFaction { get; init; } = "3943-gamedata.base";

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static HorseConfig Load(string path, Action<string>? log = null)
    {
        if (!File.Exists(path)) return new();
        try
        {
            return JsonSerializer.Deserialize<HorseConfig>(File.ReadAllText(path), Json) ?? new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"horses {Path.GetFileName(path)} not read ({e.Message}); horses use the defaults and no horse records are made");
            return new() { Race = new() };
        }
    }

    /// <summary>
    /// Whether a race name is a horse's (the race this file makes).
    /// </summary>
    public bool IsHorseRace(string? raceName) =>
        !string.IsNullOrEmpty(raceName) && Race.Name.Length > 0 && string.Equals(raceName, Race.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the leader of a squad of that template has the horse trainer's trade: the lone trainer, the horse traders, and those the config
    /// names.
    /// </summary>
    public bool IsTradeSquad(string? template) =>
        template is { Length: > 0 } && (template == Trainers.Trainer.Id || IsHorseDealers(template) || Trainers.Squads.Contains(template));

    bool IsHorseDealers(string template) =>
        template == Stable.Id || template == Stable.House.Id || template == Stable.House.SwampId || template == Stable.Camp.SquadId;

    /// <summary>
    /// What kind of horse dealer the leader of a squad of that template, called <paramref name="name"/>, is: a stable when it lives
    /// <paramref name="inTown"/>, nomads on the road, a livestock caravan among them; null for anybody else.
    /// </summary>
    public DealerKind? DealerOf(string? template, string? name, bool inTown) => SquadKind(template, name) switch
    {
        "stable" => inTown && template != Stable.Camp.SquadId ? DealerKind.Stable : DealerKind.Nomads,
        "caravan" => DealerKind.Nomads,
        _ => null,
    };

    /// <summary>
    /// Whether one of that squad's horses draws the wagon: the horse traders on the road have it. In a camp it stands beside the tents.
    /// </summary>
    public bool DrawsWagon(string? template, bool inTown) => !inTown && template is { Length: > 0 } && template == Stable.Id && Stable.Wagon.Mesh.Length > 0;

    /// <summary>
    /// What a horse that wears that item on its back is saddled with.
    /// </summary>
    public SaddleKind SaddleOf(string? item) =>
        string.IsNullOrEmpty(item) ? SaddleKind.None : item == Saddle.Id ? SaddleKind.Plain : item == Barding.Id ? SaddleKind.War : SaddleKind.None;

    /// <summary>
    /// Whether the horses of a squad of that template come saddled: an army's do; a wild one's, a dealer's and a trainer's come bare.
    /// </summary>
    public bool ComesSaddled(string? template, string? name) => SquadKind(template, name) is null;

    /// <summary>
    /// What a squad of that template, called <paramref name="name"/>, has to do with horses: "wild" a wild herd, "stable" the horse traders,
    /// "caravan" a livestock caravan that leads horses for sale, "trainer" a lone horse trainer, "string" the horses a trainer broke in; null
    /// any other squad.
    /// </summary>
    public string? SquadKind(string? template, string? name)
    {
        if (Herd.IsHerd(template)) return "wild";
        if (template is { Length: > 0 } && IsHorseDealers(template)) return "stable";
        if (template is { Length: > 0 } && template == Trainers.Trainer.Id) return "trainer";
        if (template is { Length: > 0 } && template == Trainers.Strings.Id) return "string";
        return Traders.AddTo.Any(t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase) || t == template) ? "caravan" : null;
    }

    #region Where horses live

    /// <summary>
    /// How horses do in a biome group called <paramref name="name"/>: by its <paramref name="climate"/> (<see cref="HorseHabitat"/>); where the
    /// data says nothing of it, as a middling land when <paramref name="cattle"/> already roam there; never in a biome of
    /// <see cref="HorseHerd.Never"/>, and at least some in one of <see cref="HorseHerd.Biomes"/>. <paramref name="others"/> are the weights of its
    /// roaming squads that are no herds.
    /// </summary>
    public HorseBiome Judge(string id, string name, BiomeClimate? climate, bool cattle, IReadOnlyList<int> others, float spawnAmount)
    {
        float suitability = climate is { } c ? HorseHabitat.Suitability(c, Habitat) : cattle ? Habitat.Unknown : 0;
        if (Herd.Biomes.Contains(name, StringComparer.OrdinalIgnoreCase)) suitability = MathF.Max(suitability, Habitat.Some);
        if (Herd.Never.Contains(name, StringComparer.OrdinalIgnoreCase)) suitability = 0;

        int sum = others.Sum(w => Math.Max(0, w));
        int weight = HorseHabitat.Weight(suitability, sum, Herd.ShareAtBest, Habitat);
        return new HorseBiome(id, name, climate, suitability, HorseHabitat.Land(suitability, Habitat), weight, sum + weight, spawnAmount);
    }

    /// <summary>
    /// What the game's data says of a biome group's climate: its resources' ground and water, whether its ground and water are acid, and the
    /// weathers of its seasons. Null when it names no resources: the data says nothing of what grows there.
    /// </summary>
    public static BiomeClimate? ClimateOf(GameDatabase db, GameRecord biome)
    {
        var resources = biome.GetReferences("resources").Select(r => db.Find(r.TargetStringId)).FirstOrDefault(r => r is not null);
        if (resources is null) return null;

        var weathers = biome.GetReferences("seasons").SelectMany(s => db.Find(s.TargetStringId)?.GetReferences("weathers") ?? [])
            .Select(w => db.Find(w.TargetStringId)).Where(w => w is not null).Select(w => (w!.GetInt("affect type"), w.GetFloat("affect strength")));
        return HorseHabitat.Climate(resources.GetFloat("green"), resources.GetFloat("arid"), resources.GetFloat("swamp"), resources.GetFloat("water mult"),
            biome.GetFloat("acidic ground"), biome.GetFloat("acidic water"), weathers);
    }

    /// <summary>
    /// How horses do in a biome group of the game's data (<see cref="Judge"/>).
    /// </summary>
    public HorseBiome BiomeOf(GameDatabase db, GameRecord biome)
    {
        var spawns = biome.GetReferences("homeless spawns").Where(s => !Herd.IsHerd(s.TargetStringId)).ToList();
        return Judge(biome.StringId, biome.BaseName, ClimateOf(db, biome), spawns.Any(s => HasAnimal(db, s.TargetStringId, Herd.BesideAnimals)),
            [.. spawns.Select(s => s.Values.Value0)], biome.GetFloat("homeless spawn amount", 1));
    }

    /// <summary>
    /// Every biome group of the game's data, in the game's order.
    /// </summary>
    public IEnumerable<HorseBiome> Biomes(GameDatabase db) => db.OfTypeInGameOrder(FcsRecordType.BiomeGroup).Select(b => BiomeOf(db, b));

    #endregion

    #region Data phase

    /// <summary>
    /// Adds the horse records and spreads horses through the world's spawns (the data phase).
    /// </summary>
    public void AddTo(ModDataContext data)
    {
        if (Race.Id.Length == 0 || Animal.Id.Length == 0)
        {
            data.Log("horses: no race or animal id in horses.json, no horses made");
            return;
        }

        var race = Make(data, Race, FcsRecordType.Race);
        MakeMaterials(data);
        var barding = Barding.Id.Length > 0 ? Make(data, Barding, FcsRecordType.Container) : null;
        var saddle = Saddle.Id.Length > 0 ? Make(data, Saddle, FcsRecordType.Container) : null;
        // The copy is cut for the animal it was copied from (its "races" are the bull's): a horse wears a horse's barding, so that the one a horse
        // carries fits again when a save loads (the game checks who may wear what then, and left a bull's pack out of a horse's save).
        foreach (var (gear, spec) in ((FcsRecord?, HorseRecord)[])[(barding, Barding), (saddle, Saddle)])
        {
            if (gear is null) continue;

            gear.References["races"] = [new FcsReference(Race.Id, 0, 0, 0)];
            gear.References["material"] = [new FcsReference(GearMaterial, 0, 0, 0)]; // the stand-ins are coloured by their own palette
            if (spec.Ingredients.Count > 0) gear.References["ingredients"] = [.. spec.Ingredients.Select(i => new FcsReference(i.Item, (int)MathF.Round(i.Each * 100), 0, 0))];
        }
        // Two horses: the plain one wears nothing, and an army's wears its barding.
        foreach (string id in (string[])[Animal.Id, ArmouredId])
        {
            if (id.Length == 0 || Make(data, Animal with { Id = id }, FcsRecordType.AnimalCharacter) is not { } animal) continue;

            animal.References["race"] = [new FcsReference(Race.Id, 0, 0, 0)];
            animal.References["backpack"] = id == ArmouredId && (barding is not null || data.Data.Find(Barding.Id) is not null) ? [new FcsReference(Barding.Id, 0, 0, 0)] : [];
        }
        if (race is null && data.Data.Find(Race.Id) is null)
        {
            data.LogError($"horses: no {Race.Id} race (no template found), no horses spawn");
            return;
        }

        MakeHerd(data);
        AddToTraders(data);
        MakeGoods(data);
        MakeStable(data);
        MakeCamp(data);
        MakeTrainers(data);
        AddToArmies(data);
    }

    /// <summary>
    /// The game's armies take war horses along (<see cref="HorseArmies"/>): each squad template marked "roaming military", of a faction that
    /// rides, gets horses among its animals by its people and by the best horse land of the biomes it roams.
    /// </summary>
    void AddToArmies(ModDataContext data)
    {
        if (!Armies.Enabled) return;

        var landOf = Biomes(data.Data).ToDictionary(b => b.Id, b => b.Land);
        var biomes = data.Data.OfTypeInGameOrder(FcsRecordType.BiomeGroup).ToList();
        HorseLand? Roams(string template) =>
            HorseArmies.Best(biomes.Where(b => b.GetReferences("homeless spawns").Any(s => s.TargetStringId == template)).Select(b => landOf.GetValueOrDefault(b.StringId)));

        var towns = data.Data.OfTypeInGameOrder(FcsRecordType.Town).ToList();
        bool OfATown(string template) => towns.Any(town => town.ReferenceLists.Any(list => town.GetReferences(list).Any(r => r.TargetStringId == template)));

        var armies = new List<(GameRecord Squad, string Faction, HorseLand? Own)>();
        int stay = 0;
        foreach (var squad in data.Data.OfTypeInGameOrder(FcsRecordType.SquadTemplate))
        {
            if (!squad.GetBool("roaming military")) continue;

            string? faction = squad.GetReferences("faction").Select(f => data.Data.Find(f.TargetStringId)?.BaseName).FirstOrDefault(n => n is not null);
            if (!Armies.Rides(faction)) continue;
            if (new[] { "animals", "animals2" }.Any(list => squad.GetReferences(list).Any(a => a.TargetStringId == Animal.Id || a.TargetStringId == ArmouredId))) continue;

            var own = Roams(squad.StringId);
            if (!HorseArmies.TakesTheRoad(own is not null, OfATown(squad.StringId)))
            {
                stay++; // a garrison, a headquarters, a watchtower
                continue;
            }
            armies.Add((squad, faction!, own));
        }

        var ofFaction = armies.GroupBy(a => a.Faction, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => HorseArmies.Best(g.Where(a => a.Own is not null).Select(a => a.Own!.Value)), StringComparer.OrdinalIgnoreCase);
        var counts = new SortedDictionary<HorseLand, int>();
        foreach (var (squad, faction, own) in armies)
        {
            int min = 0, max = 0;
            foreach (string list in (string[])["leader", "squad", "squad2"])
            {
                foreach (var who in squad.GetReferences(list))
                {
                    int least = Math.Max(list == "leader" ? 1 : 0, who.Values.Value0);
                    min += least;
                    max += Math.Max(least, who.Values.Value1);
                }
            }
            var land = Armies.LandOf(faction, own, ofFaction.GetValueOrDefault(faction));
            var (fewest, most) = Armies.Horses(min, max, land);
            counts[land] = counts.GetValueOrDefault(land) + 1;
            if (most <= 0) continue;

            data.Edit(squad.StringId).References["animals"] = [new FcsReference(ArmouredId.Length > 0 ? ArmouredId : Animal.Id, fewest, most, Armies.AgeBase)];
        }
        data.Log($"horses: {armies.Count} army squad(s) take war horses by the land they are of: a horse for every two people in {counts.GetValueOrDefault(HorseLand.Many)} (rich land), "
            + $"about one for three in {counts.GetValueOrDefault(HorseLand.Some)}, one for seven in {counts.GetValueOrDefault(HorseLand.Few)}, none in {counts.GetValueOrDefault(HorseLand.None)}; "
            + $"{stay} that a town keeps (garrisons, headquarters) take none");
    }

    /// <summary>
    /// The lone horse trainer's squad (a copy of a lone civilian's, so whoever stands as one is somebody of the faction it is put in) and the
    /// squad of the strings: no members of its own, for the game makes none of it; a trainer's horses are put in one.
    /// </summary>
    void MakeTrainers(ModDataContext data)
    {
        var lone = Trainers.Trainer;
        if (lone.Id.Length > 0 && data.Data.Find(lone.Id) is null)
        {
            if (Pick(data, lone.Template, FcsRecordType.SquadTemplate) is { } template)
            {
                Copy(template, data.Add(lone.Id, FcsRecordType.SquadTemplate, lone.Name.Length > 0 ? lone.Name : "Horse Trainer"));
                data.Log($"horses: {lone.Id} \"{lone.Name}\" made from {template}: the squad a horse trainer stands as");
            }
            else data.Log($"horses: no squad to copy for {lone.Id} ({string.Join(", ", lone.Template)}), no lone horse trainers");
        }

        var strings = Trainers.Strings;
        if (strings.Id.Length > 0 && data.Data.Find(strings.Id) is null)
        {
            var record = data.Add(strings.Id, FcsRecordType.SquadTemplate, strings.Name.Length > 0 ? strings.Name : "Horses");
            record.Floats["animal age random"] = 0;
        }
    }

    /// <summary>
    /// A copy of the first template found, under the record's id, with its files and floats laid over; null when the id exists already (a data
    /// mod made the real one) or nothing could be copied.
    /// </summary>
    static FcsRecord? Make(ModDataContext data, HorseRecord spec, FcsRecordType type)
    {
        if (data.Data.Find(spec.Id) is not null)
        {
            data.Log($"horses: {spec.Id} already in the game data, left as it is");
            return null;
        }
        var template = Pick(data, spec.Template, type);
        if (template is null)
        {
            data.Log($"horses: no template for {spec.Id} ({string.Join(", ", spec.Template)}), not made");
            return null;
        }

        var record = data.Add(spec.Id, type, spec.Name.Length > 0 ? spec.Name : template.BaseName);
        Copy(template, record);
        foreach (string list in spec.ClearReferences) record.References[list] = [];
        foreach (var (list, ids) in spec.Without) record.References[list] = [.. template.GetReferences(list).Where(r => !ids.Contains(r.TargetStringId)).Select(Copy)];
        if (spec.Description.Length > 0) record.Strings["description"] = spec.Description;
        foreach (var (key, path) in spec.Files) record.Filenames[key] = path;
        foreach (var (key, value) in spec.Floats) record.Floats[key] = value;
        foreach (var (key, value) in spec.Ints) record.Ints[key] = value;
        foreach (var (key, value) in spec.Bools) record.Bools[key] = value;
        data.Log($"horses: {spec.Id} \"{record.Name}\" made from {template}");
        return record;
    }

    void MakeHerd(ModDataContext data)
    {
        if (Herd.Id.Length == 0 || data.Data.Find(Herd.Id) is not null) return;

        var lands = new SortedDictionary<HorseLand, int>();
        foreach (var horses in Biomes(data.Data).ToList())
        {
            if (horses.Land == HorseLand.None) continue;

            if (!lands.ContainsKey(horses.Land))
            {
                var herd = data.Add(Herd.IdFor(horses.Land), FcsRecordType.SquadTemplate, Herd.Name);
                herd.References["faction"] = [new FcsReference(WildFaction, 0, 0, 0)];
                herd.References["animals"] = [Entry(Herd.GroupFor(horses.Land))];
                herd.Floats["animal age random"] = Herd.AgeRandom;
            }
            data.Edit(horses.Id).References["homeless spawns"] = [new FcsReference(Herd.IdFor(horses.Land), horses.HerdWeight, 0, 0)];
            lands[horses.Land] = lands.GetValueOrDefault(horses.Land) + 1;
        }
        data.Log($"horses: wild herds roam {lands.Values.Sum()} biome group(s) by their climate: many in {lands.GetValueOrDefault(HorseLand.Many)}, some in "
            + $"{lands.GetValueOrDefault(HorseLand.Some)}, few in {lands.GetValueOrDefault(HorseLand.Few)}");
    }

    void AddToTraders(ModDataContext data)
    {
        int traders = 0;
        foreach (string name in Traders.AddTo)
        {
            foreach (var template in Named(data, name, FcsRecordType.SquadTemplate))
            {
                data.Edit(template.StringId).References["animals"] = [Entry(Traders.Horses)];
                traders++;
            }
        }
        data.Log($"horses: {traders} caravan template(s) lead horses for sale");
    }

    void MakeStable(ModDataContext data)
    {
        // The residents of a town choose their houses by priority, 5 first; the game's own go up to 4. The stable's people choose before them all, or
        // a town with more squads than houses gives theirs to somebody else.
        const int ChoosesFirst = 5;
        if (Stable.Id.Length == 0 || data.Data.Find(Stable.Id) is not null) return;
        if (Pick(data, Stable.Template, FcsRecordType.SquadTemplate) is not { } template)
        {
            data.Log($"horses: no caravan to copy for {Stable.Id} ({string.Join(", ", Stable.Template)}), no horse traders");
            return;
        }

        foreach (var who in (HorseRecord[])[Stable.Trader, Stable.Dealer])
        {
            if (who.Id.Length > 0) Make(data, who, FcsRecordType.Character);
        }

        var stable = data.Add(Stable.Id, FcsRecordType.SquadTemplate, Stable.Name);
        Copy(template, stable);
        stable.References["animals"] = [Entry(Stable.Horses), .. template.GetReferences("animals").Select(Copy)];
        stable.Floats["animal age random"] = Stable.AgeRandom;
        ByTheName(data, stable, Stable.Trader);
        stable.Ints["vendors fill total amount"] = Stable.Goods.OnTheRoad;
        stable.References["vendors"] = [new FcsReference(Stable.Goods.Id, 100, 0, 0), .. Named(data, "caravan (survival items)", FcsRecordType.VendorList).Select(v => new FcsReference(v.StringId, 100, 0, 0))];

        // Roam wherever the caravan it copies roams, at the same weight.
        int biomes = 0;
        foreach (var biome in data.Data.OfTypeInGameOrder(FcsRecordType.BiomeGroup))
        {
            var entry = biome.GetReferences("homeless spawns").FirstOrDefault(s => s.TargetStringId == template.StringId);
            if (entry.TargetStringId is null) continue;
            data.Edit(biome.StringId).References["homeless spawns"] = [new FcsReference(Stable.Id, Math.Max(1, entry.Values.Value0), 0, 0)];
            biomes++;
        }

        // The stable of a town: a shop that sells animals, with its house and its sign, and horses outside in place of the shop's animals. The towns the
        // level data puts a house up for have it there; a swamp town's moves into a swamp house; the others keep the traders without a house.
        var house = Stable.House;
        bool built = false;
        if (house.Id.Length > 0 && data.Data.Find(house.Id) is null && Pick(data, house.Template, FcsRecordType.SquadTemplate) is { } shop)
        {
            MakeStableSquad(data, shop, house.Id, "General Shop", MakeHouse(data) ? [new FcsReference(house.House.Id, 0, 0, 0)] : []);
            MakeStableSquad(data, shop, house.SwampId, shop.GetString("layout interior"), [.. shop.GetReferences("building").Select(Copy)]);
            built = true;
        }

        int towns = 0, housed = 0;
        foreach (string name in Stable.Towns.Concat(house.Towns).Concat(house.SwampTowns).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            bool Of(List<string> list) => built && list.Contains(name, StringComparer.OrdinalIgnoreCase);
            string resident = Of(house.Towns) ? house.Id : Of(house.SwampTowns) ? house.SwampId : Stable.Id;
            foreach (var town in Named(data, name, FcsRecordType.Town))
            {
                data.Edit(town.StringId).References["residents"] = [new FcsReference(resident, 1, resident == house.Id ? ChoosesFirst : 1, 0)];
                towns++;
                if (resident != Stable.Id) housed++;
            }
        }
        data.Log($"horses: {Stable.Id} \"{Stable.Name}\" from {template}, roaming {biomes} biome group(s); a stable in {towns} town(s), {housed} of them with a house");
    }

    /// <summary>
    /// The house the level data puts up beside a town: a storm house under another name, with the storm house's rooms and signs.
    /// </summary>
    bool MakeHouse(ModDataContext data)
    {
        var spec = Stable.House.House;
        if (spec.Id.Length == 0 || data.Data.Find(spec.Id) is not null) return spec.Id.Length > 0;
        if (Make(data, spec, FcsRecordType.Building) is not { } house || Pick(data, spec.Template, FcsRecordType.Building) is not { } like) return false;

        house.References["shares interiors with"] = [new FcsReference(like.StringId, 0, 0, 0), .. like.GetReferences("shares interiors with").Select(Copy)];
        return true;
    }

    /// <summary>
    /// The squad's leader by a name of this mod's (<see cref="HorseStable.Trader"/>, <see cref="HorseStable.Dealer"/>), where there was one to copy. What
    /// this phase added cannot be found in the data yet.
    /// </summary>
    static void ByTheName(ModDataContext data, FcsRecord squad, HorseRecord who)
    {
        if (who.Id.Length == 0 || !squad.References.TryGetValue("leader", out var leaders)) return;
        if (data.Data.Find(who.Id) is null && Pick(data, who.Template, FcsRecordType.Character) is null) return;

        squad.References["leader"] = [.. leaders.Select(l => l with { TargetStringId = who.Id })];
    }

    void MakeStableSquad(ModDataContext data, GameRecord shop, string id, string interior, List<FcsReference> houses)
    {
        if (id.Length == 0 || data.Data.Find(id) is not null) return;

        var record = data.Add(id, FcsRecordType.SquadTemplate, Stable.House.Name);
        Copy(shop, record);
        ByTheName(data, record, Stable.Dealer);
        record.References["animals"] = [Entry(Stable.House.Horses)];
        record.Floats["animal age random"] = Stable.House.AgeRandom;
        record.Strings["building name"] = Stable.House.Name;
        record.Strings["layout interior"] = interior;
        record.References["building"] = houses;
        record.References["vendors"] = [new FcsReference(Stable.Goods.Id, 200, 0, 0), .. shop.GetReferences("vendors").Select(Copy)];
        record.Ints["vendors fill total amount"] = Stable.Goods.InAStable;
        if (Pick(data, Stable.House.Hours, FcsRecordType.AiPackage) is not { } hours) return;

        // With a shop's schedule the helpers, who sat about at home, mind the house as a shop's guards do.
        record.References["AI packages"] = [new FcsReference(hours.StringId, 0, 100, 0)];
        record.References["squad"] = [.. shop.GetReferences("squad").Concat(shop.GetReferences("squad2")).Select(Copy)];
        record.References["squad2"] = [];
    }

    /// <summary>
    /// The materials of the mod's own pieces: the colours of the stand-in palette, for what is worn and for what stands.
    /// </summary>
    const string GearMaterial = "aow_standin_gear", WoodMaterial = "aow_standin_wood";

    static void MakeMaterials(ModDataContext data)
    {
        foreach (var (id, like, type) in ((string, string, FcsRecordType)[])[(GearMaterial, "4003-gamedata.base", FcsRecordType.MaterialSpecsClothing), (WoodMaterial, "3386-TwoStorey.mod", FcsRecordType.MaterialSpec)])
        {
            if (data.Data.Find(id) is not null || data.Data.Find(like) is not { } template) continue;

            var record = data.Add(id, type, "Art of War stand-in");
            Copy(template, record);
            record.Filenames["texture map"] = "aow_standin_palette.dds";
            record.Filenames["normal map"] = "aow_standin_normal.dds";
        }
    }

    /// <summary>
    /// The dealers' goods (<see cref="HorseGoods"/>), and the benches that make a saddle once its blueprint is known: the game makes a blueprint of every
    /// pack there is.
    /// </summary>
    void MakeGoods(ModDataContext data)
    {
        var goods = Stable.Goods;
        if (goods.Id.Length > 0 && data.Data.Find(goods.Id) is null)
        {
            var list = data.Add(goods.Id, FcsRecordType.VendorList, goods.Name);
            list.Ints["items count"] = 30;
            static List<FcsReference> Of(params (string Id, int Weight)[] entries) => [.. entries.Where(e => e.Id.Length > 0 && e.Weight > 0).Select(e => new FcsReference(e.Id, e.Weight, 0, 0))];
            list.References["containers"] = Of((Saddle.Id, goods.Saddle), (Barding.Id, goods.Barding));
            list.References["backpack blueprints"] = Of((Saddle.Id, goods.SaddleBlueprint), (Barding.Id, goods.BardingBlueprint));
            list.References["items"] = Of([.. Saddle.Ingredients.Select(i => (i.Item, goods.Materials))]);
        }
        int benches = 0;
        foreach (string name in Benches)
        {
            foreach (var bench in Named(data, name, FcsRecordType.BuildingFunctionality))
            {
                data.Edit(bench.StringId).References["backpack crafts"] = [.. ((string[])[Saddle.Id, Barding.Id]).Where(i => i.Length > 0).Select(i => new FcsReference(i, 1, 0, 0))];
                benches++;
            }
            if (benches > 0) break;
        }
        data.Log($"horses: {Saddle.Name} and {Barding.Name} are made at {benches} kind(s) of bench, and {goods.Id} sells them, their blueprints and what they are made of");
    }

    /// <summary>
    /// The horse traders' camp (<see cref="HorseCamp"/>): a copy of the goat herders' place and squad, with horses, a dealer to talk to, an awning, a
    /// feeder and the wagon, among the camps and nests of every land where horses live.
    /// </summary>
    void MakeCamp(ModDataContext data)
    {
        var camp = Stable.Camp;
        if (!camp.Enabled || camp.Id.Length == 0 || data.Data.Find(camp.Id) is not null) return;
        if (Pick(data, camp.Template, FcsRecordType.Town) is not { } place || Pick(data, camp.SquadTemplate, FcsRecordType.SquadTemplate) is not { } herders
            || Pick(data, Stable.Template, FcsRecordType.SquadTemplate) is not { } traders)
        {
            data.Log("horses: no camp to copy, the horse traders have none");
            return;
        }

        var squad = data.Add(camp.SquadId, FcsRecordType.SquadTemplate, "Horse Traders");
        Copy(herders, squad);
        squad.Bools["is trader"] = true;
        squad.Ints["vendors fill total amount"] = Stable.Goods.InACamp;
        squad.Floats["animal age random"] = Stable.AgeRandom;
        squad.References["leader"] = [.. traders.GetReferences("leader").Select(Copy)];
        ByTheName(data, squad, Stable.Trader);
        squad.References["squad"] = [.. traders.GetReferences("squad").Take(1).Select(r => new FcsReference(r.TargetStringId, 2, 4, r.Values.Value2))];
        squad.References["animals"] = [Entry(camp.Horses)];
        squad.References["vendors"] = [new FcsReference(Stable.Goods.Id, 100, 0, 0)];

        bool wagon = MakeWagon(data);
        var town = data.Add(camp.Id, FcsRecordType.Town, camp.Name);
        Copy(place, town);
        town.Ints["nest resident population"] = 9; // one such squad
        town.References["roaming squads"] = [new FcsReference(camp.SquadId, 100, 0, 0)];
        foreach (var (name, count, from, to) in ((string, int, int, int)[])[("Market Tent Long", 1, 90, 140), ("Animal Feeder", 1, 80, 120)])
        {
            if (Named(data, name, FcsRecordType.Building).FirstOrDefault() is { } piece) town.References["debris building"].Add(new FcsReference(piece.StringId, count, from, to));
        }
        if (wagon) town.References["debris building"].Add(new FcsReference(Stable.Wagon.BuildingId, 1, 90, 130));

        int lands = 0;
        foreach (var biome in Biomes(data.Data).ToList())
        {
            if (biome.Land == HorseLand.None || data.Data.Find(biome.Id) is not { } record) continue;

            int others = record.GetReferences("nests").Sum(n => Math.Max(0, n.Values.Value0));
            float share = biome.Land == HorseLand.Few ? camp.ShareWhereFew : camp.Share;
            if (others == 0 || share <= 0) continue;

            data.Edit(biome.Id).References["nests"] = [new FcsReference(camp.Id, Math.Max(1, (int)MathF.Round(others * share / (1 - share))), 0, 0)];
            lands++;
        }
        data.Log($"horses: {camp.Id} \"{camp.Name}\" from {place} among the camps of {lands} biome group(s){(wagon ? ", with a wagon" : "")}");
    }

    /// <summary>
    /// The wagon as a piece that stands in a camp: a tent's building with the wagon's mesh in place of its cloth.
    /// </summary>
    bool MakeWagon(ModDataContext data)
    {
        var wagon = Stable.Wagon;
        if (wagon.CampMesh.Length == 0 || wagon.BuildingId.Length == 0 || data.Data.Find(wagon.BuildingId) is not null) return false;
        if (Pick(data, ["12853-nodes_otto.mod", "Market Tent Small"], FcsRecordType.Building) is not { } tent || tent.GetReferences("parts").Select(p => data.Data.Find(p.TargetStringId)).FirstOrDefault(p => p is not null) is not { } cloth) return false;

        string partId = wagon.BuildingId + "_part";
        var part = data.Add(partId, FcsRecordType.BuildingPart, "horse traders' wagon");
        Copy(cloth, part);
        part.Filenames["phs or mesh"] = wagon.CampMesh;
        part.References["material"] = [new FcsReference(WoodMaterial, 0, 0, 0)];
        var building = data.Add(wagon.BuildingId, FcsRecordType.Building, "Horse Traders' Wagon");
        Copy(tent, building);
        building.Floats["scale"] = 1;
        building.Floats["building height"] = 32;
        building.References["parts"] = [new FcsReference(partId, 0, 0, 0)];
        return true;
    }

    FcsReference Entry(HorseGroup group) => new(Animal.Id, Math.Max(0, group.Min), Math.Max(group.Min, group.Max), group.AgeBase);

    static FcsReference Copy(GameReference r) => new(r.TargetStringId, r.Values.Value0, r.Values.Value1, r.Values.Value2);

    /// <summary>
    /// Whether the squad template names an animal whose name contains one of <paramref name="animals"/>.
    /// </summary>
    static bool HasAnimal(GameDatabase db, string templateId, List<string> animals)
    {
        if (animals.Count == 0 || db.Find(templateId) is not { } template) return false;
        foreach (string list in (string[])["animals", "animals2"])
        {
            foreach (var r in template.GetReferences(list))
            {
                if (db.Find(r.TargetStringId) is { } a && animals.Any(n => a.BaseName.Contains(n, StringComparison.OrdinalIgnoreCase))) return true;
            }
        }
        return false;
    }

    static GameRecord? Pick(ModDataContext data, List<string> names, FcsRecordType type)
    {
        foreach (string name in names)
        {
            if (Named(data, name, type).FirstOrDefault() is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// Records of a type with this string id, else this name (any case).
    /// </summary>
    static IEnumerable<GameRecord> Named(ModDataContext data, string name, FcsRecordType type)
    {
        if (data.Data.Find(name) is { } byId && byId.Type == type) return [byId];
        return data.Data.OfTypeInGameOrder(type).Where(r => string.Equals(r.BaseName, name, StringComparison.OrdinalIgnoreCase));
    }

    static void Copy(GameRecord from, FcsRecord to)
    {
        foreach (var (k, v) in from.Bools) to.Bools[k] = v;
        foreach (var (k, v) in from.Floats) to.Floats[k] = v;
        foreach (var (k, v) in from.Ints) to.Ints[k] = v;
        foreach (var (k, v) in from.Vector3S) to.Vector3S[k] = v;
        foreach (var (k, v) in from.Vector4S) to.Vector4S[k] = v;
        foreach (var (k, v) in from.Strings) to.Strings[k] = v;
        foreach (var (k, v) in from.Filenames) to.Filenames[k] = v;
        foreach (string list in from.ReferenceLists) to.References[list] = [.. from.GetReferences(list).Select(Copy)];
    }

    #endregion
}
