using System.Text;
using System.Text.Json;
using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;

namespace ArtOfWar.Core.Tests.Desk;

/// <summary>
/// What the window's map is made of: each nation's standing in the view, the borders as strokes, the zoom, and the strategic map's points on the game's.
/// </summary>
public class MapTests
{
    static World Aged(int days = 120)
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 7));
        for (int i = 0; i < days; i++) Sim.Step(w);
        return w;
    }

    [Fact]
    public void Every_nation_carries_the_standing_the_public_map_tells()
    {
        var w = Aged();
        var settings = new HostSettings { MapInset = 0.05 };
        var own = StrategicHost.MakeView(w, settings);
        string json = WorldJson.Json(PublicMap.Document(w, MapApi.Bounds(settings), 1));
        var served = MapDocument.Read(Encoding.UTF8.GetBytes(json));
        using var document = JsonDocument.Parse(json);
        var sent = ViewPacket.Unpack(ViewPacket.Pack(own));
        foreach (var f in document.RootElement.GetProperty("factions").EnumerateArray())
        {
            int id = f.GetProperty("id").GetInt32();
            foreach (var view in new[] { own, served, sent })
            {
                var s = view.Nation(id)!.Standing;
                Assert.Equal(f.GetProperty("score").GetInt32(), s.Score);
                Assert.Equal(f.GetProperty("power").GetProperty("military").GetInt32(), s.Military);
                Assert.Equal(f.GetProperty("power").GetProperty("trade").GetInt32(), s.Trade);
                Assert.Equal(f.GetProperty("troops").GetInt32(), s.Troops);
                Assert.Equal(f.GetProperty("wars").EnumerateArray().Select(x => x.GetInt32()), s.Wars);
                Assert.Equal(f.GetProperty("allies").EnumerateArray().Select(x => x.GetInt32()), s.Allies);
            }
        }
        Assert.Contains(own.Nations, n => n.Standing.Wars.Count > 0);
    }

    [Fact]
    public void The_ground_puts_the_map_apis_points_where_the_view_has_them()
    {
        var w = Aged(1);
        var settings = new HostSettings { MapInset = 0.05 };
        var view = StrategicHost.MakeView(w, settings);
        var ground = MapGround.Read(WorldJson.Json(PublicMap.Document(w, MapApi.Bounds(settings), 1)))!;
        foreach (var s in w.Sites)
        {
            var (x, y) = ground.ToMap(s.X, s.Y);
            Assert.Equal(view.Places[s.Id].MapX, x, 6);
            Assert.Equal(view.Places[s.Id].MapY, y, 6);
            var (bx, by) = ground.FromMap(x, y);
            Assert.Equal(s.X, bx, 3);
            Assert.Equal(s.Y, by, 3);
        }
        Assert.Null(MapGround.Read("{}"));
        Assert.Null(MapGround.Read("<html>"));
    }

    static double Far(double x, double y) => Math.Sqrt(x * x + y * y);

    static PlaceView Place(int id, double x, double y, int? owner) => new(id, $"P{id}", x, y, "town", owner, false, null, 0, "", null, false);

    [Fact]
    public void A_stroke_lies_between_lands_of_different_owners_only()
    {
        PlaceView[] places = [Place(0, 0.40, 0.5, 1), Place(1, 0.46, 0.5, 1), Place(2, 0.52, 0.5, 2)];
        var lands = Lands.Between(places);
        var strokes = lands.Strokes([1, 1, 2]);
        bool Upright(Stroke s, double at) => Math.Abs(s.X1 - at) < 1e-6 && Math.Abs(s.X2 - at) < 1e-6;
        Assert.DoesNotContain(strokes, s => Upright(s, 0.43)); // both sides are nation 1's
        Assert.Equal([1, 2], strokes.Where(s => Upright(s, 0.49)).Select(s => s.Nation).Order());
        Assert.All(strokes, s => Assert.InRange(places.Where(p => p.Owner == s.Nation).Min(p => Far(p.MapX - (s.X1 + s.X2) / 2, p.MapY - (s.Y1 + s.Y2) / 2)), 0, Lands.Reach + 1e-9));
        Assert.Empty(lands.Strokes([null, null, null]));
        // a stroke runs so that its nation's land is on its right (y grows downwards): the paint of a border fades inwards
        foreach (var s in strokes)
        {
            double dx = s.X2 - s.X1, dy = s.Y2 - s.Y1, l = Math.Sqrt(dx * dx + dy * dy), x = (s.X1 + s.X2) / 2 - dy / l * 1e-4, y = (s.Y1 + s.Y2) / 2 + dx / l * 1e-4;
            var near = places.MinBy(p => Far(p.MapX - x, p.MapY - y))!;
            Assert.Equal(s.Nation, near.Owner);
        }
        Assert.Same(lands, Lands.Between([.. places.Select(p => p with { Owner = 9 })], lands));
    }

    [Fact]
    public void Two_places_on_one_spot_and_a_whole_world_make_no_trouble()
    {
        var two = Lands.Between([Place(0, 0.5, 0.5, 1), Place(1, 0.5, 0.5, 2)]).Strokes([1, 2]);
        Assert.All(two, s => Assert.True(double.IsFinite(s.X1 + s.X2 + s.Y1 + s.Y2)));
        var view = StrategicHost.MakeView(Aged(), new HostSettings());
        var all = Lands.Between(view.Places).Strokes([.. view.Places.Select(p => p.Owner)]);
        Assert.InRange(all.Count, 200, 3000);
    }

    [Fact]
    public void The_wheel_keeps_the_point_under_the_pointer_and_the_map_stays_in_its_frame()
    {
        var c = new Chart();
        c.Frame(600, 400);
        c.Fit();
        Assert.Equal((300, 200), c.ToScreen(0.5, 0.5));
        var before = c.ToMap(420, 130);
        c.Wheel(420, 130, 3);
        var after = c.ToMap(420, 130);
        Assert.Equal(before.X, after.X, 9);
        Assert.Equal(before.Y, after.Y, 9);
        c.Wheel(0, 0, 1000);
        Assert.Equal(Chart.Most, c.Zoom);
        c.Drag(1e6, -1e6);
        Assert.InRange(c.ToMap(300, 200).X, 0, 1);
        Assert.InRange(c.ToMap(300, 200).Y, 0, 1);
        c.Wheel(0, 0, -1000);
        Assert.Equal(1, c.Zoom);
        c.Focus(0.25, 0.75, 4);
        var (x, y) = c.ToScreen(0.25, 0.75);
        Assert.Equal(300, x, 6);
        Assert.Equal(200, y, 6);
    }
}
