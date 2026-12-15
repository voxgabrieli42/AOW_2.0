using System.Text.Json;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core.Tests;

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

public class JsPowTests
{
    static readonly JsonElement Trace = Golden.Load("pow");

    [Fact]
    public void Pow_matches_v8_bit_for_bit()
    {
        int mismatches = 0, count = 0;
        string? first = null;
        foreach (var p in Trace.GetProperty("pairs").EnumerateArray())
        {
            count++;
            double x = Golden.FromBits(p.GetProperty("x")), y = Golden.FromBits(p.GetProperty("y"));
            double got = JsMath.Pow(x, y), want = Golden.FromBits(p.GetProperty("p"));
            if (Golden.Bits(got) == Golden.Bits(want) || (double.IsNaN(got) && double.IsNaN(want))) continue;
            mismatches++;
            first ??= $"pow({x:R}, {y:R}) = {got:R} ({Golden.Bits(got)}), V8 {want:R} ({Golden.Bits(want)})";
        }

        Assert.True(count > 20000, $"only {count} cases");
        Assert.True(mismatches == 0, $"{mismatches} of {count} differ; first: {first}");
    }
}
