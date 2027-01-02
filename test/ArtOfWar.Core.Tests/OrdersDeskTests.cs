using System.Text.Json;
using System.Text.Json.Nodes;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// Orders and the war table as a player gives them from inside the game: the bytes they travel as, the rank rules that turn them away, the answers, and
/// that an order that came as a request does to the world what <see cref="Hierarchy.IssueOrder"/> does.
/// </summary>
public class OrdersDeskTests
{
    const string Ana = "key_0123456789abcdef0123456789abcdef";

    static (StrategicHost Host, World World, Account Ana, Faction Nation) Start()
    {
        var host = new StrategicHost(new HostSettings { Seed = 7 });
        host.Advance(0, 1);
        var w = host.World!;
        var ana = Citizens.Join(w, Ana, "Ana");
        var nation = w.Factions.Values.First(f => f.Ai && Sim.SitesOf(w, f).Count > 1);
        Assert.StartsWith("You now serve", CitizenDesk.Do(host, ana, new(CitizenAct.Enlist, nation.Id), null));
        return (host, w, ana, nation);
    }

    static byte[] Bytes(CitizenRequest request)
    {
        using var buffer = new MemoryStream();
        CitizenRequest.Write(new BinaryWriter(buffer), request);
        return buffer.ToArray();
    }

    static CitizenRequest Read(byte[] bytes) => CitizenRequest.Read(new BinaryReader(new MemoryStream(bytes)));

    // ───────────── The bytes ─────────────

    [Fact]
    public void Every_request_arrives_as_it_was_sent()
    {
        CitizenRequest[] all =
        [
            new(CitizenAct.Enlist, 3), new(CitizenAct.Found, 0, "The Red Sun 关羽"), new(CitizenAct.Resign), OrderForms.March(4, 12), OrderForms.Hold(4), OrderForms.Retreat(4),
            OrderForms.Promote(9, "governor"), OrderForms.Court(), OrderForms.Table(), OrderForms.Table(4), OrderForms.Mark(4, "camp", 7, "north camp"),
            OrderForms.Route(4, "march", [3, 5, 8]), OrderForms.MovePiece(4, 2, 9), OrderForms.Label(4, 2, "ridge"), OrderForms.Remove(4, 2), OrderForms.Clear(4),
        ];
        foreach (var request in all) Assert.Equal(request, Read(Bytes(request)));
        Assert.Equal(all.Length, all.Select(Bytes).Distinct(new BytesCompare()).Count());
    }

    sealed class BytesCompare : IEqualityComparer<byte[]>
    {
        public bool Equals(byte[]? a, byte[]? b) => a!.AsSpan().SequenceEqual(b);

        public int GetHashCode(byte[] a) => a.Aggregate(17, (h, x) => h * 31 + x);
    }

    [Fact]
    public void A_request_that_lies_about_its_length_is_refused_before_it_is_read()
    {
        byte[] good = Bytes(new(CitizenAct.Order, 0, "{\"type\":\"fire\"}"));
        var long7 = new byte[] { (byte)CitizenAct.Order, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0x7F }; // a text of 268 million bytes
        Assert.Throws<InvalidDataException>(() => Read(long7));
        var tooLong = new byte[] { (byte)CitizenAct.Order, 0, 0, 0, 0, 0xB8, 0x2F }; // 6,072 bytes: more than a request may carry
        Assert.Throws<InvalidDataException>(() => Read(tooLong));
        Assert.ThrowsAny<EndOfStreamException>(() => Read(good[..^3]));
        Assert.False(Read([(byte)99, 0, 0, 0, 0, 0]).IsSound); // an act nobody knows is read, and refused as unsound
    }

    [Fact]
    public void Hostile_bytes_and_hostile_orders_end_in_a_refusal_and_never_in_a_crash_or_a_big_allocation()
    {
        var rng = new Random(38);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20_000; i++)
        {
            var junk = new byte[rng.Next(0, 40)];
            rng.NextBytes(junk);
            if (junk.Length > 5 && i % 2 == 0) { junk[5] = 0xFF; junk[6 % junk.Length] |= 0x80; } // a length that runs on
            try
            {
                var read = Read(junk);
                Assert.True(read.Text.Length <= CitizenRequest.MaxText * 3);
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or FormatException) { }
        }
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 200_000_000, "a request must not make a server allocate by what it claims");

        // the door runs on the thread that receives the bytes: whatever the text, it answers, it does not throw
        var (_, w, ana, _) = Start();
        string[] keys = ["type", "member", "job", "rank", "army", "from", "to", "site", "amount", "days", "actor", "kit", "on", "name", "building", "__proto__"];
        string[] types = ["fire", "expel", "jail", "release", "promote", "demote", "assign_job", "set_law", "recruit", "build", "reinforce", "raise_army", "march_army", "unit_order", "x", "toString"];
        string[] values = ["null", "-1", "1e300", "0.5", "7", "\"ruler\"", "\"governor\"", "true", "[]", "{}", "[1,[2]]", "\"\"", "99999999999"];
        for (int i = 0; i < 5_000; i++)
        {
            var fields = Enumerable.Range(0, rng.Next(0, 6)).Select(_ => $"\"{keys[rng.Next(keys.Length)]}\":{values[rng.Next(values.Length)]}");
            string text = $"{{\"type\":\"{types[rng.Next(types.Length)]}\"{string.Concat(fields.Select(f => "," + f))}}}";
            if (i % 7 == 0) text = text[..rng.Next(text.Length)];
            var request = new CitizenRequest(i % 5 == 0 ? CitizenAct.Edit : CitizenAct.Order, rng.Next(-5, 5), text);
            var why = CitizenDesk.Refusal(w, ana, request); // a duplicate key or a cut-off text is not an order: the world says so, the door lets it by
            if (why is not null) Assert.Contains(why, CitizenDesk.PublicReasons);
        }
    }

    [Fact]
    public void The_citizens_view_carries_ranks_and_answers_to_each_seat()
    {
        var view = new CitizensView([new(1, 4, 12, "Ana", "Emperor", "ruler"), new(2, 4, 13, "关羽", "recruit", "member")])
        {
            Replies = [new(1, 3, true, "The order is given."), new(2, 1, false, "Refused: only the ruler writes law.")],
        };
        using var buffer = new MemoryStream();
        CitizensView.Write(new BinaryWriter(buffer), view);
        buffer.Position = 0;
        var back = CitizensView.Read(new BinaryReader(buffer));
        Assert.True(view.Same(back));
        Assert.Equal("ruler", back.At(1)!.Rank);
        Assert.Equal(new ReplyView(2, 1, false, "Refused: only the ruler writes law."), back.ReplyTo(2));
        Assert.False(view.Same(view with { Replies = [] }));
    }

    // ───────────── The rank rules ─────────────

    [Fact]
    public void A_low_rank_is_turned_away_at_the_door_in_the_words_of_the_order()
    {
        var (host, w, ana, nation) = Start();
        var ruler = Hierarchy.RulerOf(nation)!;
        string law = "{\"type\":\"set_law\",\"offence\":\"theft\",\"punishment\":\"banish\"}";
        string expel = $"{{\"type\":\"expel\",\"member\":{ruler.Id}}}";
        foreach (var (text, why) in new[] { (law, "only the ruler writes law"), (expel, "the ruler cannot be targeted"), ("{\"type\":\"raise_army\",\"amount\":10}", "only the ruler or a marshal moves troops") })
        {
            var order = new CitizenRequest(CitizenAct.Order, 0, text);
            Assert.Equal(why, CitizenDesk.Refusal(w, ana, order));
            string before = Persist.Serialize(w);
            Assert.Equal($"Refused: {why}.", CitizenDesk.Do(host, ana, order, null)); // the world says the same, if it is asked
            Assert.Equal(before, Persist.Serialize(w));
        }
        // somebody who serves no nation gives no orders and stands at no table
        CitizenDesk.Do(host, ana, new(CitizenAct.Resign), null);
        foreach (var request in (CitizenRequest[])[OrderForms.Hold(1), OrderForms.Table(), OrderForms.Court(), OrderForms.Clear(1)]) Assert.Equal("you are not in a faction", CitizenDesk.Refusal(w, ana, request));
        Assert.Null(CitizenDesk.Refusal(w, ana, new(CitizenAct.Enlist, nation.Id)));
    }

    [Fact]
    public void Who_gives_an_order_is_the_seat_and_not_the_payload()
    {
        var (host, w, ana, nation) = Start();
        var ruler = Hierarchy.RulerOf(nation)!;
        var me = Citizens.SeatOf(w, ana)!.Value.Member;
        string law = $"{{\"type\":\"set_law\",\"offence\":\"theft\",\"punishment\":\"banish\",\"actor\":{ruler.Id},\"by\":{ruler.Id},\"member\":{ruler.Id}}}";
        string before = Persist.Serialize(w);
        Assert.Equal("only the ruler writes law", CitizenDesk.Refusal(w, ana, new(CitizenAct.Order, 0, law)));
        Assert.Equal("Refused: only the ruler writes law.", CitizenDesk.Do(host, ana, new(CitizenAct.Order, 0, law), null));
        Assert.Equal(before, Persist.Serialize(w));
        Assert.Equal(me.Id, Citizens.CleanOrder(JsonNode.Parse(law), me.Id).Actor);
    }

    [Fact]
    public void The_door_refuses_only_what_the_world_would_refuse_for_rank()
    {
        // every rank, many orders: whatever RankRefusal turns away IssueOrder turns away in the same words and without touching the world
        var w = Sim.CreateWorld(new WorldOptions(Seed: 11, Bots: 3));
        Sim.Run(w, 120);
        int turned = 0, tried = 0;
        foreach (var f in w.Factions.Values.Where(f => f.Members.Count > 5).Take(3))
        {
            foreach (var actor in f.Members.GroupBy(m => (m.Rank, m.Office)).Select(g => g.First()))
            {
                var other = f.Members.First(m => m.Id != actor.Id && m.Rank != "ruler");
                var army = Armies.ArmiesOf(w, f.Id).FirstOrDefault();
                var orders = new List<Order>
                {
                    new() { Type = "set_law", Offence = "theft", Punishment = "banish" }, new() { Type = "expel", Member = other.Id }, new() { Type = "jail", Member = other.Id },
                    new() { Type = "fire", Member = other.Id }, new() { Type = "assign_job", Member = other.Id, Job = "builder" }, new() { Type = "promote", Member = other.Id, Rank = "steward" },
                    new() { Type = "demote", Member = other.Id, Rank = "member" }, new() { Type = "recruit", Name = "X" }, new() { Type = "build", Site = f.Capital, Building = "wall" },
                    new() { Type = "reinforce", From = f.Capital, To = Sim.SitesOf(w, f).Last().Id, Amount = 1 }, new() { Type = "raise_army", From = f.Capital, Amount = 5 },
                };
                if (army is not null) orders.AddRange([new() { Type = "march_army", Army = army.Id, To = army.Site == 0 ? 1 : 0 }, new() { Type = "retreat_army", Army = army.Id }, new() { Type = "remount", Army = army.Id }]);
                foreach (var order in orders)
                {
                    var o = new Order { Type = order.Type, Actor = actor.Id, Member = order.Member, Job = order.Job, Rank = order.Rank, Offence = order.Offence, Punishment = order.Punishment, Name = order.Name, Site = order.Site, Building = order.Building, From = order.From, To = order.To, Amount = order.Amount, Army = order.Army };
                    string before = Persist.Serialize(w);
                    string? why = Hierarchy.RankRefusal(w, f, actor, o);
                    tried++;
                    Assert.Equal(before, Persist.Serialize(w)); // asking only reads
                    if (why is null) continue;

                    turned++;
                    Assert.Contains(why, CitizenDesk.PublicReasons); // the words of a rank rule are fit to tell everybody
                    var got = Hierarchy.IssueOrder(w, f.Id, o);
                    Assert.False(got.Ok);
                    Assert.Equal(why, got.Reason);
                    Assert.Equal(before, Persist.Serialize(w));
                }
            }
        }
        Assert.True(turned > 15 && tried > turned, $"{turned} of {tried}");
    }

    // ───────────── What it does to the world ─────────────

    /// <summary>
    /// Two worlds from one seed, a player enlisted in each; in the first the order comes as a request, in the second it is given to <see cref="Hierarchy.IssueOrder"/>.
    /// </summary>
    [Fact]
    public void A_player_rises_and_marches_an_army_as_the_orders_of_the_world_say()
    {
        var (hostA, a, ana, nation) = Start();
        var (hostB, b, _, _) = Start();
        Assert.Equal(Persist.Serialize(a), Persist.Serialize(b));
        var fa = nation;
        var fb = b.Factions.Get(nation.Id)!;
        int member = Citizens.SeatOf(a, ana)!.Value.Member.Id;

        // the ruler raises him: the same order to both worlds, who gives it being the ruler
        foreach (var (w, f) in new[] { (a, fa), (b, fb) })
        {
            var order = new Order { Type = "promote", Member = member, Rank = "marshal" };
            Assert.True(Hierarchy.IssueOrder(w, f.Id, order).Ok);
            f.Treasury = 900;
            w.Sites[f.Capital].Garrison = 80;
        }
        var raise = new Order { Type = "raise_army", From = fa.Capital, Amount = 20, General = member };
        Assert.True(Hierarchy.IssueOrder(a, fa.Id, raise).Ok);
        Assert.True(Hierarchy.IssueOrder(b, fb.Id, raise).Ok);
        Assert.Equal(Persist.Serialize(a), Persist.Serialize(b));

        var army = Armies.ArmiesOf(a, fa.Id).Single();
        int to = a.Sites[fa.Capital].Neighbors[0];
        var request = OrderForms.March(army.Id, to);
        Assert.Null(CitizenDesk.Refusal(a, ana, request));
        string said = CitizenDesk.Do(hostA, ana, request, null);
        var direct = Hierarchy.IssueOrder(b, fb.Id, new Order { Type = "march_army", Army = army.Id, To = to, Actor = member });
        Assert.True(direct.Ok);
        Assert.StartsWith("The order is given", said);
        Assert.NotEmpty(army.Path);
        Assert.Equal(Persist.Serialize(a), Persist.Serialize(b));

        // hold and retreat are orders too, and do the same
        foreach (var form in new[] { OrderForms.Hold(army.Id), OrderForms.Retreat(army.Id) })
        {
            var json = (JsonObject)JsonNode.Parse(form.Text)!;
            Assert.StartsWith("The order is given", CitizenDesk.Do(hostA, ana, form, null));
            json["actor"] = member;
            Assert.True(Hierarchy.IssueOrder(b, fb.Id, Order.FromJson(json)).Ok);
            Assert.Equal(Persist.Serialize(a), Persist.Serialize(b));
        }
        Assert.Equal("Refused: not one of your armies.", CitizenDesk.Do(hostA, ana, OrderForms.March(9999, to), null));
        Assert.Equal("Refused: unknown place.", CitizenDesk.Do(hostA, ana, OrderForms.March(army.Id, 99999), null));
    }

    [Fact]
    public void The_war_table_is_the_nations_and_a_piece_is_put_where_a_place_is()
    {
        var (host, w, ana, nation) = Start();
        string empty = Persist.Serialize(w);
        Assert.StartsWith("No army of yours", CitizenDesk.Do(host, ana, OrderForms.Table(), null));
        Assert.Equal(empty, Persist.Serialize(w));

        var capital = w.Sites[nation.Capital];
        f_raise(w, nation);
        var army = Armies.ArmiesOf(w, nation.Id).First();
        var answer = CitizenDesk.Run(host, ana, OrderForms.Mark(army.Id, "camp", capital.Id, "north camp"), null);
        Assert.True(answer.Ok);
        Assert.Contains("is marked", answer.Text);
        Assert.DoesNotContain("camp", answer.Brief); // what is on a table is the nation's, not everybody's
        var shown = CitizenDesk.Run(host, ana, OrderForms.Table(army.Id), null);
        Assert.Contains("camp \"north camp\"", shown.Text);
        Assert.Equal("The table is listed in your messages.", shown.Brief);
        Assert.Contains("1 pieces", CitizenDesk.Do(host, ana, OrderForms.Table(), null) + shown.Text);

        // the same edit given to WarTables directly leaves the same table
        var host2 = new StrategicHost(host.Settings);
        host2.Advance(0, 1);
        var w2 = host2.World!;
        var ana2 = Citizens.Join(w2, Ana, "Ana");
        CitizenDesk.Do(host2, ana2, new(CitizenAct.Enlist, nation.Id), null);
        f_raise(w2, w2.Factions.Get(nation.Id)!);
        var (f2, m2) = Citizens.SeatOf(w2, ana2)!.Value;
        WarTables.Edit(w2, f2, m2, army.Id, JsonNode.Parse($"{{\"op\":\"add\",\"kind\":\"camp\",\"side\":\"own\",\"label\":\"north camp\",\"at\":[{capital.X.ToString(System.Globalization.CultureInfo.InvariantCulture)},{capital.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}]}}"));
        Assert.Equal(Persist.Serialize(w2), Persist.Serialize(w));

        Assert.StartsWith("Refused: ", CitizenDesk.Do(host, ana, OrderForms.Mark(army.Id, "camp", 99999), null));
        Assert.StartsWith("Refused: ", CitizenDesk.Do(host, ana, OrderForms.Remove(army.Id, 55), null));
        Assert.Contains("is marked", CitizenDesk.Do(host, ana, OrderForms.Route(army.Id, "march", [capital.Id, capital.Neighbors[0]]), null));
        Assert.Contains("is marked", CitizenDesk.Do(host, ana, OrderForms.Clear(army.Id), null));
        Assert.StartsWith("Refused: ", CitizenDesk.Do(host, ana, OrderForms.Table(9999), null));
    }

    static void f_raise(World w, Faction f)
    {
        f.Treasury = 900;
        w.Sites[f.Capital].Garrison = 80;
        Assert.True(Hierarchy.IssueOrder(w, f.Id, new Order { Type = "raise_army", From = f.Capital, Amount = 20 }).Ok);
    }

    [Fact]
    public void The_court_is_listed_to_the_player_alone()
    {
        var (host, w, ana, nation) = Start();
        var answer = CitizenDesk.Run(host, ana, OrderForms.Court(), null);
        Assert.Contains($"The court of {nation.Name}", answer.Text);
        Assert.Contains($"  {Hierarchy.RulerOf(nation)!.Id}  ", answer.Text);
        Assert.Equal("The court is listed in your messages.", answer.Brief);
        Assert.DoesNotContain(Hierarchy.RulerOf(nation)!.Name, answer.Brief);
    }

    [Fact]
    public void The_words_a_player_types_make_the_requests_of_the_window()
    {
        var (host, _, _, _) = Start();
        var view = host.View()!;
        foreach (var (words, want) in new (string, CitizenRequest)[]
        {
            ("table", OrderForms.Table()), ("table 4", OrderForms.Table(4)), ("court", OrderForms.Court()), ("table 4 add camp 7 north camp", OrderForms.Mark(4, "camp", 7, "north camp")),
            ("table 4 add march 3 5 8", OrderForms.Route(4, "march", [3, 5, 8])), ("table 4 move 2 9", OrderForms.MovePiece(4, 2, 9)), ("table 4 label 2 the ridge", OrderForms.Label(4, 2, "the ridge")),
            ("table 4 remove 2", OrderForms.Remove(4, 2)), ("table 4 clear", OrderForms.Clear(4)),
        })
        {
            Assert.Equal(want, CitizenDesk.Parse(words.Split(' '), view).Request);
        }
        foreach (string words in (string[])["table x", "table 4 dance", "table 4 add camp", "table 4 add march 3", "table 4 move 2", "table 4 clear all"]) Assert.NotNull(CitizenDesk.Parse(words.Split(' '), view).Error);
    }

    [Fact]
    public void The_window_offers_what_the_player_may_see_and_asks_in_the_words_of_the_server()
    {
        var (host, w, ana, nation) = Start();
        var you = CitizenDesk.Show(w, [(1, ana)]).At(1)!;
        f_raise(w, nation);
        host.Changed();
        var view = host.View()!;
        var panel = new OrdersPanel();
        Assert.Equal($"Ana, member of {nation.Name}.", OrdersPanel.Who(view, you));
        Assert.StartsWith("You serve no nation", OrdersPanel.Who(view, null));
        Assert.DoesNotContain(OrdersPanel.Open(view), n => !n.Ai);
        var army = Assert.Single(OrdersPanel.Armies(view, you));
        Assert.Empty(OrdersPanel.Armies(view, you with { Nation = -1 }));
        var targets = OrdersPanel.Targets(view, army, you.Nation);
        Assert.InRange(targets.Count, 1, OrdersPanel.Shown);
        Assert.DoesNotContain(targets, p => p.Id == army.Site);

        Assert.Equal("Choose one of your armies first.", panel.March(view).Error);
        panel.Army = army.Id;
        Assert.Equal("Choose a place first.", panel.March(view).Error);
        panel.Place = targets[0].Id;
        Assert.Equal(OrderForms.March(army.Id, targets[0].Id), panel.March(view).Request);
        Assert.Equal(OrderForms.Hold(army.Id), panel.Hold().Request);
        Assert.Equal(OrderForms.Retreat(army.Id), panel.Retreat().Request);
        panel.Place = view.Places.First(p => p.Owner == you.Nation).Id;
        Assert.Equal("An attack is on a place of another nation.", panel.Attack(view, you).Error);
        panel.Member = "12";
        panel.Word = "Governor";
        Assert.Equal(OrderForms.Promote(12, "governor"), panel.Order("promote").Request);
        Assert.Equal(OrderForms.Demote(12, "governor"), panel.Order("demote").Request);
        panel.Word = "king";
        Assert.StartsWith("Type a rank", panel.Order("promote").Error);
        panel.Member = "x";
        Assert.StartsWith("Type the member's number", panel.Order("fire").Error);
        panel.Place = 7;
        panel.Kind = "fort";
        panel.Word = "gate";
        Assert.Equal(OrderForms.Mark(army.Id, "fort", 7, "gate"), panel.Table("mark").Request);
        Assert.Equal(OrderForms.Table(), panel.Table("list").Request);

        // the server's answer is taken once, and shown in place of "sent"
        panel.Sent = "Sent: waiting for the server's answer.";
        Assert.True(panel.Hear(new ReplyView(1, 1, false, "Refused: only the ruler writes law.")));
        Assert.False(panel.Hear(new ReplyView(1, 1, false, "Refused: only the ruler writes law.")));
        Assert.Equal("Server: Refused: only the ruler writes law.", panel.Status);
        Assert.True(panel.Hear(new ReplyView(1, 2, true, "The order is given.")));
    }

    [Fact]
    public void What_everybody_is_told_of_an_answer_names_no_army_no_nation_and_no_number()
    {
        var (host, w, ana, nation) = Start();
        Assert.True(Hierarchy.IssueOrder(w, nation.Id, new Order { Type = "promote", Member = Citizens.SeatOf(w, ana)!.Value.Member.Id, Rank = "marshal" }).Ok);
        f_raise(w, nation);
        var army = Armies.ArmiesOf(w, nation.Id).First();
        string[] fixedLines = [OrdersDeskLine.Given, OrdersDeskLine.Marked, CitizenDesk.Private, "The table is listed in your messages.", "The tables are listed in your messages.", "The court is listed in your messages.", "A nation is founded from your own town."];

        // a refusal that names an army, a place or a nation (a road across the land of nations at peace names them) is for the player alone
        var lost = CitizenDesk.Run(host, ana, OrderForms.March(army.Id, 99999), null);
        Assert.Equal("Refused: unknown place.", lost.Text);
        Assert.Equal(CitizenDesk.Private, lost.Brief);
        Assert.DoesNotContain(CitizenDesk.PublicReasons, r => r.Contains("road") || r.Contains(nation.Name));
        var marked = CitizenDesk.Run(host, ana, OrderForms.Mark(army.Id, "camp", nation.Capital, "north camp"), null);
        Assert.Equal(OrdersDeskLine.Marked, marked.Brief);
        Assert.Contains("army " + army.Id, marked.Text);
        Assert.Equal(OrdersDeskLine.Given, CitizenDesk.Run(host, ana, OrderForms.Hold(army.Id), null).Brief);
        foreach (var request in (CitizenRequest[])[OrderForms.Table(), OrderForms.Table(army.Id), OrderForms.Court(), OrderForms.March(9999, 1), OrderForms.Remove(army.Id, 40), OrderForms.Table(9999), new(CitizenAct.Enlist, nation.Id)])
        {
            string brief = CitizenDesk.Run(host, ana, request, null).Brief;
            Assert.True(fixedLines.Contains(brief) || CitizenDesk.PublicReasons.Contains(brief.Replace("Refused: ", "").TrimEnd('.')), brief);
        }
        var town = new OwnTown(1, 3, 0.5, 0.5);
        CitizenDesk.Run(host, ana, new(CitizenAct.Resign), null);
        var small = CitizenDesk.Run(host, ana, new(CitizenAct.Found, 0, "The Red Sun"), town);
        Assert.Contains("(now 1 and 3)", small.Text);
        Assert.Equal("A nation is founded from your own town.", small.Brief);
    }

    static class OrdersDeskLine
    {
        public const string Given = "The order is given.", Marked = "The war table is marked.";
    }
}
