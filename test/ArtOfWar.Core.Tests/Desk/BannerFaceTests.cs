using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;

namespace ArtOfWar.Core.Tests.Desk;

public class BannerFaceTests
{
    static readonly HostSettings Settings = new();

    static string Client([CallerFilePath] string here = "") => File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "../../../client/desktop/renderer/banner.js"));

    static NationView Nation(int id, Banner? banner = null) =>
        new(id, "N", "", "npc", false, true, 1, 0, 0, 0, 0, null, StrategicHost.ColourOf(id)) { Banner = banner };

    [Fact]
    public void The_characters_are_the_clients_in_its_order()
    {
        string table = Client()[..Client().IndexOf("};", StringComparison.Ordinal)];
        Assert.Equal(Regex.Matches(table, @"(\w+): '(.)'").Select(m => (m.Groups[1].Value, m.Groups[2].Value[0])), BannerFace.Glyphs);
        Assert.Equal(Banners.Emblems.Order(), BannerFace.Glyphs.Select(g => g.Emblem).Order());
    }

    [Fact]
    public void A_nation_that_chose_none_flies_its_colour_and_an_emblem_of_its_own()
    {
        Assert.Equal((0, 3, 0), (BannerFace.Of(Nation(1)).Glyph, BannerFace.Of(Nation(4)).Glyph, BannerFace.Of(Nation(17)).Glyph));
        Assert.Equal(StrategicHost.ColourOf(4), BannerFace.Of(Nation(4)).Field);
        Assert.True(BannerFace.Of(Nation(5)).Ink.R < 0.2); // dark ink on bone
        Assert.True(BannerFace.Of(Nation(4)).Ink.R > 0.9); // paper on azurite
    }

    [Fact]
    public void Nonsense_from_a_server_is_not_drawn()
    {
        Assert.Equal(BannerFace.Of(Nation(2)), BannerFace.Of(Nation(2, new("own", "#111111", "unicorn", "#FFFFFF", null))));
        var odd = BannerFace.Of(Nation(2, new("own", "red", "moon", "#GGGGGG", "#12")));
        Assert.Equal((5, null), (odd.Glyph, odd.Stripe));
    }

    [Fact]
    public void A_chosen_banner_reaches_the_window_of_every_game()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 5));
        var f = w.Factions.Values.First();
        f.Extra ??= [];
        f.Extra["banner"] = JsonNode.Parse("""{"id":"azure-dragon","field":"#1F4A46","emblem":"dragon","color":"#E8D9A8","stripe":"#C9A24A"}""");
        var chosen = Banners.Presets.Single(b => b.Id == "azure-dragon");
        var view = StrategicHost.MakeView(w, Settings);
        Assert.Equal(chosen, view.Nation(f.Id)!.Banner);
        Assert.Equal(chosen, ViewPacket.Unpack(ViewPacket.Pack(view)).Nation(f.Id)!.Banner);
        var served = MapDocument.Read(Encoding.UTF8.GetBytes(WorldJson.Json(PublicMap.Document(w, MapApi.Bounds(Settings), 1))));
        Assert.Equal(chosen, served.Nation(f.Id)!.Banner);
        Assert.All(served.Nations.Where(n => n.Id != f.Id), n => Assert.Null(n.Banner));

        var desk = new WarDesk();
        desk.Tell(view, null, null, new DeskNews());
        desk.Turn(DeskPage.Realm);
        Assert.Equal(BannerFace.Of(view.Nation(f.Id)!), desk.Columns()[0].Rows.Single(r => r.Id == $"nation.{f.Id}").Banner);
    }
}
