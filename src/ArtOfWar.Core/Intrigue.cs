using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// What happens behind the throne (strategic-server/src/intrigue.js): people of other courts are bribed, threatened or abducted until they
/// serve another nation; conspirators prepare a rebellion in secret; and bandits and small peoples are won over by force, gold or good
/// will. A person behind a character decides for themselves: nothing here ever controls, bribes or abducts a player.
/// </summary>
public static class Intrigue
{
    const int CaptiveDays = 120;

    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    static bool Has(string? s) => !string.IsNullOrEmpty(s);

    /// <summary>
    /// How hard, and how useful, somebody is to turn.
    /// </summary>
    static double Worth(Member m) =>
        m.Rank == "ruler" ? 4 : Has(m.Office) ? 4 - Empires.Offices[m.Office!].Grade : Has(m.House) ? 1.5 : Hierarchy.RankLevel[m.Rank] >= 3 ? 1.5 : 0.7;

    internal static double Watch(World w, Faction g) =>
        Clamp(0.12 + 0.4 * Empires.Weight(w, g, "censor") + 0.1 * Empires.Weight(w, g, "guard_chamberlain"), 0, 0.7);

    /// <summary>
    /// The target of a secret move: a nation and one of its people. Returns an error text, or null.
    /// </summary>
    static string? Forbidden(World w, Faction f, Faction? g, Member? t)
    {
        if (g is null || g == f) return "unknown nation";
        if (t is null) return "unknown person";
        if (t.Kind == "player") return "a player decides for themselves";
        if (Newcomer(w, g) || Shielded(g)) return "that nation is under protection";
        if (Empires.Minor(w, t)) return "that is a child";
        if (t.Jail is not null) return "that person is locked up";
        return null;
    }

    static double Turn(Member m, Faction f, double by, string how)
    {
        if (m.Sway is { } sway && sway.By != f.Id) // first the hold of the other master must break
        {
            sway.S -= by;
            if (sway.S > 0) return sway.S;
            m.Sway = new Sway { By = f.Id, S = Math.Min(1, -sway.S), How = how };
        }
        else
        {
            m.Sway = new Sway { By = f.Id, S = Clamp(Or0(m.Sway?.S ?? 0) + by, 0, 1), How = how };
        }
        return m.Sway.S;
    }

    static void Caught(World w, Faction f, Faction g, Member t, string what)
    {
        g.Grudge[f.Id] = Or0(g.Grudge[f.Id]) + 0.8;
        f.Spies[g.Id] = Math.Max(0, Or0(f.Spies[g.Id]) - 0.25);
        Log(w, "scandal", $"{g.Name} uncovered an attempt by {f.Name} to {what} {t.Name}", new(A: g.Id, B: f.Id, Site: g.Capital));
    }

    static OrderResult CaughtResult() => OrderResult.Success(("caught", true));

    public static OrderResult Bribe(World w, Faction f, Faction? g, Member? t, double? amount)
    {
        if (Forbidden(w, f, g, t) is { } no) return Fail(no);
        if (!(amount >= 10 && amount <= 20000)) return Fail("from 10 to 20000 gold");
        double a = amount!.Value;
        if (Empires.Available(f, "politics") < a) return Fail("not enough gold");
        Empires.Spend(f, "politics", a);
        if (w.Rng.Chance(Watch(w, g!) * (0.3 + t!.Loyalty / 130)))
        {
            Caught(w, f, g!, t, "bribe");
            return CaughtResult();
        }
        t.Wealth = Or0(t.Wealth ?? 0) + a; // they ask for what their own state could pay
        double by = (a / (70 * Worth(t) * Empires.PriceLevel(g!))) * (1.25 - t.Loyalty / 100) * (0.6 + (t.Ambition ?? 0.5));
        return OrderResult.Success(("hold", JsMath.Round(100 * Math.Max(0, Turn(t, f, by, "bribed")))));
    }

    public static OrderResult Threaten(World w, Faction f, Faction? g, Member? t)
    {
        if (Forbidden(w, f, g, t) is { } no) return Fail(no);
        double ratio = PowerOf(w, f) / (PowerOf(w, g!) + 1);
        bool near = Armies.ArmiesOf(w, f.Id).Any(a => a.Site == t!.Site || w.Sites[a.Site].Neighbors.Contains(t.Site));
        if (ratio < 1.3 && !near) return Fail("nobody there fears you: be much stronger, or bring an army close");
        if (t!.Threatened > w.Tick) return Fail("they were threatened a short while ago");
        t.Threatened = w.Tick + 20;
        if (w.Rng.Chance(Watch(w, g!) * 0.8))
        {
            Caught(w, f, g!, t, "intimidate");
            t.Loyalty = Clamp(t.Loyalty + 5, 0, 100);
            return CaughtResult();
        }
        double by = (0.12 + 0.1 * Math.Min(3, ratio) + (near ? 0.15 : 0)) * (1.2 - 0.6 * t.Temper) / Math.Max(1, Worth(t) / 2);
        return OrderResult.Success(("hold", JsMath.Round(100 * Math.Max(0, Turn(t, f, by, "intimidated")))));
    }

    /// <summary>
    /// Nation <paramref name="f"/> holds <paramref name="t"/> of nation <paramref name="g"/> from now on, until a ransom or the day they are let go.
    /// </summary>
    internal static void Hold(World w, Faction f, Faction g, Member t)
    {
        t.Jail = new Jail { Until = w.Tick + CaptiveDays, Offence = $"held by {f.Name}", By = f.Id };
        t.Order = null;
        g.Cohesion -= t.Rank == "ruler" ? 12 : t.House == "heir" ? 6 : 2;
        g.Grudge[f.Id] = Or0(g.Grudge[f.Id]) + 1;
    }

    public static OrderResult Abduct(World w, Faction f, Faction? g, Member? t)
    {
        if (Forbidden(w, f, g, t) is { } no) return Fail(no);
        if (Or0(f.Spies[g!.Id]) < 0.4) return Fail("you need a spy network there first (40%)");
        if (Empires.Available(f, "politics") < 60) return Fail("the kidnappers want 60 gold");
        Empires.Spend(f, "politics", 60);
        double guarded = t!.Rank == "ruler" ? 3 : Has(t.House) ? 1.8 : 1;
        var at = w.Sites[t.Site];
        double p = Clamp((0.2 + 0.5 * f.Spies[g.Id]) / (guarded * (1 + Or0(g.Empire?.Guard ?? 0) * (t.Site == g.Capital ? 0.02 : 0) + at.Garrison * 0.005)), 0.02, 0.8);
        if (!w.Rng.Chance(p))
        {
            Caught(w, f, g, t, "abduct");
            return CaughtResult();
        }
        Hold(w, f, g, t);
        Log(w, "abduction", $"{Empires.StyleOf(w, g, t)} {t.Name} of {g.Name} was carried off from {SN(w, t.Site)}", new(B: g.Id, Site: t.Site)); // nobody knows by whom
        return OrderResult.Success(("captive", t.Id));
    }

    static (Faction G, Member T)? CaptiveOf(World w, Faction f, Order o)
    {
        var g = o.Faction is int gi ? w.Factions.Get(gi) : null;
        var t = g is not null ? Hierarchy.MemberOf(g, o.Member) : null;
        return t?.Jail?.By == f.Id ? (g!, t) : null;
    }

    static void LetGo(World w, Faction f, Faction g, Member t, string how)
    {
        t.Jail = null;
        if (how == "puppet")
        {
            t.Sway = new Sway { By = f.Id, S = Math.Min(1, Math.Max(t.Sway?.By == f.Id ? t.Sway.S : 0, 0.45) + 0.3), How = "controlled" };
            Log(w, "spy", $"{t.Name} of {g.Name} went home as a servant of {f.Name}", new(A: f.Id, B: g.Id));
        }
        Log(w, "court", $"{t.Name} came home to {g.Name}", new(Faction: g.Id));
    }

    // ───────────── What a controlled person does for the one who holds them ─────────────

    /// <summary>
    /// No emperor or counsellor-in-chief signs a war against their own master.
    /// </summary>
    public static bool HeldBack(World w, int a, int b)
    {
        var f = w.Factions.Get(a);
        if (f is null || !Empires.Automatic(f)) return false;

        foreach (var m in (Member?[])[Hierarchy.RulerOf(f), f.Empire is not null ? Empires.Holder(w, f, "chancellor") : null])
        {
            if (Empires.Controlled(m) && m!.Sway!.By == b) return true;
        }
        return false;
    }

    static void ServeMaster(World w, Faction f, Member m)
    {
        var g = w.Factions.Get(m.Sway!.By);
        if (g is null || g == f || m.Sway.S <= 0)
        {
            m.Sway = null;
            return;
        }
        m.Sway.S -= 0.0016;
        if (!Empires.Controlled(m)) return;

        g.Spies[f.Id] = Math.Min(1, Math.Max(Or0(g.Spies[f.Id]), 0.35 + 0.12 * Worth(m)));
        if (m.Office == "treasurer" || m.Rank == "ruler")
        {
            double x = Math.Max(0, f.Treasury) * (m.Rank == "ruler" ? 0.002 : 0.001);
            f.Treasury -= x;
            g.Treasury += x;
        }
        if (m.Office == "guard_chamberlain" && f.Empire!.Guard > 2) f.Empire.Guard *= 0.995;
        if (m.Rank == "ruler" && m.Sway.S > 0.85 && !w.Vassals.Has(f.Id) && !AtWar(w, f.Id, g.Id) && Empires.Automatic(f)
            && SitesOf(w, g).Count >= SitesOf(w, f).Count / 2.0 && w.Rng.Chance(0.004))
            MakeVassal(w, g.Id, f.Id, 300);
        var army = m.Rank != "ruler" && AtWar(w, f.Id, g.Id) ? Armies.ArmiesOf(w, f.Id).Find(a => a.General == m.Id) : null; // a ruler does not leave their nation without one
        if (army is not null && army.Mission != "return" && w.Rng.Chance(0.03)) // the general's price
        {
            if (m.Sway.S > 0.85 && g.Members.Count < Hierarchy.MemberCap(w, g))
            {
                f.Members.SpliceOut(m);
                Empires.ClearCourt(m);
                m.Sway = null;
                m.Rank = "officer";
                m.Site = g.Capital;
                m.Loyalty = 55;
                g.Members.Add(m);
                army.Faction = g.Id;
                army.Path = [];
                army.Mission = "idle";
                army.IdleSince = w.Tick;
                Log(w, "defection", $"{m.Name} went over to {g.Name} with the army of {f.Name} at {SN(w, army.Site)}", new(A: g.Id, B: f.Id, Site: army.Site));
                return;
            }
            Armies.RetreatArmy(w, army.Id);
        }
        if (w.Rng.Chance(0.012 * Watch(w, f) * (2 - m.Sway.S))) // the Censorate at work
        {
            string by = g.Name;
            m.Sway = null;
            f.Grudge[g.Id] = Or0(f.Grudge[g.Id]) + 0.8;
            if (m.Rank != "ruler")
            {
                m.Jail = new Jail { Until = w.Tick + 60, Offence = "corruption" };
                m.Office = null;
                m.Loyalty = Clamp(m.Loyalty - 10, 0, 100);
            }
            Log(w, "scandal", $"The Censorate of {f.Name} proved that {m.Name} served {by}", new(A: f.Id, B: g.Id, Site: f.Capital));
        }
    }

    // ───────────── Secret rebellions ─────────────

    public static Plot? PlotOf(World w, Faction f, Member m) => w.Plots.Values.FirstOrDefault(p => p.Faction == f.Id && p.People.Contains(m.Id));

    public static OrderResult Conspire(World w, Faction f, Member m)
    {
        if (m.Rank == "ruler") return Fail("the ruler cannot plot against themselves");
        if (m.Jail is not null || Empires.Minor(w, m)) return Fail("not now");
        if (PlotOf(w, f, m) is not null) return Fail("you are already in a plot");
        if (SitesOf(w, f).Count < 3) return Fail("the nation is too small to split");
        int id = w.NextPlotId++ * 10000 + w.Rng.Int(10000);
        var p = new Plot { Id = id, Faction = f.Id, Leader = m.Id, People = [m.Id], Support = 0.05, Secrecy = 1, Born = w.Tick };
        w.Plots.Set(p.Id, p);
        return OrderResult.Success(("plot", p.Id));
    }

    public static int? SeatOf(World w, Faction f, Member m) =>
        m.Fief is int fief && fief != f.Capital ? fief
        : m.Site != f.Capital && m.Site >= 0 && m.Site < w.Sites.Count && w.Sites[m.Site].Owner == f.Id ? m.Site
        : null;

    public static OrderResult Rise(World w, Plot p)
    {
        var f = w.Factions.Get(p.Faction)!;
        var m = Hierarchy.MemberOf(f, p.Leader)!;
        if (p.Support < 0.5) return Fail("too few would follow you yet (50% needed)");
        if (SitesOf(w, f).Count < 3) return Fail("the nation is too small to split");
        if (m.Jail is not null) return Fail("you are locked up");
        if (m.Kind != "player" && !f.Ai) return Fail("only a nation led by the computer splits by itself");
        if (Shielded(f)) return Fail("that nation is asleep and under protection");
        int seat = SeatOf(w, f, m) ?? SitesOf(w, f).Where(s => s.Id != f.Capital).ToList().SortJs((a, b) => a.Garrison - b.Garrison)[0].Id;
        w.Plots.Delete(p.Id);
        double troops = 0;
        foreach (int id in p.People) troops += Or0(Hierarchy.MemberOf(f, id)?.Guard ?? 0);
        var friends = p.People.Select(id => Hierarchy.MemberOf(f, id)).Where(x => x is not null && x.Rank != "ruler").ToList();
        foreach (var x in friends)
        {
            x!.Site = seat;
            Empires.ClearCourt(x);
        }
        var g = Secede(w, f, chief: m, share: Clamp(0.15 + 0.4 * p.Support, 0.15, 0.55), war: true, player: m.Kind == "player");
        if (g is null) return Fail("it failed");
        w.Sites[g.Capital].Garrison += troops + 10 * p.Support;
        foreach (var (id, gold) in p.Backers)
        {
            if (w.Factions.Has(id)) Empires.Please(g, id, Clamp(0.3 + gold / 300, 0, 1));
        }
        return OrderResult.Success(("faction", g.Id));
    }

    static void PlotDay(World w, Plot p)
    {
        var f = w.Factions.Get(p.Faction);
        if (f is null)
        {
            w.Plots.Delete(p.Id);
            return;
        }
        p.People = [.. p.People.Where(id => Hierarchy.MemberOf(f, id) is { } m && m.Rank != "ruler")];
        if (p.People.Count == 0)
        {
            w.Plots.Delete(p.Id);
            return;
        }
        if (!p.People.Contains(p.Leader)) p.Leader = p.People[0];
        double anger = (60 - f.Cohesion) * 0.00012 + (50 - f.Justice) * 0.00006;
        var lead = Hierarchy.MemberOf(f, p.Leader)!;
        p.Support = Clamp(p.Support + (0.0015 + anger + 0.0006 * p.People.Count) * (0.5 + lead.Skill) + Or0(lead.Guard ?? 0) * 0.00003, 0, 1);
        var joins = f.Members.Find(m => m.Kind != "player" && m.Rank != "ruler" && m.Jail is null && !Empires.Minor(w, m) && m.Loyalty < 35 && PlotOf(w, f, m) is null);
        if (joins is not null && w.Rng.Chance(0.01)) p.People.Add(joins.Id);
        double found = (0.0006 + 0.005 * Empires.Weight(w, f, "censor") + 0.002 * Empires.Weight(w, f, "justice_chamberlain")) * (0.6 + 0.2 * p.People.Count) * (0.5 + p.Support);
        if (w.Rng.Chance(found))
        {
            w.Plots.Delete(p.Id);
            var names = new List<string>();
            foreach (int id in p.People)
            {
                var m = Hierarchy.MemberOf(f, id)!;
                names.Add(m.Name);
                m.Jail ??= new Jail { Until = w.Tick + 70, Offence = "sedition" };
                m.Office = null;
                m.Order = null;
            }
            f.Cohesion = Clamp(f.Cohesion + 2, -20, 100);
            foreach (int id in p.Backers.Keys)
            {
                if (w.Factions.Has(id)) f.Grudge[id] = Or0(f.Grudge[id]) + 1;
            }
            Log(w, "plot_found", $"A conspiracy in {f.Name} was uncovered: {string.Join(", ", names.Take(3))}{(names.Count > 3 ? " and others" : "")} were arrested",
                new(Faction: f.Id, Site: f.Capital));
            return;
        }
        if (lead.Kind != "player" && f.Ai && p.Support > 0.55 && lead.Jail is null && f.Cohesion < 85 && w.Rng.Chance(0.02)) Rise(w, p);
    }

    // ───────────── Bandits and barbarians ─────────────

    public static List<Squad> BandsNear(World w, Faction f)
    {
        var ids = new HashSet<int>();
        foreach (var s in SitesOf(w, f))
        {
            ids.Add(s.Id);
            foreach (int n in s.Neighbors) ids.Add(n);
            foreach (int n in s.Neighbors)
            {
                foreach (int k in w.Sites[n].Neighbors) ids.Add(k);
            }
        }
        return [.. w.Squads.Values.Where(q => ids.Contains(q.Site))];
    }

    static Site PlaceFor(World w, Faction f, Squad q)
    {
        Site? best = null;
        double bd = 0;
        var at = w.Sites[q.Site];
        foreach (var s in SitesOf(w, f))
        {
            double d = JsMath.Pow(s.X - at.X, 2) + JsMath.Pow(s.Y - at.Y, 2);
            if (best is null || d < bd)
            {
                best = s;
                bd = d;
            }
        }
        return best!;
    }

    static double SquadFavour(Squad q, int id) => q.Favour is { } fv && fv.TryGet(id, out double v) ? Or0(v) : 0;

    public static double BandPrice(World w, Faction f, Squad q) =>
        JsMath.Round(8 * q.Size * JsMath.Pow(Empires.PriceLevel(f), 0.5) * (1 - 0.3 * Empires.Weight(w, f, "envoy_chamberlain")) * (1 - 0.6 * SquadFavour(q, f.Id)));

    public static OrderResult EnlistBand(World w, Faction f, Squad q, string? means)
    {
        var s = PlaceFor(w, f, q);
        if (means == "gold")
        {
            double c = BandPrice(w, f, q);
            if (Empires.Available(f, "politics") < c) return Fail($"they want {N(c)} gold");
            Empires.Spend(f, "politics", c);
        }
        else if (means == "force")
        {
            if (s.Garrison < 3 * q.Size) return Fail($"you need {N(3 * q.Size)} troops at {s.Name}");
            s.Garrison -= q.Size * 0.3;
            q.Size = Math.Max(1, JsMath.Round(q.Size * 0.6));
            f.Cohesion -= 0.5;
        }
        else if (means == "goodwill")
        {
            if (SquadFavour(q, f.Id) < 0.6) return Fail("they do not trust you enough yet: send them gifts");
        }
        else
        {
            return Fail("means: force, gold or goodwill");
        }
        w.Squads.Delete(q.Id);
        s.Garrison += q.Size * (means == "goodwill" ? 1.6 : 1.2);
        Log(w, "enlisted", $"A band of {N(q.Size)} took service with {f.Name} at {s.Name}", new(Faction: f.Id, Site: s.Id));
        return OrderResult.Success(("troops", q.Size));
    }

    public static double TribePrice(World w, Faction f, Faction g)
    {
        double garrisons = 0;
        foreach (var s in SitesOf(w, g)) garrisons += s.Garrison;
        return JsMath.Round(JsMath.Pow(Empires.PriceLevel(f), 0.5) * (50 * SitesOf(w, g).Count + 1.5 * garrisons) * (1 - 0.3 * Empires.Weight(w, f, "envoy_chamberlain"))
            * (1 - 0.6 * Empires.Likes(g, f.Id)));
    }

    public static OrderResult EnlistTribe(World w, Faction f, Faction? g, string? means)
    {
        if (g is null || g == f) return Fail("unknown nation");
        if (!g.Ai) return Fail("that nation is led by a player");
        if (SitesOf(w, g).Count > 3) return Fail("only small nations (up to 3 places) can be enlisted");
        if (AtWar(w, f.Id, g.Id)) return Fail("you are at war with them");
        if (!BorderFactions(w, f).Contains(g.Id)) return Fail("they are too far away");
        if (w.Vassals.Has(g.Id) || w.Vassals.Has(f.Id)) return Fail("one of you already has a lord");
        if (means == "gold")
        {
            double c = TribePrice(w, f, g);
            if (Empires.Available(f, "politics") < c) return Fail($"they want {N(c)} gold");
            Empires.Spend(f, "politics", c);
            g.Treasury += c;
        }
        else if (means == "force")
        {
            if (PowerOf(w, f) < 4 * PowerOf(w, g)) return Fail("they do not fear you enough: be four times as strong");
            g.Grudge[f.Id] = Or0(g.Grudge[f.Id]) + 1;
            g.Cohesion -= 8;
        }
        else if (means == "goodwill")
        {
            if (Empires.Likes(g, f.Id) < 0.6) return Fail("they do not trust you enough yet: send them gifts");
            g.Cohesion = Clamp(g.Cohesion + 5, 0, 100);
        }
        else
        {
            return Fail("means: force, gold or goodwill");
        }
        return MakeVassal(w, f.Id, g.Id, means == "goodwill" ? 600 : means == "gold" ? 360 : 200) ? OrderResult.Success() : Fail("it is not possible now");
    }

    public static OrderResult Gift(World w, Faction f, int? faction, int? band, double? amount)
    {
        if (!(amount >= 5 && amount <= 20000)) return Fail("from 5 to 20000 gold");
        double a = amount!.Value;
        if (Empires.Available(f, "politics") < a) return Fail("not enough gold");
        double k = 1 + 0.4 * Empires.Weight(w, f, "envoy_chamberlain");
        if (band is int bid)
        {
            var q = w.Squads.Get(bid);
            if (q is null) return Fail("unknown band");
            Empires.Spend(f, "politics", a);
            var fv = q.Favour ??= new JsIdObject<double>();
            fv[f.Id] = Clamp(SquadFavour(q, f.Id) + (k * a) / (12 * q.Size * JsMath.Pow(Empires.PriceLevel(f), 0.5)), 0, 1);
            return OrderResult.Success(("favour", JsMath.Round(100 * fv[f.Id])));
        }
        var g = faction is int gi ? w.Factions.Get(gi) : null;
        if (g is null || g == f) return Fail("unknown nation");
        Empires.Spend(f, "politics", a);
        g.Treasury += a;
        Empires.Please(g, f.Id, (k * a) / ((60 + 50 * SitesOf(w, g).Count) * Math.Max(1, JsMath.Pow(Empires.PriceLevel(f), 0.5))));
        if (Or0(g.Grudge[f.Id]) != 0) g.Grudge[f.Id] = g.Grudge[f.Id] * 0.8;
        Log(w, "gift", $"{f.Name} sent gifts to {g.Name}", new(A: f.Id, B: g.Id, Site: g.Capital));
        return OrderResult.Success(("favour", JsMath.Round(100 * Empires.Likes(g, f.Id))));
    }

    /// <summary>
    /// Money for the enemies of another government.
    /// </summary>
    public static OrderResult Agitate(World w, Faction f, Faction? g, double? amount)
    {
        if (g is null || g == f) return Fail("unknown nation");
        if (Newcomer(w, g) || Shielded(g)) return Fail("that nation is under protection");
        if (!(amount >= 20 && amount <= 20000)) return Fail("from 20 to 20000 gold");
        double a = amount!.Value, k = a / Empires.PriceLevel(g);
        if (Empires.Available(f, "politics") < a) return Fail("not enough gold");
        Empires.Spend(f, "politics", a);
        if (g.Agitated > w.Tick) return Fail("your agitators are still at work there");
        g.Agitated = w.Tick + 20;
        g.Cohesion -= Math.Min(5, k / 50);
        var p = w.Plots.Values.FirstOrDefault(x => x.Faction == g.Id);
        if (p is not null)
        {
            p.Support = Clamp(p.Support + k / 800, 0, 1);
            p.Backers[f.Id] = Or0(p.Backers[f.Id]) + a;
        }
        if (w.Rng.Chance(Watch(w, g)))
        {
            g.Grudge[f.Id] = Or0(g.Grudge[f.Id]) + 1;
            Log(w, "scandal", $"{g.Name} found gold of {f.Name} among its agitators", new(A: g.Id, B: f.Id, Site: g.Capital));
            return CaughtResult();
        }
        return OrderResult.Success(("plot", p is not null));
    }

    // ───────────── Every day ─────────────

    public static void StepIntrigue(World w)
    {
        foreach (var f in w.Factions.Values.ToList())
        {
            foreach (var m in f.Members.ToList())
            {
                if (m.Sway is not null) ServeMaster(w, f, m);
                if (m.Jail?.By is int by && !w.Factions.Has(by)) m.Jail = null; // the captor is gone
            }
            var r = Hierarchy.RulerOf(f);
            if (r?.Jail?.By is not null && r.Jail.Until - w.Tick < CaptiveDays - 60 && Empires.Automatic(f))
            {
                Log(w, "court", $"{f.Name} gave its captive ruler {r.Name} up for lost", new(Faction: f.Id));
                Hierarchy.SucceedRuler(w, f);
            }
            if (f.Empire is not null && f.Ai && (w.Tick + f.Id) % 6 == 0) // discontent looks for a leader
            {
                var m = f.Members.Find(x => x.Rank != "ruler" && x.Kind != "player" && x.Jail is null && !Empires.Minor(w, x) && x.Loyalty < 25 + 40 * (x.Ambition ?? 0.3)
                    && (Has(x.Office) || Has(x.House) || x.Fief is not null || x.Rank == "governor") && PlotOf(w, f, x) is null);
                if (m is not null && w.Rng.Chance(0.05)) Conspire(w, f, m);
            }
            if (Empires.Automatic(f) && (w.Tick + f.Id) % 12 == 0) Scheme(w, f);
        }
        foreach (var p in w.Plots.Values.ToList()) PlotDay(w, p);
    }

    /// <summary>
    /// The computer's own secret service.
    /// </summary>
    static void Scheme(World w, Faction f)
    {
        if (Empires.Available(f, "politics") < 90 || !(f.Empire is not null ? w.Rng.Chance(0.5) : w.Rng.Chance(0.08))) return;

        var near = BorderFactions(w, f).Select(id => w.Factions.Get(id)).Where(g => g is not null && !Newcomer(w, g) && !Shielded(g)).Select(g => g!).ToList();
        var bands = BandsNear(w, f);
        if (f.Empire is not null && bands.Count > 0 && w.Rng.Chance(0.35))
        {
            var q = w.Rng.Pick(bands);
            if (!EnlistBand(w, f, q, "force").Ok && BandPrice(w, f, q) < Empires.Available(f, "politics") * 0.5) EnlistBand(w, f, q, "gold");
            return;
        }
        var small = near.Where(g => g.Ai && SitesOf(w, g).Count <= 3 && !w.Vassals.Has(g.Id) && !AtWar(w, f.Id, g.Id)).ToList();
        if (f.Empire is not null && small.Count > 0 && w.Rng.Chance(0.4))
        {
            var g = w.Rng.Pick(small);
            if (Empires.Likes(g, f.Id) >= 0.6) EnlistTribe(w, f, g, "goodwill");
            else if (f.Archetype == "warmonger" && PowerOf(w, f) > 6 * PowerOf(w, g)) EnlistTribe(w, f, g, "force");
            else Gift(w, f, g.Id, null, JsMath.Round(Math.Min(30 * Empires.PriceLevel(f), Empires.Available(f, "politics") * 0.3)));
            return;
        }
        var big = near.Where(g => g.Empire is not null).ToList();
        if (big.Count == 0) return;

        var target = w.Rng.Pick(big);
        var t = w.Rng.Pick(target.Members.Where(m => Has(m.Office) || Has(m.House) || m.Rank == "ruler").ToList());
        if (t is null) return;

        bool hostile = AtWar(w, f.Id, target.Id) || Or0(f.Grudge[target.Id]) > 0.5;
        if (hostile && Or0(f.Spies[target.Id]) >= 0.4 && w.Rng.Chance(0.15)) Abduct(w, f, target, t);
        else if (hostile && w.Rng.Chance(0.2)) Agitate(w, f, target, JsMath.Round(Math.Min(100 * Empires.PriceLevel(target), Empires.Available(f, "politics") * 0.3)));
        else if (hostile || f.Archetype == "opportunist")
            Bribe(w, f, target, t, JsMath.Round(JsMath.Min(90 * Empires.PriceLevel(target) * JsMath.Pow(Worth(t), 0.5), Empires.Available(f, "politics") * 0.3, 20000)));
    }

    // ───────────── Orders ─────────────

    static readonly string[] Secret = ["chancellor", "envoy_chamberlain", "censor"];

    static (Faction? G, Member? T) Person(World w, Order o)
    {
        var g = o.Faction is int gi ? w.Factions.Get(gi) : null;
        return (g, g is not null ? Hierarchy.MemberOf(g, o.Member) : null);
    }

    /// <summary>
    /// The secret orders; <see cref="Decision.Any"/>: also for nations that are no empire.
    /// </summary>
    public static readonly Dictionary<string, Decision> Secrets = new()
    {
        ["send_spies"] = new((w, f, m, o) =>
        {
            var g = o.Faction is int gi ? w.Factions.Get(gi) : null;
            if (g is null || g == f) return Fail("unknown nation");
            if (Newcomer(w, g) || Shielded(g)) return Fail("that nation is under protection");
            if (f.Spied > w.Tick) return Fail("your agents are still on their way: wait a few days");
            if (!RecruitSpy(w, f, g.Id)) return Fail("that costs 25 gold");
            f.Spied = w.Tick + 5;
            return OrderResult.Success(("spies", JsMath.Round(100 * Or0(f.Spies[g.Id]))));
        }, Any: true, Who: Secret),
        ["bribe"] = new((w, f, m, o) =>
        {
            var (g, t) = Person(w, o);
            return Bribe(w, f, g, t, o.Amount);
        }, Any: true, Who: Secret),
        ["threaten"] = new((w, f, m, o) =>
        {
            var (g, t) = Person(w, o);
            return Threaten(w, f, g, t);
        }, Any: true, Who: Secret),
        ["abduct"] = new((w, f, m, o) =>
        {
            var (g, t) = Person(w, o);
            return Abduct(w, f, g, t);
        }, Any: true, Who: Secret),
        ["ransom"] = new((w, f, m, o) => // buy one of your own people back
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            var g = t?.Jail?.By is int by ? w.Factions.Get(by) : null;
            if (g is null) return Fail("nobody holds that person");
            double c = JsMath.Round(60 * Worth(t!) * Empires.PriceLevel(f));
            if (Empires.Available(f, "politics") < c) return Fail($"the ransom is {N(c)} gold");
            Empires.Spend(f, "politics", c);
            g.Treasury += c;
            LetGo(w, g, f, t!, "free");
            return OrderResult.Success(("cost", c));
        }, Any: true, Who: Secret),
        ["release_captive"] = new((w, f, m, o) =>
        {
            if (CaptiveOf(w, f, o) is not var (g, t)) return Fail("you do not hold that person");
            LetGo(w, f, g, t, o.As == "puppet" ? "puppet" : "free");
            if (o.As != "puppet") Empires.Please(g, f.Id, 0.15);
            return OrderResult.Success();
        }, Any: true, Who: Secret),
        ["agitate"] = new((w, f, m, o) => Agitate(w, f, o.Faction is int gi ? w.Factions.Get(gi) : null, o.Amount), Any: true, Who: Secret),
        ["gift"] = new((w, f, m, o) => Gift(w, f, o.Faction, o.Band, o.Amount), Any: true, Who: ["chancellor", "envoy_chamberlain"]),
        ["enlist"] = new((w, f, m, o) =>
        {
            if (o.Band is not int band) return EnlistTribe(w, f, o.Faction is int gi ? w.Factions.Get(gi) : null, o.Means);
            var q = BandsNear(w, f).Find(x => x.Id == band);
            return q is not null ? EnlistBand(w, f, q, o.Means) : Fail("no such band near your borders");
        }, Any: true, Who: ["envoy_chamberlain", "field_commander"]),
        ["conspire"] = new((w, f, m, o) => Conspire(w, f, m), Any: true, All: true),
        ["join_plot"] = new((w, f, m, o) =>
        {
            var p = o.Id is int id ? w.Plots.Get(id) : null;
            var lead = p is not null && p.Faction == f.Id ? Hierarchy.MemberOf(f, p.Leader) : null;
            if (lead is null) return Fail("no such plot");
            if (m.Rank == "ruler") return Fail("not you");
            if (PlotOf(w, f, m) is not null) return Fail("you are already in a plot");
            p!.People.Add(m.Id);
            p.Support = Clamp(p.Support + 0.04 * Math.Max(1, Worth(m)), 0, 1);
            return OrderResult.Success();
        }, Any: true, All: true),
        ["fund_plot"] = new((w, f, m, o) =>
        {
            var p = PlotOf(w, f, m);
            if (p is null) return Fail("you are in no plot");
            if (p.Stirred > w.Tick) return Fail("wait a few days: too many questions are being asked");
            p.Stirred = w.Tick + 10;
            p.Support = Clamp(p.Support + 0.03 + 0.04 * m.Skill, 0, 1);
            if (w.Rng.Chance(0.06 + 0.2 * Empires.Weight(w, f, "censor")))
            {
                m.Jail = new Jail { Until = w.Tick + 40, Offence = "sedition" };
                return CaughtResult();
            }
            return OrderResult.Success(("support", JsMath.Round(100 * p.Support)));
        }, Any: true, All: true),
        ["rise"] = new((w, f, m, o) =>
        {
            var p = PlotOf(w, f, m);
            return p is null ? Fail("you are in no plot") : p.Leader != m.Id ? Fail("only the leader calls the rising") : Rise(w, p);
        }, Any: true, All: true),
        ["leave_plot"] = new((w, f, m, o) =>
        {
            var p = PlotOf(w, f, m);
            if (p is null) return Fail("you are in no plot");
            p.People = [.. p.People.Where(x => x != m.Id)];
            if (p.People.Count == 0) w.Plots.Delete(p.Id);
            return OrderResult.Success();
        }, Any: true, All: true),
    };
}
