using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ArtOfWar.Bridge;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Bridge.Tests;

/// <summary>
/// The link against the real strategic server (strategic-server/src/server.js, a throwaway world of its own) and its map API asked as the desktop
/// client asks it: a player the game server reports can choose a character and reach the war table, and one who left cannot. Skipped without Node or
/// before <c>npm ci</c> in strategic-server.
/// </summary>
public sealed class StrategicServerTests : IAsyncLifetime
{
    static readonly string Server = Path.GetFullPath(Path.Combine(Here(), "..", "..", "strategic-server"));

    readonly string _data = Directory.CreateTempSubdirectory("aow-bridge-").FullName;
    readonly int[] _ports = Ports.Free(3); // the dashboard, the map API, the bridge
    readonly HttpClient _http = new();
    Process? _node;
    volatile IReadOnlyList<PresentPlayer> _here = [];

    static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    public async ValueTask InitializeAsync()
    {
        if (!Directory.Exists(Path.Combine(Server, "node_modules"))) Assert.Skip("strategic-server has no node_modules: run npm ci there");
        _http.BaseAddress = new Uri($"http://127.0.0.1:{_ports[1]}");
        _http.Timeout = TimeSpan.FromSeconds(10);
        await Start(fresh: true);
    }

    async Task Start(bool fresh)
    {
        var start = new ProcessStartInfo("node", "src/server.js") { WorkingDirectory = Server, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var (name, value) in new Dictionary<string, string>
        {
            ["PORT"] = $"{_ports[0]}", ["MAP_PORT"] = $"{_ports[1]}", ["BRIDGE_PORT"] = $"{_ports[2]}", ["DATA_DIR"] = _data, ["FRESH"] = fresh ? "1" : "0",
            ["SPEED"] = "60", ["BOTS"] = "12", ["FRONTLINE"] = "0", ["MAP_HOST"] = "127.0.0.1",
        }) start.Environment[name] = value;
        try
        {
            _node = Process.Start(start)!;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Skip("node is not installed");
        }
        _node!.OutputDataReceived += (_, _) => { };
        _node.ErrorDataReceived += (_, _) => { };
        _node.BeginOutputReadLine();
        _node.BeginErrorReadLine();
        for (int i = 0; ; i++)
        {
            try
            {
                if ((await _http.GetAsync("/v1/map")).IsSuccessStatusCode) return;
            }
            catch (HttpRequestException) when (i < 100)
            {
                // not up yet
            }
            await Task.Delay(200);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Stop();
        _http.Dispose();
        Directory.Delete(_data, recursive: true);
    }

    async Task Stop()
    {
        if (_node is null) return;
        if (!_node.HasExited) _node.Kill();
        await _node.WaitForExitAsync();
        _node.Dispose();
        _node = null;
    }

    PresenceLink Link()
    {
        string? Env(string name) => name switch { "AOW_BRIDGE_KEYFILE" => Path.Combine(_data, "bridge.key"), "AOW_BRIDGE_PORT" => $"{_ports[2]}", _ => null };
        return new PresenceLink(BridgeSettings.FromEnvironment(Env)!, () => _here, _ => { }, _ => { }) { LeaveAfter = TimeSpan.FromSeconds(2) };
    }

    /// <summary>
    /// A request with a player's key, as client/desktop/lib/api.js makes it.
    /// </summary>
    async Task<(HttpStatusCode Status, JsonNode? Body)> Ask(string key, string path, JsonObject? body = null)
    {
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (body is not null) request.Content = JsonContent.Create<JsonNode>(body);
        using var response = await _http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonNode>());
    }

    async Task<JsonNode> Until(string key, string path, Func<JsonNode, bool> holds)
    {
        JsonNode? last = null;
        for (int i = 0; i < 150; i++)
        {
            last = (await Ask(key, path)).Body;
            if (last is not null && holds(last)) return last;
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
        throw new TimeoutException($"{path} never answered as expected; last: {last?.ToJsonString()}");
    }

    static string NewKey() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    static string Named(string path, string name) => $"{path}?name={Uri.EscapeDataString(name)}";

    [Fact]
    public async Task A_player_reported_by_the_game_server_reaches_the_war_table()
    {
        const string name = "Zhuge Liang";
        string key = NewKey();
        Assert.Equal("offline", (string)(await Ask(key, Named("/v1/table", name))).Body!["code"]!); // "connect to the game server first"

        _here = [new("key_00112233445566778899aabbccddeeff", name, -51200, 2700)];
        using var link = Link();
        link.Start();
        var me = await Until(key, Named("/v1/me", name), m => (bool)m["player"]!["online"]!);
        Assert.Empty(me["characters"]!.AsArray());
        Assert.Equal("no_character", (string)(await Ask(key, Named("/v1/table", name))).Body!["code"]!);

        // a nation that takes recruits and has an army in the field, whose tent carries a table
        int? nation = null;
        for (int i = 0; i < 100 && nation is null; i++)
        {
            var map = (await Ask(key, "/v1/map")).Body!;
            var open = map["factions"]!.AsArray().Where(f => (bool?)f!["open"] == true).Select(f => (int)f!["id"]!).ToHashSet();
            foreach (int id in map["assets"]!.AsArray().Where(a => (string)a!["kind"]! == "army").Select(a => (int)a!["faction"]!).Where(open.Contains).Distinct())
            {
                var (status, _) = await Ask(key, "/v1/play", new JsonObject { ["name"] = name, ["character"] = null, ["newName"] = name, ["faction"] = new JsonObject { ["choice"] = "join", ["id"] = id } });
                if (status != HttpStatusCode.OK) continue;
                nation = id;
                break;
            }
            if (nation is null) await Task.Delay(200, TestContext.Current.CancellationToken);
        }
        Assert.NotNull(nation);

        var (open_, tables) = await Ask(key, Named("/v1/table", name));
        Assert.Equal(HttpStatusCode.OK, open_);
        Assert.NotEmpty(tables!["tables"]!.AsArray());
        me = (await Ask(key, Named("/v1/me", name))).Body!;
        Assert.Equal(nation, (int)me["you"]!["faction"]!["id"]!);
        Assert.NotNull(me["you"]!["place"]); // where the game server said they are

        _here = [];
        await Until(key, Named("/v1/table", name), t => (string?)t["code"] == "offline");
    }

    [Fact]
    public async Task Its_nations_are_shown_in_the_game()
    {
        var wrong = new List<string>();
        var feed = new MapFeed(_http.BaseAddress!, 40, _ => { }, wrong.Add, TimeSpan.FromMilliseconds(100));
        feed.Start();
        for (int i = 0; i < 150 && feed.View is not { Day: > 200, Armies.Count: > 0 }; i++) await Task.Delay(100, TestContext.Current.CancellationToken); // 60 days a second
        var v = feed.View!;
        Assert.Empty(wrong);
        Assert.True(v.Served && v.Day > 200 && v.Armies.Count > 0, $"day {v.Day}, {v.Armies.Count} armies");
        Assert.Equal(120, v.Places.Count);
        Assert.All(v.Places, p => Assert.True(p.MapX is >= 0 and <= 1 && p.MapY is >= 0 and <= 1 && p.Name.Length > 0 && (p.Owner is null || v.Nation(p.Owner) is not null)));
        Assert.All(v.Armies, a => Assert.True(v.Nation(a.Faction) is not null && a.Id > 0 && a.Troops > 0 && a.Name.Length > 0));
        Assert.All(v.Nations, n => Assert.True(n.Name.Length > 0 && n.Places == v.Places.Count(p => p.Owner == n.Id)));
        Assert.Contains(v.Places, p => p.Capital);
        Assert.Equal(40, v.News.Count);
        Assert.True(v.News.Zip(v.News.Skip(1)).All(x => x.First.Seq < x.Second.Seq) && v.News[^1].Seq <= v.LastSeq);
        Assert.StartsWith($"Day {v.Day}:", StrategicHost.Report(v));
    }

    [Fact]
    public async Task A_restarted_strategic_server_is_told_again()
    {
        const string name = "Guan Yu";
        string key = NewKey();
        _here = [new("steam_76561198000000000", name)];
        using var link = Link();
        link.Start();
        await Until(key, Named("/v1/me", name), m => (bool)m["player"]!["online"]!);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        await Stop();
        await Start(fresh: true);
        await Until(key, Named("/v1/me", name), m => (bool)m["player"]!["online"]!);
    }
}
