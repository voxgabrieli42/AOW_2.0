using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// What a player asks of the nations from inside the game, and how it is answered.
/// </summary>
public class CitizenDeskTests
{
    const string Ana = "key_0123456789abcdef0123456789abcdef";

    static readonly OwnTown Town = new(3, 10, 0.5, 0.5);

    static (StrategicHost Host, World World, Account Ana) Start()
    {
        var host = new StrategicHost(new HostSettings { Seed = 7 });
        host.Advance(0, 1);
        return (host, host.World!, Citizens.Join(host.World!, Ana, "Ana"));
    }

    static CitizenRequest Ask(StrategicHost host, string words) => CitizenDesk.Parse(words.Split(' '), host.View()!).Request!;

    [Fact]
    public void A_player_enters_a_nation_is_seen_in_it_and_leaves()
    {
        var (host, w, ana) = Start();
        var nation = w.Factions.Values.First();
        var before = host.View();
        Assert.Equal($"You now serve {nation.Name}.", CitizenDesk.Do(host, ana, Ask(host, $"join {nation.Name.ToUpperInvariant()}"), null));
        Assert.NotSame(before, host.View());
        var shown = CitizenDesk.Show(w, [(4, ana)]);
        Assert.Equal(new CitizenView(4, nation.Id, ana.Member!.Value, "Ana", "member", "member"), shown.At(4));
        Assert.Contains($"You are Ana, member of {nation.Name}.", CitizenDesk.Describe(host.View()!, shown.At(4)));
        Assert.Equal("Refused: leave your faction first.", CitizenDesk.Do(host, ana, new(CitizenAct.Enlist, nation.Id), null));
        Assert.StartsWith("Refused: ", CitizenDesk.Do(host, ana, Ask(host, "order raise_army amount=10"), null));
        Assert.Equal($"You left the service of {nation.Name}.", CitizenDesk.Do(host, ana, Ask(host, "leave"), null));
        Assert.Empty(CitizenDesk.Show(w, [(4, ana)]).People);
        Assert.DoesNotContain(nation.Members, m => m.Name == "Ana");
    }

    [Fact]
    public void A_nation_needs_a_town_and_then_marches_at_its_rulers_word()
    {
        var (host, w, ana) = Start();
        foreach (var small in (OwnTown?[])[null, Town with { Buildings = 2 }, Town with { People = 9 }])
        {
            Assert.StartsWith("A nation is founded from your own town", CitizenDesk.Do(host, ana, Ask(host, "found The Red Sun"), small));
            Assert.Null(ana.Faction);
        }
        Assert.Equal("The Red Sun is founded. You rule it.", CitizenDesk.Do(host, ana, Ask(host, "found The Red Sun"), Town));
        var f = w.Factions.Get(ana.Faction!.Value)!;
        var (x, y) = StrategicHost.WorldPoint(w, 0.5, 0.5, host.Settings.MapInset);
        var home = w.Sites[f.Capital];
        Assert.DoesNotContain(w.Sites, s => s.Owner is null && Math.Pow(s.X - x, 2) + Math.Pow(s.Y - y, 2) < Math.Pow(home.X - x, 2) + Math.Pow(home.Y - y, 2));

        f.Treasury = 500;
        home.Garrison = 60;
        Assert.StartsWith("The order is given", CitizenDesk.Do(host, ana, Ask(host, $"order raise_army amount=20 from={home.Id}"), null));
        var army = Assert.Single(w.Armies.Values, a => a.Faction == f.Id);
        Assert.StartsWith("The order is given", CitizenDesk.Do(host, ana, Ask(host, $"order march_army army={army.Id} to={home.Neighbors[0]}"), null));
        Assert.NotEmpty(army.Path);
        Assert.Equal("Refused: a ruler cannot simply leave; hand over the realm first.", CitizenDesk.Do(host, ana, Ask(host, "leave"), null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"type\":")]
    [InlineData("{\"type\":\"recruit\",\"type\":\"jail\"}")]
    [InlineData("{\"type\":{\"a\":[[[[[[[[[[1]]]]]]]]]]}}")]
    [InlineData("{\"type\":\"march_army\",\"army\":1e400,\"to\":-1}")]
    [InlineData("{\"type\":\"march_army\",\"army\":0.5,\"site\":99999999999}")]
    public void Nonsense_is_answered_and_changes_nothing(string text)
    {
        var (host, w, ana) = Start();
        CitizenDesk.Do(host, ana, new(CitizenAct.Found, 0, "The Red Sun"), Town);
        string before = Persist.Serialize(w);
        Assert.Matches("^(Refused: .+|That order could not be read)\\.$", CitizenDesk.Do(host, ana, new(CitizenAct.Order, 0, text), null));
        Assert.Equal(before, Persist.Serialize(w));
        Assert.Equal("That was not understood.", CitizenDesk.Do(host, ana, new((CitizenAct)99), null));
        Assert.Equal("That was not understood.", CitizenDesk.Do(host, ana, new(CitizenAct.Order, 0, new string(' ', 5000)), null));
    }

    [Fact]
    public void A_rulers_nation_sleeps_while_they_are_away_and_after_a_load()
    {
        var (host, w, ana) = Start();
        CitizenDesk.Do(host, ana, new(CitizenAct.Found, 0, "The Red Sun"), Town);
        var f = w.Factions.Get(ana.Faction!.Value)!;
        Citizens.Leave(w, ana);
        Assert.False(f.Online);
        Citizens.Join(w, Ana, "Ana");
        Assert.True(f.Online);

        using var save = new MemoryStream();
        host.Write(save);
        save.Position = 0;
        var later = new StrategicHost(host.Settings);
        later.Read(save);
        Assert.NotEqual(host.Epoch, later.Epoch);
        Citizens.EveryoneLeft(later.World!);
        var nation = later.World!.Factions.Get(f.Id)!;
        Assert.False(nation.Online);
        var back = Citizens.Join(later.World, Ana, "Ana the Elder");
        Assert.Equal((f.Id, "Ana the Elder"), (back.Faction, back.Name));
        Assert.True(nation.Online);
    }

    [Fact]
    public void What_a_player_types_becomes_a_request()
    {
        var (host, _, _) = Start();
        var view = host.View()!;
        Assert.Equal("{\"type\":\"name_unit\",\"army\":3,\"unit\":1,\"name\":\"The Red Guard\",\"on\":true}", Ask(host, "order name_unit army=3 unit=1 name=The Red Guard on=yes").Text);
        Assert.Equal("{\"type\": \"recruit\"}", Ask(host, "order {\"type\": \"recruit\"}").Text);
        Assert.Equal(view.Nations[1].Id, Ask(host, $"join {view.Nations[1].Id}").Nation);
        foreach (string words in (string[])["dance", "join", "join Nowhere at all", "found", "order"])
        {
            var (request, error) = CitizenDesk.Parse(words.Split(' '), view);
            Assert.Null(request);
            Assert.NotEmpty(error!);
        }
    }

    [Fact]
    public void The_map_point_of_a_world_point_leads_back_to_it()
    {
        var (_, w, _) = Start();
        foreach (var s in w.Sites)
        {
            var (mx, my) = StrategicHost.MapPoint(w, s.X, s.Y, 0.12);
            var (x, y) = StrategicHost.WorldPoint(w, mx, my, 0.12);
            Assert.Equal(s.X, x, 6);
            Assert.Equal(s.Y, y, 6);
        }
    }

    [Fact]
    public void The_citizens_arrive_as_they_were_sent()
    {
        var view = new CitizensView([new(1, 4, 12, "Ana", "Emperor"), new(2, 4, 13, "关羽", "recruit")]);
        using var buffer = new MemoryStream();
        CitizensView.Write(new BinaryWriter(buffer), view);
        buffer.Position = 0;
        Assert.True(view.Same(CitizensView.Read(new BinaryReader(buffer))));
    }
}
