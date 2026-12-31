using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ArtOfWar.Core.Hosting;

/// <summary>
/// What the map API answers: an HTTP status and a JSON text, and for the map a tag, so a client that has this version already gets an empty answer.
/// </summary>
public sealed record MapAnswer(int Status, string Body, string? Tag = null);

/// <summary>
/// The world a game server runs, as the desktop client asks for it (the part of strategic-server/src/mapapi.js it uses): <c>/v1/map</c>, <c>/v1/season</c>,
/// <c>/v1/me</c>, <c>/v1/play</c>, <c>/v1/realm</c>, <c>/v1/order</c> and <c>/v1/table</c>. Each request has the world to itself
/// (<see cref="StrategicHost.Gate"/>), so it may come from any thread, also while the game stands still.
/// </summary>
/// <param name="host">The host of the world in charge now, or null before the game has one.</param>
/// <param name="settle">Brings who is at the game up to date; called with the world held, before each request that asks for it.</param>
/// <param name="now">The time, in milliseconds since 1970.</param>
/// <param name="logError">Told of what should not happen.</param>
public sealed partial class MapApi(Func<StrategicHost?> host, Action settle, Func<double> now, Action<string> logError)
{
    /// <summary>
    /// The longest request: an order or an edit of a war table with everything in it is shorter.
    /// </summary>
    public const int MostBody = 4096;

    /// <summary>
    /// Real seconds in an hour of the game, at its normal speed.
    /// </summary>
    const double SecondsPerGameHour = 109;

    /// <summary>
    /// Half the game world's width in its units.
    /// </summary>
    const double Extent = 147456;

    (World World, int Tick, int Seq, double At, string Body, string Tag)? _map;

    [GeneratedRegex(@"\ABearer ([0-9a-f]{64})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Bearer();

    /// <summary>
    /// Where the strategic map lies in the game's units.
    /// </summary>
    public static GameBounds Bounds(HostSettings settings)
    {
        double at = Extent * (1 - 2 * settings.MapInset);
        return new GameBounds(-at, at, -at, at);
    }

    static MapAnswer Fail(int status, string message, string? code = null) =>
        new(status, (code is null ? new JsonObject { ["error"] = message } : new JsonObject { ["error"] = message, ["code"] = code }).ToJsonString());

    static MapAnswer Ok(JObj o) => new(200, WorldJson.Json(o));

    /// <param name="method">GET or POST.</param>
    /// <param name="path">The path alone.</param>
    /// <param name="query">A value of the query string, or null.</param>
    /// <param name="authorization">The header, or null.</param>
    /// <param name="body">What a POST carries, at most <see cref="MostBody"/> bytes.</param>
    public MapAnswer Answer(string method, string path, Func<string, string?> query, string? authorization, byte[]? body)
    {
        bool post = method == "POST" && path is "/v1/play" or "/v1/order" or "/v1/table";
        if (method != "GET" && !post) return Fail(405, "read-only");
        if (body is { Length: > MostBody }) return Fail(400, "too long");

        JsonNode? sent = null;
        if (post)
        {
            try
            {
                sent = JsonNode.Parse(body ?? [], documentOptions: new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
            }
            catch (JsonException)
            {
                return Fail(400, "bad JSON");
            }
        }
        if (host() is not { } h) return Fail(503, "the game server is starting", "restarting");

        string? token = authorization is not null && Bearer().Match(authorization) is { Success: true } m ? m.Groups[1].Value : null;
        lock (h.Gate)
        {
            if (h.World is not { } w) return Fail(503, h.Trouble is null ? "the nations are not here yet" : "the nations of this server could not be read: its keeper has to look", "restarting");

            var players = new Players(now, Bounds(h.Settings));
            try
            {
                settle();
                switch (method, path)
                {
                    case ("GET", "/v1/map"):
                        return Map(h, w);
                    case ("GET", "/v1/season"):
                        return Ok(players.Season(w));
                    case ("GET", "/v1/me"):
                        return Ok(players.Me(w, query("name"), token));
                    case ("GET", "/v1/realm"):
                        return Ok(players.RealmOf(w, query("name"), token));
                    case ("GET", "/v1/table"):
                        return Ok(players.Table(w, query("name"), token, query("army")));
                    case ("POST", "/v1/table"):
                        return Ok(players.EditTable(w, token, sent));
                    case ("POST", "/v1/play"):
                        var made = players.Play(w, token, sent);
                        Changed(h);
                        return Ok(made);
                    case ("POST", "/v1/order"):
                        string answer = players.Order(w, token, sent);
                        Changed(h);
                        return new(200, answer);
                    default:
                        return Fail(404, "not found");
                }
            }
            catch (RequestException e)
            {
                return Fail(e.Status ?? e.Code switch { "bad_key" => 401, "name_owned" => 403, "bad_name" or "bad_request" or "bad_choice" => 400, "no_character" or "no_such_faction" => 404, _ => 409 }, e.Message, e.Code);
            }
            catch (Exception e) // one player's request must not stop the world everybody is in
            {
                logError($"the map API failed ({method} {path}): {e}");
                return Fail(500, "internal error");
            }
        }
    }

    void Changed(StrategicHost h)
    {
        h.Changed();
        _map = null;
    }

    /// <summary>
    /// The map, made once per change: every client asks for it over and over.
    /// </summary>
    MapAnswer Map(StrategicHost h, World w)
    {
        if (_map is not { } made || made.World != w || made.Tick != w.Tick || made.Seq != w.Seq || now() - made.At > 5000)
        {
            string body = WorldJson.Json(PublicMap.Document(w, Bounds(h.Settings), h.Settings.DaysPerGameHour / SecondsPerGameHour));
            _map = made = (w, w.Tick, w.Seq, now(), body, $"\"{Convert.ToBase64String(SHA1.HashData(Encoding.UTF8.GetBytes(body))).TrimEnd('=').Replace('+', '-').Replace('/', '_')}\"");
        }
        return new(200, made.Body, made.Tag);
    }
}
