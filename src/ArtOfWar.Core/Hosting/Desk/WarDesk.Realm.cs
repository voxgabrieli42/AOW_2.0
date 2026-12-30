namespace ArtOfWar.Core.Hosting.Desk;

public sealed partial class WarDesk
{
    /// <summary>The nations, the strongest first.</summary>
    IEnumerable<NationView> Ranked => View!.Nations.Where(n => n.Places > 0).OrderByDescending(n => n.Standing.Score).ThenByDescending(n => n.Places).ThenBy(n => n.Id);

    IReadOnlyList<Column> RealmPage()
    {
        var all = Ranked.ToList();
        if (all.Count == 0) return [new("nations", "天", "Nations", 1, [Text("none", "No nation is left in the desert.", Tone.Mute)])];

        var chosen = View!.Nation(_nation) ?? View.Nation(Nation) ?? all[0];
        double best = Math.Max(1, all[0].Standing.Score);
        var list = all.Select((n, i) => new Row($"nation.{n.Id}", RowKind.Card, $"{i + 1}. {n.Name}")
        {
            Value = Told.N(n.Standing.Score), Colour = n.Colour, Chosen = n.Id == chosen.Id, Part = n.Standing.Score / best, Run = () => _nation = n.Id,
            More = $"{n.Leader} · {n.Places} {(n.Places == 1 ? "place" : "places")}{(n.Empire ? " · empire" : "")}{(n.Id == Nation ? " · yours" : n.Ai ? "" : " · led by a player")}",
        }).ToList();
        return [new("nations", "天", $"Nations by power · {all.Count}", 1.15, list), new("nation", "國", chosen.Name, 1, NationRows(chosen))];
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
