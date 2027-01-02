using System.Text.Json;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;

namespace ArtOfWar.Core.Tests.Desk;

/// <summary>
/// The realm page's second part, where the player stands, and what the You page says to somebody who has chosen no nation.
/// </summary>
public class ReputationTests
{
    static NationView Nation(int id, string name, int score, int[]? wars = null, int[]? allies = null, int? lord = null) =>
        new(id, name, $"Leader {id}", "npc", false, true, 3, 10, 100, 60, 0, lord, (0.5, 0.5, 0.5)) { Standing = new(score, 0, 0, 0, 0, 0, 0, allies ?? [], wars ?? []) };

    static StrategicView View() => new(1, 40,
        [Nation(1, "Ours", 500, wars: [2], allies: [3]), Nation(2, "Foes", 900), Nation(3, "Friends", 300), Nation(4, "Subjects", 100, lord: 1), Nation(5, "Others", 200)],
        [], [], [],
        [
            new NewsView(1, 10, "bounty_placed", "bounty", "Foes posted a bounty of 50 gold on Leader 1 of Ours", 2, null),
            new NewsView(2, 12, "war", "war", "Foes and Ours are at war", 2, null),
            new NewsView(3, 20, "bounty_placed", "bounty", "Friends posted a bounty of 60 gold on Leader 5 of Others", 3, null),
        ], 3, 1, 1);

    static WarDesk Open(CitizenView? you)
    {
        var desk = new WarDesk();
        desk.Tell(View(), you, null, null);
        desk.Turn(DeskPage.Realm);
        desk.Tabs().Single(t => t.Id == "tab.Reputation").Run();
        return desk;
    }

    static Row[] Of(WarDesk desk, string column) => [.. desk.Columns().Single(c => c.Id == column).Rows];

    [Fact]
    public void A_citizen_sees_their_post_the_bounties_on_their_nation_and_how_it_stands_with_each_other()
    {
        var desk = Open(new CitizenView(1, 1, 7, "Ana", "general", "general"));

        Assert.Equal(RealmTab.Reputation, desk.RealmTab);
        Assert.Equal(["Ana", "Ours", "general", "500 of 1,000"], Of(desk, "standing").Select(r => r.Value));
        Assert.Equal("bounty.1", Assert.Single(Of(desk, "bounties")).Id);
        Assert.Equal([("Foes", "At war"), ("Friends", "Allied"), ("Others", "Neutral"), ("Subjects", "Your vassal")], Of(desk, "relations").Select(r => (r.Text, r.More)));
    }

    [Fact]
    public void Somebody_of_no_nation_sees_every_bounty_and_every_nation_and_one_leads_back_to_it()
    {
        var desk = Open(null);

        Assert.Equal("none", Assert.Single(Of(desk, "standing")).Value);
        Assert.Equal(["bounty.3", "bounty.1"], Of(desk, "bounties").Select(r => r.Id));
        Assert.Equal(5, Of(desk, "relations").Length);

        Of(desk, "relations").Single(r => r.Text == "Friends").Run!();
        Assert.Equal(RealmTab.Factions, desk.RealmTab);
        Assert.Equal("Friends", desk.Columns()[1].Title);
    }

    [Fact]
    public void The_ground_and_house_and_the_marks_come_only_from_the_players_own_link()
    {
        var you = new CitizenView(1, 1, 7, "Ana", "general", "general");
        var desk = Open(you);
        Assert.DoesNotContain(Of(desk, "standing"), r => r.Id is "ground" or "house");
        Assert.Empty(desk.Standers());

        var me = JsonDocument.Parse("""
            {"you":{"name":"Ana","house":"Reyn","place":{"x":10.5,"y":20,"name":"Heng","region":"The Great Desert","relation":"enemy"},
              "friends":[{"name":"Bo","x":30,"y":40}]}}
            """).RootElement;
        desk.Tell(View(), you, null, new DeskNews { Me = me });
        Assert.Empty(desk.Standers()); // not before the link has said where the strategic map lies on the game's

        desk.Tell(View(), you, null, new DeskNews { Me = me, Ground = new MapGround(100, new GameBounds(-147456, 147456, -147456, 147456)) });

        Assert.Equal("Heng, The Great Desert (enemy)", Of(desk, "standing").Single(r => r.Id == "ground").Value);
        Assert.Equal("Reyn", Of(desk, "standing").Single(r => r.Id == "house").Value);
        Assert.Equal([("Ana", 0.105, 0.2, true), ("Bo", 0.3, 0.4, false)], desk.Standers().Select(m => (m.Name, Math.Round(m.X, 9), Math.Round(m.Y, 9), m.Self)));
    }

    [Fact]
    public void The_you_page_says_how_a_nation_is_chosen_until_one_is()
    {
        var desk = new WarDesk();
        desk.Tell(View(), null, null, null);
        desk.Turn(DeskPage.You);
        Assert.Contains(desk.Columns().SelectMany(c => c.Rows), r => r.Id == "welcome" && r.Text.Contains("nation in the console"));

        desk.Tell(View(), new CitizenView(1, 1, 7, "Ana", "general", "general"), null, null);
        Assert.DoesNotContain(desk.Columns().SelectMany(c => c.Rows), r => r.Id == "welcome");
    }
}
