using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;

namespace ArtOfWar.Core.Tests.Desk;

public class BannerHanTests
{
    [Theory]
    [InlineData("Ashgrave's Crew", "灰")]
    [InlineData("The Ironwell Band", "井")]
    [InlineData("Southern Saltcrow's Crew Dissidents", "盐")]
    [InlineData("Free Cities of Stonecrest", "石")]
    [InlineData("Merchants' Pact of Zanek", "赞")]
    [InlineData("Black Cinders of Ashmere", "黑")]
    [InlineData("Blackglass's Remnant", "璃")]
    [InlineData("The Fallen Pale Banner the Reborn", "白")]
    [InlineData("Los Hermanos", BannerHan.Other)]
    [InlineData("", BannerHan.Other)]
    public void A_nation_flies_the_character_of_its_name(string name, string han) => Assert.Equal(han, BannerHan.Of(name));

    [Fact]
    public void Every_name_the_world_gives_has_a_character_of_its_own()
    {
        string[] origins = ["start", "band", "secession", "successor"], kinds = ["warmonger", "builder", "opportunist"];
        string[] terrains = ["desert", "plains", "forest", "hills", "swamp", "mountain"];
        var w = Sim.CreateWorld(new WorldOptions(Seed: 5));
        string parent = "Bleak Hounds";
        for (int i = 0; i < 6000; i++)
        {
            string name = Names.FactionName(w, new(kinds[i % 3], terrains[i % 6], origins[i / 6 % 4], i % 5 == 0 ? parent : "Karath Concord", "Northern"));
            Assert.True(BannerHan.Of(name) != BannerHan.Other, name);
        }
    }

    [Fact]
    public void The_realm_page_shows_each_nation_s_banner()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 5));
        var desk = new WarDesk();
        desk.Tell(StrategicHost.MakeView(w, new HostSettings()), null, null, new DeskNews());
        desk.Turn(DeskPage.Realm);
        var cards = desk.Columns()[0].Rows;
        Assert.NotEmpty(cards);
        Assert.All(cards, r => Assert.Equal(BannerHan.Of(r.Text[(r.Text.IndexOf(' ') + 1)..]), r.Han));
    }
}
