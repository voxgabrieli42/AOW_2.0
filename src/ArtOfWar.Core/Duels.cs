using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Battles;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// What becomes of a duel, as the players' meter shows it: the first fells the second, falls himself, or still stands when the drum falls
/// silent.
/// </summary>
public readonly record struct DuelOdds(double Win, double Lose, double Stand)
{
    /// <summary>
    /// Of the duels that somebody wins, how many the first does.
    /// </summary>
    public double Fair => Win / (Win + Lose);
}

/// <summary>
/// Somebody who can fight a duel in a battle: the general of an army there, the leader of one of its units, or a soldier in one.
/// </summary>
public sealed record Fighter(Member M, Army Army, string As);

/// <summary>
/// Single combat in a battle (strategic-server/src/duel.js, docs/mechanics/DUELS.md): who may call whom out and with whose leave, the odds, the
/// exchanges day by day, and what it does to both armies. <see cref="Battles"/> says when: a duel agreed in the parley is fought before the
/// lines while both armies stand and watch, one in the fight goes on amid it.
/// </summary>
/// <remarks>
/// What players are shown (<see cref="Chances"/>, <see cref="Show"/>, <see cref="Room"/>) only reads the world: it draws no random number
/// and writes nothing. The formulas use only + - * / : exp differs in the last bit between V8 and .NET (docs/genesis/PORT.md).
/// </remarks>
public static class Duels
{
    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    // ── the numbers ──

    /// <summary>
    /// What a fighter can take.
    /// </summary>
    public const int Marks = 4;

    /// <summary>
    /// The exchanges of a day, how many until night falls on the duel, and the one at which the drum falls silent.
    /// </summary>
    public const int PerDay = 5, Most = 10, Drum = 7;

    /// <summary>
    /// A blow lands, and is a heavy one; what skill, a choice well read and a cheer are worth.
    /// </summary>
    const double Land = 0.7, Heavy = 0.25, Steep = 1.3, Read = 0.2, Cheer = 0.1;

    const int Rest = 2, Wait = 2, HurtDays = 120, FaithlessDays = 60, HeartDays = 3;

    /// <summary>
    /// What a choice beats: press beats feint, feint beats guard, guard beats press.
    /// </summary>
    static string Beats(string c) => c switch { "p" => "f", "f" => "g", _ => "p" };

    /// <summary>
    /// What beats a choice.
    /// </summary>
    static string Counter(string c) => c switch { "p" => "g", "f" => "p", _ => "f" };

    /// <summary>
    /// When a fighter leaves by himself.
    /// </summary>
    public static readonly string[] Wills = ["stand", "hurt", "honour"];

    /// <summary>
    /// What a fighter does with one who has fallen.
    /// </summary>
    public static readonly string[] Mercies = ["spare", "take", "kill"];

    static readonly Dictionary<string, string> Mercy = new() { ["builder"] = "spare", ["warmonger"] = "kill", ["opportunist"] = "take" };

    static readonly Dictionary<string, double> Seek = new() { ["builder"] = 0.07, ["warmonger"] = 0.2, ["opportunist"] = 0.1 };

    public static double Might(Member m) => m.Skill + 0.15 * LegendOf(m);

    /// <summary>
    /// The chance that the blow that lands is the first one's, by how much better he is.
    /// </summary>
    static double Edge(double d)
    {
        double x = Steep * d;
        return 0.5 + (0.5 * x) / (1 + Math.Abs(x));
    }

    /// <summary>
    /// The chance that an exchange hurts somebody: who presses opens himself, who guards gives nothing away.
    /// </summary>
    static double Landing(string a, string b) => Land + (a == "p" ? 0.1 : a == "g" ? -0.2 : 0) + (b == "p" ? 0.1 : b == "g" ? -0.2 : 0);

    static double Reading(string a, string b) => Beats(a) == b ? Read : Beats(b) == a ? -Read : 0;

    static double HeavyOf(string c) => c == "p" ? 0.4 : c == "g" ? 0.1 : Heavy;

    /// <summary>
    /// How a fighter without a plan chooses: by temper, and more carefully when behind. The chance of each of press, guard and feint.
    /// </summary>
    static (string Choice, double P)[] Mood(double temper, bool behind)
    {
        double p = 0.2 + 0.4 * temper, g = 0.45 - 0.3 * temper + (behind ? 0.15 : 0);
        return [("p", p), ("g", g), ("f", 1 - p - g)];
    }

    /// <summary>
    /// What one exchange does between two of even temper: nobody is hurt, or the second loses one or two marks, or the first does.
    /// </summary>
    static double[] ExchangeLaw(double d, bool behind0, bool behind1)
    {
        double[] res = [0, 0, 0, 0, 0];
        foreach (var (a, x) in Mood(0.5, behind0))
        {
            foreach (var (b, y) in Mood(0.5, behind1))
            {
                double c = x * y, land = Landing(a, b), first = Edge(d + Reading(a, b)), ha = HeavyOf(a), hb = HeavyOf(b);
                res[0] += c * (1 - land);
                res[1] += c * land * first * (1 - ha);
                res[2] += c * land * first * ha;
                res[3] += c * land * (1 - first) * (1 - hb);
                res[4] += c * land * (1 - first) * hb;
            }
        }
        return res;
    }

    /// <summary>
    /// What becomes of a duel between two of even temper, exactly. This is the meter the players see.
    /// </summary>
    /// <param name="d">How much better the first is.</param>
    /// <param name="marks0">What the first can still take.</param>
    /// <param name="marks1">What the second can still take.</param>
    /// <param name="mounted">Whether they begin with a charge.</param>
    /// <param name="from">The exchanges fought.</param>
    public static DuelOdds Chances(double d, int marks0, int marks1, bool mounted = false, int from = 0)
    {
        double thrown = Edge(d / 2), win = 0, lose = 0, stand = from < Drum ? 0 : 1;
        double[][] laws = [ExchangeLaw(d, true, false), ExchangeLaw(d, false, false), ExchangeLaw(d, false, true)];
        var now = new double[marks0 + 1, marks1 + 1];
        now[marks0, marks1] = 1;
        for (int n = from; n < Most; n++)
        {
            var next = new double[marks0 + 1, marks1 + 1];
            void Put(int a, int b, double v)
            {
                if (b <= 0) win += v;
                else if (a <= 0) lose += v;
                else next[a, b] += v;
            }
            for (int a = 1; a <= marks0; a++)
            {
                for (int b = 1; b <= marks1; b++)
                {
                    double c = now[a, b];
                    if (c == 0) continue;
                    if (mounted && n == 0) // the charge
                    {
                        Put(a, b - 1, c * thrown);
                        Put(a - 1, b, c * (1 - thrown));
                        continue;
                    }
                    var l = laws[a < b ? 0 : a > b ? 2 : 1];
                    Put(a, b, c * l[0]);
                    Put(a, b - 1, c * l[1]);
                    Put(a, b - 2, c * l[2]);
                    Put(a - 1, b, c * l[3]);
                    Put(a - 2, b, c * l[4]);
                }
            }
            now = next;
            if (n + 1 == Drum) stand = 1 - lose;
        }
        return new DuelOdds(win, lose, stand);
    }

    // ── who ──

    static Fallen? FallenAs(Battle b, int i, Member m) => b.Fallen.Find(x => x.Id == m.Id && x.Faction == b.Sides[i].Faction);

    /// <summary>
    /// Who of a side can fight: the generals of its armies there and the people of the court who serve in them. Not who is locked up, has
    /// left this battle or lies wounded.
    /// </summary>
    public static List<Fighter> FightersOf(World w, Battle b, int i)
    {
        var res = new List<Fighter>();
        if (w.Factions.Get(b.Sides[i].Faction) is not { } f) return res;
        foreach (var army in ArmiesIn(w, b, i))
        {
            void Add(int? id, string role)
            {
                var m = id is not null ? Hierarchy.MemberOf(f, id) : null;
                if (m is null || m.Jail is not null || b.Sides[i].Out?.Contains(m.Id) == true || FallenAs(b, i, m)?.State is "down" or "maimed" or "taken" or "dead") return;
                if (!res.Any(x => x.M == m)) res.Add(new Fighter(m, army, role));
            }
            Add(army.General, "general");
            foreach (var u in army.Units ?? [])
            {
                Add(u.Leader?.Member, "leader");
                foreach (int x in u.Men ?? []) Add(x, "soldier");
            }
        }
        return res;
    }

    static int StationOf(Fighter x) =>
        x.M.Rank == "ruler" ? 3 : (x.As == "general" && x.Army.Detached != true) || Hierarchy.RankLevel[x.M.Rank] >= 3 ? 2 : x.As == "soldier" ? 0 : 1; // whoever leads a detachment leads a unit

    /// <summary>
    /// What somebody can take: less the wounds of this battle, and an old one not healed.
    /// </summary>
    static int MarksOf(World w, Battle b, int i, Member m) => Math.Max(2, Marks - (FallenAs(b, i, m)?.Wounds.Count ?? 0) - (m.Hurt > w.Tick ? 1 : 0));

    /// <summary>
    /// Both have horses, and the ground lets them charge.
    /// </summary>
    static bool Ridden(World w, Battle b, Fighter x, Fighter y) => Ground.Of(w.Sites[b.Site]).Beasts >= 0.8 && x.As != "soldier" && y.As != "soldier";

    /// <summary>
    /// <paramref name="x"/> of side <paramref name="i"/> against <paramref name="y"/> of the other.
    /// </summary>
    static DuelOdds Odds(World w, Battle b, int i, Fighter x, Fighter y) =>
        Chances(Might(x.M) - Might(y.M), MarksOf(w, b, i, x.M), MarksOf(w, b, 1 - i, y.M), Ridden(w, b, x, y));

    // The two of a duel: 0 the one who called, 1 the one who was called.

    static int SideAt(Duel d, int k) => k == 0 ? d.By : 1 - d.By;

    static int IdAt(Duel d, int k) => k == 0 ? d.From : d.To;

    /// <summary>
    /// Being fought.
    /// </summary>
    public static bool Running(Duel? d) => d is { Answer: DuelAnswer.Yes, Exchange: not null, Over: null };

    /// <summary>
    /// Agreed in the parley, for when the orders are given.
    /// </summary>
    public static bool Agreed(Duel? d) => d is { Answer: DuelAnswer.Yes, Exchange: null, Over: null };

    static bool IsOpen(Duel? d) => d is { Over: null, Answer: DuelAnswer.None or DuelAnswer.Yes };

    static Faction? NationAt(World w, Battle b, Duel d, int k) => w.Factions.Get(b.Sides[SideAt(d, k)].Faction);

    static string? NameAt(World w, Battle b, Duel d, int k)
    {
        var f = NationAt(w, b, d, k);
        return d.Names?[k] ?? (f is not null ? Hierarchy.MemberOf(f, IdAt(d, k))?.Name : null)
            ?? b.Fallen.Find(x => x.Id == IdAt(d, k) && x.Faction == b.Sides[SideAt(d, k)].Faction)?.Name;
    }

    static Fighter? At(World w, Battle b, Duel d, int k) => FightersOf(w, b, SideAt(d, k)).Find(x => x.M.Id == IdAt(d, k));

    /// <summary>
    /// Whether somebody is away from their troops: in single combat now, or gone from this battle. Their army then fights without them.
    /// </summary>
    public static bool AwayFrom(Battle? b, Army army, int? id)
    {
        int i = b is not null ? SideOf(b, army.Faction) : -1;
        if (i < 0 || id is not int who) return false;
        return b!.Sides[i].Out?.Contains(who) == true || (Running(b.Duel) && IdAt(b.Duel!, b.Duel!.By == i ? 0 : 1) == who);
    }

    /// <summary>
    /// Troops whose weaker champion outlasted the drum fight better for a while.
    /// </summary>
    public static double Fervour(World w, Battle? b, Army army)
    {
        int i = b is not null ? SideOf(b, army.Faction) : -1;
        return i >= 0 && b!.Sides[i].Heart > w.Tick ? 1.1 : 1;
    }

    // ── what the two armies feel ──

    static void Stir(IEnumerable<Army> armies, double by)
    {
        foreach (var a in armies) a.Morale = Clamp(a.Morale + by, 0, 100);
    }

    /// <summary>
    /// Allies who stand there too.
    /// </summary>
    static List<Army> Alongside(World w, Battle b, int i) =>
        [.. w.Armies.Values.Where(a => a.Site == b.Site && a.Faction != b.Sides[i].Faction && a.Mission != "return" && Allied(w, a.Faction, b.Sides[i].Faction))];

    static double Weight(World w, Battle b, int i)
    {
        double s = 0;
        foreach (var a in ArmiesIn(w, b, i)) s += a.Troops * (0.5 + a.Morale / 200);
        return s;
    }

    static bool Losing(World w, Battle b, int i) => Weight(w, b, i) < 0.75 * Weight(w, b, 1 - i);

    // ── the challenge ──

    static Duel Brief(Duel d) => new()
    {
        By = d.By, From = d.From, To = d.To, Names = d.Names is { } n ? [n[0], n[1]] : null, Answer = d.Answer, Day = d.Day, Winner = d.Winner, Loser = d.Loser, Fate = d.Fate,
        Kept = d.Kept, Amid = d.Amid, Over = d.Over, End = d.End,
    };

    /// <summary>
    /// One calls another out. In the fight (<paramref name="amid"/>) for the two alone; before it, between the two who lead: the army of
    /// whoever falls withdraws.
    /// </summary>
    public static OrderResult Offer(World w, Battle b, int i, Fighter me, Fighter them, bool amid)
    {
        if (b.Duel is { } last)
        {
            (b.Duels ??= []).Add(Brief(last));
            if (b.Duels.Count > 8) b.Duels.RemoveAt(0);
        }
        b.Duel = new Duel
        {
            By = i, From = me.M.Id, To = them.M.Id, Names = [me.M.Name, them.M.Name], Answer = DuelAnswer.None, Day = w.Tick, Amid = amid ? true : null, Until = amid ? w.Tick + Wait : null,
        };
        Note(w, b, amid
            ? $"{me.M.Name} rode out between the lines and called {them.M.Name} to single combat"
            : $"{me.M.Name} challenged {them.M.Name} to single combat: the army of whoever falls withdraws");
        if (them.M.Kind != "player") Answer(w, b, Accepts(w, b, i, me, them)); // whoever nobody plays answers at once
        else Log(w, "challenge", $"{me.M.Name} challenged {them.M.Name} to single combat at {SN(w, b.Site)}", new(A: b.Sides[i].Faction, B: b.Sides[1 - i].Faction, Site: b.Site)); // a player has to hear of it
        return OrderResult.Success();
    }

    static bool Faithless(World w, Battle b, int i) => w.Factions.Get(b.Sides[i].Faction)?.Faithless > w.Tick;

    /// <summary>
    /// The bolder, the worse the odds they take; and a general who is losing has less to lose.
    /// </summary>
    static bool Accepts(World w, Battle b, int i, Fighter me, Fighter them) =>
        !Faithless(w, b, i) && (StationOf(me) >= StationOf(them) || them.M.Temper > 0.5) && Odds(w, b, 1 - i, them, me).Fair >= 0.5 - 0.3 * them.M.Temper - (Losing(w, b, 1 - i) ? 0.1 : 0);

    /// <summary>
    /// Whether it is a shame for <paramref name="them"/> (of side <paramref name="i"/>) to refuse <paramref name="me"/>. Not for a ruler, whose life
    /// is not theirs to stake, nor somebody far better, of a lower station, or of a nation that does not keep its word.
    /// </summary>
    static bool Shameful(World w, Battle b, int i, Fighter me, Fighter them) =>
        them.M.Rank != "ruler" && !Faithless(w, b, 1 - i) && StationOf(me) >= StationOf(them) && Odds(w, b, i, them, me).Fair >= 0.35;

    public static void Answer(World w, Battle b, bool yes)
    {
        var d = b.Duel!;
        int i = 1 - d.By;
        Fighter? me = At(w, b, d, 0), them = At(w, b, d, 1);
        string name = them?.M.Name ?? d.Names?[1] ?? "The other side";
        if (yes && (me is null || them is null)) yes = false;
        d.Answer = yes ? DuelAnswer.Yes : DuelAnswer.No;
        if (yes)
        {
            Note(w, b, $"{name} accepted");
            if (d.Amid == true) Begin(w, b);
            return;
        }
        d.Over = w.Tick;
        d.End = "refused";
        bool shame = me is not null && them is not null && Shameful(w, b, i, me, them);
        Note(w, b, shame ? $"{name} refused; their own troops saw it" : $"{name} refused, and nobody thought less of them for it");
        if (shame) Stir([them!.Army], -4);
    }

    public static void Unanswered(World w, Battle b)
    {
        var d = b.Duel!;
        var f = NationAt(w, b, d, 1);
        if (w.Accounts.Values.Any(a => a.Online && a.Faction == f?.Id && a.Member == d.To)) // they were there and kept silent
        {
            Answer(w, b, false);
            return;
        }
        d.Over = w.Tick;
        d.End = "unanswered";
        Note(w, b, $"Nobody answered for {NameAt(w, b, d, 1) ?? "the other side"}");
    }

    // ── the fight ──

    public static void Begin(World w, Battle b)
    {
        var d = b.Duel!;
        Fighter?[] found = [At(w, b, d, 0), At(w, b, d, 1)];
        if (found[0] is null || found[1] is null)
        {
            Part(w, b, "broken off");
            return;
        }
        Fighter[] two = [found[0]!, found[1]!];
        int[] full = [MarksOf(w, b, SideAt(d, 0), two[0].M), MarksOf(w, b, SideAt(d, 1), two[1].M)];
        bool mounted = Ridden(w, b, two[0], two[1]);
        double q = Chances(Might(two[0].M) - Might(two[1].M), full[0], full[1], mounted).Fair;
        d.Exchange = 0;
        d.Began = w.Tick;
        d.Full = full;
        d.Marks = [full[0], full[1]];
        d.Mounted = mounted;
        d.Weaker = q < 0.4 ? 0 : q > 0.6 ? 1 : null;
        d.Blows = [];
        d.Plans ??= [null, null];
        d.Wills ??= [null, null];
        d.Mercies ??= [null, null];
        d.Cheers = [null, null];
        // Nobody's own choice goes by temper: the bold stand to the end, the timid run when badly hurt, the others leave when honour lets them.
        for (int k = 0; k < 2; k++)
        {
            var m = two[k].M;
            d.Wills[k] ??= m.Kind == "player" ? "honour" : m.Temper > 0.6 ? "stand" : m.Temper < 0.2 ? "hurt" : "honour";
            d.Mercies[k] ??= Mercy.GetValueOrDefault(NationAt(w, b, d, k)!.Archetype) ?? "take";
        }
        Note(w, b, d.Amid == true ? $"The lines opened round {two[0].M.Name} and {two[1].M.Name}" : $"Both armies stood back to watch {two[0].M.Name} and {two[1].M.Name}");
    }

    /// <summary>
    /// What somebody has done three times running, or null.
    /// </summary>
    static string? Habit(Duel d, int k)
    {
        var blows = d.Blows!;
        if (blows.Count < 3) return null;
        string? c = blows[^3].Choice(k);
        return c is not null && blows[^2].Choice(k) == c && blows[^1].Choice(k) == c ? c : null;
    }

    /// <summary>
    /// The plan of whoever made one; the others fight by their temper, and the better they are the sooner they read who repeats himself.
    /// </summary>
    static string Choose(World w, Duel d, int k, Member m)
    {
        if (d.Plans![k] is { Length: > 0 } plan) return plan[d.Exchange!.Value % PerDay % plan.Length].ToString();
        if (Habit(d, 1 - k) is { } seen && w.Rng.Chance(m.Skill)) return Counter(seen);
        var mood = Mood(m.Temper, d.Marks![k] < d.Marks[1 - k]);
        double press = mood[0].P, guard = mood[1].P, r = w.Rng.Next();
        return r < press ? "p" : r < press + guard ? "g" : "f";
    }

    static void Exchange(World w, Duel d, Fighter[] two)
    {
        double better = Might(two[0].M) - Might(two[1].M);
        var marks = d.Marks!;
        if (d.Mounted == true) // they charge until one is thrown: skill counts for half. Then the other gets down too
        {
            int t = w.Rng.Chance(Edge(better / 2)) ? 1 : 0;
            d.Mounted = false;
            d.Thrown = t;
            marks[t] -= 1;
            d.Blows!.Add(new Blow(1 - t, 1, null, null));
            d.Exchange++;
            return;
        }
        string c0 = Choose(w, d, 0, two[0].M), c1 = Choose(w, d, 1, two[1].M);
        double Loud(int k) => d.Cheers![k] is int since && d.Exchange < since + PerDay ? Cheer : 0;
        double loud0 = Loud(0), loud1 = Loud(1);
        d.Exchange++;
        if (!w.Rng.Chance(Landing(c0, c1)))
        {
            d.Blows!.Add(new Blow(null, 0, c0, c1));
            return;
        }
        int by = w.Rng.Chance(Edge(better + Reading(c0, c1) + loud0 - loud1)) ? 0 : 1, hit = w.Rng.Chance(HeavyOf(by == 0 ? c0 : c1)) ? 2 : 1;
        marks[1 - by] -= hit;
        d.Blows!.Add(new Blow(by, hit, c0, c1));
    }

    /// <summary>
    /// May leave with honour: the drum is silent, and they are not the stronger.
    /// </summary>
    static bool Free(Duel d, int k) => d.Exchange >= Drum && d.Weaker != 1 - k;

    static bool Leaves(Duel d, int k)
    {
        var (mine, theirs) = (d.Marks![k], d.Marks[1 - k]);
        return d.Wills![k] == "now" || (d.Wills[k] == "hurt" && mine <= 1 && mine < theirs) || (d.Wills[k] == "honour" && Free(d, k) && mine <= theirs);
    }

    /// <summary>
    /// A day of it.
    /// </summary>
    public static void StepDuel(World w, Battle b)
    {
        var d = b.Duel;
        if (!IsOpen(d)) return;
        if (d!.Answer == DuelAnswer.None) // terms nobody answered lapse when the fight begins
        {
            if (d.Until is null ? b.Stage == "fight" : w.Tick >= d.Until) Unanswered(w, b);
            return;
        }
        if (d.Exchange is null) return;

        Fighter?[] found = [At(w, b, d, 0), At(w, b, d, 1)];
        if (found[0] is null || found[1] is null) // an army was routed, or somebody was taken away
        {
            Part(w, b, "broken off");
            return;
        }
        Fighter[] two = [found[0]!, found[1]!];
        for (int k = 0; k < 2; k++)
        {
            var f = NationAt(w, b, d, k)!;
            bool behind = d.Marks![k] < d.Marks[1 - k], desperate = f.Ai && two[k].M.Kind != "player" && d.Marks[k] <= 1 && behind;
            if (d.Strike == k || (desperate && w.Rng.Chance((1 - (Honour.TryGetValue(f.Archetype, out double h) ? h : 0.8)) * 0.35)))
            {
                BreakIn(w, b, k, two);
                return;
            }
            var chief = Hierarchy.MemberOf(f, two[k].Army.General) ?? two[k].M;
            if (d.Cheers![k] is null && chief.Kind != "player" && behind) d.Cheers[k] = d.Exchange; // where no player commands, the troops cheer whoever is behind
        }
        for (int n = 0; n < PerDay; n++)
        {
            for (int k = 0; k < 2; k++)
            {
                if (!Leaves(d, k)) continue;
                Withdraw(w, b, k, two);
                return;
            }
            Exchange(w, d, two);
            for (int k = 0; k < 2; k++)
            {
                if (d.Marks![k] > 0) continue;
                Fall(w, b, k, two);
                return;
            }
            if (d.Exchange >= Most)
            {
                Nightfall(w, b, two);
                return;
            }
        }
    }

    // ── how it ends ──

    static void Close(World w, Duel d, string end)
    {
        d.Over = w.Tick;
        d.End = end;
        d.Answer = DuelAnswer.Fought;
    }

    static void Part(World w, Battle b, string end)
    {
        var d = b.Duel!;
        Close(w, d, end);
        Note(w, b, $"The duel of {NameAt(w, b, d, 0) ?? "one"} and {NameAt(w, b, d, 1) ?? "the other"} was broken off");
    }

    /// <summary>
    /// The battle ended round them.
    /// </summary>
    public static void BreakOff(World w, Battle b)
    {
        if (IsOpen(b.Duel)) Part(w, b, "broken off");
    }

    /// <summary>
    /// What the marks of a duel leave behind: a wound for every two, less what is bound up after a quick victory.
    /// </summary>
    static void BindUp(World w, Battle b, int i, Member m, int lost, int bound)
    {
        int n = Math.Max(0, lost - bound) / 2;
        if (n > 0)
        {
            var r = Record(w, b, i, m);
            for (int j = 0; j < n; j++) r.Wounds.Add(new Wound(w.Tick, j % 2 != 0 ? "blunt" : "cut"));
        }
        else if (bound > lost && FallenAs(b, i, m)?.Wounds is { Count: > 0 } wounds)
        {
            wounds.RemoveAt(wounds.Count - 1);
        }
    }

    static void LeaveField(Battle b, int i, int id) => (b.Sides[i].Out ??= []).Add(id);

    /// <summary>
    /// Why nobody gives a fighter another post before it is over.
    /// </summary>
    internal const string Busy = "not in the middle of a duel";

    /// <summary>
    /// The duel in which somebody of a nation who passes the test is now: the battle, which of the two they are, and the two.
    /// </summary>
    internal static (Battle B, int K, Fighter[] Two)? DuelOf(World w, Faction f, Func<Fighter, bool> test)
    {
        foreach (var b in w.Battles?.Values ?? Enumerable.Empty<Battle>())
        {
            if (!Running(b.Duel)) continue;
            for (int k = 0; k < 2; k++)
            {
                if (b.Sides[SideAt(b.Duel!, k)].Faction == f.Id && At(w, b, b.Duel!, 0) is { } one && At(w, b, b.Duel!, 1) is { } other && test(k == 0 ? one : other)) return (b, k, [one, other]);
            }
        }
        return null;
    }

    /// <summary>
    /// Whoever is told to lead the troops away, or leaves them, in the middle of a duel leaves the duel: <paramref name="at"/> is what <see cref="DuelOf"/> found.
    /// </summary>
    internal static void Forsake(World w, (Battle B, int K, Fighter[] Two)? at)
    {
        if (at is { } x) Withdraw(w, x.B, x.K, x.Two);
    }

    static void Withdraw(World w, Battle b, int k, Fighter[] two)
    {
        var d = b.Duel!;
        int i = SideAt(d, k), j = 1 - i;
        bool honour = Free(d, k);
        Fighter me = two[k], them = two[1 - k];
        for (int q = 0; q < 2; q++) BindUp(w, b, SideAt(d, q), two[q].M, d.Full![q] - d.Marks![q], 0);
        Close(w, d, honour ? "honour" : "fled");
        if (honour)
        {
            if (d.Weaker == k)
            {
                b.Sides[i].Heart = w.Tick + HeartDays;
                Stir([me.Army], 5);
                Note(w, b, $"{me.M.Name} had outlasted the drum against {them.M.Name} and rode back with honour; the troops roared");
            }
            else
            {
                Note(w, b, $"The drum had fallen silent: {me.M.Name} and {them.M.Name} parted with honour");
            }
            return;
        }
        d.Winner = them.M.Id;
        d.Loser = me.M.Id;
        LeaveField(b, i, me.M.Id);
        Stir(ArmiesIn(w, b, i), -8);
        Stir(Alongside(w, b, i), -4);
        Stir(ArmiesIn(w, b, j), 4);
        Note(w, b, $"{me.M.Name} turned and fled from {them.M.Name}; both armies saw it");
        Settle(w, b, 1 - k, $"{me.M.Name} fled from single combat with {them.M.Name}");
    }

    static void Nightfall(World w, Battle b, Fighter[] two)
    {
        var d = b.Duel!;
        for (int q = 0; q < 2; q++) BindUp(w, b, SideAt(d, q), two[q].M, d.Full![q] - d.Marks![q], 0);
        Close(w, d, "night");
        Note(w, b, $"Night fell and the gongs called both back: neither {two[0].M.Name} nor {two[1].M.Name} had yielded");
        if (d.Weaker is not int weaker) return;

        b.Sides[SideAt(d, weaker)].Heart = w.Tick + HeartDays;
        Stir([two[weaker].Army], 5);
    }

    static void Fall(World w, Battle b, int k, Fighter[] two)
    {
        var d = b.Duel!;
        int i = SideAt(d, k), j = 1 - i;
        Fighter loser = two[k], winner = two[1 - k];
        Faction f = NationAt(w, b, d, k)!, g = NationAt(w, b, d, 1 - k)!;
        string? mercy = d.Mercies![1 - k];
        Close(w, d, "fall");
        d.Winner = winner.M.Id;
        d.Loser = loser.M.Id;
        bool carried = loser.M.Kind == "player" || loser.M.Rank == "ruler"; // their guard carries them off, always
        bool slain = !carried && w.Rng.Chance(0.35 + (loser.M.Hurt > w.Tick ? 0.2 : 0)); // the last blow itself; else they lie at the winner's mercy
        d.Fate = carried ? "maimed" : slain || mercy == "kill" ? "killed" : mercy == "take" ? "taken" : "maimed";
        var r = Record(w, b, i, loser.M);
        foreach (string type in (string[])["cut", "cut", "blunt"]) r.Wounds.Add(new Wound(w.Tick, type));
        r.State = d.Fate == "killed" ? "dead" : d.Fate;
        if (d.Fate == "killed")
        {
            r.Died = w.Tick;
            r.Cause = "cut";
        }
        BindUp(w, b, j, winner.M, d.Full![1 - k] - d.Marks![1 - k], d.Exchange <= PerDay ? 2 : 1); // the faster the victory, the more wounds are seen to
        LeaveField(b, i, loser.M.Id);
        Stir([loser.Army], -6);
        Stir(ArmiesIn(w, b, i), -4);
        Stir(ArmiesIn(w, b, j), 6);
        Stir(Alongside(w, b, i), -2);
        Stir(Alongside(w, b, j), 3);
        if (d.Fate == "killed")
        {
            if (!slain) f.Grudge[g.Id] = Or0(f.Grudge[g.Id]) + 1; // killing one who lay beaten is not forgotten
            RemoveMember(w, f, loser.M);
        }
        else
        {
            loser.M.Hurt = w.Tick + HurtDays;
            if (d.Fate == "taken")
            {
                if (loser.Army.General == loser.M.Id) loser.Army.General = null;
                Intrigue.Hold(w, g, f, loser.M);
            }
        }
        string how = d.Fate switch { "killed" => "was killed", "taken" => "was taken prisoner", _ => carried ? "was carried off by their guard" : "was spared" };
        Note(w, b, $"{winner.M.Name} felled {loser.M.Name}, who {how}");
        Settle(w, b, 1 - k, $"{winner.M.Name} felled {loser.M.Name} in single combat, and {loser.M.Name} {how}");
    }

    /// <summary>
    /// The news of a victory; and before the fight, whether the beaten side keeps the terms and withdraws.
    /// </summary>
    /// <param name="k">The winner.</param>
    static void Settle(World w, Battle b, int k, string text)
    {
        var d = b.Duel!;
        int i = SideAt(d, 1 - k);
        Faction f = NationAt(w, b, d, 1 - k)!, g = NationAt(w, b, d, k)!;
        var war = w.Wars.Get(Key(f.Id, g.Id));
        bool amid = d.Amid == true, keeps = !amid && w.Rng.Chance(Honour.TryGetValue(f.Archetype, out double h) ? h : 0.8);
        string terms = amid ? "" : keeps ? $"; {f.Name} withdrew as agreed" : $"; {f.Name} broke the terms and fought on";
        Log(w, "duel", $"At {SN(w, b.Site)}, {text}{terms}", new(A: g.Id, B: f.Id, Site: b.Site));
        if (war is not null) war.Score[g.Id] += 2;
        if (amid) return;

        d.Kept = keeps;
        if (keeps)
        {
            foreach (var a in ArmiesIn(w, b, i)) Armies.RetreatArmy(w, a.Id);
            return;
        }
        f.Cohesion = Clamp(f.Cohesion - 8, 0, 100);
        Stir(ArmiesIn(w, b, 1 - i), 5);
        if (war is not null) war.Score[g.Id] += 3;
        Log(w, "terms_broken", $"{f.Name} broke the terms of the duel at {SN(w, b.Site)}", new(Faction: f.Id, Site: b.Site));
    }

    /// <summary>
    /// The worst disgrace: troops fall on the other side's fighter in the middle of a duel.
    /// </summary>
    /// <param name="k">Whose troops.</param>
    static void BreakIn(World w, Battle b, int k, Fighter[] two)
    {
        var d = b.Duel!;
        int i = SideAt(d, k), j = 1 - i;
        Faction f = NationAt(w, b, d, k)!, g = NationAt(w, b, d, 1 - k)!;
        var prey = two[1 - k];
        var war = w.Wars.Get(Key(f.Id, g.Id));
        Close(w, d, "broken in");
        d.Foul = k;
        Note(w, b, $"Troops of {f.Name} fell on {prey.M.Name} in the middle of the duel");
        BindUp(w, b, i, two[k].M, d.Full![k] - d.Marks![k], 0);
        int left = d.Marks[1 - k] - 3;
        if (left <= 0) // cut down by many: nobody's victory
        {
            bool dies = prey.M.Kind != "player" && prey.M.Rank != "ruler" && w.Rng.Chance(0.5);
            var r = Record(w, b, j, prey.M);
            foreach (string type in (string[])["cut", "cut", "blunt"]) r.Wounds.Add(new Wound(w.Tick, type));
            r.State = dies ? "dead" : "maimed";
            d.Loser = prey.M.Id;
            d.Fate = dies ? "killed" : "maimed";
            LeaveField(b, j, prey.M.Id);
            if (dies)
            {
                r.Died = w.Tick;
                r.Cause = "cut";
                RemoveMember(w, g, prey.M);
            }
            else
            {
                prey.M.Hurt = w.Tick + HurtDays;
            }
        }
        else
        {
            BindUp(w, b, j, prey.M, d.Full[1 - k] - left, 0);
        }
        Stir(ArmiesIn(w, b, i), -25); // their own troops are ashamed, the others furious
        Stir(Alongside(w, b, i), -12);
        Stir(ArmiesIn(w, b, j), 10);
        f.Cohesion = Clamp(f.Cohesion - 8, 0, 100);
        f.Faithless = w.Tick + FaithlessDays;
        g.Grudge[f.Id] = Or0(g.Grudge[f.Id]) + 1;
        if (war is not null) war.Score[g.Id] += 3;
        Log(w, "duel_foul", $"{f.Name} broke into the duel of {two[k].M.Name} and {prey.M.Name} at {SN(w, b.Site)}", new(A: f.Id, B: g.Id, Site: b.Site));
    }

    // ── generals whom nobody plays ──

    /// <summary>
    /// The lines have only just closed after the last one.
    /// </summary>
    static bool Spent(World w, Battle b) => b.Duel is { } d && w.Tick - (d.Over ?? d.Day) < Rest;

    static bool RefusedBefore(Battle b, int i, int from, int to) =>
        (b.Duel is { } last ? (b.Duels ?? []).Append(last) : b.Duels ?? []).Any(x => x.By == i && x.From == from && x.To == to && x.Answer == DuelAnswer.No);

    /// <summary>
    /// Who would offer terms before the fight.
    /// </summary>
    public static bool Daring(World w, Battle b, int i, Fighter me, Fighter them) =>
        !Faithless(w, b, 0) && !Faithless(w, b, 1) && Odds(w, b, i, me, them).Fair >= 0.4;

    /// <summary>
    /// Now and then one looks for a duel in the fight: the fiercer the nation and the man, and the worse the battle goes.
    /// </summary>
    public static void SeekDuel(World w, Battle b)
    {
        if (IsOpen(b.Duel) || Spent(w, b) || Faithless(w, b, 0) || Faithless(w, b, 1)) return;
        for (int i = 0; i < 2; i++)
        {
            if (w.Factions.Get(b.Sides[i].Faction) is not { Ai: true } f) continue;

            var mine = FightersOf(w, b, i).Where(x => x.As == "general" && x.M.Kind != "player");
            var theirs = FightersOf(w, b, 1 - i).Where(x => x.As == "general").ToList();
            bool bad = Losing(w, b, i);
            (Fighter Me, Fighter Them, double Q)? best = null;
            foreach (var me in mine)
            {
                foreach (var them in theirs)
                {
                    if (RefusedBefore(b, i, me.M.Id, them.M.Id)) continue;
                    double q = Odds(w, b, i, me, them).Fair;
                    if (best is null || q > best.Value.Q) best = (me, them, q);
                }
            }
            if (best is not { } x) continue;
            if (!w.Rng.Chance((Seek.TryGetValue(f.Archetype, out double s) ? s : 0.1) * (0.5 + x.Me.M.Temper) * (bad ? 1.5 : 1)) || x.Q < (bad ? 0.4 : 0.5)) continue;
            Offer(w, b, i, x.Me, x.Them, true);
            return;
        }
    }

    // ── orders ──

    /// <summary>
    /// The army the order names, or the one they serve in.
    /// </summary>
    static Army? ArmyOf(World w, Faction f, Member m, Order o)
    {
        var a = (o.Army ?? Units.PostOf(w, f, m)?.Army) is int id ? w.Armies.Get(id) : null;
        return a is not null && a.Faction == f.Id ? a : null;
    }

    /// <summary>
    /// Nobody fights alone without the leave of whoever leads their army. A general whom nobody plays gives it when the odds are fair.
    /// Returns why not, or null.
    /// </summary>
    static string? NoLeave(World w, Battle b, int i, Fighter me, Fighter them)
    {
        var f = w.Factions.Get(b.Sides[i].Faction)!;
        var g = me.Army.General is not null ? Hierarchy.MemberOf(f, me.Army.General) : null;
        if (g is null || g == me.M) return null;
        if (b.Sides[i].Leave is bool said) return said ? null : $"{g.Name} has forbidden single combat";
        if (g.Kind == "player") return $"{g.Name} leads this army: ask them for leave";
        return Odds(w, b, i, me, them).Fair >= 0.35 ? null : $"{g.Name} does not give you leave: {them.M.Name} is too strong for you";
    }

    static bool MayLead(World w, Battle b, int i, Faction f, Member m, Member? man) =>
        man is not null && (man == m || (man.Kind != "player" && Units.Commands(f, m, FightersOf(w, b, i).Find(x => x.M == man)?.Army)));

    /// <summary>
    /// The duel this person has a say in: their own, or one fought by a general they command whom nobody plays.
    /// </summary>
    static (Duel? D, int K, string? Err) OwnDuel(World w, Faction f, Member m, Order o)
    {
        const string none = "there is no duel here";
        var a = ArmyOf(w, f, m, o);
        var b = a is not null ? BattleAt(w, a.Site) : null;
        var d = b?.Duel;
        if (d is null || !IsOpen(d) || d.Answer != DuelAnswer.Yes) return (null, 0, none);
        int i = SideOf(b!, f.Id), k = d.By == i ? 0 : 1;
        if (i < 0) return (null, 0, none);
        return MayLead(w, b!, i, f, m, Hierarchy.MemberOf(f, IdAt(d, k))) ? (d, k, null) : (null, 0, "that is for the one who fights to say");
    }

    /// <summary>
    /// The battle a commander of this army may step into while a duel is fought there: the battle and its own fighter's number, or why not.
    /// </summary>
    static (Battle? B, int K, string? Err) AroundDuel(World w, Faction f, Member m, Order o)
    {
        var a = ArmyOf(w, f, m, o);
        var b = a is not null ? BattleAt(w, a.Site) : null;
        if (!Running(b?.Duel) || SideOf(b!, f.Id) < 0) return (null, 0, "there is no duel here");
        return Units.Commands(f, m, a) ? (b, b!.Duel!.By == SideOf(b, f.Id) ? 0 : 1, null) : (null, 0, "you do not command that army");
    }

    /// <summary>
    /// The orders of a duel. <c>duel</c>: before the fight, whoever leads calls out whoever leads the others, with terms; in it, member
    /// (default: oneself, or the army's general) calls out target (default: a general of theirs). <c>duel_plan</c>: order, up to five of p
    /// (press), g (guard) and f (feint), an exchange each, again every day, or temper for no plan; as, when to leave; method, what to do with
    /// the other if they fall.
    /// </summary>
    public static readonly Dictionary<string, Func<World, Faction, Member, Order, OrderResult>> Commands = new()
    {
        ["duel"] = (w, f, m, o) =>
        {
            var a = ArmyOf(w, f, m, o);
            if (a is null) return Fail("not one of your armies");
            var b = BattleAt(w, a.Site);
            if (b is null) return Fail("that army is in no battle");
            int i = SideOf(b, f.Id);
            if (i < 0) return Fail("that army is in no battle");
            List<Fighter> mine = FightersOf(w, b, i), theirs = FightersOf(w, b, 1 - i);
            if (b.Stage != "fight")
            {
                if (b.Duel is not null) return Fail("a duel has already been offered");
                if (LeaderOf(w, b, i)?.Id != m.Id) return Fail("only the one who leads the army may challenge");
                int? head = LeaderOf(w, b, 1 - i)?.Id;
                Fighter? rival = theirs.Find(x => x.M.Id == head), lead = mine.Find(x => x.M == m);
                return lead is not null && rival is not null ? Offer(w, b, i, lead, rival, false) : Fail("there is nobody to duel");
            }
            if (IsOpen(b.Duel)) return Fail("one duel at a time");
            if (Spent(w, b)) return Fail("the lines have only just closed after the last duel: wait a day");
            var self = mine.Find(x => x.M == m);
            var me = o.Member is int who ? mine.Find(x => x.M.Id == who) : self ?? mine.Find(x => x.M.Id == a.General);
            if (me is null) return Fail("that person cannot fight a duel here now");
            var them = o.Target is int target ? theirs.Find(x => x.M.Id == target) : theirs.Find(x => x.As == "general");
            if (them is null) return Fail("there is nobody to duel");
            if (me.M != m && me.M.Kind == "player") return Fail("that is for the one who fights to say");
            if (me.M != m && !Units.Commands(f, m, me.Army)) return Fail("you do not command that army");
            if (RefusedBefore(b, i, me.M.Id, them.M.Id)) return Fail("they have refused you already");
            string? no = Units.Commands(f, m, me.Army) ? null : NoLeave(w, b, i, me, them);
            return no is not null ? Fail(no) : Offer(w, b, i, me, them, true);
        },
        ["answer_duel"] = (w, f, m, o) =>
        {
            var a = ArmyOf(w, f, m, o);
            var b = a is not null ? BattleAt(w, a.Site) : null;
            if (b?.Duel is not { Answer: DuelAnswer.None, Over: null } d) return Fail("nobody has challenged you");
            if (d.To != m.Id || SideOf(b, f.Id) != 1 - d.By) return Fail("the challenge is not for you");
            Answer(w, b, o.On == true);
            return OrderResult.Success();
        },
        ["duel_plan"] = (w, f, m, o) =>
        {
            var (d, k, err) = OwnDuel(w, f, m, o);
            if (d is null) return Fail(err!);
            if (o.UnitOrder is { } plan && plan != "temper" && (plan.Length is < 1 or > 5 || plan.Any(c => c is not ('p' or 'g' or 'f')))) return Fail("a plan is one to five of p (press), g (guard) and f (feint)");
            if (o.As is not null && !Wills.Contains(o.As)) return Fail($"as: {string.Join(", ", Wills)}");
            if (o.Method is not null && !Mercies.Contains(o.Method)) return Fail($"method: {string.Join(", ", Mercies)}");
            if (o.UnitOrder is not null) (d.Plans ??= [null, null])[k] = o.UnitOrder == "temper" ? null : o.UnitOrder;
            if (o.As is not null) (d.Wills ??= [null, null])[k] = o.As;
            if (o.Method is not null) (d.Mercies ??= [null, null])[k] = o.Method;
            return OrderResult.Success();
        },
        ["duel_withdraw"] = (w, f, m, o) =>
        {
            var (d, k, err) = OwnDuel(w, f, m, o);
            if (d is null) return Fail(err!);
            if (d.Exchange is null) return Fail("it has not begun");
            d.Wills![k] = "now";
            return OrderResult.Success(("honour", Free(d, k)));
        },
        // Help without a blow: another commander, or whoever leads the troops, has them cheer. Once.
        ["duel_cheer"] = (w, f, m, o) =>
        {
            var (b, k, err) = AroundDuel(w, f, m, o);
            if (b is null) return Fail(err!);
            var d = b.Duel!;
            if (IdAt(d, k) == m.Id) return Fail("you have your hands full");
            if (d.Cheers![k] is not null) return Fail("the troops have cheered already");
            d.Cheers[k] = d.Exchange;
            Note(w, b, $"The troops of {f.Name} beat their weapons for {NameAt(w, b, d, k)}");
            return OrderResult.Success();
        },
        ["duel_strike"] = (w, f, m, o) =>
        {
            var (b, k, err) = AroundDuel(w, f, m, o);
            if (b is null) return Fail(err!);
            if (o.Force != true) return Fail("to fall on a duellist is the worst disgrace: say force if you mean it");
            b.Duel!.Strike = k;
            return OrderResult.Success();
        },
        ["duel_leave"] = (w, f, m, o) =>
        {
            var a = ArmyOf(w, f, m, o);
            var b = a is not null ? BattleAt(w, a.Site) : null;
            int i = b is not null ? SideOf(b, f.Id) : -1;
            if (i < 0) return Fail("that army is in no battle");
            if (!Units.Commands(f, m, a)) return Fail("you do not command that army");
            b!.Sides[i].Leave = o.On == true;
            return OrderResult.Success();
        },
    };

    // ── what is shown: JSON as the server writes it, a null where its answer has one ──

    static JNode N(double? v) => v is double x ? new JNum(x) : JNull.Instance;

    static JNode S(string? v) => v is not null ? new JStr(v) : JNull.Instance;

    static JNode B(bool? v) => v is bool x ? new JBool(x) : JNull.Instance;

    static double Pct(double v) => JsMath.Round(100 * v);

    internal static JArr Pair<T>(T[] two, Func<T, JNode> each) => new([each(two[0]), each(two[1])]);

    internal static JNode AnswerJson(DuelAnswer a) =>
        a switch { DuelAnswer.Yes => new JBool(true), DuelAnswer.No => new JBool(false), DuelAnswer.Fought => new JStr("fought"), _ => JNull.Instance };

    internal static JArr BlowJson(Blow x) => x.A is null ? new([N(x.By), N(x.Marks)]) : new([N(x.By), N(x.Marks), S(x.A), S(x.B)]);

    /// <summary>
    /// What everybody on the field sees of a duel: not the plans.
    /// </summary>
    internal static JNode Show(World w, Battle b)
    {
        if (b.Duel is not { } d) return JNull.Instance;
        return new JObj()
            .Add("by", b.Sides[d.By].Faction).Add("from", d.From).Add("to", d.To).Add("answer", AnswerJson(d.Answer)).Add("winner", N(d.Winner)).Add("fate", S(d.Fate)).Add("kept", B(d.Kept))
            .Add("names", new JArr([S(NameAt(w, b, d, 0)), S(NameAt(w, b, d, 1))])).Add("amid", d.Amid == true).Add("day", d.Day)
            .Add("until", N(d.Answer == DuelAnswer.None && d.Over is null ? d.Until : null))
            .Add("end", S(d.End ?? d.Answer switch { DuelAnswer.Fought => "fall", DuelAnswer.No => "refused", _ => null })) // a duel of an older save has no end written down
            .Add("fight", d.Exchange is int n
                ? new JObj().Add("exchange", n).Add("most", Most).Add("drum", Drum).Add("marks", Pair(d.Marks!, x => N(Math.Max(0, x)))).Add("full", Pair(d.Full!, x => N(x)))
                    .Add("mounted", d.Mounted == true).Add("thrown", N(d.Thrown)).Add("weaker", N(d.Weaker)).Add("blows", new JArr([.. d.Blows!.Select(BlowJson)]))
                : JNull.Instance);
    }

    /// <summary>
    /// What the officers of one side need to call somebody out, answer or lead a duel, as <paramref name="m"/> may see it.
    /// </summary>
    internal static JNode Room(World w, Battle b, Faction f, Member m)
    {
        int i = SideOf(b, f.Id);
        if (i < 0 || b.Result is not null) return JNull.Instance;

        List<Fighter> mine = FightersOf(w, b, i), theirs = FightersOf(w, b, 1 - i);
        var d = b.Duel;
        int k = d?.By == i ? 0 : 1;
        bool say = (Running(d) || Agreed(d)) && MayLead(w, b, i, f, m, Hierarchy.MemberOf(f, IdAt(d!, k)));
        bool called = d is { Answer: DuelAnswer.None, Over: null } && d.By != i && d.To == m.Id;
        Fighter? caller = called ? theirs.Find(x => x.M.Id == d!.From) : null, me = called ? mine.Find(x => x.M == m) : null;
        return new JObj()
            .Add("ours", new JArr([.. mine.Select(x => (JNode)new JObj()
                .Add("id", x.M.Id).Add("name", x.M.Name).Add("as", x.As).Add("army", x.Army.Id).Add("might", Pct(Might(x.M))).Add("marks", MarksOf(w, b, i, x.M)).Add("you", x.M == m)
                .Add("may", x.M == m || (x.M.Kind != "player" && Units.Commands(f, m, x.Army))))]))
            .Add("theirs", new JArr([.. theirs.Select(y => (JNode)new JObj()
                .Add("id", y.M.Id).Add("name", y.M.Name).Add("as", y.As).Add("rank", y.M.Rank).Add("troops", JsMath.Round(y.Army.Troops)).Add("marks", MarksOf(w, b, 1 - i, y.M))
                .Add("odds", new JArr([.. mine.Select(x =>
                {
                    var c = Odds(w, b, i, x, y);
                    return (JNode)new JObj().Add("id", x.M.Id).Add("win", Pct(c.Win)).Add("lose", Pct(c.Lose)).Add("stand", Pct(c.Stand)).Add("refused", RefusedBefore(b, i, x.M.Id, y.M.Id))
                        .Add("leave", S(x.M == m && !Units.Commands(f, m, x.Army) ? NoLeave(w, b, i, x, y) : null));
                })])))]))
            .Add("ready", b.Stage == "fight" && !IsOpen(d) && !Spent(w, b)).Add("called", called)
            .Add("shame", B(caller is not null && me is not null ? Shameful(w, b, i, caller, me) : null)) // whether refusing costs something
            .Add("plan", say
                ? new JObj().Add("order", S(d!.Plans?[k])).Add("as", S(d.Wills?[k])).Add("method", S(d.Mercies?[k])).Add("honour", d.Exchange is not null && Free(d, k))
                : JNull.Instance)
            .Add("cheer", Running(d) && d!.Cheers![k] is null).Add("leave", B(b.Sides[i].Leave));
    }
}
