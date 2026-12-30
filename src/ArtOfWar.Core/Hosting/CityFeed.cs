namespace ArtOfWar.Core.Hosting;

/// <summary>
/// What the magistrates in the game need to know of their places (docs/mechanics/CITIES.md "In the game"): for each place a nation holds, where it stands
/// in the game's world, who keeps it, whether an enemy is at its gate or a day's march from it, and whether one of the besiegers' spies has opened
/// its gate. The game mod writes it beside its scripts (cities.json), and the KenshiLua magistrate (scripts/init/magistrate.lua) closes and locks
/// a threatened place's gates, and opens them again when the danger has passed, or when treachery has opened them.
/// </summary>
public static class CityFeed
{
    /// <summary>
    /// Days after a spy opened a place's gate that it stays open.
    /// </summary>
    public const int Opened = 3;

    /// <summary>
    /// The document: <paramref name="extent"/> is half the game world's width, and the map's 0 to 1 spans it from -extent to extent. A world not yet
    /// put on the game's towns (<see cref="Anchoring"/>) has no places in it: its own stand where no town of the game does.
    /// </summary>
    public static string Json(World w, double extent)
    {
        bool anchored = w.Extra?.ContainsKey("anchored") == true;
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
        var places = new List<JNode>();
        foreach (var s in w.Sites)
        {
            if (!anchored || s.Owner is not int o || w.Factions.Get(o) is not { } f) continue;
            var k = Cities.MagistrateOf(w, s);
            var (here, near) = enemyAt.GetValueOrDefault(s.Id);
            places.Add(new JObj().Add("id", s.Id).Add("name", s.Name).Add("x", Math.Round((s.X / w.Size * 2 - 1) * extent, 1)).Add("z", Math.Round((s.Y / w.Size * 2 - 1) * extent, 1))
                .Add("owner", o).Add("nation", f.Name).Add("magistrate", k?.Name).Add("skill", k is { } m ? Math.Round(m.Skill * 100) : null).Add("loyalty", k is { } l ? Math.Round(l.Loyalty) : null)
                .Add("siege", here).Add("threat", here || near).Add("opened", opened.Contains(s.Id)).Add("occupied", Cities.IsOccupied(w, s))
                .Add("unrest", Math.Round(s.Unrest ?? 0, 1)).Add("works", s.Buildings["wall"] + s.Buildings["gate"] + s.Buildings["tower"]));
        }
        return WorldJson.Json(new JObj().Add("v", 1).Add("day", w.Tick).Add("anchored", anchored).Add("places", new JArr(places)));
    }
}
