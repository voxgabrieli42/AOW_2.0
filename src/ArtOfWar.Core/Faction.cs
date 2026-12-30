using System.Text.Json.Nodes;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// A nation (sim.js <c>createFaction</c>), with its court (hierarchy.js), its empire if it proclaimed one (empire.js) and what its
/// neighbours' agents know of it. Optional fields are null where the server leaves them out.
/// </summary>
public sealed class Faction
{
    public int Id { get; init; }

    public required string Kind { get; set; }

    public bool Ai { get; set; }

    public bool Bot { get; set; }

    public required string Archetype { get; set; }

    public required string Leader { get; set; }

    public required string Name { get; set; }

    public int Capital { get; set; }

    public double Treasury { get; set; }

    public double Cohesion { get; set; }

    public int? Parent { get; init; }

    public int Born { get; init; }

    public int PeakSites { get; set; }

    public double Momentum { get; set; }

    public bool Online { get; set; } = true;

    public int OfflineLosses { get; set; }

    /// <summary>
    /// Spy networks in other factions, 0..1, by faction id.
    /// </summary>
    public JsIdObject<double> Spies { get; set; } = new();

    public JsIdObject<double> Grudge { get; set; } = new();

    /// <summary>
    /// Its people serving other nations under cover (spies.js <c>agents</c>).
    /// </summary>
    public List<Agent> Agents { get; set; } = [];

    /// <summary>
    /// What its spies last told of other nations' places, the latest of each (spies.js <c>intel</c>).
    /// </summary>
    public List<IntelReport> Intel { get; set; } = [];

    /// <summary>
    /// The horses in its stables (horses.js <c>horses</c>): broken in by its trainers, ridden by its armies.
    /// </summary>
    public double Horses { get; set; }

    /// <summary>
    /// Goodwill towards other factions, 0..1 (<c>favour</c>, made on first use), or null.
    /// </summary>
    public JsIdObject<double>? Favour { get; set; }

    /// <summary>
    /// The day agents were last planted in each faction (<c>_spyLog</c>), or null.
    /// </summary>
    public JsIdObject<double>? SpyLog { get; set; }

    public List<Member> Members { get; set; } = [];

    /// <summary>
    /// The punishment for each offence, in the order the laws were written.
    /// </summary>
    public JsMap<string, string> Laws { get; set; } = new();

    public double Justice { get; set; }

    public double Research { get; set; }

    public int Tech { get; set; }

    public Crime Crime { get; set; } = new();

    /// <summary>
    /// What the members' jobs and the government add up to this day (<c>_mods</c>; recomputed every day and never saved).
    /// </summary>
    public Mods? Mods { get; set; }

    /// <summary>
    /// Distance in days from the capital through the faction's own land, by site (<c>_dist</c>, recomputed every day; the server saves it).
    /// </summary>
    public JsMap<int, int>? Dist { get; set; }

    public Empire? Empire { get; set; }

    /// <summary>
    /// The day a beaten nation may raise armies again (<c>armyCooldown</c>), or null.
    /// </summary>
    public int? ArmyCooldown { get; set; }

    /// <summary>
    /// The day the agitators sent there finish (<c>agitated</c>), or null.
    /// </summary>
    public int? Agitated { get; set; }

    /// <summary>
    /// The day spies sent by a player arrive (<c>spied</c>), or null.
    /// </summary>
    public int? Spied { get; set; }

    /// <summary>
    /// The day a newcomer's protection ends (<c>protectedUntil</c>), or null.
    /// </summary>
    public int? ProtectedUntil { get; set; }

    /// <summary>
    /// What happens to soldiers who flee (<c>panicLaw</c>), or null for the archetype's custom.
    /// </summary>
    public string? PanicLaw { get; set; }

    /// <summary>
    /// The day until which nobody takes its word in single combat, because its troops broke into a duel (<c>faithless</c>), or null.
    /// </summary>
    public int? Faithless { get; set; }

    /// <summary>
    /// Proposals envoys brought to a player's nation, or null.
    /// </summary>
    public List<Proposal>? Proposals { get; set; }

    public int? NextProposal { get; set; }

    /// <summary>
    /// Fields of a save this model does not know, kept and written back as they were.
    /// </summary>
    public JsonObject? Extra { get; set; }
}

public sealed record Proposal(int Id, int From, string What, int Until);

public sealed class Crime
{
    public int Committed { get; set; }

    public int Caught { get; set; }

    public JsMap<string, double> Unpunished { get; set; } = new();

    public JsMap<string, double> ByOffence { get; set; } = new();
}

/// <summary>
/// hierarchy.js <c>computeMods</c>, then empire.js <c>applyGovernment</c>.
/// </summary>
public sealed class Mods
{
    public static readonly Mods None = new() { Income = 1, BuildDiscount = 0, Recruit = 1, Defense = 1, Guards = 0, Merchant = 1, Police = 0, Research = 0 };

    public double Income { get; set; }

    public double BuildDiscount { get; set; }

    public double Recruit { get; set; }

    public double Defense { get; set; }

    public double Guards { get; set; }

    public double Merchant { get; set; }

    public double Police { get; set; }

    public double Research { get; set; }
}

/// <summary>
/// A person of a faction's court (hierarchy.js <c>newMember</c>), with what the empire, colonies, intrigue and battles write on them.
/// </summary>
public sealed class Member
{
    public int Id { get; init; }

    public required string Name { get; set; }

    public required string Kind { get; set; }

    public required string Rank { get; set; }

    public required string Job { get; set; }

    public int Site { get; set; }

    public double Skill { get; set; }

    public double Loyalty { get; set; }

    public double Temper { get; set; }

    public int Joined { get; set; }

    public Jail? Jail { get; set; }

    public MemberOrder? Order { get; set; }

    public int Record { get; set; }

    public bool Rebel { get; set; }

    // empire.js: the imperial house, offices, estates

    /// <summary>
    /// emperor, empress, heir, prince, kin or eunuch; null for nobody of the house.
    /// </summary>
    public string? House { get; set; }

    public string? Office { get; set; }

    public int? Fief { get; set; }

    public double? Guard { get; set; }

    /// <summary>
    /// The site of the princedom they keep watch over (<c>warden</c>), or null.
    /// </summary>
    public int? Warden { get; set; }

    /// <summary>
    /// The messenger they travel with (<c>mission</c>), or null.
    /// </summary>
    public int? Mission { get; set; }

    public int? Born { get; set; }

    public double? Ambition { get; set; }

    public double? Wealth { get; set; }

    public string? Horse { get; set; }

    // colonies.js and intrigue.js

    public MemberColony? Colony { get; set; }

    public Sway? Sway { get; set; }

    /// <summary>
    /// The nation this member secretly serves, as its spy (spies.js <c>cover.for</c>), or null.
    /// </summary>
    public int? Cover { get; set; }

    /// <summary>
    /// The day the last threat stops working (<c>threatened</c>), or null.
    /// </summary>
    public int? Threatened { get; set; }

    /// <summary>
    /// The day until which a fall in single combat still weakens them (<c>hurt</c>), or null: one mark less in a duel, one wound less to endure
    /// in battle.
    /// </summary>
    public int? Hurt { get; set; }

    /// <summary>
    /// Fields of a save this model does not know, kept and written back as they were.
    /// </summary>
    public JsonObject? Extra { get; set; }
}

public sealed class Jail
{
    public int Until { get; init; }

    public required string Offence { get; init; }

    /// <summary>
    /// The nation that holds them captive, or null for their own.
    /// </summary>
    public int? By { get; init; }
}

/// <summary>
/// An order a member carries out over some days: <c>build</c> (site, building) or <c>reinforce</c> (from, to, amount).
/// </summary>
public sealed class MemberOrder
{
    public required string Type { get; init; }

    public int? Site { get; init; }

    public string? Building { get; init; }

    public int? From { get; init; }

    public int? To { get; init; }

    public double? Amount { get; init; }

    public int Remaining { get; set; }

    public int Issued { get; init; }
}

public sealed class MemberColony
{
    public int Site { get; init; }

    public required string Role { get; init; }
}

/// <summary>
/// Another nation's hold on a member: who holds them, how firmly (0..1) and how it was won.
/// </summary>
public sealed class Sway
{
    public int By { get; init; }

    public double S { get; set; }

    public required string How { get; init; }
}
