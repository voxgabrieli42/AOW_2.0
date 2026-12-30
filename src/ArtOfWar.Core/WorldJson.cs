using System.Globalization;
using System.Text;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// A JSON value as the strategic server writes the world: objects keep the order their keys were added in.
/// </summary>
public abstract class JNode;

public sealed class JObj : JNode
{
    public List<KeyValuePair<string, JNode>> Fields { get; } = [];

    /// <summary>
    /// A dictionary whose insertion order the simulation depends on (it iterates over it): kept as is in the canonical form, where the
    /// keys of every other object are sorted.
    /// </summary>
    public bool Ordered { get; init; }

    /// <summary>
    /// Adds a field; a null value is left out, as JavaScript's undefined and null are alike to the server.
    /// </summary>
    public JObj Add(string key, JNode? value)
    {
        if (value is not null) Fields.Add(new(key, value));
        return this;
    }

    public JObj Add(string key, double value) => Add(key, new JNum(value));

    public JObj Add(string key, double? value) => Add(key, value is double v ? new JNum(v) : null);

    public JObj Add(string key, string? value) => Add(key, value is not null ? new JStr(value) : null);

    public JObj Add(string key, bool value) => Add(key, new JBool(value));

    public JObj Add(string key, bool? value) => Add(key, value is bool v ? new JBool(v) : null);
}

public sealed class JArr(List<JNode> items) : JNode
{
    public List<JNode> Items { get; } = items;
}

public sealed class JNum(double value) : JNode
{
    public double Value { get; } = value;
}

public sealed class JStr(string value) : JNode
{
    public string Value { get; } = value;
}

public sealed class JBool(bool value) : JNode
{
    public bool Value { get; } = value;
}

public sealed class JNull : JNode
{
    public static readonly JNull Instance = new();
}

/// <summary>
/// The world as persist.js writes it (<c>serialize</c>): Maps become <c>{"__map": [[key, value], ...]}</c>, Sets
/// <c>{"__set": [...]}</c>, the random generator only its state, and the derived index and caches (<c>bySite</c>, <c>_mods</c>) are
/// left out. <see cref="Canonical"/> writes it for comparison with Node: keys sorted except in the dictionaries whose order matters,
/// nulls left out, NaN and Infinity as words.
/// </summary>
public static class WorldJson
{
    public const int Version = 1;

    // ───────────── Building blocks ─────────────

    static JNum Num(double v) => new(v);

    static JArr Arr<T>(IEnumerable<T> items, Func<T, JNode> f) => new([.. items.Select(f)]);

    static JArr Ints(IEnumerable<int> items) => Arr(items, i => Num(i));

    static JObj MapOf<TKey, TValue>(JsMap<TKey, TValue> map, Func<TKey, JNode> key, Func<TValue, JNode> value) where TKey : notnull =>
        new JObj().Add("__map", Arr(map, e => new JArr([key(e.Key), value(e.Value)])));

    static JObj SetOf<T>(JsSet<T> set, Func<T, JNode> item) where T : notnull => new JObj().Add("__set", Arr(set, item));

    static JNode IntKey(int k) => Num(k);

    static JNode StrKey(string k) => new JStr(k);

    /// <summary>
    /// A JavaScript object keyed by ids: its keys are written as strings, in ascending order as JavaScript keeps them.
    /// </summary>
    static JObj IdObject(JsIdObject<double> o)
    {
        var obj = new JObj();
        foreach (var (k, v) in o) obj.Add(JsNumber.ToString(k), v);
        return obj;
    }

    static JObj Ordered<T>(JsMap<string, T> map, Func<T, JNode> value)
    {
        var obj = new JObj { Ordered = true };
        foreach (var (k, v) in map) obj.Add(k, value(v));
        return obj;
    }

    static JObj Numbers(JsMap<string, double> map) => Ordered(map, v => Num(v));

    // ───────────── The world ─────────────

    /// <summary>
    /// The whole save: <c>{ version, rngState, world }</c>.
    /// </summary>
    public static JObj Save(World w) => new JObj().Add("version", Version).Add("rngState", w.Rng.State).Add("world", Of(w));

    /// <summary>
    /// The world object of a save. <paramref name="parity"/>: the form the parity harness compares every day, without the event log (its
    /// new entries are compared apart) and with a faction's chronicle naming its events by number.
    /// </summary>
    public static JObj Of(World w, bool parity = false)
    {
        var o = new JObj()
            .Add("seed", w.Seed).Add("size", w.Size).Add("tick", w.Tick)
            .Add("sites", Arr(w.Sites, Site))
            .Add("factions", MapOf(w.Factions, IntKey, Faction))
            .Add("squads", MapOf(w.Squads, IntKey, Squad))
            .Add("wars", MapOf(w.Wars, StrKey, War))
            .Add("alliances", SetOf(w.Alliances, StrKey))
            .Add("truces", MapOf(w.Truces, StrKey, v => Num(v)));
        if (!parity) o.Add("events", Arr(w.Events, Event));
        var stats = new JObj().Add("events", Ordered(w.Stats.Events, v => Num(v))).Add("peakEver", w.Stats.PeakEver);
        o.Add("stats", stats)
            .Add("history", Arr(w.History, Summary))
            .Add("seq", w.Seq).Add("nextFactionId", w.NextFactionId).Add("nextSquadId", w.NextSquadId)
            .Add("usedNames", SetOf(w.UsedNames, StrKey))
            .Add("chronicle", MapOf(w.Chronicle, IntKey, c => Chronicle(c, parity)))
            .Add("bots", Ints(w.Bots))
            .Add("routes", MapOf(w.Routes, StrKey, Route))
            .Add("vassals", MapOf(w.Vassals, IntKey, v => new JObj().Add("lord", v.Lord).Add("since", v.Since).Add("until", v.Until)))
            .Add("accounts", MapOf(w.Accounts, StrKey, Account))
            .Add("armies", MapOf(w.Armies, IntKey, Army)).Add("nextArmyId", w.NextArmyId)
            .Add("messengers", MapOf(w.Messengers, IntKey, Messenger)).Add("nextMessengerId", w.NextMessengerId)
            .Add("plots", MapOf(w.Plots, IntKey, Plot)).Add("nextPlotId", w.NextPlotId)
            .Add("bounties", Arr(w.Bounties, Bounty)).Add("nextBountyId", w.NextBountyId).Add("nextMemberId", w.NextMemberId)
            .Add("activity", w.Activity).Add("onlinePlayers", w.OnlinePlayers)
            .Add("botQueue", w.BotQueue is { } q ? Ints(q) : null)
            .Add("battles", w.Battles is { } b ? MapOf(b, IntKey, Battle) : null)
            .Add("nextBattleId", w.NextBattleId);
        if (w.Trade is not null) o.Add("trade", FromJson(w.Trade, "trade"));
        return WithExtra(o, w.Extra);
    }

    public static JObj Event(GameEvent e) => new JObj()
        .Add("seq", e.Seq).Add("tick", e.Tick).Add("type", e.Type).Add("category", e.Category).Add("text", e.Text)
        .Add("faction", e.Faction).Add("a", e.A).Add("b", e.B).Add("site", e.Site);

    static JObj Summary(Summary s) => new JObj()
        .Add("tick", s.Tick).Add("factions", s.Factions).Add("ownedSites", s.OwnedSites).Add("totalSites", s.TotalSites).Add("squads", s.Squads)
        .Add("wars", s.Wars).Add("alliances", s.Alliances).Add("cities", s.Cities).Add("towns", s.Towns).Add("top", s.Top).Add("topSites", s.TopSites);

    static JObj Chronicle(Chronicle c, bool parity) => new JObj()
        .Add("id", c.Id).Add("name", c.Name).Add("leader", c.Leader).Add("archetype", c.Archetype).Add("kind", c.Kind).Add("born", c.Born)
        .Add("died", c.Died).Add("cause", c.Cause).Add("parent", c.Parent)
        .Add("events", parity ? Arr(c.Events, e => Num(e.Seq)) : Arr(c.Events, Event));

    static JObj Site(Site s) => WithExtra(new JObj()
        .Add("id", s.Id).Add("x", s.X).Add("y", s.Y).Add("terrain", s.Terrain).Add("defense", s.Defense).Add("fertility", s.Fertility).Add("ore", s.Ore)
        .Add("name", s.Name).Add("neighbors", Ints(s.Neighbors)).Add("owner", s.Owner).Add("pop", s.Pop).Add("tier", s.Tier).Add("garrison", s.Garrison)
        .Add("buildings", Numbers(s.Buildings))
        .Add("colony", s.Colony is { } c ? Colony(c) : null)
        .Add("conquered", s.Conquered).Add("expanded", s.Expanded).Add("_announced", s.Announced)
        .Add("magistrate", s.Magistrate is { } k ? new JObj().Add("name", k.Name).Add("skill", k.Skill).Add("loyalty", k.Loyalty).Add("since", k.Since).Add("member", k.Member) : null)
        .Add("unrest", s.Unrest).Add("from", s.From).Add("herd", s.Herd).Add("pasture", s.Pasture), s.Extra);

    static JObj Colony(Colony c) => new JObj()
        .Add("kind", c.Kind).Add("since", c.Since).Add("men", c.Men).Add("women", c.Women).Add("children", c.Children).Add("houses", c.Houses)
        .Add("livestock", c.Livestock).Add("granary", c.Granary).Add("weapons", c.Weapons).Add("quartered", c.Quartered).Add("remit", c.Remit)
        .Add("selfSufficient", c.SelfSufficient).Add("harvest", c.Harvest).Add("sent", c.Sent);

    static JObj Faction(Faction f) => WithExtra(new JObj()
        .Add("id", f.Id).Add("kind", f.Kind).Add("ai", f.Ai).Add("bot", f.Bot).Add("archetype", f.Archetype).Add("leader", f.Leader).Add("name", f.Name)
        .Add("capital", f.Capital).Add("treasury", f.Treasury).Add("cohesion", f.Cohesion).Add("parent", f.Parent).Add("born", f.Born)
        .Add("peakSites", f.PeakSites).Add("momentum", f.Momentum).Add("online", f.Online).Add("offlineLosses", f.OfflineLosses)
        .Add("spies", IdObject(f.Spies)).Add("grudge", IdObject(f.Grudge)).Add("agents", Arr(f.Agents, Agent)).Add("intel", Arr(f.Intel, Intel)).Add("horses", f.Horses)
        .Add("members", Arr(f.Members, Member)).Add("laws", Ordered(f.Laws, v => new JStr(v))).Add("justice", f.Justice).Add("research", f.Research)
        .Add("tech", f.Tech)
        .Add("crime", new JObj().Add("committed", f.Crime.Committed).Add("caught", f.Crime.Caught)
            .Add("unpunished", Numbers(f.Crime.Unpunished)).Add("byOffence", Numbers(f.Crime.ByOffence)))
        .Add("favour", f.Favour is { } fv ? IdObject(fv) : null)
        .Add("_spyLog", f.SpyLog is { } sl ? IdObject(sl) : null)
        .Add("_dist", f.Dist is { } d ? MapOf(d, IntKey, v => Num(v)) : null)
        .Add("empire", f.Empire is { } e ? Empire(e) : null)
        .Add("armyCooldown", f.ArmyCooldown).Add("agitated", f.Agitated).Add("spied", f.Spied).Add("protectedUntil", f.ProtectedUntil)
        .Add("panicLaw", f.PanicLaw).Add("faithless", f.Faithless)
        .Add("proposals", f.Proposals is { } ps ? Arr(ps, p => new JObj().Add("id", p.Id).Add("from", p.From).Add("what", p.What).Add("until", p.Until)) : null)
        .Add("nextProposal", f.NextProposal), f.Extra);

    static JObj Member(Member m) => WithExtra(new JObj()
        .Add("id", m.Id).Add("name", m.Name).Add("kind", m.Kind).Add("rank", m.Rank).Add("job", m.Job).Add("site", m.Site).Add("skill", m.Skill)
        .Add("loyalty", m.Loyalty).Add("temper", m.Temper).Add("joined", m.Joined)
        .Add("jail", m.Jail is { } j ? new JObj().Add("until", j.Until).Add("offence", j.Offence).Add("by", j.By) : null)
        .Add("order", m.Order is { } o ? MemberOrder(o) : null)
        .Add("record", m.Record).Add("rebel", m.Rebel)
        .Add("house", m.House).Add("office", m.Office).Add("fief", m.Fief).Add("guard", m.Guard).Add("warden", m.Warden).Add("mission", m.Mission)
        .Add("born", m.Born).Add("ambition", m.Ambition).Add("wealth", m.Wealth).Add("horse", m.Horse)
        .Add("colony", m.Colony is { } c ? new JObj().Add("site", c.Site).Add("role", c.Role) : null)
        .Add("sway", m.Sway is { } s ? new JObj().Add("by", s.By).Add("s", s.S).Add("how", s.How) : null)
        .Add("threatened", m.Threatened).Add("hurt", m.Hurt).Add("cover", m.Cover is int cover ? new JObj().Add("for", cover) : null), m.Extra);

    static JObj Agent(Agent a) => new JObj()
        .Add("id", a.Id).Add("name", a.Name).Add("in", a.In).Add("member", Member(a.Member)).Add("since", a.Since).Add("reports", a.Reports).Add("last", a.Last);

    static JObj Intel(IntelReport x) => new JObj()
        .Add("site", x.Site).Add("day", x.Day).Add("by", x.By).Add("owner", x.Owner).Add("garrison", x.Garrison).Add("pop", x.Pop).Add("works", x.Works.Aggregate(new JObj(), (o, kv) => o.Add(kv.Key, kv.Value))) // not "buildings": its keys are sorted
        .Add("magistrate", x.Magistrate is { } k ? new JObj().Add("name", k.Name).Add("skill", k.Skill).Add("loyalty", k.Loyalty) : null);

    static JObj MemberOrder(MemberOrder o) => new JObj()
        .Add("type", o.Type).Add("site", o.Site).Add("building", o.Building).Add("from", o.From).Add("to", o.To).Add("amount", o.Amount)
        .Add("remaining", o.Remaining).Add("issued", o.Issued);

    static JObj Empire(Empire e) => new JObj()
        .Add("since", e.Since).Add("dynasty", e.Dynasty).Add("method", e.Method).Add("pay", e.Pay)
        .Add("budget", Numbers(e.Budget)).Add("funds", Numbers(e.Funds)).Add("grain", e.Grain).Add("guard", e.Guard)
        .Add("edicts", Arr(e.Edicts, Edict)).Add("nextEdict", e.NextEdict).Add("movements", Numbers(e.Movements)).Add("reach", e.Reach)
        .Add("delegate", e.Delegate)
        .Add("ledger", new JObj().Add("now", Numbers(e.Ledger.Now)).Add("last", Numbers(e.Ledger.Last)))
        .Add("revenue", e.Revenue);

    static JObj Edict(Edict x) => new JObj()
        .Add("id", x.Id).Add("type", x.Type).Add("text", x.Text).Add("target", x.Target).Add("by", x.By).Add("issued", x.Issued).Add("stage", x.Stage)
        .Add("at", x.At).Add("force", x.Force).Add("sent", x.Sent).Add("until", x.Until);

    static JObj Squad(Squad q) => new JObj()
        .Add("id", q.Id).Add("size", q.Size).Add("site", q.Site).Add("born", q.Born).Add("favour", q.Favour is { } fv ? IdObject(fv) : null);

    static JObj War(War x) => new JObj()
        .Add("a", x.A).Add("b", x.B).Add("start", x.Start).Add("exh", IdObject(x.Exh)).Add("score", IdObject(x.Score)).Add("civil", x.Civil).Add("reason", x.Reason);

    static JObj Route(TradeRoute r) => new JObj()
        .Add("a", r.A).Add("b", r.B).Add("path", Ints(r.Path)).Add("since", r.Since).Add("volume", r.Volume).Add("guard", r.Guard).Add("raided", r.Raided)
        .Add("caravans", r.Caravans);

    static JObj Account(Account a) => (JObj)FromJson(a.Data, "")!;

    static readonly HashSet<string> OrderedKeys = ["laws", "unpunished", "byOffence", "budget", "funds", "movements", "now", "last", "dead", "kit", "buildings", "events"];

    /// <summary>
    /// JSON kept as it was read (accounts, fields this model does not know). An object named like one of the ordered dictionaries keeps
    /// its order in the canonical form, as canon.mjs does; <c>session</c> and <c>_mods</c> are never written, as in persist.js.
    /// </summary>
    static JNode? FromJson(System.Text.Json.Nodes.JsonNode? n, string key)
    {
        switch (n)
        {
            case null:
                return null;
            case System.Text.Json.Nodes.JsonObject o:
            {
                var obj = new JObj { Ordered = OrderedKeys.Contains(key) };
                foreach (var (k, v) in o)
                {
                    if (k is "session" or "_mods") continue;
                    obj.Add(k, FromJson(v, k));
                }
                return obj;
            }
            case System.Text.Json.Nodes.JsonArray a:
                return new JArr([.. a.Select(x => FromJson(x, "") ?? JNull.Instance)]);
            default: // read from a save, or set by the simulation (an account's faction): either way by its kind, not by what holds it
                return n.GetValueKind() switch
                {
                    System.Text.Json.JsonValueKind.Number => new JNum(Persist.NumberOrNull(n)!.Value),
                    System.Text.Json.JsonValueKind.String => new JStr(n.GetValue<string>()),
                    System.Text.Json.JsonValueKind.True => new JBool(true),
                    System.Text.Json.JsonValueKind.False => new JBool(false),
                    _ => null,
                };
        }
    }

    /// <summary>
    /// JSON the world keeps without knowing it, to be shown; null for none.
    /// </summary>
    internal static JNode? Kept(System.Text.Json.Nodes.JsonNode? n) => FromJson(n, "");

    static JObj WithExtra(JObj o, System.Text.Json.Nodes.JsonObject? extra)
    {
        if (extra is null) return o;
        foreach (var (k, v) in extra)
        {
            if (k is "session" or "_mods") continue;
            o.Add(k, FromJson(v, k));
        }
        return o;
    }

    static JObj Army(Army a) => WithExtra(new JObj()
        .Add("id", a.Id).Add("faction", a.Faction).Add("general", a.General).Add("troops", a.Troops).Add("elite", a.Elite).Add("morale", a.Morale)
        .Add("supply", a.Supply).Add("site", a.Site).Add("path", Ints(a.Path)).Add("progress", a.Progress).Add("mission", a.Mission).Add("target", a.Target)
        .Add("born", a.Born).Add("idleSince", a.IdleSince).Add("fought", a.Fought)
        .Add("kit", a.Kit is { } k ? Numbers(k) : null)
        .Add("levy", a.Levy).Add("detached", a.Detached).Add("name", a.Name)
        .Add("units", a.Units is { } us ? Arr(us, Unit) : null).Add("nextUnit", a.NextUnit)
        .Add("incoming", a.Incoming is { } i ? new JObj().Add("member", i.Member).Add("at", i.At) : null)
        .Add("wounded", a.Wounded).Add("discipline", a.Discipline).Add("cross", a.Cross).Add("horses", a.Horses), a.Extra);

    static JObj Unit(Unit u) => new JObj()
        .Add("id", u.Id).Add("name", u.Name).Add("n", u.N).Add("order", u.Order)
        .Add("leader", new JObj().Add("name", u.Leader.Name).Add("skill", u.Leader.Skill).Add("member", u.Leader.Member))
        .Add("special", u.Special).Add("train", u.Train).Add("panic", u.Panic).Add("xp", u.Xp).Add("men", u.Men is { } men ? Ints(men) : null);

    static JObj Messenger(Messenger m) => new JObj()
        .Add("id", m.Id).Add("kind", m.Kind).Add("faction", m.Faction).Add("site", m.Site).Add("to", m.To).Add("toFaction", m.ToFaction)
        .Add("path", Ints(m.Path)).Add("progress", m.Progress)
        .Add("load", new JObj().Add("home", m.Load.Home).Add("grain", m.Load.Grain).Add("cats", m.Load.Cats).Add("weapons", m.Load.Weapons)
            .Add("proposal", m.Load.Proposal).Add("type", m.Load.Type).Add("text", m.Load.Text).Add("target", m.Load.Target))
        .Add("member", m.Member).Add("left", m.Left);

    static JObj Plot(Plot p) => new JObj()
        .Add("id", p.Id).Add("faction", p.Faction).Add("leader", p.Leader).Add("people", Ints(p.People)).Add("support", p.Support).Add("secrecy", p.Secrecy)
        .Add("backers", IdObject(p.Backers)).Add("born", p.Born).Add("stirred", p.Stirred);

    static JObj Bounty(Bounty b) => new JObj()
        .Add("id", b.Id).Add("issuer", b.Issuer).Add("target", b.Target).Add("amount", b.Amount).Add("placed", b.Placed).Add("expires", b.Expires);

    static JObj Battle(Battle b) => new JObj()
        .Add("id", b.Id).Add("site", b.Site).Add("start", b.Start).Add("sides", Arr(b.Sides, Side)).Add("stage", b.Stage).Add("until", b.Until)
        .Add("notes", Arr(b.Notes, n => new JObj().Add("day", n.Day).Add("text", n.Text)))
        .Add("fallen", Arr(b.Fallen, r => Fallen(r)))
        .Add("duel", b.Duel is { } d ? Duel(d) : null).Add("duels", b.Duels is { } ds ? Arr(ds, Duel) : null)
        .Add("result", b.Result is { } r ? new JObj().Add("winner", r.Winner).Add("day", r.Day).Add("how", r.How) : null)
        .Add("begun", b.Begun).Add("orders", b.Orders);

    static JObj Side(BattleSide s) => new JObj()
        .Add("faction", s.Faction).Add("armies", Ints(s.Armies)).Add("dead", Numbers(s.Dead)).Add("wounded", s.Wounded).Add("panics", s.Panics)
        .Add("punished", s.Punished).Add("cried", s.Cried).Add("criedOn", s.CriedOn)
        .Add("leader", s.Leader is { } l ? SideLeader(l) : null).Add("out", s.Out is { } gone ? Ints(gone) : null).Add("heart", s.Heart).Add("leave", s.Leave);

    internal static JObj SideLeader(SideLeader l) => new JObj()
        .Add("id", l.Id).Add("name", l.Name).Add("rank", l.Rank).Add("player", l.Player).Add("legend", l.Legend).Add("horse", l.Horse)
        .Add("umbrella", l.Umbrella).Add("guard", l.Guard);

    static JObj Duel(Duel d) => new JObj()
        .Add("by", d.By).Add("from", d.From).Add("to", d.To)
        .Add("names", Two(d.Names, Text)).Add("answer", d.Answer == DuelAnswer.None ? null : Duels.AnswerJson(d.Answer)).Add("day", d.Day).Add("amid", d.Amid).Add("until", d.Until)
        .Add("winner", d.Winner).Add("loser", d.Loser).Add("fate", d.Fate).Add("kept", d.Kept).Add("exchange", d.Exchange).Add("began", d.Began)
        .Add("full", Two(d.Full, x => Num(x))).Add("marks", Two(d.Marks, x => Num(x))).Add("mounted", d.Mounted).Add("thrown", d.Thrown).Add("weaker", d.Weaker)
        .Add("blows", d.Blows is { } blows ? Arr(blows, Duels.BlowJson) : null).Add("plans", Two(d.Plans, Text)).Add("wills", Two(d.Wills, Text)).Add("mercies", Two(d.Mercies, Text))
        .Add("cheers", Two(d.Cheers, x => x is int at ? Num(at) : JNull.Instance)).Add("strike", d.Strike).Add("foul", d.Foul).Add("over", d.Over).Add("end", d.End);

    static JArr? Two<T>(T[]? two, Func<T, JNode> each) => two is null ? null : Duels.Pair(two, each);

    static JNode Text(string? s) => s is not null ? new JStr(s) : JNull.Instance;

    internal static JObj Fallen(Fallen r, int wounds = int.MaxValue) => new JObj()
        .Add("id", r.Id).Add("name", r.Name).Add("faction", r.Faction).Add("player", r.Player).Add("rank", r.Rank)
        .Add("wounds", Arr(r.Wounds.Take(wounds), x => new JObj().Add("day", x.Day).Add("type", x.Type)))
        .Add("first", r.First).Add("state", r.State).Add("since", r.Since).Add("died", r.Died).Add("cause", r.Cause).Add("revived", r.Revived);

    /// <summary>
    /// The canonical text of any JSON text, by the same rules (used to compare a save as Node wrote it with the same save written back by
    /// C#).
    /// </summary>
    public static string CanonicalOfJson(string json) => Canonical(FromJson(System.Text.Json.Nodes.JsonNode.Parse(json), "") ?? JNull.Instance);

    // ───────────── The parity harness ─────────────

    /// <summary>
    /// One day as the parity harness compares it (tools/trace/canon.mjs <c>dayText</c>): the generator's state and the world, the events
    /// logged since <paramref name="lastSeq"/>, and how many the log holds.
    /// </summary>
    public static string DayText(World w, int lastSeq)
    {
        var sb = new StringBuilder("{\"rngState\":");
        Write(sb, Num(w.Rng.State), canonical: true);
        sb.Append(",\"world\":");
        Write(sb, Of(w, parity: true), canonical: true);
        sb.Append("}\n");
        Write(sb, Arr(w.Events.Where(e => e.Seq > lastSeq), Event), canonical: true);
        sb.Append('\n').Append(w.Events.Count.ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    /// <summary>
    /// The first 16 hex digits of the SHA-256 of a day's text, as canon.mjs <c>hash</c> gives them.
    /// </summary>
    public static string Hash(string text) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    // ───────────── Writing ─────────────

    /// <summary>
    /// The text the parity harness compares: keys sorted (ordinal) except in ordered dictionaries, numbers as JavaScript prints them,
    /// NaN and the infinities as words, strings escaped as JSON.stringify escapes them.
    /// </summary>
    public static string Canonical(JNode n)
    {
        var sb = new StringBuilder();
        Write(sb, n, canonical: true);
        return sb.ToString();
    }

    /// <summary>
    /// JSON, as persist.js writes a save (NaN and the infinities become null, as JSON.stringify writes them).
    /// </summary>
    public static string Json(JNode n)
    {
        var sb = new StringBuilder();
        Write(sb, n, canonical: false);
        return sb.ToString();
    }

    static void Write(StringBuilder sb, JNode n, bool canonical)
    {
        switch (n)
        {
            case JObj o:
            {
                IEnumerable<KeyValuePair<string, JNode>> fields = canonical && !o.Ordered ? o.Fields.OrderBy(f => f.Key, StringComparer.Ordinal) : o.Fields;
                sb.Append('{');
                bool first = true;
                foreach (var (k, v) in fields)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Quote(sb, k);
                    sb.Append(':');
                    Write(sb, v, canonical);
                }
                sb.Append('}');
                break;
            }
            case JArr a:
            {
                sb.Append('[');
                for (int i = 0; i < a.Items.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    Write(sb, a.Items[i], canonical);
                }
                sb.Append(']');
                break;
            }
            case JNum x:
                if (double.IsFinite(x.Value)) sb.Append(JsNumber.ToString(x.Value));
                else sb.Append(!canonical ? "null" : double.IsNaN(x.Value) ? "NaN" : x.Value > 0 ? "Infinity" : "-Infinity");
                break;
            case JStr s:
                Quote(sb, s.Value);
                break;
            case JBool b:
                sb.Append(b.Value ? "true" : "false");
                break;
            default:
                sb.Append("null");
                break;
        }
    }

    /// <summary>
    /// A string as JSON.stringify writes it: quotes, backslashes and control characters escaped, lone surrogates as \u escapes, everything
    /// else as it is.
    /// </summary>
    static void Quote(StringBuilder sb, string s)
    {
        sb.Append('"');
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                    {
                        sb.Append(c).Append(s[i + 1]);
                        i++;
                    }
                    else if (char.IsSurrogate(c))
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }
                    break;
            }
        }
        sb.Append('"');
    }
}
