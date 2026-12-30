using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Hosting;

/// <summary>
/// What a player asks of the strategic world from inside the game.
/// </summary>
public enum CitizenAct : byte
{
    /// <summary>Enter the service of nation <see cref="CitizenRequest.Nation"/>.</summary>
    Enlist = 1,

    /// <summary>Found a nation named <see cref="CitizenRequest.Text"/> on the player's own town.</summary>
    Found,

    /// <summary>Leave the nation they serve.</summary>
    Resign,

    /// <summary>Give the order <see cref="CitizenRequest.Text"/> (a JSON object, as the Node server takes it).</summary>
    Order,

    /// <summary>The war tables the player's nation may stand at (<see cref="CitizenRequest.Nation"/> 0), or the pieces on that army's table.</summary>
    Tables,

    /// <summary>One change to the table of army <see cref="CitizenRequest.Nation"/>: <see cref="CitizenRequest.Text"/> is <c>{ op: add | move | label | remove | clear, … }</c>.</summary>
    Edit,

    /// <summary>The members of the player's court, with the numbers orders name them by.</summary>
    Court,
}

/// <param name="Nation">The nation's id, for <see cref="CitizenAct.Enlist"/>.</param>
/// <param name="Text">A name or an order, by the act.</param>
public sealed record CitizenRequest(CitizenAct Act, int Nation = 0, string Text = "")
{
    /// <summary>
    /// The longest text a request may carry: an order with every field filled is shorter.
    /// </summary>
    public const int MaxText = 2000;

    public bool IsSound => Enum.IsDefined(Act) && Text is { Length: <= MaxText };

    /// <summary>
    /// The request's wire form (Meitou's networked commands): the act, the nation or army, and the text. What a payload says of who sends it is not here:
    /// that is the connection's.
    /// </summary>
    public static void Write(BinaryWriter writer, CitizenRequest request)
    {
        writer.Write((byte)request.Act);
        writer.Write(request.Nation);
        writer.Write(request.Text);
    }

    /// <summary>
    /// Reads what <see cref="Write"/> wrote; it comes from a player's machine, so the text is refused by its length before any of it is read.
    /// </summary>
    public static CitizenRequest Read(BinaryReader reader)
    {
        var act = (CitizenAct)reader.ReadByte();
        int nation = reader.ReadInt32();
        int bytes = reader.Read7BitEncodedInt();
        if (bytes is < 0 or > MaxText * 3) throw new InvalidDataException($"a request of {bytes} bytes");
        byte[] text = reader.ReadBytes(bytes);
        if (text.Length != bytes) throw new EndOfStreamException($"a request that stops after {text.Length} of {bytes} bytes");

        return new CitizenRequest(act, nation, System.Text.Encoding.UTF8.GetString(text));
    }
}

/// <summary>
/// The player's own town in the game: how large, and where, as fractions of the game's map.
/// </summary>
public sealed record OwnTown(int Buildings, int People, double MapX, double MapY);

/// <summary>
/// Who serves which nation, as every player may know it. <paramref name="Seat"/> is the game's number for the player.
/// </summary>
public sealed record CitizenView(int Seat, int Nation, int Member, string Name, string Title, string Rank = "");

/// <summary>
/// What the server last said to the player at <paramref name="Seat"/>, in a line: that the order was given, or why it was refused. <paramref name="Serial"/>
/// grows with each answer so that a window knows a new one came. Nothing of a nation's secrets is in it (the war table's pieces, its court, the facts of an
/// order): the extra it travels in is the same for every seat; the full answer goes to the player's own messages.
/// </summary>
public sealed record ReplyView(int Seat, int Serial, bool Ok, string Text)
{
    public const int MostText = 160;
}

/// <summary>
/// The players at the game who belong to a nation, sent to every joined game beside <see cref="StrategicView"/>.
/// </summary>
public sealed record CitizensView(IReadOnlyList<CitizenView> People)
{
    /// <summary>
    /// The last answer to each player at the game, by seat (<see cref="ReplyView"/>).
    /// </summary>
    public IReadOnlyList<ReplyView> Replies { get; init; } = [];

    public CitizenView? At(int seat) => People.FirstOrDefault(p => p.Seat == seat);

    public ReplyView? ReplyTo(int seat) => Replies.FirstOrDefault(r => r.Seat == seat);

    public bool Same(CitizensView? other) => other is not null && People.SequenceEqual(other.People) && Replies.SequenceEqual(other.Replies);

    public static void Write(BinaryWriter w, CitizensView view)
    {
        w.Write(view.People.Count);
        foreach (var p in view.People)
        {
            w.Write(p.Seat);
            w.Write(p.Nation);
            w.Write(p.Member);
            w.Write(p.Name);
            w.Write(p.Title);
            w.Write(p.Rank);
        }
        w.Write(view.Replies.Count);
        foreach (var r in view.Replies)
        {
            w.Write(r.Seat);
            w.Write(r.Serial);
            w.Write(r.Ok);
            w.Write(r.Text);
        }
    }

    public static CitizensView Read(BinaryReader r)
    {
        int n = r.ReadInt32();
        if (n is < 0 or > 10_000) throw new InvalidDataException($"a list of {n} citizens");
        var people = new List<CitizenView>(n);
        for (int i = 0; i < n; i++) people.Add(new CitizenView(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadString(), r.ReadString(), r.ReadString()));
        int m = r.ReadInt32();
        if (m is < 0 or > 10_000) throw new InvalidDataException($"a list of {m} replies");
        var replies = new List<ReplyView>(m);
        for (int i = 0; i < m; i++) replies.Add(new ReplyView(r.ReadInt32(), r.ReadInt32(), r.ReadBoolean(), r.ReadString()));
        return new CitizensView(people) { Replies = replies };
    }
}

/// <summary>
/// Carries out what players ask of the world a game hosts, and words the answers. The rules are <see cref="Citizens"/>'s and
/// <see cref="Hierarchy.IssueOrder"/>'s; nothing here knows the game. On the thread that runs the world.
/// </summary>
public static class CitizenDesk
{
    /// <summary>
    /// What was done and said: <paramref name="Text"/> is the whole answer the player reads among their messages, <paramref name="Brief"/> the line
    /// that may be shown to everybody (<see cref="ReplyView"/>).
    /// </summary>
    public sealed record Answer(bool Ok, string Text, string Brief);

    /// <summary>
    /// Does what <paramref name="account"/> asks and returns the answer the player reads. A refusal is an answer too.
    /// </summary>
    /// <param name="host">The world. With none yet, the answer says so.</param>
    /// <param name="account">The player.</param>
    /// <param name="request">What they ask; it comes from their machine, so nothing in it is taken for granted.</param>
    /// <param name="town">Their own town, for <see cref="CitizenAct.Found"/>.</param>
    public static string Do(StrategicHost host, Account account, CitizenRequest request, OwnTown? town) => Run(host, account, request, town).Text;

    /// <summary>
    /// What may be told to everybody of a refusal: the rank rules' reasons, which are the same fixed words for every nation (<see cref="Hierarchy.RankRefusal"/>).
    /// Any other reason names an army, a place or a nation, and goes to the player's own messages only.
    /// </summary>
    public static readonly IReadOnlySet<string> PublicReasons = new HashSet<string>
    {
        "the ruler cannot be targeted", "only the ruler writes law", "only the ruler may expel", "cannot act on someone of equal or higher rank",
        "a marshal commands only soldiers, guards and police", "a governor commands only their own province", "not permitted", "unknown action",
        "only the ruler, marshal or police officers may jail", "only the ruler or a marshal moves troops", "you are not in a faction", "you are no longer a member",
    };

    /// <summary>The line for everybody when the reason is not for everybody.</summary>
    public const string Private = "Refused: the reason is in your messages.";

    static Answer Refuse(string why) => new(false, $"Refused: {why}.", PublicReasons.Contains(why) ? $"Refused: {why}." : Private);

    /// <summary>An answer that holds nothing of the player's own: what it says to them it says to everybody.</summary>
    static Answer Said(bool ok, string text) => new(ok, text, text);

    /// <summary>
    /// Whether the rank rules turn the request away before it is tried, and why (<see cref="Hierarchy.RankRefusal"/>): somebody who serves no nation gives no
    /// orders and stands at no table. What it says is what <see cref="Run"/> would say, so a server may refuse at the door. Null when the request may go on.
    /// Reads the world: with it held.
    /// </summary>
    public static string? Refusal(World w, Account account, CitizenRequest request)
    {
        if (request.Act is not (CitizenAct.Order or CitizenAct.Tables or CitizenAct.Edit or CitizenAct.Court)) return null;
        if (Citizens.SeatOf(w, account) is not var (f, m)) return account.Faction is null ? "you are not in a faction" : "you are no longer a member";
        if (request.Act != CitizenAct.Order) return null;

        try
        {
            return Hierarchy.RankRefusal(w, f, m, Citizens.CleanOrder(JsonNode.Parse(request.Text, documentOptions: ParsingOptions), m.Id));
        }
        catch (Exception e) when (e is JsonException or RequestException or InvalidOperationException or FormatException)
        {
            return null; // not an order at all: Run says so
        }
    }

    static readonly JsonDocumentOptions ParsingOptions = new() { MaxDepth = 8, AllowDuplicateProperties = false };

    /// <summary>
    /// <see cref="Do"/>, with the line for everybody beside the whole answer.
    /// </summary>
    public static Answer Run(StrategicHost host, Account account, CitizenRequest request, OwnTown? town)
    {
        if (host.World is not { } w) return Said(false, "The nations are not here yet: ask again in a moment.");

        if (!request.IsSound) return Said(false, "That was not understood.");
        try
        {
            switch (request.Act)
            {
                case CitizenAct.Enlist:
                    Citizens.Enlist(w, account, request.Nation, Players.HeroOf(account));
                    host.Changed();
                    return Said(true, $"You now serve {w.Factions.Get(request.Nation)!.Name}.");

                case CitizenAct.Found:
                    var need = Banners.Founding;
                    if (town is null || town.Buildings < need.Buildings || town.People < need.People)
                    {
                        return new Answer(false, $"A nation is founded from your own town: at least {need.Buildings} buildings and {need.People} people of yours there "
                            + $"(now {town?.Buildings ?? 0} and {town?.People ?? 0}).", "A nation is founded from your own town.");
                    }
                    var (x, y) = StrategicHost.WorldPoint(w, town.MapX, town.MapY, host.Settings.MapInset);
                    var f = Citizens.Found(w, account, request.Text, Players.HeroOf(account), x, y);
                    host.Changed();
                    return Said(true, $"{f.Name} is founded. You rule it.");

                case CitizenAct.Resign:
                    string left = Citizens.SeatOf(w, account)?.Nation.Name ?? "Your nation";
                    Citizens.Resign(w, account);
                    host.Changed();
                    return Said(true, $"You left the service of {left}.");

                case CitizenAct.Tables:
                case CitizenAct.Edit:
                case CitizenAct.Court:
                    return Desk(host, w, account, request);

                default:
                    JsonNode? order;
                    try
                    {
                        order = JsonNode.Parse(request.Text, documentOptions: ParsingOptions);
                    }
                    catch (JsonException)
                    {
                        return Said(false, "That order could not be read.");
                    }
                    var r = Citizens.Order(w, account, order);
                    host.Changed(); // an order may settle an army's units even when it is refused
                    return r.Ok ? new Answer(true, Accepted(r), "The order is given.") : Refuse(r.Reason ?? "refused");
            }
        }
        catch (RequestException e)
        {
            return Refuse(e.Message);
        }
    }

    /// <summary>
    /// The war table and the court: what a member of a nation may look at and write on. The pieces and the people are the nation's own, so they are told to
    /// the player alone, and the line for everybody holds none of them, nor an army's number.
    /// </summary>
    static Answer Desk(StrategicHost host, World w, Account account, CitizenRequest request)
    {
        var seat = Citizens.SeatOf(w, account);
        if (seat is not var (f, m)) return Refuse(account.Faction is null ? "you are not in a faction" : "you are no longer a member");

        WarTables.Sweep(w);
        switch (request.Act)
        {
            case CitizenAct.Court:
                var lines = f.Members.OrderByDescending(x => Hierarchy.RankLevel[x.Rank]).ThenBy(x => x.Id).Take(40)
                    .Select(x => $"  {x.Id}  {x.Name}, {(string.IsNullOrEmpty(x.Office) ? x.Rank : Empires.Offices[x.Office].Name)}, {x.Job}{(x.Jail is not null ? ", in jail" : "")}");
                return new Answer(true, $"The court of {f.Name} (a member's number goes in orders as member=<number>):\n{string.Join('\n', lines)}", "The court is listed in your messages.");

            case CitizenAct.Tables when request.Nation == 0:
                var tables = WarTables.For(w, f).Items.OfType<JObj>().Select(t => $"  army {Num(t, "army")}{(Num(t, "own") == 1 ? "" : " (an ally's)")}: {Num(t, "troops")} troops at place {Num(t, "site")}, {Num(t, "markers")} pieces").ToList();
                return new Answer(true, tables.Count == 0 ? "No army of yours or your allies' has a war table." : $"War tables you may stand at:\n{string.Join('\n', tables)}", "The tables are listed in your messages.");

            case CitizenAct.Tables:
                var view = WarTables.View(w, f, request.Nation);
                var pieces = view.Fields.FirstOrDefault(p => p.Key == "markers").Value as JArr;
                var shown = (pieces?.Items ?? []).OfType<JObj>().Take(40).Select(p => $"  {Num(p, "id")}  {Str(p, "kind")}{(Str(p, "label") is { Length: > 0 } l ? $" \"{l}\"" : "")}{(Num(p, "mine") == 1 ? "" : " (an ally's)")}");
                return new Answer(true, $"War table of army {request.Nation}: {pieces?.Items.Count ?? 0} pieces.\n{string.Join('\n', shown)}".TrimEnd(), "The table is listed in your messages.");

            default:
                var edit = WithPlaces(w, request.Text);
                var done = WarTables.Edit(w, f, m, request.Nation, edit);
                host.Changed();
                return new Answer(true, $"The war table of army {request.Nation} is marked (revision {Num(done, "rev")}).", "The war table is marked.");
        }
    }

    static double Num(JObj o, string key) => o.Fields.FirstOrDefault(p => p.Key == key).Value switch { JNum n => n.Value, JBool b => b.Value ? 1 : 0, _ => 0 };

    static string Str(JObj o, string key) => o.Fields.FirstOrDefault(p => p.Key == key).Value is JStr s ? s.Value : "";

    /// <summary>
    /// A piece on a table is put at a point of the strategic map; a player in the game names a place instead (<c>place</c>) or the places a line passes
    /// (<c>route</c>), and the points are the places'.
    /// </summary>
    static JsonNode? WithPlaces(World w, string text)
    {
        JsonNode? sent;
        try
        {
            sent = JsonNode.Parse(text, documentOptions: ParsingOptions);
        }
        catch (JsonException)
        {
            throw new RequestException("bad_request", "that edit could not be read");
        }
        if (sent is not JsonObject edit) return sent;

        JsonArray At(JsonNode? site) =>
            site is JsonValue v && Js.JsValue.IsNumber(v, out double id) && double.IsInteger(id) && id >= 0 && id < w.Sites.Count
                ? new JsonArray(w.Sites[(int)id].X, w.Sites[(int)id].Y)
                : throw new RequestException("bad_place", "no such place");

        if (edit.Remove("place", out var place)) edit["at"] = At(place);
        if (edit.Remove("route", out var route))
        {
            if (route is not JsonArray { Count: <= WarTables.MostPoints } stops) throw new RequestException("bad_place", "a route is a short list of places");
            edit["path"] = new JsonArray([.. stops.Select(s => (JsonNode?)At(s))]);
        }
        return edit;
    }

    static string Accepted(OrderResult r)
    {
        var facts = r.Data.Where(d => d.Value is not null).Select(d => $"{d.Key} {d.Value switch
        {
            double n => Js.JsNumber.ToString(n),
            bool b => b ? "yes" : "no",
            IFormattable n => n.ToString(null, CultureInfo.InvariantCulture),
            var v => v!.ToString(),
        }}");
        string all = string.Join(", ", facts);
        return all.Length > 0 ? $"The order is given ({all})." : "The order is given.";
    }

    /// <summary>
    /// The players at the game who belong to a nation, by seat.
    /// </summary>
    public static CitizensView Show(World w, IEnumerable<(int Seat, Account Account)> present)
    {
        var people = new List<CitizenView>();
        foreach (var (seat, a) in present)
        {
            if (Citizens.SeatOf(w, a) is not var (f, m)) continue;
            string title = m.Rank == "ruler" ? Hierarchy.TitleOf(f, Sim.SitesOf(w, f).Count) : !string.IsNullOrEmpty(m.Office) ? Empires.Offices[m.Office].Name : m.Rank;
            people.Add(new CitizenView(seat, f.Id, m.Id, m.Name, title, m.Rank));
        }
        return new CitizensView(people);
    }

    /// <summary>
    /// The players somebody has called to single combat and who have not answered: what to tell them, and a key that names the challenge, so that it is
    /// told once (docs/mechanics/DUELS.md).
    /// </summary>
    public static List<(int Seat, string Challenge, string Text)> Calls(World w, IEnumerable<(int Seat, Account Account)> present)
    {
        var calls = new List<(int, string, string)>();
        foreach (var (seat, a) in present)
        {
            if (Citizens.SeatOf(w, a) is not var (f, m)) continue;
            foreach (var b in w.Battles?.Values ?? Enumerable.Empty<Battle>())
            {
                if (b.Result is not null || b.Duel is not { Answer: DuelAnswer.None, Over: null } d || d.To != m.Id || b.Sides[1 - d.By].Faction != f.Id) continue;
                calls.Add((seat, $"{b.Id}:{d.Day}:{d.From}", $"{d.Names?[0] ?? "Their leader"} calls you to single combat at {w.Sites[b.Site].Name}. "
                    + "Answer on the Battle page of Art Of War Online, or here: nation order answer_duel on=yes (or on=no)."));
            }
        }
        return calls;
    }

    // ───────────── The words a player types ─────────────

    public const string Usage = "nation | nation join <name or number> | nation found <name> | nation leave | nation order <type> [key=value …] | nation court | nation table [army …]";

    /// <summary>
    /// What the words after <c>nation</c> ask for, or why they ask for nothing (<c>Error</c>). Read on the player's side; the server checks the rest.
    /// </summary>
    public static (CitizenRequest? Request, string? Error) Parse(IReadOnlyList<string> words, StrategicView view)
    {
        string rest = string.Join(' ', words.Skip(1)).Trim();
        switch (words.Count > 0 ? words[0].ToLowerInvariant() : "")
        {
            case "join":
                if (rest.Length == 0) return (null, "Which nation? nation lists them.");
                if (int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && view.Nation(id) is not null) return (new(CitizenAct.Enlist, id), null);
                var named = view.Nations.Where(n => n.Name.Equals(rest, StringComparison.OrdinalIgnoreCase)).ToList();
                if (named.Count == 0) named = [.. view.Nations.Where(n => n.Name.Contains(rest, StringComparison.OrdinalIgnoreCase))];
                return named.Count switch
                {
                    1 => (new(CitizenAct.Enlist, named[0].Id), null),
                    0 => (null, $"No nation is called {rest}."),
                    _ => (null, $"Which one: {string.Join(", ", named.Select(n => $"{n.Name} ({n.Id})"))}?"),
                };
            case "found":
                return rest.Length == 0 ? (null, "What will it be called? nation found <name>") : (new(CitizenAct.Found, 0, rest), null);
            case "leave":
                return (new(CitizenAct.Resign), null);
            case "court":
                return (OrderForms.Court(), null);
            case "table":
                return OrderForms.ParseTable([.. words.Skip(1)]);
            case "order":
                if (rest.Length == 0) return (null, "Which order? For example: nation order march_army army=3 to=12");
                string json = rest.StartsWith('{') ? rest : Fields(words.Skip(1));
                return json.Length > CitizenRequest.MaxText ? (null, "That order is too long.") : (new(CitizenAct.Order, 0, json), null);
            default:
                return (null, Usage);
        }
    }

    /// <summary>
    /// <c>march_army army=3 to=12</c> as the order's JSON. A word without <c>=</c> goes on the value before it, so a name may have spaces.
    /// </summary>
    static string Fields(IEnumerable<string> words)
    {
        var fields = new List<(string Key, string Value)>();
        string type = "";
        foreach (string word in words)
        {
            int at = word.IndexOf('=');
            if (at > 0) fields.Add((word[..at], word[(at + 1)..]));
            else if (fields.Count > 0) fields[^1] = (fields[^1].Key, $"{fields[^1].Value} {word}");
            else type = type.Length == 0 ? word : $"{type} {word}";
        }
        var o = new JsonObject { ["type"] = type };
        foreach (var (k, v) in fields)
        {
            o[k] = v is "true" or "yes" ? true : v is "false" or "no" ? false
                : double.TryParse(v, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double n) ? n : v;
        }
        return o.ToJsonString();
    }

    /// <summary>
    /// The nations by size and the player's own place among them, in lines for a console.
    /// </summary>
    public static string Describe(StrategicView view, CitizenView? you)
    {
        var lines = new List<string> { StrategicHost.Report(view) };
        lines.AddRange(view.Nations.OrderByDescending(n => n.Places).ThenBy(n => n.Id)
            .Select(n => $"  {n.Id}  {n.Name}, led by {n.Leader}: {n.Places} {(n.Places == 1 ? "place" : "places")}{(n.Empire ? ", an empire" : "")}{(n.Ai ? "" : ", led by a player")}"));
        lines.Add(you is not null ? $"You are {you.Name}, {you.Title} of {view.Nation(you.Nation)?.Name ?? "a fallen nation"}." : "You serve no nation. nation join <name or number> enters one.");
        return string.Join('\n', lines);
    }
}
