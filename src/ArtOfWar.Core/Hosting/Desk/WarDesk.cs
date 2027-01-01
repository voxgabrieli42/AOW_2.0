using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// The Art of War window inside the game, apart from how it is drawn: its pages as columns of rows, the marks on its map, what is chosen, and the wishes
/// its buttons make. It reads the view every player's game has (<see cref="StrategicView"/>) and, when the desktop client started the game, what the map
/// API tells this player (<see cref="DeskNews"/>). It holds no rule: buttons come from <c>you.may</c>, and the server decides every order again.
/// </summary>
public sealed partial class WarDesk
{
    public const string NeedsClient = "Start the game from the Art of War client to see this here.";

    readonly List<Wish> _outbox = [];
    readonly HashSet<string> _unanswered = [];
    readonly OrdersPanel _panel = new();
    int _serial;
    bool _linked;
    string _said = "";
    bool _good = true;

    public DeskPage Page { get; private set; } = DeskPage.Map;

    public StrategicView? View { get; private set; }

    /// <summary>Who the player is in the war, as every game knows it.</summary>
    public CitizenView? You { get; private set; }

    public DeskNews? News { get; private set; }

    public Errand? Errand { get; private set; }

    public Chart Chart { get; } = new();

    /// <summary>
    /// How large everything is drawn: 1 on a screen 720 pixels high.
    /// </summary>
    public double Unit { get; set; } = 1;

    JsonElement? Realm => News?.Realm;

    /// <summary>The player's nation, or null.</summary>
    public int? Nation => Realm is { } r ? r.At("nation").Whole("id") : You?.Nation;

    /// <summary>Whether the map API answers this player, so that everything private can be shown.</summary>
    public bool Linked => _linked;

    /// <summary>
    /// Takes what the game's frame and the link to the map API say now. <paramref name="news"/> is null in a game the client did not start.
    /// </summary>
    public void Tell(StrategicView? view, CitizenView? you, ReplyView? reply, DeskNews? news)
    {
        bool silent = News is { Problem.Length: > 0 };
        (View, You, News) = (view, you, news);
        // in a game that is not on the client's server (one of the player's own, say) the map API does not know them: what the game itself can do is offered then
        _linked = news is not null && (news.Realm is not null || (news.Me is { } me ? !me.At("player").IsObject() || me.At("player").Is("online") : news.Problem.Length == 0));
        if (!silent && news is { Problem.Length: > 0 }) _said = ""; // an older word does not hide that the server fell silent
        if (_panel.Hear(reply)) Say(reply!.Text, reply.Ok);
        if (news is not null && news.Serial != _serial)
        {
            _serial = news.Serial;
            _unanswered.Clear();
            Say(news.Answer.Length > 0 ? news.Answer : news.Ok ? "The order is given." : "The order was refused.", news.Ok);
        }
        Prune();
    }

    /// <summary>
    /// What was asked for since the last call.
    /// </summary>
    public IReadOnlyList<Wish> Take()
    {
        Wish[] all = [.. _outbox];
        _outbox.Clear();
        return all;
    }

    // ───────────── The foot of the window ─────────────

    void Say(string text, bool good = true) => (_said, _good) = (text, good);

    public (string Text, Tone Tone) Status => _said.Length > 0 ? (_said, _good ? Tone.Good : Tone.Bad)
        : News is { Problem.Length: > 0, Realm: not null } old ? ($"What you see is not new: {old.Problem}.", Tone.Bad)
        : View is null ? ("", Tone.Mute) : ($"Day {View.Day}. {View.Nations.Count} nations, {View.Wars} {(View.Wars == 1 ? "war" : "wars")}.", Tone.Mute);

    /// <summary>
    /// What it takes to see what only the player may.
    /// </summary>
    string Needs => News is null ? NeedsClient : $"This is seen while you play on the Art of War server the client chose{(News.Problem.Length > 0 ? $" ({News.Problem})" : "")}.";

    /// <summary>
    /// What list the player looks at: another one begins at its top.
    /// </summary>
    public string Sight => $"{Page}.{Tab}.{RealmTab}.{_table}.{Errand?.Asking?.Title}";

    public string Title => View is null ? "" : $"Day {View.Day}";

    // ───────────── Pages ─────────────

    public void Turn(DeskPage page)
    {
        if (Page == page) return;

        (Page, _said) = (page, "");
        Errand = null;
        LeaveTable();
    }

    /// <summary>
    /// Whether the page shows the map, with one column beside it.
    /// </summary>
    public bool ShowsMap => Page is DeskPage.Map or DeskPage.Command;

    /// <summary>
    /// The columns of the page as it is now; while an order asks something, the question.
    /// </summary>
    public IReadOnlyList<Column> Columns()
    {
        if (View is null) return [new("none", "战", "No war here", 1, [Text("none", "The nations of this game are not known yet. In a game with the Art Of War mod they appear within a moment.")])];
        if (Errand?.Asking is { } q) return [Ask(q)];

        return Page switch
        {
            DeskPage.Map => [MapSide()],
            DeskPage.Realm => RealmPage(),
            DeskPage.Command => [CommandSide()],
            DeskPage.Court => CourtPage(),
            _ => YouPage(),
        };
    }

    Column Ask(Question q)
    {
        var rows = new List<Row> { Text("q", q.Title) };
        if (q.Typed)
        {
            rows.Add(new Row("typed", RowKind.Field) { Most = 160, Typed = _typed, Type = t => _typed = t, Enter = AnswerTyped });
            rows.Add(Buttons("typed.go", new Press("typed.ok", "Accept", AnswerTyped, Main: true)));
        }
        else if (q.Choices.Count == 0) rows.Add(Text("empty", "Nobody and nothing fits right now.", Tone.Mute));
        if (q.Places && ShowsMap && q.Choices.Count > 0) rows.Add(Text("click", "Choose below, or click the place on the map.", Tone.Mute));
        rows.AddRange(q.Choices.Select((c, i) => new Row($"choice.{i}.{c.Value}", RowKind.Card, c.Text) { More = c.More, Run = () => Answer(c.Value) }));
        rows.Add(Buttons("ask.end", new Press("cancel", "Cancel", Cancel)));
        return new("ask", "问", "One thing more", 1, rows);
    }

    string _typed = "";

    void AnswerTyped()
    {
        string typed = _typed.Trim();
        if (Errand?.Asking is not { Typed: true } q || typed.Length == 0) return;
        if (q.Key != "id") Answer(typed);
        else if (int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) Answer(number);
        else Say("That is not a number.", false);
    }

    void Answer(object? value)
    {
        _typed = "";
        var errand = Errand;
        errand?.Answer(value);
        if (ReferenceEquals(Errand, errand) && errand?.Asking is null) Errand = null;
    }

    public void Cancel()
    {
        Errand = null;
        _typed = "";
    }

    /// <summary>
    /// Escape: what is being asked goes first, then the war table, then what is chosen. False when there was nothing left to undo.
    /// </summary>
    public bool Back()
    {
        if (Errand is not null) Cancel();
        else if (_table is not null) LeaveTable();
        else if (_armies.Count > 0 && Page == DeskPage.Command) ChooseNone();
        else return false;
        return true;
    }

    // ───────────── Orders ─────────────

    bool Can(string order) => Realm.At("you").At("may") is { ValueKind: JsonValueKind.Array } may && may.EnumerateArray().Any(o => o.ValueKind == JsonValueKind.String && o.GetString() == order);

    /// <summary>
    /// Sends orders one after another: over the map API, which tells the player alone why one is refused, or, without the client, over the game's own connection.
    /// </summary>
    void Send(params IReadOnlyList<JsonObject> orders) => Send(false, orders);

    void Send(bool chained, IReadOnlyList<JsonObject> orders)
    {
        if (orders.Count == 0) return;
        if (_linked)
        {
            if (_unanswered.Add(string.Concat(orders.Select(o => o.ToJsonString())))) Wish(new OrdersWish([.. orders.Take(16)], chained)); // a double click is one order
        }
        else foreach (var o in orders.Take(16)) Wish(new CitizenWish(new(CitizenAct.Order, 0, o.ToJsonString())));
    }

    void Wish(Wish wish)
    {
        _outbox.Add(wish);
        Say("On its way to the server…");
    }

    /// <summary>
    /// An order that still has to ask; <paramref name="then"/> follows it.
    /// </summary>
    void Start(JsonObject draft, IEnumerable<Func<JsonObject, Question>> asks, IReadOnlyList<JsonObject>? then = null) => Begin(draft, asks, done => Send(then is not null, [done, .. then ?? []]));

    void Begin(JsonObject draft, IEnumerable<Func<JsonObject, Question>> asks, Action<JsonObject> done)
    {
        (_typed, _said) = ("", "");
        Errand = null;
        var errand = new Errand(draft, asks, d =>
        {
            Errand = null; // gone before its order is made, whatever comes of that
            done(d);
        });
        if (errand.Asking is not null) Errand = errand;
    }

    static Func<JsonObject, Question> Sure(string title, string yes) => _ => new(title, "", [new(yes)]);

    static Func<JsonObject, Question> Among(string key, string title, params IReadOnlyList<Choice> choices) => _ => new(title, key, choices);

    static Func<JsonObject, Question> Typed(string key, string title) => _ => new(title, key, [], Typed: true);

    static int Drafted(JsonObject draft, string key) => draft[key] is JsonValue v && v.TryGetValue(out int n) ? n : -1;

    IEnumerable<JsonElement> People => Realm.List("people");

    Func<JsonObject, Question> Who(string key, string title, Func<JsonElement, bool> fits) => _ => new(title, key,
        [.. People.Where(p => !p.Is("child") && !p.Has("jailed") && !p.Is("away") && fits(p)).Select(p => new Choice(p.Str("name"), Line(p), p.Id()))]);

    Func<JsonObject, Question> Where(string key, string title, Func<JsonElement, bool> fits, Func<JsonElement, string> more) => _ => new(title, key,
        [.. Realm.List("places").Where(fits).Select(p => new Choice(p.Str("name"), more(p), p.Id()))], Places: true);

    double Purse(string fund) => Realm.At("nation").Amount("treasury") + Realm.At("empire").At("funds").Amount(fund);

    Func<JsonObject, Question> Gold(string title)
    {
        double have = Purse("politics");
        return _ => new(title, "amount", [.. new[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 }.Where(v => v <= have).Select(v => new Choice(Told.Cats(v), "", v))]);
    }

    static Func<JsonObject, Question> Count(string key, string title, int[] steps, Func<JsonObject, int> most) => draft =>
    {
        int top = most(draft);
        return new(title, key, [.. steps.Where(v => v <= top).Select(v => new Choice(Told.N(v), "", v))]);
    };

    /// <summary>Any other nation of the world.</summary>
    Func<JsonObject, Question> Land(string key, string title) => _ => new(title, key,
        [.. View!.Nations.Where(n => n.Id != Nation && n.Places > 0).OrderByDescending(n => n.Standing.Score).ThenBy(n => n.Id).Select(n => new Choice(n.Name, n.Leader, n.Id))]);

    static bool Serves(JsonElement p) => p.Str("rank") != "ruler" && p.Str("house") != "empress";

    static string Line(JsonElement p) => $"{p.Str("style")} · skill {p.Num("skill")} · loyalty {p.Num("loyalty")}";

    // ───────────── Rows ─────────────

    static Row Text(string id, string text, Tone tone = Tone.Plain) => new(id, RowKind.Text, text) { Tone = tone };

    static Row Head(string id, string text) => new(id, RowKind.Head, text);

    static Row Fact(string id, string name, string value, Tone tone = Tone.Plain, double? part = null) => new(id, RowKind.Fact, name) { Value = value, MoreTone = tone, Part = part };

    static Row Buttons(string id, params IReadOnlyList<Press> presses) => new(id, RowKind.Presses) { Presses = presses };

    static Tone Mood(double v) => v >= 60 ? Tone.Good : v >= 35 ? Tone.Gold : Tone.Bad;

    string PlaceName(int? id) => id is int i && i >= 0 && View?.Places.FirstOrDefault(p => p.Id == i) is { } p ? p.Name : "?";

    static string Places(int count) => count == 1 ? "1 place" : $"{count} places";

    string NationName(int? id) => View?.Nation(id)?.Name ?? "nobody";

    /// <summary>
    /// Why there is nothing private to show; null when there is.
    /// </summary>
    Row? Closed() => !_linked ? Text("closed", Needs, Tone.Mute) : Realm is not null ? null
        : Text("closed", News!.Problem.Length > 0 ? $"There is nothing to command yet: {News.Problem}." : "Asking the server…", Tone.Mute);

    // ───────────── What is chosen ─────────────

    /// <summary>
    /// What is gone from the world is not chosen any longer, so no order can name it.
    /// </summary>
    void Prune()
    {
        if (View is null) return;

        if (Realm is { } r)
        {
            var have = r.List("armies").Select(a => a.Id()).ToHashSet();
            _armies.RemoveWhere(a => !have.Contains(a));
            var units = _armies.SelectMany(a => ArmyOf(a).List("units")).Select(u => u.Id()).ToHashSet();
            _units.RemoveWhere(u => !units.Contains(u));
            if (_person is int p && !People.Any(x => x.Id() == p)) _person = null;
        }
        else
        {
            _armies.RemoveWhere(a => !View.Armies.Any(x => x.Id == a && x.Faction == Nation));
            _units.Clear();
        }
        if (_nation is int n && View.Nation(n) is null) _nation = null;
        if (_table is int t && !View.Armies.Any(a => a.Id == t))
        {
            Cancel(); // what was asked was about its table
            LeaveTable();
        }
    }
}
