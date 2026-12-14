using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Tests;

public class BannersTests
{
    static readonly JsonElement Trace = Golden.Load("banners");

    public static TheoryData<int> Cases => Golden.Indices(Trace.GetProperty("cases"));

    [Fact]
    public void Presets_emblems_and_founding_match()
    {
        Assert.Equal(Trace.GetProperty("emblems").EnumerateArray().Select(e => e.GetString()), Banners.Emblems);
        var want = Trace.GetProperty("banners").EnumerateArray().ToList();
        Assert.Equal(want.Count, Banners.Presets.Count);
        for (int i = 0; i < want.Count; i++) AssertBanner(want[i], Banners.Presets[i]);
        var f = Trace.GetProperty("founding");
        Assert.Equal(new FoundingRules(f.GetProperty("buildings").GetInt32(), f.GetProperty("people").GetInt32(), f.GetProperty("near").GetDouble()), Banners.Founding);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Cleans_a_banner_as_banners_js(int index)
    {
        var c = Trace.GetProperty("cases")[index];
        var input = JsonNode.Parse(c.GetProperty("input").GetRawText());
        if (c.TryGetProperty("throws", out _))
        {
            Assert.Throws<JsTypeError>(() => Banners.Clean(input));
            return;
        }

        var got = Banners.Clean(input);
        var want = c.GetProperty("output");
        if (want.ValueKind == JsonValueKind.Null) Assert.Null(got);
        else AssertBanner(want, got);
    }

    static void AssertBanner(JsonElement want, Banner? got)
    {
        Assert.NotNull(got);
        Assert.Equal(want.GetProperty("id").GetString(), got.Id);
        Assert.Equal(want.GetProperty("field").GetString(), got.Field);
        Assert.Equal(want.GetProperty("emblem").GetString(), got.Emblem);
        Assert.Equal(want.GetProperty("color").GetString(), got.Color);
        var stripe = want.GetProperty("stripe");
        Assert.Equal(stripe.ValueKind == JsonValueKind.Null ? null : stripe.GetString(), got.Stripe);
    }
}
