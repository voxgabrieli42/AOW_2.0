using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// What the desktop client asks, against the Node server (golden/players.json, written by tools/trace/players.trace.mjs): the public map, the players'
/// characters and nations, and the war tables. After every request what the world keeps of them is compared too.
/// </summary>
public class PlayersTests
{
    static readonly JsonElement Trace = Golden.Load("players");

    static string Hash(string json) => WorldJson.Hash(WorldJson.CanonicalOfJson(json));

    static string Kept(World w)
    {
        var accounts = new JsonArray([.. w.Accounts.Select(a => (JsonNode)new JsonArray(a.Key, a.Value.Data.DeepClone()))]);
        return Hash(new JsonObject { ["accounts"] = new JsonObject { ["__map"] = accounts }, ["tables"] = w.Extra?["warTables"]?.DeepClone(), ["next"] = w.Extra?["nextCharacterId"]?.DeepClone() }.ToJsonString());
    }

    [Fact]
    public void The_client_is_answered_as_node_answers_it()
    {
        double clock = 0;
        var bounds = Trace.GetProperty("map");
        var map = new GameBounds(bounds.GetProperty("minX").GetDouble(), bounds.GetProperty("maxX").GetDouble(), bounds.GetProperty("minZ").GetDouble(), bounds.GetProperty("maxZ").GetDouble());
        var players = new Players(() => clock, map);
        var w = Sim.CreateWorld(new WorldOptions(Seed: Trace.GetProperty("seed").GetDouble(), Bots: Trace.GetProperty("bots").GetInt32()));
        const double start = 1797388617439;
        (w.Extra ??= [])["era"] = new JsonObject { ["n"] = 1, ["id"] = "6f9335", ["start"] = start, ["end"] = start + 63 * 86400000.0, ["told"] = new JsonArray() };
        string Map() => Hash(WorldJson.Json(PublicMap.Document(w, map, 0.5)));

        var maps = Trace.GetProperty("maps").EnumerateArray().ToList();
        foreach (var m in maps.SkipLast(1))
        {
            Sim.Run(w, m.GetProperty("day").GetInt32() - w.Tick);
            Assert.True(m.GetProperty("hash").GetString() == Map(), $"the map of day {w.Tick} differs from Node's");
        }

        int n = 0;
        foreach (var e in Trace.GetProperty("entries").EnumerateArray())
        {
            n++;
            if (e.TryGetProperty("here", out var uid))
            {
                var a = Citizens.Join(w, uid.GetString()!, e.GetProperty("name").GetString());
                if (e.GetProperty("x").ValueKind == JsonValueKind.Number) a.Data["pos"] = new JsonObject { ["x"] = e.GetProperty("x").GetDouble(), ["z"] = e.GetProperty("z").GetDouble() };
                continue;
            }
            if (e.TryGetProperty("away", out uid))
            {
                w.Accounts.Get(uid.GetString()!)!.Data["online"] = false;
                continue;
            }
            if (e.TryGetProperty("hashes", out var hashes))
            {
                foreach (var h in hashes.EnumerateArray())
                {
                    int before = w.Seq;
                    Sim.Step(w);
                    Assert.True(h.GetString() == WorldJson.Hash(WorldJson.DayText(w, before)), $"day {w.Tick} (entry {n}) differs from Node's");
                }
            }
            else
            {
                clock = e.GetProperty("clock").GetDouble();
                var args = e.GetProperty("args");
                string? Text(int i) => args[i].ValueKind == JsonValueKind.String ? args[i].GetString() : null;
                JsonNode? Body(int i) => JsonNode.Parse(args[i].GetRawText());
                string answer;
                try
                {
                    answer = Hash(e.GetProperty("call").GetString() switch
                    {
                        "season" => WorldJson.Json(players.Season(w)),
                        "me" => WorldJson.Json(players.Me(w, Text(0), Text(1))),
                        "realm" => WorldJson.Json(players.RealmOf(w, Text(0), Text(1))),
                        "table" => WorldJson.Json(players.Table(w, Text(0), Text(1), Text(2))),
                        "play" => WorldJson.Json(players.Play(w, Text(0), Body(1))),
                        "order" => players.Order(w, Text(0), Body(1)),
                        "editTable" => WorldJson.Json(players.EditTable(w, Text(0), Body(1))),
                        var call => throw new InvalidOperationException(call),
                    });
                }
                catch (RequestException r)
                {
                    answer = $"{r.Code} {r.Status} {r.Message}";
                }
                string want = e.TryGetProperty("error", out var error) ? $"{error.GetProperty("code").GetString()} {error.GetProperty("status")} {error.GetProperty("message").GetString()}" : e.GetProperty("hash").GetString()!;
                Assert.True(want == answer, $"entry {n}: {e.GetRawText()}\nC# answered {answer}");
            }
            Assert.True(e.GetProperty("kept").GetString() == Kept(w), $"entry {n}: {e.GetRawText()}\nwhat is kept of the players differs from Node's");
        }
        Assert.True(n > 1500, $"only {n} entries in the trace");
        Assert.Equal(maps[^1].GetProperty("hash").GetString(), Map());
    }
}
