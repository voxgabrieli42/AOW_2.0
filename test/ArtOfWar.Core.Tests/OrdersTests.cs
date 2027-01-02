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
                var nation = w.Factions.Get(e.GetProperty("faction").GetInt32());
                var by = nation is null ? null : order.Actor is null ? Hierarchy.RulerOf(nation) : Hierarchy.MemberOf(nation, order.Actor);
                string? turned = nation is null || by is null ? null : Hierarchy.RankRefusal(w, nation, by, order);
                var got = Hierarchy.IssueOrder(w, e.GetProperty("faction").GetInt32(), order);
                if (turned is not null) Assert.Equal(turned, got.Reason); // the door turns away only what the world refuses, in its words
                if (got.Ok) Assert.Null(turned);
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

    /// <summary>
    /// The trace must carry the orders out, not only be refused: the orders below change the world when accepted, and a trace in which Node
    /// refused them would check little of them.
    /// </summary>
    [Fact]
    public void The_trace_runs_the_orders_that_change_the_world()
    {
        string[] accepted = [.. Trace.GetProperty("accepted").EnumerateArray().Select(x => x.GetString()!)];
        string[] mustRun =
        [
            "assign_job", "jail", "promote", "set_law", "build", "reinforce", "expel", "raise_army", "split_unit", "special_unit", "serve_unit",
            "lead_unit", "detach_unit", "join_armies", "name_unit", "march_army", "retreat_army", "disband_army", "duel",
            "appoint_office", "set_budget", "issue_edict", "send_edict", "send_envoy", "enfeoff", "adopt", "name_heir", "call_banners",
            "declare_war", "send_spies", "bribe", "agitate", "threaten", "conspire", "join_plot", "found_colony", "appoint_colony", "give_livestock",
        ];
        string[] missing = [.. mustRun.Where(t => !accepted.Contains(t))];
        Assert.True(missing.Length == 0, $"Node refused every {string.Join(", ", missing)} of the trace");
    }
}
