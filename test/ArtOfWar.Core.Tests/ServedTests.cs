using System.Text;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The nations of a strategic server as a game server shows them to its players: its map read into a view, the view sent as bytes, and which of its
/// news to say. What the real server's map holds is checked in ArtOfWar.Bridge.Tests.
/// </summary>
public class ServedTests
{
    const string Map = """
        { "v": 1, "day": 70, "season": "spring", "size": 1000, "seq": 9, "game": { "minX": -100000, "maxX": 100000, "minZ": -147456, "maxZ": 147456 }, "regions": [],
          "sites": [ { "id": 0, "name": "Bogsink", "x": 0, "y": 500, "owner": null, "tier": 0, "terrain": "swamp", "garrison": 0, "region": 1 },
                     { "id": 1, "name": "Mossholt", "x": 1000, "y": 1000, "owner": 4, "tier": 3, "terrain": "forest", "garrison": 34, "region": 1 } ],
          "factions": [ { "id": 4, "name": "Howling Reavers", "colour": "#ff8000", "kind": "npc", "rank": "empire", "ruler": { "title": "Khan", "name": "Ghast" }, "places": 15, "cats": 49, "lord": null, "cohesion": 92, "capital": 1, "open": true },
                        { "id": 12, "name": "Blackglass", "colour": null, "kind": "player", "rank": "band", "ruler": { "title": "Lord", "name": null }, "places": 2, "cats": -3, "lord": 4, "cohesion": 8, "capital": null, "open": false } ],
          "assets": [ { "kind": "army", "id": "army-1944", "faction": 4, "x": 250, "y": 500, "site": 1, "target": 1, "mission": "siege", "unit": "section", "troops": 5, "morale": 96, "general": "Orren" },
                      { "kind": "army", "id": "army-7", "faction": 12, "x": 500, "y": 500, "site": 0, "target": null, "mission": "idle", "unit": "battalion", "troops": 86, "morale": 100, "general": null },
                      { "kind": "caravan", "id": "caravan-4-12", "faction": 4, "x": 1, "y": 1, "site": 0 } ],
          "battles": [ { "id": 3, "site": 1, "start": 69, "stage": "fight", "sides": [ { "faction": 4 }, { "faction": 12 } ], "result": null },
                       { "id": 2, "site": 0, "start": 60, "stage": "over", "sides": [ { "faction": 4 }, { "faction": 12 } ], "result": { "winner": 4 } } ],
          "wars": [ { "a": 4, "b": 12, "since": 68 } ], "alliances": [],
          "events": [ { "id": 9, "day": 70, "type": "peace", "category": "diplomacy", "title": "They made peace", "site": null, "factions": [4, 12] },
                      { "id": 8, "day": 68, "type": "war", "category": "war", "title": "They went to war", "site": 1, "factions": [4, 12] },
                      { "id": 7, "day": 67, "type": "trade", "category": "trade", "title": "A route", "site": null, "factions": [] } ],
          "players": [] }
        """;

    static StrategicView View(int news = 40) => MapDocument.Read(Encoding.UTF8.GetBytes(Map), news);

    [Fact]
    public void A_servers_map_becomes_a_view()
    {
        var v = View();
        Assert.True(v.Served);
        Assert.Equal((70, 9, 1, 0), (v.Day, v.LastSeq, v.Wars, v.Alliances));

        Assert.Equal(["Bogsink", "Mossholt"], v.Places.Select(p => p.Name));
        Assert.Equal(("camp", (int?)null, false, false), (v.Places[0].Tier, v.Places[0].Owner, v.Places[0].Capital, v.Places[0].Besieged));
        Assert.Equal(("town", (int?)4, true, true), (v.Places[1].Tier, v.Places[1].Owner, v.Places[1].Capital, v.Places[1].Besieged));
        Assert.All(v.Places, p => Assert.Null(p.People)); // the map does not tell it

        // the strategic map's corners lie where the server says, on a world 147456 units wide to each side
        Assert.Equal((1 - 100000 / 147456.0) / 2, v.Places[0].MapX, 9);
        Assert.Equal((1 + 100000 / 147456.0) / 2, v.Places[1].MapX, 9);
        Assert.Equal((0.5, 1.0), (v.Places[0].MapY, v.Places[1].MapY));

        Assert.Equal((1.0, 128 / 255.0, 0.0), v.Nations[0].Colour);
        Assert.Equal(("Ghast", true, true, 15, 1, (int?)null), (v.Nations[0].Leader, v.Nations[0].Empire, v.Nations[0].Ai, v.Nations[0].Places, v.Nations[0].Capital, v.Nations[0].Lord));
        Assert.Equal(("", false, 4, -1), (v.Nations[1].Leader, v.Nations[1].Empire, v.Nations[1].Lord, v.Nations[1].Capital));

        Assert.Equal([(1944, "Orren's section", "siege", true), (7, "Blackglass, a battalion", "idle", false)], v.Armies.Select(a => (a.Id, a.Name, a.Mission, a.InBattle)));
        var battle = Assert.Single(v.Battles); // the other is over
        Assert.Equal((3, v.Places[1].MapX, 69), (battle.Id, battle.MapX, battle.Start));
        Assert.Equal([4, 12], battle.Sides);
        Assert.Equal([7, 8, 9], v.News.Select(e => e.Seq)); // the oldest first, as a view of our own has them
        Assert.Equal([8, 9], View(news: 2).News.Select(e => e.Seq));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"error\":\"not here\"}")]
    [InlineData("<html>a page of somebody else</html>")]
    public void Something_else_is_not_taken_for_a_map(string text) => Assert.Throws<InvalidDataException>(() => MapDocument.Read(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void A_view_arrives_as_it_was_sent()
    {
        foreach (var sent in new[] { View(), HostTests.SomeView() })
        {
            byte[] packed = ViewPacket.Pack(sent);
            var got = ViewPacket.Unpack(packed);
            Assert.Equal(sent.Nations, got.Nations);
            Assert.Equal(sent.Places, got.Places);
            Assert.Equal(sent.Armies, got.Armies);
            Assert.Equal(sent.News, got.News);
            Assert.Equal(sent.Battles.Select(b => (b.Id, b.Stage, string.Join(',', b.Sides))), got.Battles.Select(b => (b.Id, b.Stage, string.Join(',', b.Sides))));
            Assert.Equal((sent.Epoch, sent.Day, sent.LastSeq, sent.Wars, sent.Alliances, sent.Served), (got.Epoch, got.Day, got.LastSeq, got.Wars, got.Alliances, got.Served));
            Assert.True(packed.Length < 12000, $"{packed.Length} bytes"); // once a strategic day for each player
        }
        Assert.Throws<InvalidDataException>(() => ViewPacket.Unpack([1, 2, 3, 4]));
        using var bomb = new MemoryStream();
        using (var press = new System.IO.Compression.BrotliStream(bomb, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true)) press.Write(new byte[32 << 20]);
        Assert.Throws<InvalidDataException>(() => ViewPacket.Unpack(bomb.ToArray()));
    }

    [Fact]
    public void A_servers_news_is_said_now_and_then_the_weightiest_first()
    {
        var ticker = new NewsTicker(new HostSettings { ServedEvery = 60 });
        NewsView Event(int seq, string type) => new(seq, seq, type, "", $"{type} {seq}", null, null);
        StrategicView Now(int epoch, params NewsView[] news) => View() with { Epoch = epoch, News = news, LastSeq = news.Length == 0 ? 0 : news[^1].Seq };

        Assert.Empty(ticker.Next(Now(1, Event(1, "war")), 0)); // what was there when the player came is not news
        var busy = Now(1, Event(1, "war"), Event(2, "peace"), Event(3, "empire_fell"), Event(4, "war"), Event(5, "trade"));
        Assert.Empty(ticker.Next(busy, 30));
        Assert.Equal(["empire_fell 3"], ticker.Next(busy, 61).Select(e => e.Text));
        Assert.Empty(ticker.Next(busy, 500)); // the others are in the client, not on screen
        Assert.Empty(ticker.Next(Now(1, Event(6, "trade")), 600)); // nothing that weighs
        Assert.Equal(["war 8"], ticker.Next(Now(1, Event(7, "war"), Event(8, "war")), 601).Select(e => e.Text)); // the latest of equals, and nothing was said lately
        Assert.Empty(ticker.Next(Now(2, Event(1, "war")), 900)); // another world
        Assert.Equal(["war 2"], ticker.Next(Now(2, Event(1, "war"), Event(2, "war")), 1000).Select(e => e.Text));
    }

    [Fact]
    public void A_games_own_news_is_said_as_it_happens()
    {
        var ticker = new NewsTicker(new HostSettings());
        StrategicView Now(int last) => View() with { Served = false, Epoch = 1, LastSeq = last, News = [.. Enumerable.Range(1, last).Select(i => new NewsView(i, i, i % 2 == 0 ? "war" : "trade", "", $"{i}", null, null))] };

        Assert.Empty(ticker.Next(Now(2), 0));
        Assert.Equal(["4", "6", "8"], ticker.Next(Now(10), 0.1).Select(e => e.Text));
        Assert.Equal(["10"], ticker.Next(Now(10), 0.2).Select(e => e.Text));
        Assert.Empty(ticker.Next(Now(10), 0.3));
    }
}
