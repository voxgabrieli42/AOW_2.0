using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// The result of <see cref="Hierarchy.CommitCrime"/>: legal (no law against it), or whether they were caught and how they were punished.
/// </summary>
public sealed record CrimeResult(bool Legal, bool Caught, string? Punishment);

/// <summary>
/// Faction hierarchy and law (strategic-server/src/hierarchy.js): ranked members with jobs, a ruler who issues orders, a legal code with
/// crime, police, trials and punishment.
/// </summary>
public static class Hierarchy
{
    public static readonly Dictionary<string, int> RankLevel = new()
    {
        ["recruit"] = 0, ["member"] = 1, ["officer"] = 2, ["governor"] = 3, ["marshal"] = 3, ["steward"] = 3, ["ruler"] = 4,
    };

    public static readonly string[] Jobs = ["unassigned", "gatherer", "builder", "engineer", "researcher", "scientist", "soldier", "guard", "merchant", "police", "horse_trainer"];

    /// <summary>
    /// Offence: seriousness, 1 (minor) to 5 (grave).
    /// </summary>
    public static readonly Dictionary<string, int> Offences = new()
    {
        ["trespass"] = 1, ["theft"] = 2, ["smuggling"] = 2, ["assault"] = 3, ["desertion"] = 3, ["corruption"] = 4, ["sedition"] = 5,
    };

    /// <summary>
    /// In increasing severity.
    /// </summary>
    public static readonly string[] Punishments = ["none", "fine", "jail", "banish"];

    static readonly Dictionary<string, int> Severity = new() { ["none"] = 0, ["fine"] = 1, ["jail"] = 2, ["banish"] = 3 };

    static readonly Dictionary<string, Dictionary<string, string>> Titles = new()
    {
        ["warmonger"] = new() { ["gang"] = "Warchief", ["band"] = "Warlord", ["kingdom"] = "Warlord-King", ["realm"] = "High Warlord", ["empire"] = "Warlord-Emperor" },
        ["builder"] = new() { ["gang"] = "Foreman", ["band"] = "Steward-General", ["kingdom"] = "King", ["realm"] = "High King", ["empire"] = "Emperor" },
        ["opportunist"] = new() { ["gang"] = "Boss", ["band"] = "Broker", ["kingdom"] = "Lord Factor", ["realm"] = "Grand Factor", ["empire"] = "Autarch" },
    };

    /// <summary>
    /// The share of each job a ruler of each kind wants, in hierarchy.js's order (the order decides ties and the draws of pickJob).
    /// </summary>
    static readonly Dictionary<string, (string Job, double Weight)[]> JobWeights = new()
    {
        ["warmonger"] = [("soldier", 0.28), ("guard", 0.1), ("engineer", 0.12), ("builder", 0.07), ("gatherer", 0.12), ("police", 0.1), ("researcher", 0.05), ("scientist", 0.03), ("merchant", 0.13), ("horse_trainer", 0.06)],
        ["builder"] = [("soldier", 0.1), ("guard", 0.08), ("engineer", 0.14), ("builder", 0.2), ("gatherer", 0.14), ("police", 0.08), ("researcher", 0.1), ("scientist", 0.06), ("merchant", 0.1), ("horse_trainer", 0.04)],
        ["opportunist"] = [("soldier", 0.12), ("guard", 0.1), ("engineer", 0.06), ("builder", 0.08), ("gatherer", 0.12), ("police", 0.06), ("researcher", 0.06), ("scientist", 0.04), ("merchant", 0.36), ("horse_trainer", 0.04)],
    };

    static readonly Dictionary<string, (string Offence, string Punishment)[]> DefaultLaws = new()
    {
        ["warmonger"] = [("trespass", "fine"), ("theft", "jail"), ("smuggling", "jail"), ("assault", "fine"), ("desertion", "banish"), ("corruption", "jail"), ("sedition", "banish")],
        ["builder"] = [("trespass", "none"), ("theft", "fine"), ("smuggling", "fine"), ("assault", "jail"), ("desertion", "fine"), ("corruption", "jail"), ("sedition", "jail")],
        // smuggling and graft are tolerated
        ["opportunist"] = [("trespass", "none"), ("theft", "jail"), ("smuggling", "none"), ("assault", "fine"), ("desertion", "fine"), ("corruption", "none"), ("sedition", "banish")],
    };

    static JsMap<string, string> LawsOf(string archetype)
    {
        var laws = new JsMap<string, string>();
        foreach (var (o, p) in DefaultLaws[archetype]) laws.Set(o, p);
        return laws;
    }

    static JsMap<string, string> CopyLaws(JsMap<string, string> laws)
    {
        var copy = new JsMap<string, string>();
        foreach (var (o, p) in laws) copy.Set(o, p);
        return copy;
    }

    /// <summary>
    /// The faction's sites: <see cref="Sim.SitesOf"/> once the index exists, otherwise read off the map.
    /// </summary>
    static List<Site> Own(World w, Faction f) => w.BySite is not null ? SitesOf(w, f) : [.. w.Sites.Where(s => s.Owner == f.Id)];

    public static Member? RulerOf(Faction f) => f.Members.Find(m => m.Rank == "ruler");

    public static Member? MemberOf(Faction f, int? id) => id is int i ? f.Members.Find(m => m.Id == i) : null;

    public static Mods GetMods(Faction f) => f.Mods ?? Mods.None;

    public static string TitleOf(Faction f, int nSites) => f.Empire is not null ? "Emperor" : Titles[f.Archetype][RankOf(nSites)];

    static string PickJob(World w, string arch)
    {
        var wts = JobWeights[arch];
        double total = 0;
        foreach (var (_, v) in wts) total += v;
        double r = w.Rng.Next() * total;
        foreach (var (j, v) in wts)
        {
            if ((r -= v) <= 0) return j;
        }
        return "gatherer";
    }

    /// <summary>
    /// A new member (hierarchy.js <c>newMember</c>, exported as <c>addMember</c>): drawn name, home, skill, loyalty and temper, in that order.
    /// </summary>
    public static Member AddMember(World w, Faction f, string rank = "recruit", string? name = null, string job = "unassigned", int? site = null, double? loyalty = null, string kind = "npc")
    {
        var sites = Own(w, f);
        int id = w.NextMemberId++;
        string n = string.IsNullOrEmpty(name) ? Names.PersonName(w.Rng) : name;
        int at = site ?? (sites.Count > 0 ? w.Rng.Pick(sites).Id : f.Capital);
        double skill = w.Rng.Range(0.25, 0.9);
        double loy = loyalty ?? w.Rng.Range(55, 90);
        double temper = w.Rng.Next();
        var m = new Member { Id = id, Name = n, Kind = kind, Rank = rank, Job = job, Site = at, Skill = skill, Loyalty = loy, Temper = temper, Joined = w.Tick };
        f.Members.Add(m);
        return m;
    }

    public static void RefreshLeader(World w, Faction f)
    {
        var r = RulerOf(f);
        if (r is null) return;

        f.Leader = $"{TitleOf(f, Own(w, f).Count)} {r.Name}";
        if (w.Chronicle.TryGet(f.Id, out var c)) c.Leader = f.Leader;
    }

    public static void InitHierarchy(World w, Faction f, bool members = true)
    {
        f.Members = [];
        f.Laws = LawsOf(f.Archetype);
        f.Justice = 60;
        f.Research = 0;
        f.Tech = 0;
        f.Crime = new Crime();
        f.Mods = null;
        if (!members) return;

        var words = f.Leader.Split(' ');
        string rn = string.Join(" ", words.Skip(Math.Max(0, words.Length - 2)));
        var r = AddMember(w, f, rank: "ruler", name: rn, site: f.Capital, loyalty: 100);
        r.Skill = 0.7;
        for (int i = 0; i < 2 + Own(w, f).Count; i++)
        {
            string job = PickJob(w, f.Archetype);
            AddMember(w, f, rank: "member", job: job);
        }
        RefreshLeader(w, f);
    }

    public static void RecruitMembers(World w, Faction f, int n)
    {
        for (int i = 0; i < n && f.Members.Count < MemberCap(w, f); i++) AddMember(w, f, rank: "recruit");
    }

    /// <summary>
    /// The most members a faction keeps; an empire has a court as well.
    /// </summary>
    public static int MemberCap(World w, Faction f) => Math.Min(40, 3 + 2 * Own(w, f).Count + (f.Empire is not null ? 12 : 0));

    // ───────────── Job effects ─────────────

    static void ComputeMods(Faction f)
    {
        var c = new Dictionary<string, double>();
        foreach (var m in f.Members)
        {
            if (m.Jail is null) c[m.Job] = c.GetValueOrDefault(m.Job) + 0.5 + m.Skill / 2;
        }
        double G(string j) => c.GetValueOrDefault(j);
        f.Mods = new Mods
        {
            Income = 1 + Math.Min(0.3, 0.025 * G("gatherer")) + 0.02 * f.Tech,
            BuildDiscount = Math.Min(0.4, 0.02 * G("builder") + 0.03 * G("engineer")),
            Recruit = 1 + 0.03 * G("soldier"),
            Defense = 1 + 0.03 * f.Tech,
            Guards = G("guard"),
            Merchant = 1 + Math.Min(0.2, 0.04 * G("merchant")),
            Police = G("police"),
            Research = G("researcher") + 2 * G("scientist"),
        };
    }

    static double DetectP(Faction f) => Clamp(0.15 + 0.12 * GetMods(f).Police, 0.15, 0.85);

    // ───────────── Crime, trial and punishment ─────────────

    static string OffenceFor(World w, Member m)
    {
        var o = new List<(string, double)> { ("theft", 1), ("trespass", 0.6), ("assault", 0.3 + m.Temper) };
        if (m.Job == "merchant") o.Add(("smuggling", 1.4));
        if (m.Job is "soldier" or "guard") o.Add(("desertion", m.Loyalty < 50 ? 1.2 : 0.2));
        if (m.Loyalty < 35) o.Add(("sedition", 1));
        if (RankLevel[m.Rank] >= 3 || !string.IsNullOrEmpty(m.Office) || m.Colony is not null) o.Add(("corruption", m.Loyalty < 55 ? 1.5 : 0.3));
        double total = 0;
        foreach (var (_, v) in o) total += v;
        double r = w.Rng.Next() * total;
        foreach (var (k, v) in o)
        {
            if ((r -= v) <= 0) return k;
        }
        return "theft";
    }

    public static CrimeResult CommitCrime(World w, Faction f, Member m, string off, bool? detect = null)
    {
        f.Crime.Committed++;
        string law = f.Laws.TryGet(off, out var l) && !string.IsNullOrEmpty(l) ? l : "none";
        if (law == "none")
        {
            if (off == "smuggling" && m.Job == "merchant") f.Treasury += 3;
            return new CrimeResult(true, false, null);
        }
        bool caught = detect ?? w.Rng.Chance(DetectP(f));
        if (!caught)
        {
            f.Justice = Clamp(f.Justice - 0.4, 0, 100);
            f.Crime.Unpunished[off] = f.Crime.Unpunished[off] + 1;
            if (off == "theft") f.Treasury -= 6 + w.Rng.Int(10);
            if (off == "corruption")
            {
                f.Treasury -= 15 + w.Rng.Int(30);
                if (w.Rng.Chance(0.3)) Log(w, "rumour", $"Whispers say {m.Name}, {m.Rank} of {f.Name}, is skimming the treasury", new(Faction: f.Id));
            }
            return new CrimeResult(false, false, null);
        }
        f.Crime.Caught++;
        f.Crime.ByOffence[off] = f.Crime.ByOffence[off] + 1;
        m.Record++;
        return new CrimeResult(false, true, Trial(w, f, m, off));
    }

    static string Trial(World w, Faction f, Member m, string off)
    {
        int ser = Offences[off];
        string punish = f.Laws.TryGet(off, out var l) && !string.IsNullOrEmpty(l) ? l : "none";
        // Senior, loyal members get leniency: one step down.
        if (RankLevel[m.Rank] >= 3 && m.Loyalty > 60 && Severity[punish] > 1) punish = Punishments[Severity[punish] - 1];
        int expected = (int)Math.Ceiling(ser / 2.0), inj = Severity[punish] - expected;
        if (inj > 1)
        {
            f.Justice = Clamp(f.Justice - 1.2, 0, 100);
            foreach (var x in f.Members) x.Loyalty = Clamp(x.Loyalty - 0.5, 0, 100);
        }
        else if (inj < -1)
        {
            f.Justice = Clamp(f.Justice - 0.6, 0, 100);
        }
        else
        {
            f.Justice = Clamp(f.Justice + 0.8, 0, 100);
        }
        bool notable = RankLevel[m.Rank] >= 2 || punish == "banish" || w.Rng.Chance(0.2);
        if (punish == "fine")
        {
            int amt = 10 + 8 * ser;
            f.Treasury += amt;
            m.Loyalty = Clamp(m.Loyalty - 3, 0, 100);
            if (notable) Log(w, "trial", $"{f.Name} fined {m.Name} {N(amt)} gold for {off}", new(Faction: f.Id));
        }
        else if (punish == "jail")
        {
            int days = 10 + 8 * ser;
            m.Jail = new Jail { Until = w.Tick + days, Offence = off };
            m.Order = null;
            m.Loyalty = Clamp(m.Loyalty - 6, 0, 100);
            if (notable) Log(w, "trial", $"{f.Name} jailed {m.Rank} {m.Name} for {off} ({N(days)} days)", new(Faction: f.Id));
        }
        else if (punish == "banish")
        {
            ExpelMember(w, f, m, $"banished for {off}");
        }
        return punish;
    }

    /// <summary>
    /// Removes a member from the faction. Some defect to a neighbour and bring intelligence with them.
    /// </summary>
    public static bool ExpelMember(World w, Faction f, Member m, string why)
    {
        if (m.Rank == "ruler") return false;

        f.Members.SpliceOut(m);
        string fate = "wandered off";
        if (m.Kind == "npc" && w.Rng.Chance(0.4))
        {
            var nb = BorderFactions(w, f).Select(id => w.Factions.Get(id)).Where(g => g is not null && !AtWar(w, f.Id, g.Id)).Select(g => g!).ToList();
            if (nb.Count > 0)
            {
                var g = w.Rng.Pick(nb);
                if (g.Members.Count < MemberCap(w, g))
                {
                    var d = AddMember(w, g, rank: "recruit", name: m.Name, loyalty: 35);
                    d.Skill = m.Skill;
                    g.Spies[f.Id] = Math.Min(1, Or0(g.Spies[f.Id]) + 0.25);
                    fate = $"defected to {g.Name}";
                }
            }
        }
        Log(w, "expelled", $"{(m.Rank == "recruit" ? "" : m.Rank + " ")}{m.Name} was cast out of {f.Name} ({why}) and {fate}", new(Faction: f.Id));
        return true;
    }

    // ───────────── Succession ─────────────

    static double RankScore(Member m) => RankLevel[m.Rank] * 10 + m.Loyalty * 0.3 + m.Skill * 10;

    static Member PromoteBest(World w, Faction f)
    {
        var cands = f.Members.Where(m => m.Rank != "ruler" && m.Jail is null && !Empires.Minor(w, m)).ToList();
        var heir = f.Empire is not null ? Empires.HeirOf(f) : null;
        Member? best = heir;
        if (best is null && cands.Count > 0)
        {
            best = cands[0];
            for (int i = 1; i < cands.Count; i++) best = RankScore(cands[i]) > RankScore(best) ? cands[i] : best;
        }
        var m = best ?? AddMember(w, f, rank: "member");
        m.Rank = "ruler";
        m.Job = "unassigned";
        m.Loyalty = 100;
        m.Order = null;
        m.Jail = null;
        m.Rebel = false;
        return m;
    }

    public static void EnsureRuler(World w, Faction f)
    {
        if (RulerOf(f) is not null) return;

        PromoteBest(w, f);
        RefreshLeader(w, f);
    }

    /// <summary>
    /// The ruler is gone (hunted, killed in a sack): the strongest officer takes over.
    /// </summary>
    public static (Member? Old, Member Heir) SucceedRuler(World w, Faction f)
    {
        var old = RulerOf(f);
        if (old is not null) f.Members.SpliceOut(old);
        var heir = PromoteBest(w, f);
        Empires.OnSuccession(w, f, heir);
        RefreshLeader(w, f);
        Log(w, "succession", $"{f.Leader} succeeded {(old is not null ? old.Name : "the fallen ruler")} as head of {f.Name}", new(Faction: f.Id));
        return (old, heir);
    }

    // ───────────── Territory changes ─────────────

    public static void OnSiteCaptured(World w, Faction loser, Site site)
    {
        bool wasCapital = loser.Capital == site.Id;
        foreach (var m in loser.Members.ToList())
        {
            if (m.Site != site.Id) continue;
            if (m.Rank == "ruler")
            {
                if (wasCapital && w.Rng.Chance(0.25))
                {
                    Log(w, "court", $"{m.Name} fell when {SN(w, site.Id)} was sacked", new(Faction: loser.Id));
                    SucceedRuler(w, loser);
                }
                continue;
            }
            if (w.Rng.Chance(0.2))
            {
                loser.Members.SpliceOut(m);
                if (RankLevel[m.Rank] >= 3) Log(w, "court", $"{m.Rank} {m.Name} of {loser.Name} fell with {SN(w, site.Id)}", new(Faction: loser.Id));
            }
            else
            {
                m.Site = loser.Capital;
                m.Order = null;
            }
        }
    }

    /// <summary>
    /// A player whose member moved to another nation goes with them.
    /// </summary>
    static void RelinkAccounts(World w, Faction f)
    {
        if (w.Accounts.Size == 0) return;

        var ids = f.Members.Where(m => m.Kind == "player").Select(m => m.Id).ToHashSet();
        if (ids.Count == 0) return;

        foreach (var a in w.Accounts.Values)
        {
            if (a.Member is int am && ids.Contains(am)) a.Faction = f.Id;
            foreach (var c in a.Characters)
            {
                if (c.Member is int cm && ids.Contains(cm)) c.Faction = f.Id;
            }
        }
    }

    /// <summary>
    /// Splits a faction's members between its parts after a secession or collapse.
    /// </summary>
    public static void DistributeMembers(World w, Faction parent, IReadOnlyList<Part> parts, Member? rebel = null, Part? rebelPart = null, int? capital = null)
    {
        var all = parent.Members;
        parent.Members = [];
        foreach (var p in parts)
        {
            if (p.Faction != parent) p.Faction.Members = [];
        }
        var fallback = parts.FirstOrDefault(p => p.Sites.Contains(capital ?? parent.Capital)) ?? parts[0];
        foreach (var m in all) (parts.FirstOrDefault(p => p.Sites.Contains(m.Site)) ?? fallback).Faction.Members.Add(m);
        foreach (var p in parts)
        {
            var f = p.Faction;
            if (rebel is not null && ReferenceEquals(p, rebelPart))
            {
                var rr = RulerOf(f);
                if (rr is not null && rr != rebel) rr.Rank = "officer";
                rebel.Rank = "ruler";
                rebel.Rebel = false;
                rebel.Loyalty = 90;
            }
            foreach (var m in f.Members)
            {
                if (!p.Sites.Contains(m.Site)) m.Site = f.Capital;
                if (m.Rank == "governor" && m.Site == f.Capital) m.Rank = "officer";
            }
            if (!f.Members.Any(m => m.Rank == "ruler")) PromoteBest(w, f);
            if (f.Members.Count(m => m.Rank == "ruler") > 1)
            {
                bool first = true;
                foreach (var m in f.Members)
                {
                    if (m.Rank != "ruler") continue;
                    if (first) first = false;
                    else m.Rank = "officer";
                }
            }
            f.Laws = CopyLaws(f.Laws);
            if (f != parent)
            {
                foreach (var m in f.Members) Empires.ClearCourt(m);
            }
            RelinkAccounts(w, f);
            RefreshLeader(w, f);
        }
    }

    public static Member? PickRebelGovernor(World w, Faction f)
    {
        var gs = f.Members.Where(m => m.Rank == "governor" && m.Site != f.Capital && m.Site >= 0 && m.Site < w.Sites.Count
            && w.Sites[m.Site].Owner == f.Id && (m.Rebel || m.Loyalty < 30)).ToList();
        if (gs.Count == 0) return null;

        var best = gs[0];
        for (int i = 1; i < gs.Count; i++) best = gs[i].Loyalty < best.Loyalty ? gs[i] : best;
        return best;
    }

    public static bool HasRebelGovernor(Faction f) => f.Members.Any(m => m.Rank == "governor" && m.Rebel);

    // ───────────── Permissions and orders (used by the AI ruler and by human players) ─────────────

    static readonly string[] Troops = ["soldier", "guard", "police", "unassigned"];

    static string? Allowed(Faction f, Member actorM, string action, Member? target, string? job = null, string? rank = null, int? site = null)
    {
        int lv = RankLevel[actorM.Rank];
        int tl = target is not null ? RankLevel[target.Rank] : -1;
        if (target is not null && target.Rank == "ruler") return "the ruler cannot be targeted";
        if (action == "law") return actorM.Rank == "ruler" ? null : "only the ruler writes law";
        if (action == "expel") return actorM.Rank == "ruler" ? null : "only the ruler may expel";
        if (target is not null && tl >= lv && actorM.Rank != "ruler") return "cannot act on someone of equal or higher rank";
        if (action is "job" or "fire")
        {
            if (actorM.Rank is "ruler" or "steward") return null;
            if (actorM.Rank == "marshal")
                return Troops.Contains(target!.Job) && Troops.Contains(job ?? target.Job) ? null : "a marshal commands only soldiers, guards and police";
            if (actorM.Rank == "governor") return target!.Site == actorM.Site ? null : "a governor commands only their own province";
            return "not permitted";
        }
        if (action == "jail")
            return actorM.Rank is "ruler" or "marshal" || (actorM.Job == "police" && lv >= 2) ? null : "only the ruler, marshal or police officers may jail";
        if (action is "promote" or "demote")
        {
            if (actorM.Rank == "ruler") return null;
            if (actorM.Rank == "steward" && rank is not null && RankLevel.TryGetValue(rank, out int r) && r <= 2) return null;
            return "not permitted";
        }
        if (action == "build") return actorM.Rank is "ruler" or "steward" || (actorM.Rank == "governor" && site == actorM.Site) ? null : "not permitted";
        if (action == "reinforce") return actorM.Rank is "ruler" or "marshal" || actorM.Office == "field_commander" ? null : "only the ruler or a marshal moves troops";
        if (action == "recruit") return lv >= 3 ? null : "not permitted";
        return "unknown action";
    }

    /// <summary>
    /// Whether the rank rules alone refuse <paramref name="order"/> to <paramref name="actorM"/>, and why: the same refusals, in the same words, as
    /// <see cref="IssueOrder"/> gives before it looks at anything else, so a server may turn an order away at the door. It only reads the world and
    /// never refuses what <see cref="IssueOrder"/> would take: null for every order whose refusal does not depend on rank alone.
    /// </summary>
    public static string? RankRefusal(World w, Faction f, Member actorM, Order order)
    {
        var target = order.Member is not null ? MemberOf(f, order.Member) : null;
        string t = order.Type;
        if (OnMember.Contains(t) && target is null) return null; // "unknown member" is IssueOrder's to say
        switch (t)
        {
            case "assign_job": return order.Job is null || !Jobs.Contains(order.Job) ? null : Allowed(f, actorM, "job", target, job: order.Job);
            case "fire": return Allowed(f, actorM, "fire", target);
            case "expel": return Allowed(f, actorM, "expel", target);
            case "jail": return Allowed(f, actorM, "jail", target);
            case "release": return target!.Jail is null || target.Jail.By is not null ? null : Allowed(f, actorM, "jail", target);
            case "promote":
            case "demote": return order.Rank is null || !RankLevel.ContainsKey(order.Rank) || order.Rank == "ruler" ? null : Allowed(f, actorM, t, target, rank: order.Rank);
            case "set_law": return Allowed(f, actorM, "law", null);
            case "recruit": return Allowed(f, actorM, "recruit", null);
            case "build": return order.Building is null || !Build.ContainsKey(order.Building) || Own(w, f).Find(s => s.Id == order.Site) is null ? null : Allowed(f, actorM, "build", null, site: order.Site);
            case "reinforce": return Own(w, f).Find(s => s.Id == order.From) is null || Own(w, f).Find(s => s.Id == order.To) is null || order.From == order.To ? null : Allowed(f, actorM, "reinforce", null);
            case "raise_army":
            case "march_army":
            case "retreat_army":
            case "disband_army":
            case "station_troops":
            case "muster_troops":
            case "remount":
            {
                var army = order.Army is int id ? w.Armies.Get(id) : null;
                bool mine = army?.Faction == f.Id;
                return Allowed(f, actorM, "reinforce", null) is { } err && !(mine && Units.Commands(f, actorM, army)) ? err : null;
            }
            default: return null;
        }
    }

    static readonly string[] OnMember = ["assign_job", "fire", "expel", "jail", "release", "promote", "demote"];

    public static OrderResult IssueOrder(World w, int factionId, Order order)
    {
        var f = w.Factions.Get(factionId);
        if (f is null) return OrderResult.Fail("unknown faction");
        var actorM = order.Actor is null ? RulerOf(f) : MemberOf(f, order.Actor);
        if (actorM is null) return OrderResult.Fail("unknown actor");
        var target = order.Member is not null ? MemberOf(f, order.Member) : null;
        string t = order.Type;
        string? err;
        if (OnMember.Contains(t) && target is null) return OrderResult.Fail("unknown member");
        switch (t)
        {
            case "assign_job":
            {
                if (order.Job is null || !Jobs.Contains(order.Job)) return OrderResult.Fail("unknown job");
                if ((err = Allowed(f, actorM, "job", target, job: order.Job)) is not null) return OrderResult.Fail(err);
                target!.Job = order.Job;
                target.Order = null;
                return OrderResult.Success();
            }
            case "fire":
            {
                if ((err = Allowed(f, actorM, "fire", target)) is not null) return OrderResult.Fail(err);
                target!.Job = "unassigned";
                target.Order = null;
                target.Loyalty = Clamp(target.Loyalty - 8, 0, 100);
                if (RankLevel[target.Rank] >= 2) Log(w, "fired", $"{f.Leader} dismissed {target.Rank} {target.Name} from their post", new(Faction: f.Id));
                return OrderResult.Success();
            }
            case "expel":
            {
                if ((err = Allowed(f, actorM, "expel", target)) is not null) return OrderResult.Fail(err);
                if (Duels.DuelOf(w, f, x => x.M == target) is not null) return OrderResult.Fail(Duels.Busy);
                return ExpelMember(w, f, target!, "expelled by order") ? OrderResult.Success() : OrderResult.Fail("cannot expel");
            }
            case "jail":
            {
                if ((err = Allowed(f, actorM, "jail", target)) is not null) return OrderResult.Fail(err);
                if (Duels.DuelOf(w, f, x => x.M == target) is not null) return OrderResult.Fail(Duels.Busy);
                int days = (int)Clamp(Math.Floor(order.Days ?? 20), 1, 200);
                target!.Jail = new Jail { Until = w.Tick + days, Offence = string.IsNullOrEmpty(order.Offence) ? "detained" : order.Offence };
                target.Order = null;
                target.Loyalty = Clamp(target.Loyalty - 6, 0, 100);
                Log(w, "trial", $"{f.Name} jailed {target.Rank} {target.Name} ({N(days)} days)", new(Faction: f.Id));
                return OrderResult.Success();
            }
            case "release":
            {
                if (target!.Jail is null) return OrderResult.Fail("not jailed");
                if (target.Jail.By is not null) return OrderResult.Fail("another nation holds that person: pay the ransom");
                if ((err = Allowed(f, actorM, "jail", target)) is not null) return OrderResult.Fail(err);
                target.Jail = null;
                return OrderResult.Success();
            }
            case "promote":
            case "demote":
            {
                string? rank = order.Rank;
                if (rank is null || !RankLevel.ContainsKey(rank) || rank == "ruler") return OrderResult.Fail("invalid rank");
                if ((err = Allowed(f, actorM, t, target, rank: rank)) is not null) return OrderResult.Fail(err);
                if (t == "promote" && RankLevel[rank] <= RankLevel[target!.Rank]) return OrderResult.Fail("that is not a promotion");
                if (t == "demote" && RankLevel[rank] >= RankLevel[target!.Rank]) return OrderResult.Fail("that is not a demotion");
                if (rank is "marshal" or "steward" && f.Members.Any(m => m.Rank == rank)) return OrderResult.Fail($"there is already a {rank}");
                if (rank == "governor")
                {
                    var s = Own(w, f).Find(x => x.Id == order.Site && x.Id != f.Capital);
                    if (s is null) return OrderResult.Fail("a governor needs one of your provinces");
                    target!.Site = s.Id;
                }
                string was = target!.Rank;
                target.Rank = rank;
                target.Loyalty = t == "promote" ? Clamp(target.Loyalty + 6, 0, 100) : Clamp(target.Loyalty - 10, 0, 100);
                Log(w, t == "promote" ? "promotion" : "demotion",
                    $"{f.Leader} {(t == "promote" ? "raised" : "demoted")} {target.Name} from {was} to {rank}{(rank == "governor" ? $" of {SN(w, target.Site)}" : "")}", new(Faction: f.Id));
                return OrderResult.Success();
            }
            case "set_law":
            {
                if ((err = Allowed(f, actorM, "law", null)) is not null) return OrderResult.Fail(err);
                if (order.Offence is null || !Offences.ContainsKey(order.Offence) || order.Punishment is null || !Punishments.Contains(order.Punishment))
                    return OrderResult.Fail("unknown offence or punishment");
                bool had = f.Laws.TryGet(order.Offence, out var from);
                if (had && from == order.Punishment) return OrderResult.Fail("already the law");
                f.Laws[order.Offence] = order.Punishment;
                Log(w, "law_decree", $"{f.Leader} decreed that {order.Offence} in {f.Name} is now punished by {(order.Punishment == "none" ? "nothing (legalised)" : order.Punishment)} (was {(had ? from : "undefined")})",
                    new(Faction: f.Id));
                return OrderResult.Success();
            }
            case "recruit":
            {
                if ((err = Allowed(f, actorM, "recruit", null)) is not null) return OrderResult.Fail(err);
                string kind = order.Kind == "player" && order.Actor is null ? "player" : "npc"; // only the server brings a player in, never somebody's order
                // A nation fills with its own people within days: a player needs a place among the players only.
                int held = kind == "player" ? f.Members.Count(x => x.Kind == "player") : f.Members.Count;
                if (held >= MemberCap(w, f)) return OrderResult.Fail("the faction is at its member limit");
                string? name = string.IsNullOrEmpty(order.Name) ? null : order.Name.Length > 30 ? order.Name[..30] : order.Name;
                var m = AddMember(w, f, rank: "member", name: name, kind: kind, loyalty: 70, job: "unassigned");
                Log(w, "court", $"{m.Name} ({(kind == "player" ? "a player" : "a recruit")}) joined {f.Name}", new(Faction: f.Id));
                return OrderResult.Success(("member", m.Id));
            }
            case "build":
            {
                if (order.Building is null || !Build.ContainsKey(order.Building)) return OrderResult.Fail("unknown building");
                var site = Own(w, f).Find(s => s.Id == order.Site);
                if (site is null) return OrderResult.Fail("not one of your places");
                if ((err = Allowed(f, actorM, "build", null, site: order.Site)) is not null || (err = Unbuildable(site, order.Building)) is not null) return OrderResult.Fail(err);
                var ex = target ?? f.Members.Where(m => m.Job is "builder" or "engineer" && m.Jail is null && m.Order is null).ToList().SortJs((a, b) => b.Skill - a.Skill).FirstOrDefault();
                if (ex is null) return OrderResult.Fail("no free builder or engineer");
                if (ex.Order is not null) return OrderResult.Fail("that member is busy");
                return Assign(w, f, ex, new MemberOrder { Type = "build", Site = site.Id, Building = order.Building, Remaining = (int)Math.Max(2, Math.Ceiling(6 / (0.4 + ex.Skill))) });
            }
            case "reinforce":
            {
                var a = Own(w, f).Find(s => s.Id == order.From);
                var b = Own(w, f).Find(s => s.Id == order.To);
                if (a is null || b is null || a == b) return OrderResult.Fail("both places must be yours");
                if ((err = Allowed(f, actorM, "reinforce", null)) is not null) return OrderResult.Fail(err);
                var ex = target ?? f.Members.Where(m => m.Job is "soldier" or "guard" || m.Rank == "marshal").Where(m => m.Jail is null && m.Order is null).ToList()
                    .SortJs((x, y) => y.Skill - x.Skill).FirstOrDefault();
                if (ex is null) return OrderResult.Fail("no free soldier to lead the march");
                return Assign(w, f, ex, new MemberOrder
                {
                    Type = "reinforce", From = a.Id, To = b.Id, Amount = Math.Max(1, Math.Floor(order.Amount ?? a.Garrison * 0.4)), Remaining = Math.Max(1, Hops(w, a.Id, b.Id)),
                });
            }
            case "raise_army":
            case "march_army":
            case "retreat_army":
            case "disband_army":
            case "station_troops":
            case "muster_troops":
            case "remount":
            {
                var army = order.Army is int id ? w.Armies.Get(id) : null;
                bool mine = army?.Faction == f.Id;
                // the ruler, a marshal, the high commanders, or the general for their own army
                if ((err = Allowed(f, actorM, "reinforce", null)) is not null && !(mine && Units.Commands(f, actorM, army))) return OrderResult.Fail(err);
                if (t == "raise_army")
                {
                    return Armies.RaiseArmy(w, f.Id, order.From, order.Amount, order.General, escort: order.On == true, kit: order.Kit, levy: order.Levy == true, horses: order.Horses);
                }
                if (!mine) return OrderResult.Fail("not one of your armies");
                if (t == "station_troops") return Cities.Station(w, army!, order.Amount);
                if (t == "muster_troops") return Cities.Muster(w, army!, order.Amount);
                if (t == "remount") return HorseRules.RemountArmy(w, army!.Id, order.Amount);
                var duel = Duels.DuelOf(w, f, x => x.Army == army);
                var done = t == "march_army" ? Armies.MarchArmy(w, army!.Id, order.To, cross: order.Force == true) : t == "retreat_army" ? Armies.RetreatArmy(w, army!.Id) : Armies.DisbandArmy(w, army!.Id);
                if (done.Ok) Duels.Forsake(w, duel);
                return done;
            }
            default:
            {
                if (Units.UnitCommands.TryGetValue(t, out var uc)) return actorM.Jail is not null ? OrderResult.Fail("you are locked up") : uc(w, f, actorM, order);
                if (Battles.BattleCommands.TryGetValue(t, out var bc)) return actorM.Jail is not null ? OrderResult.Fail("you are locked up") : bc(w, f, actorM, order);
                if (t == "set_panic_law") return Battles.SetPanicLaw(f, actorM, order.Punishment);
                if (Cities.Commands.TryGetValue(t, out var cc)) return actorM.Jail is not null ? OrderResult.Fail("you are locked up") : cc(w, f, actorM, order);
                var d = Empires.Imperial.GetValueOrDefault(t) ?? Intrigue.Secrets.GetValueOrDefault(t) ?? Colonies.Colonial.GetValueOrDefault(t) ?? Spies.Orders.GetValueOrDefault(t);
                if (d is null) return OrderResult.Fail("unknown order");
                if (f.Empire is null && !d.Any) return OrderResult.Fail("your nation is not an empire");
                if (actorM.Jail is not null) return OrderResult.Fail("you are locked up");
                if (!d.All && !Empires.IsSovereign(w, f, actorM) && !(f.Empire is not null && d.Who is not null && actorM.Office is not null && d.Who.Contains(actorM.Office)))
                    return OrderResult.Fail("your office does not decide that");
                return d.Run(w, f, actorM, order);
            }
        }
    }

    /// <summary>
    /// Members carry out orders on their own: the more loyal, the likelier they obey at all.
    /// </summary>
    static OrderResult Assign(World w, Faction f, Member m, MemberOrder o)
    {
        if (!m.Rebel && w.Rng.Chance((100 - m.Loyalty) / 250))
        {
            m.Loyalty = Clamp(m.Loyalty - 2, 0, 100);
            Log(w, "refusal", $"{m.Rank} {m.Name} of {f.Name} ignored the order to {(o.Type == "build" ? "build a " + o.Building : "march troops")}", new(Faction: f.Id));
            return OrderResult.Success(("refused", true), ("member", m.Id));
        }
        m.Order = new MemberOrder
        {
            Type = o.Type, Site = o.Site, Building = o.Building, From = o.From, To = o.To, Amount = o.Amount, Remaining = o.Remaining, Issued = w.Tick,
        };
        return OrderResult.Success(("member", m.Id), ("days", o.Remaining));
    }

    static int Hops(World w, int a, int b)
    {
        var seen = new Dictionary<int, int> { [a] = 0 };
        var q = new Queue<int>();
        q.Enqueue(a);
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            if (c == b) return seen[c];
            foreach (int n in w.Sites[c].Neighbors)
            {
                if (seen.ContainsKey(n)) continue;
                seen[n] = seen[c] + 1;
                q.Enqueue(n);
            }
        }
        return 5;
    }

    static void RunOrder(World w, Faction f, Member m)
    {
        var o = m.Order;
        if (o is null) return;
        if (--o.Remaining > 0) return;

        m.Order = null;
        int at = o.Site ?? o.To ?? -1;
        if (at < 0 || at >= w.Sites.Count) return;
        var s = w.Sites[at];
        if (s.Owner != f.Id) return; // the place was lost while they travelled
        if (o.Type == "build")
        {
            if (Unbuildable(s, o.Building!) is not null) return; // its wall fell, or somebody built the last one first
            double cost = JsMath.Round(Build[o.Building!] * (1 - GetMods(f).BuildDiscount));
            if (f.Treasury < cost)
            {
                Log(w, "court", $"{m.Name} could not afford the {o.Building} at {SN(w, s.Id)} for {f.Name}", new(Faction: f.Id));
                return;
            }
            f.Treasury -= cost;
            s.Buildings[o.Building!] = s.Buildings[o.Building!] + 1;
            m.Skill = Math.Min(1, m.Skill + 0.01);
            if (o.Building == "fort" || w.Rng.Chance(0.3)) Log(w, "court", $"{m.Name} finished a {o.Building} at {SN(w, s.Id)} for {f.Name}", new(Faction: f.Id, Site: s.Id));
        }
        else if (o.Type == "reinforce")
        {
            if (o.From is not int fromId || fromId < 0 || fromId >= w.Sites.Count) return;
            var from = w.Sites[fromId];
            if (from.Owner != f.Id) return;
            double n = Math.Min(o.Amount ?? 0, from.Garrison * 0.8);
            from.Garrison -= n;
            s.Garrison += n;
            if (n >= 5) Log(w, "court", $"{m.Name} marched {N(JsMath.Round(n))} troops from {SN(w, from.Id)} to {SN(w, s.Id)} for {f.Name}", new(Faction: f.Id, Site: s.Id));
        }
    }

    // ───────────── Per-tick behaviour ─────────────

    public static void StepHierarchy(World w)
    {
        foreach (var f in w.Factions.Values)
        {
            var sites = Own(w, f);
            ComputeMods(f);
            Empires.ApplyGovernment(w, f);
            int cap = MemberCap(w, f);
            bool auto = f.Ai || f.Bot;
            double loyaltyTarget = 0.5 * f.Cohesion + 0.5 * f.Justice;
            var ownedIds = sites.Select(s => s.Id).ToHashSet();
            f.Treasury -= 0.15 * f.Members.Count + 0.1 * f.Members.Count(m => m.Jail is not null);
            foreach (var m in f.Members.ToList())
            {
                if (!ownedIds.Contains(m.Site)) m.Site = f.Capital;
                if (m.Jail is not null && w.Tick >= m.Jail.Until)
                {
                    m.Jail = null;
                    if (RankLevel[m.Rank] >= 2) Log(w, "court", $"{m.Rank} {m.Name} was released from jail in {f.Name}", new(Faction: f.Id));
                }
                int bonus = 5 * RankLevel[m.Rank];
                m.Loyalty = Clamp(m.Loyalty + (Math.Min(100, loyaltyTarget + bonus) - m.Loyalty) * 0.015 - (f.Treasury < 0 ? 0.4 : 0) - (m.Jail is not null ? 0.1 : 0), 0, 100);
                if (m.Rank == "governor") m.Rebel = m.Loyalty < 25 && f.Cohesion < 40;
                if (m.Job != "unassigned" && m.Jail is null) m.Skill = Math.Min(1, m.Skill + 0.0004);
                if (m.Order is not null && m.Jail is null) RunOrder(w, f, m);
                if (m.Kind == "npc" && m.Jail is null && m.Rank != "ruler" && !Empires.Minor(w, m))
                {
                    double p = 0.0035 * (m.Job == "unassigned" ? 1.6 : 1) * (0.5 + m.Temper) * (1.3 - m.Loyalty / 100) * (1 + Math.Max(0, 55 - f.Justice) * 0.01);
                    if (w.Rng.Chance(p))
                    {
                        string off = OffenceFor(w, m);
                        CommitCrime(w, f, m, off);
                    }
                }
            }
            // Recruitment
            if (f.Members.Count < cap && w.Rng.Chance(0.03 + 0.05 * (f.Cohesion / 100))) AddMember(w, f, rank: "recruit");
            // Research
            double rp = GetMods(f).Research;
            if (rp > 0)
            {
                f.Research += rp * 0.5;
                if (f.Tech < 10 && f.Research >= 150 * (1 + f.Tech))
                {
                    f.Tech++;
                    Log(w, "growth", $"Scholars of {f.Name} made a breakthrough (tech level {N(f.Tech)})", new(Faction: f.Id));
                }
            }
            if (auto && (w.Tick + f.Id) % 10 == 0) Rule(w, f, sites);
            if ((w.Tick + f.Id) % 5 == 0) RefreshLeader(w, f);
        }
    }

    static bool Serves(Member m) => !string.IsNullOrEmpty(m.House) || !string.IsNullOrEmpty(m.Office) || m.Colony is not null || m.Warden is not null || m.Mission is not null;

    /// <summary>
    /// The AI ruler: staff the realm, assign work, give orders, and keep the law in step with how the realm is doing.
    /// </summary>
    static void Rule(World w, Faction f, List<Site> sites)
    {
        int nSites = sites.Count;
        var free = f.Members.Where(m => m.Rank != "ruler" && m.Jail is null && !Serves(m)).ToList();
        Member? BestFor(Func<Member, bool> pred) => free.Where(pred).ToList().SortJs((a, b) => RankScore(b) - RankScore(a)).FirstOrDefault();
        // 1. Appoint officers: governors for big provinces, a marshal and a steward in larger states.
        foreach (var m in f.Members.Where(m => m.Rank == "governor").ToList())
        {
            if (m.Site < 0 || m.Site >= w.Sites.Count || w.Sites[m.Site].Owner != f.Id || m.Site == f.Capital) m.Rank = "officer";
        }
        foreach (var s in sites.Where(x => x.Id != f.Capital && x.Pop >= 50).Take(6).ToList())
        {
            if (f.Members.Any(m => m.Rank == "governor" && m.Site == s.Id)) continue;
            var c = BestFor(m => RankLevel[m.Rank] <= 2 && m.Loyalty > 45);
            if (c is not null)
            {
                c.Rank = "governor";
                c.Site = s.Id;
                c.Job = "unassigned";
                Log(w, "promotion", $"{f.Leader} appointed {c.Name} governor of {SN(w, s.Id)}", new(Faction: f.Id, Site: s.Id));
            }
        }
        if (nSites >= 3 && !f.Members.Any(m => m.Rank == "marshal"))
        {
            var c = BestFor(m => RankLevel[m.Rank] <= 2 && m.Job is "soldier" or "guard" or "unassigned");
            if (c is not null)
            {
                c.Rank = "marshal";
                c.Job = "unassigned";
                Log(w, "promotion", $"{f.Leader} named {c.Name} marshal of {f.Name}", new(Faction: f.Id));
            }
        }
        if (nSites >= 5 && !f.Members.Any(m => m.Rank == "steward"))
        {
            var c = BestFor(m => RankLevel[m.Rank] <= 2 && m.Rank != "governor");
            if (c is not null)
            {
                c.Rank = "steward";
                c.Job = "unassigned";
                Log(w, "promotion", $"{f.Leader} named {c.Name} steward of {f.Name}", new(Faction: f.Id));
            }
        }
        foreach (var m in free)
        {
            if (m.Rank == "recruit" && w.Tick - m.Joined > 60 && m.Loyalty > 50) m.Rank = "member";
        }
        foreach (var m in free)
        {
            if (m.Rank == "member" && w.Tick - m.Joined > 200 && m.Skill > 0.6 && m.Loyalty > 60 && w.Rng.Chance(0.2)) m.Rank = "officer";
        }
        // 2. Put idle people to work, in proportion to what this kind of ruler values.
        var workers = f.Members.Where(m => RankLevel[m.Rank] <= 2 && m.Jail is null && !Serves(m)).ToList();
        var have = new Dictionary<string, int>();
        foreach (var m in workers) have[m.Job] = have.GetValueOrDefault(m.Job) + 1;
        var wts = JobWeights[f.Archetype].ToArray();
        bool atWarNow = w.Wars.Values.Any(x => x.A == f.Id || x.B == f.Id);
        for (int i = 0; i < wts.Length; i++)
        {
            if (atWarNow && wts[i].Job == "soldier") wts[i].Weight *= 1.6;
            if (atWarNow && wts[i].Job == "engineer") wts[i].Weight *= 1.3;
            if (atWarNow && wts[i].Job == "horse_trainer") wts[i].Weight *= 1.5;
            if (f.Justice < 45 && wts[i].Job == "police") wts[i].Weight *= 2;
        }
        var pasture = HorseRules.BestPasture(w, f);
        if (pasture is null) // no land of theirs feeds a herd: nobody to train
        {
            for (int i = 0; i < wts.Length; i++) if (wts[i].Job == "horse_trainer") wts[i].Weight = 0;
        }
        // A court with pasture keeps one horse trainer at least: somebody idle, else one of the trade it has most too many of.
        if (pasture is not null && have.GetValueOrDefault("horse_trainer") == 0 && workers.Count >= 6)
        {
            var pick = workers.Find(x => x.Job == "unassigned");
            if (pick is null)
            {
                string? trade = null;
                double surplus = double.NegativeInfinity;
                foreach (var (j, v) in wts)
                {
                    if (j == "horse_trainer") continue;

                    double sp = have.GetValueOrDefault(j) - v * workers.Count;
                    if (sp > surplus) (surplus, trade) = (sp, j);
                }
                pick = workers.Where(x => x.Job == trade).OrderBy(x => x.Skill).ThenBy(x => x.Id).FirstOrDefault();
            }
            if (pick is not null)
            {
                have[pick.Job] = have.GetValueOrDefault(pick.Job) - 1;
                pick.Job = "horse_trainer";
                have["horse_trainer"] = 1;
            }
        }
        foreach (var m in workers.Where(x => x.Job == "unassigned").ToList())
        {
            string? best = null;
            double gap = double.NegativeInfinity;
            foreach (var (j, v) in wts)
            {
                double g = v * workers.Count - have.GetValueOrDefault(j);
                if (g > gap)
                {
                    gap = g;
                    best = j;
                }
            }
            m.Job = best!;
            have[best!] = have.GetValueOrDefault(best!) + 1;
        }
        // Horse trainers go where the herds are: the nation's best pasture, or one at least half as good.
        if (pasture is not null)
        {
            foreach (var m in workers)
            {
                if (m.Job != "horse_trainer") continue;

                var at = m.Site >= 0 && m.Site < w.Sites.Count ? w.Sites[m.Site] : null;
                if (at?.Owner != f.Id || HorseRules.HerdCap(at) < HorseRules.HerdCap(pasture) * 0.5) m.Site = HorseRules.BestPasture(w, f, m)!.Id;
            }
        }
        // 3. Dismiss the incorrigible, expel the seditious.
        foreach (var m in workers.ToList())
        {
            if (m.Record >= 3 && m.Skill < 0.35 && m.Job != "unassigned")
            {
                m.Job = "unassigned";
                m.Loyalty = Clamp(m.Loyalty - 8, 0, 100);
                Log(w, "fired", $"{f.Leader} dismissed {m.Name} after repeated offences", new(Faction: f.Id));
            }
            else if (m.Record >= 4 && m.Loyalty < 25)
            {
                ExpelMember(w, f, m, "a record of crime and disloyalty");
            }
        }
        // 4. Orders: forts on threatened borders, reinforcements from the interior, civic works. A place lately taken keeps enough troops to hold it.
        foreach (var s in sites)
        {
            if (!Cities.IsOccupied(w, s) || !(s.Garrison < Cities.HoldOf(s))) continue;
            var a = Armies.ArmiesOf(w, f.Id).Find(x => x.Site == s.Id && x.Troops > 20);
            if (a is not null) Cities.Station(w, a, Cities.HoldOf(s) - s.Garrison + 2);
        }
        var threatened = sites.Where(s => s.Neighbors.Any(n => w.Sites[n].Owner is int o && o != f.Id && AtWar(w, f.Id, o))).ToList();
        double fortChance = f.Archetype == "warmonger" ? 0.5 : 0.2;
        if (f.Treasury > 150 && threatened.Count > 0 && w.Rng.Chance(fortChance))
        {
            var t = threatened.Where(s => s.Buildings["fort"] == 0).ToList().SortJs((a, b) => b.Pop - a.Pop).FirstOrDefault();
            if (t is not null) IssueOrder(w, f.Id, new Order { Type = "build", Site = t.Id, Building = "fort" });
        }
        if (threatened.Count > 0 && sites.Count > threatened.Count && w.Rng.Chance(0.4))
        {
            var weak = threatened[0];
            foreach (var s in threatened) weak = s.Garrison < weak.Garrison ? s : weak;
            var others = sites.Where(s => !threatened.Contains(s)).ToList();
            var rich = others[0];
            foreach (var s in others) rich = s.Garrison > rich.Garrison ? s : rich;
            if (rich.Garrison > weak.Garrison * 1.5 + 4) IssueOrder(w, f.Id, new Order { Type = "reinforce", From = rich.Id, To = weak.Id, Amount = Math.Floor(rich.Garrison * 0.4) });
        }
        if (f.Archetype != "warmonger" && f.Treasury > 220 && w.Rng.Chance(0.2))
        {
            var cp = w.Sites[f.Capital];
            IssueOrder(w, f.Id, new Order { Type = "build", Site = f.Capital, Building = cp.Buildings["market"] <= cp.Buildings["temple"] ? "market" : "temple" });
        }
        // 5. Law: tighten what goes unpunished when order breaks down; relax harsh minor laws when all is calm.
        if ((w.Tick + f.Id) % 50 == 0)
        {
            var worst = f.Crime.Unpunished.ToList().SortJs((a, b) => b.Value - a.Value).Select(x => (KeyValuePair<string, double>?)x).FirstOrDefault();
            if (worst is { } wo && wo.Value >= 5 && w.Rng.Chance(0.4))
            {
                int cur = Severity[f.Laws.TryGet(wo.Key, out var law) && !string.IsNullOrEmpty(law) ? law : "none"];
                if (cur < 2) IssueOrder(w, f.Id, new Order { Type = "set_law", Offence = wo.Key, Punishment = Punishments[cur + 1] });
            }
            else if (f.Justice > 60 && w.Rng.Chance(0.15))
            {
                var harsh = f.Laws.Where(x => Offences.TryGetValue(x.Key, out int sev) && sev <= 2 && Severity[x.Value] >= 2).ToList();
                if (harsh.Count > 0)
                {
                    var (o, p) = harsh[0];
                    IssueOrder(w, f.Id, new Order { Type = "set_law", Offence = o, Punishment = Punishments[Severity[p] - 1] });
                }
            }
            f.Crime.Unpunished = new JsMap<string, double>();
        }
    }
}
