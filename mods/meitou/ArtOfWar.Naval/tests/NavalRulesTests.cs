using System.Numerics;
using ArtOfWar.Naval.Rules;
using Xunit;

namespace ArtOfWar.Naval.Tests;

public class NavalRulesTests
{
    static readonly HullList Hulls = HullList.Load(Path.Combine(AppContext.BaseDirectory, "config", "hulls.json"));
    static HullKind Hull(string id) => Hulls.For(id) ?? throw new InvalidOperationException(id);
    static float? Deep(Vector2 _) => 50;
    static readonly Wind Beam = new(MathF.PI / 2, 0.8f); // blowing toward +x

    static Motion Run(HullKind hull, Crew crew, HelmOrder order, Wind wind, float seconds, Func<Vector2, float?>? depth = null, Motion m = default)
    {
        const float dt = 1f / 30;
        for (float t = 0; t < seconds; t += dt) m = Sailing.Step(m, hull, crew, order, wind, dt, depth ?? Deep);
        return m;
    }

    [Fact]
    public void Config_has_every_stand_in_hull_and_its_mesh()
    {
        Assert.Equal(11, Hulls.Kinds.Count);
        string assets = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "assets");
        foreach (var h in Hulls.Kinds)
        {
            Assert.True(h.Capacity > h.Rowers, h.Id);
            Assert.True(File.Exists(Path.Combine(assets, h.Mesh)), h.Mesh);
            Assert.True(File.Exists(Path.Combine(assets, h.Wreck)), h.Wreck);
        }
    }

    [Fact]
    public void Junk_sail_is_dead_in_irons_and_best_on_a_beam_reach()
    {
        Assert.Equal(0, Sailing.PointOfSail(MathF.PI));
        Assert.Equal(1, Sailing.PointOfSail(70 * MathF.PI / 180), 3);
        Assert.True(Sailing.PointOfSail(MathF.PI / 2) > Sailing.PointOfSail(0));
        Assert.True(Sailing.PointOfSail(0) > Sailing.PointOfSail(130 * MathF.PI / 180));
    }

    [Fact]
    public void A_sculled_sampan_reaches_about_its_top_speed_and_needs_its_helmsman()
    {
        var sampan = Hull("sampan");
        var m = Run(sampan, new Crew(true, 0, 0, 0), new HelmOrder(1, 0), Beam, 30);
        Assert.InRange(m.Speed, sampan.TopSpeed * 0.9f, sampan.TopSpeed * 1.05f);
        Assert.True(m.Position.Y > 300, "it went ahead (+z at yaw 0)");

        var adrift = Run(sampan, Crew.None, new HelmOrder(1, 0), Beam, 30);
        Assert.Equal(0, adrift.Speed);
    }

    [Fact]
    public void Rowers_and_their_strength_drive_a_galley()
    {
        var galley = Hull("mengchong");
        var weak = Run(galley, new Crew(true, 0, 6, 20), new HelmOrder(1, 0), Beam, 40);
        var full = Run(galley, new Crew(true, 0, 12, 20), new HelmOrder(1, 0), Beam, 40);
        var strong = Run(galley, new Crew(true, 0, 12, 90), new HelmOrder(1, 0), Beam, 40);
        Assert.True(weak.Speed < full.Speed);
        Assert.True(full.Speed < strong.Speed);
    }

    [Fact]
    public void The_wind_drives_a_junk_on_a_reach_not_into_it()
    {
        var junk = Hull("junk_trade");
        var crew = new Crew(true, 50, 0, 0);
        var reach = Run(junk, crew, new HelmOrder(1, 0), new Wind(MathF.PI / 2, 0.8f), 60);
        var irons = Run(junk, crew, new HelmOrder(1, 0), new Wind(MathF.PI, 0.8f), 60); // blowing toward -z, the bow faces +z
        Assert.True(reach.Speed > junk.TopSpeed * 0.45f);
        Assert.True(irons.Speed < junk.TopSpeed * 0.2f);
    }

    [Fact]
    public void The_rudder_turns_a_moving_boat_and_barely_a_still_one()
    {
        var fishing = Hull("fishing");
        var crew = new Crew(true, 50, 2, 50);
        var still = Run(fishing, crew, new HelmOrder(0, 1), Beam, 5);
        var moving = Run(fishing, crew, new HelmOrder(1, 0), Beam, 20);
        var turned = Run(fishing, crew, new HelmOrder(1, 1), Beam, 5, m: moving);
        Assert.True(MathF.Abs(still.Yaw) < 0.3f);
        Assert.True(Sailing.Wrap(turned.Yaw - moving.Yaw) > 0.4f, "starboard rudder turns toward +x");
    }

    [Fact]
    public void A_keel_running_into_shallows_goes_aground_and_a_raft_beaches()
    {
        float? Shoal(Vector2 p) => p.Y > 200 ? 1 : 50; // 0.1 m deep past z 200
        var junk = Hull("junk_trade");
        var m = Run(junk, new Crew(true, 50, 2, 50), new HelmOrder(1, 0), Beam, 60, Shoal);
        Assert.True(m.Aground);
        Assert.Equal(0, m.Speed);
        Assert.True(m.Position.Y < 200);
        Assert.True(Sailing.GroundingDamage(junk, junk.TopSpeed) > 0);
        Assert.Equal(0, Sailing.GroundingDamage(Hull("raft"), Hull("raft").TopSpeed * 0.3f));
    }

    [Fact]
    public void A_ram_ship_rams_harder_and_takes_less()
    {
        var (byRam, backRam) = Sailing.RamDamage(Hull("mengchong"), Hull("junk_trade"), 60);
        var (byJunk, backJunk) = Sailing.RamDamage(Hull("fishing"), Hull("junk_trade"), 60);
        Assert.True(byRam > byJunk);
        Assert.True(backRam < byRam);
        Assert.Equal(0, Sailing.RamDamage(Hull("mengchong"), Hull("sampan"), 5).Victim);
    }

    [Fact]
    public void Deck_spots_fill_the_capacity_with_benches_first_and_board_from_the_side()
    {
        foreach (var hull in Hulls.Kinds)
        {
            var spots = Deck.Spots(hull);
            Assert.Equal(hull.Capacity, spots.Count);
            Assert.All(spots, s => Assert.InRange(s.Z, -hull.Length / 2, hull.Length / 2 + 30));
        }
        var galley = Hull("mengchong");
        var benches = Deck.Spots(galley).Take(galley.Rowers).ToList();
        Assert.All(benches, b => Assert.True(MathF.Abs(b.Z) < galley.Length * 0.35f, "benches amidships"));

        var at = new Vector3(0, 100, 0);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0);
        Assert.True(Deck.InReach(galley, new Vector3(galley.Beam / 2 + 20, 100, 0), at, turn, 25));
        Assert.False(Deck.InReach(galley, new Vector3(galley.Beam / 2 + 40, 100, 0), at, turn, 25));
        var local = new Vector3(5, 10, 20);
        var spun = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.1f);
        var back = Deck.ToLocal(Deck.ToWorld(local, at, spun), at, spun);
        Assert.True(Vector3.Distance(local, back) < 1e-3f);
    }

    [Fact]
    public void A_ferry_sails_its_loop_through_its_vias_and_docks()
    {
        var route = new FerryRoute
        {
            Id = "t", Hull = "junk_trade", WaitSeconds = 5,
            Stops =
            [
                new FerryStop { Name = "A", X = 0, Z = 0, Heading = 0 },
                new FerryStop { Name = "B", X = 1500, Z = 1500, Heading = 90, Via = [[0, 1500]] },
            ],
        };
        var hull = Hull("junk_trade");
        var crew = new Crew(true, 50, hull.Rowers, 50);
        var m = new Motion();
        var leg = new FerryLeg { Stop = 0, Phase = FerryPhase.Docked };
        const float dt = 1f / 30;
        bool passedVia = false, docked = false;
        for (float t = 0; t < 900 && !docked; t += dt)
        {
            var order = Autopilot.Advance(route, ref leg, m, hull, dt);
            m = Sailing.Step(m, hull, crew, order, new Wind(MathF.PI / 2, 0.7f), dt, Deep);
            passedVia |= leg.Stop == 1 && leg.Via == 1;
            docked = leg.Stop == 1 && leg.Phase == FerryPhase.Docked;
        }
        Assert.True(passedVia);
        Assert.True(docked);
        Assert.True(Vector2.Distance(m.Position, new Vector2(1500, 1500)) < Autopilot.DockReach);
    }

    [Fact]
    public void An_island_rises_out_of_the_sea_and_owns_only_what_it_raises()
    {
        var island = new IslandShape { Id = "t", X = 1000, Z = -2000, Radius = 500, Peak = 150, Beach = 50, Ragged = 0.3f };
        Assert.True(Islands.Want(island, 1000, -2000) > Sailing.WaterLevel + 100);
        Assert.True(float.IsNaN(Islands.Want(island, 1000 + 2000, -2000)));
        var box = Islands.Box(island)!.Value;

        // A sea floor 20 m under the water, with a ridge of land already 50 above it on one column.
        var floor = Islands.ToRaw(Sailing.WaterLevel - 200);
        var under = Enumerable.Repeat(floor, box.Columns * box.Rows).ToArray();
        int ridge = box.Columns / 2;
        for (int j = 0; j < box.Rows; j++) under[j * box.Columns + ridge] = Islands.ToRaw(Sailing.WaterLevel + 400);

        var s = Islands.Samples(island, box, under);
        Assert.True(s.OwnedCount > 0);
        int centre = (box.Rows / 2) * box.Columns + box.Columns / 2 - 1;
        Assert.True(Islands.ToHeight(s.Raw[centre]) > Sailing.WaterLevel);
        for (int j = 0; j < box.Rows; j++) Assert.False(s.Owned[j * box.Columns + ridge], "never digs the ridge");
        Assert.False(s.Owned[0], "the box corner is past the shelf");
        Assert.Null(Islands.Box(island with { Radius = 30000 }));
    }

    [Fact]
    public void The_wind_is_the_same_everywhere_from_the_seed_and_veers_slowly()
    {
        var a = Wind.At(3600 * 5, 1, 42);
        Assert.Equal(a, Wind.At(3600 * 5, 1, 42));
        var later = Wind.At(3600 * 5 + 60, 1, 42);
        Assert.True(MathF.Abs(Sailing.Wrap(a.Toward - later.Toward)) < 0.05f);
        for (int h = 0; h < 200; h++) Assert.InRange(Wind.At(h * 3600, 0, 7).Strength, 0.1f, 1);
    }
}
