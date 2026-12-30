using System.Text.Json;
using System.Text.Json.Nodes;
using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;

namespace ArtOfWar.Core.Tests.Desk;

/// <summary>
/// The window inside the game, without its drawing: what each page offers to whom, the orders its buttons make, and what odd news does to it.
/// </summary>
public class DeskTests
{
    static readonly HostSettings Settings = new();

    /// <summary>A world old enough for an empire with armies in the field, made once.</summary>
    static readonly Lazy<string> Old = new(() =>
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 7));
        for (int i = 0; i < 2500; i++)
        {
            Sim.Step(w);
            if (i > 200 && w.Factions.Values.Any(f => f.Empire is not null && Armies.ArmiesOf(w, f.Id).Count > 1)) return Persist.Serialize(w);
        }
        throw new InvalidOperationException("no empire with two armies in 2500 days");
    });

    static (World World, Faction Nation, Member Ruler) Empire()
    {
        var w = Persist.Deserialize(Old.Value);
        var f = w.Factions.Values.First(x => x.Empire is not null && Armies.ArmiesOf(w, x.Id).Count > 1);
        f.Treasury = 50000;
        return (w, f, Hierarchy.RulerOf(f)!);
    }

    static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    static JsonElement RealmOf(World w, Faction f, Member m) => Json(WorldJson.Json(Realm.Of(w, f, m)));

    static MapGround GroundOf(World w) => MapGround.Read(WorldJson.Json(PublicMap.Document(w, MapApi.Bounds(Settings), 1)))!;

    static WarDesk Open(World w, Faction f, Member m, DeskPage page, DeskNews? news = null)
    {
        var desk = new WarDesk();
        desk.Chart.Frame(600, 600);
        desk.Tell(StrategicHost.MakeView(w, Settings), new CitizenView(1, f.Id, m.Id, m.Name, "title", m.Rank), null, news ?? new DeskNews(Realm: RealmOf(w, f, m), Ground: GroundOf(w)));
        desk.Turn(page);
        return desk;
    }

    static IEnumerable<Row> Rows(WarDesk desk) => desk.Columns().SelectMany(c => c.Rows);

    static IEnumerable<Press> Presses(WarDesk desk) => desk.Tabs().Concat(Rows(desk).SelectMany(r => r.Presses));

    static void Push(WarDesk desk, string id) => (Presses(desk).FirstOrDefault(p => p.Id == id) ?? throw new InvalidOperationException($"no button {id} among {string.Join(", ", Presses(desk).Select(p => p.Id))}")).Run();

    static void Pick(WarDesk desk, string id) => (Rows(desk).FirstOrDefault(r => r.Id == id)?.Run ?? throw new InvalidOperationException($"no row {id} to choose")).Invoke();

    static List<JsonObject> Orders(WarDesk desk) => [.. desk.Take().OfType<OrdersWish>().SelectMany(o => o.Orders)];

    static string Text(JsonNode o) => o.ToJsonString();

    // ───────────── Every button, against the rules themselves ─────────────

    [Fact]
    public void Every_button_a_ruler_has_makes_an_order_the_world_understands()
    {
        var (w, f, ruler) = Empire();
        string start = Persist.Serialize(w);
        var seen = new Dictionary<string, string>();
        foreach (var (page, tab) in new (DeskPage, CourtTab?)[] { (DeskPage.Command, null), (DeskPage.Court, CourtTab.Court), (DeskPage.Court, CourtTab.Edicts), (DeskPage.Court, CourtTab.Treasury), (DeskPage.Court, CourtTab.Colonies), (DeskPage.Court, CourtTab.Abroad) })
        {
            var other = f.Members.First(m => m.Rank != "ruler" && m.Jail is null && m.Mission is null && !Empires.Minor(w, m));
            WarDesk Ready()
            {
                var d = Open(w, f, ruler, page);
                if (tab is { } t) Push(d, $"tab.{t}");
                if (tab == CourtTab.Court) Pick(d, $"person.{other.Id}");
                if (page != DeskPage.Command) return d;
                Pick(d, $"army.{Armies.ArmiesOf(w, f.Id)[0].Id}");
                Pick(d, Rows(d).First(r => r.Id.StartsWith("unit.") && r.Kind == RowKind.Card).Id);
                return d;
            }
            string[] ids = [.. Presses(Ready()).Select(p => p.Id)];
            Assert.Equal(ids.Length, ids.Distinct().Count()); // a click finds its button by its id
            foreach (string id in ids)
            {
                var desk = Ready();
                Push(desk, id);
                for (int i = 0; desk.Errand?.Asking is { } q && i < 6; i++)
                {
                    if (q.Typed)
                    {
                        Rows(desk).First(r => r.Id == "typed").Type!("Red Banners");
                        Push(desk, "typed.ok");
                    }
                    else if (q.Choices.Count > 0) Pick(desk, Rows(desk).First(r => r.Id.StartsWith("choice.")).Id);
                    else break;
                }
                foreach (var order in Orders(desk))
                {
                    var copy = Persist.Deserialize(start);
                    var answer = Hierarchy.IssueOrder(copy, f.Id, Citizens.CleanOrder(order, ruler.Id));
                    seen[order["type"]!.GetValue<string>()] = $"{(answer.Ok ? "ok" : answer.Reason)} {Text(order)}";
                }
            }
        }
        Assert.DoesNotContain(seen.Values, a => a.StartsWith("unknown") || a.Contains("must be"));
        string[] core = ["retreat_army", "disband_army", "raise_army", "unit_order", "name_unit", "detach_unit", "appoint_office", "issue_edict", "set_budget", "set_pay", "set_recruitment", "recruit_official", "delegate", "sponsor_movement", "send_envoy", "gift", "send_spies"];
        Assert.All(core, t => Assert.True(seen.ContainsKey(t), $"no button made {t}: {string.Join(", ", seen.Keys)}"));
        string[] taken = ["disband_army", "raise_army", "unit_order", "name_unit", "issue_edict", "set_budget", "set_pay", "set_recruitment", "delegate", "sponsor_movement"];
        Assert.All(taken, t => Assert.StartsWith("ok", seen[t]));
    }

    [Fact]
    public void Somebody_with_no_say_gets_no_button_of_the_state()
    {
        var (w, f, _) = Empire();
        var recruit = f.Members.First(m => m.Rank != "ruler" && m.Office is null);
        recruit.Rank = "recruit";
        var desk = Open(w, f, recruit, DeskPage.Court);
        string[] may = [.. RealmOf(w, f, recruit).GetProperty("you").GetProperty("may").EnumerateArray().Select(x => x.GetString()!)];
        Assert.DoesNotContain("appoint_office", may);
        foreach (var tab in Enum.GetValues<CourtTab>())
        {
            Push(desk, $"tab.{tab}");
            Assert.DoesNotContain(Presses(desk), p => p.Id.StartsWith("appoint.") || p.Id.StartsWith("decree.") || p.Id.StartsWith("share.") || p.Id.StartsWith("pay.") || p.Id.StartsWith("grow.") || p.Id == "war");
        }
        desk.Turn(DeskPage.Command);
        Assert.DoesNotContain(Presses(desk), p => p.Id == "raise");
    }

    // ───────────── Marching ─────────────

    static (WarDesk Desk, ArmyView Army, StrategicView View) Marching(World w, Faction f, Member m, bool linked = true)
    {
        var desk = Open(w, f, m, DeskPage.Command);
        if (!linked) desk.Tell(desk.View, desk.You, null, null);
        var army = desk.View!.Armies.First(a => a.Faction == f.Id);
        desk.Click(army.MapX, army.MapY - desk.Armies().First(k => k.Armies.Contains(army)).Up / desk.Chart.Scale);
        Assert.NotEmpty(desk.ChosenArmies);
        return (desk, desk.View.Armies.First(a => a.Id == desk.ChosenArmies.First()), desk.View);
    }

    [Fact]
    public void A_right_click_marches_attacks_or_asks_for_war_first()
    {
        var (w, f, ruler) = Empire();
        var enemy = w.Factions.Values.First(x => x.Id != f.Id && !Sim.Allied(w, x.Id, f.Id) && !Sim.AtWar(w, x.Id, f.Id) && Sim.SitesOf(w, x).Count > 0);
        var (desk, army, view) = Marching(w, f, ruler);
        var own = view.Places.First(p => p.Owner == f.Id && p.Id != army.Site);
        Assert.StartsWith("Right click: march to", desk.Tip(own.MapX, own.MapY));
        desk.Command(own.MapX, own.MapY);
        Assert.Equal($"{{\"type\":\"march_army\",\"army\":{army.Id},\"to\":{own.Id}}}", Text(Assert.Single(Orders(desk))));

        var theirs = view.Places.First(p => p.Owner == enemy.Id);
        desk.Command(theirs.MapX, theirs.MapY);
        Assert.Contains("Declare war and march?", desk.Errand!.Asking!.Title);
        desk.Cancel();
        Assert.Empty(desk.Take());
        desk.Command(theirs.MapX, theirs.MapY);
        Pick(desk, "choice.0.");
        Assert.Equal([$"{{\"type\":\"declare_war\",\"faction\":{enemy.Id}}}", $"{{\"type\":\"march_army\",\"army\":{army.Id},\"to\":{theirs.Id}}}"], Orders(desk).Select(Text));

        // at war already: an attack, without a question
        var nations = view.Nations.Select(n => n.Id == enemy.Id ? n with { Standing = n.Standing with { Wars = [f.Id] } } : n).ToList();
        desk.Tell(view with { Nations = nations }, desk.You, null, desk.News);
        Assert.StartsWith("Right click: attack", desk.Tip(theirs.MapX, theirs.MapY));
        desk.Command(theirs.MapX, theirs.MapY);
        Assert.Equal("march_army", Assert.Single(Orders(desk))["type"]!.GetValue<string>());
    }

    [Fact]
    public void Without_the_client_the_games_own_connection_carries_the_orders()
    {
        var (w, f, ruler) = Empire();
        var (desk, army, view) = Marching(w, f, ruler, linked: false);
        var own = view.Places.First(p => p.Owner == f.Id && p.Id != army.Site);
        desk.Command(own.MapX, own.MapY);
        Assert.Equal(OrderForms.March(army.Id, own.Id), Assert.IsType<CitizenWish>(Assert.Single(desk.Take())).Request);
        Push(desk, "order.hold");
        Assert.Equal(OrderForms.Hold(army.Id), Assert.IsType<CitizenWish>(Assert.Single(desk.Take())).Request);
        Push(desk, "retreat");
        Assert.Equal(OrderForms.Retreat(army.Id), Assert.IsType<CitizenWish>(Assert.Single(desk.Take())).Request);
        Push(desk, "table");
        Push(desk, "tool.camp");
        desk.Click(own.MapX, own.MapY);
        Assert.Equal(OrderForms.Mark(army.Id, "camp", own.Id), Assert.IsType<CitizenWish>(Assert.Single(desk.Take())).Request);
        desk.Turn(DeskPage.Court);
        Assert.Contains(Rows(desk), r => r.Text.Contains(WarDesk.NeedsClient));
        Rows(desk).First(r => r.Id == "member").Type!("12");
        Push(desk, "court.fire");
        Assert.Equal(OrderForms.Fire(12), Assert.IsType<CitizenWish>(Assert.Single(desk.Take())).Request);
        desk.Turn(DeskPage.Realm);
        Assert.DoesNotContain(Rows(desk), r => r.Text.Contains(WarDesk.NeedsClient));
        Assert.True(desk.Columns()[0].Rows.Count > 1);
    }

    [Fact]
    public void An_army_that_is_gone_is_not_ordered_about()
    {
        var (w, f, ruler) = Empire();
        var (desk, army, view) = Marching(w, f, ruler);
        Pick(desk, Rows(desk).First(r => r.Id.StartsWith("unit.") && r.Kind == RowKind.Card).Id);
        Assert.NotEmpty(desk.ChosenUnits);
        w.Armies.Delete(army.Id);
        desk.Tell(StrategicHost.MakeView(w, Settings), desk.You, null, new DeskNews(Realm: RealmOf(w, f, ruler)));
        Assert.Empty(desk.ChosenArmies);
        Assert.Empty(desk.ChosenUnits);
        desk.Command(0.5, 0.5);
        Assert.Empty(desk.Take());
    }

    // ───────────── The war table ─────────────

    [Fact]
    public void Pieces_go_down_where_the_map_is_clicked_and_come_back_there()
    {
        var (w, f, ruler) = Empire();
        var (desk, army, _) = Marching(w, f, ruler);
        Push(desk, "table");
        Assert.Equal(army.Id, desk.TableArmy);
        void Lay()
        {
            foreach (var t in desk.Take().Cast<TableWish>()) WarTables.Edit(w, f, ruler, t.Army, t.Edit);
            desk.Tell(desk.View, desk.You, null, desk.News! with { Table = Json(WorldJson.Json(WarTables.View(w, f, army.Id))) });
        }
        Push(desk, "tool.fort");
        Push(desk, "side.enemy");
        Rows(desk).First(r => r.Id == "label").Type!("ridge");
        desk.Click(0.4, 0.6);
        Lay();
        var fort = Assert.Single(desk.Pieces());
        Assert.Equal(("fort", true, true, "ridge"), (fort.Kind, fort.Enemy, fort.Mine, fort.Label));
        Assert.Equal((0.4, 0.6), (Math.Round(fort.Points[0].X, 3), Math.Round(fort.Points[0].Y, 3)));

        Push(desk, "tool.march");
        desk.Click(0.4, 0.4);
        Push(desk, "line.end");
        Assert.Empty(desk.Take()); // one point is no line
        desk.Click(0.5, 0.4);
        Push(desk, "line.end");
        Lay();
        Assert.Equal(2, desk.Pieces().Count);

        Push(desk, "tool.march"); // the tool laid aside
        desk.Click(0.4, 0.6);
        Assert.True(desk.Pieces().Single(p => p.Kind == "fort").Chosen);
        Push(desk, "piece.move");
        desk.Click(0.45, 0.65);
        Lay();
        Assert.Equal(0.45, desk.Pieces().Single(p => p.Kind == "fort").Points[0].X, 3);
        Push(desk, "piece.remove");
        Lay();
        Assert.Equal("march", Assert.Single(desk.Pieces()).Kind);
        Assert.True(desk.Back());
        Assert.Null(desk.TableArmy);
    }

    // ───────────── Odd news ─────────────

    [Fact]
    public void No_view_no_nation_and_odd_answers_leave_gaps_and_no_exception()
    {
        var desk = new WarDesk();
        desk.Tell(null, null, null, null);
        foreach (var page in Enum.GetValues<DeskPage>())
        {
            desk.Turn(page);
            Assert.NotEmpty(Rows(desk));
            desk.Click(0.5, 0.5);
            desk.Command(0.5, 0.5);
            desk.Step(1);
            desk.ChooseNumber(1);
            Assert.Equal("", desk.Tip(0.5, 0.5));
        }

        var (w, f, ruler) = Empire();
        string[] odd = ["{}", "[]", "null", """{"you":7,"nation":"x","empire":[],"people":{},"armies":[null,3,{"id":"a"}],"places":[{}],"colonies":[{}],"abroad":[{},{"id":3,"people":[{},4]}],"proposals":[{}],"bands":[{}],"plot":{},"messengers":[1]}""",
            """{"you":{"may":[1,"raise_army","bribe"]},"nation":{},"empire":{"offices":[{},1],"edicts":[{}],"budget":4,"ledger":{"x":"y"}},"people":[{"id":1}],"armies":[{"id":1,"yours":true,"units":[{},{"id":2,"name":null}]}]}"""];
        foreach (string text in odd)
        {
            var strange = Open(w, f, ruler, DeskPage.Command, new DeskNews(Me: Json(text), Realm: Json(text), Table: Json(text)));
            foreach (var page in Enum.GetValues<DeskPage>())
            {
                strange.Turn(page);
                foreach (var tab in Enum.GetValues<CourtTab>())
                {
                    strange.Tabs().FirstOrDefault(t => t.Id == $"tab.{tab}")?.Run();
                    foreach (var row in Rows(strange).ToList()) row.Run?.Invoke();
                    Assert.NotEmpty(Rows(strange));
                }
            }
        }
    }

    [Fact]
    public void The_player_is_told_why_there_is_nothing_and_how_an_order_went()
    {
        var (w, f, ruler) = Empire();
        var desk = Open(w, f, ruler, DeskPage.Court, new DeskNews(Problem: "connect to the game server first"));
        Assert.Contains(Rows(desk), r => r.Text.Contains("connect to the game server first"));
        desk.Tell(desk.View, desk.You, null, desk.News! with { Serial = 1, Ok = false, Answer = "not enough gold" });
        Assert.Equal(("not enough gold", Tone.Bad), desk.Status);
        desk.Tell(desk.View, desk.You, null, desk.News! with { Serial = 2, Ok = true, Answer = "" });
        Assert.Equal(("The order is given.", Tone.Good), desk.Status);
        desk.Tell(desk.View, desk.You, new ReplyView(1, 5, false, "Refused: only the ruler writes law."), desk.News);
        Assert.Equal("Refused: only the ruler writes law.", desk.Status.Text);

        // a server that fell silent: the last news stays, and the foot says that it is old
        desk = Open(w, f, ruler, DeskPage.Command, new DeskNews(Realm: RealmOf(w, f, ruler), Problem: "the server does not answer"));
        Assert.Equal(("What you see is not new: the server does not answer.", Tone.Bad), desk.Status);
        Assert.Contains(Rows(desk), r => r.Id.StartsWith("army."));
    }

    [Fact]
    public void A_question_about_a_table_goes_with_its_army()
    {
        var (w, f, ruler) = Empire();
        var (desk, army, _) = Marching(w, f, ruler);
        Push(desk, "table");
        WarTables.Edit(w, f, ruler, army.Id, (JsonObject)JsonNode.Parse("""{"op":"add","kind":"camp","at":[5,5]}""")!);
        desk.Tell(desk.View, desk.You, null, desk.News! with { Table = Json(WorldJson.Json(WarTables.View(w, f, army.Id))) });
        Push(desk, "clear.go");
        Assert.NotNull(desk.Errand);
        w.Armies.Delete(army.Id);
        desk.Tell(StrategicHost.MakeView(w, Settings), desk.You, null, desk.News);
        Assert.Null(desk.Errand);
        Assert.Null(desk.TableArmy);
    }

    [Fact]
    public void A_double_click_is_one_order_until_it_is_answered()
    {
        var (w, f, ruler) = Empire();
        var (desk, _, _) = Marching(w, f, ruler);
        Push(desk, "retreat");
        Push(desk, "retreat");
        Assert.Single(Orders(desk));
        desk.Tell(desk.View, desk.You, null, desk.News! with { Serial = 1, Ok = true });
        Push(desk, "retreat");
        Assert.Single(Orders(desk));
    }

    [Fact]
    public void In_a_game_that_is_not_on_the_clients_server_the_games_own_connection_is_used()
    {
        var (w, f, ruler) = Empire();
        foreach (var news in new[] { new DeskNews(Problem: "the server does not answer"), new DeskNews(Me: Json("""{"player":{"online":false},"characters":[]}"""), Problem: "connect to the game server first") })
        {
            var desk = Open(w, f, ruler, DeskPage.Command, news);
            Pick(desk, Rows(desk).First(r => r.Id.StartsWith("army.")).Id);
            Push(desk, "retreat");
            Assert.IsType<CitizenWish>(Assert.Single(desk.Take()));
            Assert.Contains(Rows(desk), r => r.Text.Contains(news.Problem));
        }
    }

    [Fact]
    public void Characters_are_chosen_made_and_enter_nations()
    {
        var (w, _, _) = Empire();
        var desk = new WarDesk();
        var me = """{"season":{"n":2,"secondsLeft":864000},"player":{"online":true},"character":4,"most":8,"characters":[{"id":4,"name":"Ana","faction":null},{"id":5,"name":"Bo","faction":{"id":1,"name":"Red"},"rank":"recruit","title":null}]}""";
        desk.Tell(StrategicHost.MakeView(w, Settings), null, null, new DeskNews(Me: Json(me), Problem: "this character serves no nation"));
        desk.Turn(DeskPage.You);
        Push(desk, "play.5");
        Assert.Equal(new PlayWish(5, null, null), Assert.Single(desk.Take()));
        var open = OrdersPanel.Open(desk.View)[0];
        Push(desk, $"join.{open.Id}");
        Assert.Equal(new PlayWish(4, null, open.Id), Assert.Single(desk.Take()));
        Rows(desk).First(r => r.Id == "new.name").Type!(" 関羽 ");
        Push(desk, "new.make");
        Assert.Equal(new PlayWish(null, "関羽", null), Assert.Single(desk.Take()));
        Rows(desk).First(r => r.Id == "found.name").Type!("The Red Sun");
        Push(desk, "found.make");
        Assert.Equal(new CitizenWish(new(CitizenAct.Found, 0, "The Red Sun")), Assert.Single(desk.Take()));
        Push(desk, "new.make");
        Assert.Empty(desk.Take()); // no name
        desk.Tell(desk.View, null, null, null); // without the client the same nation is entered over the game's connection
        Push(desk, $"join.{open.Id}");
        Assert.Equal(new CitizenWish(new(CitizenAct.Enlist, open.Id)), Assert.Single(desk.Take()));
    }
}
