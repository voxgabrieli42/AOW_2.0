using System.Text.Json.Nodes;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// A terrain kind of world.js's TERRAINS: its defense and the ranges fertility and ore are drawn from.
/// </summary>
public sealed record Terrain(string Name, double Defense, double FertilityLo, double FertilityHi, double OreLo, double OreHi);

/// <summary>
/// A tier of world.js's TIERS: the population a site needs for it and its building slots.
/// </summary>
public sealed record Tier(string Name, double MinPop, int Slots);

/// <summary>
/// A place on the strategic map (world.js <c>generateWorld</c>'s site objects). Coordinates are map units, 0..<see cref="World.Size"/>.
/// </summary>
public sealed class Site : IGarrison
{
    public static readonly string[] BuildingKinds = ["farm", "housing", "mine", "market", "wall", "barracks", "temple", "fort", "tower", "turret", "gate"];

    public int Id { get; init; }

    public double X { get; set; }

    public double Y { get; set; }

    public required string Terrain { get; init; }

    public double Defense { get; init; }

    public double Fertility { get; init; }

    public double Ore { get; init; }

    public string? Name { get; set; }

    public List<int> Neighbors { get; init; } = [];

    public int? Owner { get; set; }

    public double Pop { get; set; }

    public int Tier { get; set; }

    public double Garrison { get; set; }

    /// <summary>
    /// Building levels by kind, in the order of <see cref="BuildingKinds"/> (a plain JavaScript object, so its keys keep insertion order).
    /// </summary>
    public JsMap<string, double> Buildings { get; init; } = NewBuildings();

    /// <summary>
    /// A colony planted here by an empire (colonies.js), or null.
    /// </summary>
    public Colony? Colony { get; set; }

    /// <summary>
    /// The day it was last taken (<c>conquered</c>), or null.
    /// </summary>
    public int? Conquered { get; set; }

    /// <summary>
    /// Extra building slots granted by an edict (<c>expanded</c>), or null.
    /// </summary>
    public double? Expanded { get; set; }

    /// <summary>
    /// The highest tier already announced (<c>_announced</c>), or null.
    /// </summary>
    public int? Announced { get; set; }

    /// <summary>
    /// Who keeps the place for its nation when nobody of its court sits there (cities.js), or null for a place nobody holds.
    /// </summary>
    public Magistrate? Magistrate { get; set; }

    /// <summary>
    /// How restless an occupied place is: it rises at <see cref="Cities.Rises"/>. Null when it is not occupied.
    /// </summary>
    public double? Unrest { get; set; }

    /// <summary>
    /// The nation it was last taken from, while it is held by force (<c>from</c>), or null.
    /// </summary>
    public int? From { get; set; }

    /// <summary>
    /// The wild horses round the place (horses.js <c>herd</c>): they breed towards what its land carries (<see cref="HorseRules.HerdCap"/>).
    /// </summary>
    public double Herd { get; set; }

    /// <summary>
    /// What a game that hosts the world says of the land round the place, 0 to 1 (<c>pasture</c>): it counts in place of the terrain's. Null
    /// when nobody has said.
    /// </summary>
    public double? Pasture { get; set; }

    /// <summary>
    /// Fields of a save this model does not know (written by a newer server, or by players.js), kept and written back as they were.
    /// </summary>
    public JsonObject? Extra { get; set; }

    static JsMap<string, double> NewBuildings()
    {
        var b = new JsMap<string, double>();
        foreach (var kind in BuildingKinds) b.Set(kind, 0);
        return b;
    }
}

/// <summary>
/// The strategic world: what world.js <c>generateWorld</c> makes and every module of the simulation reads and changes. Fields keep the
/// server's names; maps and sets keep JavaScript's iteration order.
/// </summary>
public sealed class World
{
    public double Seed { get; init; }

    public double Size { get; init; }

    public required Rng Rng { get; set; }

    public int Tick { get; set; }

    public required List<Site> Sites { get; init; }

    public JsMap<int, Faction> Factions { get; init; } = new();

    public JsMap<int, Squad> Squads { get; init; } = new();

    /// <summary>
    /// Wars by <see cref="Sim.Key"/> of the two factions.
    /// </summary>
    public JsMap<string, War> Wars { get; init; } = new();

    /// <summary>
    /// Alliances as <see cref="Sim.Key"/>s.
    /// </summary>
    public JsSet<string> Alliances { get; init; } = new();

    /// <summary>
    /// The day each truce (by <see cref="Sim.Key"/>) ends.
    /// </summary>
    public JsMap<string, int> Truces { get; init; } = new();

    public List<GameEvent> Events { get; init; } = [];

    public Stats Stats { get; init; } = new();

    public List<Summary> History { get; init; } = [];

    public int Seq { get; set; }

    public int NextFactionId { get; set; } = 1;

    public int NextSquadId { get; set; } = 1;

    public JsSet<string> UsedNames { get; init; } = new();

    public JsMap<int, Chronicle> Chronicle { get; init; } = new();

    public JsMap<string, TradeRoute> Routes { get; init; } = new();

    public JsMap<int, Vassalage> Vassals { get; init; } = new();

    public JsMap<int, Army> Armies { get; init; } = new();

    public int NextArmyId { get; set; } = 1;

    public JsMap<int, Messenger> Messengers { get; init; } = new();

    public int NextMessengerId { get; set; } = 1;

    public JsMap<int, Plot> Plots { get; init; } = new();

    public int NextPlotId { get; set; } = 1;

    public List<Bounty> Bounties { get; init; } = [];

    public int NextBountyId { get; set; } = 1;

    public int NextMemberId { get; set; } = 1;

    /// <summary>
    /// world.js's <c>bots: []</c>: always empty (scripted players live in <see cref="BotQueue"/> and the factions).
    /// </summary>
    public List<int> Bots { get; set; } = [];

    /// <summary>
    /// The players' market (trade.js's <c>w.trade</c>), kept as the save had it: it exists only once a person has traded, and the C# port does
    /// not run it yet (<see cref="ArtOfWar.Core.Trade.StepCaravans"/> refuses to step such a world).
    /// </summary>
    public System.Text.Json.Nodes.JsonObject? Trade { get; set; }

    /// <summary>
    /// Battles, made with the first one (battle.js <c>open</c>), or null before it.
    /// </summary>
    public JsMap<int, Battle>? Battles { get; set; }

    public int? NextBattleId { get; set; }

    public double Activity { get; set; } = 1;

    public int OnlinePlayers { get; set; }

    /// <summary>
    /// Days on which a scripted player comes back after its nation died (<c>botQueue</c>), or null before the first.
    /// </summary>
    public List<int>? BotQueue { get; set; }

    /// <summary>
    /// Player accounts (players.js). The simulation only moves a player's faction with their member; the accounts' own fields are the
    /// player layer's.
    /// </summary>
    public JsMap<string, Account> Accounts { get; init; } = new();

    /// <summary>
    /// The sites of each faction, in map order (<c>bySite</c>, derived by <see cref="Sim.Reindex"/>, never saved).
    /// </summary>
    public Dictionary<int, List<Site>>? BySite { get; set; }

    /// <summary>
    /// Fields of a save this model does not know (written by a newer server, or by players.js), kept and written back as they were.
    /// </summary>
    public JsonObject? Extra { get; set; }
}

/// <summary>
/// A line of the world's history (<c>w.events</c>): <c>{ seq, tick, type, category, text, ...extra }</c>, where the extras are the faction
/// it concerns, the two sides <c>a</c> and <c>b</c>, and the site.
/// </summary>
public sealed class GameEvent
{
    public int Seq { get; init; }

    public int Tick { get; init; }

    public required string Type { get; init; }

    public required string Category { get; init; }

    public required string Text { get; init; }

    public int? Faction { get; init; }

    public int? A { get; init; }

    public int? B { get; init; }

    public int? Site { get; init; }
}

/// <summary>
/// The extras of <see cref="Sim.Log"/>.
/// </summary>
public readonly record struct EventExtra(int? Faction = null, int? A = null, int? B = null, int? Site = null);

public sealed class Stats
{
    /// <summary>
    /// How many events of each type were logged, in the order types first appeared.
    /// </summary>
    public JsMap<string, int> Events { get; init; } = new();

    public int? PeakEver { get; set; }
}

/// <summary>
/// What sim.js <c>summarize</c> records every 25 days.
/// </summary>
public sealed record Summary(int Tick, int Factions, int OwnedSites, int TotalSites, int Squads, int Wars, int Alliances, int Cities, int Towns, string Top, int TopSites);

/// <summary>
/// A faction's life story, kept after it dies.
/// </summary>
public sealed class Chronicle
{
    public int Id { get; init; }

    public required string Name { get; set; }

    public required string Leader { get; set; }

    public required string Archetype { get; init; }

    public required string Kind { get; init; }

    public int Born { get; init; }

    public int? Died { get; set; }

    public string? Cause { get; set; }

    public int? Parent { get; init; }

    public List<GameEvent> Events { get; init; } = [];
}

/// <summary>
/// A homeless band that may settle and found a faction.
/// </summary>
public sealed class Squad
{
    public int Id { get; init; }

    public double Size { get; set; }

    public int Site { get; set; }

    public int Born { get; set; }

    /// <summary>
    /// Goodwill bought with gifts, by faction id, or null.
    /// </summary>
    public JsIdObject<double>? Favour { get; set; }
}

public sealed class War
{
    public int A { get; init; }

    public int B { get; init; }

    public int Start { get; init; }

    /// <summary>
    /// War exhaustion of each side, by faction id.
    /// </summary>
    public JsIdObject<double> Exh { get; init; } = new();

    /// <summary>
    /// Places taken from the other side, by faction id.
    /// </summary>
    public JsIdObject<double> Score { get; set; } = new();

    public bool Civil { get; init; }

    public string Reason { get; set; } = "conquest";
}

public sealed class Vassalage
{
    public int Lord { get; init; }

    public int Since { get; init; }

    public int Until { get; set; }
}

/// <summary>
/// A caravan route between two factions' capitals (sim.js <c>establishRoute</c>).
/// </summary>
public sealed class TradeRoute
{
    public int A { get; init; }

    public int B { get; init; }

    public required List<int> Path { get; init; }

    public int Since { get; init; }

    public double Volume { get; set; }

    public bool Guard { get; set; }

    public int Raided { get; set; }

    public int Caravans { get; set; }
}

public sealed class Bounty
{
    public int Id { get; init; }

    public int Issuer { get; init; }

    public int Target { get; init; }

    public double Amount { get; init; }

    public int Placed { get; init; }

    public int Expires { get; init; }
}

/// <summary>
/// A player account, as far as the simulation touches it: the faction it plays for and the member that is the player, for the account and
/// for each of its characters.
/// </summary>
public sealed class Account(JsonObject data)
{
    /// <summary>
    /// The account as players.js keeps it (name, key, characters, position...): the simulation reads and writes only the faction and
    /// member, of the account and of its characters, and keeps the rest as it found it.
    /// </summary>
    public JsonObject Data { get; } = data;

    public int? Faction
    {
        get => Persist.IntOrNull(Data["faction"]);
        set => Data["faction"] = value;
    }

    public int? Member
    {
        get => Persist.IntOrNull(Data["member"]);
        set => Data["member"] = value;
    }

    /// <summary>
    /// The player's name, as others read it.
    /// </summary>
    public string Name => JsValue.IsString(Data["name"], out string s) ? s : "";

    /// <summary>
    /// Whether the player is at the game now.
    /// </summary>
    public bool Online => JsValue.Truthy(Data["online"]);

    public IEnumerable<AccountCharacter> Characters => (Data["characters"] as JsonArray ?? []).OfType<JsonObject>().Select(c => new AccountCharacter(c));
}

public sealed class AccountCharacter(JsonObject data)
{
    public JsonObject Data { get; } = data;

    public int? Faction
    {
        get => Persist.IntOrNull(Data["faction"]);
        set => Data["faction"] = value;
    }

    public int? Member
    {
        get => Persist.IntOrNull(Data["member"]);
        set => Data["member"] = value;
    }
}
