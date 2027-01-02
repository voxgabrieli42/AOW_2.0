using System.Net;
using System.Net.Http.Headers;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Bridge;

/// <summary>
/// The nations of the strategic server, for a game server to show to everybody who plays on it: its public map (docs/platform/MEITOU.md "On a
/// server"), asked for every few seconds on a thread of its own. While the server does not answer, the last map stands.
/// </summary>
public sealed class MapFeed
{
    /// <summary>
    /// The variable that names the map API, as in <c>http://127.0.0.1:4053</c>. Not set: this game has no strategic server, or only reports to one.
    /// </summary>
    public const string Variable = "AOW_MAP_URL";

    /// <summary>
    /// More than any map weighs.
    /// </summary>
    const int Most = 16 << 20;

    readonly Uri _map;
    readonly TimeSpan _every;
    readonly int _news;
    readonly Action<string> _log, _logError;
    int _started;
    volatile StrategicView? _view;

    public MapFeed(Uri server, int news, Action<string> log, Action<string> logError, TimeSpan? every = null) =>
        (_map, _news, _log, _logError, _every) = (new Uri(server, "/v1/map"), news, log, logError, every ?? TimeSpan.FromSeconds(5));

    /// <summary>
    /// The feed the environment asks for, or null. An address that is not one throws <see cref="InvalidDataException"/>.
    /// </summary>
    public static MapFeed? FromEnvironment(Func<string, string?> get, int news, Action<string> log, Action<string> logError)
    {
        string? at = get(Variable);
        if (string.IsNullOrWhiteSpace(at)) return null;
        if (!Uri.TryCreate(at.Trim(), UriKind.Absolute, out var server) || server.Scheme is not ("http" or "https")) throw new InvalidDataException($"{Variable} must be the map API's address, like http://127.0.0.1:4053");

        return new MapFeed(server, news, log, logError);
    }

    /// <summary>
    /// The nations as last told, from any thread; null until the server has answered once.
    /// </summary>
    public StrategicView? View => _view;

    /// <summary>
    /// Begins asking. Once is enough, and later calls do nothing.
    /// </summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 0) _ = Task.Run(() => Run(CancellationToken.None));
    }

    /// <summary>
    /// Asks until it is cancelled.
    /// </summary>
    public async Task Run(CancellationToken cancel)
    {
        using var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = Most };
        EntityTagHeaderValue? tag = null;
        string? trouble = null;
        while (!cancel.IsCancellationRequested)
        {
            try
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, _map);
                if (tag is not null) ask.Headers.IfNoneMatch.Add(tag);
                using var answer = await http.SendAsync(ask, cancel);
                if (answer.StatusCode != HttpStatusCode.NotModified)
                {
                    answer.EnsureSuccessStatusCode();
                    var view = MapDocument.Read(await answer.Content.ReadAsByteArrayAsync(cancel), _news);
                    var before = _view;
                    bool another = before is null || view.Day < before.Day || view.LastSeq < before.LastSeq; // a new world starts again from its first day
                    _view = view with { Epoch = (before?.Epoch ?? 0) + (another ? 1 : 0) };
                    tag = answer.Headers.ETag;
                    if (before is null || trouble is not null) _log($"the nations of the strategic server are on the map: day {view.Day}, {view.Nations.Count} nations");
                }
                trouble = null;
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return; }
            catch (Exception e) when (e is HttpRequestException or InvalidDataException or OperationCanceledException && !cancel.IsCancellationRequested)
            {
                if (trouble != e.Message) _logError($"the strategic server's map cannot be read, and is asked for again: {trouble = e.Message}"); // once, not every few seconds
            }
            try { await Task.Delay(_every, cancel); } catch (OperationCanceledException) { return; }
        }
    }
}
