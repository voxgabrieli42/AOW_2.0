using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// Who plays, and for how long (strategic-server/src/players.js): the owner of each player name, by a key their client keeps; their characters, each
/// with a nation of its own; the season the world lives in; and what the owner of a name may see and order. All of it is kept in the accounts as
/// players.js writes them, so a save goes both ways.
/// </summary>
/// <param name="now">The time, in milliseconds since 1970.</param>
/// <param name="map">Where the strategic map lies in the game's units, to tell where a player stands.</param>
/// <remarks>
/// On the thread that runs the world, or while it waits: nothing here locks. The players' market is not ported, so nobody has a base of their own here
/// and founding a nation from the client is refused, as Node refuses it to somebody without a town; it is done in the game.
/// </remarks>
public sealed class Players(Func<double> now, GameBounds map)
{
    public const int SeasonDays = 63, MostCharacters = 8;

    const double Day = 86400000;

    static readonly Regex Key = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    static void Need(bool ok, string code, string message)
    {
        if (!ok) throw new RequestException(code, message);
    }

    static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    static JNode S(string? v) => v is not null ? new JStr(v) : JNull.Instance;

    static JNode N(double? v) => v is double d ? new JNum(d) : JNull.Instance;

    static JNode Nation(Faction? f) => f is not null ? new JObj().Add("id", f.Id).Add("name", f.Name) : JNull.Instance;

    // ───────────── The season ─────────────

    /// <summary>
    /// The season of a world; one that has none starts its first now.
    /// </summary>
    JsonObject Era(World w)
    {
        w.Extra ??= [];
        if (w.Extra["era"] is JsonObject era) return era;

        double start = now();
        w.Extra["era"] = era = new JsonObject
        {
            ["n"] = 1, ["id"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3)), ["start"] = start, ["end"] = start + SeasonDays * Day, ["told"] = new JsonArray(),
        };
        return era;
    }

    public JObj Season(World w)
    {
        var e = Era(w);
        double end = JsValue.ToNumber(e["end"]);
        return new JObj().Add("n", JsValue.ToNumber(e["n"])).Add("id", JsValue.ToJsString(e["id"])).Add("start", JsValue.ToNumber(e["start"])).Add("end", end)
            .Add("secondsLeft", Math.Max(0, JsMath.Round((end - now()) / 1000)));
    }

    // ───────────── Whose name it is ─────────────

    static string? KeyOf(Account a) => JsValue.IsString(a.Data["key"], out string key) && key.Length > 0 ? key : null;

    static bool Same(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    /// <summary>
    /// A name belongs to the key that first played under it. The game knows its players by an identity of their own, so several accounts can have one
    /// name: the asker's own comes first, and of those the one that is online.
    /// </summary>
    static Account? AccountOf(World w, string? name, string? token)
    {
        Need(token is not null && Key.IsMatch(token), "bad_key", "a 64-character hex key is required");
        Need(name is { Length: > 0 and <= 64 }, "bad_name", "name is required");
        string key = Hash(token!), called = Citizens.CleanName(name);
        var named = w.Accounts.Values.Where(a => a.Name == called).ToList();
        var owned = named.Where(a => KeyOf(a) is not null).ToList();
        var own = owned.Where(a => Same(KeyOf(a)!, key)).ToList();
        Need(owned.Count == 0 || own.Count > 0, "name_owned", "that player name belongs to somebody else");
        var all = own.Count > 0 ? own : named;
        return all.Find(a => a.Online) ?? all.FirstOrDefault();
    }

    static JsonArray? CharactersOf(Account a) => a.Data["characters"] as JsonArray;

    /// <summary>
    /// The account this player is connected under now: their own, or the empty one of an identity the game had not met before (a reinstalled game).
    /// With two of that name it could be the other one's: neither, then.
    /// </summary>
    static Account? Playing(World w, Account? a)
    {
        if (a is null || a.Online) return a;

        var empty = w.Accounts.Values.Where(x => x.Online && x.Name == a.Name && KeyOf(x) is null && x.Faction is null && CharactersOf(x) is not { Count: > 0 }).ToList();
        return empty.Count == 1 ? empty[0] : a;
    }

    /// <summary>
    /// The owner of <paramref name="a"/> is connected under the identity of <paramref name="b"/>, which holds nothing: a takes that identity and its place.
    /// </summary>
    static void Adopt(World w, Account a, Account b)
    {
        w.Accounts.Delete(UidOf(a));
        w.Accounts.Delete(UidOf(b));
        foreach (string k in (string[])["uid", "online", "pos", "site"]) a.Data[k] = b.Data[k]?.DeepClone();
        w.Accounts.Set(UidOf(a), a);
        Citizens.Presence(w, a, a.Online);
    }

    static string UidOf(Account a) => JsValue.ToJsString(a.Data["uid"]);

    // ───────────── Characters ─────────────

    static int? IdOf(JsonObject character) => Persist.IntOrNull(character["id"]);

    static JsonObject? Current(Account a) => Persist.IntOrNull(a.Data["character"]) is int id ? CharactersOf(a)?.OfType<JsonObject>().FirstOrDefault(c => IdOf(c) == id) : null;

    static string NameOf(JsonObject character) => JsValue.IsString(character["name"], out string s) ? s : "";

    /// <summary>
    /// The name a player goes by in the world: their character's, or their own before they have one.
    /// </summary>
    public static string HeroOf(Account a) => Current(a) is { } c ? NameOf(c) : a.Name;

    /// <summary>
    /// Brings the characters up to date with what happened to the one being played.
    /// </summary>
    void Sync(World w, Account a)
    {
        if (CharactersOf(a) is null) a.Data["characters"] = new JsonArray();
        if (!a.Data.ContainsKey("character")) a.Data["character"] = null;
        var all = CharactersOf(a)!;
        if (all.Count == 0 && a.Faction is not null) // joined in the game, or from before there were characters
        {
            var c = Make(w, a.Name);
            c["faction"] = a.Faction;
            c["member"] = a.Member;
            all.Add((JsonNode)c);
            a.Data["character"] = IdOf(c);
        }
        var playing = Current(a);
        if (playing is not null)
        {
            playing["faction"] = a.Faction;
            playing["member"] = a.Member;
        }
        foreach (var c in all.OfType<JsonObject>())
        {
            if (Persist.IntOrNull(c["faction"]) is not int id || w.Factions.Get(id)?.Members.Any(m => m.Id == Persist.IntOrNull(c["member"])) == true) continue;
            c["faction"] = null; // expelled, or the nation fell
            c["member"] = null;
        }
        if (playing is not null)
        {
            a.Faction = Persist.IntOrNull(playing["faction"]);
            a.Member = Persist.IntOrNull(playing["member"]);
        }
    }

    static readonly Regex NotPlain = new("[^A-Za-z0-9]+", RegexOptions.CultureInvariant);

    static string WithoutMarks(string s) => new([.. s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))]);

    JsonObject Make(World w, string name)
    {
        w.Extra ??= [];
        int id = (Persist.IntOrNull(w.Extra["nextCharacterId"]) ?? 0) + 1;
        w.Extra["nextCharacterId"] = id;
        string plain = NotPlain.Replace(WithoutMarks(name), "-").Trim('-');
        if (plain.Length > 24) plain = plain[..24];
        return new JsonObject
        {
            ["id"] = id, ["name"] = name, ["faction"] = null, ["member"] = null, ["created"] = now(), ["played"] = null,
            ["save"] = $"AoW-{JsValue.ToJsString(Era(w)["id"])}-{id}{(plain.Length > 0 ? $"-{plain}" : "")}",
        };
    }

    static bool SameName(string a, string b) => string.Equals(WithoutMarks(a), WithoutMarks(b), StringComparison.OrdinalIgnoreCase);

    static JObj Show(World w, JsonObject c)
    {
        var f = Persist.IntOrNull(c["faction"]) is int id ? w.Factions.Get(id) : null;
        var m = f is not null ? Hierarchy.MemberOf(f, Persist.IntOrNull(c["member"])) : null;
        var o = new JObj().Add("id", N(IdOf(c))).Add("name", NameOf(c)).Add("created", WorldJson.Kept(c["created"]) ?? JNull.Instance).Add("played", WorldJson.Kept(c["played"]) ?? JNull.Instance)
            .Add("save", WorldJson.Kept(c["save"]) ?? JNull.Instance).Add("faction", Nation(f)).Add("rank", S(m?.Rank))
            .Add("title", S(m?.Rank == "ruler" ? Hierarchy.TitleOf(f!, Sim.SitesOf(w, f!).Count) : null)).Add("spawn", WorldJson.Kept(c["spawn"]) ?? JNull.Instance);
        if (f is not null) return o;

        var need = Banners.Founding; // a town of one's own is known to the game, not here
        return o.Add("founding", new JObj().Add("ok", false).Add("buildings", 0).Add("people", 0).Add("players", 0).Add("need", new JObj().Add("buildings", need.Buildings).Add("people", need.People)));
    }

    // ───────────── What the owner of a name may ask ─────────────

    public JObj Me(World w, string? name, string? token)
    {
        var a = AccountOf(w, name, token);
        if (a is not null) Sync(w, a);
        return new JObj().Add("season", Season(w)).Add("player", new JObj().Add("name", name).Add("online", Playing(w, a)?.Online == true).Add("council", false)) // the council sits where there is no game: here the world is in it
            .Add("character", N(a is not null ? Persist.IntOrNull(a.Data["character"]) : null))
            .Add("characters", new JArr([.. (a is not null ? CharactersOf(a)! : []).OfType<JsonObject>().Select(c => (JNode)Show(w, c))]))
            .Add("most", MostCharacters).Add("you", a is not null && a.Online && KeyOf(a) is not null ? You(w, a) : JNull.Instance).Add("discord", JNull.Instance);
    }

    static string RoleOf(World w, Faction f, Member m) =>
        m.Rank == "ruler" ? Hierarchy.TitleOf(f, Sim.SitesOf(w, f).Count) : !string.IsNullOrEmpty(m.Office) ? Empires.Offices[m.Office].Name : m.Rank;

    sealed record Standing(double X, double Y, Site Site, string Relation);

    /// <summary>
    /// Where a connected player is on the strategic map; null until the game has told (one in the main menu is reported at 0, 0).
    /// </summary>
    Standing? WhereIs(World w, Account a)
    {
        if (!a.Online || a.Data["pos"] is not JsonObject pos || !JsValue.IsNumber(pos["x"], out double px) || !JsValue.IsNumber(pos["z"], out double pz) || (px == 0 && pz == 0)) return null;

        double On(double v, double lo, double hi) => PublicMap.Fixed1(Math.Max(0, Math.Min(1, (v - lo) / (hi - lo))) * w.Size);
        double ax = (px - map.MinX) / (map.MaxX - map.MinX) * w.Size, ay = (pz - map.MinZ) / (map.MaxZ - map.MinZ) * w.Size, least = double.PositiveInfinity;
        Site? best = null;
        foreach (var s in w.Sites)
        {
            double d = (s.X - ax) * (s.X - ax) + (s.Y - ay) * (s.Y - ay);
            if (d < least) (best, least) = (s, d);
        }
        return new Standing(On(px, map.MinX, map.MaxX), On(pz, map.MinZ, map.MaxZ), best!, Relation(w, a.Faction, best!.Owner));
    }

    static string Relation(World w, int? mine, int? owner)
    {
        if (owner is not int o) return "unclaimed";
        if (mine is not int m) return "neutral";
        if (o == m) return "own";
        if (Sim.AtWar(w, m, o)) return "enemy";
        if (Sim.Allied(w, m, o)) return "ally";
        return w.Vassals.Get(m)?.Lord == o || w.Vassals.Get(o)?.Lord == m ? "vassal" : "neutral";
    }

    JObj You(World w, Account a)
    {
        var seat = Citizens.SeatOf(w, a);
        var (f, m) = seat ?? default;
        var post = seat is not null ? Units.PostOf(w, f!, m!) : null;
        var at = WhereIs(w, a);
        var friends = new List<JNode>();
        if (seat is not null)
        {
            foreach (var b in w.Accounts.Values)
            {
                if (b == a || !b.Online || b.Faction != a.Faction || Citizens.SeatOf(w, b) is not var (g, n) || WhereIs(w, b) is not { } there) continue;
                friends.Add(new JObj().Add("name", HeroOf(b)).Add("role", RoleOf(w, g, n)).Add("x", there.X).Add("y", there.Y));
            }
        }
        return new JObj().Add("name", HeroOf(a)).Add("faction", Nation(f)).Add("role", S(seat is not null ? RoleOf(w, f!, m!) : null))
            .Add("noble", S(seat is not null ? Empires.NobleStyle(w, f!, m!) : null)).Add("house", S(!string.IsNullOrEmpty(m?.House) ? f?.Empire?.Dynasty : null))
            .Add("jailed", m?.Jail is not null).Add("post", post is not null ? Realm.ShowPost(post) : JNull.Instance)
            .Add("place", at is not null
                ? new JObj().Add("x", at.X).Add("y", at.Y).Add("site", at.Site.Id).Add("name", S(at.Site.Name)).Add("region", PublicMap.Regions[PublicMap.RegionOf(w, at.Site)].Name)
                    .Add("owner", Nation(at.Site.Owner is int o ? w.Factions.Get(o) : null)).Add("relation", at.Relation)
                : JNull.Instance)
            .Add("friends", new JArr(friends));
    }

    /// <summary>
    /// A character is chosen or made, and their nation: <c>{ name, character: id | null, newName, faction: { choice: keep | none | join | found, id } }</c>.
    /// All or nothing: when the nation refuses, no character is made and the old one stays.
    /// </summary>
    public JObj Play(World w, string? token, JsonNode? sent)
    {
        Need(sent is JsonObject, "bad_request", "a JSON object is required");
        var body = (JsonObject)sent!;
        var a = AccountOf(w, JsValue.IsString(body["name"], out string called) ? called : null, token);
        var here = Playing(w, a);
        Need(here?.Online == true, "offline", "connect to the game server first");
        if (here != a) Adopt(w, a!, here!);
        Sync(w, a!);

        bool made = body["character"] is null;
        var want = body["faction"] as JsonObject;
        string choice = want?["choice"] is null ? "keep" : JsValue.ToJsString(want["choice"]);
        Need(choice is "keep" or "none" or "join" or "found", "bad_choice", "faction.choice must be keep, none, join or found");
        var all = CharactersOf(a!)!;
        JsonObject? c;
        if (made)
        {
            string name = Citizens.CleanName(JsValue.IsString(body["newName"], out string typed) ? typed : null, 24);
            Need(name.EnumerateRunes().Count() >= 2, "bad_name", "the name needs at least 2 letters");
            Need(all.Count < MostCharacters, "too_many", $"at most {MostCharacters} characters each season");
            foreach (var o in w.Accounts.Values) Need(CharactersOf(o)?.OfType<JsonObject>().Any(x => SameName(NameOf(x), name)) != true, "name_taken", "another character has that name");
            c = Make(w, name);
        }
        else
        {
            c = JsValue.IsNumber(body["character"], out double id) ? all.OfType<JsonObject>().FirstOrDefault(x => IdOf(x) == id) : null;
            Need(c is not null, "no_character", "unknown character");
        }

        var before = (a!.Faction, a.Member, Character: a.Data["character"]?.DeepClone(), Site: a.Data["site"]?.DeepClone());
        var was = new Account(new JsonObject { ["faction"] = a.Faction, ["member"] = a.Member });
        bool joins = choice is "join" or "found";
        Need(!joins || Persist.IntOrNull(c!["faction"]) is null, "already_member", "this character already belongs to a nation");
        a.Faction = Persist.IntOrNull(c!["faction"]);
        a.Member = Persist.IntOrNull(c["member"]);
        a.Data["character"] = IdOf(c);
        try
        {
            if (choice == "found")
            {
                Need(Banners.Clean(want!["banner"]) is not null, "needs_banner", "choose a banner for the nation");
                var need = Banners.Founding;
                Need(false, "needs_town", $"a nation is founded from your own town in Kenshi: at least {need.Buildings} buildings and {need.People} people of yours there");
            }
            if (choice == "join")
            {
                Citizens.Enlist(w, a, JsValue.IsNumber(want!["id"], out double id) && Math.Abs(id) <= int.MaxValue && double.IsInteger(id) ? (int)id : -1, NameOf(c));
                var f = w.Factions.Get(a.Faction!.Value)!;
                var spawn = new JsonObject { ["faction"] = f.Id, ["site"] = f.Capital };
                if (f.Extra?["home"] is JsonObject home) (spawn["x"], spawn["y"], spawn["z"]) = (home["x"]?.DeepClone(), home["y"]?.DeepClone(), home["z"]?.DeepClone());
                else if ((w.Extra?["ground"] as JsonObject)?[f.Capital.ToString(CultureInfo.InvariantCulture)] is JsonObject at) (spawn["x"], spawn["y"], spawn["z"]) = (at["x"]?.DeepClone(), at["y"]?.DeepClone(), at["z"]?.DeepClone());
                else spawn["unknown"] = true;
                c["spawn"] = spawn; // the capital, where somebody has stood before
            }
        }
        catch
        {
            (a.Faction, a.Member) = (before.Faction, before.Member);
            a.Data["character"] = before.Character;
            a.Data["site"] = before.Site;
            throw;
        }
        if (made) all.Add((JsonNode)c);
        if (Persist.IntOrNull(before.Character) != IdOf(c)) // the other character goes to sleep
        {
            a.Data["site"] = null;
            Citizens.Presence(w, was, false);
            Citizens.Presence(w, a, true);
        }
        c["faction"] = a.Faction;
        c["member"] = a.Member;
        c["played"] = now();
        if (a.Data["key"] is null) a.Data["key"] = Hash(token!);
        return new JObj().Add("season", Season(w)).Add("created", made).Add("character", Show(w, c));
    }

    /// <summary>
    /// The owner of a name, at the game, with a character of a nation: who may look into its government, its tents, and give orders.
    /// </summary>
    (Account Account, Faction Nation, Member Member) Commander(World w, string? name, string? token)
    {
        var a = AccountOf(w, name, token);
        var here = Playing(w, a);
        Need(here?.Online == true, "offline", "connect to the game server first");
        Need(KeyOf(a!) is not null && here == a, "no_character", "choose a character first");
        Sync(w, a!);
        Need(a!.Faction is not null, "no_faction", "you are not in a faction");
        var seat = Citizens.SeatOf(w, a);
        Need(seat is not null, "no_faction", "you are no longer a member");
        return (a, seat!.Value.Nation, seat.Value.Member);
    }

    static (string? Name, JsonObject Body) Body(JsonNode? sent)
    {
        Need(sent is JsonObject, "bad_request", "a JSON object is required");
        var body = (JsonObject)sent!;
        return (JsValue.IsString(body["name"], out string name) ? name : null, body);
    }

    public JObj RealmOf(World w, string? name, string? token)
    {
        var (_, f, m) = Commander(w, name, token);
        return Realm.Of(w, f, m);
    }

    /// <returns>The answer, as JSON text.</returns>
    public string Order(World w, string? token, JsonNode? sent)
    {
        var (name, body) = Body(sent);
        var (a, _, _) = Commander(w, name, token);
        return $"{{\"order\":{Citizens.Order(w, a, body["order"]).ToJson()}}}";
    }

    /// <param name="army">Whose tent; null or empty: the tables they may stand at.</param>
    public JObj Table(World w, string? name, string? token, string? army)
    {
        var (_, f, _) = Commander(w, name, token);
        WarTables.Sweep(w);
        return string.IsNullOrEmpty(army) ? new JObj().Add("tables", WarTables.For(w, f)) : WarTables.View(w, f, JsValue.StringToNumber(army));
    }

    public JObj EditTable(World w, string? token, JsonNode? sent)
    {
        var (name, body) = Body(sent);
        var (_, f, m) = Commander(w, name, token);
        WarTables.Sweep(w);
        return WarTables.Edit(w, f, m, body.ContainsKey("army") ? JsValue.ToNumber(body["army"]) : double.NaN, body["edit"]);
    }
}
