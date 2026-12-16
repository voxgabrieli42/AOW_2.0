using System.Text.Json;
using System.Text.Json.Nodes;
using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// A piece of equipment an army may take along: its price, how many an army of a size may take, whether the price is per man, and the
/// strength of a beast.
/// </summary>
public sealed record KitKind(double Price, Func<double, double> Most, bool PerMan = false, double Power = 0);

/// <summary>
/// What an army's equipment does in a fight.
/// </summary>
public sealed record KitEffects(double Attack, double Works, double Toll, double Fear, double Wounded, double Heal);

/// <summary>
/// Battles as events (strategic-server/src/battle.js, docs/BATTLES.md): who fights over which place, the parley and the minutes for orders
/// before the fight, duels and whether their terms are kept, war cries, fear and the law that punishes it, the equipment an army took
/// along, the dead by cause, the named wounded and fallen, the wounded who recover at home, and how a battle ends. The blows themselves
/// are still those of armies.js; this module decides when they fall and what follows them.
/// </summary>
public static class Battles
{
    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    static double R1(double v) => JsMath.Round(v * 10) / 10;

    // ── what an army takes along (chosen when it is raised) ──

    public static readonly JsMap<string, KitKind> Kit = Make(
        ("ladders", new KitKind(3, n => Math.Ceiling(n / 4))), // to climb walls
        ("trebuchets", new KitKind(60, _ => 4)), // built from scrap, against walls and forts
        ("fire_arrows", new KitKind(0.5, _ => 1, PerMan: true)), // a stock for the archers; burns too
        ("medicine", new KitKind(0.4, _ => 1, PerMan: true)), // medics and bandages: more wounded live
        ("dogs", new KitKind(8, n => Math.Floor(n / 5), Power: 1)),
        ("bulls", new KitKind(25, n => Math.Floor(n / 15), Power: 4)),
        ("elephants", new KitKind(120, n => Math.Floor(n / 40), Power: 12)));

    static readonly string[] Beasts = ["dogs", "bulls", "elephants"];

    static JsMap<string, T> Make<T>(params (string Key, T Value)[] entries)
    {
        var map = new JsMap<string, T>();
        foreach (var (k, v) in entries) map.Set(k, v);
        return map;
    }

    /// <summary>
    /// Checks the equipment a player asked for: the kit (null for none) and what it costs, or an error.
    /// </summary>
    public static (JsMap<string, double>? Kit, double Cost, string? Err) CleanKit(JsonNode? raw, double troops)
    {
        if (raw is null) return (null, 0, null);
        List<KeyValuePair<string, JsonNode?>> entries;
        if (raw is JsonObject obj) entries = JsObjectOrder(obj);
        else if (raw is JsonArray arr) entries = [.. arr.Select((v, i) => new KeyValuePair<string, JsonNode?>(JsNumber.ToString(i), v))];
        else return (null, 0, "the equipment must be a list of things and amounts");
        var kit = new JsMap<string, double>();
        double cost = 0;
        foreach (var (k, v) in entries)
        {
            if (!Kit.TryGet(k, out var d)) return (null, 0, $"unknown equipment: {(k.Length > 20 ? k[..20] : k)}");
            bool isBool = v is JsonValue jv && jv.GetValueKind() is JsonValueKind.True or JsonValueKind.False;
            double n = d.Most(troops) == 1 && isBool ? (v!.GetValue<bool>() ? 1 : 0) : Math.Floor(JsValue.ToNumber(v));
            if (!double.IsFinite(n) || n < 0) return (null, 0, $"bad amount of {k}");
            if (n == 0) continue;
            if (n > d.Most(troops)) return (null, 0, $"an army of {N(Math.Floor(troops))} can take at most {N(d.Most(troops))} {ReplaceFirst(k, "_", " ")}");
            kit.Set(k, n);
            cost += d.PerMan ? d.Price * troops : d.Price * n;
        }
        return (kit.Size > 0 ? kit : null, Math.Ceiling(cost), null);
    }

    static string ReplaceFirst(string s, string a, string b)
    {
        int i = s.IndexOf(a, StringComparison.Ordinal);
        return i < 0 ? s : s[..i] + b + s[(i + a.Length)..];
    }

    /// <summary>
    /// The keys of a JSON object in the order JavaScript gives them: integer keys ascending, then the others as written.
    /// </summary>
    static List<KeyValuePair<string, JsonNode?>> JsObjectOrder(JsonObject obj)
    {
        static bool IsIndex(string k) => k.Length > 0 && k.All(char.IsAsciiDigit) && (k == "0" || k[0] != '0') && ulong.TryParse(k, out ulong v) && v < uint.MaxValue;
        var all = obj.ToList();
        return [.. all.Where(e => IsIndex(e.Key)).OrderBy(e => ulong.Parse(e.Key)), .. all.Where(e => !IsIndex(e.Key))];
    }

    /// <summary>
    /// What the equipment does. Without any it changes nothing, so battles without it are the same as before. Beasts charge best on open
    /// ground.
    /// </summary>
    public static KitEffects KitEffect(Army army, Ground? ground = null)
    {
        ground ??= Ground.Plains;
        var k = army.Kit;
        if (k is null) return new KitEffects(1, 0, 1, 1, 0.4, 1);

        double n = Math.Max(1, army.Troops), beasts = 0;
        foreach (var b in Beasts) beasts += Or0(k[b]) * Kit[b].Power;
        beasts = ground.Beasts * beasts;
        double attack = (Or0(k["fire_arrows"]) != 0 ? 1.12 : 1) * (1 + Math.Min(0.4, beasts / n));
        double ladders = Math.Min(1, (Or0(k["ladders"]) * 4) / n);
        double works = Math.Min(0.5, 0.12 * Or0(k["trebuchets"]) + 0.25 * ladders), toll = 1 - 0.5 * ladders;
        double fear = 1 + Math.Min(0.6, (beasts / n) * 2); // beasts frighten the other side
        bool medicine = Or0(k["medicine"]) != 0;
        return new KitEffects(attack, works, toll, fear, medicine ? 0.5 : 0.4, medicine ? 1.5 : 1);
    }

    /// <summary>
    /// Beasts and ladders are lost with the men.
    /// </summary>
    public static void WearKit(Army army, double before)
    {
        if (army.Kit is not { } kit || before <= 0) return;

        double left = Math.Max(0, army.Troops / before);
        foreach (var b in (string[])["dogs", "bulls", "elephants", "ladders"])
        {
            if (Or0(kit[b]) != 0) kit[b] = Math.Floor(kit[b] * left + 0.5);
        }
    }

    // ── fear, and the law that answers it ──

    public static readonly string[] PanicLaws = ["forgive", "fine", "expel", "execute"];

    static readonly Dictionary<string, string> PanicLaw = new() { ["warmonger"] = "execute", ["builder"] = "fine", ["opportunist"] = "forgive" };

    public static string PanicLawOf(Faction f) => f.PanicLaw ?? PanicLaw.GetValueOrDefault(f.Archetype) ?? "fine";

    /// <summary>
    /// The chance that a beaten side keeps a duel's terms.
    /// </summary>
    static readonly Dictionary<string, double> Honour = new() { ["builder"] = 0.95, ["warmonger"] = 0.85, ["opportunist"] = 0.4 };

    /// <summary>
    /// 0 to 1: how fierce and famous a fighter is.
    /// </summary>
    static double LegendOf(Member? m) => m is not null ? Clamp((m.Skill - 0.8) / 0.2, 0, 1) : 0;

    static readonly string[] Horses = ["Red Hare", "Shadow Runner", "Dilu", "Jueying", "Ash Wind", "Iron Hoof", "Night Lantern", "Swift Cloud", "Dust Dragon", "White Dew"];

    public static readonly string[] Causes = ["cut", "blunt", "arrow", "fire", "fall", "fright", "executed", "wounds", "drowned"];

    // ── the battle ──

    static JsMap<int, Battle> Open(World w)
    {
        w.Battles ??= new JsMap<int, Battle>();
        if (Or0(w.NextBattleId ?? 0) == 0) w.NextBattleId = 1;
        return w.Battles;
    }

    public static Battle? BattleAt(World w, int site) => Open(w).Values.FirstOrDefault(b => b.Site == site && b.Result is null);

    public static int SideOf(Battle b, int fid) => b.Sides.FindIndex(s => s.Faction == fid);

    /// <summary>
    /// The battles a nation fights in (all of them for null), the newest first, at most twenty (battle.js <c>battlesShown</c>).
    /// </summary>
    public static List<Battle> BattlesShown(World w, int? faction = null) =>
        [.. Open(w).Values.Where(b => faction is not int f || b.Sides.Any(s => s.Faction == f)).ToList().SortJs((x, y) => y.Start - x.Start).Take(20)];

    internal static List<Army> ArmiesIn(World w, Battle b, int i) =>
        [.. b.Sides[i].Armies.Select(id => w.Armies.Get(id)).Where(a => a is not null && a.Site == b.Site && a.Mission != "return").Select(a => a!)];

    static Member? LeaderOf(World w, Battle b, int i)
    {
        var a = ArmiesIn(w, b, i).SortJs((x, y) => y.Troops - x.Troops).FirstOrDefault();
        var f = w.Factions.Get(b.Sides[i].Faction);
        return a is not null && f is not null && a.General is not null ? Hierarchy.MemberOf(f, a.General) : null;
    }

    static bool PlayerSide(World w, Battle b, int i)
    {
        var f = w.Factions.Get(b.Sides[i].Faction);
        return f is not null && (!f.Ai || ArmiesIn(w, b, i).Any(a => (a.General is not null ? Hierarchy.MemberOf(f, a.General) : null)?.Kind == "player"));
    }

    static void Note(World w, Battle b, string text)
    {
        b.Notes.Add(new BattleNote(w.Tick, text));
        if (b.Notes.Count > 60) b.Notes.RemoveRange(0, b.Notes.Count - 60);
    }

    static BattleSide NewSide(int faction)
    {
        var dead = new JsMap<string, double>();
        foreach (var c in Causes) dead.Set(c, 0);
        return new BattleSide { Faction = faction, Dead = dead };
    }

    /// <summary>
    /// Called when armies meet at a place, or an army besieges it. Returns the battle, made if needed.
    /// </summary>
    public static Battle JoinBattle(World w, Army army, int otherFaction)
    {
        var b = BattleAt(w, army.Site);
        var site = w.Sites[army.Site];
        if (b is null)
        {
            int attacker = army.Faction != site.Owner ? army.Faction : otherFaction, defender = attacker == army.Faction ? otherFaction : army.Faction;
            int id = w.NextBattleId!.Value;
            w.NextBattleId = id + 1;
            b = new Battle { Id = id, Site = army.Site, Start = w.Tick, Sides = [NewSide(attacker), NewSide(defender)], Stage = "fight", Until = w.Tick };
            Open(w).Set(b.Id, b);
        }
        int i = SideOf(b, army.Faction);
        if (i < 0) return b; // a third nation's army waits its turn
        if (!b.Sides[i].Armies.Contains(army.Id)) b.Sides[i].Armies.Add(army.Id);
        return b;
    }

    /// <summary>
    /// Once both sides of a new battle have joined. A siege starts at once: its army has had the march to prepare.
    /// </summary>
    public static Battle Ready(World w, Battle b, bool siege = false)
    {
        if (b.Begun != true) Begin(w, b, siege);
        return b;
    }

    public static bool Fighting(Battle? b) => b is null || b.Stage == "fight";

    /// <summary>
    /// The day a battle starts: who leads, the parley when both sides have a leader, and minutes for the orders when a player commands.
    /// </summary>
    static void Begin(World w, Battle b, bool siege)
    {
        b.Begun = true;
        var site = w.Sites[b.Site];
        Member?[] l = [LeaderOf(w, b, 0), LeaderOf(w, b, 1)];
        for (int i = 0; i < 2; i++)
        {
            var m = l[i];
            var f = w.Factions.Get(b.Sides[i].Faction);
            if (m is null || f is null) continue;
            b.Sides[i].Leader = new SideLeader { Id = m.Id, Name = m.Name, Rank = m.Rank, Player = m.Kind == "player", Legend = R1(LegendOf(m)) };
            if (m.Rank == "ruler")
            {
                if (string.IsNullOrEmpty(m.Horse)) m.Horse = w.Rng.Pick(Horses);
                double guard = 0;
                foreach (var x in ArmiesIn(w, b, i)) guard += Or0(x.Elite ?? 0);
                b.Sides[i].Leader!.Horse = m.Horse;
                b.Sides[i].Leader!.Umbrella = true;
                b.Sides[i].Leader!.Guard = JsMath.Round(guard);
            }
        }
        b.Orders = !siege && (PlayerSide(w, b, 0) || PlayerSide(w, b, 1)) ? 3 : 0; // days for a player to give orders
        if (!siege && l[0] is not null && l[1] is not null && b.Sides[1].Armies.Count > 0)
        {
            b.Stage = "parley";
            b.Until = w.Tick + 1;
            for (int i = 0; i < 2; i++)
            {
                foreach (var a in ArmiesIn(w, b, i)) a.Morale = Clamp(a.Morale + 3, 0, 100); // chants and the thump of weapons
            }
            Note(w, b, $"{l[0]!.Name} and {l[1]!.Name} rode out to speak before the lines; behind them the troops chanted and beat their weapons");
            Log(w, "parley", $"Before the battle of {site.Name}, {l[0]!.Name} and {l[1]!.Name} spoke between the lines", new(A: b.Sides[0].Faction, B: b.Sides[1].Faction, Site: b.Site));
            for (int i = 0; i < 2; i++)
            {
                // battle.js tests L[i].player, a field members do not have, so a player's leader may challenge here too
                if (b.Duel is null && l[i]!.Skill >= 0.7 && w.Rng.Chance(w.Factions.Get(b.Sides[i].Faction)?.Archetype == "warmonger" ? 0.5 : 0.25)) Challenge(w, b, i);
            }
        }
        else if (Or0(b.Orders ?? 0) != 0)
        {
            b.Stage = "orders";
            b.Until = w.Tick + b.Orders!.Value;
            b.Orders = 0;
        }
        Note(w, b, b.Stage == "fight" ? $"The fight for {site.Name} began at once" : $"The armies faced each other at {site.Name}");
        if (b.Stage == "fight") Opening(w, b);
    }

    /// <summary>
    /// The moment the fight begins: the duel agreed in the parley, and the war cries of the fiercest leaders.
    /// </summary>
    static void Opening(World w, Battle b)
    {
        FightDuel(w, b);
        for (int i = 0; i < 2; i++)
        {
            var m = LeaderOf(w, b, i);
            if (m is not null && LegendOf(m) > 0.25) Cry(w, b, i, m);
        }
    }

    static OrderResult Challenge(World w, Battle b, int i)
    {
        int j = 1 - i;
        var them = LeaderOf(w, b, j);
        var me = LeaderOf(w, b, i);
        if (me is null || them is null) return Fail("there is nobody to duel");
        b.Duel = new Duel { By = i, From = me.Id, To = them.Id, Answer = DuelAnswer.None, Day = w.Tick };
        Note(w, b, $"{me.Name} challenged {them.Name} to single combat: the army of whoever falls withdraws");
        if (them.Kind != "player") Answer(w, b, them.Skill >= 0.5 || w.Rng.Chance(0.3)); // a nation without a player answers at once
        return OrderResult.Success();
    }

    static void Answer(World w, Battle b, bool yes)
    {
        var d = b.Duel!;
        var f = w.Factions.Get(b.Sides[1 - d.By].Faction);
        var m = f is not null ? Hierarchy.MemberOf(f, d.To) : null;
        d.Answer = yes ? DuelAnswer.Yes : DuelAnswer.No;
        if (yes)
        {
            Note(w, b, $"{m?.Name ?? "The other side"} accepted");
        }
        else
        {
            Note(w, b, $"{m?.Name ?? "The other side"} refused; their own troops saw it");
            foreach (var a in ArmiesIn(w, b, 1 - d.By)) a.Morale = Clamp(a.Morale - 3, 0, 100);
        }
    }

    static void FightDuel(World w, Battle b)
    {
        var d = b.Duel;
        if (d is null || d.Answer is DuelAnswer.None or DuelAnswer.No) return;

        d.Answer = DuelAnswer.Fought;
        Faction?[] fs = [w.Factions.Get(b.Sides[d.By].Faction), w.Factions.Get(b.Sides[1 - d.By].Faction)];
        Member?[] ms = [Hierarchy.MemberOf(fs[0]!, d.From), Hierarchy.MemberOf(fs[1]!, d.To)];
        if (ms[0] is null || ms[1] is null) return;

        double Roll(Member m) => m.Skill + 0.15 * LegendOf(m) + w.Rng.Range(0, 0.5);
        double r0 = Roll(ms[0]!);
        int win = r0 >= Roll(ms[1]!) ? 0 : 1, lose = 1 - win, side = lose == 0 ? d.By : 1 - d.By;
        var loser = ms[lose]!;
        bool dies = loser.Kind != "player" && loser.Rank != "ruler" && w.Rng.Chance(0.6);
        d.Winner = ms[win]!.Id;
        d.Loser = loser.Id;
        d.Fate = dies ? "killed" : "maimed";
        FallenOf(w, b, side, loser, ["cut", "cut", "blunt"], dies ? "dead" : "maimed");
        if (dies) RemoveMember(w, fs[lose]!, loser);
        else loser.Skill = Math.Max(0.1, loser.Skill * 0.7);
        bool keeps = w.Rng.Chance(Honour.TryGetValue(fs[lose]!.Archetype, out double h) ? h : 0.8);
        string terms = keeps ? $"; {fs[lose]!.Name} withdrew as agreed" : $"; {fs[lose]!.Name} broke the terms and fought on";
        Log(w, "duel", $"At {SN(w, b.Site)}, {ms[win]!.Name} {(dies ? "killed" : "maimed")} {loser.Name} in single combat{terms}", new(A: fs[win]!.Id, B: fs[lose]!.Id, Site: b.Site));
        Note(w, b, $"{ms[win]!.Name} beat {loser.Name}, who was {d.Fate}");
        if (keeps)
        {
            d.Kept = true;
            foreach (var a in ArmiesIn(w, b, side)) Armies.RetreatArmy(w, a.Id);
            return;
        }
        d.Kept = false;
        fs[lose]!.Cohesion = Clamp(fs[lose]!.Cohesion - 8, 0, 100);
        foreach (var a in ArmiesIn(w, b, 1 - side)) a.Morale = Clamp(a.Morale + 5, 0, 100);
        if (w.Wars.TryGet(Key(fs[0]!.Id, fs[1]!.Id), out var war)) war.Score[fs[win]!.Id] += 3;
        Log(w, "terms_broken", $"{fs[lose]!.Name} broke the terms of the duel at {SN(w, b.Site)}", new(Faction: fs[lose]!.Id, Site: b.Site));
    }

    /// <summary>
    /// A war cry: once per battle, from a fierce general or when a commander orders it. The more legendary, the more it breaks the enemy.
    /// </summary>
    static bool Cry(World w, Battle b, int i, Member? m, bool ordered = false)
    {
        var s = b.Sides[i];
        if (s.Cried || m is null) return false;
        double hit = 2 + 6 * (ordered ? m.Skill : LegendOf(m)) + 4 * LegendOf(m);
        if (hit < 3) return false;

        s.Cried = true;
        s.CriedOn = w.Tick;
        foreach (var a in ArmiesIn(w, b, 1 - i)) a.Morale = Clamp(a.Morale - hit, 0, 100);
        Note(w, b, $"{m.Name} let out a war cry; the enemy lines wavered");
        if (LegendOf(m) > 0.5) Log(w, "war_cry", $"{m.Name}'s war cry shook the enemy at {SN(w, b.Site)}", new(Faction: s.Faction, Site: b.Site));
        return true;
    }

    // ── the wounded and the dead ──

    static readonly (string Cause, double Share)[] FieldMix = [("cut", 0.45), ("blunt", 0.2), ("arrow", 0.3), ("fall", 0.05)];

    static readonly (string Cause, double Share)[] SiegeMix = [("cut", 0.25), ("blunt", 0.2), ("arrow", 0.35), ("fall", 0.2)];

    static JsMap<string, double> CausesFor(World w, Battle b, Army? enemy, bool siege, bool stranger = false)
    {
        var g = Ground.Of(w.Sites[b.Site]);
        var m = new JsMap<string, double>();
        foreach (var (c, v) in siege ? SiegeMix : FieldMix) m.Set(c, v);
        if (Or0(enemy?.Kit?["fire_arrows"] ?? 0) != 0)
        {
            m["fire"] = 0.15 * g.Fire;
            m["arrow"] = m["arrow"] - 0.1;
        }
        if (Or0(enemy?.Kit?["trebuchets"] ?? 0) != 0 && !siege) m["blunt"] = m["blunt"] + 0.05;
        foreach (var (c, v) in stranger ? g.Mix.Concat(g.Lost) : g.Mix) m[c] = Math.Max(0, (m.TryGet(c, out double x) ? x : 0) + v);
        return m;
    }

    static string PickCause(World w, JsMap<string, double> mix)
    {
        double total = 0;
        foreach (var v in mix.Values) total += v;
        double r = w.Rng.Range(0, total);
        foreach (var (k, v) in mix)
        {
            if ((r -= v) <= 0) return k;
        }
        return "cut";
    }

    /// <summary>
    /// Men lost in a day: some wounded, the rest dead by cause. Named people serving there may be hurt, and fall after enough wounds.
    /// </summary>
    public static void Casualties(World w, Battle? b, Army army, double lost, Army? enemy, bool siege = false)
    {
        if (b is null || !(lost > 0)) return;
        int i = SideOf(b, army.Faction);
        if (i < 0) return;

        var s = b.Sides[i];
        var k = KitEffect(army);
        var mix = CausesFor(w, b, enemy, siege, army.Faction != w.Sites[b.Site].Owner);
        double sum = 0;
        foreach (var x in mix.Values) sum += x;
        double hurt = lost * k.Wounded;
        army.Wounded = Or0(army.Wounded ?? 0) + hurt;
        s.Wounded += hurt;
        foreach (var (c, v) in mix) s.Dead[c] = Or0(s.Dead[c]) + ((lost - hurt) * v) / sum; // || 0: battles saved before a cause existed
        var f = w.Factions.Get(army.Faction);
        double share = lost / Math.Max(1, army.Troops + lost);
        if (f is null) return;

        foreach (var m in PeopleIn(f, army))
        {
            if (!w.Rng.Chance(Math.Min(0.5, share * 1.5))) continue;
            var r = Record(w, b, i, m);
            r.Wounds.Add(new Wound(w.Tick, PickCause(w, mix)));
            if (r.Wounds.Count >= 3 || (r.Wounds.Count == 2 && w.Rng.Chance(0.3)))
            {
                if (m.Kind == "player" || m.Rank == "ruler") // a player or a ruler is carried off, to be revived
                {
                    r.State = "down";
                    r.Since = w.Tick;
                }
                else
                {
                    r.State = "dead";
                    r.Died = w.Tick;
                    r.Cause = r.Wounds[^1].Type;
                    RemoveMember(w, f, m);
                    Note(w, b, $"{m.Name} of {f.Name} fell ({r.Cause})");
                }
            }
        }
    }

    public static void GarrisonLoss(World w, Battle? b, double lost, Army? enemy)
    {
        if (b is null || !(lost > 0)) return;

        var s = b.Sides[1];
        var mix = CausesFor(w, b, enemy, true);
        double sum = 0;
        foreach (var x in mix.Values) sum += x;
        double hurt = lost * 0.3;
        s.Wounded += hurt;
        foreach (var (c, v) in mix) s.Dead[c] = Or0(s.Dead[c]) + ((lost - hurt) * v) / sum;
    }

    static List<Member> PeopleIn(Faction f, Army army)
    {
        var ids = new JsSet<int>();
        if (army.General is int g) ids.Add(g);
        foreach (var u in army.Units ?? [])
        {
            if (u.Leader?.Member is int lm) ids.Add(lm);
            foreach (int x in u.Men ?? []) ids.Add(x);
        }
        return [.. ids.Select(id => Hierarchy.MemberOf(f, id)).Where(m => m is not null).Select(m => m!)];
    }

    static Fallen Record(World w, Battle b, int i, Member m)
    {
        var r = b.Fallen.Find(x => x.Id == m.Id && x.Faction == b.Sides[i].Faction);
        if (r is null)
        {
            r = new Fallen { Id = m.Id, Name = m.Name, Faction = b.Sides[i].Faction, Player = m.Kind == "player", Rank = m.Rank, First = w.Tick, State = "wounded" };
            b.Fallen.Add(r);
        }
        return r;
    }

    static void FallenOf(World w, Battle b, int i, Member m, string[] types, string state)
    {
        var r = Record(w, b, i, m);
        foreach (var t in types) r.Wounds.Add(new Wound(w.Tick, t));
        r.State = state;
        if (state == "dead")
        {
            r.Died = w.Tick;
            r.Cause = types[^1];
        }
    }

    static void RemoveMember(World w, Faction f, Member m)
    {
        int at = f.Members.IndexOf(m);
        if (at >= 0) f.Members.RemoveAt(at);
        foreach (var a in w.Armies.Values)
        {
            if (a.Faction != f.Id) continue;
            if (a.General == m.Id) a.General = null;
            foreach (var u in a.Units ?? [])
            {
                if (u.Leader?.Member == m.Id) u.Leader = u.Leader with { Member = null, Name = m.Name };
                if (u.Men is not null) u.Men = [.. u.Men.Where(x => x != m.Id)];
            }
        }
    }

    static readonly Dictionary<string, string> Punished = new()
    {
        ["execute"] = "they were executed", ["expel"] = "they were expelled from the army", ["fine"] = "they were fined", ["forgive"] = "they were forgiven",
    };

    /// <summary>
    /// Fear, after the day's blows. Each unit may panic: for a day or two it obeys no order, and some of its men run. What happens to them
    /// is the nation's law. Rarely a recruit in a hopeless place dies of fright.
    /// </summary>
    static void Fear(World w, Battle b, int i)
    {
        var s = b.Sides[i];
        var f = w.Factions.Get(s.Faction);
        if (f is null) return;

        var g = Ground.Of(w.Sites[b.Site]);
        var enemy = ArmiesIn(w, b, 1 - i);
        double most = 1;
        foreach (var a in enemy) most = JsMath.Max(most, KitEffect(a, g).Fear);
        double scare = g.Fear * most * (b.Sides[1 - i].CriedOn == w.Tick ? 1.6 : 1);
        string law = PanicLawOf(f);
        foreach (var a in ArmiesIn(w, b, i))
        {
            double calm = a.Discipline > w.Tick ? 0.6 : 1;
            foreach (var u in Units.UnitsOf(a))
            {
                if ((u.Panic ?? 0) != 0 && u.Panic <= w.Tick) u.Panic = 0;
                if ((u.Panic ?? 0) != 0 || u.N < 1) continue;
                var t = Units.Trainings[Units.TrainOf(a, u)];
                double p = Math.Min(0.5, 0.03 * t.Fear * Math.Max(0.1, 1.3 - a.Morale / 100) * scare * calm);
                if (!w.Rng.Chance(p)) continue;
                u.Panic = w.Tick + (w.Rng.Chance(0.5) ? 2 : 1);
                s.Panics++;
                double ran = Math.Min(u.N - 0.5, u.N * w.Rng.Range(0.05, 0.2));
                u.N -= ran;
                a.Troops -= ran;
                Punish(w, b, s, f, a, ran, law);
                if (Units.TrainOf(a, u) == "recruit" && w.Rng.Chance(0.04) && u.N >= 2)
                {
                    u.N -= 1;
                    a.Troops -= 1;
                    s.Dead["fright"] = s.Dead["fright"] + 1;
                    string who = Names.PersonName(w.Rng);
                    Note(w, b, $"{who}, a recruit of {f.Name}, died of fright");
                    Log(w, "fright", $"{who}, a recruit of {f.Name}, died of fright at {SN(w, b.Site)}", new(Faction: f.Id, Site: b.Site));
                }
            }
        }
    }

    static void Punish(World w, Battle b, BattleSide s, Faction f, Army a, double men, string law)
    {
        s.Punished += men;
        var home = f.Capital >= 0 && f.Capital < w.Sites.Count ? w.Sites[f.Capital] : null;
        if (law == "execute")
        {
            s.Dead["executed"] = s.Dead["executed"] + men;
            a.Discipline = w.Tick + 10;
            a.Morale = Clamp(a.Morale - 1, 0, 100);
            f.Cohesion = Clamp(f.Cohesion - 0.3, 0, 100);
        }
        else if (law == "expel")
        {
            f.Cohesion = Clamp(f.Cohesion - 0.1, 0, 100);
        }
        else // half find their way home
        {
            if (home?.Owner == f.Id) home.Garrison += men * 0.5;
            if (law == "fine") f.Treasury += men;
        }
        if (men >= 3) Note(w, b, $"{N(JsMath.Round(men))} men of {f.Name} broke and ran; {Punished.GetValueOrDefault(law, "undefined")}");
    }

    // ── every day, after the armies have moved and fought ──

    public static void StepBattles(World w)
    {
        var battles = Open(w);
        foreach (var b in battles.Values)
        {
            if (b.Result is not null)
            {
                if (w.Tick - b.Result.Day > 120) battles.Delete(b.Id);
                continue;
            }
            var site = w.Sites[b.Site];
            List<Army>[] here = [ArmiesIn(w, b, 0), ArmiesIn(w, b, 1)];
            bool atk = here[0].Count > 0, def = here[1].Count > 0, held = site.Owner == b.Sides[1].Faction;
            if (!atk) // the attackers left or fell
            {
                End(w, b, def || held ? 1 : null, here);
                continue;
            }
            if (!def && !held) // nobody defends it any more; a place still held is a siege that goes on
            {
                End(w, b, 0, here);
                continue;
            }
            if (b.Stage != "fight")
            {
                if (w.Tick < b.Until) continue; // a stage lasts until the day it ends
                if (b.Stage == "parley" && Or0(b.Orders ?? 0) != 0)
                {
                    b.Stage = "orders";
                    b.Until = w.Tick + b.Orders!.Value;
                    b.Orders = 0;
                    Note(w, b, "The leaders went back to their lines to give their orders");
                    continue;
                }
                b.Stage = "fight";
                Note(w, b, "The fight began");
                Opening(w, b);
                continue;
            }
            double heat = Ground.Of(site).Heat; // strangers to the desert wilt in its heat
            if (Or0(heat) != 0)
            {
                for (int i = 0; i < 2; i++)
                {
                    foreach (var a in here[i])
                    {
                        if (a.Faction != site.Owner) a.Morale = Clamp(a.Morale - heat, 0, 100);
                    }
                }
            }
            for (int i = 0; i < 2; i++) Fear(w, b, i);
        }
        // The wounded: they slowly come back to the ranks at home, and some die of their wounds on the road.
        foreach (var a in w.Armies.Values)
        {
            if (Or0(a.Wounded ?? 0) == 0) continue;
            var f = w.Factions.Get(a.Faction);
            var s = w.Sites[a.Site];
            if (s.Owner == a.Faction)
            {
                double back = a.Wounded!.Value * 0.12 * KitEffect(a).Heal;
                a.Wounded -= back;
                a.Troops += back;
            }
            else
            {
                double lost = a.Wounded!.Value * (Or0(a.Kit?["medicine"] ?? 0) != 0 ? 0.01 : 0.025) * Ground.Of(s).Wounds;
                a.Wounded -= lost;
                var b = BattleAt(w, a.Site);
                int i = b is not null ? SideOf(b, a.Faction) : -1;
                if (i >= 0) b!.Sides[i].Dead["wounds"] = b.Sides[i].Dead["wounds"] + lost;
            }
            if (a.Wounded < 0.05) a.Wounded = 0;
            if (f is null) a.Wounded = 0;
        }
    }

    static void End(World w, Battle b, int? winner, List<Army>[] here)
    {
        var site = w.Sites[b.Site];
        var names = b.Sides.Select(s => w.Factions.Get(s.Faction)?.Name ?? "a fallen nation").ToList();
        b.Stage = "over";
        string how = winner is null ? "both sides left the field"
            : winner == 0 ? (site.Owner == b.Sides[0].Faction ? "took the place" : "held the field")
            : here[1].Count > 0 ? "held the field" : "held the place";
        b.Result = new BattleResult(winner is int wi ? b.Sides[wi].Faction : null, w.Tick, how);
        foreach (var r in b.Fallen)
        {
            if (r.State != "down") continue;
            r.State = "revived";
            r.Revived = w.Tick;
        }
        for (int i = 0; i < 2; i++) // battles teach
        {
            foreach (var a in b.Sides[i].Armies.Select(id => w.Armies.Get(id)).Where(a => a is not null))
            {
                foreach (var u in a!.Units ?? [])
                {
                    u.Panic = 0;
                    u.Xp = Or0(u.Xp ?? 0) + (winner == i ? 2 : 1);
                    int at = Array.IndexOf(Units.TrainLadder, Units.TrainOf(a, u));
                    if (at >= 0 && at < Units.TrainLadder.Length - 1 && u.Xp >= 3)
                    {
                        u.Train = Units.TrainLadder[at + 1];
                        u.Xp = 0;
                    }
                }
            }
        }
        var dead = b.Sides.Select(s =>
        {
            double t = 0;
            foreach (var v in s.Dead.Values) t += v;
            return N(JsMath.Round(t));
        }).ToList();
        string text = winner is int win
            ? $"{names[win]} won the battle of {site.Name} against {names[1 - win]}"
            : $"The battle of {site.Name} ended with neither side on the field";
        Note(w, b, $"{text}. Dead: {dead[0]} and {dead[1]}");
        Log(w, "battle_end", $"{text} (dead: {dead[0]} and {dead[1]})", new(A: b.Sides[0].Faction, B: b.Sides[1].Faction, Site: b.Site));
    }

    // ── orders a commander gives in a battle ──

    static Army? OwnArmy(World w, Faction f, int? id)
    {
        var a = id is int i ? w.Armies.Get(i) : null;
        return a is not null && a.Faction == f.Id ? a : null;
    }

    public static readonly Dictionary<string, Func<World, Faction, Member, Order, OrderResult>> BattleCommands = new()
    {
        ["duel"] = (w, f, m, o) =>
        {
            var a = OwnArmy(w, f, o.Army);
            if (a is null) return Fail("not one of your armies");
            var b = BattleAt(w, a.Site);
            if (b is null) return Fail("that army is in no battle");
            if (b.Stage is "fight" or "over") return Fail("it is too late: the fight has begun");
            if (b.Duel is not null) return Fail("a duel has already been offered");
            int i = SideOf(b, f.Id);
            if (LeaderOf(w, b, i)?.Id != m.Id) return Fail("only the one who leads the army may challenge");
            return Challenge(w, b, i);
        },
        ["answer_duel"] = (w, f, m, o) =>
        {
            var a = OwnArmy(w, f, o.Army);
            var b = a is not null ? BattleAt(w, a.Site) : null;
            if (b?.Duel is null || b.Duel.Answer != DuelAnswer.None) return Fail("nobody has challenged you");
            if (b.Duel.To != m.Id) return Fail("the challenge is not for you");
            Answer(w, b, o.On == true);
            return OrderResult.Success();
        },
        ["war_cry"] = (w, f, m, o) =>
        {
            var a = OwnArmy(w, f, o.Army);
            var b = a is not null ? BattleAt(w, a.Site) : null;
            if (b is null || b.Stage != "fight") return Fail("there is no fight here");
            int i = SideOf(b, f.Id);
            var g = a!.General is not null ? Hierarchy.MemberOf(f, a.General) : null;
            if (g is null || (g.Id != m.Id && m.Rank != "ruler")) return Fail("only the army's general gives its war cry");
            return Cry(w, b, i, g, true) ? OrderResult.Success() : Fail("the war cry has been given already, or the general has no voice for it");
        },
    };

    public static OrderResult SetPanicLaw(Faction f, Member m, string? law)
    {
        if (m.Rank != "ruler") return Fail("only the ruler writes law");
        if (law is null || !PanicLaws.Contains(law)) return Fail("unknown law");
        f.PanicLaw = law;
        return OrderResult.Success();
    }
}
