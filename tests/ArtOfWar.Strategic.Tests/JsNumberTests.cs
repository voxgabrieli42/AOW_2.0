using System.Text.Json;
using ArtOfWar.Strategic.Js;

namespace ArtOfWar.Strategic.Tests;

public class JsNumberTests
{
    static readonly JsonElement Trace = Golden.Load("numbers");

    [Fact]
    public void ToString_ToFixed_and_Round_match_v8()
    {
        var failures = new List<string>();
        foreach (var row in Trace.GetProperty("rows").EnumerateArray())
        {
            double v = Golden.FromBits(row.GetProperty("v"));
            Check(failures, $"String({v:R})", row.GetProperty("s").GetString(), JsNumber.ToString(v));

            int digits = 0;
            foreach (var f in row.GetProperty("f").EnumerateArray())
            {
                Check(failures, $"({v:R}).toFixed({digits})", f.GetString(), JsNumber.ToFixed(v, digits));
                digits++;
            }

            Check(failures, $"Math.round({v:R})", row.GetProperty("round").GetString(), Golden.Bits(JsMath.Round(v)));
        }

        Assert.True(failures.Count == 0, $"{failures.Count} mismatches:\n" + string.Join("\n", failures.Take(15)));
    }

    static void Check(List<string> failures, string what, string? want, string got)
    {
        if (want != got) failures.Add($"{what}: V8 {want}, C# {got}");
    }
}
