using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// An office of state: its title, its grade (1 is the highest, and sets the pay) and what it decides.
/// </summary>
public sealed record Office(string Name, int Grade, string Does);

/// <summary>
/// How officials enter the service: what it costs, and the ranges their skill and loyalty are drawn from.
/// </summary>
public sealed record Recruitment(double Cost, double SkillLo, double SkillHi, double LoyaltyLo, double LoyaltyHi);

/// <summary>
/// An edict: the days it lasts, the gold it costs, whether the Chancellery frowns on it when the realm is unhappy, and its title.
/// </summary>
public sealed record EdictKind(int Days, double Cost, string Title, bool Harsh = false);

/// <summary>
/// The government of the great empires (strategic-server/src/empire.js): the emperor and the imperial house, the offices of state, pay
/// and recruitment of officials, the state's budget, edicts, and the messengers that carry edicts, envoys and supplies across the map.
/// Who holds what is written on the member (house, office, fief), so a court never points at somebody who is gone.
/// </summary>
public static class Empires
{
    /// <summary>
    /// Places: an empire by itself, the least a ruler may proclaim one with, and when it ends.
    /// </summary>
    public const int EmpireAt = 8, ProclaimAt = 4, FallsAt = 2;

    /// <summary>
    /// Days that age a person by a year (the world is fast, and a dynasty should live through it), and the age of a grown person.
    /// </summary>
    public const int LifeYear = 60, Adult = 15;

    /// <summary>
    /// The most people in the house, and the days an edict needs for each place between the capital and the reader.
    /// </summary>
    const int HouseMax = 9, HopDays = 2;

    public static readonly JsMap<string, Office> Offices = Make<Office>(
        ("chancellor", new("Counsellor-in-chief", 1, "holds the realm together and rules while the emperor cannot")),
        ("palace_secretary", new("Head of the Palace Secretariat", 2, "drafts the edicts: without one they take much longer")),
        ("chancellery", new("Head of the Chancellery", 2, "reviews the edicts and sends back the ones that would do harm")),
        ("imperial_secretary", new("Head of the Imperial Secretariat", 2, "carries the edicts out: they have more effect, and building is cheaper")),
        ("censor", new("Censor-in-chief", 2, "watches the officials: finds bribes, corruption and plots")),
        ("treasurer", new("Chamberlain of the National Treasury", 3, "collects the taxes and oversees the colonies")),
        ("guard_chamberlain", new("Chamberlain of the Palace Guard", 3, "commands the capital army and protects the house")),
        ("justice_chamberlain", new("Chamberlain of Justice", 3, "enforces the law")),
        ("envoy_chamberlain", new("Chamberlain of Dependencies", 3, "deals with other nations, bandits and barbarians")),
        ("field_commander", new("High Field Commander", 2, "goes from army to army to take command")),
        ("cavalry_general", new("General of Cavalry", 2, "takes command of an army and makes it march faster")));

    static readonly Dictionary<int, double> Pay = new() { [1] = 0.8, [2] = 0.5, [3] = 0.35 };

    public static readonly JsMap<string, Recruitment> Recruitments = Make<Recruitment>(
        ("recommendation", new(0, 0.3, 0.8, 55, 80)),
        ("examination", new(12, 0.55, 0.95, 50, 70)),
        ("patronage", new(0, 0.2, 0.6, 70, 92)));

    public static readonly JsMap<string, EdictKind> Edicts = Make<EdictKind>(
        ("proclamation", new(1, 0, "a proclamation")),
        ("tax_relief", new(90, 0, "tax relief")),
        ("heavy_tax", new(60, 0, "a heavy tax", Harsh: true)),
        ("war_levy", new(60, 0, "a levy for war", Harsh: true)),
        ("austerity", new(60, 0, "austerity in the offices of state", Harsh: true)),
        ("open_granaries", new(1, 60, "the opening of the granaries")),
        ("amnesty", new(1, 0, "an amnesty")),
        ("public_works", new(90, 80, "public works")),
        ("condemn", new(1, 0, "a condemnation")));

    public static readonly string[] Funds = ["war", "cities", "politics"];

    public static readonly string[] Movements = ["loyalist", "reform", "war_party"];

    public static readonly string[] Proposals = ["peace", "alliance", "vassalage", "trade"];

    static JsMap<string, T> Make<T>(params (string Key, T Value)[] entries)
    {
        var map = new JsMap<string, T>();
        foreach (var (k, v) in entries) map.Set(k, v);
        return map;
    }

    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    static bool Has(string? s) => !string.IsNullOrEmpty(s);

    static string Surname(string n) => n.Split(' ')[^1];

    public static int AgeOf(World w, Member m) => m.Born is int b ? (int)Math.Floor((double)(w.Tick - b) / LifeYear) : 30;

    public static bool Minor(World w, Member m) => m.Born is not null && AgeOf(w, m) < Adult;

    public static bool Automatic(Faction f) => f.Ai || f.Bot;

    static bool Free(World w, Member m) => m.Jail is null && !Minor(w, m);

    // ───────────── Who holds what ─────────────

    public static bool Controlled(Member? m) => m?.Sway is { } s && s.S >= 0.6;

    public static Member? Holder(World w, Faction f, string office) => f.Members.Find(m => m.Office == office && Free(w, m));

    public static Member? HeirOf(Faction f) => f.Members.Find(m => m.House == "heir" && m.Jail is null);

    /// <summary>
    /// How well an office is run, 0 to 1: an empty chair does nothing, a bought one little.
    /// </summary>
    public static double Weight(World w, Faction f, string office)
    {
        var m = f.Empire is not null ? Holder(w, f, office) : null;
        return m is not null ? (0.4 + 0.6 * m.Skill) * (0.4 + 0.006 * m.Loyalty) * (Controlled(m) ? 0.3 : 1) : 0;
    }

    /// <summary>
    /// While the emperor is a child, a captive or somebody's puppet, the counsellor-in-chief signs in their name.
    /// </summary>
    public static Member? RegentOf(World w, Faction f)
    {
        var r = Hierarchy.RulerOf(f);
        if (f.Empire is null || r is null || (r.Kind == "player" && r.Jail is null)) return null;
        return r.Jail is not null || Minor(w, r) || Controlled(r) ? Holder(w, f, "chancellor") : null;
    }

    public static bool IsSovereign(World w, Faction f, Member m) => m.Rank == "ruler" || RegentOf(w, f) == m;

    public static string StyleOf(World w, Faction f, Member m) =>
        m.House == "emperor" ? "Emperor"
        : m.House == "empress" ? "Empress"
        : m.House == "heir" ? "Heir apparent"
        : m.Fief is int fief && fief >= 0 && fief < w.Sites.Count ? $"{(Has(m.House) ? "Prince" : "Duke")} of {SN(w, fief)}"
        : m.House == "prince" ? "Prince"
        : m.House == "kin" ? "Kinsman of the emperor"
        : m.House == "eunuch" ? "Palace eunuch"
        : Has(m.Office) ? Offices[m.Office!].Name
        : m.Rank;

    /// <summary>
    /// Birth and land, apart from the work somebody does: null for a commoner.
    /// </summary>
    public static string? NobleStyle(World w, Faction f, Member m) =>
        m.House is "emperor" or "empress" or "heir" or "prince" or "kin" || (m.Fief is int fief && fief >= 0 && fief < w.Sites.Count) ? StyleOf(w, f, m) : null;

    public static void ClearCourt(Member m)
    {
        m.House = null;
        m.Office = null;
        m.Fief = null;
        m.Guard = null;
        m.Warden = null;
        m.Mission = null;
        m.Colony = null;
    }

    // ───────────── Money ─────────────

    public static double Available(Faction f, string fund) => f.Treasury + (f.Empire is { } e ? e.Funds[fund] : 0);

    /// <summary>
    /// From the fund that is meant for it, and the rest from the treasury.
    /// </summary>
    public static void Spend(Faction f, string fund, double amount)
    {
        double fromFund = f.Empire is { } e ? Math.Min(Math.Max(0, e.Funds[fund]), amount) : 0;
        if (Or0(fromFund) != 0) f.Empire!.Funds[fund] = f.Empire.Funds[fund] - fromFund;
        f.Treasury -= amount - fromFund;
        Note(f, fund, -amount);
    }

    /// <summary>
    /// Prices grow with what the state earns: in a rich empire everybody asks for more.
    /// </summary>
    public static double PriceLevel(Faction f) => Math.Max(1, (f.Empire?.Revenue ?? 0) / 40);

    public static double EdictCost(Faction f, string type) => JsMath.Round(Edicts[type].Cost * PriceLevel(f));

    public static void Note(Faction f, string what, double amount)
    {
        if (f.Empire is { } e) e.Ledger.Now[what] = Or0(e.Ledger.Now[what]) + amount;
    }

    // ───────────── The birth and the end of an empire ─────────────

    static Member Relative(World w, Faction f, string role, double age, string? name = null)
    {
        string n = name ?? $"{Names.PersonName(w.Rng).Split(' ')[0]} {Surname(Hierarchy.RulerOf(f)!.Name)}";
        double loyalty = w.Rng.Range(60, 92);
        var m = Hierarchy.AddMember(w, f, rank: "member", name: n, site: f.Capital, loyalty: loyalty);
        m.House = role;
        m.Born = w.Tick - (int)JsMath.Round(age * LifeYear);
        m.Ambition = w.Rng.Next();
        return m;
    }

    /// <summary>
    /// Whoever was of the old house is a commoner now, and does not forget it.
    /// </summary>
    static void FoundHouse(World w, Faction f)
    {
        foreach (var m in f.Members)
        {
            if (!Has(m.House)) continue;
            if (m.Rank != "ruler") m.Loyalty = Clamp(m.Loyalty - 20, 0, 100);
            m.House = null;
        }
        var r = Hierarchy.RulerOf(f)!;
        r.House = "emperor";
        r.Born ??= w.Tick - (int)JsMath.Round(w.Rng.Range(24, 45) * LifeYear);
        f.Empire!.Dynasty = Surname(r.Name);
        bool Room() => f.Members.Count < Hierarchy.MemberCap(w, f);
        if (Room())
        {
            double age = w.Rng.Range(20, 36);
            Relative(w, f, "empress", age, Names.PersonName(w.Rng));
        }
        if (Room()) Relative(w, f, "heir", w.Rng.Range(6, 19));
        if (Room()) Relative(w, f, "prince", w.Rng.Range(3, 17));
        if (Room()) Relative(w, f, "kin", w.Rng.Range(25, 50));
        if (Room())
        {
            double age = w.Rng.Range(22, 50);
            Relative(w, f, "eunuch", age, Names.PersonName(w.Rng));
        }
    }

    public static void Proclaim(World w, Faction f)
    {
        f.Empire = new Empire
        {
            Since = w.Tick, Budget = Make(("war", 0.25), ("cities", 0.25), ("politics", 0.15)), Funds = Make(("war", 0.0), ("cities", 0.0), ("politics", 0.0)),
        };
        FoundHouse(w, f);
        Hierarchy.RefreshLeader(w, f);
        Log(w, "empire", $"{Hierarchy.RulerOf(f)!.Name} proclaimed the empire of {f.Name} and founded the {f.Empire.Dynasty} dynasty", new(Faction: f.Id, Site: f.Capital));
    }

    static void Dissolve(World w, Faction f)
    {
        var e = f.Empire!;
        string d = e.Dynasty;
        double funds = 0;
        foreach (var k in Funds) funds += e.Funds[k];
        f.Treasury += funds;
        if (w.Sites[f.Capital].Owner == f.Id) w.Sites[f.Capital].Garrison += e.Guard;
        foreach (var m in f.Members)
        {
            if (Or0(m.Guard ?? 0) != 0) w.Sites[f.Capital].Garrison += m.Guard!.Value;
            ClearCourt(m);
        }
        f.Empire = null;
        Hierarchy.RefreshLeader(w, f);
        Log(w, "empire_fell", $"The {d} dynasty of {f.Name} lost its empire", new(Faction: f.Id));
    }

    /// <summary>
    /// Called when somebody new sits on the throne. A ruler from the house keeps the dynasty; anybody else starts their own.
    /// </summary>
    public static void OnSuccession(World w, Faction f, Member next)
    {
        if (f.Empire is null) return;

        foreach (var m in f.Members)
        {
            if (m != next && m.House == "emperor") m.House = "kin";
        }
        next.Office = null;
        next.Sway = next.Sway is { } s && s.S >= 0.6 ? s : null;
        if (Has(next.House) && next.House != "eunuch")
        {
            next.House = "emperor";
            var spouse = f.Members.Find(m => m.House == "empress");
            if (spouse is not null) spouse.House = "kin";
            PickHeir(w, f);
        }
        else
        {
            string old = f.Empire.Dynasty;
            FoundHouse(w, f);
            f.Cohesion -= 8;
            Log(w, "dynasty", $"The {old} dynasty of {f.Name} ended; the {f.Empire.Dynasty} dynasty began with {next.Name}", new(Faction: f.Id));
        }
    }

    static void PickHeir(World w, Faction f)
    {
        if (f.Members.Any(m => m.House == "heir")) return;

        var p = f.Members.Where(m => m.House == "prince").ToList().SortJs((a, b) => (a.Born ?? 0) - (b.Born ?? 0)).FirstOrDefault();
        if (p is null) return;

        p.House = "heir";
        Log(w, "court", $"{p.Name} was named heir apparent of {f.Name}", new(Faction: f.Id));
    }

    // ───────────── What the government changes, every day ─────────────

    static double EdictPower(World w, Faction f, string type) =>
        f.Empire!.Edicts.Any(e => e.Type == type && e.Stage == "in force") ? f.Empire.Reach * (0.6 + 0.4 * Weight(w, f, "imperial_secretary")) : 0;

    /// <summary>
    /// On top of what the members' jobs give; called right after those are worked out.
    /// </summary>
    public static void ApplyGovernment(World w, Faction f)
    {
        var e = f.Empire;
        var m = f.Mods;
        if (e is null || m is null) return;

        double W(string o) => Weight(w, f, o);
        double E(string t) => EdictPower(w, f, t);
        int provinces = SitesOf(w, f).Count - 1;
        double run = provinces > 0
            ? Math.Min(1, (double)f.Members.Count(x => x.Rank == "governor" && Free(w, x) && !Controlled(x)) / Math.Min(6, provinces))
            : 1; // local administration
        m.Income *= (0.92 + 0.18 * W("treasurer") + 0.08 * run) * (1 - 0.12 * E("tax_relief")) * (1 + 0.2 * E("heavy_tax")) * (1 - 0.05 * E("war_levy"));
        m.BuildDiscount = Math.Min(0.5, m.BuildDiscount + 0.06 * W("imperial_secretary") + 0.15 * E("public_works"));
        m.Recruit *= (1 + 0.1 * W("field_commander")) * (1 + 0.35 * E("war_levy")) * (1 + 0.1 * Or0(e.Movements["war_party"]));
        m.Police += 1.5 * W("justice_chamberlain") + 1.5 * W("censor");
    }

    static double SumFunds(Empire e)
    {
        double a = 0;
        foreach (var x in Funds) a += e.Funds[x];
        return a;
    }

    static void Payday(World w, Faction f)
    {
        var e = f.Empire!;
        double auster = EdictPower(w, f, "austerity"), price = PriceLevel(f), wages = 0;
        // Money that lies idle finds its way into other people's pockets. The Censorate slows it down.
        double idle = f.Treasury + e.Funds["war"] + e.Funds["cities"] + e.Funds["politics"] - 60 * Or0(e.Revenue) - 400;
        if (idle > 0)
        {
            double k = Math.Min(0.5, (0.03 - 0.015 * Weight(w, f, "censor")) * idle / (idle + 60 * Or0(e.Revenue) + 400));
            double was = f.Treasury + SumFunds(e);
            f.Treasury *= f.Treasury > 0 ? 1 - k : 1;
            foreach (var x in Funds) e.Funds[x] = e.Funds[x] * (1 - k);
            Note(f, "embezzled", f.Treasury + SumFunds(e) - was);
        }
        foreach (var m in f.Members)
        {
            if (Has(m.Office)) wages += Pay[Offices[m.Office!].Grade] * price * e.Pay * (1 - 0.4 * auster);
            else if (Has(m.House) && m.House != "emperor") wages += 0.1 * price;
            // who stands near the throne looks at it
            if (m.Rank != "ruler" && m.Kind != "player" && (Has(m.Office) || m.Fief is not null || (Has(m.House) && m.House != "empress")))
                m.Loyalty = Clamp(m.Loyalty - 0.55 * Math.Max(0, (m.Ambition ?? 0) - 0.15), 0, 100);
            // unpaid officials are for sale
            if (Has(m.Office) || m.Rank == "governor") m.Loyalty = Clamp(m.Loyalty + 0.12 * (e.Pay * (1 - 0.4 * auster) - 1) - (f.Treasury < 0 ? 0.2 : 0), 0, 100);
        }
        f.Treasury -= wages;
        Note(f, "officials", -wages);
        if (f.Treasury < 0)
        {
            foreach (var k in (string[])["politics", "cities", "war"])
            {
                double x = Math.Min(e.Funds[k], -f.Treasury);
                if (x > 0)
                {
                    e.Funds[k] = e.Funds[k] - x;
                    f.Treasury += x;
                }
            }
        }
        if ((w.Tick + f.Id) % 10 == 0)
        {
            double spare = Math.Max(0, f.Treasury - 100);
            foreach (var k in Funds)
            {
                double x = spare * 0.3 * e.Budget[k];
                e.Funds[k] = e.Funds[k] + x;
                f.Treasury -= x;
            }
        }
        if ((w.Tick + f.Id) % 30 == 0) e.Ledger = new Ledger { Last = e.Ledger.Now };
    }

    // ───────────── The house: births, ages, deaths, princedoms ─────────────

    static void HouseDay(World w, Faction f)
    {
        var e = f.Empire!;
        var ruler = Hierarchy.RulerOf(f)!;
        foreach (var m in f.Members.ToList())
        {
            if (!Has(m.House) || m.Born is null || m.Kind == "player") continue;
            int age = AgeOf(w, m);
            if (age < 45 || !w.Rng.Chance(0.00012 * JsMath.Pow(1.1, age - 45) * (60.0 / LifeYear))) continue;
            if (m == ruler)
            {
                Log(w, "court", $"Emperor {m.Name} of {f.Name} died at {N(age)}", new(Faction: f.Id));
                Hierarchy.SucceedRuler(w, f);
                return;
            }
            f.Members.SpliceOut(m);
            if (m.House != "eunuch") Log(w, "court", $"{m.Name} of the house of {e.Dynasty} died at {N(age)}", new(Faction: f.Id));
        }
        var house = f.Members.Where(m => Has(m.House)).ToList();
        var mother = house.Find(m => m.House == "empress");
        if (mother is not null && ruler.Jail is null && !Minor(w, ruler) && AgeOf(w, mother) < 42 && house.Count < HouseMax && f.Members.Count < Hierarchy.MemberCap(w, f)
            && w.Rng.Chance(1.0 / (5 * LifeYear)))
        {
            var c = Relative(w, f, "prince", 0);
            Log(w, "court", $"{c.Name} was born to the emperor and empress of {f.Name}", new(Faction: f.Id));
        }
        if (mother is null && !Minor(w, ruler) && ruler.Jail is null && f.Members.Count < Hierarchy.MemberCap(w, f) && w.Rng.Chance(0.01))
        {
            double age = w.Rng.Range(18, 30);
            var c = Relative(w, f, "empress", age, Names.PersonName(w.Rng));
            Log(w, "court", $"{ruler.Name} of {f.Name} married {c.Name}, the new empress", new(Faction: f.Id));
        }
        PickHeir(w, f);
        // A prince or duke lives off an estate and keeps troops there. The warden of the princedom answers for them.
        foreach (var m in f.Members)
        {
            if (m.Fief is not int fief) continue;
            var s = fief >= 0 && fief < w.Sites.Count ? w.Sites[fief] : null;
            if (s is null || s.Owner != f.Id || fief == f.Capital)
            {
                if (Or0(m.Guard ?? 0) != 0 && w.Sites[f.Capital].Owner == f.Id) w.Sites[f.Capital].Garrison += m.Guard!.Value;
                m.Fief = null;
                m.Guard = null;
                continue;
            }
            var warden = f.Members.Find(x => x.Warden == fief && Free(w, x) && !Controlled(x));
            double rent = s.Pop * 0.003, most = s.Pop * (warden is not null ? 0.08 : 0.16);
            f.Treasury -= rent;
            Note(f, "estates", -rent);
            m.Guard = Or0(m.Guard ?? 0) > most ? m.Guard!.Value * 0.99 : Math.Min(most, Or0(m.Guard ?? 0) + rent * 0.5);
            m.Ambition = Clamp((m.Ambition ?? 0.5) + (warden is not null ? -0.0006 : 0.0005), 0, 1);
            m.Loyalty = Clamp(m.Loyalty + (warden is not null ? 0 : 0.05), 0, 100);
        }
        foreach (var m in f.Members)
        {
            if (m.Warden is int wd && !f.Members.Any(x => x.Fief == wd)) m.Warden = null;
        }
    }

    /// <summary>
    /// Elite troops at the palace: paid from the war fund, and on the walls when the capital is in danger.
    /// </summary>
    static void CapitalArmy(World w, Faction f)
    {
        var e = f.Empire!;
        var cap = w.Sites[f.Capital];
        double most = Math.Min(80, 10 + 3 * SitesOf(w, f).Count);
        double cost = e.Guard * 0.06;
        f.Treasury -= cost;
        Note(f, "capital army", -cost);
        if (e.Guard < most && cap.Pop > 30 && Available(f, "war") > 60)
        {
            double n = 0.15 + 0.25 * Weight(w, f, "guard_chamberlain");
            e.Guard += n;
            Spend(f, "war", n * 4 * PriceLevel(f));
            cap.Pop -= n * 0.5;
        }
        if (cap.Garrison < 5 && e.Guard >= 1)
        {
            double n = Math.Min(e.Guard, 6);
            e.Guard -= n;
            cap.Garrison += n * 1.6;
        }
    }

    // ───────────── Edicts ─────────────

    public static OrderResult IssueEdict(World w, Faction f, Member by, string? type, string? text = "", int? target = null, bool force = false)
    {
        var e = f.Empire!;
        if (type is null || !Edicts.TryGet(type, out var d)) return Fail("unknown edict");
        if (e.Edicts.Any(x => x.Type == type && type != "proclamation" && x.Stage != "sent back" && x.Stage != "done")) return Fail("that edict is already under way or in force");
        if (e.Edicts.Count(x => x.Stage is "draft" or "review") >= 3) return Fail("the secretariats are still busy with three edicts");
        if (type == "proclamation" && !Has(text)) return Fail("a proclamation needs a text");
        if (type == "condemn" && (target is not int t || !w.Factions.Has(t) || t == f.Id)) return Fail("whom do you condemn?");
        if (EdictCost(f, type) > Available(f, "politics")) return Fail($"that edict costs {N(EdictCost(f, type))} gold");
        string s = text ?? "null";
        var x = new Edict
        {
            Id = e.NextEdict++, Type = type, Text = s.Length > 160 ? s[..160] : s, Target = target, By = by.Name, Issued = w.Tick, Stage = "draft",
            At = w.Tick + (int)JsMath.Round(1 + 6 * (1 - Weight(w, f, "palace_secretary"))), Force = force,
        };
        e.Edicts.Add(x);
        if (e.Edicts.Count > 24) e.Edicts.RemoveAt(e.Edicts.FindIndex(q => q.Stage is "done" or "sent back" || q == x));
        return OrderResult.Success(("edict", x.Id), ("days", x.At - w.Tick + 1));
    }

    public static string Wording(World w, string? text, string type, int? target) =>
        Has(text) ? text! : $"{Edicts[type].Title}{(target is int t ? $" of {w.Factions.Get(t)?.Name ?? "a fallen nation"}" : "")}";

    static void StepEdicts(World w, Faction f)
    {
        var e = f.Empire!;
        foreach (var x in e.Edicts)
        {
            if (x.Stage == "in force" && w.Tick >= x.Until) x.Stage = "done";
            if ((x.Stage != "draft" && x.Stage != "review") || w.Tick < x.At) continue;
            var d = Edicts[x.Type];
            var head = Holder(w, f, "chancellery");
            if (x.Stage == "draft")
            {
                x.Stage = "review";
                x.At = w.Tick + 1;
                continue;
            }
            if (d.Harsh && head is not null && !Controlled(head) && f.Cohesion < 50 && !x.Force && w.Rng.Chance(0.3 + 0.6 * head.Skill))
            {
                x.Stage = "sent back";
                Log(w, "edict", $"The Chancellery sent back {d.Title}: {f.Name} would not bear it now", new(Faction: f.Id));
                continue;
            }
            if (EdictCost(f, x.Type) > Available(f, "politics"))
            {
                x.Stage = "sent back";
                Log(w, "edict", $"There was no money for {d.Title} in {f.Name}", new(Faction: f.Id));
                continue;
            }
            if (d.Harsh && x.Force) f.Cohesion -= 4; // over the heads of the Chancellery
            x.Stage = "in force";
            x.Sent = w.Tick;
            x.Until = w.Tick + d.Days + HopDays * 4;
            Spend(f, "politics", EdictCost(f, x.Type));
            Log(w, "edict", $"{f.Leader} decreed {Wording(w, x.Text, x.Type, x.Target)} in {f.Name}", new(Faction: f.Id));
            if (x.Type == "open_granaries")
            {
                f.Cohesion = Clamp(f.Cohesion + 5, 0, 100);
                foreach (var s in SitesOf(w, f)) s.Pop *= 1.02;
                e.Grain = Math.Max(0, e.Grain * 0.7);
            }
            if (x.Type == "amnesty")
            {
                foreach (var m in f.Members)
                {
                    if (m.Jail is not null && m.Jail.By is null)
                    {
                        m.Jail = null;
                        m.Loyalty = Clamp(m.Loyalty + 12, 0, 100);
                    }
                }
                f.Justice = Clamp(f.Justice - 4, 0, 100);
            }
            if (x.Type == "condemn")
            {
                var g = x.Target is int t ? w.Factions.Get(t) : null;
                if (g is not null) f.Grudge[g.Id] = Or0(f.Grudge[g.Id]) + 0.5;
            }
        }
        // How much of the realm the newest edict in force has reached: what is cut off from the capital hears nothing.
        double last = -1;
        foreach (var x in e.Edicts)
        {
            if (x.Stage == "in force") last = Math.Max(last, x.Sent!.Value);
        }
        var own = SitesOf(w, f);
        e.Reach = last < 0
            ? 1
            : own.Count(s => f.Dist is not null && f.Dist.TryGet(s.Id, out int d) && d * HopDays <= w.Tick - last) / (double)Math.Max(1, own.Count);
        f.Cohesion = Clamp(f.Cohesion + 0.1 * EdictPower(w, f, "tax_relief") - 0.16 * EdictPower(w, f, "heavy_tax") - 0.08 * EdictPower(w, f, "war_levy"), -20, 100);
    }

    // ───────────── Messengers: edicts abroad, envoys and convoys travel the map and can be caught ─────────────

    public static List<int>? PathBetween(World w, int from, int to, Func<Site, bool>? ok = null)
    {
        var prev = new Dictionary<int, int?> { [from] = null };
        var q = new Queue<int>();
        q.Enqueue(from);
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            if (c == to) break;
            foreach (int n in w.Sites[c].Neighbors)
            {
                if (prev.ContainsKey(n) || !(ok?.Invoke(w.Sites[n]) ?? true)) continue;
                prev[n] = c;
                q.Enqueue(n);
            }
        }
        if (!prev.ContainsKey(to)) return null;

        var path = new List<int>();
        for (int c = to; c != from; c = prev[c]!.Value) path.Insert(0, c);
        return path;
    }

    public static Dispatched? Dispatch(World w, Faction f, string kind, int to, MessengerLoad load, int? from = null, int? toFaction = null, Member? member = null)
    {
        int start = from ?? f.Capital;
        bool Calm(Site s) => s.Owner is not int o || !AtWar(w, f.Id, o) || s.Id == to;
        var path = PathBetween(w, start, to, Calm) ?? PathBetween(w, start, to); // round the enemy if there is a way
        if (path is null) return null;

        var m = new Messenger
        {
            Id = w.NextMessengerId++, Kind = kind, Faction = f.Id, Site = start, To = to, ToFaction = toFaction, Path = path, Progress = 0, Load = load,
            Member = member?.Id, Left = w.Tick,
        };
        if (member is not null) member.Mission = m.Id;
        w.Messengers.Set(m.Id, m);
        double days = 0;
        for (int i = 0; i < path.Count; i++) days += Math.Max(1, JsMath.Round(Armies.HopCost(w, i > 0 ? path[i - 1] : start, path[i]) / 2));
        return new Dispatched(m.Id, days);
    }

    static void StepMessengers(World w)
    {
        foreach (var m in w.Messengers.Values.ToList())
        {
            var f = w.Factions.Get(m.Faction);
            var who = f is not null && m.Member is not null ? Hierarchy.MemberOf(f, m.Member) : null;
            void End()
            {
                w.Messengers.Delete(m.Id);
                if (who is not null) who.Mission = null;
            }
            if (f is null || (m.ToFaction is int tf && !w.Factions.Has(tf)) || (m.Member is not null && (who is null || who.Jail is not null)))
            {
                End();
                continue;
            }
            if (m.Path.Count > 0)
            {
                if (++m.Progress < Math.Max(1, JsMath.Round(Armies.HopCost(w, m.Site, m.Path[0]) / 2))) continue;
                m.Progress = 0;
                m.Site = m.Path[0];
                m.Path.RemoveAt(0);
                var s = w.Sites[m.Site];
                var o = s.Owner is int so ? w.Factions.Get(so) : null;
                if (o is not null && AtWar(w, f.Id, o.Id) && m.Kind != "envoy" && w.Rng.Chance(0.3))
                {
                    End();
                    if (m.Kind == "convoy")
                    {
                        o.Treasury += Or0(m.Load.Cats ?? 0) + Or0(m.Load.Grain ?? 0) * 0.05;
                        if (o.Empire is not null) o.Empire.Grain += Or0(m.Load.Grain ?? 0);
                    }
                    Log(w, m.Kind == "convoy" ? "raid" : "edict", $"{o.Name} caught {(m.Kind == "convoy" ? "a supply convoy" : "a messenger")} of {f.Name} near {s.Name}",
                        new(A: o.Id, B: f.Id, Site: s.Id));
                    continue;
                }
                if (m.Path.Count > 0) continue;
            }
            End();
            if (m.Kind == "edict") ReadAbroad(w, f, w.Factions.Get(m.ToFaction ?? 0)!, m.Load);
            else if (m.Kind == "envoy") HearEnvoy(w, f, w.Factions.Get(m.ToFaction ?? 0)!, who!, m.Load.Proposal);
            else if (m.Kind == "convoy") Unload(f, w, m);
        }
    }

    static void Unload(Faction f, World w, Messenger m)
    {
        var s = w.Sites[m.To];
        if (s.Owner != f.Id) return; // the place was lost on the way, and the load with it
        if (m.Load.Home == true)
        {
            f.Treasury += Or0(m.Load.Cats ?? 0);
            Note(f, "colonies", Or0(m.Load.Cats ?? 0));
            if (f.Empire is not null) f.Empire.Grain += Or0(m.Load.Grain ?? 0);
        }
        else if (s.Colony is { } c)
        {
            c.Granary += Or0(m.Load.Grain ?? 0);
            c.Weapons += Or0(m.Load.Weapons ?? 0);
        }
    }

    public static double Likes(Faction g, int id) => g.Favour is { } fv && fv.TryGet(id, out double v) ? Or0(v) : 0;

    public static void Please(Faction g, int id, double by)
    {
        double v = Clamp(Likes(g, id) + by, 0, 1);
        (g.Favour ??= new JsIdObject<double>())[id] = v;
    }

    static void ReadAbroad(World w, Faction f, Faction g, MessengerLoad x)
    {
        Log(w, "edict_abroad", $"The edict of {f.Name} was read at the court of {g.Name}: {Wording(w, x.Text, x.Type!, x.Target)}", new(A: f.Id, B: g.Id, Site: g.Capital));
        if (x.Type == "condemn")
        {
            if (x.Target == g.Id)
            {
                g.Cohesion -= 3;
                g.Grudge[f.Id] = Or0(g.Grudge[f.Id]) + 0.6;
            }
            else if (x.Target is int t && AtWar(w, g.Id, t))
            {
                Please(g, f.Id, 0.1);
            }
            return;
        }
        Please(g, f.Id, 0.06);
        if (Or0(g.Grudge[f.Id]) != 0) g.Grudge[f.Id] = g.Grudge[f.Id] * 0.7;
    }

    /// <summary>
    /// <paramref name="f"/> asked, <paramref name="g"/> said yes.
    /// </summary>
    public static bool AcceptProposal(World w, Faction f, Faction g, string? what)
    {
        if (what == "peace")
        {
            if (!AtWar(w, f.Id, g.Id)) return false;
            MakePeace(w, f.Id, g.Id, 60);
            return true;
        }
        if (what == "alliance")
        {
            if (AtWar(w, f.Id, g.Id) || Allied(w, f.Id, g.Id)) return false;
            FormAlliance(w, f.Id, g.Id);
            return true;
        }
        if (what == "trade") return EstablishRoute(w, f.Id, g.Id) is not null;
        if (what == "vassalage") return MakeVassal(w, f.Id, g.Id, 300);
        return false;
    }

    static void HearEnvoy(World w, Faction f, Faction g, Member who, string? what)
    {
        if (g.Kind == "player" && !g.Bot) // a person decides for themselves
        {
            g.NextProposal = (g.NextProposal ?? 0) + 1;
            (g.Proposals ??= []).Add(new Proposal(g.NextProposal.Value, f.Id, what!, w.Tick + 180));
            if (g.Proposals.Count > 12) g.Proposals.RemoveAt(0);
            Log(w, "envoy", $"{who.Name}, envoy of {f.Name}, asks {g.Name} for {what}", new(A: f.Id, B: g.Id, Site: g.Capital));
            return;
        }
        double ratio = PowerOf(w, f) / (PowerOf(w, g) + 1);
        var war = w.Wars.Values.FirstOrDefault(x => (x.A == f.Id && x.B == g.Id) || (x.B == f.Id && x.A == g.Id));
        var gr = Hierarchy.RulerOf(g);
        double mood = 0.35 * who.Skill + Likes(g, f.Id) - 0.3 * Or0(g.Grudge[f.Id]) + 0.15 * Weight(w, f, "envoy_chamberlain") + (Controlled(gr) && gr!.Sway!.By == f.Id ? 1 : 0);
        List<int> Enemies(int id)
        {
            var list = new List<int>();
            foreach (var x in w.Wars.Values)
            {
                if (x.A == id) list.Add(x.B);
                else if (x.B == id) list.Add(x.A);
            }
            return list;
        }
        var theirs = Enemies(g.Id);
        bool shared = Enemies(f.Id).Any(theirs.Contains);
        double p = what == "peace" ? mood + (war is not null ? war.Exh[g.Id] * 0.04 : 0) + 0.2 * (ratio - 1)
            : what == "trade" ? 0.4 + mood
            : what == "alliance" ? mood + (shared ? 0.4 : 0) - 0.1
            : SitesOf(w, g).Count <= 3 ? mood + 0.12 * (ratio - 3)
            : 0;
        bool yes = w.Rng.Chance(Clamp(p, 0, 0.95)) && AcceptProposal(w, f, g, what);
        who.Skill = Math.Min(1, who.Skill + 0.01);
        if (!yes) Please(g, f.Id, 0.03);
        Log(w, "envoy", $"{who.Name}, envoy of {f.Name}, asked {g.Name} for {what} and was {(yes ? "heard" : "turned away")}", new(A: f.Id, B: g.Id, Site: g.Capital));
    }

    // ───────────── Officials ─────────────

    public static bool CanServe(World w, Faction f, Member? m) => m is not null && m.Rank != "ruler" && m.House != "empress" && Free(w, m) && m.Mission is null;

    public static void Appoint(World w, Faction f, Member m, string office)
    {
        var old = f.Members.Find(x => x.Office == office);
        if (old is not null)
        {
            old.Office = null;
            old.Loyalty = Clamp(old.Loyalty - 8, 0, 100);
        }
        m.Office = office;
        m.Job = "unassigned";
        m.Order = null;
        m.Ambition ??= w.Rng.Next();
        if (Hierarchy.RankLevel[m.Rank] < 2) m.Rank = "officer";
        m.Loyalty = Clamp(m.Loyalty + 8, 0, 100);
        Log(w, "office", $"{m.Name} became {Offices[office].Name} of {f.Name}", new(Faction: f.Id));
    }

    static Member? RecruitOfficial(World w, Faction f)
    {
        var r = Recruitments[f.Empire!.Method];
        if (f.Members.Count >= Hierarchy.MemberCap(w, f) || Available(f, "politics") < r.Cost + 20) return null;

        double loyalty = w.Rng.Range(r.LoyaltyLo, r.LoyaltyHi);
        var m = Hierarchy.AddMember(w, f, rank: "member", site: f.Capital, loyalty: loyalty);
        m.Skill = w.Rng.Range(r.SkillLo, r.SkillHi);
        m.Ambition = w.Rng.Next();
        Spend(f, "politics", r.Cost);
        return m;
    }

    static readonly string[] Soldierly = ["guard_chamberlain", "field_commander", "cavalry_general"];

    /// <summary>
    /// Fills the empty chairs, one a day at most, the highest first.
    /// </summary>
    static void Staff(World w, Faction f)
    {
        var open = Offices.Keys.Where(o => !f.Members.Any(m => m.Office == o)).ToList().SortJs((a, b) => Offices[a].Grade - Offices[b].Grade).FirstOrDefault();
        if (open is null) return;

        bool soldierly = Soldierly.Contains(open);
        var leading = Armies.ArmiesOf(w, f.Id).Select(a => a.General).ToHashSet();
        double Fit(Member m) => m.Skill * 40 + m.Loyalty * 0.4 + (m.House is "prince" or "kin" ? 6 : 0) + (soldierly && m.Job == "soldier" ? 10 : 0)
            + (Hierarchy.RankLevel[m.Rank] == 2 ? 5 : 0);
        var best = f.Members.Where(m => CanServe(w, f, m) && !Has(m.Office) && m.Kind != "player" && m.House != "heir" && Hierarchy.RankLevel[m.Rank] <= 2
                && !leading.Contains(m.Id) && m.Loyalty > 35).ToList().SortJs((a, b) => Fit(b) - Fit(a)).FirstOrDefault()
            ?? RecruitOfficial(w, f);
        if (best is not null) Appoint(w, f, best, open);
    }

    public static void Enfeoff(World w, Faction f, Member m, int site)
    {
        m.Fief = site;
        m.Guard ??= 0;
        m.Ambition ??= w.Rng.Next();
        m.Loyalty = Clamp(m.Loyalty + 10, 0, 100);
        if (!Has(m.Office)) m.Site = site;
        Log(w, "office", $"{m.Name} received the {(Has(m.House) ? "princedom" : "duchy")} of {SN(w, site)} in {f.Name}", new(Faction: f.Id, Site: site));
    }

    static JsSet<int> Fiefs(Faction f) => new(f.Members.Where(m => m.Fief is not null).Select(m => m.Fief!.Value));

    // ───────────── The emperor of a nation led by the computer ─────────────

    static void Govern(World w, Faction f)
    {
        var e = f.Empire!;
        var own = SitesOf(w, f);
        bool war = w.Wars.Values.Any(x => x.A == f.Id || x.B == f.Id);
        e.Budget = war ? Make(("war", 0.45), ("cities", 0.15), ("politics", 0.15))
            : f.Archetype == "builder" ? Make(("war", 0.15), ("cities", 0.45), ("politics", 0.15))
            : f.Archetype == "opportunist" ? Make(("war", 0.2), ("cities", 0.25), ("politics", 0.3))
            : Make(("war", 0.4), ("cities", 0.2), ("politics", 0.15));
        e.Pay = f.Treasury > 400 ? 1.3 : f.Treasury < 40 ? 0.7 : 1;
        e.Method = f.Treasury > 200 && f.Archetype == "builder" ? "examination" : f.Archetype == "warmonger" ? "patronage" : "recommendation";
        void Decree(string edict) => IssueEdict(w, f, Hierarchy.RulerOf(f)!, edict);
        if (w.Rng.Chance(0.3))
        {
            if (f.Cohesion < 35 && Available(f, "politics") > 2 * EdictCost(f, "open_granaries")) Decree("open_granaries");
            else if (f.Cohesion < 50 && f.Treasury > 150) Decree("tax_relief");
            else if (war && f.Cohesion > 55) Decree("war_levy");
            else if (f.Treasury < 0) Decree("austerity");
            else if (f.Treasury < 60 && f.Cohesion > 65) Decree("heavy_tax");
            else if (Available(f, "politics") > 3 * EdictCost(f, "public_works")) Decree("public_works");
        }
        var taken = Fiefs(f);
        var prince = f.Members.Find(m => m.House is "prince" or "kin" && m.Fief is null && Free(w, m) && m.Kind != "player");
        if (prince is not null && taken.Size < Math.Floor(own.Count / 5.0) && w.Rng.Chance(0.15))
        {
            var cands = own.Where(x => x.Id != f.Capital && !taken.Has(x.Id) && x.Colony is null).ToList().SortJs((a, b) => b.Pop - a.Pop);
            if (cands.Count > 1) Enfeoff(w, f, prince, cands[1].Id);
        }
        foreach (int id in taken)
        {
            if (f.Members.Any(m => m.Warden == id) || !w.Rng.Chance(0.1)) continue;
            var c = f.Members.Find(m => CanServe(w, f, m) && !Has(m.Office) && !Has(m.House) && m.Warden is null && m.Kind != "player" && Hierarchy.RankLevel[m.Rank] <= 2 && m.Loyalty > 55);
            if (c is not null) c.Warden = id;
        }
        if (e.Funds["politics"] > 60 && w.Rng.Chance(0.2))
            Sponsor(w, f, f.Cohesion < 60 ? "loyalist" : f.Justice < 55 ? "reform" : "war_party", JsMath.Round(Math.Min(40 * PriceLevel(f), e.Funds["politics"] * 0.3)));
        if (w.Messengers.Size < 60 && w.Rng.Chance(0.12)) AiEnvoy(w, f, own);
        if (w.Rng.Chance(0.1))
        {
            var s = own.Where(x => (x.Expanded ?? 0) < 4 && x.Tier >= 2).ToList().SortJs((a, b) => b.Pop - a.Pop).FirstOrDefault();
            if (s is not null && e.Funds["cities"] > ExpandCost(f, s)) ExpandCity(w, f, s);
        }
    }

    static void AiEnvoy(World w, Faction f, List<Site> own)
    {
        var who = f.Members.Where(m => CanServe(w, f, m) && m.Kind != "player" && (m.Office == "envoy_chamberlain" || m.House is "prince" or "kin") && m.Fief is null)
            .ToList().SortJs((a, b) => b.Skill - a.Skill).FirstOrDefault();
        if (who is null) return;

        var wars = w.Wars.Values.Where(x => x.A == f.Id || x.B == f.Id).ToList();
        var tired = wars.Find(x => x.Exh[f.Id] > 8);
        var near = new JsSet<int>(own.SelectMany(s => s.Neighbors.Select(n => w.Sites[n].Owner))
            .Where(o => o is int i && i != f.Id && !AtWar(w, f.Id, i) && !Allied(w, f.Id, i)).Select(o => o!.Value));
        Faction? g;
        if (tired is not null) g = w.Factions.Get(tired.A == f.Id ? tired.B : tired.A);
        else
        {
            var list = near.ToList();
            int pick = (int)Math.Floor(w.Rng.Next() * list.Count); // rng.pick: an empty list still draws
            g = pick < list.Count ? w.Factions.Get(list[pick]) : null;
        }
        if (g is null || Newcomer(w, g) || Shielded(g)) return;

        string what = tired is not null ? "peace"
            : SitesOf(w, g).Count <= 3 && !w.Vassals.Has(g.Id) && PowerOf(w, f) > 4 * PowerOf(w, g) ? "vassalage"
            : wars.Count > 0 ? "alliance"
            : "trade";
        Dispatch(w, f, "envoy", g.Capital, new MessengerLoad { Proposal = what }, toFaction: g.Id, member: who);
    }

    public static void Sponsor(World w, Faction f, string movement, double amount)
    {
        Spend(f, "politics", amount);
        var e = f.Empire!;
        e.Movements[movement] = Clamp(Or0(e.Movements[movement]) + amount / (100 * PriceLevel(f)), 0, 2);
    }

    public static double ExpandCost(Faction f, Site s) => JsMath.Round((80 + 60 * (s.Expanded ?? 0)) * PriceLevel(f));

    public static void ExpandCity(World w, Faction f, Site s)
    {
        Spend(f, "cities", ExpandCost(f, s));
        s.Expanded = (s.Expanded ?? 0) + 1;
        Log(w, "growth", $"{f.Name} expanded {s.Name} with new quarters", new(Faction: f.Id, Site: s.Id));
    }

    public static void StepEmpires(World w)
    {
        foreach (var f in w.Factions.Values.ToList())
        {
            int n = SitesOf(w, f).Count;
            if (f.Favour is { } fv)
            {
                foreach (var (id, v) in fv)
                {
                    double nv = v * 0.9985;
                    if (nv < 0.02 || !w.Factions.Has(id)) fv.Delete(id);
                    else fv[id] = nv;
                }
            }
            if (f.Proposals is not null) f.Proposals = [.. f.Proposals.Where(p => p.Until > w.Tick && w.Factions.Has(p.From))];
            if (f.Empire is null)
            {
                if (Automatic(f) && n >= EmpireAt) Proclaim(w, f);
                continue;
            }
            if (n <= FallsAt)
            {
                Dissolve(w, f);
                continue;
            }
            var e = f.Empire;
            if (Hierarchy.RulerOf(f)!.House != "emperor") OnSuccession(w, f, Hierarchy.RulerOf(f)!); // the realm split and somebody else was left on the throne
            Payday(w, f);
            HouseDay(w, f);
            CapitalArmy(w, f);
            StepEdicts(w, f);
            foreach (var (k, v) in e.Movements.ToList())
            {
                if (v < 0.02) e.Movements.Delete(k);
                else e.Movements[k] = v * 0.99;
            }
            var r = Hierarchy.RulerOf(f)!;
            f.Cohesion = Clamp(f.Cohesion + 0.08 * Weight(w, f, "chancellor") + 0.04 * Or0(e.Movements["loyalist"]) - (r.Jail is not null ? 0.15 : 0) - (HeirOf(f) is not null ? 0 : 0.03), -20, 100);
            f.Justice = Clamp(f.Justice + 0.1 * Or0(e.Movements["reform"]), 0, 100);
            if (Automatic(f) || e.Delegate)
            {
                if ((w.Tick + f.Id) % 3 == 0) Staff(w, f);
            }
            if (Automatic(f) && (w.Tick + f.Id) % 10 == 0) Govern(w, f);
        }
        StepMessengers(w);
    }

    // ───────────── Orders a player can give ─────────────

    /// <summary>
    /// The orders of an empire; <see cref="Decision.Who"/> names the offices that may give one besides the sovereign.
    /// </summary>
    public static readonly Dictionary<string, Decision> Imperial = new()
    {
        ["proclaim_empire"] = new((w, f, m, o) =>
        {
            if (f.Empire is not null) return Fail("it already is an empire");
            if (m.Rank != "ruler") return Fail("only the ruler may do that");
            if (SitesOf(w, f).Count < ProclaimAt) return Fail($"an empire needs at least {N(ProclaimAt)} places");
            Proclaim(w, f);
            return OrderResult.Success();
        }, Any: true),
        ["appoint_office"] = new((w, f, m, o) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            if (o.Office is null || !Offices.Has(o.Office)) return Fail($"unknown office; one of {string.Join(", ", Offices.Keys)}");
            if (!CanServe(w, f, t)) return Fail("that person cannot serve now");
            if (t!.Office == o.Office) return Fail("they already hold it");
            if (m.Rank != "ruler" && RegentOf(w, f) != m && Offices[o.Office].Grade < 3) return Fail("only the emperor fills the great offices");
            Appoint(w, f, t, o.Office);
            return OrderResult.Success();
        }, Who: ["chancellor"]),
        ["dismiss_office"] = new((w, f, m, o) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            if (!Has(t?.Office)) return Fail("they hold no office");
            string was = t!.Office!;
            t.Office = null;
            t.Loyalty = Clamp(t.Loyalty - 12, 0, 100);
            Log(w, "office", $"{t.Name} was dismissed as {Offices[was].Name} of {f.Name}", new(Faction: f.Id));
            return OrderResult.Success();
        }),
        ["name_heir"] = new((w, f, m, o) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            if (t is null || t.House is not ("prince" or "kin")) return Fail("the heir must be a prince or kinsman of the house");
            var old = f.Members.Find(x => x.House == "heir");
            if (old is not null)
            {
                old.House = "prince";
                old.Loyalty = Clamp(old.Loyalty - 25, 0, 100);
                old.Ambition = Clamp((old.Ambition ?? 0.5) + 0.3, 0, 1);
            }
            t.House = "heir";
            Log(w, "court", $"{t.Name} was named heir apparent of {f.Name}", new(Faction: f.Id));
            return OrderResult.Success();
        }),
        ["adopt"] = new((w, f, m, o) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            if (t is null || t.Rank == "ruler" || Has(t.House)) return Fail("choose somebody outside the house");
            if (f.Members.Count(x => Has(x.House)) >= HouseMax) return Fail("the house is full");
            t.House = "prince";
            t.Loyalty = Clamp(t.Loyalty + 15, 0, 100);
            Log(w, "court", $"{t.Name} was adopted into the house of {f.Empire!.Dynasty}", new(Faction: f.Id));
            return OrderResult.Success();
        }),
        ["enfeoff"] = new((w, f, m, o) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            var s = o.Site is int si && si >= 0 && si < w.Sites.Count ? w.Sites[si] : null;
            if (t is null || t.Rank == "ruler" || Minor(w, t) || t.Jail is not null) return Fail("that person cannot hold an estate");
            if (s is null || s.Owner != f.Id || s.Id == f.Capital) return Fail("an estate is one of your places, not the capital");
            if (Fiefs(f).Has(s.Id)) return Fail("that estate is taken");
            if (t.Fief is not null) return Fail("they already hold one");
            Enfeoff(w, f, t, s.Id);
            return OrderResult.Success();
        }),
        ["revoke_fief"] = new((w, f, m, o) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            if (t?.Fief is not int fief) return Fail("they hold no estate");
            w.Sites[fief].Garrison += Or0(t.Guard ?? 0) * 0.5;
            t.Ambition = Clamp((t.Ambition ?? 0.5) + 0.3, 0, 1);
            t.Loyalty = Clamp(t.Loyalty - 30, 0, 100);
            t.Fief = null;
            t.Guard = null;
            Log(w, "office", $"{f.Leader} took the estate of {t.Name} away", new(Faction: f.Id));
            return OrderResult.Success();
        }),
        ["assign_warden"] = new((w, f, m, o) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            if (!CanServe(w, f, t) || t!.Fief is not null) return Fail("that person cannot serve now");
            if (o.Site is not int site || !Fiefs(f).Has(site)) return Fail("nobody holds that place as an estate");
            foreach (var x in f.Members)
            {
                if (x.Warden == site) x.Warden = null;
            }
            t.Warden = site;
            return OrderResult.Success();
        }, Who: ["chancellor", "censor"]),
        ["call_banners"] = new((w, f, m, o) =>
        {
            double n = 0;
            foreach (var x in f.Members)
            {
                if (x.Fief is not int fief || !(x.Guard >= 1) || (o.Member is not null && x.Id != o.Member)) continue;
                if (x.Loyalty < 40)
                {
                    x.Ambition = Clamp((x.Ambition ?? 0.5) + 0.1, 0, 1);
                    continue;
                }
                double k = x.Guard!.Value * 0.8;
                w.Sites[fief].Garrison += k;
                x.Guard -= k;
                x.Loyalty = Clamp(x.Loyalty - 5, 0, 100);
                n += k;
            }
            return Or0(n) != 0 ? OrderResult.Success(("troops", JsMath.Round(n))) : Fail("no prince or duke answered");
        }, Who: ["field_commander"]),
        ["set_budget"] = new((w, f, m, o) =>
        {
            var e = f.Empire!;
            var b = new JsMap<string, double>();
            foreach (var k in Funds)
            {
                double? given = k == "war" ? o.War : k == "cities" ? o.Cities : o.Politics;
                double v = given ?? e.Budget[k] * 100;
                if (!(v >= 0 && v <= 100)) return Fail("shares go from 0 to 100");
                b.Set(k, v / 100);
            }
            if (b["war"] + b["cities"] + b["politics"] > 1.0001) return Fail("the shares add up to more than 100");
            e.Budget = b;
            return OrderResult.Success();
        }, Who: ["chancellor", "treasurer"]),
        ["set_pay"] = new((w, f, m, o) =>
        {
            if (!(o.Amount >= 0 && o.Amount <= 300)) return Fail("pay goes from 0 to 300 percent");
            f.Empire!.Pay = o.Amount!.Value / 100;
            return OrderResult.Success();
        }, Who: ["chancellor", "treasurer"]),
        ["set_recruitment"] = new((w, f, m, o) =>
        {
            if (o.Method is null || !Recruitments.Has(o.Method)) return Fail($"method: {string.Join(", ", Recruitments.Keys)}");
            f.Empire!.Method = o.Method;
            return OrderResult.Success();
        }, Who: ["chancellor"]),
        ["recruit_official"] = new((w, f, m, o) =>
        {
            var t = RecruitOfficial(w, f);
            return t is not null ? OrderResult.Success(("member", t.Id)) : Fail("no room at court, or no money");
        }, Who: ["chancellor"]),
        ["delegate"] = new((w, f, m, o) =>
        {
            f.Empire!.Delegate = o.On != false;
            return OrderResult.Success(("delegate", f.Empire.Delegate));
        }),
        ["issue_edict"] = new((w, f, m, o) => IssueEdict(w, f, m, o.Edict, o.Text ?? "", o.Target, o.Force == true)),
        ["send_edict"] = new((w, f, m, o) =>
        {
            var x = f.Empire!.Edicts.Find(e => e.Id == o.Id);
            var g = o.Faction is int gi ? w.Factions.Get(gi) : null;
            if (x?.Sent is null || x.Sent == 0) return Fail("no such edict, or it has not been published yet");
            if (g is null || g == f) return Fail("unknown nation");
            if (Available(f, "politics") < 5) return Fail("no money for a messenger");
            var r = Dispatch(w, f, "edict", g.Capital, new MessengerLoad { Type = x.Type, Text = x.Text, Target = x.Target }, toFaction: g.Id);
            if (r is null) return Fail("no way there");
            Spend(f, "politics", 5);
            return OrderResult.Success(("id", r.Id), ("days", r.Days));
        }, Who: ["envoy_chamberlain", "chancellor"]),
        ["send_envoy"] = new((w, f, m, o) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            var g = o.Faction is int gi ? w.Factions.Get(gi) : null;
            if (o.Proposal is null || !Proposals.Contains(o.Proposal)) return Fail($"proposal: {string.Join(", ", Proposals)}");
            if (g is null || g == f) return Fail("unknown nation");
            if (!CanServe(w, f, t)) return Fail("that person cannot go now");
            if (Armies.ArmiesOf(w, f.Id).Any(a => a.General == t!.Id)) return Fail("they lead an army");
            var r = Dispatch(w, f, "envoy", g.Capital, new MessengerLoad { Proposal = o.Proposal }, toFaction: g.Id, member: t);
            return r is not null ? OrderResult.Success(("id", r.Id), ("days", r.Days)) : Fail("no way there");
        }, Who: ["envoy_chamberlain", "chancellor"]),
        ["declare_war"] = new((w, f, m, o) =>
        {
            var g = o.Faction is int gi ? w.Factions.Get(gi) : null;
            if (g is null || g == f) return Fail("unknown nation");
            if (AtWar(w, f.Id, g.Id)) return Fail("you are already at war with them");
            if (Newcomer(w, g) || Shielded(g)) return Fail("that nation is under protection");
            if (w.Truces.TryGet(Key(f.Id, g.Id), out int until) && until > w.Tick) return Fail($"there is a truce for {N(until - w.Tick)} more days");
            return DeclareWar(w, f.Id, g.Id) ? OrderResult.Success() : Fail("a vassal and its lord cannot fight each other");
        }, Any: true),
        ["answer_proposal"] = new((w, f, m, o) =>
        {
            int i = (f.Proposals ?? []).FindIndex(p => p.Id == o.Id);
            if (i < 0) return Fail("no such proposal");
            var p = f.Proposals![i];
            var g = w.Factions.Get(p.From);
            f.Proposals.RemoveAt(i);
            if (o.On == false)
            {
                Log(w, "envoy", $"{f.Name} turned the envoy of {g?.Name ?? "undefined"} away", new(A: f.Id, B: g?.Id));
                return OrderResult.Success();
            }
            return AcceptProposal(w, g!, f, p.What) ? OrderResult.Success() : Fail("it is no longer possible");
        }, Any: true, Who: ["envoy_chamberlain"]),
        ["expand_city"] = new((w, f, m, o) =>
        {
            var s = o.Site is int si && si >= 0 && si < w.Sites.Count ? w.Sites[si] : null;
            if (s is null || s.Owner != f.Id) return Fail("not one of your places");
            if ((s.Expanded ?? 0) >= 4) return Fail("it cannot grow any further");
            if (Available(f, "cities") < ExpandCost(f, s)) return Fail($"that costs {N(ExpandCost(f, s))} gold");
            ExpandCity(w, f, s);
            return OrderResult.Success();
        }, Who: ["chancellor", "treasurer", "imperial_secretary"]),
        ["sponsor_movement"] = new((w, f, m, o) =>
        {
            if (o.Movement is null || !Movements.Contains(o.Movement)) return Fail($"movement: {string.Join(", ", Movements)}");
            if (!(o.Amount >= 10 && o.Amount <= 5000)) return Fail("from 10 to 5000 gold");
            if (Available(f, "politics") < o.Amount) return Fail("not enough gold");
            Sponsor(w, f, o.Movement, o.Amount!.Value);
            return OrderResult.Success();
        }, Who: ["chancellor"]),
    };
}
