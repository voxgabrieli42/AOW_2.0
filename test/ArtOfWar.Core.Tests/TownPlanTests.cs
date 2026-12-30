using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The strategic world's towns in the game (docs/mechanics/CITIES.md "In the game"), as far as it is decided without the game: the rows the game mod reads
/// of each place (<see cref="CityFeed.Places"/>), who should stand in a town as its magistrate, and where its works go (<see cref="TownPlan"/>).
/// What the mod then does with the game's own means (ArtOfWar.Meitou's TownSystem) was tried in a Meitou server.
/// </summary>
public class TownPlanTests
{
    const double Extent = 147456;

    static World Anchored(int seed = 4)
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: seed, StartFactions: 3));
        var rng = new Rng(5);
        Assert.True(Anchoring.Anchor(w, [.. Enumerable.Range(0, 200).Select(i => new RealPlace($"Town {i}", (i % 5 + rng.Range(0, 0.8)) / 5, (i % 3 + rng.Range(0, 0.9)) / 3, i % 3, i % 60))]));
        Sim.Reindex(w);
        Sim.Step(w); // the first day gives every place its magistrate
        return w;
    }

    [Fact]
    public void The_rows_name_each_place_its_keeper_and_its_works()
    {
        var w = Anchored();
        Assert.True(Anchoring.Is(w));
        var held = w.Sites.Where(s => s.Owner is int o && w.Factions.Has(o)).ToList();
        var rows = CityFeed.Places(w, Extent);
        Assert.Equal(held.Select(s => s.Id), rows.Select(r => r.Id));

        var site = held[0];
        (site.Buildings["wall"], site.Buildings["tower"], site.Buildings["turret"], site.Buildings["gate"]) = (2, 3, 1, 1);
        var row = CityFeed.Places(w, Extent).Single(r => r.Id == site.Id);
        Assert.Equal((2, 1, 3, 1), (row.Walls, row.Gates, row.Towers, row.Turrets));
        Assert.Equal((Math.Round((site.X / w.Size * 2 - 1) * Extent, 1), Math.Round((site.Y / w.Size * 2 - 1) * Extent, 1)), (row.X, row.Z));
        Assert.Equal((site.Owner, w.Factions.Get(site.Owner!.Value)!.Name, Cities.MagistrateOf(w, site)?.Name), (row.Owner, row.Nation, row.Magistrate));
        Assert.NotNull(row.Magistrate);
        Assert.False(row.Played);
    }

    [Fact]
    public void A_place_a_player_keeps_is_marked_so_that_nobody_stands_in_for_them()
    {
        var w = Anchored();
        var site = w.Sites.First(s => s.Owner is int);
        var f = w.Factions.Get(site.Owner!.Value)!;
        var governor = Hierarchy.AddMember(w, f, rank: "governor", name: "Guan Yu", site: site.Id, kind: "player");
        var row = CityFeed.Places(w, Extent).Single(r => r.Id == site.Id);
        Assert.Equal(("Guan Yu", true), (row.Magistrate, row.Played));

        governor.Kind = "npc";
        Assert.False(CityFeed.Places(w, Extent).Single(r => r.Id == site.Id).Played);
    }

    [Fact]
    public void A_world_not_on_the_game_towns_has_no_rows()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 4, StartFactions: 3));
        Assert.False(Anchoring.Is(w));
        Assert.Empty(CityFeed.Places(w, Extent));
    }

    [Fact]
    public void A_tag_says_which_place_a_squad_is_the_magistrate_of_and_under_what_name()
    {
        Assert.Equal((12, "Lu Su"), TownPlan.Read(TownPlan.Tag(12, "Lu Su")));
        Assert.Equal((0, "Sirek: the Elder"), TownPlan.Read(TownPlan.Tag(0, "Sirek: the Elder"))); // a name may hold the separator
        Assert.Equal((7, ""), TownPlan.Read("magistrate:7:"));
        foreach (string? other in new[] { null, "", "magistrate", "magistrate:", "magistrate:7", "magistrate:x:Lu Su", "magistrate:-7:Lu Su", "magistrate: 7:Lu Su", "caravan:7:Lu Su", "Magistrate:7:Lu Su" })
            Assert.Null(TownPlan.Read(other));
    }

    [Fact]
    public void Whoever_keeps_the_place_stands_in_the_town_and_nobody_else()
    {
        Assert.Equal(KeeperStep.Leave, TownPlan.Keeper(null, null, null, 100));
        Assert.Equal(KeeperStep.Seat, TownPlan.Keeper("Lu Su", null, null, 100));
        Assert.Equal(KeeperStep.Leave, TownPlan.Keeper("Lu Su", "Lu Su", null, 100));
        Assert.Equal(KeeperStep.Unseat, TownPlan.Keeper(null, "Lu Su", null, 100)); // nobody keeps it, or a player does
        Assert.Equal(KeeperStep.Change, TownPlan.Keeper("Gan Ning", "Lu Su", null, 100));
        Assert.Equal(KeeperStep.Change, TownPlan.Keeper("Lu Su", "", null, 100)); // the one who stands there is not theirs any more
    }

    [Fact]
    public void One_who_was_killed_is_not_back_the_next_morning()
    {
        var fell = ("Lu Su", 100);
        for (int day = 100; day < 100 + TownPlan.Mourning; day++) Assert.Equal(KeeperStep.Leave, TownPlan.Keeper("Lu Su", null, fell, day));
        Assert.Equal(KeeperStep.Seat, TownPlan.Keeper("Lu Su", null, fell, 100 + TownPlan.Mourning));
        Assert.Equal(KeeperStep.Seat, TownPlan.Keeper("Gan Ning", null, fell, 101)); // somebody else keeps the place now: they come at once
        Assert.Equal(KeeperStep.Leave, TownPlan.Keeper(null, null, fell, 101));
    }

    [Fact]
    public void As_many_works_stand_in_the_game_as_in_the_strategic_world_up_to_what_a_town_holds()
    {
        Assert.Equal(2, TownPlan.Works(2, 0));
        Assert.Equal(0, TownPlan.Works(2, 2));
        Assert.Equal(-3, TownPlan.Works(0, 3));
        Assert.Equal(-1, TownPlan.Works(1, 2));
        Assert.Equal(TownPlan.MostWorks, TownPlan.Works(40, 0));
        Assert.Equal(3, TownPlan.Works(5, 1, others: 2)); // four at most beside two of another kind
        Assert.Equal(-1, TownPlan.Works(3, 1, others: TownPlan.MostWorks)); // no room left: what stands goes
        Assert.Equal(0, TownPlan.Works(-2, 0));
    }

    // ───────────── where the works go ─────────────

    const double East = Math.PI / 2; // the bearing of a wall that runs along x

    // Two gates in walls that run east and west, the town's middle at (0, 0): the roads through them run along x = 0.
    static readonly TownGate[] NorthAndSouth = [new(0, 1000, East), new(0, -1000, East)];

    static double Far((double X, double Z) a, (double X, double Z) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    static void AssertApart(IReadOnlyList<(double X, double Z)> spots)
    {
        for (int i = 0; i < spots.Count; i++)
            for (int j = i + 1; j < spots.Count; j++) Assert.True(Far(spots[i], spots[j]) >= TownPlan.Apart, $"{spots[i]} and {spots[j]} stand too close");
    }

    static List<(double X, double Z)> Rounded(IEnumerable<(double X, double Z)> spots) => [.. spots.Select(s => (Math.Round(s.X, 6), Math.Round(s.Z, 6)))];

    [Fact]
    public void Works_go_beside_the_gates_inside_the_walls_and_off_the_road()
    {
        var spots = TownPlan.Spots(0, 0, NorthAndSouth, 4, (_, _) => true);
        Assert.Equal([(TownPlan.Flank, 1000 - TownPlan.Inside), (TownPlan.Flank, -1000 + TownPlan.Inside), (-TownPlan.Flank, 1000 - TownPlan.Inside), (-TownPlan.Flank, -1000 + TownPlan.Inside)],
            Rounded(spots)); // one at every gate before a second at any
        Assert.All(spots, s => Assert.True(Math.Abs(s.Z) < 1000 && Math.Abs(s.X) >= TownPlan.Lane));
        AssertApart(spots);
        Assert.Equal(spots.Take(1), TownPlan.Spots(0, 0, NorthAndSouth, 1, (_, _) => true));
        Assert.Empty(TownPlan.Spots(0, 0, NorthAndSouth, 0, (_, _) => true));
        // The wall's bearing may be given either way round: it is the same wall.
        Assert.Equal(Rounded(spots).Order(), Rounded(TownPlan.Spots(0, 0, [new(0, 1000, -East), new(0, -1000, East + 2 * Math.PI)], 4, (_, _) => true)).Order());
    }

    [Fact]
    public void The_road_through_a_gate_runs_across_its_wall_wherever_the_middle_of_the_town_lies()
    {
        // The town's middle lies far to the east of its north gate, as in a town that grew to one side: the works still flank the gate along its
        // wall, inside it, and the road kept clear still runs straight in from the gate, not towards the middle.
        var gate = new TownGate(0, 1000, East);
        var spots = TownPlan.Spots(3000, 700, [gate], 2, (_, _) => true);
        Assert.Equal([(TownPlan.Flank, 1000 - TownPlan.Inside), (-TownPlan.Flank, 1000 - TownPlan.Inside)], Rounded(spots));

        // Everything is free but the works may not stand on the road: a town of which only that road is free gets none beside the gate.
        bool Road(double x, double z) => Math.Abs(x) < TownPlan.Lane - 1 && z > 1000 - TownPlan.LaneIn + 1 && z < 1000 + TownPlan.LaneOut - 1;
        Assert.DoesNotContain(TownPlan.Spots(3000, 700, [gate], TownPlan.MostWorks, (_, _) => true), s => Road(s.X, s.Z));
        Assert.Empty(TownPlan.Spots(3000, 700, [gate], TownPlan.MostWorks, Road));

        // A gate in a wall that runs north and south, the town to its west: inside is west.
        var west = TownPlan.Spots(-2000, 0, [new TownGate(0, 0, 0)], 2, (_, _) => true);
        Assert.Equal([(-TownPlan.Inside, TownPlan.Flank), (-TownPlan.Inside, -TownPlan.Flank)], Rounded(west));
        // A gate that stands on the very middle has no side to call inside: it still has its road, and its works beside it.
        Assert.Equal(2, TownPlan.Spots(0, 0, [new TownGate(0, 0, East)], 2, (_, _) => true).Count(s => Math.Abs(s.X) >= TownPlan.Lane && Math.Abs(Math.Abs(s.Z) - TownPlan.Inside) < 1e-6));
    }

    [Fact]
    public void A_work_is_put_on_free_ground_near_where_it_was_meant_against_what_stands_there()
    {
        // A house stands where the first work was meant to go: the work goes beside it.
        var (wx, wz) = (TownPlan.Flank, 1000 - TownPlan.Inside);
        var moved = TownPlan.Spots(0, 0, NorthAndSouth, 1, (x, z) => Far((x, z), (wx, wz)) > 40);
        Assert.Single(moved);
        Assert.InRange(Far(moved[0], (wx, wz)), 41, 40 + TownPlan.Hug);
        Assert.True(Math.Abs(moved[0].X) >= TownPlan.Lane);

        // No free ground at all.
        Assert.Empty(TownPlan.Spots(0, 0, NorthAndSouth, 4, (_, _) => false));
        // Free ground only far from where anything was meant to go: fewer than asked, not anything anywhere.
        Assert.Empty(TownPlan.Spots(0, 0, NorthAndSouth, 4, (x, z) => Far((x, z), (0, 0)) > 5000));
    }

    [Fact]
    public void A_work_never_stands_on_a_gates_road_in_a_lane_or_in_the_middle_of_a_street()
    {
        // A town of which only the street from gate to gate is free, sixteen metres wide: the works stand at its edge, past where the road
        // through each gate is kept clear, and leave the middle to those who walk.
        var street = TownPlan.Spots(0, 0, NorthAndSouth, 4, (x, _) => Math.Abs(x) < 80);
        Assert.NotEmpty(street);
        Assert.All(street, s => Assert.True(Math.Abs(s.X) >= 80 - TownPlan.Hug, $"{s} stands in the middle of the street"));
        Assert.All(street, s => Assert.True(Math.Abs(s.Z) <= 1000 - TownPlan.LaneIn, $"{s} stands on a gate's road"));
        AssertApart(street);

        // The same with a lane six metres wide: nothing would pass a work there, so none is raised.
        Assert.Empty(TownPlan.Spots(0, 0, NorthAndSouth, 4, (x, _) => Math.Abs(x) < 30));

        // A square with houses round it: the works stand against the houses, not in the middle of it.
        bool Square(double x, double z) => Math.Abs(x - 600) < 500 && Math.Abs(z) < 500;
        var square = TownPlan.Spots(600, 0, [], 2, Square);
        Assert.Equal(2, square.Count);
        Assert.All(square, s => Assert.True(500 - Math.Max(Math.Abs(s.X - 600), Math.Abs(s.Z)) <= TownPlan.Hug, $"{s} stands away from the houses"));
        AssertApart(square);
    }

    [Fact]
    public void Works_keep_apart_from_those_that_stand_already()
    {
        var first = TownPlan.Spots(0, 0, NorthAndSouth, 2, (_, _) => true);
        var more = TownPlan.Spots(0, 0, NorthAndSouth, 4, (_, _) => true, first);
        Assert.Equal(4, more.Count);
        AssertApart([.. first, .. more]);
        Assert.Equal(TownPlan.Spots(0, 0, NorthAndSouth, 4, (_, _) => true).Skip(2), more.Take(2)); // the other side of each gate first

        // A work that was put aside for want of ground still counts for its place: no second one comes beside it.
        var aside = (TownPlan.Flank + 150, 1000 - TownPlan.Inside);
        Assert.DoesNotContain(TownPlan.Spots(0, 0, NorthAndSouth, 4, (_, _) => true, [aside]), s => Far(s, (TownPlan.Flank, 1000 - TownPlan.Inside)) < TownPlan.Reach);
    }

    [Fact]
    public void A_town_without_gates_gets_its_works_on_a_ring_round_its_middle()
    {
        var spots = TownPlan.Spots(500, -200, [], 3, (_, _) => true);
        Assert.Equal(3, spots.Count);
        Assert.All(spots, s => Assert.Equal(TownPlan.Ring, Far(s, (500, -200)), 6));
        AssertApart(spots);
        Assert.Equal(spots, TownPlan.Spots(500, -200, [], 3, (_, _) => true)); // the same town, the same answer
    }

    [Fact]
    public void A_town_with_one_gate_takes_the_rest_on_a_ring_inside_it()
    {
        var spots = TownPlan.Spots(0, 0, [new TownGate(0, 1000, East)], TownPlan.MostWorks, (_, _) => true);
        Assert.Equal(TownPlan.MostWorks, spots.Count);
        AssertApart(spots);
        Assert.All(spots, s => Assert.True(s.Z < 1000, $"{s} stands outside the gate's wall"));
        Assert.All(spots, s => Assert.False(Math.Abs(s.X) < TownPlan.Lane && s.Z > -TownPlan.LaneIn + 1000 && s.Z < 1000 + TownPlan.LaneOut, $"{s} stands on the road"));

        // The ring is never so near the middle that the works crowd it, nor so far that they stand out in the fields.
        var near = TownPlan.Spots(0, 0, [new TownGate(0, 100, East)], TownPlan.MostWorks, (_, _) => true).Skip(2);
        Assert.All(near, s => Assert.InRange(Far(s, (0, 0)), TownPlan.LeastRing - TownPlan.Reach, TownPlan.LeastRing + TownPlan.Reach));
        var far = TownPlan.Spots(0, 0, [new TownGate(0, 5000, East)], TownPlan.MostWorks, (_, _) => true).Skip(2);
        Assert.All(far, s => Assert.InRange(Far(s, (0, 0)), TownPlan.MostRing - TownPlan.Reach, TownPlan.MostRing + TownPlan.Reach));
    }

    [Fact]
    public void The_settings_name_the_games_records_and_empty_leaves_one_out()
    {
        var s = new HostSettings();
        Assert.Equal(("1122-gamedata.base", "2881-gamedata.base", "2870-gamedata.base"), (s.MagistrateSquad, s.TowerBuilding, s.TurretBuilding));
        var off = HostSettings.Parse("{\"magistrateSquad\": \"\", \"towerBuilding\": \"\", \"turretBuilding\": \"my-turret.mod\"}");
        Assert.Equal(("", "", "my-turret.mod"), (off.MagistrateSquad, off.TowerBuilding, off.TurretBuilding));
        Assert.Throws<InvalidDataException>(() => HostSettings.Parse("{\"towerBuilding\": \" 2881-gamedata.base\"}"));
        Assert.Throws<InvalidDataException>(() => HostSettings.Parse("{\"magistrateSquad\": null}"));
    }
}
