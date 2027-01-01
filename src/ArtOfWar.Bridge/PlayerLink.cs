using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using ArtOfWar.Core.Hosting.Desk;

namespace ArtOfWar.Bridge;

/// <summary>
/// What the desktop client leaves for the game it starts (client/desktop/lib/ingame.js): where the map API is, the player's name there, the file their key
/// is in, and a picture of the game's map.
/// </summary>
/// <param name="KeyFile">The path, never the key: this record is safe to log.</param>
public sealed record Handoff(Uri Map, string Name, string KeyFile, string? Picture)
{
    /// <summary>
    /// The variable that names the file with all this. Not set: the client did not start the game.
    /// </summary>
    public const string Variable = "AOW_CLIENT";

    /// <summary>
    /// The hand-off in <paramref name="file"/>. One that cannot be used throws <see cref="InvalidDataException"/>.
    /// </summary>
    public static Handoff Read(string file)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var o = document.RootElement;
            string? Text(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
            if (!Uri.TryCreate(Text("map"), UriKind.Absolute, out var map) || map.Scheme is not ("http" or "https")) throw new InvalidDataException("the client's hand-off names no server");

            return new Handoff(map, Text("name") ?? throw new InvalidDataException("the client's hand-off names no player"), Text("keyFile") ?? throw new InvalidDataException("the client's hand-off names no key"),
                Text("picture") is { } p && Path.IsPathFullyQualified(p) && File.Exists(p) ? p : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            throw new InvalidDataException($"the client's hand-off cannot be read: {e.GetType().Name}", e);
        }
    }

    /// <summary>
    /// The player's key; null when the file holds none.
    /// </summary>
    internal string? Key()
    {
        try
        {
            string key = File.ReadAllText(KeyFile).Trim();
            return Regex.IsMatch(key, @"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant) ? key : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
}

/// <summary>
/// The player's own line to the map API while they play: who they are, their nation as their rank may see it, and a war table, asked for every few seconds
/// while the window is open; and their orders, sent one after another. Everything is done on a task of its own and told in <see cref="News"/>, which any
/// thread may read. The server's address may change while the game runs, so the hand-off is read again before each round.
/// </summary>
public sealed class PlayerLink : IDisposable
{
    /// <summary>
    /// More than any answer weighs.
    /// </summary>
    const int Most = 16 << 20;

    readonly string _file;
    readonly Action<string> _logError;
    readonly TimeSpan _every;
    readonly HttpClient _http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = Most };
    readonly Channel<Wish?> _asked = Channel.CreateBounded<Wish?>(new BoundedChannelOptions(32) { FullMode = BoundedChannelFullMode.Wait });
    readonly CancellationTokenSource _stop = new();
    volatile DeskNews _news = new();
    volatile Handoff? _from;
    volatile bool _open;
    volatile int _table = -1;
    string? _logged;
    Uri? _groundOf;
    int _started;

    public PlayerLink(string file, Action<string> logError, TimeSpan? every = null) => (_file, _logError, _every) = (file, logError, every ?? TimeSpan.FromSeconds(4));

    /// <summary>
    /// The link the environment asks for, or null in a game the client did not start.
    /// </summary>
    public static PlayerLink? FromEnvironment(Func<string, string?> get, Action<string> logError) => get(Handoff.Variable) is { Length: > 0 } file ? new PlayerLink(file, logError) : null;

    public DeskNews News => _news;

    /// <summary>
    /// A picture of the game's map the client has made; null: none.
    /// </summary>
    public string? Picture => _from?.Picture;

    /// <summary>
    /// Whether the window is open, and the army whose war table is. A window just opened, or another table, is asked for at once.
    /// </summary>
    public void Watch(bool open, int? table)
    {
        int army = table ?? -1;
        if (_open == open && _table == army) return;

        (_open, _table) = (open, army);
        if (!open) return;
        if (Interlocked.Exchange(ref _started, 1) == 0) _ = Task.Run(() => Run(_stop.Token));
        _asked.Writer.TryWrite(null);
    }

    public void Send(Wish wish) => _asked.Writer.TryWrite(wish);

    async Task Run(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            Wish? wish = null;
            try
            {
                using (var pause = CancellationTokenSource.CreateLinkedTokenSource(stop))
                {
                    if (_open) pause.CancelAfter(_every);
                    try { wish = await _asked.Reader.ReadAsync(pause.Token); }
                    catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
                }
                if (!_open && wish is null) continue;
                _from = Handoff.Read(_file);
                if (wish is { } asked)
                {
                    await Do(asked, stop);
                    wish = null;
                }
                await Look(stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception e) // the window must go on, whatever a server or a file does
            {
                string why = e is InvalidDataException or ApiException ? e.Message : $"the link to the server failed: {e.GetType().Name}";
                Trouble(why);
                if (wish is not null) Reply(false, why); // every wish is answered
            }
        }
    }

    /// <summary>
    /// Logged when it is another trouble than the last, not every few seconds.
    /// </summary>
    void Trouble(string why)
    {
        if (_logged != why) _logError($"the war window: {_logged = why}");
        _news = _news with { Problem = why };
    }

    void Reply(bool ok, string said) => _news = _news with { Serial = _news.Serial + 1, Ok = ok, Answer = said };

    sealed class ApiException(string message, bool reached) : Exception(message)
    {
        /// <summary>Whether the server itself answered.</summary>
        public bool Reached { get; } = reached;
    }

    async Task<JsonElement> Call(HttpMethod method, string path, JsonObject? body, CancellationToken stop)
    {
        var from = _from!;
        using var ask = new HttpRequestMessage(method, new Uri(from.Map, path));
        ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", from.Key() ?? throw new ApiException("your key is missing: start the game from the Art of War client again", false));
        ask.Headers.UserAgent.ParseAdd("art-of-war-game");
        if (body is not null) ask.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        try
        {
            using var answer = await _http.SendAsync(ask, stop);
            string text = await answer.Content.ReadAsStringAsync(stop);
            JsonElement told = default;
            try
            {
                using var document = JsonDocument.Parse(text);
                told = document.RootElement.Clone();
            }
            catch (JsonException) { } // a tunnel's own page
            if (answer.IsSuccessStatusCode && told.ValueKind == JsonValueKind.Object) return told;
            string? why = told.ValueKind == JsonValueKind.Object && told.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
            throw new ApiException(why ?? $"the server does not answer ({(int)answer.StatusCode})", why is not null);
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !stop.IsCancellationRequested) { throw new ApiException("the server does not answer", false); }
    }

    static string Who(string name, int? army = null) => $"name={Uri.EscapeDataString(name)}{(army is int a ? $"&army={a}" : "")}";

    /// <summary>
    /// Asks for all the window shows. What the server refuses to tell goes with the reason; while it does not answer, the last news stands.
    /// </summary>
    async Task Look(CancellationToken stop)
    {
        var from = _from!;
        if (_groundOf != from.Map && MapGround.Read((await Call(HttpMethod.Get, "/v1/map", null, stop)).GetRawText()) is { } ground) (_groundOf, _news) = (from.Map, _news with { Ground = ground });
        var me = await Call(HttpMethod.Get, $"/v1/me?{Who(from.Name)}", null, stop);
        _news = _news with { Me = me };
        try { _news = _news with { Realm = await Call(HttpMethod.Get, $"/v1/realm?{Who(from.Name)}", null, stop), Problem = "" }; }
        catch (ApiException e) when (e.Reached) { _news = _news with { Realm = null, Problem = e.Message }; }
        if (_table is >= 0 and var army)
        {
            try { _news = _news with { Table = await Call(HttpMethod.Get, $"/v1/table?{Who(from.Name, army)}", null, stop), TableProblem = "" }; }
            catch (ApiException e) when (e.Reached) { _news = _news with { Table = null, TableProblem = e.Message }; }
        }
        _logged = null;
    }

    async Task Do(Wish wish, CancellationToken stop)
    {
        string name = _from!.Name;
        bool ok = true;
        string said = "";
        int refused = 0;
        try
        {
            switch (wish)
            {
                case OrdersWish orders:
                    foreach (var order in orders.Orders)
                    {
                        var answer = await Call(HttpMethod.Post, "/v1/order", new JsonObject { ["name"] = name, ["order"] = order.DeepClone() }, stop);
                        var result = answer.TryGetProperty("order", out var r) ? r : default;
                        bool taken = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
                        if (taken) continue;

                        if (refused++ == 0) said = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("reason", out var why) && why.ValueKind == JsonValueKind.String ? why.GetString() ?? "" : "";
                        ok = false;
                        if (orders.Chained) break;
                    }
                    if (refused > 0 && !orders.Chained && orders.Orders.Count > 1) said = $"{refused} of {orders.Orders.Count} orders refused: {said}";
                    break;
                case TableWish table:
                    await Call(HttpMethod.Post, "/v1/table", new JsonObject { ["name"] = name, ["army"] = table.Army, ["edit"] = table.Edit.DeepClone() }, stop);
                    said = "The war table is marked.";
                    break;
                case PlayWish play:
                    await Call(HttpMethod.Post, "/v1/play", new JsonObject
                    {
                        ["name"] = name, ["character"] = play.Character, ["newName"] = play.NewName,
                        ["faction"] = play.Join is int nation ? new JsonObject { ["choice"] = "join", ["id"] = nation } : new JsonObject { ["choice"] = "keep" },
                    }, stop);
                    said = play.Join is null ? "You play as this person now." : "You serve this nation now.";
                    break;
            }
        }
        catch (ApiException e) { (ok, said) = (false, e.Message); }
        Reply(ok, said);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _http.Dispose();
        _stop.Dispose();
    }
}
