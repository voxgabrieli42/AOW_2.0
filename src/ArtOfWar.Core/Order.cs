using System.Text.Json.Nodes;

namespace ArtOfWar.Core;

/// <summary>
/// An order to a faction (hierarchy.js <c>issueOrder</c> and the command tables of empire.js, intrigue.js, colonies.js, units.js and
/// battle.js). <see cref="Type"/> says which; the other fields are the order's arguments, null where it has none. <see cref="Actor"/> is
/// the member who gives it (null: the ruler).
/// </summary>
public sealed class Order
{
    public required string Type { get; init; }

    public int? Actor { get; init; }

    public int? Member { get; init; }

    public string? Job { get; init; }

    public double? Days { get; init; }

    public string? Offence { get; init; }

    public string? Rank { get; init; }

    public int? Site { get; init; }

    public string? Punishment { get; init; }

    public string? Kind { get; init; }

    public string? Name { get; init; }

    public string? Building { get; init; }

    public int? From { get; init; }

    public int? To { get; init; }

    public double? Amount { get; init; }

    public int? Army { get; init; }

    public int? General { get; init; }

    public bool? On { get; init; }

    /// <summary>
    /// Equipment for a new army, as the player sent it (battle.js <c>cleanKit</c> checks it).
    /// </summary>
    public JsonNode? Kit { get; init; }

    public bool? Levy { get; init; }

    public string? Office { get; init; }

    public int? Faction { get; init; }

    public string? Means { get; init; }

    public int? Band { get; init; }

    public int? Id { get; init; }

    public string? Proposal { get; init; }

    public string? Movement { get; init; }

    public string? Method { get; init; }

    public string? Edict { get; init; }

    public string? Text { get; init; }

    public int? Target { get; init; }

    public bool? Force { get; init; }

    public int? With { get; init; }

    public int? Unit { get; init; }

    /// <summary>
    /// A unit's order (line, assault, hold…).
    /// </summary>
    public string? UnitOrder { get; init; }

    /// <summary>
    /// How a captive goes home: free or puppet.
    /// </summary>
    public string? As { get; init; }

    public string? Role { get; init; }

    /// <summary>
    /// Budget shares in percent (empire.js set_budget).
    /// </summary>
    public double? War { get; init; }

    public double? Cities { get; init; }

    public double? Politics { get; init; }
}

/// <summary>
/// What an order or action answers: <c>{ ok: true, ... }</c> or <c>{ ok: false, reason }</c>, with the extra fields in the order the
/// server writes them.
/// </summary>
public sealed class OrderResult
{
    public bool Ok { get; init; }

    public string? Reason { get; init; }

    public List<KeyValuePair<string, object?>> Data { get; init; } = [];

    public object? this[string key] => Data.FirstOrDefault(d => d.Key == key).Value;

    public static OrderResult Fail(string reason) => new() { Ok = false, Reason = reason };

    public static OrderResult Success(params (string Key, object? Value)[] data) =>
        new() { Ok = true, Data = [.. data.Select(d => new KeyValuePair<string, object?>(d.Key, d.Value))] };
}

/// <summary>
/// An order from one of the command tables (empire.js IMPERIAL, intrigue.js SECRETS, colonies.js COLONIAL): <see cref="Any"/> lets a
/// nation that is not an empire give it, <see cref="All"/> lets anybody give it, <see cref="Who"/> names the offices that may give it
/// besides the sovereign.
/// </summary>
public sealed record Decision(Func<World, Faction, Member, Order, OrderResult> Run, bool Any = false, bool All = false, string[]? Who = null);

/// <summary>
/// A messenger on its way (empire.js <c>dispatch</c>): its id and the days it needs.
/// </summary>
public sealed record Dispatched(int Id, double Days);
