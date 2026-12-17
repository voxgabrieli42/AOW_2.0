using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Bridge.Tests;

public class MapServerTests
{
    [Fact]
    public async Task The_map_api_answers_over_http()
    {
        var stop = TestContext.Current.CancellationToken;
        var host = new StrategicHost(new HostSettings { Seed = 7 });
        host.Advance(0, 1);
        Citizens.Join(host.World!, "key_1", "José Ñandú");
        var errors = new List<string>();
        int port = Ports.Free(1)[0];
        using var server = new MapServer(port, new MapApi(() => host, () => { }, () => 0, errors.Add), errors.Add);
        server.Start();
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new string('a', 64));

        var map = await http.GetAsync("/v1/map", stop);
        Assert.Equal((HttpStatusCode.OK, "application/json"), (map.StatusCode, map.Content.Headers.ContentType?.MediaType));
        var again = new HttpRequestMessage(HttpMethod.Get, "/v1/map");
        again.Headers.IfNoneMatch.Add(map.Headers.ETag!);
        Assert.Equal(HttpStatusCode.NotModified, (await http.SendAsync(again, stop)).StatusCode);
        Assert.Contains("José Ñandú", await http.GetStringAsync("/v1/me?name=Jos%C3%A9+%C3%91and%C3%BA", stop));
        var play = await http.PostAsync("/v1/play", new StringContent("{\"name\":\"José Ñandú\",\"newName\":\"関羽\"}", Encoding.UTF8, "application/json"), stop);
        Assert.Equal(HttpStatusCode.OK, play.StatusCode);
        Assert.Contains("関羽", await play.Content.ReadAsStringAsync(stop));
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("/v1/play", new StringContent(new string('x', 100_000)), stop)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/nothing", stop)).StatusCode);

        // Everybody behind the door has their own measure.
        async Task<HttpStatusCode> From(string who)
        {
            var ask = new HttpRequestMessage(HttpMethod.Get, "/v1/season");
            ask.Headers.Add("x-forwarded-for", who);
            return (await http.SendAsync(ask, stop)).StatusCode;
        }
        for (int i = 0; i < 600; i++) Assert.Equal(HttpStatusCode.OK, await From("203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await From("203.0.113.1"));
        Assert.Equal(HttpStatusCode.OK, await From("203.0.113.2"));
        Assert.Empty(errors);
    }

    [Fact]
    public async Task A_port_that_is_taken_is_tried_again_until_it_is_free()
    {
        var stop = TestContext.Current.CancellationToken;
        var host = new StrategicHost(new HostSettings { Seed = 7 });
        host.Advance(0, 1);
        var errors = new List<string>();
        int port = Ports.Free(1)[0];
        var holder = new System.Net.Sockets.TcpListener(IPAddress.Loopback, port);
        holder.Start();
        using var server = new MapServer(port, new MapApi(() => host, () => { }, () => 0, errors.Add), errors.Add);
        server.Start();
        Assert.Contains(errors, e => e.Contains("tried again"));
        holder.Stop();
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        for (int i = 0; ; i++)
        {
            if ((await http.GetAsync("/v1/season", stop).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result.StatusCode : default, stop)) == HttpStatusCode.OK) break;
            Assert.True(i < 40, "it never began to answer");
            await Task.Delay(250, stop);
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    [InlineData("4053", 4053)]
    public void The_port_comes_from_the_environment(string? value, int? port) => Assert.Equal(port, MapServer.PortFrom(_ => value));

    [Theory]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("http://x")]
    public void A_port_that_is_none_is_refused(string value) => Assert.Throws<InvalidDataException>(() => MapServer.PortFrom(_ => value));
}
