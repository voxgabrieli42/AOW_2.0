using System.Globalization;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// What one player may know of their own government (strategic-server/src/realm.js): the court, the money, the edicts, the colonies, the armies
/// and their units, and what is going on in secret as far as their office lets them see. Nobody is told which of their own people are bought.
/// The answer is JSON, in the shape the desktop client's Hall reads.
/// </summary>
/// <remarks>
/// Looking settles the armies' units first (<see cref="Units.SettleUnits"/>), as the server does, so a look belongs on the thread that runs the
/// world, between its days.
/// </remarks>
public static class Realm
{
    static readonly HashSet<string> Plotting = ["conspire", "join_plot", "fund_plot", "rise", "leave_plot"];

    static double R(double v) => JsMath.Round(v);

    static double Pct(double v) => JsMath.Round(100 * v);

    static double Or0(double v) => double.IsNaN(v) ? 0 : v;

    // ── JSON: a null stands where the server's answer has one ──

    static JNode N(double? v) => v is double d ? new JNum(d) : JNull.Instance;

    static JNode S(string? v) => v is not null ? new JStr(v) : JNull.Instance;

    static JNode Or(JNode? v) => v ?? JNull.Instance;

    static JArr Arr<T>(IEnumerable<T> items, Func<T, JNode> each) => new([.. items.Select(each)]);

    static JObj Each<T>(IEnumerable<KeyValuePair<string, T>> map, Func<T, JNode> each)
    {
        var o = new JObj { Ordered = true };
        foreach (var (k, v) in map) o.Add(k, each(v));
        return o;
    }

    /// <summary>
    /// What the orders may name, the same for everybody.
    /// </summary>
    static JObj Choices() => new JObj()
        .Add("kit", Arr(Battles.Kit, k => new JObj().Add("id", k.Key).Add("price", k.Value.Price).Add("perMan", k.Value.PerMan)))
        .Add("panicLaws", Arr(Battles.PanicLaws, S))
        .Add("orders", Arr(Units.UnitOrders.Keys, S))
        .Add("methods", Arr(Empires.Recruitments.Keys, S))
        .Add("movements", Arr(Empires.Movements, S))
        .Add("proposals", Arr(Empires.Proposals, S))
        .Add("sizes", Arr(Units.Sizes, s => new JObj().Add("type", s.Type).Add("from", s.From).Add("leader", s.Lead).Add("second", S(s.Second))));

    /// <summary>
    /// The kinds of order this person could give now. The order itself is checked again when it comes.
    /// </summary>
    public static List<string> MayGive(World w, Faction f, Member m)
    {
        if (m.Jail is not null) return [];

        bool top = Empires.IsSovereign(w, f, m), empire = f.Empire is not null;
        var may = new List<string>();
        foreach (var (k, d) in Empires.Imperial.Concat(Intrigue.Secrets).Concat(Colonies.Colonial).Concat(Spies.Orders))
        {
            bool can = k == "proclaim_empire" ? !empire && m.Rank == "ruler" && Sim.SitesOf(w, f).Count >= Empires.ProclaimAt
                : Plotting.Contains(k) ? m.Rank != "ruler"
                : (empire || d.Any) && (top || (empire && m.Office is not null && d.Who?.Contains(m.Office) == true));
            if (can) may.Add(k);
        }
        if (m.Rank is "ruler" or "marshal" || m.Office == "field_commander") may.Add("raise_army");
        if (m.Rank == "ruler") may.Add("set_panic_law");
        if (top || m.Rank is "steward" or "governor") may.AddRange(["appoint_magistrate", "dismiss_magistrate"]);

        var armies = Armies.ArmiesOf(w, f.Id);
        if (armies.Any(a => Units.Commands(f, m, a))) may.AddRange(["march_army", "retreat_army", "disband_army", "station_troops", "muster_troops", "remount", .. Units.UnitCommands.Keys, .. Duels.Commands.Keys, "war_cry"]);
        else if (m.Rank != "ruler" && armies.Count > 0) // not a commander, but may join a unit, and fight for it with the general's leave
            may.AddRange(["serve_unit", .. Units.PostOf(w, f, m) is not null ? (string[])["duel", "answer_duel", "duel_plan", "duel_withdraw"] : []]);
        return may;
    }

    /// <summary>
    /// The units of an army as they are shown: whole people, the odd ones spread from the first unit on (units.js <c>showUnits</c>).
    /// </summary>
    static JArr ShowUnits(Faction f, Army army)
    {
        var list = Units.UnitsOf(army);
        double[] n = [.. list.Select(u => Math.Floor(u.N))];
        double left = R(army.Troops) - n.Sum();
        for (int i = 0; left > 0 && n.Length > 0; i = (i + 1) % n.Length, left--) n[i]++;

        return new JArr([.. list.Select((u, i) =>
        {
            var size = Units.SizeOf(n[i]);
            var leader = Hierarchy.MemberOf(f, u.Leader.Member);
            var men = (u.Men ?? []).Select(id => Hierarchy.MemberOf(f, id)).OfType<Member>();
            return (JNode)new JObj().Add("id", u.Id).Add("name", u.Name).Add("type", size.Type).Add("troops", n[i]).Add("order", u.Order).Add("special", u.Special)
                .Add("train", Units.TrainOf(army, u)).Add("panic", u.Panic is int p && p != 0)
                .Add("leader", new JObj().Add("title", size.Lead).Add("name", leader is not null ? leader.Name : u.Leader.Name).Add("member", N(leader?.Id)))
                .Add("men", Arr(men, x => new JObj().Add("id", x.Id).Add("name", x.Name)));
        })]);
    }

    static JObj ShowArmy(World w, Faction f, Member m, Army a)
    {
        Units.UnitsOf(a);
        Units.SettleUnits(a);
        var g = Hierarchy.MemberOf(f, a.General);
        var size = Units.SizeOf(a.Troops);
        int? next = a.Path.Count > 0 ? a.Path[0] : null;
        string? title = g is null ? null
            : g.Rank == "ruler" ? Hierarchy.TitleOf(f, Sim.SitesOf(w, f).Count)
            : g.Office is "field_commander" or "cavalry_general" ? Empires.Offices[g.Office].Name
            : size.Lead;
        return new JObj()
            .Add("id", a.Id).Add("name", S(a.Name)).Add("type", size.Type).Add("troops", R(a.Troops)).Add("elite", R(Or0(a.Elite ?? 0))).Add("morale", R(a.Morale))
            .Add("supply", R(a.Supply)).Add("site", a.Site).Add("next", N(next))
            .Add("days", next is int hop ? Math.Max(0, Armies.HopCost(w, a.Site, hop) - a.Progress) : 0)
            .Add("target", N(a.Target)).Add("mission", a.Mission).Add("detached", a.Detached == true)
            .Add("general", g is not null ? new JObj().Add("id", g.Id).Add("name", g.Name).Add("title", title) : JNull.Instance)
            .Add("coming", a.Incoming is { } i ? new JObj().Add("name", S(Hierarchy.MemberOf(f, i.Member)?.Name)).Add("days", i.At - w.Tick) : JNull.Instance)
            .Add("yours", Units.Commands(f, m, a)).Add("units", ShowUnits(f, a))
            .Add("kit", a.Kit is { } kit ? Each(kit, v => new JNum(v)) : JNull.Instance)
            .Add("levy", a.Levy == true).Add("wounded", R(Or0(a.Wounded ?? 0))).Add("horses", Or0(a.Horses ?? 0));
    }

    static JNode Who(Member? m) => m is not null ? new JObj().Add("id", m.Id).Add("name", m.Name) : JNull.Instance;

    static JObj ShowEmpire(World w, Faction f, Empire e) => new JObj()
        .Add("dynasty", e.Dynasty).Add("since", e.Since).Add("heir", Who(Empires.HeirOf(f))).Add("regent", Who(Empires.RegentOf(w, f))).Add("revenue", R(e.Revenue))
        .Add("price", double.Parse(JsNumber.ToFixed(Empires.PriceLevel(f), 2), CultureInfo.InvariantCulture))
        .Add("grain", R(e.Grain)).Add("guard", R(e.Guard)).Add("pay", Pct(e.Pay)).Add("method", e.Method).Add("delegate", e.Delegate)
        .Add("budget", Each(e.Budget, v => new JNum(Pct(v)))).Add("funds", Each(e.Funds, v => new JNum(R(v)))).Add("movements", Each(e.Movements, v => new JNum(Pct(v))))
        .Add("reach", Pct(e.Reach)).Add("ledger", Each(e.Ledger.Last, v => new JNum(R(v))))
        .Add("offices", Arr(Empires.Offices, o => new JObj().Add("id", o.Key).Add("name", o.Value.Name).Add("grade", o.Value.Grade).Add("does", o.Value.Does)
            .Add("holder", Who(f.Members.Find(m => m.Office == o.Key)))))
        .Add("edicts", Arr(e.Edicts.TakeLast(12).Reverse(), x => new JObj().Add("id", x.Id).Add("type", x.Type).Add("text", Empires.Wording(w, x.Text, x.Type, x.Target))
            .Add("stage", x.Stage).Add("by", x.By).Add("until", N(x.Until)).Add("sendable", x.Sent is int sent && sent != 0)))
        .Add("prices", Each(Empires.Edicts.Keys.Select(k => KeyValuePair.Create(k, Empires.EdictCost(f, k))), v => new JNum(v)));

    /// <summary>
    /// One of the nation's spies, as whoever may send them sees them: where they serve and how they stand there.
    /// </summary>
    static JObj ShowAgent(World w, Agent a)
    {
        var g = w.Factions.Get(a.In);
        var x = g is not null ? Hierarchy.MemberOf(g, a.Id) : null;
        return new JObj().Add("id", a.Id).Add("name", a.Name).Add("in", a.In).Add("inName", S(g?.Name)).Add("rank", S(x?.Rank)).Add("job", S(x?.Job))
            .Add("site", N(x?.Site)).Add("siteName", S(x is not null && x.Site >= 0 && x.Site < w.Sites.Count ? w.Sites[x.Site].Name : null))
            .Add("since", a.Since).Add("reports", a.Reports).Add("last", N(a.Last)).Add("jailed", x?.Jail is not null);
    }

    static JObj ShowColony(World w, Faction f, Site s, Colony c) => new JObj()
        .Add("site", s.Id).Add("name", S(s.Name)).Add("kind", c.Kind).Add("men", R(c.Men)).Add("women", R(c.Women)).Add("children", R(c.Children))
        .Add("people", R(Colonies.PeopleOf(c))).Add("houses", Math.Floor(c.Houses)).Add("livestock", R(c.Livestock)).Add("granary", R(c.Granary))
        .Add("weapons", R(c.Weapons)).Add("quartered", R(c.Quartered)).Add("feedsItself", c.SelfSufficient).Add("harvest", c.Harvest).Add("sent", c.Sent)
        .Add("remit", c.Remit).Add("governor", S(Colonies.Officer(f, s, "governor")?.Name)).Add("magistrate", S(Colonies.Officer(f, s, "magistrate")?.Name))
        .Add("lost", Pct(Colonies.Leak(w, f, s)));

    static JObj ShowAbroad(World w, Faction f, Faction g, bool secret)
    {
        double spies = Or0(f.Spies[g.Id]);
        int places = Sim.SitesOf(w, g).Count;
        // Without spies you only know who rules there.
        bool Known(Member x) => x.Rank == "ruler" || x.Jail?.By == f.Id || x.Sway?.By == f.Id
            || (spies >= 0.15 && (!string.IsNullOrEmpty(x.Office) || !string.IsNullOrEmpty(x.House) || Hierarchy.RankLevel[x.Rank] >= 3));
        var o = new JObj()
            .Add("id", g.Id).Add("name", g.Name).Add("empire", g.Empire is not null).Add("places", places).Add("war", Sim.AtWar(w, f.Id, g.Id))
            .Add("ally", Sim.Allied(w, f.Id, g.Id)).Add("favour", Pct(Empires.Likes(g, f.Id))).Add("tribePrice", N(g.Ai && places <= 3 ? Intrigue.TribePrice(w, f, g) : null));
        if (!secret) return o;

        return o.Add("spies", Pct(spies)).Add("people", Arr(g.Members.Where(x => Known(x) && !Empires.Minor(w, x)), x => new JObj()
            .Add("id", x.Id).Add("name", x.Name).Add("style", Empires.StyleOf(w, g, x)).Add("player", x.Kind == "player")
            .Add("hold", x.Sway is { } sway && sway.By == f.Id ? Pct(Math.Max(0, sway.S)) : 0).Add("captive", x.Jail?.By == f.Id)));
    }

    internal static JObj ShowBattle(World w, Battle b)
    {
        var site = w.Sites[b.Site];
        return new JObj()
            .Add("id", b.Id).Add("site", b.Site).Add("ground", site.Terrain ?? "plains").Add("name", $"Battle of {site.Name}").Add("start", b.Start)
            .Add("days", (b.Result?.Day ?? w.Tick) - b.Start).Add("stage", b.Stage).Add("until", N(b.Stage == "fight" || b.Result is not null ? null : b.Until))
            .Add("sides", new JArr([.. b.Sides.Select((s, i) =>
            {
                var armies = Battles.ArmiesIn(w, b, i);
                double troops = 0;
                foreach (var a in armies) troops += a.Troops;
                return (JNode)new JObj().Add("faction", s.Faction).Add("name", S(w.Factions.Get(s.Faction)?.Name)).Add("attacker", i == 0)
                    .Add("leader", Or(s.Leader is { } l ? WorldJson.SideLeader(l) : null)).Add("armies", armies.Count).Add("troops", R(troops))
                    .Add("dead", Each(s.Dead, v => new JNum(R(v)))).Add("wounded", R(s.Wounded)).Add("panics", s.Panics).Add("punished", R(s.Punished)).Add("cried", s.Cried)
                    .Add("roused", s.Heart > w.Tick);
            })]))
            .Add("duel", Duels.Show(w, b))
            .Add("result", b.Result is { } r ? new JObj().Add("winner", N(r.Winner)).Add("day", r.Day).Add("how", r.How) : JNull.Instance)
            .Add("fallen", Arr(b.Fallen.TakeLast(40), x => WorldJson.Fallen(x, 12)))
            .Add("notes", Arr(b.Notes.TakeLast(20), n => new JObj().Add("day", n.Day).Add("text", n.Text)));
    }

    internal static JObj ShowPost(Post p) => new JObj()
        .Add("as", p.As).Add("army", p.Army).Add("armyName", S(p.ArmyName)).Add("unit", N(p.Unit)).Add("name", S(p.Name)).Add("type", p.Type).Add("troops", p.Troops).Add("site", p.Site);

    /// <summary>
    /// The government of <paramref name="f"/> as <paramref name="m"/> may see it.
    /// </summary>
    public static JObj Of(World w, Faction f, Member m)
    {
        var own = Sim.SitesOf(w, f);
        var may = MayGive(w, f, m);
        bool secret = may.Contains("bribe");
        var plot = Intrigue.PlotOf(w, f, m);
        var near = new SortedSet<int>(Sim.BorderFactions(w, f));
        foreach (var x in w.Wars.Values)
        {
            if (x.A == f.Id) near.Add(x.B);
            if (x.B == f.Id) near.Add(x.A);
        }
        if (secret)
        {
            foreach (var g in w.Factions.Values)
            {
                if (g.Members.Any(x => x.Jail?.By == f.Id || x.Sway?.By == f.Id)) near.Add(g.Id);
            }
        }
        static double Order(Member x) => Hierarchy.RankLevel[x.Rank] * 100 + (!string.IsNullOrEmpty(x.Office) ? 50 - Empires.Offices[x.Office].Grade : 0) + (!string.IsNullOrEmpty(x.House) ? 20 : 0);
        var people = f.Members.ToList().SortJs((a, b) => Order(b) - Order(a) is var d && d != 0 ? d : a.Id - b.Id);
        var post = Units.PostOf(w, f, m);

        // Every part that settles the world's armies runs in the server's own order: the battles, then the armies.
        return new JObj()
            .Add("day", w.Tick)
            .Add("you", new JObj().Add("member", m.Id).Add("name", m.Name).Add("rank", m.Rank).Add("office", S(m.Office)).Add("style", Empires.StyleOf(w, f, m))
                .Add("sovereign", Empires.IsSovereign(w, f, m)).Add("jailed", m.Jail is { } j ? new JObj().Add("until", j.Until).Add("offence", j.Offence) : JNull.Instance)
                .Add("post", Or(post is not null ? ShowPost(post) : null)).Add("may", Arr(may, S)))
            .Add("battles", Arr(Battles.BattlesShown(w, f.Id), b => ShowBattle(w, b).Add("room", Duels.Room(w, b, f, m)))) // room: what single combat offers this person there
            .Add("nation", new JObj().Add("panicLaw", Battles.PanicLawOf(f)).Add("faithless", N(f.Faithless > w.Tick ? f.Faithless : null)).Add("id", f.Id).Add("name", f.Name).Add("rank", Sim.RankOf(own.Count)).Add("leader", f.Leader)
                .Add("treasury", R(f.Treasury)).Add("cohesion", R(f.Cohesion)).Add("justice", R(f.Justice)).Add("places", own.Count).Add("capital", f.Capital)
                .Add("laws", Each(f.Laws, S)).Add("memberCap", Hierarchy.MemberCap(w, f)).Add("maxArmies", Armies.MaxArmies(w, f)).Add("inPerson", Units.InPerson(w, f))
                .Add("proclaimAt", Empires.ProclaimAt))
            .Add("empire", f.Empire is { } e ? ShowEmpire(w, f, e) : JNull.Instance)
            .Add("horses", new JObj().Add("stock", Math.Floor(Or0(f.Horses))).Add("stables", HorseRules.StablesOf(w, f))
                .Add("trainers", f.Members.Count(x => x.Job == "horse_trainer" && x.Jail is null)).Add("most", HorseRules.Most)) // horses.js
            .Add("people", Arr(people, x => new JObj().Add("id", x.Id).Add("name", x.Name).Add("player", x.Kind == "player").Add("rank", x.Rank).Add("style", Empires.StyleOf(w, f, x))
                .Add("office", S(x.Office)).Add("house", S(x.House)).Add("age", N(x.Born is not null ? Empires.AgeOf(w, x) : null)).Add("child", Empires.Minor(w, x))
                .Add("skill", Pct(x.Skill)).Add("loyalty", R(x.Loyalty)).Add("site", x.Site).Add("fief", N(x.Fief)).Add("guard", R(Or0(x.Guard ?? 0))).Add("warden", N(x.Warden))
                .Add("colony", x.Colony is { } c ? new JObj().Add("site", c.Site).Add("role", c.Role) : JNull.Instance)
                .Add("away", x.Mission is not null).Add("captive", x.Jail?.By is not null).Add("jailed", x.Jail is not null)))
            .Add("places", Arr(own, s => new JObj().Add("id", s.Id).Add("name", S(s.Name)).Add("garrison", R(s.Garrison)).Add("pop", R(s.Pop)).Add("capital", s.Id == f.Capital)
                .Add("taken", Colonies.NewlyTaken(w, s)).Add("expanded", s.Expanded ?? 0).Add("expandCost", N(f.Empire is not null ? Empires.ExpandCost(f, s) : null))
                .Add("magistrate", Cities.MagistrateOf(w, s) is { } k
                    ? new JObj().Add("name", k.Name).Add("member", N(k.Member)).Add("skill", R(k.Skill * 100)).Add("loyalty", R(k.Loyalty)) : JNull.Instance)
                .Add("works", new JObj().Add("wall", s.Buildings["wall"]).Add("fort", s.Buildings["fort"]).Add("tower", s.Buildings["tower"])
                    .Add("turret", s.Buildings["turret"]).Add("gate", s.Buildings["gate"]))
                .Add("occupied", Cities.IsOccupied(w, s)
                    ? new JObj().Add("hold", Cities.HoldOf(s)).Add("unrest", JsMath.Round((s.Unrest is double u && u != 0 ? u : 0) * 10) / 10).Add("from", N(s.From)) : JNull.Instance)
                .Add("herd", JsMath.Round(Or0(s.Herd))).Add("pasture", HorseRules.HerdCap(s)))) // horses.js: the wild horses round it, and what its land carries
            .Add("colonies", Arr(Colonies.ColoniesOf(w, f), s => ShowColony(w, f, s, s.Colony!)))
            // What the nation's spies have told of other nations' places, and, to whoever may send them, who they are and how they stand there.
            .Add("intel", Arr(f.Intel, e => new JObj().Add("site", e.Site).Add("day", e.Day).Add("by", e.By).Add("owner", N(e.Owner)).Add("garrison", e.Garrison)
                .Add("pop", e.Pop).Add("works", e.Works.Aggregate(new JObj(), (o, kv) => o.Add(kv.Key, kv.Value)))
                .Add("magistrate", e.Magistrate is { } k ? new JObj().Add("name", k.Name).Add("skill", k.Skill).Add("loyalty", k.Loyalty) : JNull.Instance)
                .Add("name", S(w.Sites[e.Site].Name)).Add("ownerName", S(e.Owner is int o ? w.Factions.Get(o)?.Name : null)).Add("age", w.Tick - e.Day)))
            .Add("agents", may.Contains("send_spy") ? Arr(f.Agents, a => ShowAgent(w, a)) : new JArr([]))
            .Add("armies", Arr(Armies.ArmiesOf(w, f.Id), a => ShowArmy(w, f, m, a)))
            .Add("proposals", Arr(f.Proposals ?? [], x => new JObj().Add("id", x.Id).Add("from", x.From).Add("name", S(w.Factions.Get(x.From)?.Name)).Add("what", x.What).Add("until", x.Until)))
            .Add("messengers", Arr(w.Messengers.Values.Where(x => x.Faction == f.Id),
                x => new JObj().Add("id", x.Id).Add("kind", x.Kind).Add("site", x.Site).Add("to", x.To).Add("hops", x.Path.Count)))
            .Add("abroad", Arr(near.Select(id => w.Factions.Get(id)).OfType<Faction>(), g => ShowAbroad(w, f, g, secret)))
            .Add("bands", Arr(Intrigue.BandsNear(w, f), q => new JObj().Add("id", q.Id).Add("size", q.Size).Add("site", q.Site)
                .Add("favour", Pct(Or0(q.Favour is { } fv && fv.TryGet(f.Id, out double v) ? v : 0))).Add("price", Intrigue.BandPrice(w, f, q))))
            .Add("plot", plot is not null
                ? new JObj().Add("id", plot.Id).Add("leads", plot.Leader == m.Id)
                    .Add("people", Arr(plot.People.Select(id => Hierarchy.MemberOf(f, id)?.Name).Where(x => !string.IsNullOrEmpty(x)), S))
                    .Add("support", Pct(plot.Support)).Add("backed", plot.Backers.Any())
                : JNull.Instance)
            .Add("news", Arr(w.Events.Where(x => x.Category == "edict" && x.Faction == f.Id).TakeLast(8).Reverse(), x => new JObj().Add("day", x.Tick).Add("text", x.Text)))
            .Add("choices", Choices());
    }
}
