using System.Net;
using System.Text;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Bridge;

/// <summary>
/// <see cref="MapApi"/> over HTTP, on this machine only: a server's door (server/gate.mjs) leads the players to it, and says in
/// <c>X-Forwarded-For</c> whose request each one is.
/// </summary>
public sealed class MapServer : IDisposable
{
    /// <summary>
    /// The variable with the port, as in <c>4053</c>. Set by a server whose nations live in this game (server/beta.json, <c>"world": "mod"</c>).
    /// </summary>
    public const string Variable = "AOW_MAP_LISTEN";

    const int PerMinute = 600, MostVisitors = 10_000;

    readonly int _port;
    readonly CancellationTokenSource _stop = new();
    HttpListener _listener = null!;
    readonly MapApi _api;
    readonly Action<string> _logError;
    readonly Dictionary<string, (long Start, int Count)> _hits = [];

    public MapServer(int port, MapApi api, Action<string> logError)
    {
        (_api, _logError, _port) = (api, logError, port);
    }

    HttpListener Listener()
    {
        var listener = new HttpListener { IgnoreWriteExceptions = true };
        listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
        listener.TimeoutManager.IdleConnection = TimeSpan.FromMinutes(2);
        return listener;
    }

    /// <summary>
    /// The port the environment names, or null. Something else throws <see cref="InvalidDataException"/>.
    /// </summary>
    public static int? PortFrom(Func<string, string?> get)
    {
        string? at = get(Variable);
        if (string.IsNullOrWhiteSpace(at)) return null;
        return int.TryParse(at.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int port) && port is > 0 and < 65536 ? port
            : throw new InvalidDataException($"{Variable} must be a port, like 4053");
    }

    /// <summary>
    /// Begins to answer, at once if it can, else in a moment, until it can: the game goes on meanwhile.
    /// </summary>
    /// <remarks>
    /// .NET's <see cref="HttpListener"/> throws an <see cref="ArgumentNullException"/> from <c>Start</c> when a request is already waiting at the
    /// port, which is so whenever the server starts again while players ask for the map (seen on the beta, 2026-12-17). A port that another
    /// program holds is tried again too.
    /// </remarks>
    public void Start()
    {
        if (TryStart(out string? why)) return;

        _logError($"the map API could not start on port {_port} ({why}); it is tried again every few seconds");
        _ = Task.Run(async () =>
        {
            for (int tries = 1; !_stop.IsCancellationRequested; tries++)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(10, tries)), _stop.Token).ConfigureAwait(false);
                if (TryStart(out _)) return;
            }
        });
    }

    bool TryStart(out string? why)
    {
        var listener = Listener();
        try
        {
            listener.Start();
        }
        catch (Exception e) when (e is HttpListenerException or ArgumentNullException or ObjectDisposedException or InvalidOperationException)
        {
            listener.Close();
            why = e.Message;
            return false;
        }
        if (_stop.IsCancellationRequested)
        {
            listener.Close();
            why = "closed";
            return false;
        }
        _listener = listener;
        _ = Task.Run(Run);
        why = null;
        return true;
    }

    async Task Run()
    {
        var listener = _listener;
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                if (!listener.IsListening) return;
                continue;
            }
            _ = Task.Run(() => Serve(context));
        }
    }

    async Task Serve(HttpListenerContext context)
    {
        var (request, response) = (context.Request, context.Response);
        try
        {
            response.Headers["cache-control"] = "no-store";
            response.ContentType = "application/json; charset=utf-8";
            if (TooMany(request))
            {
                response.Headers["retry-after"] = "60";
                await Say(response, 429, "{\"error\":\"too many requests\"}");
                return;
            }
            byte[]? body = null;
            if (request.HasEntityBody)
            {
                // One byte more than may come is enough to know that it is too long.
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var buffer = new byte[MapApi.MostBody + 1];
                body = buffer[..await request.InputStream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, deadline.Token)];
            }
            var answer = _api.Answer(request.HttpMethod, request.Url?.AbsolutePath ?? "", name => Query(request, name), request.Headers["authorization"], body);
            if (answer.Tag is not null)
            {
                response.Headers["etag"] = answer.Tag;
                if (request.Headers["if-none-match"] == answer.Tag)
                {
                    response.StatusCode = 304;
                    response.Close();
                    return;
                }
            }
            await Say(response, answer.Status, answer.Body);
        }
        catch (Exception e) when (e is IOException or HttpListenerException or OperationCanceledException or ObjectDisposedException)
        {
            response.Abort(); // the player went away halfway
        }
        catch (Exception e)
        {
            _logError($"a request to the map API failed: {e}");
            response.Abort();
        }
    }

    /// <summary>
    /// A value of the query string as UTF-8, whatever the request says of its text.
    /// </summary>
    static string? Query(HttpListenerRequest request, string name)
    {
        foreach (string part in (request.Url?.Query ?? "").TrimStart('?').Split('&'))
        {
            int at = part.IndexOf('=');
            if (at > 0 && WebUtility.UrlDecode(part[..at]) == name) return WebUtility.UrlDecode(part[(at + 1)..]);
        }
        return null;
    }

    static async Task Say(HttpListenerResponse response, int status, string body)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(body);
        response.StatusCode = status;
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
        response.Close();
    }

    bool TooMany(HttpListenerRequest request)
    {
        string who = request.Headers["x-forwarded-for"]?.Split(',')[^1].Trim() is { Length: > 0 and <= 64 } named ? named : "here";
        long now = Environment.TickCount64;
        lock (_hits)
        {
            if (_hits.Count >= MostVisitors)
            {
                foreach (string old in _hits.Where(h => now - h.Value.Start >= 60_000).Select(h => h.Key).ToList()) _hits.Remove(old);
                if (_hits.Count >= MostVisitors) _hits.Clear();
            }
            var hits = _hits.TryGetValue(who, out var known) && now - known.Start < 60_000 ? (known.Start, known.Count + 1) : (now, 1);
            _hits[who] = hits;
            return hits.Item2 > PerMinute;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener?.Close();
    }
}
