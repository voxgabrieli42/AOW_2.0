using System.Text.Json;

namespace ArtOfWar.Core.Tests;

public class GroundTests
{
    static readonly JsonElement Trace = Golden.Load("ground");

    [Fact]
    public void The_table_is_ground_js_in_order()
    {
        var want = Trace.GetProperty("table").EnumerateArray().ToList();
        Assert.Equal(want.Count, Ground.All.Count);
        for (int i = 0; i < want.Count; i++)
        {
            var w = want[i];
            var g = Ground.All[i];
            Assert.Equal(w.GetProperty("name").GetString(), g.Name);
            Assert.Equal(w.GetProperty("beasts").GetDouble(), g.Beasts);
            Assert.Equal(w.GetProperty("fear").GetDouble(), g.Fear);
            Assert.Equal(w.GetProperty("heat").GetDouble(), g.Heat);
            Assert.Equal(w.GetProperty("wounds").GetDouble(), g.Wounds);
            Assert.Equal(w.GetProperty("fire").GetDouble(), g.Fire);
            Assert.Equal(Pairs(w.GetProperty("mix")), g.Mix);
            Assert.Equal(Pairs(w.GetProperty("lost")), g.Lost);
        }
    }

    [Fact]
    public void Ground_of_a_terrain()
    {
        var terrains = Trace.GetProperty("terrains").EnumerateArray().ToList();
        var want = Trace.GetProperty("of").EnumerateArray().Select(e => e.GetString()).ToList();
        for (int i = 0; i < terrains.Count; i++)
        {
            string? t = terrains[i].ValueKind == JsonValueKind.Null ? null : terrains[i].GetString();
            Assert.Equal(want[i], Ground.Of(t).Name);
        }
        Assert.Equal(want[terrains.Count], Ground.Of((Site?)null).Name);
        Assert.Equal(want[terrains.Count + 1], Ground.Of((string?)null).Name);
    }

    static List<KeyValuePair<string, double>> Pairs(JsonElement entries) =>
        [.. entries.EnumerateArray().Select(e => new KeyValuePair<string, double>(e[0].GetString()!, e[1].GetDouble()))];
}
