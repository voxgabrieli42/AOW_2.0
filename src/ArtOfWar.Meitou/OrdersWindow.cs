using System.Numerics;
using ArtOfWar.Core.Hosting;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The orders window, inside the game (docs/platform/MEITOU.md): the player's nation and rank, orders to their armies (march, attack, hold, retreat) and to the court,
/// and the war table. It holds no rule: each button makes the request <see cref="OrdersPanel"/> says (the words of <see cref="OrderForms"/>), sends it as a
/// <see cref="CitizenCommand"/> and shows the server's one-line answer (<see cref="ReplyView"/>); the full answer, with a table's pieces or the court's
/// people, comes among the player's messages, as it does for the console's <c>nation</c>. An overlay of the HUD, opened and shut by a key.
/// </summary>
internal sealed class OrdersWindow(string modId, Action<SimCommand> enqueue, Func<long> tick) : IUiExtension
{
    /// <summary>The key that opens and shuts it, which the Controls page may rebind.</summary>
    public const Key Opens = Key.Z;

    const float Width = 400, Row = 22;

    static readonly Vector4 Ink = new(0.95f, 0.9f, 0.78f, 1), Paper = new(0.1f, 0.08f, 0.06f, 0.92f), Plate = new(0.3f, 0.22f, 0.14f, 0.95f), Lit = new(0.5f, 0.36f, 0.2f, 1);

    readonly OrdersPanel _panel = new();
    StrategicView? _view;
    CitizensView? _citizens;
    int _seat;
    bool _open;
    string _plate = "", _button = "", _field = "";

    public string Id => $"{modId}.orders";

    /// <summary>
    /// What the game's frame tells it: the nations and who serves them, read from the snapshot on the host's thread, and the server's answer to this seat.
    /// </summary>
    public void Frame(ModFrame frame) => Show(frame.Snapshot.Extra<StrategicView>(), frame.Snapshot.Extra<CitizensView>(), frame.Snapshot.Viewer.SeatId);

    internal void Show(StrategicView? view, CitizensView? citizens, int seat)
    {
        (_view, _citizens, _seat) = (view, citizens, seat);
        _panel.Hear(citizens?.ReplyTo(seat));
    }

    public void Toggle(ModKeyContext _) => Toggle();

    internal void Toggle() => _open = !_open;

    internal string Status => _panel.Status;

    public void Register(UiRegistration registration)
    {
        _plate = registration.RegisterStyle("plate", new UiStyle { Background = Paper, Text = Ink });
        _button = registration.RegisterStyle("button", new UiStyle { Background = Plate, Text = Ink, Hover = Lit, Active = Lit, TextAlign = "Left" });
        _field = registration.RegisterStyle("field", new UiStyle { Background = new Vector4(0.18f, 0.14f, 0.1f, 1), Text = Ink });
        string act = registration.RegisterAction("act", Act);
        registration.Contribute(UiSlots.Overlay, _ => _open ? Build(act) : new UiNode($"{Id}.closed") { Visible = false });
    }

    // ───────────── What the buttons do ─────────────

    void Act(UiActionContext click)
    {
        string[] word = (click.Argument ?? "").Split(':', 2);
        string arg = word.Length > 1 ? word[1] : "";
        if (click.Kind == UiEventKind.Text) // a text box: what is typed is kept
        {
            switch (word[0])
            {
                case "member": _panel.Member = click.Text; break;
                case "word": _panel.Word = click.Text; break;
                case "piece": _panel.Piece = click.Text; break;
            }
            return;
        }
        var you = _citizens?.At(_seat);
        (CitizenRequest? Request, string? Error) ask = (null, null);
        switch (word[0])
        {
            case "close": _open = false; return;
            case "tab": _panel.Tab = Enum.Parse<OrdersTab>(arg); return;
            case "army": _panel.Army = int.Parse(arg); return;
            case "place": _panel.Place = int.Parse(arg); return;
            case "kind": _panel.Kind = OrderForms.Points[(Array.IndexOf(OrderForms.Points, _panel.Kind) + 1) % OrderForms.Points.Length]; return;
            case "join": ask = (new CitizenRequest(CitizenAct.Enlist, int.Parse(arg)), null); break;
            case "leave": ask = (new CitizenRequest(CitizenAct.Resign), null); break;
            case "court": ask = (OrderForms.Court(), null); break;
            case "march": ask = _panel.March(_view); break;
            case "attack": ask = _panel.Attack(_view, you); break;
            case "hold": ask = _panel.Hold(); break;
            case "retreat": ask = _panel.Retreat(); break;
            case "order": ask = _panel.Order(arg); break;
            case "table": ask = _panel.Table(arg); break;
        }
        if (ask.Request is null)
        {
            _panel.Sent = ask.Error ?? "";
            return;
        }
        enqueue(new CitizenCommand(ask.Request) { Tick = tick() });
        _panel.Sent = "Sent: waiting for the server's answer.";
    }

    // ───────────── What the window shows ─────────────

    UiNode Line(string id, string text, float scale = 1, float width = 0) => new($"{Id}.{id}", UiNodeKind.Label)
    {
        Text = text, TextScale = scale, Placement = new UiPlacement(width > 0 ? width : UiLength.Fill, Row * scale),
    };

    UiNode Button(string act, string id, string text, string argument, bool chosen = false, float width = 0) => new($"{Id}.{id}", UiNodeKind.Button)
    {
        Text = chosen ? $"> {text}" : text, Style = _button, Action = act, Argument = argument, Pickable = true,
        Placement = new UiPlacement(width > 0 ? width : UiLength.Fill, Row),
    };

    UiNode Field(string act, string id, string argument, string text, string hint, float width) => new($"{Id}.{id}", UiNodeKind.TextBox)
    {
        Text = text, Style = _field, Action = act, Argument = argument, MaxLength = 40, Tooltip = hint, Placement = new UiPlacement(width, Row),
    };

    UiNode Strip(string id, params UiNode[] nodes)
    {
        var strip = new UiNode($"{Id}.{id}") { Flow = UiFlow.Row, Gap = 4, Placement = new UiPlacement(UiLength.Fill, Row) };
        strip.Children.AddRange(nodes);
        return strip;
    }

    UiNode Build(string act)
    {
        var you = _citizens?.At(_seat);
        var root = new UiNode(Id)
        {
            Style = _plate, Flow = UiFlow.Column, Padding = 8, Gap = 4, Pickable = true,
            Placement = new UiPlacement(Width, 470, Right: 12f, Top: 90f),
        };
        root.Children.Add(Line("title", "Art of War: orders", 1.2f));
        root.Children.Add(Line("who", OrdersPanel.Who(_view, you)));
        root.Children.Add(Strip("tabs", [.. Enum.GetValues<OrdersTab>().Select(t => Button(act, $"tab.{t}", t.ToString(), $"tab:{t}", _panel.Tab == t, (Width - 16 - 12) / 4))]));
        if (_view is not null)
        {
            switch (_panel.Tab)
            {
                case OrdersTab.Nation: Nation(root, act, you); break;
                case OrdersTab.Army: Armies(root, act, you); break;
                case OrdersTab.Court: Court(root, act); break;
                case OrdersTab.Table: Table(root, act, you); break;
            }
        }
        root.Children.Add(Line("status", _panel.Status));
        root.Children.Add(Button(act, "close", "Close", "close"));
        return root;
    }

    void Nation(UiNode root, string act, CitizenView? you)
    {
        if (you is not null)
        {
            root.Children.Add(Line("rank", $"Rank: {you.Rank}. Members you may order are in the court list."));
            root.Children.Add(Button(act, "leave", "Leave this nation", "leave"));
            return;
        }
        root.Children.Add(Line("open", "Nations that take recruits:"));
        foreach (var n in OrdersPanel.Open(_view).Take(OrdersPanel.Shown)) root.Children.Add(Button(act, $"join.{n.Id}", $"Join {n.Name} ({n.Places} places)", $"join:{n.Id}"));
    }

    void Armies(UiNode root, string act, CitizenView? you)
    {
        var mine = OrdersPanel.Armies(_view, you);
        if (mine.Count == 0)
        {
            root.Children.Add(Line("none", you is null ? "Serve a nation first." : "Your nation has no army in the field."));
            return;
        }
        root.Children.Add(Line("armies", "Your armies:"));
        foreach (var a in mine.Take(OrdersPanel.Shown)) root.Children.Add(Button(act, $"army.{a.Id}", $"{a.Name}: {Math.Round(a.Troops)} troops, {a.Mission}", $"army:{a.Id}", _panel.Army == a.Id));
        var from = mine.FirstOrDefault(a => a.Id == _panel.Army);
        root.Children.Add(Line("places", "Send it to (the nearest places):"));
        foreach (var p in OrdersPanel.Targets(_view, from, you?.Nation)) root.Children.Add(Button(act, $"place.{p.Id}", $"{p.Name} ({_view!.Nation(p.Owner)?.Name ?? "nobody"})", $"place:{p.Id}", _panel.Place == p.Id));
        root.Children.Add(Strip("go", Button(act, "march", "March", "march", width: 92), Button(act, "attack", "Attack", "attack", width: 92), Button(act, "hold", "Hold", "hold", width: 92), Button(act, "retreat", "Retreat", "retreat", width: 92)));
    }

    void Court(UiNode root, string act)
    {
        root.Children.Add(Button(act, "list", "List the court", "court"));
        root.Children.Add(Strip("who", Line("n", "Member number", width: 150), Field(act, "member", "member", _panel.Member, "A number from the court list", 120)));
        root.Children.Add(Strip("what", Line("w", "Rank or job", width: 150), Field(act, "word", "word", _panel.Word, $"{string.Join(", ", OrderForms.Ranks)} | {string.Join(", ", ArtOfWar.Core.Hierarchy.Jobs)}", 120)));
        root.Children.Add(Strip("one", Button(act, "promote", "Promote", "order:promote", width: 120), Button(act, "demote", "Demote", "order:demote", width: 120), Button(act, "job", "Give job", "order:job", width: 120)));
        root.Children.Add(Strip("two", Button(act, "fire", "Dismiss", "order:fire", width: 120), Button(act, "jail", "Jail", "order:jail", width: 120), Button(act, "release", "Release", "order:release", width: 120)));
    }

    void Table(UiNode root, string act, CitizenView? you)
    {
        root.Children.Add(Line("at", you is null ? "Serve a nation first." : $"Army {(_panel.Army is int a ? a.ToString() : "-")}, place {(_panel.Place is int p ? p.ToString() : "-")} (choose them on Army)."));
        root.Children.Add(Strip("look", Button(act, "tables", "Tables", "table:list", width: 120), Button(act, "view", "This table", "table:view", width: 120), Button(act, "clear", "Clear mine", "table:clear", width: 120)));
        root.Children.Add(Strip("piece", Button(act, "kind", $"Piece: {_panel.Kind}", "kind", width: 150), Button(act, "mark", "Put on place", "table:mark", width: 150)));
        root.Children.Add(Strip("label", Line("l", "Label", width: 150), Field(act, "word", "word", _panel.Word, "At most 40 letters", 200)));
        root.Children.Add(Strip("number", Line("p", "Piece number", width: 150), Field(act, "piece", "piece", _panel.Piece, "A number from the table's list", 120)));
        root.Children.Add(Strip("edit", Button(act, "move", "Move", "table:move", width: 90), Button(act, "name", "Label", "table:label", width: 90), Button(act, "remove", "Remove", "table:remove", width: 90)));
    }
}
