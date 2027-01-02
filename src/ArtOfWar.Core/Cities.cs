using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// The notable who keeps a place for its nation when nobody of its court does (strategic-server/src/cities.js <c>notable</c>).
/// </summary>
public sealed class Magistrate
{
    public required string Name { get; set; }

    public double Skill { get; set; }

    public double Loyalty { get; set; }

    public int Since { get; set; }

    /// <summary>
    /// The member of the court sent to keep the place in the notable's stead, while they do.
    /// </summary>
    public int? Member { get; set; }
}

/// <summary>
/// Who keeps a place, as cities.js <c>magistrateOf</c> answers: its governor, the member sent to keep it, or its notable (no member).
/// </summary>
public readonly record struct Keeper(string Name, double Skill, double Loyalty, int? Member);

/// <summary>
/// The places a nation holds (strategic-server/src/cities.js, docs/mechanics/CITIES.md). A magistrate keeps each one: a notable of the place, or somebody
/// of the court sent to keep it, and the governor of a place keeps it themselves. A place taken by force has to be held: while it is occupied, a
/// garrison short of what holding it takes lets it grow restless, until it rises. And an army that crosses the land of a nation at peace with it
/// makes war on it there.
/// </summary>
public static class Cities
{
    /// <summary>
    /// Days after it was taken that a place is occupied.
    /// </summary>
    public const int Occupied = 180;

    /// <summary>
    /// The unrest at which an occupied place rises.
    /// </summary>
    public const double Rises = 10;

    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    /// <summary>
    /// The troops it takes to hold a place: a few, and more where more people live.
    /// </summary>
    public static double HoldOf(Site s) => JsMath.Round(4 + s.Pop * 0.03);

    public static bool IsOccupied(World w, Site s) => s.Owner is not null && s.Conquered is int c && w.Tick - c < Occupied;

    /// <summary>
    /// Who keeps a place for its nation: its governor, or the member sent to keep it, or else its notable; null for a place nobody holds.
    /// </summary>
    public static Keeper? MagistrateOf(World w, Site s)
    {
        var f = s.Owner is int o ? w.Factions.Get(o) : null;
        if (f is null || s.Magistrate is not { } k) return null;
        var sent = k.Member is int id ? Hierarchy.MemberOf(f, id) : null;
        var m = f.Members.Find(x => x.Rank == "governor" && x.Site == s.Id && x.Jail is null) ?? (sent is not null && sent.Jail is null && sent.Site == s.Id ? sent : null);
        return m is not null ? new Keeper(m.Name, m.Skill, m.Loyalty, m.Id) : new Keeper(k.Name, k.Skill, k.Loyalty, null);
    }

    /// <summary>
    /// A notable of the place who serves its new masters. Those of a place just taken serve them less gladly.
    /// </summary>
    static Magistrate Notable(World w, Site s)
    {
        bool taken = IsOccupied(w, s);
        string name = Names.PersonName(w.Rng);
        double skill = w.Rng.Range(0.3, 0.8);
        double loyalty = JsMath.Round(w.Rng.Range(taken ? 25 : 45, taken ? 55 : 75));
        return new Magistrate { Name = name, Skill = skill, Loyalty = loyalty, Since = w.Tick };
    }

    public static void StepCities(World w)
    {
        foreach (var s in w.Sites)
        {
            var f = s.Owner is int o ? w.Factions.Get(o) : null;
            if (f is null)
            {
                s.Magistrate = null;
                s.Unrest = null;
                continue;
            }
            s.Magistrate ??= Notable(w, s);
            var k = s.Magistrate;
            var sent = k.Member is int id ? Hierarchy.MemberOf(f, id) : null;
            if (k.Member is not null && (sent is null || sent.Site != s.Id)) k.Member = null; // they left, or left the nation
            if ((w.Tick + s.Id) % 30 == 0) // a notable serves as gladly as the nation holds together, and less where it came by force
            {
                double want = 40 + 0.4 * f.Cohesion - (IsOccupied(w, s) ? 20 : 0);
                k.Loyalty = Clamp(k.Loyalty + (want - k.Loyalty) * 0.2, 0, 100);
            }
            if (!IsOccupied(w, s))
            {
                s.Unrest = null;
                continue;
            }
            double hold = HoldOf(s);
            if (s.Garrison >= hold)
            {
                if (s.Unrest is double u && u != 0) s.Unrest = Math.Max(0, u - 0.5);
                continue;
            }
            s.Unrest = (s.Unrest is double was && was != 0 ? was : 0) + (1 - s.Garrison / hold) * (1.5 - MagistrateOf(w, s)!.Value.Skill);
            if (s.Unrest >= Rises) Rise(w, s, f);
        }
    }

    /// <summary>
    /// An occupied place throws off its masters: back to the nation it was taken from if that one is still at war with them, or free.
    /// </summary>
    static void Rise(World w, Site s, Faction f)
    {
        var back = s.From is int from && w.Factions.Has(from) && AtWar(w, from, f.Id) ? w.Factions.Get(from) : null;
        Log(w, "revolt", $"{SN(w, s.Id)} rose against {f.Name}{(back is not null ? $" and went back to {back.Name}" : " and threw off its masters")}", new(A: back?.Id, B: f.Id, Site: s.Id));
        Hierarchy.OnSiteCaptured(w, f, s);
        s.Owner = back?.Id;
        s.Garrison = JsMath.Round(s.Pop * 0.02);
        s.Unrest = null;
        s.Conquered = null;
        s.From = null;
        s.Magistrate = null;
        if (f.Capital == s.Id)
        {
            var rest = w.Sites.Where(x => x.Owner == f.Id).ToList();
            if (rest.Count > 0)
            {
                var best = rest[0];
                foreach (var x in rest) if (x.Pop > best.Pop) best = x;
                f.Capital = best.Id;
            }
        }
        Reindex(w);
    }

    // ───────────── Garrison duty ─────────────

    /// <summary>
    /// Troops of an army that stays in a place of its own nation go into its garrison: all but three at most.
    /// </summary>
    public static OrderResult Station(World w, Army army, double? n)
    {
        var s = w.Sites[army.Site];
        if (s.Owner != army.Faction) return Fail("only in a place of your own");
        if (!(n >= 1)) return Fail("how many?");
        double k = Math.Min(n!.Value, army.Troops - 3);
        if (k < 1) return Fail("the army has nobody to spare");
        if (HorseRules.Truthy(army.Horses)) // their horses go to the stables
        {
            var f = w.Factions.Get(army.Faction)!;
            double back = army.Horses!.Value - Math.Floor(army.Horses.Value * (army.Troops - k) / army.Troops + 0.5);
            army.Horses -= back;
            f.Horses = Sim.Or0(f.Horses) + back;
        }
        army.Troops -= k;
        s.Garrison += k;
        return OrderResult.Success(("troops", JsMath.Round(k)));
    }

    /// <summary>
    /// Troops of a place's garrison join an army that stays there: four in five of them at most.
    /// </summary>
    public static OrderResult Muster(World w, Army army, double? n)
    {
        var s = w.Sites[army.Site];
        if (s.Owner != army.Faction) return Fail("only in a place of your own");
        if (!(n >= 1)) return Fail("how many?");
        double k = Math.Min(n!.Value, s.Garrison * 0.8);
        if (k < 1) return Fail("the garrison cannot spare anybody");
        s.Garrison -= k;
        army.Troops += k;
        return OrderResult.Success(("troops", JsMath.Round(k)));
    }

    // ───────────── Borders ─────────────

    /// <summary>
    /// Whether an army may be ordered across the land of nation <paramref name="o"/>, which it is at peace with: never that of a nation that is
    /// protected.
    /// </summary>
    public static bool Crossable(World w, Army army, int o)
    {
        var g = w.Factions.Get(o);
        return g is not null && !Newcomer(w, g) && !Shielded(g);
    }

    /// <summary>
    /// The army has come into the land of a nation it was at peace with: that nation goes to war with it, and the garrison of the place meets it.
    /// A nation it serves or rules lets it pass.
    /// </summary>
    public static bool ActOfWar(World w, Army army, Site here)
    {
        var f = w.Factions.Get(army.Faction)!;
        var g = here.Owner is int o ? w.Factions.Get(o) : null;
        if (g is null || AtWar(w, f.Id, g.Id) || Allied(w, f.Id, g.Id) || LordOf(w, f.Id) == g.Id || LordOf(w, g.Id) == f.Id) return false;
        if (Newcomer(w, f)) f.ProtectedUntil = w.Tick; // crossing somebody's land gives up your own protection
        if (!DeclareWar(w, g.Id, f.Id, reason: "trespass")) return false;
        Log(w, "trespass", $"{f.Name}'s army crossed into the land of {g.Name} at {SN(w, here.Id)}: an act of war", new(A: f.Id, B: g.Id, Site: here.Id));
        return true;
    }

    // ───────────── Orders ─────────────

    /// <summary>
    /// Who decides who keeps a place: the sovereign, the steward, or the governor of the place.
    /// </summary>
    static bool Keeps(World w, Faction f, Member m, Site s) => Empires.IsSovereign(w, f, m) || m.Rank == "steward" || (m.Rank == "governor" && m.Site == s.Id);

    static Site? PlaceOf(World w, Order o) => o.Site is int i && i >= 0 && i < w.Sites.Count ? w.Sites[i] : null;

    public static readonly Dictionary<string, Func<World, Faction, Member, Order, OrderResult>> Commands = new()
    {
        // Send one of your people to keep a place as its magistrate. The notable of the place gives way to them, and keeps it again when they go.
        ["appoint_magistrate"] = (w, f, m, o) =>
        {
            var s = PlaceOf(w, o);
            if (s is null || s.Owner != f.Id) return Fail("not one of your places");
            if (!Keeps(w, f, m, s)) return Fail("the ruler, the steward or the governor of the place decides who keeps it");
            var t = Hierarchy.MemberOf(f, o.Member);
            if (t is null) return Fail("unknown member");
            if (t.Rank == "ruler" || t.Rank == "governor" || Empires.Minor(w, t) || t.Jail is not null)
                return Fail(t.Jail is not null ? "that person is locked up" : t.Rank == "governor" ? "a governor keeps their own province" : "not that person");
            if (Duels.DuelOf(w, f, x => x.M == t) is not null) return Fail(Duels.Busy);
            if (w.Sites.Any(x => x != s && x.Magistrate?.Member == t.Id)) return Fail("they keep another place");
            s.Magistrate ??= Notable(w, s);
            s.Magistrate.Member = t.Id;
            t.Site = s.Id;
            t.Order = null;
            Log(w, "magistrate", $"{f.Leader} sent {t.Name} to keep {SN(w, s.Id)} as its magistrate", new(Faction: f.Id, Site: s.Id));
            return OrderResult.Success();
        },
        ["dismiss_magistrate"] = (w, f, m, o) =>
        {
            var s = PlaceOf(w, o);
            if (s is null || s.Owner != f.Id) return Fail("not one of your places");
            if (!Keeps(w, f, m, s)) return Fail("the ruler, the steward or the governor of the place decides who keeps it");
            if (s.Magistrate?.Member is null) return Fail("its notable keeps it");
            s.Magistrate.Member = null;
            return OrderResult.Success();
        },
    };
}
