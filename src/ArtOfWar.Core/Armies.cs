using System.Text.Json.Nodes;
using ArtOfWar.Core.Js;
using static ArtOfWar.Core.Sim;

namespace ArtOfWar.Core;

/// <summary>
/// A season: how much slower armies march, and how much faster they wear out away from home.
/// </summary>
public sealed record Season(double Move, double Attr);

/// <summary>
/// Armies (strategic-server/src/armies.js): mobile forces raised from garrisons, led by a general from the court, that march across the
/// map, live off supply, besiege places and fight field battles.
/// </summary>
public static class Armies
{
    static readonly Dictionary<string, double> TerrainMove = new()
    {
        ["plains"] = 1, ["forest"] = 1.3, ["desert"] = 1.2, ["hills"] = 1.5, ["swamp"] = 1.8, ["mountain"] = 2.2,
    };

    public static readonly string[] SeasonNames = ["spring", "summer", "autumn", "winter"];

    static readonly Dictionary<string, Season> Seasons = new()
    {
        ["spring"] = new(1.1, 1), ["summer"] = new(1, 1), ["autumn"] = new(1, 1), ["winter"] = new(1.5, 1.6),
    };

    public static string SeasonOf(int tick) => SeasonNames[(int)Math.Floor(tick % 360 / 90.0)];

    static OrderResult Fail(string reason) => OrderResult.Fail(reason);

    public static List<Army> ArmiesOf(World w, int fid) => [.. w.Armies.Values.Where(a => a.Faction == fid)];

    public static int MaxArmies(World w, Faction f) => 1 + (int)Math.Floor(SitesOf(w, f).Count / 3.0);

    public static double HopCost(World w, int from, int to)
    {
        var a = w.Sites[from];
        var b = w.Sites[to];
        return Math.Max(1, JsMath.Round((JsMath.Hypot(a.X - b.X, a.Y - b.Y) / 100) * TerrainMove.GetValueOrDefault(b.Terrain ?? "", double.NaN) * Seasons[SeasonOf(w.Tick)].Move));
    }

    /// <summary>
    /// An army may enter its own land, allied land, empty land and the land of enemies it is at war with; with <paramref name="cross"/> also the
    /// land of nations at peace with it (an army ordered across it keeps <see cref="Army.Cross"/> until it stops, and that is the default).
    /// </summary>
    static bool Passable(World w, Army army, int id, bool? cross = null)
    {
        var o = w.Sites[id].Owner;
        return o is not int i || i == army.Faction || Allied(w, army.Faction, i) || AtWar(w, army.Faction, i) || ((cross ?? army.Cross == true) && Cities.Crossable(w, army, i));
    }

    internal static List<int>? FindPath(World w, Army army, int target, bool cross = false)
    {
        var prev = new Dictionary<int, int?> { [army.Site] = null };
        var q = new Queue<int>();
        q.Enqueue(army.Site);
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            if (c == target) break;
            foreach (int n in w.Sites[c].Neighbors)
            {
                if (prev.ContainsKey(n) || !Passable(w, army, n, cross)) continue;
                prev[n] = c;
                q.Enqueue(n);
            }
        }
        if (!prev.ContainsKey(target)) return null;

        var path = new List<int>();
        for (int c = target; c != army.Site; c = prev[c]!.Value) path.Insert(0, c);
        return path;
    }

    /// <summary>
    /// What its general is worth to an army, in battle <paramref name="b"/> if it fights in one: a general in single combat, or gone from the
    /// field, leads nobody.
    /// </summary>
    static double GeneralFactor(Faction f, Army army, Battle? b = null)
    {
        if (Duels.AwayFrom(b, army, army.General)) return 0.8 * Units.EliteFactor(army);
        var m = army.General is not null ? Hierarchy.MemberOf(f, army.General) : null;
        return (m is not null ? 0.8 + 0.4 * m.Skill : 0.8) * Units.CommandBonus(f, army) * Units.EliteFactor(army);
    }

    static HashSet<int> BusyGenerals(World w, int fid) => [.. ArmiesOf(w, fid).Where(a => a.General is not null).Select(a => a.General!.Value)];

    static (string? Err, int? Id) ChooseGeneral(World w, Faction f, int? wanted)
    {
        var busy = BusyGenerals(w, f.Id);
        if (wanted is not null)
        {
            var m = Hierarchy.MemberOf(f, wanted);
            if (m is null) return ("unknown general", null);
            if (m.Jail is not null || busy.Contains(m.Id) || Hierarchy.RankLevel[m.Rank] < 2 || (m.Rank == "ruler" && !Units.InPerson(w, f)) || Empires.Minor(w, m) || m.Mission is not null)
                return ("that member cannot lead an army right now", null);
            return (null, m.Id);
        }
        static double Score(Member m) => (m.Rank == "marshal" ? 3 : m.Job == "soldier" ? 2 : 1) * 10 + m.Skill * 5 + m.Loyalty * 0.05;
        var best = f.Members.Where(m => m.Jail is null && !busy.Contains(m.Id) && m.Rank != "ruler" && Hierarchy.RankLevel[m.Rank] >= 2 && !Empires.Minor(w, m) && m.Mission is null
                && (string.IsNullOrEmpty(m.Office) || m.Office == "field_commander" || m.Office == "cavalry_general"))
            .ToList().SortJs((a, b) => Score(b) - Score(a)).FirstOrDefault();
        return (null, best?.Id);
    }

    /// <summary>
    /// Raises an army. <paramref name="kit"/>: what it takes along (battle.js KIT); <paramref name="levy"/>: fresh recruits, half the price,
    /// and quicker to panic.
    /// </summary>
    public static OrderResult RaiseArmy(World w, int factionId, int? from, double? troops, int? general = null, bool escort = false, JsonNode? kit = null, bool levy = false,
        double? horses = null)
    {
        var f = w.Factions.Get(factionId);
        var s = from is int fi && fi >= 0 && fi < w.Sites.Count ? w.Sites[fi] : null;
        if (f is null) return Fail("unknown faction");
        if (s is null || s.Owner != factionId) return Fail("not one of your places");
        if (ArmiesOf(w, factionId).Count(a => a.Detached != true) >= MaxArmies(w, f)) return Fail("you cannot field more armies");
        double n = Math.Floor(troops ?? s.Garrison * 0.6);
        if (n < 5) return Fail("too few troops to form an army");
        if (n > s.Garrison * 0.8) return Fail("the garrison cannot spare that many");
        var gear = Battles.CleanKit(kit, n);
        if (gear.Err is not null) return Fail(gear.Err);
        double price = (levy ? 1 : 2) * n + gear.Cost;
        if (horses is not null && !(horses >= 0)) return Fail("how many horses?");
        if (horses > Math.Floor(n * HorseRules.Most)) return Fail($"an army of {N(n)} can mount at most {N(Math.Floor(n * HorseRules.Most))}");
        if (Empires.Available(f, "war") < price) return Fail(gear.Cost != 0 ? $"not enough gold to equip them ({N(price)})" : "not enough gold to equip them");
        var (err, id) = ChooseGeneral(w, f, general);
        if (err is not null) return Fail(err);
        var leader = id is not null ? Hierarchy.MemberOf(f, id) : null;
        double elite = escort && leader?.Rank == "ruler" && f.Empire is not null && s.Id == f.Capital ? Math.Floor(f.Empire.Guard * 0.8) : 0; // the capital army goes with the emperor
        s.Garrison -= n;
        Empires.Spend(f, "war", price);
        if (Or0(elite) != 0) f.Empire!.Guard -= elite;
        double mounts = HorseRules.MountsFor(f, n + elite, horses is double asked ? Math.Floor(asked) : null); // horses.js: all it can use, unless told
        if (mounts != 0) f.Horses -= mounts;
        var army = new Army
        {
            Id = w.NextArmyId++, Faction = factionId, General = id, Troops = n + elite, Elite = Or0(elite) != 0 ? elite : null, Morale = leader?.Rank == "ruler" ? 92 : 80,
            Supply = 20, Site = s.Id, Path = [], Progress = 0, Mission = "idle", Target = null, Born = w.Tick, IdleSince = w.Tick, Fought = 0, Kit = gear.Kit,
            Levy = levy ? true : null, Horses = mounts != 0 ? mounts : null,
        };
        w.Armies.Set(army.Id, army);
        var gm = id is not null ? Hierarchy.MemberOf(f, id) : null;
        if (n >= 20 || !(f.Ai || f.Bot)) // small raids are not news
        {
            string under = gm is not null ? $" under {gm.Rank} {gm.Name}{(gm.Rank == "ruler" ? " in person" : "")}" : " with no appointed general";
            Log(w, "army_raised", $"{f.Name} raised an army of {N(n + elite)} at {SN(w, s.Id)}{under}", new(Faction: factionId, Site: s.Id));
        }
        return OrderResult.Success(("army", army.Id), ("general", id));
    }

    /// <summary>
    /// With <paramref name="cross"/> also through the land of nations at peace with it, which is war on each of them as the army comes in. Without
    /// it such a road is refused, and the answer names those nations.
    /// </summary>
    public static OrderResult MarchArmy(World w, int armyId, int? target, bool cross = false)
    {
        var army = w.Armies.Get(armyId);
        if (army is null) return Fail("unknown army");
        if (target is not int t || t < 0 || t >= w.Sites.Count) return Fail("unknown place");
        if (t == army.Site) return Fail("already there");
        var path = FindPath(w, army, t);
        if (path is not null) army.Cross = null;
        else
        {
            path = FindPath(w, army, t, true);
            if (path is null) return Fail("no passable route there");
            var lands = new List<int>();
            foreach (int id in path)
            {
                if (w.Sites[id].Owner is int g && g != army.Faction && !Allied(w, army.Faction, g) && !AtWar(w, army.Faction, g) && !lands.Contains(g)) lands.Add(g);
            }
            if (!cross)
                return OrderResult.Fail($"that road crosses the land of {string.Join(" and ", lands.Select(g => w.Factions.Get(g)!.Name))}: marching there is an act of war", ("code", "crossing"), ("lands", lands));
            army.Cross = true;
        }
        army.Path = path;
        army.Target = t;
        army.Progress = 0;
        var o = w.Sites[t].Owner;
        army.Mission = o is int oi && oi != army.Faction && AtWar(w, army.Faction, oi) ? "attack" : "march";
        double days = 0;
        for (int i = 0; i < path.Count; i++) days += HopCost(w, i > 0 ? path[i - 1] : army.Site, path[i]);
        return OrderResult.Success(("days", days), ("hops", path.Count));
    }

    public static OrderResult RetreatArmy(World w, int armyId)
    {
        var army = w.Armies.Get(armyId);
        if (army is null) return Fail("unknown army");
        var own = SitesOf(w, w.Factions.Get(army.Faction)!).Select(s => s.Id).ToHashSet();
        if (own.Count == 0) return Fail("nowhere to retreat to");
        var prev = new Dictionary<int, int?> { [army.Site] = null };
        var q = new Queue<int>();
        q.Enqueue(army.Site);
        int? goal = own.Contains(army.Site) ? army.Site : null;
        while (q.Count > 0 && goal is null)
        {
            int c = q.Dequeue();
            foreach (int n in w.Sites[c].Neighbors)
            {
                if (prev.ContainsKey(n) || !Passable(w, army, n)) continue;
                prev[n] = c;
                if (own.Contains(n))
                {
                    goal = n;
                    break;
                }
                q.Enqueue(n);
            }
        }
        if (goal is not int g) return Fail("cut off");
        var path = new List<int>();
        for (int c = g; c != army.Site; c = prev[c]!.Value) path.Insert(0, c);
        army.Path = path;
        army.Target = g;
        army.Mission = "return";
        army.Progress = 0;
        return OrderResult.Success();
    }

    public static OrderResult DisbandArmy(World w, int armyId)
    {
        var army = w.Armies.Get(armyId);
        if (army is null) return Fail("unknown army");
        var s = w.Sites[army.Site];
        w.Armies.Delete(armyId);
        if (s.Owner == army.Faction) SendHome(w, army, s); // the soldiers go back to the garrison
        return OrderResult.Success(("returned", s.Owner == army.Faction ? JsMath.Round(army.Troops) : 0));
    }

    /// <summary>
    /// What is left of the capital army goes back to the palace; the wounded come home too.
    /// </summary>
    static void SendHome(World w, Army army, Site s)
    {
        var f = w.Factions.Get(army.Faction)!;
        double elite = f.Empire is not null ? Math.Min(Or0(army.Elite ?? 0), army.Troops) : 0;
        if (Or0(elite) != 0) f.Empire!.Guard += elite;
        s.Garrison += army.Troops - elite + Or0(army.Wounded ?? 0);
        if (HorseRules.Truthy(army.Horses)) f.Horses = Or0(f.Horses) + army.Horses!.Value; // and the horses go back to the stables
    }

    // ───────────── Per-day simulation ─────────────

    static void Rout(World w, Army army, Faction f)
    {
        var gm = army.General is not null ? Hierarchy.MemberOf(f, army.General) : null;
        army.Troops *= 0.7;
        army.Morale = 30;
        f.ArmyCooldown = w.Tick + 25; // a beaten nation needs time to recover
        if (HorseRules.Truthy(army.Horses)) army.Horses = Math.Floor(army.Horses!.Value * 0.7 + 0.5);
        string lost = "";
        if (gm?.Rank == "ruler")
        {
            if (gm.Kind != "player" && w.Rng.Chance(0.12))
            {
                army.General = null;
                lost = $"; {gm.Name} fell at the head of the troops";
                Hierarchy.SucceedRuler(w, f);
            }
        }
        else if (gm is not null && w.Rng.Chance(0.25))
        {
            f.Members.SpliceOut(gm);
            army.General = null;
            lost = $"; general {gm.Name} was lost in the rout";
        }
        Log(w, "army_routed", $"The army of {f.Name} broke and fled from {SN(w, army.Site)}{lost}", new(Faction: f.Id, Site: army.Site));
        if (army.Troops < 3)
        {
            w.Armies.Delete(army.Id);
            return;
        }
        RetreatArmy(w, army.Id);
    }

    static double Power(World w, Army x, Faction f, Site site, Battle? b) =>
        x.Troops * (0.5 + x.Morale / 200) * GeneralFactor(f, x, b) * Battles.KitEffect(x, Ground.Of(site)).Attack * (site.Owner == x.Faction ? 1.2 * site.Defense : 1)
            * Duels.Fervour(w, b, x);

    static void FieldBattle(World w, Army a, Army b, Battle? battle)
    {
        var fa = w.Factions.Get(a.Faction)!;
        var fb = w.Factions.Get(b.Faction)!;
        var site = w.Sites[a.Site];
        var ta = Units.TacticsOf(fa, a);
        var tb = Units.TacticsOf(fb, b);
        double pa = Power(w, a, fa, site, battle) * (ta.Attack + ta.Defence) / 2, pb = Power(w, b, fb, site, battle) * (tb.Attack + tb.Defence) / 2;
        double la = (Power(w, b, fb, site, battle) * tb.Attack * 0.15 * ta.Loss / ta.Defence) * w.Rng.Range(0.8, 1.2);
        double lb = (Power(w, a, fa, site, battle) * ta.Attack * 0.15 * tb.Loss / tb.Defence) * w.Rng.Range(0.8, 1.2);
        double a0 = a.Troops, b0 = b.Troops;
        a.Troops = Math.Max(0, a.Troops - la);
        b.Troops = Math.Max(0, b.Troops - lb);
        Battles.Casualties(w, battle, a, a0 - a.Troops, b);
        Battles.Casualties(w, battle, b, b0 - b.Troops, a);
        Battles.WearKit(a, a0);
        Battles.WearKit(b, b0);
        a.Morale = Clamp(a.Morale + (pa >= pb ? -1 : -6), 0, 100);
        b.Morale = Clamp(b.Morale + (pb > pa ? -1 : -6), 0, 100);
        if (w.Wars.TryGet(Key(a.Faction, b.Faction), out var war))
        {
            war.Exh[a.Faction] += la * 0.02;
            war.Exh[b.Faction] += lb * 0.02;
            if (a.Fought % 5 == 0)
            {
                int k = pa >= pb ? a.Faction : b.Faction;
                war.Score[k] += 0.5;
            }
        }
        a.Fought++;
        b.Fought++;
        if (a.Fought == 1) Log(w, "army_battle", $"The armies of {fa.Name} and {fb.Name} clashed at {SN(w, a.Site)}", new(A: a.Faction, B: b.Faction, Site: a.Site));
    }

    /// <summary>
    /// The troops of an army that take a place, as sim.js <c>capture</c> sees them.
    /// </summary>
    sealed class Adapter(double garrison) : IGarrison
    {
        public double Garrison { get; set; } = garrison;
    }

    static void SiegeRound(World w, Army army, Faction f, Site here, Battle? battle)
    {
        var def = w.Factions.Get(here.Owner!.Value)!;
        var tac = Units.TacticsOf(f, army);
        var kit = Battles.KitEffect(army, Ground.Of(here), siege: true);
        double a = tac.Attack * army.Troops * (0.5 + army.Morale / 200) * GeneralFactor(f, army, battle) * (army.Supply > 0 ? 1 : 0.6) * kit.Attack * Duels.Fervour(w, battle, army);
        bool opened = Spies.Betray(w, f, here); // one of theirs inside opens the gate
        // ladders and trebuchets, and spies who know where the works are weak
        double works = opened ? 1 : 1 + WorksOf(here) * Math.Max(0, 1 - tac.Works - kit.Works) * (Spies.FreshIntel(w, f, here.Id) is not null ? 0.85 : 1);
        var keeper = Cities.MagistrateOf(w, here); // a good magistrate holds a place better
        double d = (here.Garrison + here.Pop * 0.02 + Colonies.Militia(here)) * here.Defense * works * Hierarchy.GetMods(def).Defense * (keeper is { } k ? 0.9 + 0.2 * k.Skill : 1);
        double dmgDef = (a * 0.12 * w.Rng.Range(0.8, 1.2)) / (works * here.Defense);
        // storming walls is costly; ladders help; towers shoot
        double dmgAtk = (d * 0.1 * tac.Loss / tac.Defence) * w.Rng.Range(0.8, 1.2) + (opened ? 0 : army.Troops * 0.008 * (here.Buildings["wall"] + here.Buildings["fort"]) * kit.Toll) + army.Troops * VolleyOf(here); // storming walls is costly, unless the gate was opened
        double g0 = here.Garrison;
        here.Garrison = Math.Max(0, here.Garrison - ShareLoss(here, dmgDef));
        Battles.GarrisonLoss(w, battle, g0 - here.Garrison, army);
        if (here.Garrison == 0) here.Pop = Math.Max(1, here.Pop - dmgDef * 0.1);
        double t0 = army.Troops;
        army.Troops = Math.Max(0, army.Troops - dmgAtk);
        Battles.Casualties(w, battle, army, t0 - army.Troops, null, siege: true);
        Battles.WearKit(army, t0);
        army.Morale = Clamp(army.Morale + (dmgDef > dmgAtk ? 2 : -2) - 0.4, 0, 100); // a long siege wears morale down
        if (w.Wars.TryGet(Key(f.Id, def.Id), out var war))
        {
            war.Exh[f.Id] += dmgAtk * 0.02;
            war.Exh[def.Id] += dmgDef * 0.02;
        }
        if (here.Garrison < 0.5 && army.Troops > 3)
        {
            var adapter = new Adapter(army.Troops);
            Capture(w, adapter, here, f, def, army.Troops);
            army.Troops = adapter.Garrison;
            army.Morale = Clamp(army.Morale + 10, 0, 100);
            army.Supply = Math.Min(20, army.Supply + 5);
            army.Mission = "idle";
            army.IdleSince = w.Tick;
            army.Path = [];
        }
    }

    public static void StepArmies(World w)
    {
        if (w.Armies.Size == 0)
        {
            if (w.Battles is { Size: > 0 }) Battles.StepBattles(w);
            return;
        }
        var season = Seasons[SeasonOf(w.Tick)];
        foreach (var army in w.Armies.Values.ToList())
        {
            var f = w.Factions.Get(army.Faction);
            if (f is null || !w.Armies.Has(army.Id))
            {
                w.Armies.Delete(army.Id);
                continue;
            }
            if (army.General is not null)
            {
                var m = Hierarchy.MemberOf(f, army.General);
                if (m is null || m.Jail is not null) army.General = null;
            }
            Empires.Spend(f, "war", army.Troops * 0.05);
            Units.SettleUnits(army);
            var tac = Units.TacticsOf(f, army);
            if (Or0(army.Elite ?? 0) != 0) army.Elite = Math.Min(army.Elite!.Value, army.Troops);
            if (f.Treasury < 0)
            {
                army.Morale = Clamp(army.Morale - 1.5, 0, 100);
                army.Troops *= 0.99;
            }
            var here = w.Sites[army.Site];
            bool friendly = here.Owner == f.Id || (here.Owner is int ho && Allied(w, f.Id, ho));
            if (friendly)
            {
                army.Supply = Math.Min(20, army.Supply + 3);
            }
            else
            {
                army.Supply = Math.Min(20, army.Supply - (season.Attr > 1 ? 1.5 : 1) + tac.Supply);
                if (army.Supply <= 0)
                {
                    army.Troops *= 1 - 0.03 * season.Attr;
                    army.Morale = Clamp(army.Morale - 2, 0, 100);
                }
            }
            if (Or0(tac.Morale) != 0) army.Morale = Clamp(army.Morale + tac.Morale, 0, 90);
            // Armies of warring nations at the same place fight a field battle first.
            bool engaged = false;
            foreach (var other in w.Armies.Values)
            {
                if (other.Id == army.Id || other.Site != army.Site || !AtWar(w, f.Id, other.Faction)) continue;
                engaged = true;
                if (army.Id < other.Id) // a battle may begin with a parley
                {
                    var b = Battles.JoinBattle(w, army, other.Faction);
                    Battles.JoinBattle(w, other, army.Faction);
                    Battles.Ready(w, b);
                    if (Battles.Fighting(b)) FieldBattle(w, army, other, b);
                }
            }
            if (!engaged) army.Fought = 0;
            bool hostileHere = here.Owner is int owner && owner != f.Id && AtWar(w, f.Id, owner);
            if (!engaged)
            {
                if (hostileHere)
                {
                    army.Mission = "siege";
                    army.Path = [];
                    var b = Battles.Ready(w, Battles.JoinBattle(w, army, here.Owner!.Value), siege: true);
                    if (Battles.Fighting(b)) SiegeRound(w, army, f, here, b);
                }
                else if (army.Path.Count > 0)
                {
                    int next = army.Path[0];
                    if (!Passable(w, army, next))
                    {
                        army.Path = [];
                        army.Mission = "idle";
                        army.IdleSince = w.Tick;
                    }
                    else if (++army.Progress >= Math.Max(1, JsMath.Round(HopCost(w, army.Site, next) * Units.MarchFactor(f, army))))
                    {
                        army.Progress = 0;
                        army.Site = army.Path[0];
                        army.Path.RemoveAt(0);
                        here = w.Sites[army.Site];
                        var o = here.Owner;
                        if (o is int po && po != f.Id && !AtWar(w, f.Id, po) && !Allied(w, f.Id, po)) Cities.ActOfWar(w, army, here); // into the land of a nation at peace with it
                        if (o is int oi && oi != f.Id && AtWar(w, f.Id, oi))
                        {
                            army.Path = [];
                            army.Mission = "siege";
                            army.Cross = null;
                            Log(w, "army_arrived", $"{f.Name}'s army reached {SN(w, army.Site)} and laid siege to it", new(A: f.Id, B: oi, Site: army.Site));
                        }
                        else if (army.Path.Count == 0)
                        {
                            army.Mission = "idle";
                            army.IdleSince = w.Tick;
                            army.Cross = null;
                        }
                    }
                }
                else if (army.Mission != "idle")
                {
                    army.Mission = "idle";
                    army.IdleSince = w.Tick;
                }
            }
            if (!w.Armies.Has(army.Id)) continue;
            if (army.Troops < 3)
            {
                w.Armies.Delete(army.Id);
                if (w.Sites[army.Site].Owner == f.Id) SendHome(w, army, w.Sites[army.Site]); // a spent force simply rejoins the garrison
                else Log(w, "army_routed", $"The army of {f.Name} was destroyed at {SN(w, army.Site)}", new(Faction: f.Id, Site: army.Site));
                continue;
            }
            if (army.Morale < 15 && army.Mission != "return") Rout(w, army, f);
        }
        Battles.StepBattles(w);
        foreach (var army in w.Armies.Values) // hunger and desertion thin the men: no more horses than riders
        {
            if (army.Horses > army.Troops * HorseRules.Most) army.Horses = Math.Floor(army.Troops * HorseRules.Most);
        }
    }

    // ───────────── The AI as commander ─────────────

    static int? PickTarget(World w, Faction f, Army army)
    {
        var dist = new Dictionary<int, int> { [army.Site] = 0 };
        var q = new Queue<int>();
        q.Enqueue(army.Site);
        int? best = null;
        double bestValue = 0;
        double power = army.Troops * (0.5 + army.Morale / 200) * GeneralFactor(f, army);
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            int d = dist[c];
            if (d >= 7) continue;
            foreach (int n in w.Sites[c].Neighbors)
            {
                if (dist.ContainsKey(n) || !Passable(w, army, n)) continue;
                dist[n] = d + 1;
                q.Enqueue(n);
                var s = w.Sites[n];
                if (s.Owner is not int so || so == f.Id || !AtWar(w, f.Id, so)) continue;
                double lvl = Or0(f.Spies[so]), err = Spies.FreshIntel(w, f, n) is not null ? 0.05 : 0.5 * (1 - lvl); // fog of war: spies sharpen the estimate, and a fresh report all but settles it
                double est = (s.Garrison + s.Pop * 0.02) * s.Defense * (1 + WorksOf(s)) * (1 + w.Rng.Range(-err, err));
                if (power / (est + 1) < 1.7) continue; // only attack when clearly stronger
                double value = (1 + s.Pop * 0.02 + (w.Factions.Get(so)?.Capital == n ? 3 : 0)) / (est + 1) / (1 + 0.15 * (d + 1));
                if (best is null || value > bestValue)
                {
                    best = n;
                    bestValue = value;
                }
            }
        }
        return best;
    }

    public static void AiArmies(World w, Faction f)
    {
        if ((w.Tick + f.Id) % 8 != 0) return;

        var ownIds = SitesOf(w, f).Select(s => s.Id).ToHashSet();
        bool atWarNow = w.Wars.Values.Any(x => x.A == f.Id || x.B == f.Id);
        foreach (var a in ArmiesOf(w, f.Id))
        {
            if (a.Mission == "return")
            {
                if (ownIds.Contains(a.Site) && a.Path.Count == 0)
                {
                    if (!atWarNow || a.Troops < 8) DisbandArmy(w, a.Id);
                    else
                    {
                        a.Mission = "idle";
                        a.Morale = Math.Max(a.Morale, 50);
                    }
                }
                continue;
            }
            if (a.Morale < 30 || a.Troops < 5)
            {
                RetreatArmy(w, a.Id);
                continue;
            }
            if (a.Mission == "idle")
            {
                if (ownIds.Contains(a.Site) && f.Horses >= 1) HorseRules.RemountArmy(w, a.Id, null); // fresh horses while it stands at home
                int? t = atWarNow ? PickTarget(w, f, a) : null;
                if (t is not null) MarchArmy(w, a.Id, t);
                else if (ownIds.Contains(a.Site) && w.Tick - a.IdleSince > 30) DisbandArmy(w, a.Id);
                else if (!ownIds.Contains(a.Site) && w.Tick - a.IdleSince > 10) RetreatArmy(w, a.Id);
            }
        }
        if (f.Empire is not null) Units.AiCommanders(w, f);
        if (atWarNow && Empires.Available(f, "war") > 150 && (f.ArmyCooldown ?? 0) <= w.Tick && ArmiesOf(w, f.Id).Count(a => a.Detached != true) < MaxArmies(w, f))
        {
            var src = SitesOf(w, f).Where(s => s.Garrison >= 14).ToList().SortJs((a, b) => b.Garrison - a.Garrison).FirstOrDefault();
            if (src is null) return;

            var r0 = Hierarchy.RulerOf(f)!;
            bool self = f.Empire is not null && src.Id == f.Capital && r0.Jail is null && !Empires.Minor(w, r0) && !ArmiesOf(w, f.Id).Any(a => a.General == r0.Id)
                && w.Rng.Chance(f.Archetype == "warmonger" ? 0.5 : 0.1); // the emperor rides out
            var r = self
                ? RaiseArmy(w, f.Id, src.Id, Math.Floor(src.Garrison * 0.6), general: r0.Id, escort: true)
                : RaiseArmy(w, f.Id, src.Id, Math.Floor(src.Garrison * 0.6));
            if (!r.Ok) return;

            int id = (int)r["army"]!;
            int? t = PickTarget(w, f, w.Armies.Get(id)!);
            if (t is not null) MarchArmy(w, id, t);
            else DisbandArmy(w, id);
        }
    }
}
