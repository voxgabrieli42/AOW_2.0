using System.Text.Json.Nodes;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// The planning maps in the headquarters tents of the armies in the field (strategic-server/src/wartable.js): officers of the army's nation and its
/// allies place iron pieces on them. What is on a table is never checked against the world, never public, and goes with its army. The tables are kept
/// in the world as persist.js writes them, so a save goes both ways.
/// </summary>
public static class WarTables
{
    public const int MostMarkers = 300, MostOfNation = 120, MostPoints = 48, MostLetters = 40;

    static readonly JsMap<string, string> Kinds = new JsMap<string, string>().Set("squad", "point").Set("vehicle", "point").Set("camp", "point").Set("fort", "point").Set("city", "point")
        .Set("bridge", "point").Set("road", "line").Set("march", "line").Set("front", "line").Set("occupation", "area");

    static void Need(bool ok, int status, string code, string message)
    {
        if (!ok) throw new RequestException(code, message, status);
    }

    static JsonArray? Entries(World w) => (w.Extra?["warTables"] as JsonObject)?["__map"] as JsonArray;

    static JsonObject? TableOf(World w, int army) =>
        Entries(w)?.OfType<JsonArray>().FirstOrDefault(e => JsValue.IsNumber(e[0], out double id) && id == army)?[1] as JsonObject;

    static JsonArray Markers(JsonObject table) => (JsonArray)table["markers"]!;

    /// <summary>
    /// Takes away the tables whose army is gone.
    /// </summary>
    public static int Sweep(World w)
    {
        if (Entries(w) is not { Count: > 0 } all) return 0;

        var gone = all.Where(e => e is not JsonArray { Count: 2 } t || !JsValue.IsNumber(t[0], out double id) || !w.Armies.Has((int)id)).ToList();
        foreach (var e in gone) all.Remove(e);
        return gone.Count;
    }

    static bool MayUse(World w, Faction f, Army army) => army.Faction == f.Id || Sim.Allied(w, f.Id, army.Faction);

    static Army ArmyFor(World w, Faction f, double id)
    {
        Need(double.IsInteger(id), 400, "bad_request", "army must be an army id");
        var army = Math.Abs(id) <= int.MaxValue ? w.Armies.Get((int)id) : null;
        Need(army is not null, 404, "table_lost", "no such army: its headquarters and war table are gone");
        Need(MayUse(w, f, army!), 403, "not_allowed", "only officers of the army's nation or its allies may stand at this table");
        return army!;
    }

    /// <summary>
    /// The tables this nation's officers may stand at.
    /// </summary>
    public static JArr For(World w, Faction f) => new([.. w.Armies.Values.Where(a => MayUse(w, f, a)).Select(a =>
    {
        var t = TableOf(w, a.Id);
        return (JNode)new JObj().Add("army", a.Id).Add("faction", a.Faction).Add("own", a.Faction == f.Id).Add("site", a.Site).Add("troops", JsMath.Round(a.Troops))
            .Add("markers", t is not null ? Markers(t).Count : 0).Add("rev", t is not null ? JsValue.ToNumber(t["rev"]) : 0);
    })]);

    public static JObj View(World w, Faction f, double armyId)
    {
        var army = ArmyFor(w, f, armyId);
        var t = TableOf(w, army.Id);
        var nations = new JsMap<int, JNode>();
        var markers = new List<JNode>();
        foreach (var m in t is not null ? Markers(t).OfType<JsonObject>() : [])
        {
            int nation = Persist.IntOrNull(m["faction"]) ?? -1;
            if (!nations.Has(nation)) nations.Set(nation, new JObj().Add("id", nation).Add("name", w.Factions.Get(nation)?.Name ?? $"#{nation}").Add("colour", PublicMap.ColourOf(nation)));
            markers.Add(((JObj)WorldJson.Kept(m)!).Add("mine", nation == f.Id));
        }
        return new JObj().Add("army", army.Id).Add("faction", army.Faction).Add("site", army.Site).Add("size", w.Size).Add("day", w.Tick).Add("rev", t is not null ? JsValue.ToNumber(t["rev"]) : 0)
            .Add("nations", new JArr([.. nations.Values])).Add("markers", new JArr(markers));
    }

    // ── one change by one officer ──

    static JsonArray Point(World w, JsonNode? p)
    {
        double x = 0, y = 0;
        Need(p is JsonArray { Count: 2 } a && JsValue.IsNumber(a[0], out x) && JsValue.IsNumber(a[1], out y) && x >= 0 && x <= w.Size && y >= 0 && y <= w.Size, 400, "bad_place",
            $"points are [x, y] inside 0..{JsNumber.ToString(w.Size)}");
        return new JsonArray(JsMath.Round(x * 10) / 10, JsMath.Round(y * 10) / 10);
    }

    static void Shape(World w, JsonObject marker, string kind, JsonObject edit)
    {
        string type = Kinds.Get(kind)!;
        if (type == "point")
        {
            marker["at"] = Point(w, edit["at"]);
            return;
        }
        Need(edit["path"] is JsonArray, 400, "bad_place", $"{kind} needs a path of points");
        var path = (JsonArray)edit["path"]!;
        int least = type == "area" ? 3 : 2;
        Need(path.Count >= least && path.Count <= MostPoints, 400, "bad_place", $"{kind} needs {least} to {MostPoints} points");
        marker["path"] = new JsonArray([.. path.Select(p => (JsonNode?)Point(w, p))]);
    }

    static string Label(JsonNode? v)
    {
        if (!JsValue.IsString(v, out string s)) return "";
        s = JsString.Trim(new string([.. s.Where(c => c is not (<= '\u001f' or '\u007f'))]));
        return s.Length > MostLetters ? s[..MostLetters] : s;
    }

    /// <summary>
    /// One change to the pieces on a table: <c>{ op: add | move | label | remove | clear, … }</c>. Officers change only their own nation's.
    /// </summary>
    public static JObj Edit(World w, Faction f, Member member, double armyId, JsonNode? sent)
    {
        var army = ArmyFor(w, f, armyId);
        Need(sent is JsonObject, 400, "bad_request", "edit must be an object");
        var e = (JsonObject)sent!;
        var t = TableOf(w, army.Id);
        if (t is null)
        {
            w.Extra ??= [];
            if (Entries(w) is null) w.Extra["warTables"] = new JsonObject { ["__map"] = new JsonArray() };
            t = new JsonObject { ["army"] = army.Id, ["rev"] = 0, ["nextId"] = 1, ["markers"] = new JsonArray() };
            Entries(w)!.Add((JsonNode)new JsonArray(army.Id, t));
        }
        var markers = Markers(t);
        JsonObject Ours(JsonNode? id)
        {
            var m = JsValue.IsNumber(id, out double n) ? markers.OfType<JsonObject>().FirstOrDefault(x => JsValue.ToNumber(x["id"]) == n) : null;
            Need(m is not null, 404, "no_marker", "no such piece on the table");
            Need(Persist.IntOrNull(m!["faction"]) == f.Id, 403, "not_yours", "that piece belongs to another nation");
            return m;
        }
        JsValue.IsString(e["op"], out string op);
        switch (op)
        {
            case "add":
            {
                Need(JsValue.IsString(e["kind"], out string kind) && Kinds.Has(kind), 400, "bad_kind", $"kind must be one of {string.Join(", ", Kinds.Keys)}");
                string side = "own";
                Need(e["side"] is null || (JsValue.IsString(e["side"], out side) && side is "own" or "enemy"), 400, "bad_side", "side must be own or enemy");
                Need(markers.Count < MostMarkers, 409, "table_full", "there is no room left on the table");
                Need(markers.OfType<JsonObject>().Count(m => Persist.IntOrNull(m["faction"]) == f.Id) < MostOfNation, 409, "table_full", "your nation has placed all its pieces");
                double id = JsValue.ToNumber(t["nextId"]);
                t["nextId"] = id + 1; // a number is used up also by a piece that turns out to have no place
                var m = new JsonObject { ["id"] = id, ["kind"] = kind, ["side"] = e["side"] is null ? "own" : side, ["faction"] = f.Id, ["author"] = member.Id, ["by"] = member.Name, ["label"] = Label(e["label"]), ["day"] = w.Tick };
                Shape(w, m, kind, e);
                markers.Add((JsonNode)m);
                break;
            }
            case "move":
            {
                var m = Ours(e["id"]);
                Shape(w, m, (string)m["kind"]!, e); // a move refused leaves the piece where it was
                m["day"] = w.Tick;
                break;
            }
            case "label":
                Ours(e["id"])["label"] = Label(e["label"]);
                break;
            case "remove":
                markers.Remove(Ours(e["id"]));
                break;
            case "clear":
                foreach (var m in markers.OfType<JsonObject>().Where(m => Persist.IntOrNull(m["faction"]) == f.Id).ToList()) markers.Remove(m);
                break;
            default:
                Need(false, 400, "bad_op", "op must be add, move, label, remove or clear");
                break;
        }
        t["rev"] = JsValue.ToNumber(t["rev"]) + 1;
        return View(w, f, army.Id);
    }
}
