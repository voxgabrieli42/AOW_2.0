using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The orders a player gives, against the Node server (golden/orders.json, written by tools/trace/orders.trace.mjs): a battery of
/// orders of every command table given in a grown world, each answered as Node answered it, and every day after them the same.
/// </summary>
public class OrdersTests
{
    static readonly JsonElement Trace = Golden.Load("orders");

    [Fact]
    public void Every_order_is_answered_and_carried_out_as_in_node()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: Trace.GetProperty("seed").GetDouble(), Bots: Trace.GetProperty("bots").GetInt32()));
        Sim.Run(w, Trace.GetProperty("warmup").GetInt32());
        int n = 0, day = 0;
        foreach (var e in Trace.GetProperty("entries").EnumerateArray())
        {
            if (e.TryGetProperty("order", out var o))
            {
                n++;
                var order = Order.FromJson((JsonObject)JsonNode.Parse(o.GetRawText())!);
                var got = Hierarchy.IssueOrder(w, e.GetProperty("faction").GetInt32(), order);
                var want = JsonNode.Parse(e.GetProperty("result").GetRawText());
                Assert.True(JsonNode.DeepEquals(want, JsonNode.Parse(got.ToJson())), $"order {n} ({order.Type}): Node answered {want?.ToJsonString()}, C# {got.ToJson()}");
                continue;
            }
            foreach (var h in e.GetProperty("hashes").EnumerateArray())
            {
                day++;
                int before = w.Seq;
                Sim.Step(w);
                Assert.True(h.GetString() == WorldJson.Hash(WorldJson.DayText(w, before)), $"day {day} after the orders differs from Node's (after order {n})");
            }
        }
        Assert.True(n > 90, $"only {n} orders in the trace");
    }
}
