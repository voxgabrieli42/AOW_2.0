using System.Globalization;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// The bounds of the strategic map in the game's own units.
/// </summary>
public sealed record GameBounds(double MinX, double MaxX, double MinZ, double MaxZ)
{
    public JObj ToJson() => new JObj().Add("minX", MinX).Add("maxX", MaxX).Add("minZ", MinZ).Add("maxZ", MaxZ);
}

/// <summary>
/// What everybody may know of the world, as the desktop client and the web map read it (strategic-server/src/mapapi.js): the places, the nations
/// and their power, the armies and caravans, the battles and the public events. Secrets stay out of it (<see cref="IsHidden"/>).
/// </summary>
public static class PublicMap
{
    static readonly string[] Rows = ["North", "Central", "South"], Columns = ["West", "", "East"];

    public static readonly (string Slug, string Name)[] Regions =
    [
        .. from r in Rows
           from c in Columns
           let name = r == "Central" ? (c.Length > 0 ? $"{c}ern Marches" : "Heartland") : c.Length > 0 ? $"{r}-{c}" : $"{r}lands"
           select (name.ToLowerInvariant().Replace(' ', '-'), name),
    ];

    static readonly (string Key, double Weight, Func<Standing, double> Of)[] Parts =
    [
        ("military", 300, f => f.Troops * (0.5 + f.Cohesion / 200)),
        ("territory", 250, f => f.Places + f.Towns + 2 * f.Cities),
        ("economy", 200, f => Math.Max(0, f.Cats)),
        ("diplomacy", 150, f => f.Influence),
        ("trade", 100, f => f.Routes),
    ];

    sealed record Standing(int Id, JObj Shown, double Troops, double Cohesion, int Places, int Towns, int Cities, double Cats, int Influence, int Routes);

    static double R(double v) => JsMath.Round(v);

    internal static double Fixed1(double v) => double.Parse(JsNumber.ToFixed(v, 1), CultureInfo.InvariantCulture);

    static JNode N(double? v) => v is double d ? new JNum(d) : JNull.Instance;

    static JNode S(string? v) => v is not null ? new JStr(v) : JNull.Instance;

    static JArr Arr<T>(IEnumerable<T> items, Func<T, JNode> each) => new([.. items.Select(each)]);

    static JArr Ids(IEnumerable<int> ids) => Arr(ids, i => new JNum(i));

    public static bool IsHidden(string category) => category is "intrigue" or "presence" or "edict";

    public static int RegionOf(World w, Site s) => (int)Math.Min(2, Math.Floor(s.Y / w.Size * 3)) * 3 + (int)Math.Min(2, Math.Floor(s.X / w.Size * 3));

    /// <summary>
    /// The colour of a nation's pieces and places: golden-angle hues keep neighbours in the list far apart.
    /// </summary>
    public static string ColourOf(int id)
    {
        double h = id * 137.508 % 360, s = 0.55 + 0.12 * (id % 3), l = 0.5 + 0.07 * ((id >> 1) % 3), a = s * Math.Min(l, 1 - l);
        string F(double n)
        {
            double k = (n + h / 30) % 12;
            return ((int)R(255 * (l - a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1))))).ToString("x2", CultureInfo.InvariantCulture);
        }
        return $"#{F(0)}{F(8)}{F(4)}";
    }

    /// <summary>
    /// The nations, the strongest first. Each part of their power is measured against the strongest of the moment.
    /// </summary>
    public static JArr Nations(World w)
    {
        var rows = new List<Standing>();
        foreach (var f in w.Factions.Values)
        {
            var sites = Sim.SitesOf(w, f);
            var armies = Armies.ArmiesOf(w, f.Id);
            var ruler = Hierarchy.RulerOf(f);
            var regions = new JObj();
            foreach (var g in sites.GroupBy(s => RegionOf(w, s))) regions.Add(Regions[g.Key].Slug, g.Count());
            var routes = w.Routes.Values.Where(r => r.A == f.Id || r.B == f.Id).ToList();
            var allies = w.Factions.Keys.Where(g => g != f.Id && Sim.Allied(w, f.Id, g)).ToList();
            var vassals = w.Vassals.Where(v => v.Value.Lord == f.Id).Select(v => v.Key).ToList();
            int? lord = w.Vassals.Get(f.Id)?.Lord;
            double garrison = 0, field = 0, volume = 0;
            foreach (var s in sites) garrison += s.Garrison;
            foreach (var a in armies) field += a.Troops;
            foreach (var r in routes) volume += r.Volume;
            int towns = sites.Count(s => s.Tier == 3), cities = sites.Count(s => s.Tier == 4), influence = Math.Max(0, 3 * allies.Count + 4 * vassals.Count + routes.Count - (lord is not null ? 3 : 0));
            var o = new JObj().Add("id", f.Id).Add("name", f.Name).Add("colour", ColourOf(f.Id)).Add("banner", WorldJson.Kept(f.Extra?["banner"]) ?? JNull.Instance).Add("kind", f.Kind)
                .Add("rank", Sim.RankOf(sites.Count)).Add("ruler", new JObj().Add("title", Hierarchy.TitleOf(f, sites.Count)).Add("name", S(ruler?.Name)))
                .Add("places", sites.Count).Add("cities", cities).Add("towns", towns).Add("occupation", Fixed1(100.0 * sites.Count / w.Sites.Count)).Add("regions", regions)
                .Add("armies", armies.Count).Add("troops", R(garrison + field)).Add("fieldTroops", R(field)).Add("population", R(Sim.PopOf(w, f)))
                .Add("cats", R(f.Treasury)).Add("routes", routes.Count).Add("tradeVolume", R(volume)).Add("allies", Ids(allies))
                .Add("wars", Ids(w.Wars.Values.Where(x => x.A == f.Id || x.B == f.Id).Select(x => x.A == f.Id ? x.B : x.A))).Add("vassals", Ids(vassals)).Add("lord", N(lord))
                .Add("influence", influence).Add("cohesion", R(f.Cohesion)).Add("capital", f.Capital).Add("open", f.Ai);
            rows.Add(new Standing(f.Id, o, R(garrison + field), R(f.Cohesion), sites.Count, towns, cities, R(f.Treasury), influence, routes.Count));
        }
        double[] best = [.. Parts.Select(p => rows.Select(p.Of).Append(0).Max())];
        var scored = rows.Select(f =>
        {
            var power = new JObj();
            double score = 0;
            for (int i = 0; i < Parts.Length; i++)
            {
                double part = best[i] > 0 ? R(Parts[i].Weight * Parts[i].Of(f) / best[i]) : 0;
                power.Add(Parts[i].Key, part);
                score += part;
            }
            f.Shown.Add("power", power).Add("score", score);
            return (f.Id, f.Shown, Score: score);
        });
        return Arr(scored.OrderByDescending(f => f.Score).ThenBy(f => f.Id), f => f.Shown);
    }

    /// <summary>
    /// How each nation stands, by its id: the numbers of <see cref="Nations"/> for a view.
    /// </summary>
    internal static Dictionary<int, Hosting.NationStanding> Standings(World w)
    {
        static JNode Field(JNode of, string name) => ((JObj)of).Fields.First(f => f.Key == name).Value;
        static int Number(JNode of, string name) => (int)((JNum)Field(of, name)).Value;
        static List<int> Ids(JNode of, string name) => [.. ((JArr)Field(of, name)).Items.Select(i => (int)((JNum)i).Value)];
        return Nations(w).Items.ToDictionary(n => Number(n, "id"), n =>
        {
            var power = Field(n, "power");
            return new Hosting.NationStanding(Number(n, "score"), Number(power, "military"), Number(power, "territory"), Number(power, "economy"), Number(power, "diplomacy"), Number(power, "trade"),
                Number(n, "troops"), Ids(n, "allies"), Ids(n, "wars"));
        });
    }

    /// <summary>
    /// What moves on the map: armies in the field and caravans.
    /// </summary>
    public static JArr Assets(World w)
    {
        var items = new List<JNode>();
        foreach (var a in w.Armies.Values)
        {
            var s = w.Sites[a.Site];
            var n = a.Path.Count > 0 ? w.Sites[a.Path[0]] : null;
            double k = n is not null ? Math.Min(1, a.Progress / Math.Max(1, Armies.HopCost(w, a.Site, a.Path[0]))) : 0;
            var g = w.Factions.Get(a.Faction) is { } f ? Hierarchy.MemberOf(f, a.General) : null;
            items.Add(new JObj().Add("kind", "army").Add("id", $"army-{a.Id}").Add("faction", a.Faction).Add("x", Fixed1(s.X + (n is not null ? (n.X - s.X) * k : 0)))
                .Add("y", Fixed1(s.Y + (n is not null ? (n.Y - s.Y) * k : 0))).Add("site", a.Site).Add("target", N(a.Target)).Add("mission", a.Mission)
                .Add("unit", Units.SizeOf(a.Troops).Type).Add("troops", R(a.Troops)).Add("morale", R(a.Morale)).Add("general", S(g?.Name)));
        }
        foreach (var r in w.Routes.Values) // a caravan walks the route and back, one place a day
        {
            int n = r.Path.Count - 1, t = n > 0 ? w.Tick % (2 * n) : 0;
            var s = w.Sites[r.Path[t <= n ? t : 2 * n - t]];
            items.Add(new JObj().Add("kind", "caravan").Add("id", $"caravan-{r.A}-{r.B}").Add("faction", r.A).Add("partner", r.B).Add("x", Fixed1(s.X)).Add("y", Fixed1(s.Y))
                .Add("site", s.Id).Add("guard", r.Guard).Add("path", Ids(r.Path)));
        }
        return new JArr(items);
    }

    static JObj Event(World w, GameEvent e)
    {
        var s = e.Site is int site ? w.Sites[site] : null;
        return new JObj().Add("id", e.Seq).Add("day", e.Tick).Add("type", e.Type).Add("category", e.Category).Add("title", e.Text)
            .Add("region", S(s is not null ? Regions[RegionOf(w, s)].Slug : null)).Add("site", N(s?.Id)).Add("x", N(s is not null ? Fixed1(s.X) : null)).Add("y", N(s is not null ? Fixed1(s.Y) : null))
            .Add("factions", Ids(((int?[])[e.A, e.B, e.Faction]).OfType<int>().Distinct()));
    }

    /// <summary>
    /// One document with all the clients draw. A place's garrison is given as a traveller sees it, to the nearest ten: what spies report is the rest.
    /// </summary>
    public static JObj Document(World w, GameBounds? game, double? daysPerSecond, int events = 300) => new JObj()
        .Add("v", 1).Add("day", w.Tick).Add("season", Armies.SeasonOf(w.Tick)).Add("size", w.Size).Add("seq", w.Seq).Add("daysPerSecond", N(daysPerSecond))
        .Add("game", game is not null ? game.ToJson() : JNull.Instance).Add("regions", Arr(Regions, r => new JObj().Add("slug", r.Slug).Add("name", r.Name)))
        .Add("sites", Arr(w.Sites, s => new JObj().Add("id", s.Id).Add("name", S(s.Name)).Add("x", Fixed1(s.X)).Add("y", Fixed1(s.Y)).Add("owner", N(s.Owner)).Add("tier", s.Tier)
            .Add("terrain", s.Terrain).Add("garrison", R(s.Garrison / 10) * 10).Add("region", RegionOf(w, s))))
        .Add("factions", Nations(w)).Add("assets", Assets(w)).Add("battles", Arr(Battles.BattlesShown(w), b => Realm.ShowBattle(w, b)))
        .Add("wars", Arr(w.Wars.Values, x => new JObj().Add("a", x.A).Add("b", x.B).Add("since", x.Start).Add("civil", x.Civil)))
        .Add("alliances", Arr(w.Alliances, k => Ids(k.Split('-').Select(int.Parse))))
        .Add("events", Arr(w.Events.Where(e => !IsHidden(e.Category)).TakeLast(events).Reverse(), e => Event(w, e)))
        .Add("players", Arr(w.Accounts.Values, a => new JObj().Add("name", a.Name).Add("online", a.Online).Add("faction", N(a.Faction)))); // never where they are
}
