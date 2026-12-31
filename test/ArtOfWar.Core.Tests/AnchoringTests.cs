using System.IO.Compression;
using System.Text;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The strategic world on the game's towns, and the borders of its nations on the game's map.
/// </summary>
public class AnchoringTests
{
    /// <summary>
    /// Places in a few thick clusters, as Kenshi has them, many of them under the same name.
    /// </summary>
    static List<RealPlace> Desert(int count)
    {
        var rng = new Rng(5);
        return [.. Enumerable.Range(0, count).Select(i => new RealPlace(i % 4 == 0 ? $"Town {i}" : i % 4 == 1 ? "Hive Village" : "Holy Farm",
            (i % 5 + rng.Range(0, 0.8)) / 5, (i % 3 + rng.Range(0, 0.9)) / 3, i % 4 == 0 ? 0 : i % 4 == 3 ? 2 : 1, i % 60))];
    }

    static World Grown()
    {
        using var packed = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "golden", "save.json.gz")), CompressionMode.Decompress);
        using var text = new StreamReader(packed, Encoding.UTF8);
        return Persist.Deserialize(text.ReadToEnd());
    }

    [Fact]
    public void A_grown_world_moves_onto_the_towns_and_goes_on()
    {
        var w = Grown();
        var real = Desert(200);
        var was = w.Sites.Select(s => (s.Owner, s.Pop, s.Garrison, s.Terrain)).ToList();
        Assert.True(w.Armies.Values.Any(a => a.Path.Count > 0), "nobody is on the march in this save");
        Assert.True(Anchoring.Anchor(w, real));

        Assert.Equal(was, w.Sites.Select(s => (s.Owner, s.Pop, s.Garrison, s.Terrain)));
        Assert.All(w.Sites, s => Assert.Contains(real, p => p.X * w.Size == s.X && p.Y * w.Size == s.Y && s.Name!.StartsWith(p.Name)));
        Assert.Equal(w.Sites.Count, w.Sites.Select(s => (s.X, s.Y)).Distinct().Count());
        Assert.Equal(w.Sites.Count, w.Sites.Select(s => s.Name).Distinct().Count());
        Assert.All(w.Sites, s => Assert.All(s.Neighbors, n => Assert.Contains(s.Id, w.Sites[n].Neighbors)));
        void Joined(int from, IEnumerable<int> path) => path.Aggregate(from, (at, to) => { Assert.Contains(to, w.Sites[at].Neighbors); return to; });
        foreach (var a in w.Armies.Values) Joined(a.Site, a.Path);
        foreach (var m in w.Messengers.Values) Joined(m.Site, m.Path);
        foreach (var r in w.Routes.Values) Joined(r.Path[0], r.Path.Skip(1));

        // Once, also after it was saved.
        string saved = Persist.Serialize(w);
        Assert.False(Anchoring.Anchor(w, real));
        var again = Persist.Deserialize(saved);
        Assert.False(Anchoring.Anchor(again, real));
        Sim.Run(w, 200);
        Assert.True(w.Factions.Size > 3);
    }

    [Fact]
    public void Towns_come_before_villages_and_villages_before_the_largest_ruins()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 3));
        var real = Desert(200); // 50 towns, 100 villages, 50 ruins
        Assert.True(Anchoring.Anchor(w, real));
        Assert.Equal(50, w.Sites.Count(s => s.Name!.StartsWith("Town ")));
        Assert.DoesNotContain(w.Sites, s => real.Any(p => p.Rank == 2 && p.X * w.Size == s.X));
        Assert.False(Anchoring.Anchor(Sim.CreateWorld(new WorldOptions(Seed: 3)), Desert(119)), "too few places");
    }

    [Fact]
    public void Places_of_one_name_are_told_apart_by_the_town_they_are_near() =>
        Assert.Equal(["Stack", "Squin", "Holy Farm near Stack", "Holy Farm 2 near Stack", "Holy Farm near Squin", "Rot"], Anchoring.NamesOf(
        [
            new("Stack", 0.1, 0.1, 0, 9), new("Squin", 0.9, 0.9, 0, 9), new("Holy Farm", 0.2, 0.1, 1, 9), new("Holy Farm", 0.1, 0.2, 1, 9), new("Holy Farm", 0.8, 0.8, 1, 9),
            new("Rot", 0.5, 0.5, 1, 9),
        ]));

    [Fact]
    public void Each_goes_where_all_together_go_least()
    {
        var rng = new Rng(9);
        for (int round = 0; round < 40; round++)
        {
            var cost = Enumerable.Range(0, 6).Select(_ => Enumerable.Range(0, 6).Select(_ => rng.Range(0, 1)).ToArray()).ToArray();
            double Total(int[] to) => to.Select((c, r) => cost[r][c]).Sum();
            static IEnumerable<int[]> Orders(int[] left) => left.Length == 0 ? [[]] : left.SelectMany(x => Orders([.. left.Where(y => y != x)]).Select(o => (int[])[x, .. o]));
            Assert.Equal(Orders([0, 1, 2, 3, 4, 5]).Min(Total), Total(Anchoring.Assign(6, (r, c) => cost[r][c])), 9);
        }
    }

    [Fact]
    public void A_host_moves_its_world_before_the_first_look_at_it()
    {
        var host = new StrategicHost(new HostSettings { Seed = 7, MapInset = 0 }) { Places = Desert(200) };
        host.Advance(0, 1);
        var at = host.View()!.Places.Select(p => (p.MapX, p.MapY)).ToList();
        Assert.All(at, p => Assert.Contains(host.Places!, r => Math.Abs(r.X - p.MapX) < 1e-9 && Math.Abs(r.Y - p.MapY) < 1e-9));

        // A world that was saved before there was such a thing moves too, and whoever saw it is told that it is another picture.
        var older = new StrategicHost(new HostSettings { Seed = 7 });
        older.Advance(0, 1);
        int epoch = older.Epoch;
        older.Places = Desert(200);
        older.Advance(0, 1);
        Assert.NotEqual(epoch, older.Epoch);
        Assert.Contains(older.World!.Sites, s => s.Name == "Town 0");
    }

    static PlaceView Place(int id, double x, double y) => new(id, $"P{id}", x, y, "town", null, false, 0, 0, "plains", null, false);

    [Fact]
    public void Two_nations_have_a_line_each_along_their_border()
    {
        PlaceView[] places = [Place(0, 0.5, 0.5), Place(1, 0.56, 0.5), Place(2, 0.5, 0.2)];
        var borders = Borders.Between(places);
        var points = borders.Points([7, 8, null]);
        Assert.Equal([7, 8], points.Select(p => p.Nation).Distinct().Order());

        var between = points.Where(p => Math.Abs(p.X - 0.53) < 0.004 && Math.Abs(p.Y - 0.5) < 0.05).ToList();
        Assert.True(between.Count > 50);
        Assert.All(between, p => Assert.Equal(p.Nation == 7, p.X < 0.53));
        Assert.All(points, p => Assert.True(Math.Min(Math.Pow(p.X - 0.5, 2) + Math.Pow(p.Y - 0.5, 2), Math.Pow(p.X - 0.56, 2) + Math.Pow(p.Y - 0.5, 2)) <= Math.Pow(Borders.Reach, 2)));
        for (int k = 0; k < 24; k++) // all the way round, without a gap
        {
            var (x, y) = (0.5 - Borders.Reach * Math.Sin(k * Math.PI / 24), 0.5 + Borders.Reach * Math.Cos(k * Math.PI / 24));
            Assert.Contains(points, p => p is { Nation: 7, Fine: false } && Math.Abs(p.X - x) + Math.Abs(p.Y - y) < 0.012);
        }

        // One nation's two places have no border between them, and the same places are not measured again.
        Assert.DoesNotContain(borders.Points([7, 7, null]), p => Math.Abs(p.X - 0.53) < 0.004 && Math.Abs(p.Y - 0.5) < 0.05);
        Assert.Empty(borders.Points([null, null, null]));
        Assert.Same(borders, Borders.Between([.. places], borders));
        Assert.NotSame(borders, Borders.Between([places[0], places[1]], borders));
    }
}
