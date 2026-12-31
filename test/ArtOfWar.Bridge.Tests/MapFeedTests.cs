using System.Net;
using System.Text;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Bridge.Tests;

/// <summary>
/// The map feed against a server that answers, falls silent, talks nonsense and begins a new world. Against the real one:
/// <see cref="StrategicServerTests.Its_nations_are_shown_in_the_game"/>.
/// </summary>
public sealed class MapFeedTests
{
    static string Map(int day, int seq) => $$"""{"day":{{day}},"size":1000,"seq":{{seq}},"game":null,"sites":[],"factions":[],"assets":[],"battles":[],"wars":[],"alliances":[],"events":[]}""";

    [Fact]
    public async Task The_last_map_stands_while_the_server_does_not()
    {
        int port = Ports.Free(1)[0], asked = 0, unchanged = 0;
        string answer = Map(5, 10);
        using var server = new HttpListener();
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        _ = Serve();
        async Task Serve()
        {
            while (server.IsListening)
            {
                var c = await server.GetContextAsync();
                string now = answer, tag = $"\"{now.GetHashCode()}\"";
                asked++;
                if (c.Request.Url!.AbsolutePath != "/v1/map") c.Response.StatusCode = 404;
                else if (now == "") c.Response.StatusCode = 503;
                else if (c.Request.Headers["If-None-Match"] == tag) { unchanged++; c.Response.StatusCode = 304; }
                else { c.Response.Headers["ETag"] = tag; await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(now)); }
                c.Response.Close();
            }
        }

        var said = new List<string>();
        var wrong = new List<string>();
        var feed = new MapFeed(new Uri($"http://127.0.0.1:{port}"), 40, said.Add, wrong.Add, TimeSpan.FromMilliseconds(20));
        using var stop = new CancellationTokenSource();
        var running = feed.Run(stop.Token);

        await Until(() => feed.View is { Day: 5, Epoch: 1 } && unchanged > 2);
        var first = feed.View;
        answer = "";
        int before = asked;
        await Until(() => asked > before + 4);
        Assert.Same(first, feed.View);
        Assert.Single(wrong); // said once, not every time it asks
        answer = "<html>";
        await Until(() => wrong.Count == 2);
        Assert.Same(first, feed.View);
        answer = Map(6, 12);
        await Until(() => feed.View is { Day: 6, Epoch: 1 });
        answer = Map(0, 1); // a new season: another world, whose news is not a continuation
        await Until(() => feed.View is { Day: 0, Epoch: 2 });
        Assert.Equal(2, said.Count); // when it was first read, and again after the trouble

        stop.Cancel();
        await running;
        server.Stop();
    }

    [Fact]
    public void Only_an_address_is_taken()
    {
        MapFeed? Of(string? at) => MapFeed.FromEnvironment(name => name == MapFeed.Variable ? at : null, 40, _ => { }, _ => { });
        Assert.Null(Of(null));
        Assert.Null(Of(" "));
        Assert.NotNull(Of("http://127.0.0.1:4053"));
        Assert.Throws<InvalidDataException>(() => Of("127.0.0.1:4053"));
        Assert.Throws<InvalidDataException>(() => Of("file:///etc/passwd"));
    }

    static async Task Until(Func<bool> so)
    {
        for (int i = 0; i < 500 && !so(); i++) await Task.Delay(20);
        Assert.True(so());
    }
}
