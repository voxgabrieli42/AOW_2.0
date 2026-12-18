using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// What a player sees of their nation and does in it, against the Node server (golden/realm.json, written by tools/trace/realm.trace.mjs): the
/// government as rulers, officers, recruits and prisoners see it, nations founded and entered, and orders made up at random, most of them
/// nonsense a client could send.
/// </summary>
public class RealmTests
{
    static readonly JsonElement Trace = Golden.Load("realm");

    static string Look(World w, JsonElement look)
    {
        var f = w.Factions.Get(look.GetProperty("faction").GetInt32())!;
        var m = Hierarchy.MemberOf(f, look.GetProperty("member").GetInt32())!;
        return WorldJson.Hash(WorldJson.CanonicalOfJson(WorldJson.Json(Realm.Of(w, f, m))));
    }

    [Fact]
    public void A_player_sees_and_does_what_node_says()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: Trace.GetProperty("seed").GetDouble(), Bots: Trace.GetProperty("bots").GetInt32()));
        foreach (var e in Trace.GetProperty("looks").EnumerateArray())
        {
            int last = w.Seq;
            for (int d = e.GetProperty("days").GetInt32(); d > 0; d--)
            {
                last = w.Seq;
                Sim.Step(w);
            }
            Assert.True(e.GetProperty("day").GetString() == WorldJson.Hash(WorldJson.DayText(w, last)), $"day {w.Tick} differs from Node's: looking at a realm changed the world another way");
            foreach (var look in e.GetProperty("realms").EnumerateArray())
            {
                Assert.True(look.GetProperty("hash").GetString() == Look(w, look), $"day {w.Tick}: the realm {look} differs from Node's");
            }
        }

        int n = 0;
        foreach (var e in Trace.GetProperty("entries").EnumerateArray())
        {
            n++;
            Account Of(string key) => w.Accounts.Get(e.GetProperty(key).GetString()!)!;
            Faction Nation() => w.Factions.Get(e.GetProperty("faction").GetInt32())!;
            string Name() => e.GetProperty("name").GetString()!;
            if (e.TryGetProperty("join", out var uid)) Citizens.Join(w, uid.GetString()!, Name());
            else if (e.TryGetProperty("gold", out var gold)) Nation().Treasury += gold.GetDouble();
            else if (e.TryGetProperty("rank", out var rank)) Hierarchy.MemberOf(Nation(), e.GetProperty("member").GetInt32())!.Rank = rank.GetString()!;
            else if (e.TryGetProperty("look", out var look)) Assert.True(look.GetProperty("hash").GetString() == Look(w, look), $"entry {n}: the realm {look} differs from Node's");
            else if (e.TryGetProperty("hashes", out var hashes))
            {
                foreach (var h in hashes.EnumerateArray())
                {
                    int before = w.Seq;
                    Sim.Step(w);
                    Assert.True(h.GetString() == WorldJson.Hash(WorldJson.DayText(w, before)), $"day {w.Tick} (entry {n}) differs from Node's");
                }
            }
            else if (e.TryGetProperty("nation", out var by)) // an order of a nation nobody plays
            {
                var got = Hierarchy.IssueOrder(w, by.GetInt32(), Order.FromJson((JsonObject)JsonNode.Parse(e.GetProperty("order").GetRawText())!));
                var want = JsonNode.Parse(e.GetProperty("result").GetRawText());
                Assert.True(JsonNode.DeepEquals(want, JsonNode.Parse(got.ToJson())), $"entry {n}: {e.GetRawText()}\nC# answered {got.ToJson()}");
            }
            else if (e.TryGetProperty("end", out var end))
            {
                foreach (var a in end.EnumerateArray())
                {
                    var got = w.Accounts.Get(a.GetProperty("uid").GetString()!)!;
                    Assert.Equal((Maybe(a, "faction"), Maybe(a, "member")), (got.Faction, got.Member));
                }
            }
            else
            {
                string got = Answer(() =>
                {
                    if (e.TryGetProperty("order", out var order)) return Citizens.Order(w, Of("player"), JsonNode.Parse(order.GetRawText())).ToJson();
                    Account a;
                    if (e.TryGetProperty("found", out _)) Citizens.Found(w, a = Of("found"), Name(), e.GetProperty("ruler").GetString()!, e.GetProperty("x").GetDouble(), e.GetProperty("y").GetDouble());
                    else Citizens.Enlist(w, a = Of("enlist"), e.GetProperty("faction").GetInt32(), Name());
                    return $"{{\"faction\":{a.Faction},\"member\":{a.Member}}}";
                });
                var want = JsonNode.Parse(e.GetProperty("result").GetRawText());
                Assert.True(JsonNode.DeepEquals(want, JsonNode.Parse(got)), $"entry {n}: {e.GetRawText()}\nC# answered {got}");
            }
        }
        Assert.True(n > 1500, $"only {n} entries in the trace");
    }

    static int? Maybe(JsonElement o, string key) => o.GetProperty(key) is { ValueKind: JsonValueKind.Number } v ? v.GetInt32() : null;

    static string Answer(Func<string> ask)
    {
        try
        {
            return ask();
        }
        catch (RequestException e)
        {
            return new JsonObject { ["error"] = e.Code, ["message"] = e.Message }.ToJsonString();
        }
    }
}
