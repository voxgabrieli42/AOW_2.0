using System.Text.Json;

namespace ArtOfWar.Strategic.Tests;

public class WorldGenTests
{
    static readonly JsonElement Trace = Golden.Load("world");

    public static TheoryData<int> Cases => Golden.Indices(Trace.GetProperty("cases"));

    [Theory]
    [MemberData(nameof(Cases))]
    public void Generates_the_same_map_as_world_js(int index)
    {
        var c = Trace.GetProperty("cases")[index];
        var o = c.GetProperty("options");
        double seed = o.GetProperty("seed").GetDouble();
        int sites = o.TryGetProperty("sites", out var s) ? s.GetInt32() : 120;
        double size = o.TryGetProperty("size", out var z) ? z.GetDouble() : 1000;

        var w = WorldGen.Generate(seed, sites, size);

        var want = c.GetProperty("sites").EnumerateArray().ToList();
        Assert.Equal(want.Count, w.Sites.Count);
        for (int i = 0; i < want.Count; i++) AssertSite(want[i], w.Sites[i]);
        Assert.Equal(c.GetProperty("used").EnumerateArray().Select(e => e.GetString()), w.UsedNames);
        Assert.Equal(c.GetProperty("state").GetDouble(), w.Rng.GetState());
    }

    static void AssertSite(JsonElement want, Site got)
    {
        string where = $"site {got.Id}";
        Assert.True(want.GetProperty("id").GetInt32() == got.Id, where);
        Assert.True(want.GetProperty("x").GetString() == Golden.Bits(got.X), where + " x");
        Assert.True(want.GetProperty("y").GetString() == Golden.Bits(got.Y), where + " y");
        Assert.True(want.GetProperty("terrain").GetString() == got.Terrain, where + " terrain");
        Assert.True(want.GetProperty("defense").GetDouble() == got.Defense, where + " defense");
        Assert.True(want.GetProperty("fertility").GetString() == Golden.Bits(got.Fertility), where + " fertility");
        Assert.True(want.GetProperty("ore").GetString() == Golden.Bits(got.Ore), where + " ore");
        Assert.True(want.GetProperty("name").GetString() == got.Name, $"{where} name: {want.GetProperty("name")} vs {got.Name}");
        Assert.Equal(want.GetProperty("neighbors").EnumerateArray().Select(e => e.GetInt32()), got.Neighbors);
    }
}
