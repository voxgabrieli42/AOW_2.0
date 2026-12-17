using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// Single combat against the Node server (golden/duels.json, written by tools/trace/duels.trace.mjs): the players' meter bit by bit, and
/// battles full of duels from Node's own saves, with every order answered, every day, every officer's view and a save in the middle the same.
/// </summary>
public class DuelTests
{
    static readonly JsonElement Trace = Golden.Load("duels");

    static World Unpack(JsonElement base64)
    {
        using var gz = new GZipStream(new MemoryStream(base64.GetBytesFromBase64()), CompressionMode.Decompress);
        using var reader = new StreamReader(gz);
        return Persist.Deserialize(reader.ReadToEnd());
    }

    [Fact]
    public void The_meter_says_the_same_to_the_last_bit()
    {
        foreach (var row in Trace.GetProperty("odds").EnumerateArray())
        {
            double Bits(int i) => BitConverter.UInt64BitsToDouble(Convert.ToUInt64(row[i].GetString(), 16));
            var got = Duels.Chances(Bits(0), row[1].GetInt32(), row[2].GetInt32(), row[3].GetBoolean(), row[4].GetInt32());
            Assert.Equal((Bits(5), Bits(6), Bits(7)), (got.Win, got.Lose, got.Stand));
        }
    }

    [Fact]
    public void Every_duel_goes_as_in_node()
    {
        int battle = 0, orders = 0;
        foreach (var b in Trace.GetProperty("battles").EnumerateArray())
        {
            battle++;
            var w = Unpack(b.GetProperty("save"));
            int[] armies = [.. b.GetProperty("armies").EnumerateArray().Select(x => x.GetInt32())];
            double troops = b.GetProperty("troops").GetDouble();
            int last = w.Seq, n = 0;
            foreach (var e in b.GetProperty("entries").EnumerateArray())
            {
                n++;
                string at = $"battle {battle}, entry {n}, day {w.Tick}";
                if (e.TryGetProperty("order", out var o))
                {
                    orders++;
                    var got = Hierarchy.IssueOrder(w, e.GetProperty("faction").GetInt32(), Order.FromJson((JsonObject)JsonNode.Parse(o.GetRawText())!));
                    var want = JsonNode.Parse(e.GetProperty("result").GetRawText());
                    Assert.True(JsonNode.DeepEquals(want, JsonNode.Parse(got.ToJson())), $"{at}: to {o} Node answered {want?.ToJsonString()}, C# {got.ToJson()}");
                }
                else if (e.TryGetProperty("day", out var kind))
                {
                    if (kind.GetString() == "step")
                    {
                        Sim.Step(w);
                    }
                    else
                    {
                        w.Tick++;
                        Units.StepCommanders(w);
                        Armies.StepArmies(w);
                    }
                    Assert.True(e.GetProperty("hash").GetString() == WorldJson.Hash(WorldJson.DayText(w, last)), $"{at}: the day differs from Node's");
                    last = w.Seq;
                    if (kind.GetString() == "step") continue;
                    foreach (int id in armies) // rested between days, as the trace does
                    {
                        if (w.Armies.Get(id) is not { Mission: not "return" } army) continue;
                        army.Troops = troops;
                        army.Morale = 80;
                        army.Supply = 20;
                    }
                }
                else if (e.TryGetProperty("look", out var eye))
                {
                    var f = w.Factions.Get(eye.GetInt32())!;
                    var all = Realm.Of(w, f, Hierarchy.MemberOf(f, e.GetProperty("member").GetInt32())!);
                    JNode Part(JObj of, string key) => of.Fields.First(x => x.Key == key).Value;
                    var view = new JObj().Add("battles", Part(all, "battles")).Add("may", Part((JObj)Part(all, "you"), "may")).Add("faithless", Part((JObj)Part(all, "nation"), "faithless"));
                    Assert.True(e.GetProperty("hash").GetString() == WorldJson.Hash(WorldJson.CanonicalOfJson(WorldJson.Json(view))), $"{at}: the view of {e.GetProperty("member")} differs from Node's");
                }
                else if (e.TryGetProperty("general", out var general))
                {
                    w.Armies.Get(e.GetProperty("army").GetInt32())!.General = general.GetInt32();
                }
                else if (e.TryGetProperty("incoming", out var sent)) // another is on the way to take over
                {
                    w.Armies.Get(e.GetProperty("army").GetInt32())!.Incoming = new(sent.GetInt32(), w.Tick + 1);
                }
                else if (e.TryGetProperty("shaken", out var shaken))
                {
                    w.Armies.Get(shaken.GetInt32())!.Morale = 1;
                }
                else if (e.TryGetProperty("field", out var site)) // they meet again
                {
                    foreach (int id in armies)
                    {
                        var army = w.Armies.Get(id)!;
                        (army.Site, army.Path, army.Progress, army.Mission, army.Target, army.IdleSince) = (site.GetInt32(), [], 0, "idle", null, w.Tick);
                        (army.Troops, army.Morale, army.Supply) = (troops, 80, 20);
                    }
                }
                else // a duel is being fought: go on from Node's save of it, which must be what C# would have written
                {
                    var loaded = Unpack(e.GetProperty("load"));
                    Assert.Equal(WorldJson.Canonical(WorldJson.Save(loaded)), WorldJson.Canonical(WorldJson.Save(w)));
                    w = Persist.Deserialize(Persist.Serialize(loaded));
                    last = w.Seq;
                }
            }
        }
        Assert.True(battle >= 18 && orders > 800, $"{battle} battles, {orders} orders");
    }

    /// <summary>
    /// A battle of the trace in its fight, where a player leads one side and a general of the other calls them out.
    /// </summary>
    static (World World, Battle Battle, Account Ana, Fighter Me, Fighter Them) CalledOut()
    {
        var w = Unpack(Trace.GetProperty("battles")[1].GetProperty("save"));
        while (w.Battles is not { Size: > 0 } || w.Battles.Values.First().Stage != "fight")
        {
            w.Tick++;
            Armies.StepArmies(w);
        }
        var b = w.Battles.Values.First();
        Fighter me = Duels.FightersOf(w, b, 0).First(x => x.As == "general"), them = Duels.FightersOf(w, b, 1).First(x => x.As == "general");
        me.M.Kind = "player";
        var ana = Citizens.Join(w, "key_0123456789abcdef0123456789abcdef", "Ana");
        (ana.Faction, ana.Member) = (b.Sides[0].Faction, me.M.Id);
        Assert.Empty(CitizenDesk.Calls(w, [(4, ana)]));
        b.Duel = null;
        Assert.True(Duels.Offer(w, b, 1, them, me, true).Ok);
        return (w, b, ana, me, them);
    }

    /// <summary>
    /// In the game: a player whom somebody calls out hears of it apart, and answers, plans and leaves in a few words, without naming their army.
    /// </summary>
    [Fact]
    public void A_challenged_player_hears_of_it_and_answers_in_a_few_words()
    {
        var (w, b, ana, me, them) = CalledOut();
        var (seat, challenge, text) = Assert.Single(CitizenDesk.Calls(w, [(4, ana)]));
        Assert.Equal((4, $"{b.Id}:{w.Tick}:{them.M.Id}"), (seat, challenge));
        Assert.StartsWith($"{them.M.Name} calls you to single combat at {w.Sites[b.Site].Name}. ", text);

        OrderResult Say(string json) => Citizens.Order(w, ana, JsonNode.Parse(json));
        Assert.True(Say("""{"type":"answer_duel","on":true}""").Ok);
        Assert.Empty(CitizenDesk.Calls(w, [(4, ana)]));
        Assert.True(Say("""{"type":"duel_plan","order":"ggp","as":"honour","method":"spare"}""").Ok);
        Assert.Equal(("ggp", "honour", "spare"), (b.Duel!.Plans![1], b.Duel.Wills![1], b.Duel.Mercies![1]));
        Assert.Equal("""{"ok":true,"honour":false}""", Say("""{"type":"duel_withdraw"}""").ToJson());
        Duels.StepDuel(w, b);
        Assert.Equal("fled", b.Duel.End);
        Assert.True(Duels.AwayFrom(b, me.Army, me.M.Id));
    }

    /// <summary>
    /// The order nobody gives by mistake: asked for without <c>force</c> it is refused, and with it, as the client sends it and as a player types it, it is done.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void To_break_into_a_duel_has_to_be_meant(bool typed)
    {
        var (w, b, ana, me, _) = CalledOut();
        Assert.True(Citizens.Order(w, ana, JsonNode.Parse("""{"type":"answer_duel","on":true}""")).Ok);
        Assert.Contains("the worst disgrace", Citizens.Order(w, ana, JsonNode.Parse("""{"type":"duel_strike"}""")).Reason);
        Assert.Null(b.Duel!.Strike);
        double morale = me.Army.Morale;
        string order = typed ? CitizenDesk.Parse("order duel_strike force=yes".Split(' '), StrategicHost.MakeView(w, new HostSettings())).Request!.Text : """{"type":"duel_strike","force":true}""";
        Assert.True(Citizens.Order(w, ana, JsonNode.Parse(order)).Ok);
        Duels.StepDuel(w, b);
        Assert.Equal("broken in", b.Duel.End);
        Assert.Equal(Math.Max(0, morale - 25), me.Army.Morale);
    }

    [Fact]
    public void Whoever_leaves_their_nation_in_the_middle_of_a_duel_leaves_the_duel()
    {
        var (w, b, ana, me, _) = CalledOut();
        if (me.M.Rank == "ruler") me.M.Rank = "marshal";
        Assert.True(Citizens.Order(w, ana, JsonNode.Parse("""{"type":"answer_duel","on":true}""")).Ok);
        double morale = me.Army.Morale;
        Citizens.Resign(w, ana);
        Assert.Equal("fled", b.Duel!.End);
        Assert.Equal(Math.Max(0, morale - 8), me.Army.Morale);
        Assert.Null(Hierarchy.MemberOf(w.Factions.Get(b.Sides[0].Faction)!, me.M.Id));
    }

    /// <summary>
    /// The trace must see every end a duel may have and every order of it accepted, or it would check little.
    /// </summary>
    [Fact]
    public void The_trace_sees_every_end_and_every_order()
    {
        var seen = Trace.GetProperty("seen");
        string[] want =
        [
            "end fall", "end fled", "end honour", "end night", "end broken off", "end broken in", "end refused", "end unanswered", "fate killed", "fate maimed", "fate taken",
            "kept true", "kept false", "amid", "terms", "heart", "cheered", "loaded in the middle", .. Duels.Commands.Keys.Select(k => $"order {k}"),
        ];
        string[] missing = [.. want.Where(k => !seen.TryGetProperty(k, out _))];
        Assert.True(missing.Length == 0, $"the trace never saw: {string.Join(", ", missing)}");
    }
}
