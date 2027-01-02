using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using ArtOfWar.Bridge;

namespace ArtOfWar.Bridge.Tests;

/// <summary>
/// The link against a stand-in bridge that speaks docs/platform/BRIDGE.md: who it proves to be, what it tells, and that it comes back by itself.
/// </summary>
public sealed class PresenceLinkTests : IDisposable
{
    static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);

    readonly StandIn _bridge = new();
    readonly ConcurrentQueue<string> _log = new(), _errors = new();
    volatile IReadOnlyList<PresentPlayer> _here = [];

    PresenceLink Link(TimeSpan? leaveAfter = null, int? port = null, byte[]? key = null) =>
        new(new BridgeSettings("127.0.0.1", port ?? _bridge.Port, "meitou-1", key ?? Key), () => _here, _log.Enqueue, _errors.Enqueue) { LeaveAfter = leaveAfter ?? TimeSpan.FromSeconds(10) };

    public void Dispose() => _bridge.Dispose();

    [Fact]
    public async Task It_proves_itself_and_tells_who_is_here()
    {
        _here = [new("key_aa", "Sun Wu", 100, -2000), new("steam_1", "Wu Zixu")];
        using var link = Link();
        link.Start();
        link.Start(); // a second start is nothing
        using var game = await _bridge.Accept(Key);

        var first = await game.Next("player_join");
        Assert.Equal(("key_aa", "Sun Wu", 100.0, -2000.0), ((string)first["uid"]!, (string)first["name"]!, (double)first["x"]!, (double)first["z"]!));
        var second = await game.Next("player_join");
        Assert.Equal("steam_1", (string)second["uid"]!);
        Assert.Null(second["x"]); // where they are is not known yet
        Assert.True(link.Connected);
        Assert.Contains(_log, l => l.Contains("meitou-1"));

        _here = [new("key_aa", "Sun Wu", 100, -2010), new("steam_1", "Wu Zixu", 5, 6)]; // a step is not worth a message, a first place is
        var moved = await game.Next("positions");
        var place = Assert.Single(moved["list"]!.AsArray())!;
        Assert.Equal(("steam_1", 5.0, 6.0), ((string)place["uid"]!, (double)place["x"]!, (double)place["z"]!));

        _here = [new("key_aa", "Sunzi", 100, -2010), new("steam_1", "Wu Zixu", 5, 6)]; // the same player under another name
        var renamed = await game.Next("player_join");
        Assert.Equal(("key_aa", "Sunzi"), ((string)renamed["uid"]!, (string)renamed["name"]!));
    }

    [Fact]
    public async Task A_player_who_drops_out_for_a_moment_never_left()
    {
        var both = new PresentPlayer[] { new("key_aa", "Sun Wu"), new("key_bb", "Fan Li") };
        _here = both;
        using var link = Link(leaveAfter: TimeSpan.FromSeconds(3));
        link.Start();
        using var game = await _bridge.Accept(Key);
        await game.Next("player_join");
        await game.Next("player_join");

        _here = [both[0]];
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        _here = both;
        await Task.Delay(2500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(game.Seen, m => (string)m["t"]! == "player_leave");
        Assert.Equal(2, game.Seen.Count(m => (string)m["t"]! == "player_join"));

        _here = [both[0]];
        Assert.Equal("key_bb", (string)(await game.Next("player_leave"))["uid"]!);
    }

    [Fact]
    public async Task After_a_lost_connection_everybody_here_is_told_again()
    {
        _here = [new("key_aa", "Sun Wu")];
        using var link = Link();
        link.Start();
        var game = await _bridge.Accept(Key);
        await game.Next("player_join");
        game.Dispose(); // the strategic server restarts

        using var again = await _bridge.Accept(Key);
        Assert.Equal("key_aa", (string)(await again.Next("player_join"))["uid"]!);
        Assert.Contains(_errors, e => e.Contains("lost the strategic server"));
    }

    [Fact]
    public async Task A_full_server_is_announced_in_turns()
    {
        _here = [.. Enumerable.Range(0, 120).Select(i => new PresentPlayer($"key_{i}", $"Soldier {i}", i, i))];
        using var link = Link();
        link.Start();
        using var game = await _bridge.Accept(Key);
        await game.Next("player_join");
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.Equal(50, game.Seen.Count(m => (string)m["t"]! == "player_join")); // the bridge drops what comes faster than it takes
        await WaitFor(() => game.Seen.Count(m => (string)m["t"]! == "player_join") == 120);
        Assert.Equal(120, game.Seen.Where(m => (string)m["t"]! == "player_join").Select(m => (string)m["uid"]!).Distinct().Count());
    }

    [Fact]
    public async Task Thrown_out_at_once_it_waits_longer_each_time()
    {
        using var link = Link();
        link.Start();
        var waits = new List<double>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 4; i++)
        {
            using var game = await _bridge.Accept(Key);
            waits.Add(clock.Elapsed.TotalSeconds);
            await game.Say(new JsonObject { ["t"] = "error", ["code"] = "replaced", ["message"] = "another connection took over this game id" });
            clock.Restart();
        }
        Assert.True(waits[3] > 3, $"the fourth try came {waits[3]:0.0} s after the third ({string.Join(", ", waits.Select(w => $"{w:0.0}"))})");
        Assert.Contains(_errors, e => e.Contains("replaced"));
    }

    [Fact]
    public async Task A_refusal_is_told_once_and_the_game_goes_on()
    {
        using var link = Link(key: RandomNumberGenerator.GetBytes(32));
        link.Start();
        for (int i = 0; i < 3; i++) await _bridge.Refuse();
        await WaitFor(() => !_errors.IsEmpty);
        Assert.Contains("auth_failed", Assert.Single(_errors));
        Assert.False(link.Connected);
    }

    [Fact]
    public async Task Nobody_answering_is_told_once()
    {
        int closed = _bridge.Port;
        _bridge.Dispose();
        using var link = Link(port: closed);
        link.Start();
        await WaitFor(() => !_errors.IsEmpty);
        await Task.Delay(3500, TestContext.Current.CancellationToken); // two more tries
        Assert.Contains("cannot reach", Assert.Single(_errors));
    }

    static async Task WaitFor(Func<bool> done)
    {
        for (int i = 0; i < 100 && !done(); i++) await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.True(done());
    }

    /// <summary>
    /// A bridge that checks the proof as strategic-server/src/bridge.js does.
    /// </summary>
    sealed class StandIn : IDisposable
    {
        readonly TcpListener _listener;

        public StandIn()
        {
            Port = Ports.Free(1)[0];
            _listener = new TcpListener(IPAddress.Loopback, Port);
            _listener.Start();
        }

        public int Port { get; }

        public async Task<Game> Accept(byte[] key)
        {
            var game = await Greet();
            var auth = await game.Next("auth");
            string proof = Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{game.Nonce}:{auth["id"]}")));
            Assert.Equal(proof, (string)auth["proof"]!);
            Assert.Equal(1, (int)auth["v"]!);
            await game.Say(new JsonObject { ["t"] = "ready", ["v"] = 1, ["seq"] = 0, ["epoch"] = "e" });
            await game.Say(new JsonObject { ["t"] = "snapshot", ["seq"] = 0, ["sites"] = new JsonArray() });
            return game;
        }

        public async Task Refuse()
        {
            using var game = await Greet();
            await game.Next("auth");
            await game.Say(new JsonObject { ["t"] = "error", ["code"] = "auth_failed", ["message"] = "bad proof" });
        }

        async Task<Game> Greet()
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var game = new Game(await _listener.AcceptTcpClientAsync(limit.Token));
            await game.Say(new JsonObject { ["t"] = "hello", ["v"] = 1, ["nonce"] = game.Nonce, ["day"] = 1 });
            return game;
        }

        public void Dispose() => _listener.Dispose();
    }

    sealed class Game : IDisposable
    {
        readonly TcpClient _client;
        readonly Channel<JsonObject> _messages = Channel.CreateUnbounded<JsonObject>();
        readonly ConcurrentQueue<JsonObject> _seen = new();

        public Game(TcpClient client)
        {
            _client = client;
            _ = Read();
        }

        public string Nonce { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

        /// <summary>
        /// Everything the link said so far.
        /// </summary>
        public IReadOnlyCollection<JsonObject> Seen => _seen;

        async Task Read()
        {
            try
            {
                using var reader = new StreamReader(_client.GetStream());
                while (await reader.ReadLineAsync() is { } line)
                {
                    var message = (JsonObject)JsonNode.Parse(line)!;
                    _seen.Enqueue(message);
                    _messages.Writer.TryWrite(message);
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                // closed
            }
            _messages.Writer.TryComplete();
        }

        /// <summary>
        /// The next message of <paramref name="type"/>, skipping others.
        /// </summary>
        public async Task<JsonObject> Next(string type)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (true)
            {
                var message = await _messages.Reader.ReadAsync(limit.Token);
                if ((string)message["t"]! == type) return message;
            }
        }

        public async Task Say(JsonObject message) => await _client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(message.ToJsonString() + "\n"));

        public void Dispose() => _client.Dispose();
    }
}
