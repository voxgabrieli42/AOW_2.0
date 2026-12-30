using System.Text.Json;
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

    /// <summary>
    /// How many of the nation's horses an army raised takes (<c>raise_army</c>); null, all it can use.
    /// </summary>
    public double? Horses { get; init; }

    /// <summary>
    /// An order as a player sends it to the Node server: a JSON object with the fields the server reads (<c>order</c> is a unit's order).
    /// A field of the wrong kind reads as absent.
    /// </summary>
    public static Order FromJson(JsonObject o)
    {
        static double? Num(JsonNode? n) => Js.JsValue.IsNumber(n, out double d) ? d : null;
        static int? Int(JsonNode? n) => Num(n) is double d ? (int)d : null;
        static string? Str(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
        static bool? Bool(JsonNode? n) => n is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValueKind() == JsonValueKind.True : null;
        return new Order
        {
            Type = Str(o["type"]) ?? "", Actor = Int(o["actor"]), Member = Int(o["member"]), Job = Str(o["job"]), Days = Num(o["days"]), Offence = Str(o["offence"]),
            Rank = Str(o["rank"]), Site = Int(o["site"]), Punishment = Str(o["punishment"]), Kind = Str(o["kind"]), Name = Str(o["name"]),
            Building = Str(o["building"]), From = Int(o["from"]), To = Int(o["to"]), Amount = Num(o["amount"]), Army = Int(o["army"]), General = Int(o["general"]),
            On = Bool(o["on"]), Kit = o["kit"]?.DeepClone(), Levy = Bool(o["levy"]), Office = Str(o["office"]), Faction = Int(o["faction"]), Means = Str(o["means"]),
            Band = Int(o["band"]), Id = Int(o["id"]), Proposal = Str(o["proposal"]), Movement = Str(o["movement"]), Method = Str(o["method"]),
            Edict = Str(o["edict"]), Text = Str(o["text"]), Target = Int(o["target"]), Force = Bool(o["force"]), With = Int(o["with"]), Unit = Int(o["unit"]),
            UnitOrder = Str(o["order"]), As = Str(o["as"]), Role = Str(o["role"]), War = Num(o["war"]), Cities = Num(o["cities"]), Politics = Num(o["politics"]),
            Horses = Num(o["horses"]),
        };
    }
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

    /// <summary>
    /// A refusal that says more than why: <c>{ ok: false, reason, ... }</c>.
    /// </summary>
    public static OrderResult Fail(string reason, params (string Key, object? Value)[] data) =>
        new() { Ok = false, Reason = reason, Data = [.. data.Select(d => new KeyValuePair<string, object?>(d.Key, d.Value))] };

    public static OrderResult Success(params (string Key, object? Value)[] data) =>
        new() { Ok = true, Data = [.. data.Select(d => new KeyValuePair<string, object?>(d.Key, d.Value))] };

    /// <summary>
    /// The answer as JSON.stringify writes the server's: <c>{"ok":true,...}</c> or <c>{"ok":false,"reason":"..."}</c>.
    /// </summary>
    public string ToJson()
    {
        var o = new JObj();
        o.Add("ok", Ok);
        if (!Ok) o.Add("reason", Reason);
        foreach (var (k, v) in Data)
        {
            o.Fields.Add(new(k, v switch
            {
                null => JNull.Instance,
                bool b => new JBool(b),
                string s => new JStr(s),
                int i => new JNum(i),
                double d => new JNum(d),
                IEnumerable<int> ns => new JArr([.. ns.Select(n => (JNode)new JNum(n))]),
                _ => new JStr(v.ToString() ?? ""),
            }));
        }
        return WorldJson.Json(o);
    }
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
