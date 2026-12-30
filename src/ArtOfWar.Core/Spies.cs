using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// One of a nation's own people serving another nation under cover (strategic-server/src/spies.js <c>f.agents</c>): who they are there
/// (<see cref="Id"/>, the member of that nation), where (<see cref="In"/>), and the person they are at home, kept until they come back.
/// </summary>
public sealed class Agent
{
    public int Id { get; init; }

    public required string Name { get; init; }

    public int In { get; init; }

    public required Member Member { get; init; }

    public int Since { get; init; }

    public int Reports { get; set; }

    public int? Last { get; set; }
}

/// <summary>
/// What a nation's spies last told of a place of another nation (spies.js <c>f.intel</c>), on <see cref="Day"/>.
/// </summary>
public sealed class IntelReport
{
    public int Site { get; init; }

    public int Day { get; init; }

    public required string By { get; init; }

    public int? Owner { get; init; }

    public double Garrison { get; init; }

    public double Pop { get; init; }

    public required JsMap<string, double> Works { get; init; }

    public IntelKeeper? Magistrate { get; init; }
}

public sealed record IntelKeeper(string Name, double Skill, double Loyalty);

/// <summary>
/// Spies who are people (strategic-server/src/spies.js, docs/mechanics/SPIES.md). One of a nation's own goes over to another as a recruit, under the name
/// they always had, and serves it as anybody does: they rise only as its own promotions raise them, and every so often they tell the nation that
/// sent them what they have seen of its places. The higher they rise the more they see, and the closer they are watched; a good magistrate
/// watches closest. Unmasked, they are held captive (their nation may ransom them) or, by a hard nation, put to death. A report still fresh shows
/// the besiegers where the works are weak, and one of them posted in the place their masters besiege opens its gate, once. One who comes to rule
/// the nation they serve rules it for their masters.
/// </summary>
public static class Spies
{
    /// <summary>
    /// Days between two reports.
    /// </summary>
    public const int Report = 10;

    /// <summary>
    /// Days a report helps a siege.
    /// </summary>
    public const int Fresh = 30;

    /// <summary>
    /// Of a nation's people abroad at a time.
    /// </summary>
    public const int MostAgents = 4;

    /// <summary>
    /// Reports a nation keeps, the latest of each place.
    /// </summary>
    const int Keep = 60;

    /// <summary>
    /// No court is larger: one that is this large takes nobody back.
    /// </summary>
    const int Court = 40;

    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    public static IntelReport? IntelOf(Faction f, int site) => f.Intel.Find(x => x.Site == site);

    public static IntelReport? FreshIntel(World w, Faction f, int site) => IntelOf(f, site) is { } x && w.Tick - x.Day <= Fresh ? x : null;

    /// <summary>
    /// Why somebody cannot be sent, or null: only one of the nation's own who is not a player (a person decides for themselves), of no rank above
    /// officer, free, grown, and with nothing else to do.
    /// </summary>
    static string? Unfit(World w, Faction f, Member? m)
    {
        if (m is null) return "unknown member";
        if (m.Kind == "player") return "a player decides for themselves";
        if (Hierarchy.RankLevel[m.Rank] > 2) return "somebody of lower station";
        if (m.Jail is not null) return "that person is locked up";
        if (Empires.Minor(w, m)) return "that is a child";
        if (!string.IsNullOrEmpty(m.Office) || !string.IsNullOrEmpty(m.House) || m.Colony is not null || m.Warden is not null || m.Mission is not null || m.Fief is not null)
            return "they have other duties";
        if (w.Armies.Values.Any(a => a.Faction == f.Id && (a.General == m.Id || (a.Units ?? []).Any(u => u.Leader.Member == m.Id)))) return "they serve in an army";
        if (w.Sites.Any(s => s.Owner == f.Id && s.Magistrate?.Member == m.Id)) return "they keep a place";
        if (Duels.DuelOf(w, f, x => x.M == m) is not null) return Duels.Busy;
        return null;
    }

    public static OrderResult SendSpy(World w, Faction f, Faction? g, Member? m)
    {
        if (g is null || g == f) return Fail("unknown nation");
        if (Newcomer(w, g) || Shielded(g)) return Fail("that nation is under protection");
        if (Unfit(w, f, m) is { } no) return Fail(no);
        if (f.Agents.Count >= MostAgents) return Fail($"at most {MostAgents} of your people abroad at a time");
        if (g.Members.Count >= Hierarchy.MemberCap(w, g)) return Fail("they take on nobody now");
        double cost = JsMath.Round(40 * Empires.PriceLevel(f));
        if (Empires.Available(f, "politics") < cost) return Fail($"it costs {N(cost)} gold");
        Empires.Spend(f, "politics", cost);
        f.Members.Remove(m!);
        var x = Hierarchy.AddMember(w, g, rank: "recruit", name: m!.Name, loyalty: 75);
        x.Skill = m.Skill;
        x.Cover = f.Id;
        f.Agents.Add(new Agent { Id = x.Id, Name = m.Name, In = g.Id, Member = m, Since = w.Tick, Reports = 0, Last = null });
        return OrderResult.Success(("agent", x.Id));
    }

    /// <summary>
    /// Back home: the person they always were, with what they learned; their court takes them back above the number it recruits to, but not
    /// above forty.
    /// </summary>
    static Member? Home(World w, Faction f, Agent a, Member? x)
    {
        var m = a.Member;
        f.Agents.Remove(a);
        if (f.Members.Count >= Court) return null;
        if (x is not null) m.Skill = Math.Max(m.Skill, x.Skill);
        m.Site = f.Capital;
        m.Order = null;
        m.Job = "unassigned";
        f.Members.Add(m);
        return m;
    }

    static bool Fighting(World w, Faction g, Member x) => Duels.DuelOf(w, g, y => y.M == x) is not null;

    public static void StepSpies(World w)
    {
        foreach (var f in w.Factions.Values)
        {
            foreach (var a in f.Agents.ToList()) // somebody who is no longer there: their nation fell, and they come home; or nothing more was heard of them
            {
                var g = w.Factions.Get(a.In);
                if (g is null) Home(w, f, a, null);
                else if (Hierarchy.MemberOf(g, a.Id) is null) f.Agents.Remove(a);
            }
        }
        foreach (var g in w.Factions.Values.ToList())
        {
            foreach (var x in g.Members.ToList())
            {
                if (x.Cover is not int c) continue;
                var f = w.Factions.Get(c);
                var a = f?.Agents.Find(y => y.Id == x.Id);
                if (a is null)
                {
                    x.Cover = null; // nobody they answer to any more: one of this nation's people now
                    continue;
                }
                if (x.Rank == "ruler") // they rule it for their masters
                {
                    x.Sway = new Sway { By = f!.Id, S = 1, How = "controlled" };
                    x.Cover = null;
                    f.Agents.Remove(a);
                    f.Spies[g.Id] = 1;
                    continue;
                }
                if (x.Jail is not null || Fighting(w, g, x)) continue;
                x.Loyalty = Math.Max(x.Loyalty, 75); // they act the part
                var s = x.Site >= 0 && x.Site < w.Sites.Count ? w.Sites[x.Site] : null;
                var keeper = s is not null && s.Owner == g.Id ? Cities.MagistrateOf(w, s) : null;
                double risk = 0.0012 * (1 + Hierarchy.RankLevel[x.Rank]) * (1 + 2 * Intrigue.Watch(w, g)) * (keeper is { } k ? 0.6 + 0.8 * k.Skill * k.Loyalty / 100 : 1) * (1.3 - x.Skill);
                if (w.Rng.Chance(risk))
                {
                    Unmask(w, f!, g, x, a);
                    continue;
                }
                if ((w.Tick - a.Since) % Report == 0) Tell(w, f!, g, x, a);
            }
        }
        foreach (var f in w.Factions.Values)
        {
            if (Empires.Automatic(f) && (w.Tick + f.Id) % 15 == 0) AiSpies(w, f);
        }
    }

    static void Unmask(World w, Faction f, Faction g, Member x, Agent a)
    {
        Battles.RemoveMember(w, g, x); // whatever they led or held there is left without them
        var m = Home(w, f, a, x);
        g.Grudge[f.Id] = Or0(g.Grudge[f.Id]) + 1.5;
        f.Spies[g.Id] = Math.Max(0, Or0(f.Spies[g.Id]) - 0.25);
        if (m is null)
        {
            Log(w, "spy_caught", $"{g.Name} unmasked {x.Name}, a {x.Rank} of its own, as a spy of {f.Name}, and drove them out", new(A: g.Id, B: f.Id, Site: x.Site));
            return;
        }
        if (g.Archetype == "warmonger" && w.Rng.Chance(0.6))
        {
            f.Members.Remove(m);
            Log(w, "spy_caught", $"{g.Name} unmasked {x.Name}, a {x.Rank} of its own, as a spy of {f.Name}, and put them to death", new(A: g.Id, B: f.Id, Site: x.Site));
            return;
        }
        Intrigue.Hold(w, g, f, m); // captive: their nation may ransom them
        Log(w, "spy_caught", $"{g.Name} unmasked {x.Name}, a {x.Rank} of its own, as a spy of {f.Name}, and holds them", new(A: g.Id, B: f.Id, Site: x.Site));
    }

    /// <summary>
    /// What they have seen (spies.js <c>report</c>): the place where they serve; an officer also the land of this nation round it; the great all its
    /// places.
    /// </summary>
    static void Tell(World w, Faction f, Faction g, Member x, Agent a)
    {
        var at = x.Site >= 0 && x.Site < w.Sites.Count ? w.Sites[x.Site] : null;
        var seen = new List<Site>();
        if (at is not null && at.Owner == g.Id) seen.Add(at);
        if (Hierarchy.RankLevel[x.Rank] >= 2 && at is not null)
        {
            foreach (int n in at.Neighbors) if (w.Sites[n].Owner == g.Id) seen.Add(w.Sites[n]);
        }
        if (Hierarchy.RankLevel[x.Rank] >= 3)
        {
            foreach (var s in SitesOf(w, g)) if (!seen.Contains(s)) seen.Add(s);
        }
        foreach (var s in seen) Note(w, f, s, a.Name);
        a.Reports++;
        a.Last = w.Tick;
        f.Spies[g.Id] = Math.Min(1, Or0(f.Spies[g.Id]) + 0.05);
    }

    static void Note(World w, Faction f, Site s, string by)
    {
        var k = Cities.MagistrateOf(w, s);
        var b = s.Buildings;
        int i = f.Intel.FindIndex(y => y.Site == s.Id);
        if (i >= 0) f.Intel.RemoveAt(i);
        f.Intel.Add(new IntelReport
        {
            Site = s.Id, Day = w.Tick, By = by, Owner = s.Owner, Garrison = JsMath.Round(s.Garrison), Pop = JsMath.Round(s.Pop),
            Works = new JsMap<string, double>().Set("wall", b["wall"]).Set("fort", b["fort"]).Set("tower", b["tower"]).Set("turret", b["turret"]).Set("gate", b["gate"]),
            Magistrate = k is { } m ? new IntelKeeper(m.Name, JsMath.Round(m.Skill * 100), JsMath.Round(m.Loyalty)) : null,
        });
        if (f.Intel.Count > Keep) f.Intel.RemoveAt(0);
    }

    /// <summary>
    /// One of nation <paramref name="f"/>'s people inside place <paramref name="s"/>, which f's army is besieging, opens its gate: their cover is
    /// spent, and they go home.
    /// </summary>
    public static bool Betray(World w, Faction f, Site s)
    {
        var g = s.Owner is int o ? w.Factions.Get(o) : null;
        if (g is null) return false;
        var x = g.Members.Find(y => y.Cover == f.Id && y.Site == s.Id && y.Jail is null && y.Rank != "ruler" && Hierarchy.RankLevel[y.Rank] >= 1 && !Fighting(w, g, y));
        var a = x is not null ? f.Agents.Find(y => y.Id == x.Id) : null;
        if (a is null) return false;
        Battles.RemoveMember(w, g, x!);
        Home(w, f, a, x);
        Log(w, "treachery", $"{x!.Name} opened the gate of {SN(w, s.Id)} to the army of {f.Name}: a spy of theirs among the people of {g.Name}", new(A: f.Id, B: g.Id, Site: s.Id));
        return true;
    }

    /// <summary>
    /// The AI sends one of its able people to a nation it is at war with or bears a grudge against, now and then.
    /// </summary>
    static void AiSpies(World w, Faction f)
    {
        if (f.Agents.Count >= 2 || !w.Rng.Chance(0.25)) return;
        var g = w.Factions.Values.FirstOrDefault(x => x != f && !f.Agents.Any(a => a.In == x.Id) && (AtWar(w, f.Id, x.Id) || Or0(f.Grudge[x.Id]) > 0.5) && !Newcomer(w, x) && !Shielded(x));
        if (g is null) return;
        var m = f.Members.Where(x => x.Skill > 0.5 && Unfit(w, f, x) is null).ToList().SortJs((p, q) => q.Skill - p.Skill).FirstOrDefault();
        if (m is not null) SendSpy(w, f, g, m);
    }

    // ───────────── Orders ─────────────

    static readonly string[] Secret = ["chancellor", "envoy_chamberlain", "censor"];

    /// <summary>
    /// The orders that send spies and call them home; also for nations that are no empire.
    /// </summary>
    public static readonly Dictionary<string, Decision> Orders = new()
    {
        ["send_spy"] = new((w, f, m, o) => SendSpy(w, f, o.Faction is int id ? w.Factions.Get(id) : null, Hierarchy.MemberOf(f, o.Member)), Any: true, Who: Secret),
        ["recall_spy"] = new((w, f, m, o) =>
        {
            var a = f.Agents.Find(y => y.Id == o.Member);
            var g = a is not null ? w.Factions.Get(a.In) : null;
            var x = g is not null ? Hierarchy.MemberOf(g, a!.Id) : null;
            if (x is null) return Fail("no such spy of yours");
            if (x.Jail is not null) return Fail("they are locked up there");
            if (x.Rank == "ruler") return Fail("they rule that nation now"); // and from tomorrow they rule it for you
            if (Fighting(w, g!, x)) return Fail(Duels.Busy);
            if (f.Members.Count >= Court) return Fail("your court has no room for them now");
            Battles.RemoveMember(w, g!, x);
            Home(w, f, a!, x);
            Log(w, "court", $"{x.Name} left the service of {g!.Name}", new(Faction: g.Id));
            return OrderResult.Success();
        }, Any: true, Who: Secret),
    };
}
