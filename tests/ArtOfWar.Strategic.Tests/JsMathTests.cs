using System.Text.Json;
using ArtOfWar.Strategic.Js;

namespace ArtOfWar.Strategic.Tests;

public class JsMathTests
{
    static readonly JsonElement Trace = Golden.Load("hypot");

    [Fact]
    public void Hypot_of_two_matches_v8_bit_for_bit()
    {
        int mismatches = 0;
        string? first = null;
        foreach (var p in Trace.GetProperty("two").EnumerateArray())
        {
            double x = Golden.FromBits(p.GetProperty("x")), y = Golden.FromBits(p.GetProperty("y"));
            string got = Golden.Bits(JsMath.Hypot(x, y)), want = p.GetProperty("h").GetString()!;
            if (got == want) continue;
            mismatches++;
            first ??= $"hypot({x:R}, {y:R}) = {got}, V8 {want}";
        }

        Assert.True(mismatches == 0, $"{mismatches} mismatches; first: {first}");
    }

    [Fact]
    public void Hypot_of_three_matches_v8_bit_for_bit()
    {
        foreach (var p in Trace.GetProperty("three").EnumerateArray())
        {
            double[] v = [.. p.GetProperty("v").EnumerateArray().Select(Golden.FromBits)];
            Assert.Equal(p.GetProperty("h").GetString(), Golden.Bits(JsMath.Hypot(v)));
        }
    }
}
