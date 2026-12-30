using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// Horses against the Node server (golden/horses.json, written by tools/trace/horses.trace.mjs): small worlds from Node's own saves, with
/// herds that breed by their land, horse trainers appointed and at work, stables that fill, armies raised mounted and on foot, remounted,
/// stationed and sent home, and a war in which mounted armies march, fight and besiege. Every order's answer, every day, every view and a save
/// in the middle must be the same.
/// </summary>
public class HorsesTests
{
    static readonly JsonElement Trace = Golden.Load("horses");

    static World Unpack(JsonElement base64)
    {
        using var gz = new GZipStream(new MemoryStream(base64.GetBytesFromBase64()), CompressionMode.Decompress);
        using var reader = new StreamReader(gz);
        return Persist.Deserialize(reader.ReadToEnd());
    }

    [Fact]
    public void Every_herd_trainer_and_mounted_army_goes_as_in_node()
    {
        int scenario = 0, orders = 0, days = 0, looks = 0;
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
                    looks++;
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
        Assert.True(scenario >= 8 && orders > 100 && days > 700 && looks > 150, $"{scenario} scenarios, {orders} orders, {days} days, {looks} looks");
    }

    /// <summary>
    /// The trace must go through every turn of it: one in which no army was ever mounted, say, would check little.
    /// </summary>
    [Fact]
    public void The_trace_sees_every_turn_of_it()
    {
        var seen = Trace.GetProperty("seen");
        string[] want =
        [
            "order assign_job", "refused assign_job", "order raise_army", "order raise_army horses", "refused raise_army horses", "order remount", "refused remount",
            "order station_troops", "mounted army days", "mounted at a siege", "stables full", "look", "reload",
        ];
        foreach (string k in want) Assert.True(seen.TryGetProperty(k, out var n) && n.GetInt32() > 0, $"the trace never saw: {k}");
        Assert.True(seen.GetProperty("mounted army days").GetInt32() * 2 > seen.GetProperty("army days").GetInt32(), "most army days are mounted ones");
    }

    [Fact]
    public void A_players_order_may_say_how_many_horses_and_nothing_it_should_not()
    {
        var order = Citizens.CleanOrder(JsonNode.Parse("""{"type":"raise_army","from":3,"amount":40,"horses":6,"stock":999}"""));
        Assert.Equal(("raise_army", 3, 40d, 6d), (order.Type, order.From, order.Amount, order.Horses));
        Assert.Null(Citizens.CleanOrder(JsonNode.Parse("""{"type":"raise_army","horses":"all"}""")).Horses); // a number, or all it can use
        Assert.Equal(3, Citizens.CleanOrder(JsonNode.Parse("""{"type":"remount","army":2,"amount":3}""")).Amount);
    }

    [Fact]
    public void The_land_decides_how_many_wild_horses_live_round_a_place()
    {
        Site Place(string terrain, double? pasture = null) => new() { Terrain = terrain, Pasture = pasture };
        Assert.Equal((300, 210, 105, 75, 60, 30), (HorseRules.HerdCap(Place("plains")), HorseRules.HerdCap(Place("hills")), HorseRules.HerdCap(Place("forest")),
            HorseRules.HerdCap(Place("desert")), HorseRules.HerdCap(Place("mountain")), HorseRules.HerdCap(Place("swamp"))));
        // What a game that hosts the world says of the land counts in place of the terrain.
        Assert.Equal((0, 300, 81), (HorseRules.HerdCap(Place("plains", 0)), HorseRules.HerdCap(Place("swamp", 1)), HorseRules.HerdCap(Place("plains", 0.27))));
        var w = Sim.CreateWorld(new WorldOptions(Seed: 5, StartFactions: 3));
        Assert.All(w.Sites, s => Assert.Equal(Math.Round(HorseRules.HerdCap(s) * HorseRules.Start, MidpointRounding.AwayFromZero), s.Herd));
        Assert.All(w.Factions.Values, f => Assert.Equal(0, f.Horses));
        Assert.Contains("horse_trainer", Hierarchy.Jobs);
    }
}
