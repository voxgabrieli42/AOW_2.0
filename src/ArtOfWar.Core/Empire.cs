using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// The government of a great empire (empire.js <c>proclaim</c>): the dynasty, how officials are paid and recruited, the budget and its funds,
/// edicts, the political movements the state sponsors, and the ledger of this month and the last.
/// </summary>
public sealed class Empire
{
    public int Since { get; init; }

    public string Dynasty { get; set; } = "";

    public string Method { get; set; } = "recommendation";

    public double Pay { get; set; } = 1;

    /// <summary>
    /// The share of spare money each fund (war, cities, politics) gets.
    /// </summary>
    public JsMap<string, double> Budget { get; set; } = new();

    public JsMap<string, double> Funds { get; set; } = new();

    public double Grain { get; set; }

    /// <summary>
    /// The capital army: elite troops at the palace.
    /// </summary>
    public double Guard { get; set; }

    public List<Edict> Edicts { get; init; } = [];

    public int NextEdict { get; set; } = 1;

    /// <summary>
    /// Support bought for each movement (loyalist, reform, war_party), in the order they were first sponsored.
    /// </summary>
    public JsMap<string, double> Movements { get; set; } = new();

    /// <summary>
    /// How much of the realm the newest edict in force has reached, 0..1.
    /// </summary>
    public double Reach { get; set; } = 1;

    public bool Delegate { get; set; } = true;

    public Ledger Ledger { get; set; } = new();

    public double Revenue { get; set; }
}

public sealed class Ledger
{
    public JsMap<string, double> Now { get; init; } = new();

    public JsMap<string, double> Last { get; init; } = new();
}

public sealed class Edict
{
    public int Id { get; init; }

    public required string Type { get; init; }

    public string Text { get; init; } = "";

    public int? Target { get; init; }

    public required string By { get; init; }

    public int Issued { get; init; }

    /// <summary>
    /// draft, review, in force, done or sent back.
    /// </summary>
    public required string Stage { get; set; }

    public int At { get; set; }

    public bool Force { get; init; }

    public int? Sent { get; set; }

    public int? Until { get; set; }
}

/// <summary>
/// A messenger on the map (empire.js <c>dispatch</c>): an edict read abroad, an envoy with a proposal, or a convoy of grain, gold and
/// weapons.
/// </summary>
public sealed class Messenger
{
    public int Id { get; init; }

    public required string Kind { get; init; }

    public int Faction { get; init; }

    public int Site { get; set; }

    public int To { get; init; }

    public int? ToFaction { get; init; }

    public required List<int> Path { get; init; }

    public int Progress { get; set; }

    public MessengerLoad Load { get; init; } = new();

    public int? Member { get; init; }

    public int Left { get; init; }
}

/// <summary>
/// What a messenger carries; fields are null where its kind does not use them.
/// </summary>
public sealed class MessengerLoad
{
    public bool? Home { get; init; }

    public double? Grain { get; init; }

    public double? Cats { get; init; }

    public double? Weapons { get; init; }

    public string? Proposal { get; init; }

    /// <summary>
    /// An edict read abroad: its type, text and target.
    /// </summary>
    public string? Type { get; init; }

    public string? Text { get; init; }

    public int? Target { get; init; }
}

/// <summary>
/// A conspiracy at a court (intrigue.js <c>conspire</c>).
/// </summary>
public sealed class Plot
{
    public int Id { get; init; }

    public int Faction { get; init; }

    public int Leader { get; set; }

    public List<int> People { get; set; } = [];

    public double Support { get; set; }

    public double Secrecy { get; set; } = 1;

    /// <summary>
    /// Gold other nations gave its agitators, by faction id.
    /// </summary>
    public JsIdObject<double> Backers { get; init; } = new();

    public int Born { get; init; }

    public int? Stirred { get; set; }
}

/// <summary>
/// An agricultural colony of an empire (colonies.js <c>foundColony</c>): soldiers given land, or peasants with the state's livestock.
/// </summary>
public sealed class Colony
{
    /// <summary>
    /// military or farm.
    /// </summary>
    public required string Kind { get; set; }

    public int Since { get; init; }

    public double Men { get; set; }

    public double Women { get; set; }

    public double Children { get; set; }

    public double Houses { get; set; }

    public double Livestock { get; set; }

    public double Granary { get; set; }

    public double Weapons { get; set; }

    public double Quartered { get; set; }

    public bool Remit { get; set; } = true;

    public bool SelfSufficient { get; set; }

    public double Harvest { get; set; }

    public double Sent { get; set; }
}
