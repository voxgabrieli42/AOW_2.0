using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// The nature of a computer-led faction (sim.js ARCHETYPES).
/// </summary>
public sealed record Archetype(double Aggr, double Mil, double Income, int MaxWars, double Betray);

/// <summary>
/// How <see cref="Sim.CreateFaction"/> makes a faction; the defaults are sim.js <c>createFaction</c>'s.
/// </summary>
public sealed record FactionSpec
{
    public required int SiteId { get; init; }

    public string Kind { get; init; } = "npc";

    public string? Archetype { get; init; }

    public string? Name { get; init; }

    public int? Parent { get; init; }

    public double Pop { get; init; } = 25;

    public double Troops { get; init; } = 6;

    public double Treasury { get; init; } = 120;

    public double Cohesion { get; init; } = 70;

    public string Origin { get; init; } = "start";

    public string? ParentName { get; init; }

    public string? Direction { get; init; }

    public string? Leader { get; init; }

    public bool Bot { get; init; }

    public bool InitMembers { get; init; } = true;
}

/// <summary>
/// The options of sim.js <c>createWorld</c>: world.js's map, the starting factions and the scripted players.
/// </summary>
public sealed record WorldOptions(double Seed = 1, int Sites = 120, double Size = 1000, int StartFactions = 6, int Bots = 0);

/// <summary>
/// One part of a faction that splits: the faction and the sites it keeps.
/// </summary>
public sealed record Part(Faction Faction, HashSet<int> Sites);

/// <summary>
/// The strategic simulation (strategic-server/src/sim.js): factions rise around towns, trade, build, recruit, wage war, split and die, one
/// day per <see cref="Step"/>. Every random draw happens in the server's order, so a world from the same seed stays identical to Node's.
/// </summary>
public static class Sim
{
    public static readonly string[] ArchetypeNames = ["warmonger", "builder", "opportunist"];

    public static readonly Dictionary<string, Archetype> Archetypes = new()
    {
        ["warmonger"] = new(1.4, 1.5, 0.9, 3, 0.002),
        ["builder"] = new(0.4, 0.8, 1.25, 1, 0.0),
        ["opportunist"] = new(0.9, 1.0, 1.0, 2, 0.01),
    };

    /// <summary>
    /// What each building costs. Forts are built only on a ruler's orders.
    /// </summary>
    public static readonly Dictionary<string, double> Build = new()
    {
        ["farm"] = 30, ["housing"] = 40, ["mine"] = 50, ["market"] = 60, ["wall"] = 45, ["barracks"] = 55, ["temple"] = 50, ["fort"] = 80,
        ["tower"] = 50, ["turret"] = 70, ["gate"] = 60, // archers' towers on the walls, harpoon turrets, a gatehouse
    };

    /// <summary>
    /// What a building needs first, and how many of it a place may have.
    /// </summary>
    static readonly Dictionary<string, (string Needs, int Most)> BuildRule = new()
    {
        ["tower"] = ("wall", 4), ["turret"] = ("tower", 2), ["gate"] = ("wall", 1),
    };

    /// <summary>
    /// Why a place cannot have one more of a building, or null.
    /// </summary>
    public static string? Unbuildable(Site s, string kind)
    {
        if (!Build.ContainsKey(kind)) return "unknown building";
        if (!BuildRule.TryGetValue(kind, out var r)) return null;
        if (!(s.Buildings[r.Needs] >= 1)) return $"a {kind} needs a {r.Needs} first";
        return s.Buildings[kind] >= r.Most ? $"a place has at most {r.Most} {kind}{(r.Most > 1 ? "s" : "")}" : null;
    }

    /// <summary>
    /// What a place's works add to its defence: walls, a fort, a gatehouse.
    /// </summary>
    public static double WorksOf(Site s) => 0.35 * s.Buildings["wall"] + 0.6 * s.Buildings["fort"] + 0.25 * s.Buildings["gate"];

    /// <summary>
    /// The share of an army before a place that the archers on its towers and its harpoon turrets bring down in a day. A post shoots only when
    /// the garrison can man it: eight soldiers each.
    /// </summary>
    public static double VolleyOf(Site s)
    {
        double posts = s.Buildings["tower"] + s.Buildings["turret"];
        return posts != 0 ? (0.004 * s.Buildings["tower"] + 0.007 * s.Buildings["turret"]) * Math.Min(1, s.Garrison / (8 * posts)) : 0;
    }

    static readonly Dictionary<string, string> Category = new()
    {
        ["war"] = "war", ["civil_war"] = "war", ["peace"] = "diplomacy", ["alliance"] = "diplomacy", ["alliance_broken"] = "diplomacy",
        ["captured"] = "conquest", ["razed"] = "conquest",
        ["founded"] = "growth", ["colony"] = "growth", ["settlement"] = "growth", ["player_faction"] = "growth", ["growth"] = "growth",
        ["secession"] = "upheaval", ["collapse"] = "upheaval", ["crisis"] = "upheaval", ["extinct"] = "upheaval", ["dissolved"] = "upheaval",
        ["disaster"] = "disaster", ["season_end"] = "upheaval",
        ["trade"] = "trade", ["route_cut"] = "trade", ["raid"] = "trade",
        ["bounty_placed"] = "bounty", ["bounty_claimed"] = "bounty", ["bounty_expired"] = "bounty",
        ["spy"] = "intrigue", ["spy_caught"] = "intrigue",
        ["revolt"] = "upheaval", ["trespass"] = "war", ["magistrate"] = "court", ["treachery"] = "intrigue",
        ["presence"] = "presence",
        ["tribute"] = "diplomacy", ["vassal"] = "diplomacy",
        ["army_raised"] = "war", ["army_arrived"] = "war", ["army_battle"] = "war", ["army_routed"] = "war", ["parley"] = "war", ["challenge"] = "war",
        ["duel"] = "war", ["duel_foul"] = "war",
        ["terms_broken"] = "war", ["war_cry"] = "war", ["fright"] = "war", ["battle_end"] = "war",
        ["law_decree"] = "law", ["trial"] = "law", ["rumour"] = "law", ["expelled"] = "law",
        ["empire"] = "court", ["empire_fell"] = "upheaval", ["dynasty"] = "upheaval", ["office"] = "court", ["scandal"] = "court", ["abduction"] = "court",
        ["plot_found"] = "court", ["command"] = "war", ["defection"] = "war",
        ["edict"] = "edict", ["edict_abroad"] = "diplomacy", ["envoy"] = "diplomacy", ["gift"] = "diplomacy", ["enlisted"] = "growth", ["agro_colony"] = "growth",
        ["promotion"] = "court", ["demotion"] = "court", ["fired"] = "court", ["succession"] = "court", ["refusal"] = "court", ["court"] = "court",
    };

    static readonly Dictionary<string, string> Reasons = new()
    {
        ["conquest"] = "to seize its lands", ["revenge"] = "to avenge old wrongs", ["liberation"] = "to throw off its yoke",
        ["oath"] = "honouring an oath to their lord", ["defence"] = "in defence of an ally", ["trespass"] = "for crossing its land",
    };

    /// <summary>
    /// A nation founded by a real person cannot be attacked for its first days (an hour of play at SPEED=0.1).
    /// </summary>
    public const int NewcomerDays = 360;

    // ───────────── Helpers ─────────────

    /// <summary>
    /// A number as JavaScript prints it in a template literal.
    /// </summary>
    public static string N(double v) => JsNumber.ToString(v);

    public static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));

    /// <summary>
    /// JavaScript's <c>x || 0</c> on a number: NaN reads as 0 too.
    /// </summary>
    public static double Or0(double v) => double.IsNaN(v) ? 0 : v;

    public static string Key(int a, int b) => a < b ? N(a) + "-" + N(b) : N(b) + "-" + N(a);

    public static (int P, int Q) Pair(string key)
    {
        int dash = key.IndexOf('-');
        return (int.Parse(key[..dash], System.Globalization.CultureInfo.InvariantCulture), int.Parse(key[(dash + 1)..], System.Globalization.CultureInfo.InvariantCulture));
    }

    public static GameEvent Log(World w, string type, string text, EventExtra extra = default)
    {
        w.Stats.Events[type] = w.Stats.Events[type] + 1;
        var ev = new GameEvent
        {
            Seq = ++w.Seq, Tick = w.Tick, Type = type, Category = Category.GetValueOrDefault(type, "other"), Text = text,
            Faction = extra.Faction, A = extra.A, B = extra.B, Site = extra.Site,
        };
        w.Events.Add(ev);
        if (w.Events.Count > 5000) w.Events.RemoveRange(0, 1000);
        var seen = new HashSet<int>();
        foreach (var id in (int?[])[extra.Faction, extra.A, extra.B])
        {
            if (id is not int i || !seen.Add(i)) continue;
            if (!w.Chronicle.TryGet(i, out var c)) continue;
            c.Events.Add(ev);
            if (c.Events.Count > 120) c.Events.RemoveAt(0);
        }
        return ev;
    }

    public static string SN(World w, int id) => w.Sites[id].Name!;

    public static string RankOf(int nSites) => nSites <= 1 ? "gang" : nSites <= 3 ? "band" : nSites <= 7 ? "kingdom" : nSites <= 14 ? "realm" : "empire";

    public static void Reindex(World w)
    {
        var by = new Dictionary<int, List<Site>>();
        foreach (var f in w.Factions.Values) by[f.Id] = [];
        foreach (var s in w.Sites)
        {
            if (s.Owner is int o && by.TryGetValue(o, out var list)) list.Add(s);
        }
        w.BySite = by;
    }

    public static List<Site> SitesOf(World w, Faction f) => w.BySite!.TryGetValue(f.Id, out var list) ? list : [];

    /// <summary>
    /// Distance from the capital through the faction's own territory only (breadth first). Unreachable: cut off, a broken supply line.
    /// </summary>
    static JsMap<int, int> OwnDist(World w, Faction f)
    {
        var dist = new JsMap<int, int>();
        int cap = f.Capital;
        if (w.Sites[cap].Owner != f.Id) return dist;
        dist.Set(cap, 0);
        var q = new Queue<int>();
        q.Enqueue(cap);
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            foreach (int n in w.Sites[c].Neighbors)
            {
                if (w.Sites[n].Owner == f.Id && !dist.Has(n))
                {
                    dist.Set(n, dist[c] + 1);
                    q.Enqueue(n);
                }
            }
        }
        return dist;
    }

    static double TroopsOf(World w, Faction f)
    {
        double a = 0;
        foreach (var s in SitesOf(w, f)) a += s.Garrison;
        return a;
    }

    public static double PopOf(World w, Faction f)
    {
        double a = 0;
        foreach (var s in SitesOf(w, f)) a += s.Pop;
        return a;
    }

    public static double PowerOf(World w, Faction f) => TroopsOf(w, f) * (0.5 + f.Cohesion / 200);

    public static bool AtWar(World w, int a, int b) => w.Wars.Has(Key(a, b));

    public static bool Allied(World w, int a, int b) => w.Alliances.Has(Key(a, b));

    public static List<War> WarsOf(World w, Faction f) => [.. w.Wars.Values.Where(x => x.A == f.Id || x.B == f.Id)];

    static bool AtWarWithAny(World w, int id) => w.Wars.Values.Any(x => x.A == id || x.B == id);

    // ───────────── Creation ─────────────

    public static Faction CreateFaction(World w, FactionSpec o)
    {
        string arch = string.IsNullOrEmpty(o.Archetype) ? w.Rng.Pick(ArchetypeNames) : o.Archetype;
        var s = w.Sites[o.SiteId];
        string leaderN = string.IsNullOrEmpty(o.Leader) ? Names.LeaderName(w.Rng, arch) : o.Leader;
        int id = w.NextFactionId++;
        string name = string.IsNullOrEmpty(o.Name)
            ? Names.FactionName(w, new FactionNameOptions(arch, s.Terrain, o.Origin, o.ParentName, o.Direction, leaderN))
            : o.Name;
        var f = new Faction
        {
            Id = id, Kind = o.Kind, Ai = o.Kind == "npc", Bot = o.Bot, Archetype = arch, Leader = leaderN, Name = name, Capital = o.SiteId,
            Treasury = o.Treasury, Cohesion = o.Cohesion, Parent = o.Parent, Born = w.Tick, PeakSites = 1, Momentum = 0, Online = true, OfflineLosses = 0,
            Horses = 0,
        };
        if (!string.IsNullOrEmpty(o.Name)) w.UsedNames.Add(o.Name);
        w.Factions.Set(f.Id, f);
        w.Chronicle.Set(f.Id, new Chronicle { Id = f.Id, Name = f.Name, Leader = f.Leader, Archetype = arch, Kind = o.Kind, Born = w.Tick, Parent = o.Parent });
        s.Owner = f.Id;
        s.Pop = Math.Max(s.Pop, o.Pop);
        s.Garrison = Math.Max(s.Garrison, o.Troops);
        Hierarchy.InitHierarchy(w, f, o.InitMembers);
        return f;
    }

    public static Faction AddPlayerFaction(World w, int siteId, string name, string? ruler = null)
    {
        var f = CreateFaction(w, new FactionSpec { SiteId = siteId, Kind = "player", Name = name, Archetype = "builder", Pop = 30, Troops = 8, Treasury = 200 });
        if (!string.IsNullOrEmpty(ruler))
        {
            var r = Hierarchy.RulerOf(f)!; // a real person rules: never announce a made-up name
            r.Name = ruler;
            r.Kind = "player";
            r.Loyalty = 100;
        }
        Reindex(w);
        if (!string.IsNullOrEmpty(ruler)) Hierarchy.RefreshLeader(w, f);
        Log(w, "player_faction", $"Player faction {f.Name} ({f.Leader}) was founded at {SN(w, siteId)}", new(Faction: f.Id));
        return f;
    }

    /// <summary>
    /// A grown world has no free land half of the time, and a player who founds a nation needs some: the nearest small border place of a
    /// big computer-led nation leaves it. Never a capital, a town, or a place where armies stand or are heading.
    /// </summary>
    public static Site? Breakaway(World w, double x, double y)
    {
        var busy = new HashSet<int?>();
        foreach (var a in w.Armies.Values)
        {
            busy.Add(a.Site);
            busy.Add(a.Target);
        }
        Site? best = null;
        double bd = double.PositiveInfinity;
        foreach (var s in w.Sites)
        {
            var f = s.Owner is int o ? w.Factions.Get(o) : null;
            if (f is null || !f.Ai || s.Id == f.Capital || s.Tier > 2 || busy.Contains(s.Id) || SitesOf(w, f).Count < 3) continue;
            double d = (s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y);
            if (d < bd)
            {
                bd = d;
                best = s;
            }
        }
        if (best is null) return null;

        var owner = w.Factions.Get(best.Owner!.Value)!;
        best.Owner = null;
        best.Garrison = 0;
        Reindex(w);
        Log(w, "secession", $"{best.Name} broke away from {owner.Name} to follow a new leader", new(Faction: owner.Id, Site: best.Id));
        return best;
    }

    /// <summary>
    /// Scripted stand-ins for human players: the same faction kind ('player'), driven by the AI's diplomacy and expansion rules, never
    /// split by its secession rules, and back when destroyed.
    /// </summary>
    public static Faction? AddBotPlayer(World w)
    {
        var free = w.Sites.Where(s => s.Owner is null).ToList();
        if (free.Count == 0) return null;

        var site = w.Rng.Pick(free);
        var f = CreateFaction(w, new FactionSpec { SiteId = site.Id, Kind = "player", Bot = true, Pop = 30, Troops = 8, Treasury = 160, Origin = "band" });
        f.Ai = false;
        Log(w, "player_faction", $"Player {f.Name} (bot) arrived and claimed {SN(w, site.Id)}, led by {f.Leader}", new(Faction: f.Id));
        Reindex(w);
        return f;
    }

    static void StepBots(World w)
    {
        var queue = w.BotQueue ?? [];
        var kept = new List<int>();
        foreach (int t in queue)
        {
            if (t > w.Tick) kept.Add(t);
            else AddBotPlayer(w);
        }
        w.BotQueue = kept;
    }

    public static World CreateWorld(WorldOptions? opts = null)
    {
        opts ??= new WorldOptions();
        var w = WorldGen.Generate(opts.Seed, opts.Sites, opts.Size);
        var free = w.Rng.Shuffle(w.Sites.Select(s => s.Id).ToList());
        for (int i = 0; i < opts.StartFactions && free.Count > 0; i++)
        {
            int sid = free[^1];
            free.RemoveAt(free.Count - 1);
            if (w.Sites[sid].Owner is not null)
            {
                i--;
                continue;
            }
            var f = CreateFaction(w, new FactionSpec { SiteId = sid, Pop = 60, Troops = 12, Treasury = 200 });
            Log(w, "founded", $"{f.Name} rose around {SN(w, sid)}, led by {f.Leader}", new(Faction: f.Id));
            foreach (int n in w.Rng.Shuffle(w.Sites[sid].Neighbors.ToList()).Take(2))
            {
                if (w.Sites[n].Owner is null)
                {
                    var s = w.Sites[n];
                    s.Owner = f.Id;
                    s.Pop = 20;
                    s.Garrison = 4;
                }
            }
        }
        // wandering bands with no base
        for (int i = 0; i < Math.Max(4, (int)Math.Floor(w.Sites.Count * 0.06)); i++) SpawnSquad(w);
        Reindex(w);
        for (int i = 0; i < opts.Bots; i++) AddBotPlayer(w);
        return w;
    }

    static Squad? SpawnSquad(World w, double? size = null)
    {
        var free = w.Sites.Where(s => s.Owner is null).ToList();
        if (free.Count == 0) return null;

        int id = w.NextSquadId++;
        double n = size ?? 3 + w.Rng.Int(6);
        var q = new Squad { Id = id, Size = n, Site = w.Rng.Pick(free).Id, Born = w.Tick };
        w.Squads.Set(q.Id, q);
        return q;
    }

    // ───────────── Diplomacy primitives ─────────────

    public static bool Newcomer(World w, Faction? f) => (f?.ProtectedUntil ?? 0) > w.Tick;

    public static bool DeclareWar(World w, int a, int b, bool civil = false, string reason = "conquest")
    {
        if (a == b || AtWar(w, a, b)) return false;
        if (Bound(w, a, b) && reason != "liberation") return false; // a vassal and its lord only fight in a war of liberation
        if (Newcomer(w, w.Factions.Get(b))) return false;
        if (!civil && reason != "liberation" && Intrigue.HeldBack(w, a, b)) return false; // the one who would sign it serves the other side
        if (Newcomer(w, w.Factions.Get(a))) w.Factions.Get(a)!.ProtectedUntil = w.Tick; // attacking someone gives up your own protection
        w.Alliances.Delete(Key(a, b));
        var war = new War { A = a, B = b, Start = w.Tick, Civil = civil, Reason = reason };
        war.Exh[a] = 0;
        war.Exh[b] = 0;
        war.Score[a] = 0;
        war.Score[b] = 0;
        w.Wars.Set(Key(a, b), war);
        var fa = w.Factions.Get(a)!;
        var fb = w.Factions.Get(b)!;
        if (reason == "conquest" && !civil) fa.Cohesion -= 2; // a war of pure greed costs the aggressor goodwill at home
        string text = JsString.Trim($"{fa.Name} declared war on {fb.Name}{(civil ? " (civil war)" : "")} {Reasons.GetValueOrDefault(reason, "")}");
        Log(w, civil ? "civil_war" : "war", text, new(A: a, B: b));
        return true;
    }

    // ───────────── Peace terms, tribute and vassalage ─────────────

    public static int? LordOf(World w, int id) => w.Vassals.TryGet(id, out var v) ? v.Lord : null;

    static bool Bound(World w, int a, int b) => LordOf(w, a) == b || LordOf(w, b) == a;

    sealed record Terms(string Type, Faction Win, Faction Lose, double Amount = 0);

    static Terms? PeaceTerms(World w, War war)
    {
        double sa = Or0(war.Score[war.A]), sb = Or0(war.Score[war.B]), diff = Math.Abs(sa - sb);
        if (diff < 2 || war.Civil) return null;

        var win = w.Factions.Get(sa >= sb ? war.A : war.B);
        var lose = w.Factions.Get(sa >= sb ? war.B : war.A);
        if (win is null || lose is null || (lose.Kind == "player" && !lose.Bot)) return null; // humans are never forced by AI terms
        if (diff >= 5 && !w.Vassals.Has(lose.Id) && !w.Vassals.Has(win.Id) && !w.Vassals.Values.Any(v => v.Lord == lose.Id) && w.Rng.Chance(0.6))
            return new Terms("vassal", win, lose);
        return new Terms("tribute", win, lose, JsMath.Round(Math.Min(Math.Max(0, lose.Treasury) * 0.2, 400)));
    }

    public static void MakePeace(World w, int a, int b, int truce = 40)
    {
        if (!w.Wars.TryGet(Key(a, b), out var war)) return;

        var terms = PeaceTerms(w, war);
        w.Wars.Delete(Key(a, b));
        w.Truces[Key(a, b)] = w.Tick + (terms is not null ? 60 : truce);
        Log(w, "peace", $"{FactionName(w, a)} and {FactionName(w, b)} made peace", new(A: a, B: b));
        if (terms is null) return;

        if (terms.Type == "tribute")
        {
            terms.Lose.Treasury -= terms.Amount;
            terms.Win.Treasury += terms.Amount;
            Log(w, "tribute", $"{terms.Lose.Name} paid {N(terms.Amount)} gold in tribute to {terms.Win.Name} to end the war", new(A: terms.Win.Id, B: terms.Lose.Id));
        }
        else
        {
            w.Vassals.Set(terms.Lose.Id, new Vassalage { Lord = terms.Win.Id, Since = w.Tick, Until = w.Tick + 200 });
            Log(w, "vassal", $"{terms.Lose.Name} bent the knee and became a vassal of {terms.Win.Name} for 200 days", new(A: terms.Win.Id, B: terms.Lose.Id));
        }
    }

    /// <summary>
    /// <c>w.factions.get(id)?.name</c> in a template literal: "undefined" for a faction that is gone.
    /// </summary>
    public static string FactionName(World w, int id) => w.Factions.Get(id)?.Name ?? "undefined";

    public static bool MakeVassal(World w, int lord, int id, int days)
    {
        var l = w.Factions.Get(lord);
        var v = w.Factions.Get(id);
        if (l is null || v is null || lord == id || AtWar(w, lord, id) || w.Vassals.Has(id) || w.Vassals.Has(lord) || w.Vassals.Values.Any(x => x.Lord == id))
            return false;
        w.Alliances.Delete(Key(lord, id));
        w.Vassals.Set(id, new Vassalage { Lord = lord, Since = w.Tick, Until = w.Tick + days });
        Log(w, "vassal", $"{v.Name} entered the service of {l.Name} for {N(days)} days", new(A: lord, B: id));
        return true;
    }

    public static bool ReleaseVassal(World w, int lordId, int vassalId)
    {
        if (!w.Vassals.TryGet(vassalId, out var v) || v.Lord != lordId) return false;

        w.Vassals.Delete(vassalId);
        Log(w, "vassal", $"{FactionName(w, lordId)} released {FactionName(w, vassalId)} from vassalage", new(A: lordId, B: vassalId));
        return true;
    }

    static void StepVassals(World w)
    {
        foreach (var (vid, v) in w.Vassals.ToList())
        {
            var vf = w.Factions.Get(vid);
            var lf = w.Factions.Get(v.Lord);
            if (vf is null || lf is null || AtWar(w, vid, v.Lord))
            {
                w.Vassals.Delete(vid);
                continue;
            }
            if (w.Tick >= v.Until)
            {
                w.Vassals.Delete(vid);
                Log(w, "vassal", $"{vf.Name} served out its vassalage to {lf.Name} and is free again", new(A: lf.Id, B: vf.Id));
                continue;
            }
            double tribute = Math.Max(0, vf.Treasury) * 0.003 + 0.2 * SitesOf(w, vf).Count;
            vf.Treasury -= tribute;
            lf.Treasury += tribute;
            vf.Cohesion -= 0.04;
            if (lf.Cohesion < 30 && vf.Cohesion > 50 && w.Rng.Chance(0.01))
            {
                w.Vassals.Delete(vid);
                DeclareWar(w, vid, v.Lord, civil: true, reason: "liberation");
            }
        }
    }

    public static void FormAlliance(World w, int a, int b)
    {
        if (Allied(w, a, b) || AtWar(w, a, b)) return;

        w.Alliances.Add(Key(a, b));
        Log(w, "alliance", $"{w.Factions.Get(a)!.Name} allied with {w.Factions.Get(b)!.Name}", new(A: a, B: b));
    }

    static void BreakAlliance(World w, int a, int b, string why)
    {
        if (!w.Alliances.Delete(Key(a, b))) return;

        Log(w, "alliance_broken", $"{FactionName(w, a)} broke alliance with {FactionName(w, b)} ({why})", new(A: a, B: b));
    }

    // ───────────── Squads: homeless bands that found camps and grow into towns ─────────────

    static void StepSquads(World w)
    {
        int target = Math.Max(4, (int)Math.Floor(w.Sites.Count * 0.06));
        if (w.Squads.Size < target && w.Rng.Chance(0.08)) SpawnSquad(w);
        foreach (var q in w.Squads.Values.ToList())
        {
            var here = w.Sites[q.Site];
            if (q.Size < 2)
            {
                w.Squads.Delete(q.Id);
                continue;
            }
            if (here.Owner is null && q.Size >= 4 && w.Rng.Chance(0.18))
            {
                var f = CreateFaction(w, new FactionSpec
                {
                    SiteId = here.Id, Pop = q.Size, Troops = Math.Max(1, q.Size * 0.4), Treasury = 40 + q.Size * 5, Cohesion = 80, Origin = "band",
                });
                w.Squads.Delete(q.Id);
                Log(w, "founded", $"{N(q.Size)} wanderers settled {SN(w, here.Id)} and became {f.Name}, led by {f.Leader}", new(Faction: f.Id));
                continue;
            }
            if (w.Tick % 3 != 0) continue;

            // A peaceful owned neighbour may absorb the band as recruits.
            var host = here.Owner is int o ? w.Factions.Get(o) : null;
            if (host is not null && w.Rng.Chance(0.3))
            {
                here.Pop += q.Size;
                here.Garrison += q.Size * 0.3;
                Hierarchy.RecruitMembers(w, host, (int)Math.Min(3, Math.Floor(q.Size / 2)));
                w.Squads.Delete(q.Id);
                continue;
            }
            var opts = here.Neighbors.Where(n => w.Sites[n].Owner is null).ToList();
            int to;
            if (opts.Count > 0)
            {
                to = opts[0];
                foreach (int n in opts) to = w.Sites[n].Fertility > w.Sites[to].Fertility ? n : to;
            }
            else
            {
                to = w.Rng.Pick(here.Neighbors);
            }
            q.Site = w.Rng.Chance(0.7) ? to : q.Site;
            q.Size -= w.Rng.Chance(0.04) ? 1 : 0; // attrition while homeless
            q.Size += w.Rng.Chance(0.03) ? 1 : 0; // drifters join
        }
    }

    // ───────────── Economy, growth, automatic building ─────────────

    static double CapOf(Site s) => 30 + 220 * s.Fertility + s.Buildings["farm"] * 25 + s.Buildings["housing"] * 20 + 20 * (s.Expanded ?? 0);

    static string ChooseBuilding(Site s, Faction f, bool threatened)
    {
        var b = s.Buildings;
        (string Kind, double Score)[] score =
        [
            ("farm", s.Pop > CapOf(s) * 0.85 ? 3 : 0.5),
            ("housing", s.Pop > CapOf(s) * 0.9 ? 2.5 : 0.4),
            ("mine", 1.2 * s.Ore / (1 + b["mine"])),
            ("market", 0.9 * (s.Pop / 100) / (1 + b["market"])),
            ("wall", (threatened ? 3 : 0.3) / (1 + b["wall"])),
            ("barracks", (threatened ? 2.2 : 0.3) * Archetypes[f.Archetype].Mil / (1 + b["barracks"])),
            ("temple", (f.Cohesion < 60 ? 2.5 : 0.5) / (1 + b["temple"])),
            ("tower", b["wall"] >= 1 && b["tower"] < 4 ? (threatened ? 2 : 0.15) / (1 + b["tower"]) : 0),
            ("turret", b["tower"] >= 1 && b["turret"] < 2 ? (threatened ? 1.6 : 0.1) / (1 + b["turret"]) : 0),
            ("gate", b["wall"] >= 1 && b["gate"] < 1 ? (threatened ? 2.4 : 0.25) : 0),
        ];
        int best = -1;
        for (int i = 0; i < score.Length; i++)
        {
            if (best < 0 || score[i].Score > score[best].Score) best = i;
        }
        return score[best].Kind;
    }

    static bool Threatened(World w, Faction f, Site s) =>
        s.Neighbors.Any(n => w.Sites[n].Owner is int o && o != f.Id && AtWar(w, f.Id, o));

    static void StepEconomy(World w)
    {
        foreach (var f in w.Factions.Values)
        {
            var arch = Archetypes[f.Archetype];
            var own = SitesOf(w, f);
            var dist = OwnDist(w, f);
            int wars = WarsOf(w, f).Count;
            double income = 0, upkeep = 0;
            foreach (var s in own)
            {
                double cap = CapOf(s);
                double r = 0.015 + 0.015 * s.Fertility;
                s.Pop = Clamp(s.Pop + s.Pop * r * (1 - s.Pop / cap) + (s.Pop < cap ? 0.03 : -0.1), 1, cap * 1.05);
                int tier = 0;
                for (int i = 0; i < WorldGen.Tiers.Length; i++) tier = s.Pop >= WorldGen.Tiers[i].MinPop ? i : tier;
                s.Tier = tier;
                // Recruitment toward a garrison target
                double targetG = s.Pop * (0.1 + 0.12 * arch.Mil) * (1 + 0.5 * s.Buildings["barracks"]) * (wars != 0 ? 1.5 : 1) * Hierarchy.GetMods(f).Recruit;
                if (s.Garrison < targetG && f.Treasury > 0)
                {
                    double add = Math.Min((targetG - s.Garrison) * 0.05, s.Pop * 0.02);
                    s.Garrison += add;
                    s.Pop -= add * 0.5;
                }
                income += (s.Pop * 0.012 + s.Ore * s.Buildings["mine"] * 1.3 + s.Buildings["market"] * s.Pop * 0.009) * arch.Income * Hierarchy.GetMods(f).Income;
                upkeep += s.Garrison * 0.03;
            }
            f.Treasury += income - upkeep;
            Empires.Note(f, "taxes", income);
            if (f.Empire is { } e) e.Revenue += (income - e.Revenue) * (Or0(e.Revenue) != 0 ? 0.05 : 1);
            Empires.Note(f, "garrisons", -upkeep);
            if (f.Treasury < 0)
            {
                foreach (var s in own) s.Garrison *= 0.97;
                f.Cohesion -= 0.8;
            }
            f.PeakSites = Math.Max(f.PeakSites, own.Count);
            w.Stats.PeakEver = Math.Max(w.Stats.PeakEver ?? 0, own.Count);
            // Automatic building (every site every 3 ticks): grows camps into towns and cities
            if (w.Tick % 3 == 0)
            {
                foreach (var s in own)
                {
                    double used = 0;
                    foreach (var v in s.Buildings.Values) used += v;
                    if (used >= WorldGen.Tiers[s.Tier].Slots + (s.Expanded ?? 0)) continue;
                    bool threatened = Threatened(w, f, s);
                    string pick = ChooseBuilding(s, f, threatened);
                    double cost = JsMath.Round(Build[pick] * (1 - Hierarchy.GetMods(f).BuildDiscount));
                    if (Empires.Available(f, "cities") >= cost + 20)
                    {
                        Empires.Spend(f, "cities", cost);
                        s.Buildings[pick] = s.Buildings[pick] + 1;
                    }
                }
            }
            // tier-up announcements for big settlements
            foreach (var s in own)
            {
                if (s.Tier > (s.Announced ?? 0) && s.Tier >= 3)
                    Log(w, "settlement", $"{SN(w, s.Id)} of {f.Name} grew into a {WorldGen.Tiers[s.Tier].Name}", new(Faction: f.Id, Site: s.Id));
                s.Announced = Math.Max(s.Announced ?? 0, s.Tier);
            }
            f.Dist = dist;
        }
    }

    // ───────────── Combat along borders (supply lines matter) ─────────────

    static double Supply(Faction f, Site s)
    {
        if (f.Dist is null || !f.Dist.TryGet(s.Id, out int d)) return 0.35;
        return Math.Max(0.5, 1 - 0.07 * d);
    }

    static void StepCombat(World w)
    {
        if (w.Wars.Size == 0) return;

        var order = w.Rng.Shuffle(w.Sites.Select(s => s.Id).ToList());
        foreach (int id in order)
        {
            var a = w.Sites[id];
            if (a.Owner is not int ao) continue;
            var fa = w.Factions.Get(ao)!;
            foreach (int nid in a.Neighbors)
            {
                var b = w.Sites[nid];
                if (b.Owner is not int bo || bo == a.Owner || !AtWar(w, a.Owner!.Value, bo)) continue;
                var fb = w.Factions.Get(bo)!;
                var war = w.Wars.Get(Key(fa.Id, fb.Id))!;
                double send = a.Garrison * 0.35 * Supply(fa, a) * (0.7 + fa.Cohesion / 300) * (1 + 0.025 * Math.Min(fa.Momentum, 16));
                if (send < 0.5) continue;
                double people = b.Pop * 0.02 + Colonies.Militia(b);
                double def = (b.Garrison + people) * b.Defense * (1 + WorksOf(b)) * Hierarchy.GetMods(fb).Defense * Supply(fb, b);
                double rnd = w.Rng.Range(0.8, 1.2);
                double dmgToDef = (send * 0.3 * rnd) / (b.Defense * (1 + 0.6 * b.Buildings["fort"])) * (Shielded(fb) ? 0.35 : 1);
                double dmgToAtk = def * 0.12 * w.Rng.Range(0.8, 1.2) + send * VolleyOf(b);
                b.Garrison = Math.Max(0, b.Garrison - ShareLoss(b, dmgToDef));
                if (b.Garrison == 0) b.Pop = Math.Max(1, b.Pop - dmgToDef * 0.1);
                a.Garrison = Math.Max(0, a.Garrison - dmgToAtk);
                war.Exh[fa.Id] += dmgToAtk * 0.02;
                war.Exh[fb.Id] += dmgToDef * 0.02;
                if (b.Garrison < 0.5 && send > 3)
                {
                    // Offline protection: a sleeping player's capital cannot fall, and they lose at most 2 places per absence.
                    if (Shielded(fb) && (fb.Capital == b.Id || fb.OfflineLosses >= 2)) b.Garrison = 0.6;
                    else
                    {
                        if (Shielded(fb)) fb.OfflineLosses++;
                        Capture(w, a, b, fa, fb, send);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The soldiers of a colony take their part of the losses.
    /// </summary>
    public static double ShareLoss(Site s, double n)
    {
        double m = Colonies.Militia(s);
        if (m <= 0) return n;
        double part = n * m / (m + s.Garrison + 0.01);
        var c = s.Colony!;
        if (c.Kind == "military") c.Men = Math.Max(0, c.Men - part);
        else c.Quartered = Math.Max(0, c.Quartered - part);
        return n - part;
    }

    public static void Capture(World w, IGarrison a, Site b, Faction fa, Faction fb, double send)
    {
        bool wasCap = fb.Capital == b.Id;
        b.Owner = fa.Id;
        b.Conquered = w.Tick;
        b.From = fb.Id;
        b.Magistrate = null;
        b.Unrest = null;
        Colonies.OnColonyTaken(b);
        double move = Math.Min(a.Garrison * 0.5, send * 0.6);
        a.Garrison -= move;
        b.Garrison = move;
        b.Pop *= 0.85;
        foreach (var k in b.Buildings.Keys.ToList()) b.Buildings[k] = Math.Floor(b.Buildings[k] * 0.7);
        b.Buildings["wall"] = 0;
        b.Buildings["gate"] = 0; // stormed
        double spoils = Math.Max(0, fb.Treasury * 0.08);
        fb.Treasury -= spoils;
        fa.Treasury += spoils;
        fa.Cohesion = Clamp(fa.Cohesion + 3, 0, 100);
        fa.Momentum += 1;
        fb.Momentum = Math.Max(0, fb.Momentum - 1);
        fb.Cohesion -= 4;
        Log(w, "captured", $"{fa.Name} took {SN(w, b.Id)} from {fb.Name}{(wasCap ? " — the capital fell" : "")}", new(A: fa.Id, B: fb.Id, Site: b.Id));
        Hierarchy.OnSiteCaptured(w, fb, b);
        if (w.Wars.TryGet(Key(fa.Id, fb.Id), out var war)) war.Score[fa.Id] += wasCap ? 4 : 2;
        if (!wasCap && w.Rng.Chance(fa.Archetype == "warmonger" ? 0.2 : 0.05))
        {
            b.Owner = null;
            b.Pop *= 0.3;
            b.Garrison = 0;
            b.Colony = null;
            b.Expanded = null;
            b.Conquered = null;
            foreach (var k in b.Buildings.Keys.ToList()) b.Buildings[k] = 0;
            Log(w, "razed", $"{fa.Name} razed {SN(w, b.Id)} to the ground", new(A: fa.Id, Site: b.Id));
            return;
        }
        if (wasCap)
        {
            fb.Cohesion -= 25;
            var rest = w.Sites.Where(s => s.Owner == fb.Id).ToList();
            if (rest.Count > 0)
            {
                var m = rest[0];
                foreach (var s in rest) m = s.Pop > m.Pop ? s : m;
                fb.Capital = m.Id;
            }
        }
    }

    // ───────────── AI diplomacy and expansion ─────────────

    public static List<int> BorderFactions(World w, Faction f)
    {
        var o = new JsSet<int>();
        foreach (var s in SitesOf(w, f))
        {
            foreach (int n in s.Neighbors)
            {
                if (w.Sites[n].Owner is int owner && owner != f.Id) o.Add(owner);
            }
        }
        return [.. o];
    }

    static void StepAI(World w)
    {
        foreach (var f in w.Factions.Values.ToList())
        {
            if (!(f.Ai || f.Bot) || (w.Tick + f.Id) % 4 != 0 || !w.Factions.Has(f.Id)) continue;
            var arch = Archetypes[f.Archetype];
            var nb = BorderFactions(w, f).Select(id => w.Factions.Get(id)!).ToList();
            double myPower = PowerOf(w, f);
            // Peace
            foreach (var war in WarsOf(w, f))
            {
                var other = w.Factions.Get(war.A == f.Id ? war.B : war.A)!;
                double ratio = myPower / (PowerOf(w, other) + 1);
                bool tired = war.Exh[f.Id] > (f.Archetype == "warmonger" ? 25 : 12);
                if ((tired || ratio < 0.4 || w.Tick - war.Start > 250) && w.Rng.Chance(0.35))
                {
                    if (war.Exh[other.Id] > 6 || ratio < 0.4 || w.Rng.Chance(0.4)) MakePeace(w, f.Id, other.Id, 40);
                }
            }
            // War declaration
            if (WarsOf(w, f).Count < arch.MaxWars && w.Tick > 40)
            {
                foreach (var g in w.Rng.Shuffle(nb))
                {
                    if (AtWar(w, f.Id, g.Id) || Allied(w, f.Id, g.Id) || Bound(w, f.Id, g.Id)
                        || (w.Truces.TryGet(Key(f.Id, g.Id), out int truce) ? truce : 0) > w.Tick || Newcomer(w, g))
                        continue;
                    double ratio = myPower / (EstPower(w, f, g) + 1);
                    double incentive = arch.Aggr * (ratio - 0.9) + (g.Cohesion < 40 ? 0.4 : 0) + (g.Kind == "player" ? -0.2 : 0) + (Shielded(g) ? -0.4 : 0)
                        + 0.3 * Or0(f.Grudge[g.Id]);
                    if (incentive > 0.3 && w.Rng.Chance(0.12 * arch.Aggr * w.Activity))
                    {
                        DeclareWar(w, f.Id, g.Id, reason: Or0(f.Grudge[g.Id]) > 0.5 ? "revenge" : "conquest");
                        foreach (var (vid, v) in w.Vassals.ToList()) // vassals answer their lord's call to arms, and defend their lord
                        {
                            if (v.Lord == f.Id && vid != g.Id && !AtWar(w, vid, g.Id) && !Allied(w, vid, g.Id) && w.Rng.Chance(0.7)) DeclareWar(w, vid, g.Id, reason: "oath");
                            if (v.Lord == g.Id && vid != f.Id && !AtWar(w, vid, f.Id) && !Allied(w, vid, f.Id) && w.Rng.Chance(0.7)) DeclareWar(w, vid, f.Id, reason: "oath");
                        }
                        foreach (var k in w.Alliances.ToList())
                        {
                            var (p, q) = Pair(k);
                            int? callTarget = p == g.Id ? q : q == g.Id ? p : null;
                            int? callMine = p == f.Id ? q : q == f.Id ? p : null;
                            if (callTarget is int ct && ct != f.Id && (w.Factions.Get(ct)?.Ai ?? false) && !Allied(w, ct, f.Id) && w.Rng.Chance(0.35))
                                DeclareWar(w, ct, f.Id, reason: "defence");
                            if (callMine is int cm && cm != g.Id && (w.Factions.Get(cm)?.Ai ?? false) && !Allied(w, cm, g.Id) && w.Rng.Chance(0.35))
                                DeclareWar(w, cm, g.Id, reason: "defence");
                        }
                        break;
                    }
                }
            }
            // Alliances: common enemy or common fear of a hegemon
            int myAllies = w.Alliances.Count(k => { var (p, q) = Pair(k); return p == f.Id || q == f.Id; });
            if (myAllies < 2)
            {
                var enemies = WarsOf(w, f).Select(x => x.A == f.Id ? x.B : x.A).ToHashSet();
                var biggest = f;
                foreach (var x in w.Factions.Values) biggest = SitesOf(w, x).Count > SitesOf(w, biggest).Count ? x : biggest;
                foreach (var g in nb)
                {
                    if (!g.Ai || Allied(w, f.Id, g.Id) || AtWar(w, f.Id, g.Id)) continue;
                    bool shared = WarsOf(w, g).Any(x => enemies.Contains(x.A == g.Id ? x.B : x.A));
                    bool fear = biggest.Id != f.Id && biggest.Id != g.Id && SitesOf(w, biggest).Count > 2 * SitesOf(w, f).Count;
                    if ((shared && w.Rng.Chance(0.3)) || (fear && w.Rng.Chance(0.04)))
                    {
                        FormAlliance(w, f.Id, g.Id);
                        break;
                    }
                }
            }
            // Betrayal / strain
            foreach (var k in w.Alliances.ToList())
            {
                var (p, q) = Pair(k);
                if (p != f.Id && q != f.Id) continue;
                var other = w.Factions.Get(p == f.Id ? q : p);
                if (other is null) continue;
                if (f.Cohesion < 30) BreakAlliance(w, f.Id, other.Id, "internal crisis");
                else if (w.Rng.Chance(arch.Betray) && myPower > 2 * PowerOf(w, other))
                {
                    BreakAlliance(w, f.Id, other.Id, "betrayal");
                    DeclareWar(w, f.Id, other.Id);
                }
            }
            // Colonise free neighbouring land
            if (f.Treasury > 90 && w.Rng.Chance(0.5))
            {
                foreach (var s in w.Rng.Shuffle(SitesOf(w, f).ToList()))
                {
                    if (s.Pop < 35) continue;
                    var free = s.Neighbors.Where(n => w.Sites[n].Owner is null).ToList();
                    if (free.Count == 0) continue;
                    int best = free[0];
                    foreach (int n in free) best = w.Sites[n].Fertility > w.Sites[best].Fertility ? n : best;
                    var t = w.Sites[best];
                    t.Owner = f.Id;
                    t.Pop = 8;
                    t.Garrison = 2;
                    s.Pop -= 8;
                    f.Treasury -= 60;
                    Log(w, "colony", $"{f.Name} founded a colony at {SN(w, t.Id)}", new(Faction: f.Id, Site: t.Id));
                    break;
                }
            }
            AiExtras(w, f, nb);
            Armies.AiArmies(w, f);
        }
    }

    // ───────────── Rise and fall: cohesion, secession, collapse, extinction ─────────────

    static void StepCohesion(World w)
    {
        foreach (var f in w.Factions.Values)
        {
            var own = SitesOf(w, f);
            int n = own.Count;
            if (n == 0) continue;
            double sum = 0;
            foreach (var s in own) sum += f.Dist is not null && f.Dist.TryGet(s.Id, out int d) ? d : 6;
            double avgDist = sum / n;
            double temples = 0;
            foreach (var s in own) temples += s.Buildings["temple"];
            temples = Math.Min(8, temples);
            double exh = 0;
            foreach (var x in WarsOf(w, f)) exh += x.Exh[f.Id];
            double delta = 0.25 + 0.08 * temples + (f.Archetype == "builder" ? 0.1 : 0)
                - 0.07 * Math.Max(0, n - 8) - 0.25 * Math.Max(0, avgDist - 3) - 0.05 * exh
                + 0.004 * (f.Justice - 50);
            f.Cohesion = Clamp(f.Cohesion + delta, -20, 100);
            // Succession crises hit large states at random
            if (n >= 8 && w.Rng.Chance(0.002 * (n - 7)))
            {
                f.Cohesion -= 20;
                Log(w, "crisis", $"{f.Name} is shaken by a succession crisis", new(Faction: f.Id));
            }
        }
        foreach (var f in w.Factions.Values.ToList())
        {
            if (!f.Ai || !w.Factions.Has(f.Id)) continue;
            int n = SitesOf(w, f).Count;
            if (n >= 3 && f.Cohesion < 8) Collapse(w, f);
            else if (n >= 3 && f.Cohesion < 25 && w.Rng.Chance(0.12)) Secede(w, f);
            else if (n >= 3 && f.Cohesion < 45 && Hierarchy.HasRebelGovernor(f) && w.Rng.Chance(0.05)) Secede(w, f); // a disloyal governor raises the standard of revolt early
        }
        // An empire that split today, by a plot or as it fell apart, may have left somebody else on its throne: they take it today, not tomorrow.
        foreach (var f in w.Factions.Values)
        {
            var r = f.Empire != null ? Hierarchy.RulerOf(f) : null;
            if (r != null && r.House != "emperor") Empires.OnSuccession(w, f, r);
        }
    }

    /// <summary>
    /// A part of a faction breaks away. A conspiracy brings its own leader (<paramref name="chief"/>), its share of the land, and war; a
    /// player who leads one rules what they take.
    /// </summary>
    public static Faction? Secede(World w, Faction f, Member? chief = null, double? share = null, bool war = false, bool player = false)
    {
        var own = SitesOf(w, f);
        var dist = f.Dist ?? new JsMap<int, int>();
        int D(Site s) => dist.TryGet(s.Id, out int d) ? d : 9;
        var cands = own.Where(s => s.Id != f.Capital).ToList().SortJs((a, b) => D(b) - D(a));
        if (cands.Count == 0) return null;

        var rebel = chief ?? Hierarchy.PickRebelGovernor(w, f);
        var seed = rebel is not null ? w.Sites[rebel.Site] : w.Rng.Pick(cands.Take(3).ToList());
        int limit = (int)Math.Max(1, Math.Floor(own.Count * (share ?? w.Rng.Range(0.25, 0.45))));
        var region = new List<int> { seed.Id };
        var seen = new HashSet<int>(region);
        for (int i = 0; i < region.Count && region.Count < limit; i++)
        {
            foreach (int nb in w.Sites[region[i]].Neighbors)
            {
                var s = w.Sites[nb];
                if (s.Owner == f.Id && s.Id != f.Capital && !seen.Contains(s.Id) && region.Count < limit)
                {
                    seen.Add(s.Id);
                    region.Add(s.Id);
                }
            }
        }
        double part = (double)region.Count / own.Count;
        int cap = region[0];
        foreach (int id in region) cap = w.Sites[id].Pop > w.Sites[cap].Pop ? id : cap;
        var g = CreateFaction(w, new FactionSpec
        {
            SiteId = cap, Parent = f.Id, Treasury = Math.Max(0, f.Treasury * part), Cohesion = 65, Origin = "secession", ParentName = f.Name, InitMembers = false,
            Leader = rebel?.Name, Kind = player ? "player" : "npc", Archetype = player ? "builder" : null,
        });
        f.Treasury -= Math.Max(0, f.Treasury * part);
        foreach (int id in region) w.Sites[id].Owner = g.Id;
        f.Cohesion = Math.Min(100, f.Cohesion + 18);
        Reindex(w);
        var regionSet = new HashSet<int>(region);
        var restSet = own.Where(x => !regionSet.Contains(x.Id)).Select(x => x.Id).ToHashSet();
        Part[] parts = [new(f, restSet), new(g, regionSet)];
        Hierarchy.DistributeMembers(w, f, parts, rebel, parts[1]);
        string how = chief is not null ? " — a conspiracy had prepared it in secret" : rebel is not null ? " — the governor raised the banner of revolt" : "";
        Log(w, "secession", $"{g.Name} broke away from {f.Name}, taking {N(region.Count)} place{(region.Count > 1 ? "s" : "")} led by {g.Leader}{how}", new(A: g.Id, B: f.Id));
        double roll = w.Rng.Next();
        if (war || roll < 0.45) DeclareWar(w, g.Id, f.Id, civil: true);
        else if (roll < 0.65) FormAlliance(w, g.Id, f.Id);
        else w.Truces[Key(g.Id, f.Id)] = w.Tick + 30;
        return g;
    }

    static void Collapse(World w, Faction f)
    {
        var own = SitesOf(w, f).ToList();
        int oldCapital = f.Capital;
        int k = Math.Min(own.Count, 2 + w.Rng.Int(3));
        var first = own[0];
        foreach (var s in own) first = s.Pop > first.Pop ? s : first;
        var seeds = new List<Site> { first };
        while (seeds.Count < k) // farthest-first so successors are geographically distinct
        {
            Site? best = null;
            double bd = -1;
            foreach (var s in own)
            {
                double dmin = double.PositiveInfinity;
                foreach (var t in seeds) dmin = Math.Min(dmin, JsMath.Hypot(t.X - s.X, t.Y - s.Y));
                if (dmin > bd)
                {
                    bd = dmin;
                    best = s;
                }
            }
            seeds.Add(best!);
        }
        var groups = seeds.Select(_ => new List<Site>()).ToList();
        foreach (var s in own)
        {
            int bi = 0;
            double bd = double.PositiveInfinity;
            for (int i = 0; i < seeds.Count; i++)
            {
                double d = JsMath.Hypot(seeds[i].X - s.X, seeds[i].Y - s.Y);
                if (d < bd)
                {
                    bd = d;
                    bi = i;
                }
            }
            groups[bi].Add(s);
        }
        double treasury = f.Treasury;
        var made = new List<Faction>();
        var parts = new List<Part>();
        for (int i = 0; i < groups.Count; i++)
        {
            var grp = groups[i];
            if (grp.Count == 0) continue;
            var cap = grp[0];
            foreach (var s in grp) cap = s.Pop > cap.Pop ? s : cap;
            if (i == 0)
            {
                f.Capital = cap.Id;
                f.Cohesion = 55;
                f.Treasury = treasury * grp.Count / own.Count;
                made.Add(f);
                parts.Add(new(f, grp.Select(x => x.Id).ToHashSet()));
                continue;
            }
            var g = CreateFaction(w, new FactionSpec
            {
                SiteId = cap.Id, Parent = f.Id, Treasury = treasury * grp.Count / own.Count, Cohesion = 60, Origin = "successor", ParentName = f.Name,
                Direction = Names.Compass(seeds[0].X, seeds[0].Y, seeds[i].X, seeds[i].Y), InitMembers = false,
            });
            foreach (var s in grp) s.Owner = g.Id;
            made.Add(g);
            parts.Add(new(g, grp.Select(x => x.Id).ToHashSet()));
        }
        Reindex(w);
        Hierarchy.DistributeMembers(w, f, parts, capital: oldCapital);
        Log(w, "collapse", $"{f.Name} collapsed into {N(made.Count)} successor states: {string.Join(", ", made.Select(m => m.Name))}", new(Faction: f.Id));
        foreach (var m in made)
        {
            if (m.Id != f.Id && w.Chronicle.TryGet(m.Id, out var c)) c.Events.Add(w.Events[^1]);
        }
        Reindex(w);
        for (int i = 0; i < made.Count; i++)
        {
            for (int j = i + 1; j < made.Count; j++)
            {
                double r = w.Rng.Next();
                if (r < 0.35) DeclareWar(w, made[i].Id, made[j].Id, civil: true);
                else if (r < 0.55) FormAlliance(w, made[i].Id, made[j].Id);
                else w.Truces[Key(made[i].Id, made[j].Id)] = w.Tick + 30;
            }
        }
    }

    static void DropWarsAndAlliances(World w, Faction f)
    {
        foreach (var k in w.Wars.Keys.ToList())
        {
            var x = w.Wars.Get(k)!;
            if (x.A == f.Id || x.B == f.Id) w.Wars.Delete(k);
        }
        foreach (var k in w.Alliances.ToList())
        {
            var (p, q) = Pair(k);
            if (p == f.Id || q == f.Id) w.Alliances.Delete(k);
        }
    }

    static void Cleanup(World w)
    {
        Reindex(w);
        foreach (var f in w.Factions.Values.ToList())
        {
            var own = SitesOf(w, f);
            if (own.Count > 0)
            {
                if (w.Sites[f.Capital].Owner != f.Id)
                {
                    var m = own[0];
                    foreach (var s in own) m = s.Pop > m.Pop ? s : m;
                    f.Capital = m.Id;
                }
                continue;
            }
            // Extinct: remnants become wandering bands, restarting the cycle
            w.Factions.Delete(f.Id);
            DropWarsAndAlliances(w, f);
            if (w.Chronicle.TryGet(f.Id, out var c))
            {
                c.Died = w.Tick;
                c.Cause = "destroyed";
            }
            if (f.Bot) (w.BotQueue ??= []).Add(w.Tick + 40);
            DropFactionLinks(w, f);
            Log(w, "extinct", $"{f.Name} was wiped from the map after {N(w.Tick - f.Born)} days (peak {N(f.PeakSites)} places)", new(Faction: f.Id));
            double survivors = Math.Floor(f.Treasury > 0 ? 4.0 + w.Rng.Int(6) : 0);
            if (survivors >= 4)
            {
                var q = SpawnSquad(w, survivors);
                if (q is not null) q.Born = w.Tick;
            }
        }
        // Dissolve hopelessly weak, cut-off micro-states back into bands
        foreach (var f in w.Factions.Values.ToList())
        {
            if (!f.Ai) continue;
            var own = SitesOf(w, f);
            if (own.Count == 1 && own[0].Pop < 6 && f.Treasury < 0)
            {
                own[0].Owner = null;
                own[0].Garrison = 0;
                if (w.Chronicle.TryGet(f.Id, out var c))
                {
                    c.Died = w.Tick;
                    c.Cause = "dissolved";
                }
                Log(w, "dissolved", $"{f.Name} dissolved as its last settlement starved", new(Faction: f.Id));
                w.Factions.Delete(f.Id);
                DropWarsAndAlliances(w, f);
                DropFactionLinks(w, f);
            }
        }
        Reindex(w);
    }

    // ───────────── Disasters free up land so new bands can settle ─────────────

    static readonly string[] DisasterKinds = ["plague", "famine", "drought"];

    static void StepDisasters(World w)
    {
        foreach (var f in w.Factions.Values) f.Momentum *= 0.98;
        if (w.Tick % 20 != 0 || !w.Rng.Chance(0.5)) return;

        string kind = w.Rng.Pick(DisasterKinds);
        int centre = w.Rng.Pick(w.Sites).Id;
        var region = new JsSet<int>([centre]);
        var frontier = new List<int> { centre };
        for (int d = 0; d < 2; d++)
        {
            var next = new List<int>();
            foreach (int c in frontier)
            {
                foreach (int n in w.Sites[c].Neighbors)
                {
                    if (region.Has(n)) continue;
                    region.Add(n);
                    next.Add(n);
                }
            }
            frontier = next;
        }
        int freed = 0;
        foreach (int id in region)
        {
            var s = w.Sites[id];
            s.Pop *= 0.55;
            s.Garrison *= 0.7;
            bool isCap = s.Owner is int o && w.Factions.Get(o)?.Capital == id;
            if (s.Owner is not null && !isCap && s.Pop < 9)
            {
                s.Owner = null;
                s.Garrison = 0;
                foreach (var k in s.Buildings.Keys.ToList()) s.Buildings[k] = Math.Floor(s.Buildings[k] / 2);
                freed++;
            }
        }
        Log(w, "disaster", $"A {kind} struck near {SN(w, centre)} ({N(region.Size)} places hit, {N(freed)} abandoned)", new(Site: centre));
    }

    // ═════════════ Features: trade routes, bounties, espionage, offline protection ═════════════

    /// <summary>
    /// A sleeping player's nation, under protection.
    /// </summary>
    public static bool Shielded(Faction f) => f.Kind == "player" && !f.Online;

    public static bool SetPlayerOnline(World w, int factionId, bool online)
    {
        var f = w.Factions.Get(factionId);
        if (f is null || f.Kind != "player" || f.Online == online) return false;

        f.Online = online;
        if (!online) f.OfflineLosses = 0;
        Log(w, "presence", online
            ? $"{f.Leader} of {f.Name} woke and returned to the wasteland"
            : $"{f.Leader} of {f.Name} went to sleep in their bed; {f.Name} is under protection", new(Faction: f.Id));
        return true;
    }

    static void StepPresence(World w)
    {
        foreach (var f in w.Factions.Values.ToList())
        {
            if (!f.Bot) continue; // scripted players come and go like real ones; humans call SetPlayerOnline
            if (f.Online ? w.Rng.Chance(0.004) : w.Rng.Chance(0.01)) SetPlayerOnline(w, f.Id, !f.Online);
        }
        w.OnlinePlayers = w.Factions.Values.Count(f => f.Kind == "player" && f.Online);
        // Fewer players online: a busier NPC world, so empty servers do not freeze; many players: calmer NPCs.
        w.Activity = Clamp(1.3 - 0.04 * w.OnlinePlayers, 0.6, 1.3);
    }

    public static bool RecruitSpy(World w, Faction f, int targetId)
    {
        var g = w.Factions.Get(targetId);
        if (g is null || g.Id == f.Id || f.Treasury < 25) return false;

        f.Treasury -= 25;
        double before = Or0(f.Spies[targetId]);
        f.Spies[targetId] = Math.Min(1, before + 0.25);
        f.SpyLog ??= new JsIdObject<double>();
        if (before == 0 && w.Tick - (f.SpyLog.TryGet(targetId, out double last) ? last : -999) > 150)
        {
            f.SpyLog[targetId] = w.Tick;
            Log(w, "spy", $"{f.Name} planted agents in {g.Name}", new(A: f.Id, B: g.Id));
        }
        if (w.Rng.Chance(0.1))
        {
            f.Treasury -= 10;
            f.Spies[targetId] = Math.Max(0, f.Spies[targetId] - 0.25);
            g.Grudge[f.Id] = Or0(g.Grudge[f.Id]) + 1;
            Log(w, "spy_caught", $"{g.Name} caught {f.Name}'s agents at court and holds a grudge", new(A: g.Id, B: f.Id));
        }
        return true;
    }

    /// <summary>
    /// What faction f believes about g's strength: exact with a full spy network, up to ±50 % with none.
    /// </summary>
    public static double EstPower(World w, Faction f, Faction g)
    {
        double real = PowerOf(w, g);
        double lvl = Or0(f.Spies[g.Id]);
        double err = 0.5 * (1 - lvl);
        return err == 0 ? real : real * (1 + w.Rng.Range(-err, err));
    }

    static void StepIntel(World w)
    {
        foreach (var f in w.Factions.Values)
        {
            foreach (var (id, v) in f.Spies)
            {
                double nv = v * 0.997;
                if (nv < 0.02 || !w.Factions.Has(id)) f.Spies.Delete(id);
                else f.Spies[id] = nv;
            }
            foreach (var (id, v) in f.Grudge)
            {
                double nv = v * 0.995;
                if (nv < 0.05 || !w.Factions.Has(id)) f.Grudge.Delete(id);
                else f.Grudge[id] = nv;
            }
        }
    }

    // ── Trade routes and caravans ──

    static List<int>? RoutePath(World w, int a, int b)
    {
        var fa = w.Factions.Get(a)!;
        var fb = w.Factions.Get(b)!;
        bool Ok(Site s) => s.Owner is not int o || o == a || o == b || (!AtWar(w, o, a) && !AtWar(w, o, b));
        int from = fa.Capital, to = fb.Capital;
        var prev = new Dictionary<int, int?> { [from] = null };
        var q = new Queue<int>();
        q.Enqueue(from);
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            if (c == to) break;
            foreach (int n in w.Sites[c].Neighbors)
            {
                if (prev.ContainsKey(n) || !Ok(w.Sites[n])) continue;
                prev[n] = c;
                q.Enqueue(n);
            }
        }
        if (!prev.ContainsKey(to)) return null;

        var path = new List<int>();
        for (int? c = to; c is int i; c = prev[i]) path.Insert(0, i);
        return path.Count <= 11 ? path : null;
    }

    static List<TradeRoute> RoutesOf(World w, int id) => [.. w.Routes.Values.Where(r => r.A == id || r.B == id)];

    public static TradeRoute? EstablishRoute(World w, int a, int b)
    {
        var fa = w.Factions.Get(a);
        var fb = w.Factions.Get(b);
        if (fa is null || fb is null || a == b || AtWar(w, a, b) || w.Routes.Has(Key(a, b)) || fa.Treasury < 30) return null;
        if (RoutesOf(w, a).Count >= 3 || RoutesOf(w, b).Count >= 3) return null;

        var path = RoutePath(w, a, b);
        if (path is null) return null;

        fa.Treasury -= 30;
        var r = new TradeRoute { A = Math.Min(a, b), B = Math.Max(a, b), Path = path, Since = w.Tick };
        w.Routes.Set(Key(a, b), r);
        Log(w, "trade", $"{fa.Name} and {fb.Name} opened a caravan route from {SN(w, path[0])} to {SN(w, path[^1])} ({N(path.Count - 1)} days' travel)", new(A: a, B: b));
        return r;
    }

    public static bool GuardRoute(World w, int a, int b, bool on = true)
    {
        if (!w.Routes.TryGet(Key(a, b), out var r)) return false;

        r.Guard = on;
        return true;
    }

    static void CutRoute(World w, TradeRoute r, string why)
    {
        w.Routes.Delete(Key(r.A, r.B));
        Log(w, "route_cut", $"The caravan route between {FactionName(w, r.A)} and {FactionName(w, r.B)} was cut ({why})", new(A: r.A, B: r.B));
    }

    static void StepTrade(World w)
    {
        foreach (var r in w.Routes.Values.ToList())
        {
            var fa = w.Factions.Get(r.A);
            var fb = w.Factions.Get(r.B);
            if (fa is null || fb is null)
            {
                w.Routes.Delete(Key(r.A, r.B));
                continue;
            }
            if (AtWar(w, r.A, r.B))
            {
                CutRoute(w, r, "war");
                continue;
            }
            var ca = w.Sites[fa.Capital];
            var cb = w.Sites[fb.Capital];
            double value = Math.Sqrt(ca.Pop * cb.Pop) * 0.012 + 0.8 * (ca.Buildings["market"] + cb.Buildings["market"]);
            fa.Treasury += value * Archetypes[fa.Archetype].Income * Hierarchy.GetMods(fa).Merchant;
            fb.Treasury += value * Archetypes[fb.Archetype].Income * Hierarchy.GetMods(fb).Merchant;
            fa.Cohesion = Math.Min(100, fa.Cohesion + 0.05);
            fb.Cohesion = Math.Min(100, fb.Cohesion + 0.05);
            r.Volume += value;
            if (r.Guard) fa.Treasury -= 0.4; // caravan guards cost upkeep, paid by the founder
            if (w.Tick % 60 == 0 && w.Rng.Chance(0.4))
            {
                r.Caravans++;
                Log(w, "trade", $"A caravan of {fa.Name} and {fb.Name} arrived safely from {SN(w, r.Path[0])} to {SN(w, r.Path[^1])}", new(A: r.A, B: r.B));
            }
            // Raiders: enemies holding ground on the road, and bandits in unclaimed country.
            foreach (int sid in r.Path)
            {
                var s = w.Sites[sid];
                bool hostile = s.Owner is int o && o != r.A && o != r.B && (AtWar(w, o, r.A) || AtWar(w, o, r.B));
                double p = (hostile ? 0.04 : s.Owner is null ? 0.008 : 0) * (r.Guard || Hierarchy.GetMods(fa).Guards >= 1 ? 0.3 : 1);
                if (p != 0 && !double.IsNaN(p) && w.Rng.Chance(p))
                {
                    double loot = 8 + r.Volume * 0.02;
                    fa.Treasury = Math.Max(0, fa.Treasury - loot / 2);
                    fb.Treasury = Math.Max(0, fb.Treasury - loot / 2);
                    var thief = hostile ? w.Factions.Get(s.Owner!.Value) : null;
                    if (thief is not null) thief.Treasury += loot;
                    r.Raided++;
                    Log(w, "raid", $"{(thief is not null ? thief.Name : "Bandits")} raided a caravan of {fa.Name} and {fb.Name} near {SN(w, sid)}, taking {N(JsMath.Round(loot))} gold",
                        new(A: r.A, B: r.B, Faction: thief?.Id));
                    if (r.Raided >= 3 && !r.Guard) CutRoute(w, r, "too many raids");
                    break;
                }
            }
        }
    }

    // ── Bounties and hunters ──

    public static Bounty? PlaceBounty(World w, int issuerId, int targetId, double amount)
    {
        var f = w.Factions.Get(issuerId);
        var t = w.Factions.Get(targetId);
        amount = Math.Floor(amount);
        if (f is null || t is null || issuerId == targetId || amount < 20 || f.Treasury < amount) return null; // NaN passes, as in JavaScript
        if (w.Bounties.Any(b => b.Issuer == issuerId && b.Target == targetId)) return null;

        f.Treasury -= amount; // held in escrow until claimed or expired
        var bounty = new Bounty { Id = w.NextBountyId++, Issuer = issuerId, Target = targetId, Amount = amount, Placed = w.Tick, Expires = w.Tick + 300 };
        w.Bounties.Add(bounty);
        Log(w, "bounty_placed", $"{f.Name} posted a bounty of {N(amount)} gold on {t.Leader} of {t.Name}", new(A: issuerId, B: targetId));
        return bounty;
    }

    static void StepBounties(World w)
    {
        foreach (var b in w.Bounties.ToList())
        {
            var issuer = w.Factions.Get(b.Issuer);
            var target = w.Factions.Get(b.Target);
            void Drop() => w.Bounties.SpliceOut(b);
            if (target is null)
            {
                if (issuer is not null) issuer.Treasury += b.Amount * 0.7;
                Drop();
                continue;
            }
            if (w.Tick >= b.Expires)
            {
                if (issuer is not null) issuer.Treasury += b.Amount * 0.5;
                Log(w, "bounty_expired", $"The bounty on {target.Leader} of {target.Name} expired unclaimed", new(A: b.Issuer, B: b.Target));
                Drop();
                continue;
            }
            double guard = target.Capital >= 0 && target.Capital < w.Sites.Count ? w.Sites[target.Capital].Garrison : 0;
            double p = Math.Min(0.05, 0.006 * (b.Amount / 50)) * (1 + 0.04 * w.Squads.Size) / (1 + guard / 25);
            if (!w.Rng.Chance(p)) continue;
            var hunters = w.Squads.Values.ToList();
            var squad = hunters.Count > 0 ? w.Rng.Pick(hunters) : null;
            if (squad is not null) squad.Size += Math.Max(1, Math.Floor(b.Amount / 40)); // paid hunters recruit more of their kind
            string old = target.Leader;
            if (target.Kind != "player") Hierarchy.SucceedRuler(w, target); // the strongest officer takes command
            if (target.Kind == "player")
            {
                Log(w, "bounty_claimed", $"{(squad is not null ? "A hunting party" : "A lone hunter")} collected {N(b.Amount)} gold for {old} of {target.Name}, who respawned at their bed",
                    new(A: b.Issuer, B: b.Target));
            }
            else
            {
                target.Cohesion -= 12;
                target.Momentum = 0;
                Log(w, "bounty_claimed", $"{(squad is not null ? "A hunting party" : "A lone hunter")} collected {N(b.Amount)} gold for the head of {old} of {target.Name}; {target.Leader} took command",
                    new(A: b.Issuer, B: b.Target));
            }
            Drop();
        }
    }

    // ── AI use of the new systems ──

    static void AiExtras(World w, Faction f, List<Faction> nb)
    {
        var arch = Archetypes[f.Archetype];
        // Open trade with peaceful neighbours (builders and opportunists love it, warmongers rarely bother).
        if (RoutesOf(w, f.Id).Count < 2 && f.Treasury > 80 && w.Rng.Chance(f.Archetype == "warmonger" ? 0.02 : 0.12))
        {
            var cands = nb.Where(g => !AtWar(w, f.Id, g.Id) && !w.Routes.Has(Key(f.Id, g.Id))).ToList().SortJs((x, y) => PopOf(w, y) - PopOf(w, x));
            foreach (var g in cands)
            {
                if (EstablishRoute(w, f.Id, g.Id) is not null) break;
            }
        }
        // The founder of a route (lower id) pays for caravan guards once it is rich enough.
        if (f.Treasury > 220)
        {
            foreach (var r in RoutesOf(w, f.Id))
            {
                if (r.A == f.Id && !r.Guard && w.Rng.Chance(0.2)) r.Guard = true;
            }
        }
        // Bounties on the leaders of enemies we are fighting.
        if (f.Treasury > 150 && w.Rng.Chance(0.03))
        {
            foreach (var war in WarsOf(w, f))
            {
                int o = war.A == f.Id ? war.B : war.A;
                if (PlaceBounty(w, f.Id, o, 40 + w.Rng.Int(61)) is not null) break;
            }
        }
        // Intelligence on the neighbours we might fight or fear.
        if (f.Treasury > 120 && w.Rng.Chance(arch.Aggr > 1 ? 0.25 : 0.12))
        {
            var t = nb.Where(g => Or0(f.Spies[g.Id]) < 0.6).ToList();
            if (t.Count > 0) RecruitSpy(w, f, w.Rng.Pick(t).Id);
        }
    }

    static void DropFactionLinks(World w, Faction f)
    {
        foreach (var a in Armies.ArmiesOf(w, f.Id)) w.Armies.Delete(a.Id);
        // Bounties on a dead target are refunded at once (70 %); bounties it had posted simply lapse.
        foreach (var b in w.Bounties.ToList())
        {
            if (b.Target == f.Id)
            {
                var iss = w.Factions.Get(b.Issuer);
                if (iss is not null) iss.Treasury += b.Amount * 0.7;
                w.Bounties.SpliceOut(b);
            }
            else if (b.Issuer == f.Id)
            {
                w.Bounties.SpliceOut(b);
            }
        }
        w.Vassals.Delete(f.Id);
        foreach (var (vid, v) in w.Vassals.ToList())
        {
            if (v.Lord == f.Id) w.Vassals.Delete(vid);
        }
        foreach (var r in w.Routes.Values.ToList())
        {
            if (r.A == f.Id || r.B == f.Id) w.Routes.Delete(Key(r.A, r.B));
        }
    }

    // ───────────── Tick ─────────────

    public static void Step(World w)
    {
        w.Tick++;
        if (w.BySite is null) Reindex(w);
        StepSquads(w);
        StepBots(w);
        StepPresence(w);
        Hierarchy.StepHierarchy(w);
        StepEconomy(w);
        Empires.StepEmpires(w);
        Colonies.StepColonies(w);
        Cities.StepCities(w);
        HorseRules.StepHorses(w);
        Intrigue.StepIntrigue(w);
        Spies.StepSpies(w);
        StepTrade(w);
        Trade.StepCaravans(w);
        StepVassals(w);
        StepIntel(w);
        StepAI(w);
        Units.StepCommanders(w);
        Armies.StepArmies(w);
        StepBounties(w);
        StepCombat(w);
        StepDisasters(w);
        Cleanup(w);
        StepCohesion(w);
        Cleanup(w);
        WarTables.Sweep(w);
        if (w.Tick % 25 == 0) w.History.Add(Summarize(w));
    }

    public static Summary Summarize(World w)
    {
        var facs = w.Factions.Values.Select(f => (F: f, N: SitesOf(w, f).Count)).ToList().SortJs((a, b) => b.N - a.N);
        return new Summary(
            w.Tick,
            w.Factions.Size,
            w.Sites.Count(s => s.Owner is not null),
            w.Sites.Count,
            w.Squads.Size,
            w.Wars.Size,
            w.Alliances.Size,
            w.Sites.Count(s => s.Tier == 4),
            w.Sites.Count(s => s.Tier == 3),
            facs.Count > 0 ? $"{facs[0].F.Name} ({RankOf(facs[0].N)}, {N(facs[0].N)})" : "-",
            facs.Count > 0 ? facs[0].N : 0);
    }

    public static World Run(World w, int ticks)
    {
        for (int i = 0; i < ticks; i++) Step(w);
        return w;
    }
}
