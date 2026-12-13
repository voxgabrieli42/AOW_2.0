using System.Text.Json;

namespace ArtOfWar.Strategic.Tests;

public class NamesTests
{
    static readonly JsonElement Trace = Golden.Load("names");

    public static TheoryData<int> Cases => Golden.Indices(Trace.GetProperty("cases"));

    [Theory]
    [MemberData(nameof(Cases))]
    public void Replays_the_names_script_draw_for_draw(int index)
    {
        var c = Trace.GetProperty("cases")[index];
        var rng = new Rng(c.GetProperty("seed").GetDouble());

        var places = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            foreach (var t in Trace.GetProperty("terrains").EnumerateArray())
                places.Add(t.ValueKind == JsonValueKind.Null ? Names.PlaceName(rng) : Names.PlaceName(rng, t.GetString()));
        }
        Assert.Equal(Strings(c.GetProperty("places")), places);

        var leaders = Trace.GetProperty("archetypes").EnumerateArray().Select(a => Names.LeaderName(rng, a.GetString())).ToList();
        Assert.Equal(Strings(c.GetProperty("leaders")), leaders);
        var people = Enumerable.Range(0, 5).Select(_ => Names.PersonName(rng)).ToList();
        Assert.Equal(Strings(c.GetProperty("people")), people);

        var w = new World { Rng = rng, Sites = [], NextFactionId = 3 };
        w.UsedNames.Add("Free Dustwell");
        var factions = Trace.GetProperty("factionCalls").EnumerateArray().Select(o => Names.FactionName(w, Options(o))).ToList();
        Assert.Equal(Strings(c.GetProperty("factions")), factions);
        Assert.Equal(Strings(c.GetProperty("used")), w.UsedNames.ToList());
        Assert.Equal(c.GetProperty("state").GetDouble(), rng.GetState());
    }

    [Fact]
    public void Compass_matches()
    {
        var points = Trace.GetProperty("points").EnumerateArray().ToList();
        var want = Strings(Trace.GetProperty("compasses"));
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i].EnumerateArray().Select(e => e.GetDouble()).ToArray();
            Assert.Equal(want[i], Names.Compass(p[0], p[1], p[2], p[3]));
        }
    }

    static List<string> Strings(JsonElement array) => [.. array.EnumerateArray().Select(e => e.GetString()!)];

    static FactionNameOptions Options(JsonElement o)
    {
        string? Field(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return new FactionNameOptions(Field("archetype"), Field("terrain"), Field("origin") ?? "start", Field("parentName"), Field("direction"), Field("leader"));
    }
}
