using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// Agricultural colonies of an empire (strategic-server/src/colonies.js). Military ones are given to troops on newly conquered land:
/// they farm, hold the region and are fed from the capital until they can feed themselves. Inland ones are worked by peasants with
/// livestock of the state. The people of a colony marry, have children and build houses. At harvest the state takes its 60 %; a tax
/// governor and a tax magistrate collect it under the Chamberlain of the National Treasury.
/// </summary>
public static class Colonies
{
    public const double StateShare = 0.6;

    /// <summary>
    /// How long taken land counts as newly conquered.
    /// </summary>
    public const int ConquestDays = 720;

    /// <summary>
    /// Grain per person and day; cats for a measure of grain; the price of an animal; the last day of autumn.
    /// </summary>
    const double Eats = 0.5, GrainPrice = 0.05, LivestockPrice = 3;

    const int HarvestDay = 269;

    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    static bool Has(string? s) => !string.IsNullOrEmpty(s);

    public static bool NewlyTaken(World w, Site s) => s.Conquered is int c && w.Tick - c < ConquestDays;

    static bool Inland(World w, Site s) => s.Neighbors.All(n => w.Sites[n].Owner is null || w.Sites[n].Owner == s.Owner);

    public static double PeopleOf(Colony c) => c.Men + c.Women + c.Children;

    static int MaxColonies(World w, Faction f) => Math.Max(1, (int)Math.Floor(SitesOf(w, f).Count / 4.0));

    public static List<Site> ColoniesOf(World w, Faction f) => [.. SitesOf(w, f).Where(s => s.Colony is not null)];

    /// <summary>
    /// Soldiers who farm still fight for their land, and so do the troops quartered in a village.
    /// </summary>
    public static double Militia(Site s) =>
        s.Colony is { } c ? (c.Kind == "military" ? c.Men * 0.7 * (c.Weapons >= c.Men * 0.3 ? 1 : 0.6) : c.Quartered) : 0;

    public static OrderResult FoundColony(World w, Faction f, Site? s, string? kind, double? amount)
    {
        if (s is null || s.Owner != f.Id || s.Id == f.Capital) return Fail("a colony goes to one of your places, not the capital");
        if (s.Colony is not null) return Fail("there is a colony already");
        if (kind is not ("military" or "farm")) return Fail("kind: military or farm");
        if (f.Members.Any(m => m.Fief == s.Id)) return Fail("that place is the estate of a prince or duke");
        if (ColoniesOf(w, f).Count >= MaxColonies(w, f)) return Fail("one colony for every four places at most");
        double n = Math.Floor(amount ?? (kind == "military" ? s.Garrison * 0.5 : 12));
        if (!(n >= 4 && n <= 200)) return Fail("from 4 to 200 settlers");
        if (kind == "military")
        {
            if (!NewlyTaken(w, s)) return Fail("troops are only granted land where you conquered it lately");
            if (n > s.Garrison * 0.8) return Fail("the garrison cannot spare that many");
        }
        else
        {
            if (!Inland(w, s)) return Fail("a farming colony goes inland, away from other nations");
            if (n > s.Pop * 0.4) return Fail("too few people live there");
        }
        double herd = Math.Ceiling(n / 2), cost = JsMath.Round((30 + herd * LivestockPrice) * JsMath.Pow(Empires.PriceLevel(f), 0.5));
        if (Empires.Available(f, "cities") < cost) return Fail($"that costs {N(cost)} gold");
        Empires.Spend(f, "cities", cost);
        if (kind == "military") s.Garrison -= n;
        else s.Pop -= n;
        s.Colony = new Colony
        {
            Kind = kind, Since = w.Tick, Men = kind == "military" ? n : n / 2, Women = kind == "military" ? 0 : n / 2, Children = 0, Houses = Math.Ceiling(n / 4),
            Livestock = herd, Granary = n * Eats * 30, Weapons = kind == "military" ? n : 0, Quartered = 0, Remit = true, SelfSufficient = false, Harvest = 0, Sent = 0,
        };
        Log(w, "agro_colony", kind == "military"
            ? $"{f.Name} gave {N(n)} soldiers land to farm and hold at {s.Name}"
            : $"{f.Name} settled {N(n)} peasants with livestock of the state at {s.Name}", new(Faction: f.Id, Site: s.Id));
        return OrderResult.Success(("cost", cost));
    }

    public static Member? Officer(Faction f, Site s, string role) => f.Members.Find(m => m.Colony?.Site == s.Id && m.Colony.Role == role && m.Jail is null);

    /// <summary>
    /// What sticks to somebody's fingers on the way to the treasury, as a share.
    /// </summary>
    public static double Leak(World w, Faction f, Site s)
    {
        static double K(Member? m) => m is not null && !Empires.Controlled(m) ? (0.4 + 0.6 * m.Skill) * (m.Loyalty / 100) : 0;
        return Clamp(0.42 - 0.16 * K(Officer(f, s, "governor")) - 0.12 * K(Officer(f, s, "magistrate")) - 0.12 * Empires.Weight(w, f, "treasurer"), 0.02, 0.5);
    }

    static void Live(Site s)
    {
        var c = s.Colony!;
        double adults = c.Men + c.Women;
        bool hungry = c.Kind == "military" && c.Granary <= 0;
        if (c.Kind == "military" && c.Women < c.Men * 0.9) // the soldiers find wives in the region
        {
            double come = Math.Min(0.02 + 0.006 * c.Men, s.Pop * 0.002);
            c.Women += come;
            s.Pop = Math.Max(1, s.Pop - come);
        }
        if (!hungry && PeopleOf(c) < c.Houses * 5) c.Children += (Math.Min(c.Men, c.Women) * 0.3) / Empires.LifeYear; // a child every three years or so for each couple
        double grown = c.Children / (Empires.Adult * Empires.LifeYear);
        c.Children -= grown;
        c.Men += grown / 2;
        c.Women += grown / 2;
        double die = 0.012 / Empires.LifeYear + (hungry ? 0.004 : 0);
        c.Men *= 1 - die;
        c.Women *= 1 - die;
        if (hungry) c.Children *= 0.994;
        if (c.Houses * 5 < PeopleOf(c) * 1.15 + 2 && PeopleOf(c) < 60 + 140 * s.Fertility) c.Houses += 0.004 * adults * (c.Kind == "farm" ? 1 : 0.7);
        c.Livestock = Math.Max(c.Livestock, Math.Min(adults, c.Livestock * (1 + 0.15 / Empires.LifeYear)));
        c.Weapons *= 0.9995;
        // the state feeds its soldiers; everybody else lives off their own share
        c.Granary = Math.Max(0, c.Granary - ((c.Kind == "military" ? c.Men : 0) + c.Quartered) * Eats);
    }

    /// <summary>
    /// Reaped once a year. Good land and livestock decide how much there is; soldiers in a village get in the way.
    /// </summary>
    public static void Reap(World w, Faction f, Site s)
    {
        var c = s.Colony!;
        double adults = c.Men + c.Women, beasts = Math.Min(1, c.Livestock / Math.Max(1, adults * 0.5));
        double got = adults * (260 + 620 * s.Fertility) * (0.6 + 0.4 * beasts) * (c.Quartered > 1 ? 0.75 : 1) * w.Rng.Range(0.8, 1.15);
        double state = got * StateShare, lost = state * Leak(w, f, s), kept = got - state;
        double need = (c.Women + c.Children * 0.5 + (c.Kind == "farm" ? c.Men : 0)) * Eats * 160; // gardens and animals give the rest
        if (kept < need)
        {
            double shortage = 1 - kept / need;
            c.Children *= 1 - 0.3 * shortage;
            c.Women *= 1 - 0.1 * shortage;
            if (c.Kind == "farm") c.Men *= 1 - 0.1 * shortage;
        }
        foreach (var m in (Member?[])[Officer(f, s, "governor"), Officer(f, s, "magistrate")])
        {
            if (m is null) continue;
            m.Wealth = Or0(m.Wealth ?? 0) + lost * GrainPrice * 0.5;
            m.Skill = Math.Min(1, m.Skill + 0.01);
        }
        c.Granary += state - lost;
        c.Harvest = JsMath.Round(got);
        double year = ((c.Kind == "military" ? c.Men : 0) + c.Quartered) * Eats * 360;
        bool was = c.SelfSufficient;
        c.SelfSufficient = c.Granary >= year;
        if (c.SelfSufficient && !was && c.Kind == "military") Log(w, "growth", $"The military colony of {f.Name} at {s.Name} feeds itself now", new(Faction: f.Id, Site: s.Id));
        double spare = c.Granary - year * 1.15;
        c.Sent = 0;
        if (!c.Remit || spare < 20) return;

        var load = new MessengerLoad { Home = true, Grain = spare * 0.5, Cats = spare * 0.5 * GrainPrice };
        if (Empires.Dispatch(w, f, "convoy", f.Capital, load, from: s.Id) is not null)
        {
            c.Granary -= spare;
            c.Sent = JsMath.Round(load.Cats.Value);
        }
    }

    /// <summary>
    /// Grain and weapons for soldiers on foreign soil, from the state's grain and the war fund.
    /// </summary>
    static void Provision(World w, Faction f, Site s)
    {
        var c = s.Colony!;
        if (c.Kind != "military") return;

        double need = c.Men * Eats * 60, arms = Math.Max(0, c.Men - c.Weapons);
        if ((c.Granary > need && arms < 5) || w.Messengers.Values.Any(m => m.Kind == "convoy" && m.To == s.Id && m.Faction == f.Id)) return;

        var e = f.Empire!;
        double grain = Math.Max(0, need * 2 - c.Granary), stock = Math.Min(e.Grain, grain), cost = (grain - stock) * GrainPrice + arms;
        if (Empires.Available(f, "war") < cost + 10) return;

        if (Empires.Dispatch(w, f, "convoy", s.Id, new MessengerLoad { Grain = grain, Weapons = arms }) is not null)
        {
            e.Grain -= stock;
            Empires.Spend(f, "war", cost);
        }
    }

    static void AppointTo(Faction f, Site s, Member m, string role)
    {
        foreach (var x in f.Members)
        {
            if (x.Colony?.Site == s.Id && x.Colony.Role == role) x.Colony = null;
        }
        m.Colony = new MemberColony { Site = s.Id, Role = role };
        m.Job = "unassigned";
    }

    public static void Quarter(Site s, double n)
    {
        s.Garrison += s.Colony!.Quartered - n;
        s.Colony.Quartered = n;
    }

    static readonly string[] Roles = ["governor", "magistrate"];

    static void StaffColonies(World w, Faction f)
    {
        foreach (var s in ColoniesOf(w, f))
        {
            foreach (var role in Roles)
            {
                if (Officer(f, s, role) is not null) continue;
                var m = f.Members.Where(x => Empires.CanServe(w, f, x) && !Has(x.Office) && !Has(x.House) && x.Warden is null && x.Colony is null && x.Fief is null
                        && x.Kind != "player" && x.Rank is not ("governor" or "marshal" or "steward"))
                    .ToList().SortJs((a, b) => b.Skill * b.Loyalty - a.Skill * a.Loyalty).FirstOrDefault();
                if (m is not null) AppointTo(f, s, m, role);
            }
        }
    }

    static void AiColonies(World w, Faction f)
    {
        var own = SitesOf(w, f);
        bool war = w.Wars.Values.Any(x => x.A == f.Id || x.B == f.Id);
        if (ColoniesOf(w, f).Count < MaxColonies(w, f) && Empires.Available(f, "cities") > 120)
        {
            bool Ok(Site s) => s.Colony is null && s.Id != f.Capital && !f.Members.Any(m => m.Fief == s.Id);
            static Site? Best(List<Site> l) => l.SortJs((a, b) => b.Fertility - a.Fertility).FirstOrDefault();
            var taken = Best([.. own.Where(s => Ok(s) && NewlyTaken(w, s) && s.Garrison >= 14)]);
            var quiet = Best([.. own.Where(s => Ok(s) && s.Pop > 60 && s.Fertility > 0.35 && Inland(w, s))]);
            if (taken is not null) FoundColony(w, f, taken, "military", Math.Min(30, Math.Floor(taken.Garrison * 0.45)));
            else if (quiet is not null) FoundColony(w, f, quiet, "farm", 16);
        }
        bool EnemyNear(Site s) => s.Neighbors.Any(n => w.Sites[n].Neighbors.Any(k => w.Sites[k].Owner is int o && AtWar(w, f.Id, o)));
        foreach (var s in ColoniesOf(w, f))
        {
            if (s.Colony!.Kind != "farm") continue;
            if (war && Or0(s.Colony.Quartered) == 0 && s.Garrison > 12 && EnemyNear(s)) Quarter(s, Math.Floor(s.Garrison * 0.4));
            else if (!war && Or0(s.Colony.Quartered) != 0) Quarter(s, 0);
        }
    }

    public static void StepColonies(World w)
    {
        foreach (var s in w.Sites)
        {
            var c = s.Colony;
            if (c is null) continue;
            var f = s.Owner is int o ? w.Factions.Get(o) : null;
            if (f?.Empire is null || PeopleOf(c) < 3) // no empire to run it: an ordinary village from now on
            {
                s.Pop += PeopleOf(c);
                if (f is not null) s.Garrison += c.Quartered;
                s.Colony = null;
                continue;
            }
            Live(s);
            if (w.Tick % 360 == HarvestDay) Reap(w, f, s);
            if ((w.Tick + s.Id) % 10 == 0) Provision(w, f, s);
            if (c.Kind == "military" && NewlyTaken(w, s)) f.Cohesion = Clamp(f.Cohesion + 0.01, -20, 100); // the region stays quiet
        }
        foreach (var f in w.Factions.Values)
        {
            foreach (var m in f.Members)
            {
                if (m.Colony is { } mc && (mc.Site < 0 || mc.Site >= w.Sites.Count || w.Sites[mc.Site].Owner != f.Id || w.Sites[mc.Site].Colony is null)) m.Colony = null;
            }
            if (f.Empire is not { } e) continue;
            e.Grain *= 0.9995; // mice and damp
            foreach (var a in w.Armies.Values) // the state's grain feeds its armies
            {
                if (a.Faction == f.Id && e.Grain > a.Troops * Eats)
                {
                    e.Grain -= a.Troops * Eats * 0.5;
                    f.Treasury += a.Troops * 0.02;
                }
            }
            if ((Empires.Automatic(f) || e.Delegate) && (w.Tick + f.Id) % 10 == 0) StaffColonies(w, f);
            if (Empires.Automatic(f) && (w.Tick + f.Id) % 10 == 5) AiColonies(w, f);
        }
    }

    /// <summary>
    /// A conquered colony is a village of farmers without its soldiers.
    /// </summary>
    public static void OnColonyTaken(Site s)
    {
        var c = s.Colony;
        if (c is null) return;

        c.Men *= 0.6;
        c.Women *= 0.6;
        c.Children *= 0.6;
        c.Livestock *= 0.6;
        c.Granary *= 0.6;
        c.Weapons *= 0.6;
        c.Houses *= 0.6;
        if (c.Kind == "military") c.Men *= 0.5;
        c.Quartered = 0;
        c.Kind = "farm";
        c.SelfSufficient = false;
    }

    static readonly string[] Run = ["chancellor", "treasurer"];

    const string None = "there is no colony of yours";

    static Site? At(World w, Faction f, Order o)
    {
        var s = o.Site is int i && i >= 0 && i < w.Sites.Count ? w.Sites[i] : null;
        return s is not null && s.Owner == f.Id && s.Colony is not null ? s : null;
    }

    static bool AtWarAny(World w, Faction f) => w.Wars.Values.Any(x => x.A == f.Id || x.B == f.Id);

    public static readonly Dictionary<string, Decision> Colonial = new()
    {
        ["found_colony"] = new((w, f, m, o) => FoundColony(w, f, o.Site is int i && i >= 0 && i < w.Sites.Count ? w.Sites[i] : null, o.Kind, o.Amount), Who: Run),
        ["appoint_colony"] = new((w, f, m, o) =>
        {
            var s = At(w, f, o);
            var t = Hierarchy.MemberOf(f, o.Member);
            if (s is null) return Fail(None);
            if (o.Role is not ("governor" or "magistrate")) return Fail("role: governor or magistrate");
            if (!Empires.CanServe(w, f, t) || Empires.Minor(w, t!)) return Fail("that person cannot serve now");
            AppointTo(f, s, t!, o.Role);
            return OrderResult.Success();
        }, Who: Run),
        ["quarter_troops"] = new((w, f, m, o) =>
        {
            var s = At(w, f, o);
            double n = Math.Floor(o.Amount ?? double.NaN);
            if (s is null || s.Colony!.Kind != "farm") return Fail("troops are quartered in farming colonies");
            if (!(n >= 0) || n > s.Garrison + s.Colony.Quartered) return Fail("there are not that many troops");
            if (n > 0 && !AtWarAny(w, f)) return Fail("only in wartime");
            Quarter(s, n);
            return OrderResult.Success();
        }, Who: ["field_commander"]),
        ["set_remittance"] = new((w, f, m, o) =>
        {
            var s = At(w, f, o);
            if (s is null) return Fail(None);
            s.Colony!.Remit = o.On != false;
            return OrderResult.Success();
        }, Who: Run),
        ["give_livestock"] = new((w, f, m, o) =>
        {
            var s = At(w, f, o);
            double n = Math.Floor(o.Amount ?? double.NaN);
            if (s is null) return Fail(None);
            if (!(n >= 1 && n <= 200)) return Fail("from 1 to 200 animals");
            if (Empires.Available(f, "cities") < n * LivestockPrice) return Fail($"that costs {N(n * LivestockPrice)} gold");
            Empires.Spend(f, "cities", n * LivestockPrice);
            s.Colony!.Livestock += n;
            return OrderResult.Success();
        }, Who: Run),
    };
}
