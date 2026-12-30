using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// Horses (horses.js, docs/mechanics/HORSES.md). Wild herds live round every place, as many as its land carries: plains feed many, hills fewer, forest,
/// desert and mountain few, a swamp hardly any. Horse trainers (a job of the court, like any other) break them in for their nation, at the place
/// where they are; the nation keeps the horses in its stables, and its armies ride them. A mounted army charges harder where the ground lets it
/// (<see cref="Battles.KitEffect"/>) and marches faster (<see cref="Units.MarchFactor"/>); horses fall with the men, and those that come home
/// go back to the stables.
/// </summary>
public static class HorseRules
{
    /// <summary>Wild horses the best land carries round one place.</summary>
    public const double Cap = 300;

    /// <summary>A new world's herds, of what the land carries.</summary>
    public const double Start = 0.6;

    /// <summary>A small herd's growth a day.</summary>
    public const double Growth = 0.004;

    /// <summary>Of what the land carries, wander in each day, so an emptied land is not empty for good.</summary>
    public const double Strays = 0.0002;

    /// <summary>A trainer breaks in <c>Tame x (0.5 + skill)</c> horses a day.</summary>
    public const double Tame = 0.4;

    /// <summary>Of the herd, the most all the trainers of a place take in a day.</summary>
    public const double CatchShare = 0.02;

    /// <summary>In a nation with no trainer its ruler sees to the horses at the capital, at this share of a trainer's pace.</summary>
    public const double Chief = 0.5;

    /// <summary>Horses a nation can keep for each place it holds; its trainers rest when the stables are full.</summary>
    public const double Stable = 60;

    /// <summary>Of an army's men, the most that ride.</summary>
    public const double Most = 0.5;

    /// <summary>A horse's worth in a charge, where a man counts 1 (a dog 1, a bull 4, an elephant 12).</summary>
    public const double Power = 0.6;

    /// <summary>Of the days of a march, what an army saves when every horse it can use is under a rider.</summary>
    public const double Ride = 0.25;

    /// <summary>
    /// What each kind of land carries, as a share of the best (<c>PASTURE</c>).
    /// </summary>
    public static double Pasture(string terrain) => terrain switch
    {
        "plains" => 1, "hills" => 0.7, "forest" => 0.35, "desert" => 0.25, "mountain" => 0.2, "swamp" => 0.1, _ => 0,
    };

    /// <summary>
    /// The pasture of a place: what a game that hosts the world says of its land (<see cref="Site.Pasture"/>), else its terrain's.
    /// </summary>
    public static double PastureOf(Site s) => s.Pasture ?? Pasture(s.Terrain);

    public static double HerdCap(Site s) => JsMath.Round(Cap * PastureOf(s));

    public static double StablesOf(World w, Faction f) => Stable * Sim.SitesOf(w, f).Count;

    public static List<Member> TrainersAt(Faction f, Site s) =>
        s.Owner == f.Id ? [.. f.Members.Where(m => m.Job == "horse_trainer" && m.Jail is null && m.Site == s.Id)] : [];

    /// <summary>
    /// How many horses an army of that many men takes: those it asks for (all it can use, unless told), of those the nation has.
    /// </summary>
    public static double MountsFor(Faction f, double troops, double? wanted = null) =>
        Math.Max(0, Math.Min(Math.Min(Math.Floor(Sim.Or0(f.Horses)), Math.Floor(troops * Most)), wanted ?? double.PositiveInfinity));

    /// <summary>
    /// How much of a march a mounted army saves: all of <see cref="Ride"/> when half its men ride.
    /// </summary>
    public static double RideFactor(Army army) =>
        Truthy(army.Horses) ? 1 - Ride * Math.Min(1, army.Horses!.Value / (army.Troops * Most)) : 1;

    /// <summary>
    /// JavaScript's truth of a number that may be missing: there, and neither 0 nor NaN.
    /// </summary>
    public static bool Truthy(double? v) => v is double d && d != 0 && !double.IsNaN(d);

    /// <summary>
    /// A day: every herd breeds towards what its land carries, then the trainers take their horses out of it.
    /// </summary>
    public static void StepHorses(World w)
    {
        foreach (var s in w.Sites)
        {
            double cap = HerdCap(s), herd = Sim.Or0(s.Herd);
            s.Herd = cap > 0 ? Math.Min(cap, herd + Growth * herd * (1 - herd / cap) + Strays * cap) : 0;
        }
        foreach (var f in w.Factions.Values)
        {
            double room = StablesOf(w, f) - f.Horses;
            if (room <= 0) continue;

            double left = room;
            if (!f.Members.Any(m => m.Job == "horse_trainer" && m.Jail is null)) // nobody has the trade: the ruler sees to the horses of the capital
            {
                var r = f.Members.Find(m => m.Rank == "ruler");
                var s = f.Capital >= 0 && f.Capital < w.Sites.Count ? w.Sites[f.Capital] : null;
                if (r is not null && r.Jail is null && s?.Owner == f.Id && s.Herd > 0)
                {
                    double took = Math.Min(Math.Min(Chief * Tame * (0.5 + r.Skill), s.Herd * CatchShare), left);
                    s.Herd -= took;
                    f.Horses += took;
                }
                continue;
            }
            foreach (var s in Sim.SitesOf(w, f))
            {
                if (!(s.Herd > 0)) continue;

                double most = s.Herd * CatchShare;
                foreach (var m in TrainersAt(f, s))
                {
                    double took = Math.Min(Math.Min(Tame * (0.5 + m.Skill), most), left);
                    if (took <= 0) break;

                    s.Herd -= took;
                    f.Horses += took;
                    most -= took;
                    left -= took;
                }
            }
        }
    }

    /// <summary>
    /// Where a nation's horse trainers should be: its place with the most pasture, the fewest trainers already there deciding between equals.
    /// </summary>
    public static Site? BestPasture(World w, Faction f, Member? but = null)
    {
        Site? best = null;
        double bestCap = 0;
        int bestThere = 0;
        foreach (var s in Sim.SitesOf(w, f))
        {
            double cap = HerdCap(s);
            int there = f.Members.Count(m => m != but && m.Job == "horse_trainer" && m.Site == s.Id);
            if (cap > bestCap || (cap == bestCap && cap > 0 && there < bestThere)) (best, bestCap, bestThere) = (s, cap, there);
        }
        return best;
    }

    /// <summary>
    /// An army that stands in a place of its own nation takes fresh horses out of the stables: <paramref name="n"/> of them, or all it can use.
    /// </summary>
    public static OrderResult RemountArmy(World w, int armyId, double? n)
    {
        var army = w.Armies.Get(armyId);
        if (army is null) return OrderResult.Fail("unknown army");

        var f = w.Factions.Get(army.Faction)!;
        var s = w.Sites[army.Site];
        if (s.Owner != army.Faction) return OrderResult.Fail("only in a place of your own");
        if (n is not null && !(n >= 1)) return OrderResult.Fail("how many horses?");

        double room = Math.Floor(army.Troops * Most) - Sim.Or0(army.Horses ?? 0);
        if (room < 1) return OrderResult.Fail("it already has all the horses it can use");
        if (!(f.Horses >= 1)) return OrderResult.Fail("the nation has no horses to give");

        double took = Math.Min(Math.Min(room, Math.Floor(f.Horses)), n is double asked ? Math.Floor(asked) : double.PositiveInfinity);
        army.Horses = Sim.Or0(army.Horses ?? 0) + took;
        f.Horses -= took;
        return OrderResult.Success(("horses", took));
    }
}
