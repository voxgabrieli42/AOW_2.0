namespace ArtOfWar.Core.Hosting;

/// <summary>
/// One place a nation holds, as the game is told of it (<see cref="CityFeed.Places"/>).
/// </summary>
/// <param name="X">Where it stands in the game's world, with <paramref name="Z"/>, to a tenth of a unit.</param>
/// <param name="Magistrate">The name of who keeps it; null when nobody does.</param>
/// <param name="Played">Its magistrate is a player's own character: nobody stands in for them in the game.</param>
/// <param name="Skill">The magistrate's skill, 0 to 100.</param>
/// <param name="Siege">An army at war with its owner is at the place.</param>
/// <param name="Threat">Such an army is at the place or a day's march from it.</param>
/// <param name="Opened">One of the besiegers' spies opened its gate within the last <see cref="CityFeed.Opened"/> days.</param>
public sealed record TownState(int Id, string? Name, double X, double Z, int Owner, string Nation, string? Magistrate, bool Played, double? Skill, double? Loyalty,
    bool Siege, bool Threat, bool Opened, bool Occupied, double Unrest, int Walls, int Gates, int Towers, int Turrets);

/// <summary>
/// What the magistrates in the game need to know of their places (docs/mechanics/CITIES.md "In the game"): for each place a nation holds, where it stands
/// in the game's world, who keeps it, whether an enemy is at its gate or a day's march from it, and whether one of the besiegers' spies has opened
/// its gate. The game mod writes it beside its scripts (cities.json), and the KenshiLua magistrate (scripts/init/magistrate.lua) closes and locks
/// a threatened place's gates, and opens them again when the danger has passed, or when treachery has opened them. The same rows tell the mod who
/// stands in each town as its magistrate and which works stand there (<c>TownSystem</c>).
/// </summary>
public static class CityFeed
{
    /// <summary>
    /// Days after a spy opened a place's gate that it stays open.
    /// </summary>
    public const int Opened = 3;

    /// <summary>
    /// The places nations hold, in the order of the world's places: <paramref name="extent"/> is half the game world's width, and the map's 0 to 1
    /// spans it from -extent to extent. A world not yet put on the game's towns (<see cref="Anchoring"/>) has none: its own stand where no town of
    /// the game does.
    /// </summary>
    public static List<TownState> Places(World w, double extent)
    {
        var places = new List<TownState>();
        if (!Anchoring.Is(w)) return places;

        var enemyAt = new Dictionary<int, (bool Here, bool Near)>();
        foreach (var a in w.Armies.Values)
        {
            foreach (var (site, here) in new[] { (a.Site, true) }.Concat(a.Path.Take(1).Select(n => (n, false))).Concat(w.Sites[a.Site].Neighbors.Select(n => (n, false))))
            {
                if (w.Sites[site].Owner is not int o || o == a.Faction || !Sim.AtWar(w, a.Faction, o)) continue;
                var was = enemyAt.GetValueOrDefault(site);
                enemyAt[site] = (was.Here || here, was.Near || !here);
            }
        }
        var opened = new HashSet<int>(w.Events.Where(e => e.Type == "treachery" && e.Site is int && w.Tick - e.Tick < Opened).Select(e => e.Site!.Value));
        foreach (var s in w.Sites)
        {
            if (s.Owner is not int o || w.Factions.Get(o) is not { } f) continue;
            var k = Cities.MagistrateOf(w, s);
            var (here, near) = enemyAt.GetValueOrDefault(s.Id);
            bool played = k?.Member is int id && Hierarchy.MemberOf(f, id)?.Kind == "player";
            places.Add(new TownState(s.Id, s.Name, Math.Round((s.X / w.Size * 2 - 1) * extent, 1), Math.Round((s.Y / w.Size * 2 - 1) * extent, 1), o, f.Name, k?.Name, played,
                k is { } m ? Math.Round(m.Skill * 100) : null, k is { } l ? Math.Round(l.Loyalty) : null, here, here || near, opened.Contains(s.Id), Cities.IsOccupied(w, s),
                Math.Round(s.Unrest ?? 0, 1), (int)s.Buildings["wall"], (int)s.Buildings["gate"], (int)s.Buildings["tower"], (int)s.Buildings["turret"]));
        }
        return places;
    }

    /// <summary>
    /// The document the KenshiLua magistrate reads: the day, whether the world stands on the game's towns, and <see cref="Places"/>.
    /// </summary>
    public static string Json(World w, double extent)
    {
        var places = Places(w, extent).Select(p => (JNode)new JObj().Add("id", p.Id).Add("name", p.Name).Add("x", p.X).Add("z", p.Z)
            .Add("owner", p.Owner).Add("nation", p.Nation).Add("magistrate", p.Magistrate).Add("skill", p.Skill).Add("loyalty", p.Loyalty)
            .Add("siege", p.Siege).Add("threat", p.Threat).Add("opened", p.Opened).Add("occupied", p.Occupied)
            .Add("unrest", p.Unrest).Add("works", p.Walls + p.Gates + p.Towers));
        return WorldJson.Json(new JObj().Add("v", 1).Add("day", w.Tick).Add("anchored", Anchoring.Is(w)).Add("places", new JArr([.. places])));
    }
}
