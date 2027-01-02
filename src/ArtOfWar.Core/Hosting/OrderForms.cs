using System.Globalization;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Hosting;

/// <summary>
/// The requests the Art of War menu and the console's words both make: an order to an army or the court, and what is done at a war table. Each is the
/// order as the Node server takes it (<see cref="Citizens.CleanOrder"/> reads it again on the server), so the window knows no rule of its own.
/// </summary>
public static class OrderForms
{
    /// <summary>The pieces of a war table that stand at one place, and those that run through several (WarTables.Kinds).</summary>
    public static readonly string[] Points = ["squad", "vehicle", "camp", "fort", "city", "bridge"], Lines = ["road", "march", "front", "occupation"];

    /// <summary>The ranks a court order may name, the ruler's excepted: that one is born, not given.</summary>
    public static readonly string[] Ranks = [.. Hierarchy.RankLevel.Where(r => r.Key != "ruler").OrderBy(r => r.Value).Select(r => r.Key)];

    static CitizenRequest Order(string type, params (string Key, JsonNode Value)[] fields)
    {
        var o = new JsonObject { ["type"] = type };
        foreach (var (k, v) in fields) o[k] = v;
        return new(CitizenAct.Order, 0, o.ToJsonString());
    }

    // ───────────── Armies ─────────────

    /// <summary>Marches the army to a place; at war with its owner, the army goes to attack it.</summary>
    public static CitizenRequest March(int army, int to) => Order("march_army", ("army", army), ("to", to));

    /// <summary>Every unit of the army holds its ground in a battle (units.js <c>unit_order</c> without a unit).</summary>
    public static CitizenRequest Hold(int army) => Order("unit_order", ("army", army), ("order", "hold"));

    /// <summary>The army goes back to its own land.</summary>
    public static CitizenRequest Retreat(int army) => Order("retreat_army", ("army", army));

    // ───────────── The court ─────────────

    public static CitizenRequest Promote(int member, string rank) => Order("promote", ("member", member), ("rank", rank));

    public static CitizenRequest Demote(int member, string rank) => Order("demote", ("member", member), ("rank", rank));

    public static CitizenRequest Job(int member, string job) => Order("assign_job", ("member", member), ("job", job));

    public static CitizenRequest Fire(int member) => Order("fire", ("member", member));

    public static CitizenRequest Jail(int member) => Order("jail", ("member", member));

    public static CitizenRequest Release(int member) => Order("release", ("member", member));

    public static CitizenRequest Court() => new(CitizenAct.Court);

    // ───────────── The war table ─────────────

    /// <summary>The tables the player may stand at (<paramref name="army"/> 0), or the pieces on one.</summary>
    public static CitizenRequest Table(int army = 0) => new(CitizenAct.Tables, army);

    static CitizenRequest Edit(int army, JsonObject edit) => new(CitizenAct.Edit, army, edit.ToJsonString());

    /// <summary>A piece that stands at one place (<paramref name="kind"/> in <see cref="Points"/>).</summary>
    public static CitizenRequest Mark(int army, string kind, int place, string label = "", bool enemy = false) =>
        Edit(army, new JsonObject { ["op"] = "add", ["kind"] = kind, ["side"] = enemy ? "enemy" : "own", ["place"] = place, ["label"] = label });

    /// <summary>A line or an area through places (<paramref name="kind"/> in <see cref="Lines"/>).</summary>
    public static CitizenRequest Route(int army, string kind, IEnumerable<int> places, string label = "", bool enemy = false) =>
        Edit(army, new JsonObject { ["op"] = "add", ["kind"] = kind, ["side"] = enemy ? "enemy" : "own", ["route"] = new JsonArray([.. places.Select(p => (JsonNode?)p)]), ["label"] = label });

    public static CitizenRequest MovePiece(int army, int piece, int place) => Edit(army, new JsonObject { ["op"] = "move", ["id"] = piece, ["place"] = place });

    public static CitizenRequest Label(int army, int piece, string label) => Edit(army, new JsonObject { ["op"] = "label", ["id"] = piece, ["label"] = label });

    public static CitizenRequest Remove(int army, int piece) => Edit(army, new JsonObject { ["op"] = "remove", ["id"] = piece });

    public static CitizenRequest Clear(int army) => Edit(army, new JsonObject { ["op"] = "clear" });

    /// <summary>
    /// What the words after <c>nation table</c> ask for: <c>[army] [add &lt;kind&gt; &lt;place…&gt; [label] | move &lt;piece&gt; &lt;place&gt; | label &lt;piece&gt; &lt;text&gt; | remove &lt;piece&gt; | clear]</c>.
    /// </summary>
    internal static (CitizenRequest? Request, string? Error) ParseTable(IReadOnlyList<string> words)
    {
        const string Usage = "nation table [army [add <kind> <place…> [label] | move <piece> <place> | label <piece> <text> | remove <piece> | clear]]";
        static bool Number(string s, out int n) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);

        if (words.Count == 0) return (Table(), null);
        if (!Number(words[0], out int army)) return (null, Usage);
        if (words.Count == 1) return (Table(army), null);

        string rest = string.Join(' ', words.Skip(3));
        switch (words[1].ToLowerInvariant())
        {
            case "add" when words.Count >= 4 && Number(words[3], out int place) && Points.Contains(words[2]):
                return (Mark(army, words[2], place, string.Join(' ', words.Skip(4))), null);
            case "add" when words.Count >= 5 && Lines.Contains(words[2]):
                var stops = words.Skip(3).TakeWhile(x => Number(x, out _)).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToList();
                return stops.Count < 2 ? (null, "a line goes through at least two places") : (Route(army, words[2], stops, string.Join(' ', words.Skip(3 + stops.Count))), null);
            case "move" when words.Count == 4 && Number(words[2], out int piece) && Number(words[3], out int to):
                return (MovePiece(army, piece, to), null);
            case "label" when words.Count >= 3 && Number(words[2], out int named):
                return (Label(army, named, rest), null);
            case "remove" when words.Count == 3 && Number(words[2], out int gone):
                return (Remove(army, gone), null);
            case "clear" when words.Count == 2:
                return (Clear(army), null);
            default:
                return (null, $"{Usage}  (kinds: {string.Join(", ", Points)}; lines: {string.Join(", ", Lines)})");
        }
    }
}
