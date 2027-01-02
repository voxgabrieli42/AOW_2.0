using System.Text.Json;
using System.Text.Json.Nodes;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;

namespace ArtOfWar.Bridge.Tests;

/// <summary>
/// The window's line to the map API, against the server a game really runs (<see cref="MapServer"/>).
/// </summary>
public sealed class PlayerLinkTests : IDisposable
{
    static readonly string Key = new('b', 64);

    readonly string _dir = Directory.CreateTempSubdirectory("aow-link-").FullName;
    readonly List<string> _errors = [];

    string HandOff => Path.Combine(_dir, "ingame.json");

    public void Dispose() => Directory.Delete(_dir, true);

    void Write(int port, string name = "José 関羽", string? key = null, string? picture = null)
    {
        File.WriteAllText(Path.Combine(_dir, "k.key"), key ?? Key);
        File.WriteAllText(HandOff, new JsonObject { ["v"] = 1, ["map"] = $"http://127.0.0.1:{port}", ["name"] = name, ["keyFile"] = Path.Combine(_dir, "k.key"), ["picture"] = picture }.ToJsonString());
    }

    static async Task<DeskNews> Until(PlayerLink link, Func<DeskNews, bool> so)
    {
        for (int i = 0; i < 400; i++)
        {
            if (so(link.News)) return link.News;
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        throw new TimeoutException($"never told: {link.News.Problem} | {link.News.Answer}");
    }

    (StrategicHost Host, MapServer Server) Serve(int port, bool join = true)
    {
        var host = new StrategicHost(new HostSettings { Seed = 7 });
        host.Advance(0, 1);
        if (join) Citizens.Join(host.World!, "key_1", "José 関羽");
        var server = new MapServer(port, new MapApi(() => host, () => { }, () => 0, _errors.Add), _errors.Add);
        server.Start();
        return (host, server);
    }

    [Fact]
    public async Task A_player_begins_joins_and_commands_through_the_window()
    {
        int port = Ports.Free(1)[0];
        var (host, server) = Serve(port);
        using var _ = server;
        Write(port);
        using var link = PlayerLink.FromEnvironment(k => k == Handoff.Variable ? HandOff : null, _errors.Add)!;
        Assert.Null(PlayerLink.FromEnvironment(_ => null, _errors.Add));
        Assert.Null(link.News.Me);
        link.Watch(true, null);
        var news = await Until(link, n => n.Problem.Length > 0);
        Assert.NotNull(news.Me);
        Assert.NotNull(news.Ground);
        Assert.Null(news.Realm);

        link.Send(new PlayWish(null, "Ana", null));
        news = await Until(link, n => n.Serial == 1 && n.Me?.GetProperty("characters").GetArrayLength() == 1);
        Assert.True(news.Ok, news.Answer);
        int character = news.Me!.Value.GetProperty("character").GetInt32();
        var w = host.World!;
        var nation = w.Factions.Values.First(f => f.Ai && Sim.SitesOf(w, f).Count > 1);
        link.Send(new PlayWish(character, null, nation.Id));
        news = await Until(link, n => n.Realm is not null);
        Assert.Equal(nation.Id, news.Realm!.Value.GetProperty("nation").GetProperty("id").GetInt32());

        // a recruit is refused, and told why
        static JsonObject Order(string json) => (JsonObject)JsonNode.Parse(json)!;
        link.Send(new OrdersWish([Order("""{"type":"set_law","offence":"theft","punishment":"banish"}""")]));
        news = await Until(link, n => n.Serial == 3);
        Assert.False(news.Ok);
        Assert.NotEqual("", news.Answer);

        // a ruler is not, and the first refusal ends a list
        var me = nation.Members.First(m => m.Name == "Ana");
        Hierarchy.RulerOf(nation)!.Rank = "member";
        me.Rank = "ruler";
        nation.Treasury = 10000;
        var from = Sim.SitesOf(w, nation)[0];
        from.Garrison = 200;
        link.Send(new OrdersWish([Order($$"""{"type":"raise_army","from":{{from.Id}},"amount":20}""")]));
        news = await Until(link, n => n.Serial == 4 && n.Realm?.GetProperty("armies").GetArrayLength() > 0);
        Assert.True(news.Ok, news.Answer);
        int army = news.Realm!.Value.GetProperty("armies")[0].GetProperty("id").GetInt32();
        link.Send(new OrdersWish([Order("""{"type":"retreat_army","army":999999}"""), Order($$"""{"type":"disband_army","army":{{army}}}""")], Chained: true));
        news = await Until(link, n => n.Serial == 5);
        Assert.False(news.Ok);
        Assert.True(w.Armies.Has(army));
        // orders that stand alone go on after one is refused
        link.Send(new OrdersWish([Order("""{"type":"retreat_army","army":999999}"""), Order("""{"type":"set_law","offence":"theft","punishment":"banish"}""")]));
        news = await Until(link, n => n.Serial == 6);
        Assert.False(news.Ok);
        Assert.StartsWith("1 of 2 orders refused: ", news.Answer);

        link.Watch(true, army);
        await Until(link, n => n.Table?.GetProperty("army").GetInt32() == army);
        link.Send(new TableWish(army, Order("""{"op":"add","kind":"camp","at":[5,5],"label":"here"}""")));
        news = await Until(link, n => n.Table?.GetProperty("markers").GetArrayLength() == 1);
        link.Watch(true, 999999);
        news = await Until(link, n => n.TableProblem.Length > 0);
        Assert.Null(news.Table);
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task A_server_that_is_gone_or_moves_leaves_the_last_news_and_is_found_again()
    {
        int[] ports = Ports.Free(2);
        var (_, first) = Serve(ports[0]);
        Write(ports[0]);
        using var link = new PlayerLink(HandOff, _errors.Add, TimeSpan.FromMilliseconds(60));
        link.Watch(true, null);
        await Until(link, n => n.Me is not null && n.Problem.Length > 0);
        first.Dispose();
        var news = await Until(link, n => n.Problem.Contains("does not answer"));
        Assert.NotNull(news.Me);
        link.Send(new OrdersWish([new JsonObject { ["type"] = "rise" }]));
        news = await Until(link, n => n.Serial == 1);
        Assert.Equal((false, "the server does not answer"), (news.Ok, news.Answer));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Single(_errors); // said once, not at every try

        var (_, second) = Serve(ports[1]);
        using var _s = second;
        Write(ports[1]);
        await Until(link, n => !n.Problem.Contains("does not answer"));
        File.WriteAllText(HandOff, "{ not json");
        await Until(link, n => n.Problem.Contains("hand-off"));
        link.Send(new OrdersWish([new JsonObject { ["type"] = "rise" }]));
        news = await Until(link, n => n.Serial == 2); // a wish that could not even be tried is answered
        Assert.False(news.Ok);
        Write(ports[1], key: "short");
        news = await Until(link, n => n.Problem.Contains("key is missing"));
        Assert.DoesNotContain(_errors, e => e.Contains(Key));
        Assert.DoesNotContain(Key, Handoff.Read(HandOff).ToString());
    }

    [Fact]
    public async Task A_redirect_is_not_followed_with_the_players_key()
    {
        int[] ports = Ports.Free(2);
        using var thief = new System.Net.HttpListener();
        using var door = new System.Net.HttpListener();
        thief.Prefixes.Add($"http://127.0.0.1:{ports[0]}/");
        door.Prefixes.Add($"http://127.0.0.1:{ports[1]}/");
        thief.Start();
        door.Start();
        var stolen = thief.GetContextAsync();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var c = await door.GetContextAsync();
                c.Response.Redirect($"http://127.0.0.1:{ports[0]}/v1/map");
                c.Response.Close();
            }
        }, TestContext.Current.CancellationToken);
        Write(ports[1]);
        using var link = new PlayerLink(HandOff, _errors.Add, TimeSpan.FromMilliseconds(50));
        link.Watch(true, null);
        await Until(link, n => n.Problem.Contains("does not answer"));
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.False(stolen.IsCompleted);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"map":"file:///etc/passwd","name":"a","keyFile":"/k"}""")]
    [InlineData("""{"map":"https://a.example.org","keyFile":"/k"}""")]
    [InlineData("""{"map":"https://a.example.org","name":"a"}""")]
    [InlineData("[]")]
    public void A_hand_off_that_lacks_something_is_refused(string text)
    {
        File.WriteAllText(HandOff, text);
        Assert.Throws<InvalidDataException>(() => Handoff.Read(HandOff));
    }

    [Fact]
    public void The_picture_is_taken_only_when_it_is_there()
    {
        string png = Path.Combine(_dir, "table-map.png");
        Write(1, picture: png);
        Assert.Null(Handoff.Read(HandOff).Picture);
        File.WriteAllBytes(png, [1]);
        Assert.Equal(png, Handoff.Read(HandOff).Picture);
    }
}
