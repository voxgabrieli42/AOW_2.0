using System.Globalization;
using System.Numerics;
using ArtOfWar.Bridge;
using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The Art of War menu inside the game (docs/platform/MEITOU.md): <see cref="WarDesk"/> drawn with the game's own interface, in the look of the desktop client. It
/// opens and shuts with F1 (Ctrl+F1 is the game's tutorials), and in the classic HUD with the button where the tutorials' was. What the desk wishes goes to the map API over <see cref="PlayerLink"/>, or as a
/// <see cref="CitizenCommand"/> over the game's own connection. All of it happens on the host's thread.
/// </summary>
internal sealed partial class ArtWindow(string modId, string folder, Action<SimCommand> enqueue, Func<long> tick, PlayerLink? link) : IUiExtension
{
    /// <summary>The window's size at a unit of 1, which a screen 720 pixels high has, and its parts'.</summary>
    const float Wide = 1200, High = 672, Bar = 48, SlipsWide = 108, Foot = 28, Side = 336;

    /// <summary>The widest a click may wander, in units, before it drags the map.</summary>
    const float Still = 5;

    readonly PlayerLink? _link = link;
    readonly WarDesk _desk = new();
    readonly Dictionary<string, Action> _presses = [];
    readonly Dictionary<string, Action<string>> _typed = [];
    Theme _look = null!;
    string _act = "";
    bool _open, _held, _dragged;
    int _change;
    object? _drawnOf;
    UiNode? _drawn;
    (float X, float Y) _map;

    public string Id => $"{modId}.window";

    internal WarDesk Desk => _desk;

    internal bool IsOpen => _open;

    /// <summary>
    /// What the game's frame tells it: the nations and who serves them, read from the snapshot on the host's thread, and the server's answer to this seat.
    /// </summary>
    public void Frame(ModFrame frame)
    {
        _desk.More = frame.Shift;
        Show(frame.Snapshot.Extra<StrategicView>(), frame.Snapshot.Extra<CitizensView>(), frame.Snapshot.Viewer.SeatId);
    }

    internal void Show(StrategicView? view, CitizensView? citizens, int seat)
    {
        Post();
        if (!_open) return;

        var (you, reply, news) = (citizens?.At(seat), citizens?.ReplyTo(seat), _link?.News);
        if (!ReferenceEquals(view, _desk.View) || !Equals(you, _desk.You) || !Equals(reply, _reply) || !ReferenceEquals(news, _news))
        {
            (_reply, _news) = (reply, news);
            _desk.Tell(view, you, reply, news);
            _change++;
        }
        Send();
    }

    ReplyView? _reply;
    DeskNews? _news;

    void Send()
    {
        _link?.Watch(_open, _desk.TableArmy);
        foreach (var wish in _desk.Take())
        {
            if (wish is CitizenWish citizen) _post.Enqueue(citizen.Request);
            else _link?.Send(wish);
        }
        Post();
    }

    /// <summary>
    /// Requests over the game's own connection, a few at a time: the server takes no more than three of a player in a tick and drops the rest.
    /// </summary>
    void Post()
    {
        long now = Environment.TickCount64;
        if (now - _posted >= 150) (_posted, _together) = (now, 0);
        for (; _together < 2 && _post.TryDequeue(out var request); _together++) enqueue(new CitizenCommand(request) { Tick = tick() });
    }

    readonly Queue<CitizenRequest> _post = [];
    long _posted;
    int _together;

    public void Toggle(ModKeyContext _) => Toggle();

    internal void Toggle()
    {
        _open = !_open;
        _change++;
        _link?.Watch(_open, _desk.TableArmy);
    }

    /// <summary>
    /// Opens the menu on the armies, each with its war table: what the headquarters tent's button does.
    /// </summary>
    internal void OpenWarTables()
    {
        _desk.Turn(DeskPage.Command);
        if (!_open) Toggle();
        else _change++;
    }

    /// <summary>The classic HUD's button that opens Kenshi's tutorials ("HLP").</summary>
    internal const string HelpButton = "ShortcutHelpButton";

    public void Register(UiRegistration registration)
    {
        _look = new Theme(registration, folder);
        _act = registration.RegisterAction("act", Act);
        registration.Contribute(UiSlots.Overlay, Draw);
        registration.AddKeyInput(input => Key(input.Key, input.Ctrl, input.Alt));
        // The classic HUD has a button for the tutorials: it says AOW instead, and a button of ours over it opens the menu. Meitou's own HUD (the
        // default) has no such button.
        registration.AddScreenOverrides(UiScreens.Hud, HelpButton, _ => new UiWidgetOverride { Caption = "AOW" });
        registration.AddScreenControls(UiScreens.Hud, HelpButton, UiAnchorPlacement.Inside, _ => new UiNode($"{Id}.hud", UiNodeKind.Button)
        {
            Placement = UiPlacement.Fill, Style = _look.Hit, Action = _act, Argument = "hud", Pickable = true, Tooltip = "Art of War (F1)",
        });
    }

    // ───────────── What the player does ─────────────

    /// <summary>
    /// A key while no text box has them: true when it is the window's, and the game does not get it.
    /// </summary>
    internal bool Key(Key key, bool ctrl, bool alt)
    {
        if (ctrl || alt) return false;
        if (key == Meitou.Game.Host.Input.Key.F1)
        {
            Toggle();
            return true;
        }
        if (!_open) return false;

        switch (key)
        {
            case Meitou.Game.Host.Input.Key.Escape:
                if (!_desk.Back()) Toggle();
                break;
            case Meitou.Game.Host.Input.Key.Tab: _desk.Turn((DeskPage)(((int)_desk.Page + 1) % Enum.GetValues<DeskPage>().Length)); break;
            case Meitou.Game.Host.Input.Key.F when _desk.ShowsMap: _desk.Chart.Fit(); break;
            case Meitou.Game.Host.Input.Key.Equal or Meitou.Game.Host.Input.Key.KeypadAdd when _desk.ShowsMap: Zoom(1); break;
            case Meitou.Game.Host.Input.Key.Minus or Meitou.Game.Host.Input.Key.KeypadSubtract when _desk.ShowsMap: Zoom(-1); break;
            case Meitou.Game.Host.Input.Key.J when _desk.Page == DeskPage.Map: _desk.Step(1); break;
            case Meitou.Game.Host.Input.Key.K when _desk.Page == DeskPage.Map: _desk.Step(-1); break;
            case >= Meitou.Game.Host.Input.Key.D1 and <= Meitou.Game.Host.Input.Key.D9 when _desk.Page == DeskPage.Command: _desk.ChooseNumber(key - Meitou.Game.Host.Input.Key.D0); break;
            default: return false;
        }
        _change++;
        return true;
    }

    void Zoom(double steps) => _desk.Chart.Wheel(_desk.Chart.Width / 2, _desk.Chart.Height / 2, steps);

    void Act(UiActionContext click)
    {
        _change++;
        if (click.Argument == "hud")
        {
            if (click.Kind is UiEventKind.Press or UiEventKind.Submit) Toggle();
            return;
        }
        if (click.Argument == "map")
        {
            OnMap(click);
            return;
        }
        if (click.Kind == UiEventKind.Text)
        {
            if (_typed.TryGetValue(click.Argument, out var type)) type(click.Text);
        }
        else if (click.Kind is UiEventKind.Press or UiEventKind.Submit && _presses.TryGetValue(click.Argument, out var press)) press();
        Send();
    }

    void OnMap(UiActionContext at)
    {
        double sx = at.Position.X - _map.X, sy = at.Position.Y - _map.Y;
        var (x, y) = _desk.Chart.ToMap(sx, sy);
        switch (at.Kind)
        {
            case UiEventKind.Press when at.Button == MouseButton.Right: _desk.Command(x, y); break;
            case UiEventKind.Press when at.Button == MouseButton.Left: (_held, _dragged) = (true, false); break;
            case UiEventKind.Drag or UiEventKind.Release when !_held: break; // it began on a button that stands on the map
            case UiEventKind.Drag:
                if (!_dragged && Vector2.Distance(at.Start, at.Position) < Still * _desk.Unit) break;
                var by = _dragged ? at.Delta : at.Position - at.Start; // what it wandered before it was a drag counts too
                _dragged = true;
                _desk.Chart.Drag(by.X, by.Y);
                break;
            case UiEventKind.Release:
                _held = false;
                if (!_dragged) _desk.Click(x, y, _desk.More);
                break;
            case UiEventKind.Wheel: _desk.Chart.Wheel(sx, sy, at.Wheel); break;
        }
        Send();
    }

    // ───────────── The frame ─────────────

    UiNode Draw(UiFrameContext frame)
    {
        if (!_open) return new UiNode(Id) { Visible = false };

        // the game lays its interface out many times a second; the window is made anew only when something changed
        var of = (_change, frame.Viewport.Width, frame.Viewport.Height, _link?.Picture);
        if (_drawn is not null && of.Equals(_drawnOf)) return _drawn;

        _presses.Clear();
        _typed.Clear();
        (_drawnOf, _drawn) = (of, new Painter(this, frame).Window());
        return _drawn;
    }

    /// <summary>
    /// One drawing of the window.
    /// </summary>
    sealed partial class Painter
    {
        readonly ArtWindow _own;
        readonly WarDesk _desk;
        readonly Theme _look;
        readonly UiFrameContext _frame;
        readonly float _u;
        readonly bool _measured;

        public Painter(ArtWindow own, UiFrameContext frame)
        {
            (_own, _desk, _look, _frame) = (own, own._desk, own._look, frame);
            _u = Math.Max(0.6f, Math.Min((frame.Viewport.Height - 16) / High, (frame.Viewport.Width - 16) / Wide));
            _desk.Unit = _u;
            _measured = frame.Measure("Mm").X > 0;
        }

        // ───────────── Pieces ─────────────

        string Name(string id) => $"{_own.Id}.{id}";

        static UiPlacement At(float x, float y, float w, float h) => new(w, h, x, y);

        /// <summary>Text at 1 is the size the desktop client's body text has.</summary>
        float Size(float size) => Math.Clamp(size * _u, 0.1f, 8);

        float WidthOf(string text, float size) => _measured ? _frame.Measure(text, scale: Size(size)).X : text.Sum(c => c > 0x2e80 ? 15f : 7.4f) * size * _u;

        static float LineOf(float size) => 18 * size;

        /// <summary>
        /// The text in lines no wider than <paramref name="width"/> pixels; a word wider than that is broken.
        /// </summary>
        List<string> Wrap(string text, float width, float size, int most = 12)
        {
            var lines = new List<string>();
            string line = "";
            foreach (string word in text.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
            {
                string longer = line.Length == 0 ? word : $"{line} {word}";
                if (WidthOf(longer, size) <= width)
                {
                    line = longer;
                    continue;
                }
                if (line.Length > 0) lines.Add(line);
                line = word;
                while (line.Length > 1 && WidthOf(line, size) > width)
                {
                    int fits = line.Length - 1;
                    while (fits > 1 && WidthOf(line[..fits], size) > width) fits--;
                    if (char.IsHighSurrogate(line[fits - 1]) && fits < line.Length) fits += fits > 1 ? -1 : 1;
                    lines.Add(line[..fits]);
                    line = line[fits..];
                }
            }
            if (line.Length > 0) lines.Add(line);
            if (lines.Count <= most) return lines;

            return [.. lines.Take(most - 1), Cut(string.Join(' ', lines.Skip(most - 1)), width, size)];
        }

        /// <summary>
        /// The text on one line, its end cut off when it is too long.
        /// </summary>
        string Cut(string text, float width, float size)
        {
            if (WidthOf(text, size) <= width) return text;

            int keep = text.Length;
            while (keep > 0 && WidthOf(text[..keep] + "...", size) > width) keep--;
            if (keep > 0 && char.IsHighSurrogate(text[keep - 1])) keep--;
            return text[..keep].TrimEnd() + "...";
        }

        UiNode Text(string id, string text, UiPlacement at, float size, Vector4 ink, string? style = null, string tip = "") =>
            new(Name(id), UiNodeKind.Label) { Text = text, Placement = at, TextScale = Size(size), TextColour = ink, Style = style ?? _look.Clear, Tooltip = tip, Pickable = tip.Length > 0 };

        UiNode Picture(string id, string file, UiPlacement at, Vector4? tint = null, float opacity = 1) => new(Name(id), UiNodeKind.Image) { Image = file, Placement = at, Tint = tint, Opacity = opacity };

        UiNode Box(string id, string style, UiPlacement at, params ReadOnlySpan<UiNode> inside)
        {
            var box = new UiNode(Name(id)) { Style = style, Placement = at };
            foreach (var node in inside) box.Children.Add(node);
            return box;
        }

        string Does(string id, Action run)
        {
            _own._presses[id] = run;
            return id;
        }

        /// <summary>
        /// A button: its edge of bronze or gold, and the face that is pressed.
        /// </summary>
        UiNode Button(string id, Press press, UiPlacement at, float width)
        {
            string argument = Does(id, press.Run);
            return Box($"{id}.edge", press.Main ? _look.Frame : _look.Edge, at, new UiNode(Name(id), UiNodeKind.Button)
            {
                Placement = new(new(-2, 1), new(-2, 1), 1, 1), Style = press.Main ? _look.ButtonMain : _look.Button, Text = Cut(press.Text, width - 8 * _u, 0.92f), TextScale = Size(0.92f),
                Action = _own._act, Argument = argument, Tooltip = press.Hint,
            });
        }

        // ───────────── The window ─────────────

        public UiNode Window()
        {
            float w = Wide * _u, h = High * _u, u = _u;
            var body = Box("body", _look.Sheet, At(SlipsWide * u, Bar * u, w - 2 - SlipsWide * u, h - 2 - (Bar + Foot) * u));
            body.Children.Add(Picture("paper", _look.Picture("paper"), UiPlacement.Fill));
            float bw = w - 2 - SlipsWide * u, bh = h - 2 - (Bar + Foot) * u;
            var columns = _desk.Columns();
            if (_desk.ShowsMap && _desk.View is not null)
            {
                float mw = bw - Side * u;
                body.Children.Add(Map(mw, bh, (_frame.Viewport.X + (_frame.Viewport.Width - w) / 2 + 1 + SlipsWide * u, _frame.Viewport.Y + (_frame.Viewport.Height - h) / 2 + 1 + Bar * u)));
                body.Children.Add(Column(columns[0], mw + 6 * u, 8 * u, Side * u - 14 * u, bh - 16 * u));
            }
            else Columns(body, columns, bw, bh);

            var (said, tone) = _desk.Status;
            var foot = Box("foot", _look.Wood, At(0, h - 2 - Foot * u, w - 2, Foot * u),
                Text("status", Cut(said, w - 330 * u, 0.95f), At(14 * u, 5 * u, w - 330 * u, 20 * u), 0.95f, tone switch { Tone.Good => Theme.GoldLight, Tone.Bad => new Vector4(0.95f, 0.5f, 0.4f, 1), _ => Theme.Light }, tip: said),
                Text("keys", _desk.ShowsMap ? "F1 closes  ·  Tab next page  ·  F whole map" : "F1 closes  ·  Tab next page", At(w - 316 * u, 6 * u, 300 * u, 20 * u), 0.8f, Theme.Bronze, _look.Right));

            var inner = Box("inner", _look.Dark, new(new(-2, 1), new(-2, 1), 1, 1), TitleBar(w - 2), Slips(h - 2), body, foot);
            return new UiNode(Name("frame")) { Style = _look.Frame, Placement = At((_frame.Viewport.Width - w) / 2, (_frame.Viewport.Height - h) / 2, w, h), Children = { inner } };
        }

        UiNode TitleBar(float w)
        {
            float u = _u;
            var bar = Box("bar", _look.Dark, At(0, 0, w, Bar * u), Picture("bar.back", _look.Picture("bar"), UiPlacement.Fill), Picture("seal", _look.Picture("seal"), At(12 * u, 3 * u, 34 * u, 34 * u)),
                Picture("title", _look.Picture("title"), At(56 * u, 4 * u, 235 * u, 32 * u)));
            const float Tile = 240;
            for (float x = 0; x < w; x += Tile * u) bar.Children.Add(Picture($"meander.{(int)(x / u)}", _look.Picture("meander"), At(x, (Bar - 9) * u, Tile * u, 9 * u), opacity: 0.75f));
            string nation = _desk.View?.Nation(_desk.Nation)?.Name is { } n ? $"{n}  ·  " : "";
            bar.Children.Add(Text("day", nation + _desk.Title, At(w - 500 * u, 11 * u, 440 * u, 20 * u), 1, Theme.Light, _look.Right));
            bar.Children.Add(new UiNode(Name("close"), UiNodeKind.Button) { Text = "X", TextScale = Size(1.1f), Style = _look.Close, Placement = At(w - 46 * u, 0, 46 * u, (Bar - 10) * u), Action = _own._act, Argument = Does("close", _own.Toggle), Tooltip = "Close (F1)" });
            return bar;
        }

        UiNode Slips(float h)
        {
            float u = _u;
            var slips = Box("slips", _look.Wood, At(0, Bar * u, SlipsWide * u, h - (Bar + Foot) * u));
            float y = 12 * u;
            foreach (var page in Enum.GetValues<DeskPage>())
            {
                bool on = _desk.Page == page;
                string id = $"page.{page}";
                slips.Children.Add(Picture($"{id}.slip", _look.Picture($"slip-{page.ToString().ToLowerInvariant()}{(on ? "-on" : "")}"), At((on ? 11 : 7) * u, y, 92 * u, 72 * u)));
                slips.Children.Add(new UiNode(Name(id), UiNodeKind.Button) { Style = _look.Hit, Placement = At(7 * u, y, 96 * u, 72 * u), Action = _own._act, Argument = Does(id, () => _desk.Turn(page)) });
                y += 82 * u;
            }
            return slips;
        }

        void Columns(UiNode body, IReadOnlyList<Column> columns, float w, float h)
        {
            float u = _u, gap = 10 * u, x = 12 * u, y = 10 * u;
            var tabs = _desk.Tabs();
            if (tabs.Count > 0)
            {
                foreach (var tab in tabs)
                {
                    float tw = WidthOf(tab.Text, 0.92f) + 30 * u;
                    body.Children.Add(Button(tab.Id, tab, At(x, y, tw, 28 * u), tw));
                    x += tw + 6 * u;
                }
                (x, y) = (12 * u, y + 36 * u);
            }
            double weights = columns.Sum(c => c.Weight);
            float free = w - 24 * u - gap * (columns.Count - 1), most = columns.Count == 1 ? 760 * u : free;
            if (columns.Count == 1) x = (w - Math.Min(free, most)) / 2;
            foreach (var column in columns)
            {
                float cw = Math.Min(most, (float)(free * column.Weight / weights));
                body.Children.Add(Column(column, x, y, cw, h - y - 10 * u));
                x += cw + gap;
            }
        }
    }
}
