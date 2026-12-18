using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The places a nation holds and spies who are people against the Node server (golden/cities.json, written by tools/trace/cities.trace.mjs):
/// small worlds from Node's own saves, with magistrates sent and dismissed, garrison duty, an army sent across a neighbour's land, places that
/// rise, and spies sent, unmasked, called home, opening a gate and coming to rule. Every order's answer, every day, every view and a save in
/// the middle must be the same.
/// </summary>
public class CitiesTests
{
    static readonly JsonElement Trace = Golden.Load("cities");

    static World Unpack(JsonElement base64)
    {
        using var gz = new GZipStream(new MemoryStream(base64.GetBytesFromBase64()), CompressionMode.Decompress);
        using var reader = new StreamReader(gz);
        return Persist.Deserialize(reader.ReadToEnd());
    }

    [Fact]
    public void Every_place_and_every_spy_goes_as_in_node()
    {
        int scenario = 0, orders = 0, days = 0;
        foreach (var sc in Trace.GetProperty("scenarios").EnumerateArray())
        {
            scenario++;
            var w = Unpack(sc.GetProperty("save"));
            int last = w.Seq, entry = 0;
            foreach (var e in sc.GetProperty("entries").EnumerateArray())
            {
                entry++;
                string at = $"scenario {scenario}, entry {entry} (day {w.Tick})";
                if (e.TryGetProperty("order", out var o))
                {
                    orders++;
                    var got = Hierarchy.IssueOrder(w, e.GetProperty("faction").GetInt32(), Order.FromJson((JsonObject)JsonNode.Parse(o.GetRawText())!));
                    var want = JsonNode.Parse(e.GetProperty("result").GetRawText());
                    Assert.True(JsonNode.DeepEquals(want, JsonNode.Parse(got.ToJson())), $"{at}: to {o} Node answered {want?.ToJsonString()}, C# {got.ToJson()}");
                }
                else if (e.TryGetProperty("day", out var hash))
                {
                    days++;
                    Sim.Step(w);
                    Assert.True(hash.GetString() == WorldJson.Hash(WorldJson.DayText(w, last)), $"{at}: the day differs from Node's");
                    last = w.Seq;
                }
                else if (e.TryGetProperty("look", out var eye))
                {
                    var f = w.Factions.Get(eye.GetInt32())!;
                    var m = Hierarchy.MemberOf(f, e.GetProperty("member").GetInt32())!;
                    string view = WorldJson.Hash(WorldJson.CanonicalOfJson(WorldJson.Json(Realm.Of(w, f, m))));
                    Assert.True(e.GetProperty("hash").GetString() == view, $"{at}: what {m.Name} of {f.Name} sees differs from Node's");
                }
                else // Node's save in the middle, which must be what C# would have written
                {
                    var loaded = Unpack(e.GetProperty("load"));
                    Assert.Equal(WorldJson.Canonical(WorldJson.Save(loaded)), WorldJson.Canonical(WorldJson.Save(w)));
                    w = Persist.Deserialize(Persist.Serialize(loaded));
                    last = w.Seq;
                }
            }
        }
        Assert.True(scenario >= 10 && orders > 150 && days > 600, $"{scenario} scenarios, {orders} orders, {days} days");
    }

    /// <summary>
    /// The trace must go through every turn of it, not only the common ones: a trace in which nobody was ever unmasked, say, would check little.
    /// </summary>
    [Fact]
    public void The_trace_sees_every_turn_of_it()
    {
        var seen = Trace.GetProperty("seen");
        string[] want =
        [
            "order appoint_magistrate", "order dismiss_magistrate", "refused appoint_magistrate", "refused dismiss_magistrate", "order station_troops",
            "order muster_troops", "refused station_troops", "refused crossing", "order march_army force", "refused march_army", "order send_spy",
            "refused send_spy", "order recall_spy", "refused recall_spy", "magistrate", "trespass", "revolt back", "revolt free", "report", "spy held",
            "spy put to death", "spy driven out", "treachery", "a spy rules",
        ];
        string[] missing = [.. want.Where(k => !seen.TryGetProperty(k, out _))];
        Assert.True(missing.Length == 0, $"the trace never saw: {string.Join(", ", missing)}");
    }
}
