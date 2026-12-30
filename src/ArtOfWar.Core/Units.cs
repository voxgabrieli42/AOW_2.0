using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// A unit size: the least troops it has, the title of who leads it, and of who stands in.
/// </summary>
public sealed record UnitSize(string Type, double From, string Lead, string? Second = null);

/// <summary>
/// A unit order. Attack and defence: the share added or taken; loss: how much of the casualties falls on the unit; supply: days of food
/// found each day; morale: what it gives back; works: what it does against walls and forts.
/// </summary>
public sealed record UnitOrderKind(double Attack, double Defence, double Loss, double Supply = 0, double Morale = 0, double Works = 0);

/// <summary>
/// How well trained a unit is: what it is worth, and how easily it panics.
/// </summary>
public sealed record Training(double Power, double Fear);

/// <summary>
/// What the units of an army change in a fight.
/// </summary>
public sealed record Tactics(double Attack, double Defence, double Loss, double Supply, double Morale, double Works);

/// <summary>
/// Where somebody serves: the army they lead, the unit they lead, or the unit they are in.
/// </summary>
public sealed record Post(string As, int Army, string? ArmyName, int? Unit, string? Name, string Type, double Troops, int Site);

/// <summary>
/// How an army is organised and led (strategic-server/src/units.js). Sizes, from the largest: brigade, regiment, battalion, platoon,
/// squad, section. An army is made of units one step smaller, each with its leader and its own order, so a commander can direct them
/// like in a strategy game. What the units do changes how the army attacks, defends and lives. With every unit in line, nothing changes.
/// </summary>
public static class Units
{
    public static readonly UnitSize[] Sizes =
    [
        new("brigade", 150, "General", "Vice-general"),
        new("regiment", 100, "General", "Assistant general"),
        new("battalion", 35, "Major"),
        new("platoon", 15, "Sergeant"),
        new("squad", 6, "Squad leader"),
        new("section", 2, "Head of section"),
    ];

    public static UnitSize SizeOf(double n) => Array.Find(Sizes, s => JsMath.Round(n) >= s.From) ?? Sizes[^1];

    /// <summary>
    /// Troops in each unit of an army that size.
    /// </summary>
    static readonly Dictionary<string, double> Part = new()
    {
        ["brigade"] = 50, ["regiment"] = 36, ["battalion"] = 17, ["platoon"] = 8, ["squad"] = 3, ["section"] = 1000,
    };

    public const int MaxUnits = 12, MaxDetached = 4;

    public static readonly JsMap<string, UnitOrderKind> UnitOrders = Make(
        ("line", new UnitOrderKind(0, 0, 1)),
        ("assault", new UnitOrderKind(0.4, -0.2, 1.6)),
        ("hold", new UnitOrderKind(-0.35, 0.4, 0.7)),
        ("flank", new UnitOrderKind(0.5, -0.1, 1.3)), // only works while others hold the enemy in front
        ("skirmish", new UnitOrderKind(0.05, 0.15, 0.8)),
        ("forage", new UnitOrderKind(-0.7, -0.4, 0.5, Supply: 2.5)),
        ("reserve", new UnitOrderKind(-0.6, 0, 0.2, Morale: 1.2)),
        ("sabotage", new UnitOrderKind(-0.5, -0.5, 1.1, Works: 1))); // special forces against walls and forts

    static JsMap<string, T> Make<T>(params (string Key, T Value)[] entries)
    {
        var map = new JsMap<string, T>();
        foreach (var (k, v) in entries) map.Set(k, v);
        return map;
    }

    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    static Unit NewUnit(Army army, double n, int i, Rng rng)
    {
        int id = (army.NextUnit ?? 0) + 1;
        army.NextUnit = id;
        string name = Names.PersonName(rng);
        double skill = rng.Range(0.3, 0.8);
        return new Unit { Id = id, Name = JsNumber.ToString(i + 1), N = n, Order = "line", Leader = new UnitLeader(name, skill, null), Special = false };
    }

    /// <summary>
    /// Made when first needed, always the same way for the same army.
    /// </summary>
    public static List<Unit> UnitsOf(Army army)
    {
        if (army.Units is not { Count: > 0 })
        {
            var rng = new Rng(army.Id * 7919.0 + army.Born);
            double k = Clamp(Math.Floor(army.Troops / Part[SizeOf(army.Troops).Type]), 1, MaxUnits);
            var list = new List<Unit>();
            for (int i = 0; i < k; i++) list.Add(NewUnit(army, army.Troops / k, i, rng));
            army.Units = list;
        }
        return army.Units;
    }

    /// <summary>
    /// After losses or reinforcements: losses fall on the units by what they were doing, newcomers are shared out. Units of one person
    /// join another.
    /// </summary>
    public static void SettleUnits(Army army)
    {
        if (army.Units is not { } units) return;

        double have = 0;
        foreach (var u in units) have += u.N;
        double diff = army.Troops - have;
        if (diff < 0)
        {
            var weights = units.Select(u => u.N * UnitOrders[u.Order].Loss).ToList();
            double t = 0;
            foreach (var x in weights) t += x;
            if (Or0(t) == 0) t = 1;
            for (int i = 0; i < units.Count; i++) units[i].N = Math.Max(0, units[i].N + (diff * weights[i]) / t);
            have = 0;
            foreach (var u in units) have += u.N;
        }
        double k = have > 0 ? army.Troops / have : 1;
        foreach (var u in units) u.N *= k;
        while (units.Count > 1)
        {
            int i = units.FindIndex(u => u.N < 2);
            if (i < 0) break;
            var gone = units[i];
            units.RemoveAt(i);
            var to = units[0];
            foreach (var b in units) to = b.N < to.N ? b : to;
            to.N += gone.N;
            TakeIn(to, gone.Men);
        }
    }

    /// <summary>
    /// Members who serve in a unit without leading it; the troops are counted apart.
    /// </summary>
    static void TakeIn(Unit u, IEnumerable<int>? men)
    {
        if (men is null || !men.Any()) return;
        u.Men = [.. new JsSet<int>((u.Men ?? []).Concat(men))];
    }

    static void Leave(World w, Faction f, int id)
    {
        foreach (var a in Armies.ArmiesOf(w, f.Id))
        {
            foreach (var u in a.Units ?? [])
            {
                if (u.Men is not null && u.Men.Contains(id)) u.Men = [.. u.Men.Where(x => x != id)];
            }
        }
    }

    /// <summary>
    /// Where somebody serves: the army they lead, the unit they lead, or the unit they are in. Null: nowhere.
    /// </summary>
    public static Post? PostOf(World w, Faction f, Member m)
    {
        static Post Show(string As, Army a, Unit? u) =>
            new(As, a.Id, a.Name, u?.Id, u is not null ? u.Name : a.Name, SizeOf(u is not null ? u.N : a.Troops).Type, JsMath.Round(u is not null ? u.N : a.Troops), a.Site);
        var all = Armies.ArmiesOf(w, f.Id);
        var led = all.Find(a => a.General == m.Id);
        if (led is not null) return Show("general", led, null);
        foreach (var As in (string[])["leader", "soldier"])
        {
            foreach (var a in all)
            {
                var u = a.Units?.Find(x => As == "leader" ? x.Leader.Member == m.Id : x.Men is not null && x.Men.Contains(m.Id));
                if (u is not null) return Show(As, a, u);
            }
        }
        return null;
    }

    static double SkillOf(Faction f, Unit u)
    {
        var m = u.Leader.Member is not null ? Hierarchy.MemberOf(f, u.Leader.Member) : null;
        return m is not null && m.Jail is null ? m.Skill : u.Leader.Skill;
    }

    /// <summary>
    /// How well trained a unit is: how much it is worth, and how easily it panics (battle.js). Battles teach, up to crack troops.
    /// </summary>
    public static readonly Dictionary<string, Training> Trainings = new()
    {
        ["recruit"] = new(0.85, 2.2), ["trained"] = new(1, 1), ["veteran"] = new(1.1, 0.6), ["crack"] = new(1.2, 0.35), ["special"] = new(1.3, 0.2),
    };

    public static readonly string[] TrainLadder = ["recruit", "trained", "veteran", "crack"];

    public static string TrainOf(Army army, Unit u) =>
        u.Train ?? (u.Special ? "special" : army.Levy == true ? "recruit" : Or0(army.Elite ?? 0) != 0 ? "crack" : "trained");

    /// <summary>
    /// A unit in panic for a day: it obeys no order.
    /// </summary>
    static readonly UnitOrderKind Panic = new(-0.9, -0.6, 1.6);

    static bool Panicked(Unit u) => (u.Panic ?? 0) != 0;

    static readonly string[] Pinning = ["hold", "line", "assault"];

    public static Tactics TacticsOf(Faction f, Army army)
    {
        double attack = 1, defence = 1, loss = 1, supply = 0, morale = 0, works = 0;
        if (army.Units is not { } units || units.All(u => u.Order == "line" && !Panicked(u) && TrainOf(army, u) == "trained"))
            return new Tactics(attack, defence, loss, supply, morale, works);

        double total = 0, held = 0;
        foreach (var u in units) total += u.N;
        if (Or0(total) == 0) total = 1;
        foreach (var u in units)
        {
            if (Pinning.Contains(u.Order)) held += u.N;
        }
        bool pinned = held / total >= 0.35;
        loss = 0;
        foreach (var u in units)
        {
            var o = Panicked(u) ? Panic : UnitOrders[u.Order];
            double share = u.N / total, k = (0.7 + 0.6 * SkillOf(f, u) + (u.Special ? 0.3 : 0)) * Trainings[TrainOf(army, u)].Power;
            double Good(double v) => v > 0 ? v * k : v;
            if (u.Order == "line" && !Panicked(u))
            {
                attack += share * (Trainings[TrainOf(army, u)].Power - 1);
                defence += share * (Trainings[TrainOf(army, u)].Power - 1);
            }
            attack += share * (u.Order == "flank" && !pinned ? -0.2 : Good(o.Attack));
            defence += share * Good(o.Defence);
            loss += share * (1 + (o.Loss - 1) * 0.5);
            supply += share * o.Supply;
            morale += share * o.Morale;
            works += o.Works * (u.Special ? 1 : 0.3) * Math.Min(1, u.N / 4) * k;
        }
        works = Math.Min(0.5, works * 0.12);
        return new Tactics(attack, defence, loss, supply, morale, works);
    }

    public static double EliteFactor(Army army) => 1 + 0.5 * Math.Min(1, Or0(army.Elite ?? 0) / Math.Max(1, army.Troops));

    /// <summary>
    /// High commanders travel to an army and take over when they arrive.
    /// </summary>
    public static void StepCommanders(World w)
    {
        foreach (var a in w.Armies.Values)
        {
            if (a.Incoming is null || w.Tick < a.Incoming.At) continue;
            var f = w.Factions.Get(a.Faction);
            var m = f is not null ? Hierarchy.MemberOf(f, a.Incoming.Member) : null;
            if (m is not null && Duels.DuelOf(w, f!, x => x.M == m || x.M.Id == a.General) is not null) continue; // they wait until it is over
            a.Incoming = null;
            if (m is null || m.Jail is not null) continue;
            foreach (var b in Armies.ArmiesOf(w, f!.Id))
            {
                if (b.General == m.Id) b.General = null;
            }
            a.General = m.Id;
            a.Morale = Clamp(a.Morale + 8, 0, 100);
            Log(w, "command", $"{m.Name} took command of the army of {f.Name} at {SN(w, a.Site)}", new(Faction: f.Id, Site: a.Site));
        }
    }

    public static double CommandBonus(Faction f, Army army)
    {
        var m = army.General is not null ? Hierarchy.MemberOf(f, army.General) : null;
        return m is not null ? (m.Office == "field_commander" ? 1.15 : m.Office == "cavalry_general" ? 1.1 : 1) * (m.Rank == "ruler" ? 1.15 : 1) : 1;
    }

    public static double MarchFactor(Faction f, Army army)
    {
        var m = army.General is not null ? Hierarchy.MemberOf(f, army.General) : null;
        return (m?.Office == "cavalry_general" ? 0.7 : 1) * HorseRules.RideFactor(army); // the General of Cavalry, and the horses themselves
    }

    public static OrderResult DispatchCommander(World w, Faction f, Member m, Army army)
    {
        var now = Armies.ArmiesOf(w, f.Id).Find(a => a.General == m.Id);
        int from = now is not null ? now.Site : m.Site;
        if (now == army) return Fail("they already lead it");
        var path = from == army.Site
            ? []
            : Empires.PathBetween(w, from, army.Site, s => s.Owner is null || s.Owner == f.Id || s.Id == army.Site) ?? Empires.PathBetween(w, from, army.Site) ?? [];
        double days = 0;
        for (int i = 0; i < path.Count; i++) days += Math.Max(1, JsMath.Round(Armies.HopCost(w, i > 0 ? path[i - 1] : from, path[i]) / 2));
        army.Incoming = new Incoming(m.Id, w.Tick + (int)Math.Max(1, days));
        return OrderResult.Success(("days", Math.Max(1, days)));
    }

    // ───────────── Orders ─────────────

    /// <summary>
    /// Who may direct an army: the ruler, a marshal, the high commanders and the general who leads it.
    /// </summary>
    public static bool Commands(Faction f, Member m, Army? army) =>
        m.Rank == "ruler" || m.Rank == "marshal" || m.Office == "field_commander" || m.Office == "cavalry_general" || (army is not null && army.General == m.Id);

    static Army? Own(World w, Faction f, int? id)
    {
        var a = id is int i ? w.Armies.Get(i) : null;
        return a is not null && a.Faction == f.Id ? a : null;
    }

    delegate OrderResult UnitCommand(World w, Faction f, Member m, Order o, Army a, Unit? u);

    static Func<World, Faction, Member, Order, OrderResult> WithUnit(UnitCommand fn) => (w, f, m, o) =>
    {
        var a = Own(w, f, o.Army);
        if (a is null) return Fail("not one of your armies");
        if (!Commands(f, m, a)) return Fail("you do not command that army");
        UnitsOf(a);
        SettleUnits(a);
        var u = a.Units!.Find(x => x.Id == o.Unit);
        return u is not null || o.Unit is null ? fn(w, f, m, o, a, u) : Fail("no such unit");
    };

    static Func<World, Faction, Member, Order, OrderResult> NeedUnit(UnitCommand fn) =>
        WithUnit((w, f, m, o, a, u) => u is not null ? fn(w, f, m, o, a, u) : Fail("which unit?"));

    public static readonly Dictionary<string, Func<World, Faction, Member, Order, OrderResult>> UnitCommands = new()
    {
        ["unit_order"] = WithUnit((w, f, m, o, a, u) => // without a unit: the whole army
        {
            if (o.UnitOrder is null || !UnitOrders.Has(o.UnitOrder)) return Fail($"order: {string.Join(", ", UnitOrders.Keys)}");
            foreach (var x in u is not null ? [u] : a.Units!) x.Order = o.UnitOrder;
            return OrderResult.Success();
        }),
        ["name_unit"] = NeedUnit((w, f, m, o, a, u) =>
        {
            if (string.IsNullOrEmpty(o.Name)) return Fail("what name?");
            u!.Name = o.Name.Length > 30 ? o.Name[..30] : o.Name;
            return OrderResult.Success();
        }),
        ["lead_unit"] = NeedUnit((w, f, m, o, a, u) =>
        {
            var t = Hierarchy.MemberOf(f, o.Member);
            if (t is null || t.Jail is not null || t.Rank == "ruler" || t.Mission is not null || Empires.Minor(w, t)) return Fail("that person cannot lead a unit");
            if (Armies.ArmiesOf(w, f.Id).Any(x => x.General == t.Id || (x.Units?.Any(y => y.Leader.Member == t.Id) ?? false))) return Fail("they already lead troops");
            if (Duels.DuelOf(w, f, x => x.M == t) is not null) return Fail(Duels.Busy);
            u!.Leader = u.Leader with { Member = t.Id };
            Leave(w, f, t.Id);
            return OrderResult.Success();
        }),
        // Serve in a unit. Anybody may join one or leave it themselves; a commander also places others. Without a unit: the smallest one.
        ["serve_unit"] = (w, f, m, o) =>
        {
            var t = o.Member is null ? m : Hierarchy.MemberOf(f, o.Member);
            if (t is null) return Fail("unknown person");
            if (Duels.DuelOf(w, f, x => x.M == t) is not null) return Fail(Duels.Busy);
            if (o.On == false)
            {
                var p = PostOf(w, f, t);
                if (p?.As != "soldier") return Fail("they serve in no unit");
                if (t != m && !Commands(f, m, w.Armies.Get(p.Army))) return Fail("you do not command that army");
                Leave(w, f, t.Id);
                return OrderResult.Success();
            }
            var a = Own(w, f, o.Army);
            if (a is null) return Fail("not one of your armies");
            if (t != m && !Commands(f, m, a)) return Fail("you do not command that army");
            if (t.Jail is not null || t.Rank == "ruler" || t.House == "empress" || t.Mission is not null || Empires.Minor(w, t)) return Fail("that person cannot serve now");
            if (PostOf(w, f, t)?.As is "general" or "leader") return Fail("they already lead troops");
            UnitsOf(a);
            SettleUnits(a);
            Unit? u;
            if (o.Unit is null)
            {
                u = a.Units![0];
                foreach (var y in a.Units) u = y.N < u.N ? y : u;
            }
            else
            {
                u = a.Units!.Find(x => x.Id == o.Unit);
            }
            if (u is null) return Fail("no such unit");
            Leave(w, f, t.Id);
            TakeIn(u, [t.Id]);
            return OrderResult.Success(("unit", u.Id));
        },
        ["special_unit"] = NeedUnit((w, f, m, o, a, u) =>
        {
            if (u!.N >= 6) return Fail("special forces are sections of 2 to 5: split the unit first");
            if (o.On != false && a.Units!.Count(x => x.Special) >= 2) return Fail("two sections of special forces at most");
            u.Special = o.On != false;
            return OrderResult.Success();
        }),
        ["split_unit"] = NeedUnit((w, f, m, o, a, u) =>
        {
            double n = Math.Floor(o.Amount ?? u!.N / 2);
            if (a.Units!.Count >= MaxUnits) return Fail($"at most {N(MaxUnits)} units");
            if (!(n >= 2) || u!.N - n < 2) return Fail("both parts need at least 2 troops");
            var x = NewUnit(a, n, a.Units.Count, new Rng(a.Id * 104729.0 + (a.NextUnit ?? 0)));
            x.Order = u.Order;
            u.N -= n;
            a.Units.Add(x);
            return OrderResult.Success(("unit", x.Id));
        }),
        ["merge_units"] = NeedUnit((w, f, m, o, a, u) =>
        {
            var v = a.Units!.Find(x => x.Id == o.With);
            if (v is null || v == u) return Fail("with which unit?");
            if (Duels.DuelOf(w, f, x => x.M.Id == v.Leader.Member) is not null) return Fail(Duels.Busy);
            u!.N += v.N;
            TakeIn(u, v.Men);
            u.Special = u.Special && u.N < 6;
            a.Units.SpliceOut(v);
            return OrderResult.Success();
        }),
        ["detach_unit"] = NeedUnit((w, f, m, o, a, u) => // the unit marches on its own from here
        {
            if (a.Units!.Count < 2) return Fail("it is the whole army");
            if (u!.N < 3) return Fail("too few to march alone");
            if (Duels.DuelOf(w, f, x => x.M.Id == u.Leader.Member || (u.Men?.Contains(x.M.Id) ?? false)) is not null) return Fail(Duels.Busy);
            if (Armies.ArmiesOf(w, f.Id).Count(x => x.Detached == true) >= MaxDetached) return Fail($"at most {N(MaxDetached)} detachments");
            double n = u.N, share = n / a.Troops, elite = Or0(a.Elite ?? 0) * share, mounts = Math.Floor(Or0(a.Horses ?? 0) * share + 0.5);
            a.Units.SpliceOut(u);
            a.Troops -= n;
            if (Or0(a.Elite ?? 0) != 0) a.Elite -= elite;
            if (mounts != 0) a.Horses -= mounts; // its share of the horses goes with it
            var b = new Army
            {
                Id = w.NextArmyId++, Faction = f.Id, General = u.Leader.Member, Troops = n, Morale = a.Morale, Supply = Math.Min(a.Supply, 12), Site = a.Site, Path = [],
                Progress = 0, Mission = "idle", Target = null, Born = w.Tick, IdleSince = w.Tick, Fought = 0, Detached = true, Name = u.Name,
                Elite = Or0(elite) != 0 ? elite : null, Horses = mounts != 0 ? mounts : null,
            };
            w.Armies.Set(b.Id, b);
            if (u.Men is { Count: > 0 }) TakeIn(UnitsOf(b)[0], u.Men);
            return OrderResult.Success(("army", b.Id));
        }),
        ["join_armies"] = (w, f, m, o) =>
        {
            var a = Own(w, f, o.Army);
            var b = Own(w, f, o.With);
            if (a is null || b is null || a == b) return Fail("two of your armies");
            if (a.Site != b.Site || a.Path.Count > 0 || b.Path.Count > 0) return Fail("both must stand at the same place");
            if (!Commands(f, m, a)) return Fail("you do not command that army");
            if (Duels.DuelOf(w, f, x => x.Army == a || x.Army == b) is not null) return Fail(Duels.Busy);
            double t = a.Troops + b.Troops;
            a.Morale = (a.Morale * a.Troops + b.Morale * b.Troops) / t;
            a.Supply = (a.Supply * a.Troops + b.Supply * b.Troops) / t;
            a.Troops = t;
            if (Or0(b.Elite ?? 0) != 0) a.Elite = Or0(a.Elite ?? 0) + b.Elite!.Value;
            if (HorseRules.Truthy(b.Horses)) a.Horses = Or0(a.Horses ?? 0) + b.Horses!.Value;
            var men = new[] { a, b }.SelectMany(x => (x.Units ?? []).SelectMany(u => u.Men ?? [])).ToList();
            a.Units = null;
            a.General ??= b.General;
            if (men.Count > 0) TakeIn(UnitsOf(a)[0], men);
            w.Armies.Delete(b.Id);
            return OrderResult.Success(("troops", JsMath.Round(t)));
        },
        ["send_commander"] = (w, f, m, o) =>
        {
            var a = Own(w, f, o.Army);
            var t = Hierarchy.MemberOf(f, o.Member);
            if (a is null) return Fail("not one of your armies");
            if (m.Rank != "ruler" && m != t) return Fail("only the emperor sends the high commanders");
            if (t is null || t.Office is not ("field_commander" or "cavalry_general") || t.Jail is not null)
                return Fail("only the High Field Commander or the General of Cavalry go between armies");
            return DispatchCommander(w, f, t, a);
        },
    };

    static readonly string[] HighCommand = ["field_commander", "cavalry_general"];

    /// <summary>
    /// The emperor sends the high commanders where the fighting is.
    /// </summary>
    public static void AiCommanders(World w, Faction f)
    {
        foreach (var office in HighCommand)
        {
            var m = f.Members.Find(x => x.Office == office && x.Jail is null && x.Kind != "player");
            if (m is null || Armies.ArmiesOf(w, f.Id).Any(a => a.General == m.Id || a.Incoming?.Member == m.Id)) continue;
            var a = Armies.ArmiesOf(w, f.Id).Where(x => x.Incoming is null && x.Troops >= 60 && Hierarchy.MemberOf(f, x.General)?.Rank != "ruler").ToList()
                .SortJs((x, y) => y.Troops - x.Troops).FirstOrDefault();
            if (a is not null) DispatchCommander(w, f, m, a);
        }
        foreach (var a in Armies.ArmiesOf(w, f.Id))
        {
            var units = UnitsOf(a);
            bool siege = a.Mission == "siege";
            int n = units.Count;
            for (int i = 0; i < n; i++)
            {
                units[i].Order = a.Supply < 6 && i == n - 1 && n > 2 ? "forage"
                    : siege && a.Morale > 50 && i < n / 3.0 ? "assault"
                    : a.Morale < 45 && i >= n - Math.Ceiling(n / 4.0) && n > 2 ? "reserve"
                    : "line";
            }
        }
    }

    /// <summary>
    /// Emperors and warlords may lead a campaign themselves.
    /// </summary>
    public static bool InPerson(World w, Faction f) => f.Empire is not null || (f.Archetype == "warmonger" && SitesOf(w, f).Count >= 4);
}
