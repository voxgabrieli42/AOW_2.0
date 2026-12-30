using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// A player's request that cannot be carried out, with the server's code for it and the words the player reads (bridge.js <c>BridgeError</c>).
/// </summary>
public sealed class RequestException(string code, string message, int? status = null) : Exception(message)
{
    public string Code { get; } = code;

    /// <summary>
    /// What it means over HTTP, where the code alone does not say it.
    /// </summary>
    public int? Status { get; } = status;
}

/// <summary>
/// The people behind the nations (the part of strategic-server/src/bridge.js that does not concern its connection): the account of a player by
/// their identity, whether they are at the game, the nation they found or enter, and the orders they give in it. A refusal throws
/// <see cref="RequestException"/> and changes nothing.
/// </summary>
public static class Citizens
{
    static readonly Regex Uid = new(@"\A[A-Za-z0-9_.:-]{1,64}\z", RegexOptions.CultureInvariant);

    static readonly Regex Unwanted = new(@"[\u0000-\u001f\u007f<>]", RegexOptions.CultureInvariant);

    static void Need(bool ok, string code, string message)
    {
        if (!ok) throw new RequestException(code, message);
    }

    // ───────────── What a player sends ─────────────

    public static bool IsUid(string? uid) => uid is not null && Uid.IsMatch(uid);

    /// <summary>
    /// A name other players will read: no control characters or angle brackets, trimmed and cut.
    /// </summary>
    public static string CleanName(string? name, int max = 30)
    {
        string s = JsString.Trim(Unwanted.Replace(name ?? "", ""));
        return s.Length > max ? s[..max] : s;
    }

    static readonly string[] Words = ["type", "job", "rank", "offence", "punishment", "building", "kind", "office", "edict", "proposal", "means", "movement", "method", "order", "role", "as"];

    static readonly string[] Ids = ["member", "site", "from", "to", "army", "general", "faction", "unit", "with", "band", "id", "target"];

    static readonly string[] Amounts = ["amount", "days", "war", "cities", "politics", "horses"];

    /// <summary>
    /// The names every JavaScript object answers to. The server takes none of them for a word of an order, as they would be found in each of its tables.
    /// </summary>
    static readonly HashSet<string> ObjectWords =
    [
        "__defineGetter__", "__defineSetter__", "__lookupGetter__", "__lookupSetter__", "__proto__", "constructor", "hasOwnProperty", "isPrototypeOf",
        "propertyIsEnumerable", "toLocaleString", "toString", "valueOf",
    ];

    static bool IsNum(JsonNode? n, out double v) => JsValue.IsNumber(n, out v) && double.IsFinite(v) && Math.Abs(v) < 1e7;

    /// <summary>
    /// An order as a player sent it, with only the fields the orders know, of the kinds they expect. The giver is never read from it.
    /// </summary>
    public static Order CleanOrder(JsonNode? sent, int? actor = null)
    {
        var o = sent as JsonObject;
        Need(o is not null && JsValue.IsString(o["type"], out _), "bad_order", "order.type is required");
        var clean = new JsonObject();
        foreach (string k in Words)
        {
            if (JsValue.IsString(o![k], out string s)) clean[k] = ObjectWords.Contains(s) ? "?" : s.Length > 40 ? s[..40] : s;
        }
        foreach (string k in (string[])["name", "text"])
        {
            if (JsValue.IsString(o![k], out string s)) clean[k] = CleanName(s, k == "text" ? 160 : 40);
        }
        foreach (string k in Ids)
        {
            if (IsNum(o![k], out double v)) clean[k] = v == Math.Floor(v) ? v : -1; // half an id is nobody's: the server finds nothing under it either
        }
        foreach (string k in Amounts)
        {
            if (IsNum(o![k], out double v)) clean[k] = v;
        }
        foreach (string k in (string[])["on", "force", "levy"])
        {
            if (o![k] is JsonValue b && b.GetValueKind() is JsonValueKind.True or JsonValueKind.False) clean[k] = b.GetValueKind() == JsonValueKind.True;
        }
        if (o!["kit"] is JsonObject kit)
        {
            var known = new JsonObject(); // only known equipment; amounts are checked by Battles.CleanKit
            foreach (var (k, v) in kit.Take(10))
            {
                if (Battles.Kit.Has(k) && (IsNum(v, out _) || (v is JsonValue b && b.GetValueKind() is JsonValueKind.True or JsonValueKind.False))) known[k] = v!.DeepClone();
            }
            clean["kit"] = known;
        }
        if (actor is int a) clean["actor"] = a;
        return ArtOfWar.Core.Order.FromJson(clean);
    }

    // ───────────── Who is there ─────────────

    /// <summary>
    /// A player came to the game: their account, made on the first visit. Someone expelled while away, or whose nation fell, has none now.
    /// </summary>
    public static Account Join(World w, string uid, string? name)
    {
        Need(IsUid(uid), "bad_uid", "uid must be 1-64 letters, digits or _.:-");
        if (w.Accounts.Get(uid) is not { } a)
        {
            a = new Account(new JsonObject { ["uid"] = uid, ["name"] = null, ["faction"] = null, ["member"] = null, ["site"] = null, ["pos"] = null });
            w.Accounts.Set(uid, a);
        }
        a.Data["name"] = CleanName(name) is { Length: > 0 } clean ? clean : uid;
        a.Data["online"] = true;
        Settle(w, a);
        Presence(w, a, true);
        return a;
    }

    /// <summary>
    /// A player left the game. The nation of a ruler who sleeps is under protection.
    /// </summary>
    public static void Leave(World w, Account a)
    {
        if (!a.Online) return;

        a.Data["online"] = false;
        Presence(w, a, false);
    }

    /// <summary>
    /// After a load nobody is at the game yet: the nations players lead sleep until they come (bridge.js <c>markEveryoneOffline</c>).
    /// </summary>
    public static void EveryoneLeft(World w)
    {
        foreach (var a in w.Accounts.Values) a.Data["online"] = false;
        foreach (var f in w.Factions.Values)
        {
            if (f.Kind == "player" && !f.Bot) f.Online = false;
        }
    }

    static void Settle(World w, Account a)
    {
        if (a.Faction is int id && w.Factions.Get(id)?.Members.Any(m => m.Id == a.Member) == true) return;

        a.Faction = null;
        a.Member = null;
    }

    internal static void Presence(World w, Account a, bool online)
    {
        if (a.Faction is int id && w.Factions.Get(id) is { Kind: "player" } f && Hierarchy.RulerOf(f)?.Id == a.Member) Sim.SetPlayerOnline(w, f.Id, online);
    }

    /// <summary>
    /// The nation of a player and their member in it, or null for somebody of no nation (or expelled, or whose nation fell).
    /// </summary>
    public static (Faction Nation, Member Member)? SeatOf(World w, Account a) =>
        a.Faction is int id && w.Factions.Get(id) is { } f && Hierarchy.MemberOf(f, a.Member) is { } m ? (f, m) : null;

    // ───────────── Entering and leaving a nation ─────────────

    /// <summary>
    /// The player founds a nation near a point of the strategic map: on free land, or on a border place that leaves a large nation for them.
    /// </summary>
    public static Faction Found(World w, Account a, string? name, string ruler, double x, double y)
    {
        Need(a.Faction is null, "already_member", "leave your faction first");
        string wanted = CleanName(name, 40) is { Length: > 0 } clean ? clean : $"{ruler}'s Banner";
        Need(!w.UsedNames.Has(wanted), "name_taken", "that faction name is taken");
        var site = NearestFree(w, x, y) ?? Sim.Breakaway(w, x, y);
        Need(site is not null, "no_land", "there is no land left to settle");
        var f = Sim.AddPlayerFaction(w, site!.Id, wanted, ruler);
        a.Faction = f.Id;
        a.Member = Hierarchy.RulerOf(f)!.Id;
        a.Data["site"] = site.Id;
        f.Online = true;
        f.ProtectedUntil = w.Tick + Sim.NewcomerDays;
        return f;
    }

    static Site? NearestFree(World w, double x, double y)
    {
        Site? best = null;
        double least = double.PositiveInfinity;
        foreach (var s in w.Sites)
        {
            if (s.Owner is not null) continue;
            double d = (s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y);
            if (d < least) (best, least) = (s, d);
        }
        return best;
    }

    /// <summary>
    /// The player enters the service of a nation no player leads, as a recruit.
    /// </summary>
    public static Member Enlist(World w, Account a, int faction, string name)
    {
        Need(a.Faction is null, "already_member", "leave your faction first");
        var f = w.Factions.Get(faction);
        Need(f is not null, "no_such_faction", "unknown faction");
        Need(f!.Ai, "closed", "only non-player nations accept recruits this way");
        var r = Hierarchy.IssueOrder(w, f.Id, new Order { Type = "recruit", Name = name, Kind = "player" });
        Need(r.Ok, "refused", r.Reason ?? "refused");
        a.Faction = f.Id;
        a.Member = (int)r["member"]!;
        return Hierarchy.MemberOf(f, a.Member)!;
    }

    /// <summary>
    /// The player leaves their nation. A ruler cannot simply go.
    /// </summary>
    public static void Resign(World w, Account a)
    {
        var f = a.Faction is int id ? w.Factions.Get(id) : null;
        Need(f is not null, "no_faction", "you are not in a faction");
        var m = Hierarchy.MemberOf(f!, a.Member);
        Need(m is null || m.Rank != "ruler", "ruler", "a ruler cannot simply leave; hand over the realm first");
        if (m is not null)
        {
            Duels.Forsake(w, Duels.DuelOf(w, f!, x => x.M == m));
            f!.Members.Remove(m);
        }
        a.Faction = null;
        a.Member = null;
    }

    /// <summary>
    /// An order to the player's nation, given as the member they are: what their rank and office allow is <see cref="Hierarchy.IssueOrder"/>'s to say.
    /// </summary>
    public static OrderResult Order(World w, Account a, JsonNode? order)
    {
        Need(a.Faction is not null, "no_faction", "you are not in a faction");
        var seat = SeatOf(w, a);
        Need(seat is not null, "no_faction", "you are no longer a member");
        return Hierarchy.IssueOrder(w, seat!.Value.Nation.Id, CleanOrder(order, seat.Value.Member.Id));
    }
}
