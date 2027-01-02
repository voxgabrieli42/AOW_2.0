namespace ArtOfWar.Core.Hosting.Desk;

public sealed partial class WarDesk
{
    /// <summary>The nations, the strongest first.</summary>
    IEnumerable<NationView> Ranked => View!.Nations.Where(n => n.Places > 0).OrderByDescending(n => n.Standing.Score).ThenByDescending(n => n.Places).ThenBy(n => n.Id);

    public RealmTab RealmTab { get; private set; }

    IReadOnlyList<Press> RealmTabs()
    {
        if (View is null || Errand is not null) return [];

        Press To(RealmTab tab) => new($"tab.{tab}", $"{tab}", () => (RealmTab, _said) = (tab, ""), RealmTab == tab);
        return [To(RealmTab.Factions), To(RealmTab.Reputation)];
    }

    IReadOnlyList<Column> RealmPage()
    {
        if (RealmTab == RealmTab.Reputation) return ReputationPage();

        var all = Ranked.ToList();
        if (all.Count == 0) return [new("nations", "天", "Nations", 1, [Text("none", "No nation is left in the desert.", Tone.Mute)])];

        var chosen = View!.Nation(_nation) ?? View.Nation(Nation) ?? all[0];
        double best = Math.Max(1, all[0].Standing.Score);
        var list = all.Select((n, i) => new Row($"nation.{n.Id}", RowKind.Card, $"{i + 1}. {n.Name}")
        {
            Value = Told.N(n.Standing.Score), Colour = n.Colour, Banner = BannerFace.Of(n), Chosen = n.Id == chosen.Id, Part = n.Standing.Score / best, Run = () => _nation = n.Id,
            More = $"{n.Leader} · {Places(n.Places)}{(n.Empire ? " · empire" : "")}{(n.Id == Nation ? " · yours" : n.Ai ? "" : " · led by a player")}",
        }).ToList();
        return [new("nations", "天", $"Nations by power · {all.Count}", 1.15, list), new("nation", "国", chosen.Name, 1, NationRows(chosen))];
    }

    // ───────────── Reputation ─────────────

    IReadOnlyList<Column> ReputationPage() => [new("standing", "将", "Where you stand", 0.9, StandingRows()), new("bounties", "战", "Bounties", 1, BountyRows()),
        new("relations", "天", View!.Nation(Nation) is null ? "The nations" : "Your nation and the others", 1.1, RelationRows())];

    List<Row> StandingRows()
    {
        var you = Realm.At("you");
        var rows = new List<Row>();
        string name = you.IsObject() ? you.Str("name") : You?.Name ?? "";
        if (name.Length > 0) rows.Add(Fact("who", "Character", name));
        var mine = View!.Nation(Nation);
        rows.Add(Fact("nation", "Nation", mine?.Name ?? "none", mine is null ? Tone.Mute : Tone.Gold));
        string post = you.IsObject() ? you.Str("style") : You?.Title ?? "";
        if (post.Length > 0) rows.Add(Fact("post", "Post", post));
        var me = News?.Me.At("you") ?? default; // what only this player is told, over their own link
        var place = me.At("place");
        if (place.IsObject()) rows.Add(Fact("ground", "Standing on", $"{place.Str("name")}, {place.Str("region")} ({Words.Name(place.Str("relation")).ToLowerInvariant()})",
            place.Str("relation") == "enemy" ? Tone.Bad : place.Str("relation") is "own" or "ally" ? Tone.Good : Tone.Plain));
        if (me.Has("house")) rows.Add(Fact("house", "House", me.Str("house"), Tone.Gold));
        if (you.IsObject()) rows.Add(Fact("jail", "Jail", you.Has("jailed") ? "jailed" : "free", you.Has("jailed") ? Tone.Bad : Tone.Good));
        if (mine is not null) rows.Add(Fact("power", "Your nation's power", $"{Told.N(mine.Standing.Score)} of 1,000", Tone.Gold, mine.Standing.Score / 1000.0));
        return rows;
    }

    /// <summary>
    /// The prices put on leaders' heads, from the news: of the player's nation when they serve one, of anybody otherwise; the latest first.
    /// </summary>
    List<Row> BountyRows()
    {
        var mine = View!.Nation(Nation);
        var rows = View.News.Where(e => e.Category == "bounty" && (mine is null || e.Faction == mine.Id || e.Text.Contains(mine.Name, StringComparison.Ordinal)))
            .OrderByDescending(e => e.Seq).Select(e => Text($"bounty.{e.Seq}", $"Day {e.Day}. {e.Text}")).ToList();
        if (rows.Count == 0) rows.Add(Text("none", mine is null ? "No bounties in the latest news." : "No price on your nation's head in the latest news.", Tone.Mute));
        return rows;
    }

    List<Row> RelationRows()
    {
        var mine = View!.Nation(Nation);
        (string Word, Tone Tone) With(NationView n) => mine is null ? (n.Empire ? "an empire" : Places(n.Places), Tone.Mute)
            : mine.Standing.Wars.Contains(n.Id) ? ("At war", Tone.Bad)
            : mine.Lord == n.Id ? ("Your lord", Tone.Gold)
            : n.Lord == mine.Id ? ("Your vassal", Tone.Gold)
            : mine.Standing.Allies.Contains(n.Id) ? ("Allied", Tone.Good)
            : ("Neutral", Tone.Mute);

        return [.. Ranked.Where(n => n.Id != mine?.Id).Select(n =>
        {
            var (word, tone) = With(n);
            return new Row($"relation.{n.Id}", RowKind.Card, n.Name)
            {
                More = word, MoreTone = tone, Value = Told.N(n.Standing.Score), Colour = n.Colour, Banner = BannerFace.Of(n),
                Run = () => (_nation, RealmTab) = (n.Id, RealmTab.Factions),
            };
        })];
    }

    List<Row> NationRows(NationView n)
    {
        var s = n.Standing;
        var rows = new List<Row>
        {
            Fact("ruler", "Ruler", n.Leader.Length > 0 ? n.Leader : "nobody", Tone.Gold),
            Fact("power", "Power", $"{Told.N(s.Score)} of 1,000", Tone.Gold, s.Score / 1000.0),
            Fact("military", "Arms", $"{s.Military} of 300", part: s.Military / 300.0),
            Fact("territory", "Land", $"{s.Territory} of 250", part: s.Territory / 250.0),
            Fact("economy", "Wealth", $"{s.Economy} of 200", part: s.Economy / 200.0),
            Fact("diplomacy", "Diplomacy", $"{s.Diplomacy} of 150", part: s.Diplomacy / 150.0),
            Fact("trade", "Trade", $"{s.Trade} of 100", part: s.Trade / 100.0),
            Fact("troops", "Troops", Told.N(s.Troops)),
            Fact("treasury", "Treasury", Told.Cats(n.Treasury)),
            Fact("cohesion", "Unity", Told.N(n.Cohesion), Mood(n.Cohesion)),
        };
        if (n.Lord is int lord) rows.Add(Fact("lord", "Vassal of", NationName(lord)));
        if (s.Wars.Count > 0) rows.Add(Fact("wars", "At war with", string.Join(", ", s.Wars.Select(i => NationName(i))), Tone.Bad));
        if (s.Allies.Count > 0) rows.Add(Fact("allies", "Allied with", string.Join(", ", s.Allies.Select(i => NationName(i))), Tone.Good));

        var go = new List<Press>();
        if (View!.Places.FirstOrDefault(p => p.Id == n.Capital) is { } capital) go.Add(new("show", "Show on the map", () => { Turn(DeskPage.Map); Look(capital); }));
        if (Realm.List("abroad").Any(a => a.Id() == n.Id)) go.Add(new("deal", "Deal with them", () => { Turn(DeskPage.Court); Tab = CourtTab.Abroad; }));
        if (go.Count > 0) rows.Add(Buttons("go", go));
        return rows;
    }
}
