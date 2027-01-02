using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Bridge;

/// <summary>
/// A player on this game server now.
/// </summary>
/// <param name="Id">Who the player is, whatever name they use (<see cref="BridgeSettings.IsPlayerId"/>).</param>
/// <param name="Name">The name they play under: the one their Art of War client asks the map API with.</param>
/// <param name="X">Where they are, in game units, when known.</param>
/// <param name="Z">See <paramref name="X"/>.</param>
public sealed record PresentPlayer(string Id, string Name, double? X = null, double? Z = null);

/// <summary>
/// Keeps the strategic server told who plays here and where they are (docs/platform/BRIDGE.md "Uplink": <c>player_join</c>, <c>player_leave</c>,
/// <c>positions</c>). All of it runs on its own task: the game only answers <c>present</c> when asked, once a second, and never waits for the network.
/// A lost connection is tried again after 1 second, doubling to 30; the strategic server puts everybody of a lost connection offline, so after a new
/// one everybody present is announced again. A player who drops out is reported gone only after <see cref="LeaveAfter"/>, so a short cut in their own
/// connection does not put their nation to sleep.
/// </summary>
public sealed class PresenceLink : IDisposable
{
    const int Protocol = 1, MostPositions = 200;

    /// <summary>
    /// Players announced at most a second: the bridge takes 200 messages a second and drops what is over, and a full server is announced whole after
    /// a lost connection.
    /// </summary>
    const int MostJoins = 50;

    /// <summary>
    /// A position is sent when the player moved this far (game units, tenths of a metre).
    /// </summary>
    const double Moved = 50;

    static readonly TimeSpan Every = TimeSpan.FromSeconds(1), Answer = TimeSpan.FromSeconds(10), FirstWait = TimeSpan.FromSeconds(1), MostWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The bridge drops a connection silent for 60 seconds.
    /// </summary>
    static readonly TimeSpan PingEvery = TimeSpan.FromSeconds(20);

    readonly BridgeSettings _settings;
    readonly Func<IReadOnlyList<PresentPlayer>> _present;
    readonly Action<string> _log, _logError;
    readonly CancellationTokenSource _stop = new();
    readonly Lock _gate = new();
    Task? _running;
    string? _lastProblem;
    volatile bool _connected;

    /// <param name="settings">The bridge and the key.</param>
    /// <param name="present">Who is here now. Called on the link's own task: it must be safe from any thread and quick.</param>
    /// <param name="log">Connected and disconnected, once each.</param>
    /// <param name="logError">What keeps the link from working, once per reason.</param>
    public PresenceLink(BridgeSettings settings, Func<IReadOnlyList<PresentPlayer>> present, Action<string> log, Action<string> logError)
    {
        _settings = settings;
        _present = present;
        _log = log;
        _logError = logError;
    }

    /// <summary>
    /// How long a player must be gone before the strategic server is told.
    /// </summary>
    public TimeSpan LeaveAfter { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Whether the strategic server knows this game server now.
    /// </summary>
    public bool Connected => _connected;

    /// <summary>
    /// Starts the link; once started, again does nothing.
    /// </summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_stop.IsCancellationRequested) return;
            _running ??= Task.Run(() => Run(_stop.Token));
        }
    }

    /// <summary>
    /// Ends the link. The strategic server puts the players of a closed connection offline by itself.
    /// </summary>
    public void Dispose()
    {
        _stop.Cancel();
        try
        {
            _running?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // it was told to stop
        }
    }

    async Task Run(CancellationToken stop)
    {
        var wait = FirstWait;
        while (!stop.IsCancellationRequested)
        {
            bool reached = false;
            long started = TimeProvider.System.GetTimestamp();
            try
            {
                await Session(() => reached = true, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) // whatever it was, the game goes on and the link is tried again
            {
                Problem(reached, e);
            }
            finally
            {
                _connected = false;
            }

            // one that ended at once does not count as working: two servers under one name would throw each other out every second
            if (reached && TimeProvider.System.GetElapsedTime(started) > MostWait) wait = FirstWait;
            try
            {
                await Task.Delay(wait, stop);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            wait = wait + wait < MostWait ? wait + wait : MostWait;
        }
    }

    /// <summary>
    /// One line per reason until the link works again, not one per try.
    /// </summary>
    void Problem(bool reached, Exception e)
    {
        string why = e switch
        {
            BridgeRefusedException refused => $"it refused this game server ({refused.Message})",
            SocketException or IOException { InnerException: SocketException } => e.InnerException?.Message ?? e.Message,
            OperationCanceledException or TimeoutException => "it did not answer in time",
            _ => e.Message,
        };
        string line = reached ? $"lost the strategic server at {_settings.Host}:{_settings.Port}: {why}; trying again"
            : $"cannot reach the strategic server at {_settings.Host}:{_settings.Port}: {why}; the war table stays closed to the players until it answers";
        if (line == _lastProblem) return;

        _lastProblem = line;
        _logError(line);
    }

    // ───────────── One connection ─────────────

    async Task Session(Action ready, CancellationToken stop)
    {
        using var tcp = new TcpClient { NoDelay = true };
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            limit.CancelAfter(Answer);
            await tcp.ConnectAsync(_settings.Host, _settings.Port, limit.Token);
        }

        using var stream = tcp.GetStream();
        using var reader = new StreamReader(stream, new UTF8Encoding(false));
        await Handshake(stream, reader, stop);
        ready();
        _connected = true;
        _lastProblem = null;
        _log($"connected to the strategic server at {_settings.Host}:{_settings.Port} as {_settings.GameId}: it is told who plays here");

        using var both = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var listening = Listen(reader, both.Token);
        var telling = Tell(stream, both.Token);
        var first = await Task.WhenAny(listening, telling);
        await both.CancelAsync();
        tcp.Close(); // ends a read that is under way
        try
        {
            await first;
        }
        finally
        {
            await Task.WhenAll(Quiet(listening), Quiet(telling));
        }
    }

    static async Task Quiet(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception)
        {
            // the other side's end is the one that is reported
        }
    }

    async Task Handshake(NetworkStream stream, StreamReader reader, CancellationToken stop)
    {
        var hello = await Read(reader, stop);
        if (Text(hello, "t") == "error") throw Refused(hello);
        if (Text(hello, "t") != "hello" || Text(hello, "nonce") is not { Length: > 0 } nonce) throw new IOException("that is not an Art of War bridge");

        string proof = Convert.ToHexStringLower(HMACSHA256.HashData(_settings.Key, Encoding.UTF8.GetBytes($"{nonce}:{_settings.GameId}")));
        await Send(stream, new JsonObject { ["t"] = "auth", ["v"] = Protocol, ["id"] = _settings.GameId, ["proof"] = proof, ["resume"] = 0 }, stop);
        var ready = await Read(reader, stop);
        if (Text(ready, "t") == "error") throw Refused(ready);
        if (Text(ready, "t") != "ready") throw new IOException("the bridge did not say it was ready");
    }

    /// <summary>
    /// Reads what the strategic server says until it closes the connection. Only refusals matter here: what happens in the strategic world (the rest of
    /// the downlink) is not used yet.
    /// </summary>
    async Task Listen(StreamReader reader, CancellationToken stop)
    {
        while (await reader.ReadLineAsync(stop) is { } line)
        {
            if (!line.Contains("\"error\"", StringComparison.Ordinal)) continue;

            var message = Parse(line);
            if (Text(message, "t") != "error") continue;
            if (message!["id"] is null) throw Refused(message); // about the connection: the server closes it
            _logError($"the strategic server did not take a player: {Text(message, "message")} ({Text(message, "code")})");
        }
        throw new IOException("it closed the connection");
    }

    /// <summary>
    /// Tells who came, who left and where they are, once a second.
    /// </summary>
    async Task Tell(NetworkStream stream, CancellationToken stop)
    {
        var told = new Dictionary<string, Told>(StringComparer.Ordinal);
        long asked = 0;
        var clock = TimeProvider.System;
        long lastSent = clock.GetTimestamp();
        using var timer = new PeriodicTimer(Every);
        do
        {
            long now = clock.GetTimestamp();
            var list = new JsonArray();
            int joins = 0;
            foreach (var p in _present())
            {
                if (!told.TryGetValue(p.Id, out var known) || known.Name != p.Name)
                {
                    if (joins++ >= MostJoins) continue; // the next second's
                    var join = new JsonObject { ["t"] = "player_join", ["id"] = ++asked, ["uid"] = p.Id, ["name"] = p.Name };
                    if (p is { X: { } x, Z: { } z }) (join["x"], join["z"]) = (Math.Round(x, 1), Math.Round(z, 1));
                    await Send(stream, join, stop);
                    lastSent = now;
                    told[p.Id] = new Told(p.Name, p.X, p.Z, now);
                    continue;
                }

                known.Seen = now;
                if (p is not { X: { } px, Z: { } pz } || known.X is { } kx && known.Z is { } kz && Math.Abs(px - kx) < Moved && Math.Abs(pz - kz) < Moved) continue;

                (known.X, known.Z) = (px, pz);
                list.Add(new JsonObject { ["uid"] = p.Id, ["x"] = Math.Round(px, 1), ["z"] = Math.Round(pz, 1) });
                if (list.Count < MostPositions) continue;

                await Send(stream, new JsonObject { ["t"] = "positions", ["list"] = list }, stop);
                list = [];
            }
            if (list.Count > 0)
            {
                await Send(stream, new JsonObject { ["t"] = "positions", ["list"] = list }, stop);
                lastSent = now;
            }

            foreach (var (id, _) in told.Where(t => clock.GetElapsedTime(t.Value.Seen, now) >= LeaveAfter).ToList())
            {
                told.Remove(id);
                await Send(stream, new JsonObject { ["t"] = "player_leave", ["id"] = ++asked, ["uid"] = id }, stop);
                lastSent = now;
            }

            if (clock.GetElapsedTime(lastSent, now) < PingEvery) continue;

            await Send(stream, new JsonObject { ["t"] = "ping" }, stop);
            lastSent = now;
        }
        while (await timer.WaitForNextTickAsync(stop));
    }

    /// <summary>
    /// What the strategic server knows of a player: their name, the last position sent and when they were last here.
    /// </summary>
    sealed class Told(string name, double? x, double? z, long seen)
    {
        public string Name { get; } = name;

        public double? X { get; set; } = x;

        public double? Z { get; set; } = z;

        public long Seen { get; set; } = seen;
    }

    // ───────────── Lines ─────────────

    static async Task Send(NetworkStream stream, JsonObject message, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(Answer);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(message.ToJsonString() + "\n"), limit.Token);
    }

    static async Task<JsonObject?> Read(StreamReader reader, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(Answer);
        return Parse(await reader.ReadLineAsync(limit.Token) ?? throw new IOException("it closed the connection"));
    }

    static JsonObject? Parse(string line)
    {
        try
        {
            return JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static string? Text(JsonObject? message, string key) => message?[key] is JsonValue v && v.TryGetValue(out string? text) ? text : null;

    static BridgeRefusedException Refused(JsonObject? message) => new(Text(message, "code") ?? "error", Text(message, "message") ?? "no reason given");
}

/// <summary>
/// The strategic server would not have this game server: a wrong key, too many tries, another server under the same name.
/// </summary>
public sealed class BridgeRefusedException(string code, string message) : IOException($"{code}: {message}")
{
    public string Code { get; } = code;
}
