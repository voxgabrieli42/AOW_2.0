using System.Text.Json;

namespace ArtOfWar.Strategic.Tests;

public class RngTests
{
    static readonly JsonElement Trace = Golden.Load("rng");

    public static TheoryData<int> Cases => Golden.Indices(Trace.GetProperty("cases"));

    public static TheoryData<int> SetStates => Golden.Indices(Trace.GetProperty("setStates"));

    [Theory]
    [MemberData(nameof(Cases))]
    public void Draws_and_state_match_rng_js(int index)
    {
        var c = Trace.GetProperty("cases")[index];
        var r = new Rng(Golden.Number(c.GetProperty("seed")));

        Assert.Equal(c.GetProperty("state0").GetDouble(), r.GetState());
        foreach (var e in c.GetProperty("next").EnumerateArray()) Assert.Equal(e.GetString(), Golden.Bits(r.Next()));
        Assert.Equal(c.GetProperty("stateAfter").GetDouble(), r.GetState());

        int n = 1;
        foreach (var e in c.GetProperty("ints").EnumerateArray()) Assert.Equal(e.GetInt32(), r.Int(n++));

        int i = 0;
        foreach (var e in c.GetProperty("ranges").EnumerateArray())
        {
            Assert.Equal(e.GetString(), Golden.Bits(r.Range(-i * 3.5, i * 7.25 + 1)));
            i++;
        }

        i = 0;
        foreach (var e in c.GetProperty("chances").EnumerateArray()) Assert.Equal(e.GetBoolean(), r.Chance(i++ / 16.0));
        AssertPicksAndShuffle(c, r);
    }

    [Theory]
    [MemberData(nameof(SetStates))]
    public void SetState_converts_like_int32(int index)
    {
        var c = Trace.GetProperty("setStates")[index];
        var r = new Rng(5);
        r.SetState(Golden.Number(c.GetProperty("value")));

        Assert.Equal(c.GetProperty("state").GetDouble(), r.GetState());
        Assert.Equal(c.GetProperty("next").GetString(), Golden.Bits(r.Next()));
    }

    static void AssertPicksAndShuffle(JsonElement c, Rng r)
    {
        int[] items = [.. Enumerable.Range(0, 10)];
        foreach (var e in c.GetProperty("picks").EnumerateArray()) Assert.Equal(e.GetInt32(), r.Pick(items));
        Assert.Equal(c.GetProperty("emptyPick").GetBoolean(), r.Pick(Array.Empty<int?>()) is null);

        int[] shuffled = [.. items];
        r.Shuffle(shuffled);
        Assert.Equal(c.GetProperty("shuffled").EnumerateArray().Select(e => e.GetInt32()), shuffled);

        double mid = r.GetState();
        Assert.Equal(c.GetProperty("mid").GetDouble(), mid);
        var resumed = new Rng(1);
        resumed.SetState(mid);
        foreach (var e in c.GetProperty("resumed").EnumerateArray()) Assert.Equal(e.GetString(), Golden.Bits(resumed.Next()));
        foreach (var e in c.GetProperty("continued").EnumerateArray()) Assert.Equal(e.GetString(), Golden.Bits(r.Next()));
    }
}
