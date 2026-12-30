using System.Text.Json;
using System.Text.Json.Nodes;
using static ArtOfWar.Core.Hosting.Desk.Told;

namespace ArtOfWar.Core.Hosting.Desk;

public sealed partial class WarDesk
{
    readonly SortedSet<int> _armies = [], _units = [];

    public IReadOnlyCollection<int> ChosenArmies => _armies;

    public IReadOnlyCollection<int> ChosenUnits => _units;

    IEnumerable<JsonElement> Mine => Realm.List("armies");

    JsonElement ArmyOf(int id) => Mine.FirstOrDefault(a => a.Id() == id);

    bool CanDeclare => _linked ? Can("declare_war") : You?.Rank == "ruler";

    // ───────────── Choosing ─────────────

    void ChooseNone()
    {
        _armies.Clear();
        _units.Clear();
    }

    void Choose(int army, bool more)
    {
        if (!more) _armies.Clear();
        if (!more || !_armies.Remove(army)) _armies.Add(army);
        _units.Clear();
    }

    /// <summary>
    /// The army a digit names in the list: 1 for the first.
    /// </summary>
    public void ChooseNumber(int number)
    {
        int[] all = Realm is not null ? [.. Mine.Select(a => a.Id())] : [.. OrdersPanel.Armies(View, You).Select(a => a.Id)];
        if (Page != DeskPage.Command || Errand is not null || number < 1 || number > all.Length) return;

        Choose(all[number - 1], false);
        if (View!.Armies.FirstOrDefault(a => a.Id == all[number - 1]) is { } a) Chart.Focus(a.MapX, a.MapY, Math.Max(Chart.Zoom, 3));
    }

    bool Commandable(int army) => Realm is not null ? ArmyOf(army).IsObject() : View!.Armies.Any(a => a.Id == army && a.Faction == Nation);

    void ClickCommand(double x, double y, bool more)
    {
        int[] here = ArmyAt(x, y) is { } mark ? [.. mark.Armies.Select(a => a.Id).Where(Commandable)] : [];
        if (here.Length > 0)
        {
            // several in one camp: each click takes the next
            int at = _armies.Count == 1 ? Array.IndexOf(here, _armies.Min) : -1;
            Choose(more ? here.FirstOrDefault(a => !_armies.Contains(a), here[0]) : here[(at + 1) % here.Length], more);
        }
        else if (!more) ChooseNone();
    }

    // ───────────── Marching ─────────────

    bool Hostile(PlaceView to) => to.Owner is int o && o != Nation && View!.Nation(o)?.Standing.Wars.Contains(Nation ?? -1) == true;

    /// <summary>
    /// The nation at peace whose land the place is: armies cross only free land and that of allies and enemies.
    /// </summary>
    NationView? Peaceful(PlaceView to) => Nation is int me && to.Owner is int o && o != me && View!.Nation(o) is { } n && !n.Standing.Wars.Contains(me) && !n.Standing.Allies.Contains(me) ? n : null;

    /// <summary>
    /// The right button at a point of the map: the chosen armies go there, or attack.
    /// </summary>
    public void Command(double x, double y)
    {
        if (Page != DeskPage.Command || Errand is not null || _table is not null || _armies.Count == 0 || Meant(x, y) is not { } to) return;

        var orders = _armies.Where(a => Realm is not null ? ArmyOf(a).Is("yours") && ArmyOf(a).Whole("site") != to.Id : View!.Armies.Any(v => v.Id == a && v.Site != to.Id))
            .Select(a => Order("march_army", ("army", a), ("to", to.Id))).ToList();
        if (orders.Count == 0)
        {
            Say("None of the chosen armies is yours to send there.", false);
            return;
        }
        if (Peaceful(to) is not { } other) Send(orders);
        else if (!CanDeclare) Say($"You are at peace with {other.Name}, and only the ruler declares war.", false);
        else Start(Order("declare_war", ("faction", other.Id)), [Sure($"You are at peace with {other.Name}. Declare war and march?", "Yes: war")], orders);
    }

    // ───────────── The side ─────────────

    Column CommandSide()
    {
        if (_table is not null) return TableSide();
        if (!_linked) return new("side", "军", "Command", 1, PlainCommand());
        if (Closed() is { } closed) return new("side", "军", "Command", 1, [closed]);

        var rows = new List<Row>();
        var all = Mine.ToList();
        rows.Add(Head("count", $"Armies {all.Count(a => !a.Is("detached"))} of {Realm.At("nation").Num("maxArmies")}"));
        var top = new List<Press>();
        if (Can("raise_army")) top.Add(new("raise", "Raise an army", Raise));
        if (all.Count(a => a.Is("yours")) > 1) top.Add(new("all", "Choose all", () => { ChooseNone(); _armies.UnionWith(Mine.Where(a => a.Is("yours")).Select(a => a.Id())); }));
        if (top.Count > 0) rows.Add(Buttons("top", top));
        if (all.Count == 0) rows.Add(Text("none", "You have no army in the field. Raise one from a garrison.", Tone.Mute));
        rows.AddRange(all.Select((a, i) => ArmyRow(a, i + 1)));

        if (_armies.Count == 0 && all.Count > 0) rows.Add(Text("how", "Click one of your armies, on the map or here. Then right-click a place to march there, or to attack it if you are at war. Shift-click chooses several.", Tone.Mute));
        else if (_armies.Count > 1) Group(rows);
        else if (_armies.Count == 1) One(rows, ArmyOf(_armies.Min));
        return new("side", "军", "Command", 1, rows);
    }

    static string SizeOf(JsonElement a) => Words.Name(a.Str("type"));

    static string TitleOf(JsonElement a) => a.Has("name") ? a.Str("name") : SizeOf(a) + (a.Is("detached") ? " (detached)" : "");

    string Doing(JsonElement a)
    {
        string mission = a.Str("mission"), at = PlaceName(a.Whole("site"));
        return mission == "idle" || a.Whole("target") is not int to || to < 0 ? $"at {at}" : $"{Words.Name(mission)} · {at}{(to != a.Whole("site") ? $" to {PlaceName(to)}" : "")}";
    }

    Row ArmyRow(JsonElement a, int number)
    {
        int id = a.Id();
        string general = a.At("general").Str("name");
        return new Row($"army.{id}", RowKind.Card, $"{number}. {TitleOf(a)}")
        {
            Value = N(a.Num("troops")), More = $"{Doing(a)} · {(general.Length > 0 ? general : "no general")}{(a.Is("yours") ? "" : " · not yours to command")}", Chosen = _armies.Contains(id),
            MoreTone = a.Str("mission") is "siege" or "attack" ? Tone.Bad : Tone.Mute, Run = () =>
            {
                Choose(id, More);
                if (!More && View!.Armies.FirstOrDefault(v => v.Id == id) is { } v) Chart.Focus(v.MapX, v.MapY, Math.Max(Chart.Zoom, 3));
            },
        };
    }

    /// <summary>
    /// Whether Shift is held, which adds to what is chosen.
    /// </summary>
    public bool More { get; set; }

    void Raise()
    {
        bool self = Realm.At("nation").Is("inPerson");
        int? capital = Realm.At("nation").Whole("capital");
        double guard = Realm.At("empire").Amount("guard");
        Question General(JsonObject draft)
        {
            var taken = Mine.Select(a => a.At("general").Id()).ToHashSet();
            var choices = new List<Choice> { new("The best one available") };
            foreach (var p in People)
            {
                bool ruler = p.Str("rank") == "ruler";
                if (p.Is("child") || p.Has("jailed") || p.Is("away") || taken.Contains(p.Id()) || p.Str("rank") is "recruit" or "member" || ruler && !self) continue;
                choices.Add(new(p.Str("name"), ruler ? $"In person{(Drafted(draft, "from") == capital && guard >= 2 ? ", with the capital army" : "")}" : Line(p), p.Id()));
            }
            return new("Who leads it?", "general", choices);
        }
        Start(Order("raise_army", ("on", true)),
        [
            Where("from", "Where do you raise the army?", p => p.Num("garrison") >= 7, p => $"garrison {N(p.Num("garrison"))}"),
            Count("amount", "How many soldiers? They cost 2 cats each.", [5, 10, 15, 25, 35, 50, 75, 100, 150, 200, 300, 500, 1000],
                d => (int)(Realm.List("places").FirstOrDefault(p => p.Id() == Drafted(d, "from")).Num("garrison") * 0.8)),
            General,
        ]);
    }

    void Group(List<Row> rows)
    {
        var chosen = _armies.Select(ArmyOf).ToList();
        var yours = chosen.Where(a => a.Is("yours")).ToList();
        rows.Add(Head("group", $"{chosen.Count} armies · {N(chosen.Sum(a => a.Num("troops")))} troops"));
        rows.Add(Text("group.how", "Right-click a place and all of them march there.", Tone.Mute));
        if (yours.Count == 0) return;

        var l = new List<Press> { new("back.all", "All retreat", () => Send([.. yours.Select(a => Order("retreat_army", ("army", a.Id())))])) };
        if (yours.Count == chosen.Count && chosen.Select(a => a.Whole("site")).Distinct().Count() == 1 && chosen.Count <= 8)
        {
            int first = _armies.Min;
            l.Add(new("join.all", "Join into one", () => Send([.. _armies.Where(a => a != first).Select(a => Order("join_armies", ("army", first), ("with", a)))])));
        }
        rows.Add(Buttons("group.do", l));
        UnitOrders(rows, "Order for all their units", yours);
    }

    void One(List<Row> rows, JsonElement a)
    {
        int army = a.Id();
        bool mine = a.Is("yours");
        var general = a.At("general");
        rows.Add(Head("one", $"{TitleOf(a)} · {N(a.Num("troops"))}"));
        rows.Add(Fact("one.general", general.IsObject() ? general.Str("title") : "General", general.IsObject() ? general.Str("name") : "nobody leads it", Tone.Gold));
        if (a.Num("elite") > 0) rows.Add(Fact("one.elite", "Of the capital army", N(a.Num("elite"))));
        if (a.At("coming").IsObject()) rows.Add(Text("one.coming", $"{a.At("coming").Str("name")} arrives in {a.At("coming").Num("days")} days.", Tone.Gold));
        rows.Add(Fact("one.morale", "Morale", $"{a.Num("morale")}", Mood(a.Num("morale")), a.Num("morale") / 100.0));
        rows.Add(Fact("one.supply", "Food", $"{a.Num("supply")} days", Mood(a.Num("supply") * 5), a.Num("supply") / 20.0));
        if (mine)
        {
            var l = new List<Press>
            {
                new("retreat", "Retreat", () => Send(Order("retreat_army", ("army", army)))),
                new("disband", "Disband", () => Start(Order("disband_army", ("army", army)), [Sure("Disband this army? At home the soldiers go back to the garrison; abroad they are lost.", "Yes, disband it")])),
            };
            if (Can("send_commander")) l.Add(new("commander", "Commander", () => Start(Order("send_commander", ("army", army)), [Who("member", "Who goes to take command?", p => p.Str("office") is "field_commander" or "cavalry_general")])));
            l.Add(new("table", "War table", () => OpenTable(army)));
            rows.Add(Buttons("one.do", l));
        }
        else rows.Add(Buttons("one.do", new Press("table", "War table", () => OpenTable(army))));

        var units = a.List("units").ToList();
        bool join = !mine && Can("serve_unit");
        rows.Add(Head("units", $"Units · {units.Count}"));
        rows.AddRange(units.Select(u => UnitRow(u, mine, join)));
        if (join) Join(rows, army);
        if (!mine) return;

        UnitOrders(rows, _units.Count == 0 ? "Order for the whole army" : "Order for the chosen units", [a]);
        if (_units.Count == 1 && units.FirstOrDefault(u => u.Id() == _units.Min) is { ValueKind: JsonValueKind.Object } unit) OneUnit(rows, army, unit);
        else if (_units.Count == 2)
        {
            rows.Add(Buttons("units.two", new Press("merge", "Join the two units", () => Send(Order("merge_units", ("army", army), ("unit", _units.Min), ("with", _units.Max))))));
        }
        else if (_units.Count == 0) rows.Add(Text("units.how", "Choose one unit to name it, split it, send it off alone or give it a leader.", Tone.Mute));
    }

    static string UnitName(JsonElement u) => (u.Str("name").All(char.IsAsciiDigit) ? $"{SizeOf(u)} {u.Str("name")}" : u.Str("name")) + (u.Is("special") ? " *" : "");

    Row UnitRow(JsonElement u, bool mine, bool join)
    {
        int id = u.Id();
        var leader = u.At("leader");
        string order = u.Str("order");
        return new Row($"unit.{id}", RowKind.Card, UnitName(u))
        {
            Value = $"{N(u.Num("troops"))} · {Words.Of(Words.UnitOrders, order)}", Chosen = _units.Contains(id), Tone = u.Is("special") ? Tone.Gold : Tone.Plain,
            More = string.Join(" · ", new[] { $"{leader.Str("title")} {leader.Str("name")}".Trim(), u.Is("panic") ? "in panic" : "" }.Concat(u.List("men").Select(m => m.Str("name"))).Where(s => s.Length > 0)),
            Run = mine ? () => { if (!_units.Remove(id)) _units.Add(id); } : join ? () => { bool was = _units.Contains(id); _units.Clear(); if (!was) _units.Add(id); } : null,
        };
    }

    /// <summary>
    /// A soldier picks where to serve.
    /// </summary>
    void Join(List<Row> rows, int army)
    {
        var post = Realm.At("you").At("post");
        string place = post.Str("as");
        var l = new List<Press>();
        if (place is not ("leader" or "general"))
        {
            l.Add(new("serve", _units.Count == 0 ? "Join this army" : "Join this unit", () => Send(_units.Count == 0 ? Order("serve_unit", ("army", army)) : Order("serve_unit", ("army", army), ("unit", _units.Min)))));
        }
        if (place == "soldier" && post.Num("army") == army) l.Add(new("serve.off", "Leave my unit", () => Send(Order("serve_unit", ("on", false)))));
        if (l.Count > 0) rows.Add(Buttons("serve.do", l));
    }

    void UnitOrders(List<Row> rows, string title, IReadOnlyList<JsonElement> armies)
    {
        var told = armies.SelectMany(a => a.List("units")).Where(u => _units.Count == 0 || _units.Contains(u.Id())).Select(u => u.Str("order")).ToList();
        rows.Add(Head("orders", title));
        rows.Add(OrderBar(k => told.Count > 0 && told.All(o => o == k), k => Send([.. armies.SelectMany(a => _units.Count == 0
            ? [Order("unit_order", ("army", a.Id()), ("order", k))]
            : a.List("units").Where(u => _units.Contains(u.Id())).Select(u => Order("unit_order", ("army", a.Id()), ("unit", u.Id()), ("order", k))))])));
    }

    static Row OrderBar(Func<string, bool> now, Action<string> give) =>
        new("orders.bar", RowKind.Presses) { Across = 4, Presses = [.. Words.UnitOrders.Select(o => new Press($"order.{o.Key}", o.Name, () => give(o.Key), now(o.Key), o.More))] };

    void OneUnit(List<Row> rows, int army, JsonElement u)
    {
        int unit = u.Id(), troops = u.Num("troops");
        bool special = u.Is("special");
        JsonObject With(string type, params (string, object?)[] more) => Order(type, [("army", army), ("unit", unit), .. more]);
        rows.Add(new Row("unit.do", RowKind.Presses)
        {
            Across = 3,
            Presses =
            [
                new("unit.name", "Name", () => Start(With("name_unit"), [Typed("name", "What is this unit called?")])),
                new("unit.leader", "Leader", () => Start(With("lead_unit"), [Who("member", "Who leads this unit?", Serves)])),
                new("unit.add", "Add someone", () => Start(With("serve_unit"), [Who("member", "Who serves in this unit?", Serves)])),
                new("unit.detach", "Detach", () => Send(With("detach_unit"))),
                new("unit.split", "Split", () => Start(With("split_unit"), [Count("amount", "How many go into the new unit?", [2, 3, 4, 5, 8, 10, 15, 25, 35, 50, 75, 100, 150], _ => troops - 2)])),
                new("unit.special", special ? "Regulars" : "Special forces", () => Send(With("special_unit", ("on", !special)))),
            ],
        });
    }

    // ───────────── Without the client ─────────────

    /// <summary>
    /// What the game's own connection can do for an army: march, attack, hold, retreat, an order to all its units, and pieces on its table.
    /// </summary>
    List<Row> PlainCommand()
    {
        var rows = new List<Row>();
        var mine = OrdersPanel.Armies(View, You);
        if (You is null) rows.Add(Text("none", "Serve a nation first: the You page lists those that take recruits.", Tone.Mute));
        else if (mine.Count == 0) rows.Add(Text("none", "Your nation has no army in the field.", Tone.Mute));
        rows.AddRange(mine.Select((a, i) => new Row($"army.{a.Id}", RowKind.Card, $"{i + 1}. {a.Name}")
        {
            Value = N(a.Troops), More = $"{Words.Name(a.Mission)} · {PlaceName(a.Site)}", Chosen = _armies.Contains(a.Id), Run = () => { Choose(a.Id, More); if (!More) Chart.Focus(a.MapX, a.MapY, Math.Max(Chart.Zoom, 3)); },
        }));
        if (_armies.Count > 0)
        {
            rows.Add(Text("how", "Right-click a place to march there, or to attack it if you are at war.", Tone.Mute));
            rows.Add(Buttons("one.do", new("retreat", "Retreat", () => Send([.. _armies.Select(a => Order("retreat_army", ("army", a)))])), new("table", "War table", () => OpenTable(_armies.Min))));
            rows.Add(Head("orders", "Order for all their units"));
            rows.Add(OrderBar(_ => false, k => Send([.. _armies.Select(a => Order("unit_order", ("army", a), ("order", k)))])));
        }
        rows.Add(Text("client", $"Units, commanders and new armies: {NeedsClient}", Tone.Mute));
        return rows;
    }
}
