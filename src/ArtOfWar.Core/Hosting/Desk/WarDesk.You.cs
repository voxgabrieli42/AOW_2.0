using System.Text.Json;

namespace ArtOfWar.Core.Hosting.Desk;

public sealed partial class WarDesk
{
    string _newName = "", _newNation = "";

    JsonElement? Me => News?.Me;

    IReadOnlyList<Column> YouPage() => [new("self", "将", "You", 1, SelfRows()), new("service", "国", Nation is null ? "Enter a nation" : NationName(Nation), 1, ServiceRows())];

    List<Row> SelfRows()
    {
        var rows = new List<Row>();
        var you = Realm.At("you");
        if (you.IsObject())
        {
            rows.Add(new Row("who", RowKind.Card, you.Str("name")) { More = you.Str("style"), MoreTone = Tone.Gold, Chosen = true });
            rows.Add(Fact("rank", "Rank", Words.Name(you.Str("rank"))));
            if (you.Has("office")) rows.Add(Fact("office", "Office", Words.Of(Words.Offices, you.Str("office")), Tone.Gold));
            if (you.At("post") is { ValueKind: JsonValueKind.Object } post) rows.Add(Fact("post", "Serves as", $"{Words.Name(post.Str("as"))} in {(post.Has("armyName") ? post.Str("armyName") : "an army")}"));
            if (you.Has("jailed")) rows.Add(Text("jail", "You are locked up, and can give no orders.", Tone.Bad));
        }
        else if (You is { } citizen) rows.Add(new Row("who", RowKind.Card, citizen.Name) { More = citizen.Title, MoreTone = Tone.Gold, Chosen = true });
        else rows.Add(Text("who", "You serve no nation yet.", Tone.Mute));

        if (!_linked)
        {
            rows.Add(Text("client", $"Your characters: {Needs}", Tone.Mute));
            return rows;
        }
        if (Me is not { } me)
        {
            rows.Add(Text("asking", News!.Problem.Length > 0 ? $"{News.Problem}." : "Asking the server…", Tone.Mute));
            return rows;
        }
        if (me.At("season").IsObject()) rows.Add(Fact("season", $"Season {me.At("season").Num("n")}", $"ends in {Math.Max(0, me.At("season").Num("secondsLeft") / 86400)} days"));
        var all = me.List("characters").ToList();
        int? playing = me.Whole("character");
        rows.Add(Head("characters", $"Your characters · {all.Count} of {me.Num("most")}"));
        foreach (var c in all)
        {
            int id = c.Id();
            rows.Add(new Row($"character.{id}", RowKind.Card, c.Str("name"))
            {
                Chosen = id == playing, More = c.At("faction").IsObject() ? $"{(c.Has("title") ? c.Str("title") : Words.Name(c.Str("rank")))} of {c.At("faction").Str("name")}" : "serves no nation",
                Presses = id == playing ? [] : [new($"play.{id}", "Play", () => Wish(new PlayWish(id, null, null)))], Across = 1,
            });
        }
        if (all.Count < me.Num("most"))
        {
            rows.Add(Head("new", "A new character"));
            rows.Add(new Row("new.name", RowKind.Field, "Name") { Typed = _newName, Type = t => _newName = t, Enter = Make });
            rows.Add(Buttons("new.go", new Press("new.make", "Begin as this person", Make, Main: all.Count == 0)));
        }
        return rows;
    }

    void Make()
    {
        string name = _newName.Trim();
        if (name.Length < 2)
        {
            Say("The name needs at least 2 letters.", false);
            return;
        }
        _newName = "";
        Wish(new PlayWish(null, name, null));
    }

    List<Row> ServiceRows()
    {
        var rows = new List<Row>();
        if (View!.Nation(Nation) is { } mine)
        {
            rows.AddRange(NationRows(mine));
            if (View.Served) rows.Add(Text("leave", "The nations of this server are led from the client's Hall: a nation is left there.", Tone.Mute));
            else rows.Add(Buttons("leave", new Press("leave.go", "Leave this nation", () => Begin([], [Sure($"Leave {mine.Name}? Your rank and your office are lost.", "Yes, leave")], _ => Wish(new CitizenWish(new(CitizenAct.Resign)))))));
            return rows;
        }

        rows.Add(Text("welcome", "Choose your nation here, in the Hall of the Art Of War client, or with nation in the console."));
        int? character = Me?.Whole("character");
        if (_linked && character is null)
        {
            rows.Add(Text("first", "Choose or make a character first.", Tone.Mute));
            return rows;
        }
        rows.Add(Head("open", "Nations that take recruits"));
        rows.AddRange(OrdersPanel.Open(View).OrderByDescending(n => n.Standing.Score).ThenBy(n => n.Id).Select(n => new Row($"open.{n.Id}", RowKind.Card, n.Name)
        {
            More = $"{n.Leader} · {Places(n.Places)}", Value = Told.N(n.Standing.Score), Colour = n.Colour, Across = 1,
            Presses = [new($"join.{n.Id}", "Join", () => Wish(_linked ? new PlayWish(character, null, n.Id) : new CitizenWish(new(CitizenAct.Enlist, n.Id))))],
        }));
        if (View.Served) return rows; // founded in the client's Hall there
        rows.Insert(0, Head("found", "A nation of your own"));
        rows.Insert(1, Text("found.how", $"It is founded from your own town in Kenshi: {Banners.Founding.Buildings} buildings and {Banners.Founding.People} people of yours there.", Tone.Mute));
        rows.Insert(2, new Row("found.name", RowKind.Field, "Its name") { Typed = _newNation, Type = t => _newNation = t, Enter = Found });
        rows.Insert(3, Buttons("found.go", new Press("found.make", "Found it", Found)));
        return rows;
    }

    void Found()
    {
        string name = _newNation.Trim();
        if (name.Length < 2) Say("The nation needs a name.", false);
        else Wish(new CitizenWish(new(CitizenAct.Found, 0, name)));
    }
}
