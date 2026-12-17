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
}

/// <summary>
/// The player's own town in the game: how large, and where, as fractions of the game's map.
/// </summary>
public sealed record OwnTown(int Buildings, int People, double MapX, double MapY);

/// <summary>
/// Who serves which nation, as every player may know it. <paramref name="Seat"/> is the game's number for the player.
/// </summary>
public sealed record CitizenView(int Seat, int Nation, int Member, string Name, string Title);

/// <summary>
/// The players at the game who belong to a nation, sent to every joined game beside <see cref="StrategicView"/>.
/// </summary>
public sealed record CitizensView(IReadOnlyList<CitizenView> People)
{
    public CitizenView? At(int seat) => People.FirstOrDefault(p => p.Seat == seat);

    public bool Same(CitizensView? other) => other is not null && People.SequenceEqual(other.People);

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
        }
    }

    public static CitizensView Read(BinaryReader r)
    {
        int n = r.ReadInt32();
        if (n is < 0 or > 10_000) throw new InvalidDataException($"a list of {n} citizens");
        var people = new List<CitizenView>(n);
        for (int i = 0; i < n; i++) people.Add(new CitizenView(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadString(), r.ReadString()));
        return new CitizensView(people);
    }
}

/// <summary>
/// Carries out what players ask of the world a game hosts, and words the answers. The rules are <see cref="Citizens"/>'s and
/// <see cref="Hierarchy.IssueOrder"/>'s; nothing here knows the game. On the thread that runs the world.
/// </summary>
public static class CitizenDesk
{
    /// <summary>
    /// Does what <paramref name="account"/> asks and returns the answer the player reads. A refusal is an answer too.
    /// </summary>
    /// <param name="host">The world. With none yet, the answer says so.</param>
    /// <param name="account">The player.</param>
    /// <param name="request">What they ask; it comes from their machine, so nothing in it is taken for granted.</param>
    /// <param name="town">Their own town, for <see cref="CitizenAct.Found"/>.</param>
    public static string Do(StrategicHost host, Account account, CitizenRequest request, OwnTown? town)
    {
        if (host.World is not { } w) return "The nations are not here yet: ask again in a moment.";

        if (!request.IsSound) return "That was not understood.";
        try
        {
            switch (request.Act)
            {
                case CitizenAct.Enlist:
                    Citizens.Enlist(w, account, request.Nation, Players.HeroOf(account));
                    host.Changed();
                    return $"You now serve {w.Factions.Get(request.Nation)!.Name}.";

                case CitizenAct.Found:
                    var need = Banners.Founding;
                    if (town is null || town.Buildings < need.Buildings || town.People < need.People)
                    {
                        return $"A nation is founded from your own town: at least {need.Buildings} buildings and {need.People} people of yours there "
                            + $"(now {town?.Buildings ?? 0} and {town?.People ?? 0}).";
                    }
                    var (x, y) = StrategicHost.WorldPoint(w, town.MapX, town.MapY, host.Settings.MapInset);
                    var f = Citizens.Found(w, account, request.Text, Players.HeroOf(account), x, y);
                    host.Changed();
                    return $"{f.Name} is founded. You rule it.";

                case CitizenAct.Resign:
                    string left = Citizens.SeatOf(w, account)?.Nation.Name ?? "Your nation";
                    Citizens.Resign(w, account);
                    host.Changed();
                    return $"You left the service of {left}.";

                default:
                    JsonNode? order;
                    try
                    {
                        order = JsonNode.Parse(request.Text, documentOptions: new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
                    }
                    catch (JsonException)
                    {
                        return "That order could not be read.";
                    }
                    var r = Citizens.Order(w, account, order);
                    host.Changed(); // an order may settle an army's units even when it is refused
                    return r.Ok ? Accepted(r) : $"Refused: {r.Reason}.";
            }
        }
        catch (RequestException e)
        {
            return $"Refused: {e.Message}.";
        }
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
            people.Add(new CitizenView(seat, f.Id, m.Id, m.Name, title));
        }
        return new CitizensView(people);
    }

    /// <summary>
    /// The players somebody has called to single combat and who have not answered: what to tell them, and a key that names the challenge, so that it is
    /// told once (docs/DUELS.md).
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

    public const string Usage = "nation | nation join <name or number> | nation found <name> | nation leave | nation order <type> [key=value …]";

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
