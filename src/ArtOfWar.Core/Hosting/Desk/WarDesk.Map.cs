using System.Text.Json;
namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// A nation's armies at one point of the map. They stand above their place, each further nation's above the last: <paramref name="Up"/> pixels at
/// <see cref="WarDesk.Unit"/> 1.
/// </summary>
public sealed record ArmyMark(IReadOnlyList<ArmyView> Armies, double X, double Y, double Up)
{
    public ArmyView First => Armies[0];

    public double Troops => Armies.Sum(a => a.Troops);
}

public sealed partial class WarDesk
{
    /// <summary>How high above its place an army's flag is, and how near to a mark a click has to be, in pixels at <see cref="Unit"/> 1.</summary>
    const double ArmyUp = 20, NextUp = 18, Near = 13;

    int? _place, _nation;
    int? _event;
    StrategicView? _marksOf;
    List<ArmyMark> _marks = [];

    public int? ChosenPlace => _place;

    /// <summary>
    /// The armies on the map, a mark for what each nation has at a point.
    /// </summary>
    public IReadOnlyList<ArmyMark> Armies()
    {
        if (ReferenceEquals(View, _marksOf)) return _marks;

        (_marksOf, _marks) = (View, []);
        foreach (var here in (View?.Armies ?? []).GroupBy(a => (a.MapX, a.MapY)))
        {
            double up = ArmyUp;
            foreach (var camp in here.GroupBy(a => a.Faction))
            {
                _marks.Add(new([.. camp.OrderByDescending(a => a.Troops).ThenBy(a => a.Id)], here.Key.MapX, here.Key.MapY, up));
                up += NextUp;
            }
        }
        return _marks;
    }

    // ───────────── The pointer ─────────────

    double Away(double mx, double my, double x, double y, double up = 0)
    {
        double dx = (mx - x) * Chart.Scale, dy = (my - y) * Chart.Scale + up * Unit;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// Where the player and their nation's other players stand, as the map API told this player over their own link, in the view's fractions of the
    /// game's map; none without one.
    /// </summary>
    public IReadOnlyList<(string Name, double X, double Y, bool Self)> Standers()
    {
        var marks = new List<(string, double, double, bool)>();
        if (News?.Ground is not { } ground) return marks; // the API speaks in points of the strategic map

        void Add(string name, JsonElement at, bool self)
        {
            var (x, y) = ground.ToMap(at.Amount("x"), at.Amount("y"));
            marks.Add((name, x, y, self));
        }

        var me = News.Me.At("you");
        var place = me.At("place");
        if (place.IsObject()) Add(me.Str("name"), place, true);
        foreach (var friend in me.List("friends")) Add(friend.Str("name"), friend, false);
        return marks;
    }

    ArmyMark? ArmyAt(double x, double y) => Armies().Where(a => Away(x, y, a.X, a.Y, a.Up) < Near * Unit).MinBy(a => Away(x, y, a.X, a.Y, a.Up));

    PlaceView? PlaceAt(double x, double y) => View!.Places.Where(p => Away(x, y, p.MapX, p.MapY) < Near * Unit).MinBy(p => Away(x, y, p.MapX, p.MapY));

    /// <summary>
    /// The place somebody means who points there: the mark under the pointer, an army's place, or else the place whose land it is.
    /// </summary>
    public PlaceView? Meant(double x, double y)
    {
        if (View is null || View.Places.Count == 0) return null;
        if (PlaceAt(x, y) is { } p) return p;
        if (ArmyAt(x, y) is { } a) return View.Places.FirstOrDefault(q => q.Id == a.First.Site);

        var near = View.Places.MinBy(q => Away(x, y, q.MapX, q.MapY))!;
        return Away(x, y, near.MapX, near.MapY) <= Lands.Reach * Chart.Scale ? near : null;
    }

    /// <summary>
    /// The left button at a point of the map; <paramref name="more"/>: with Shift, which adds to what is chosen.
    /// </summary>
    public void Click(double x, double y, bool more = false)
    {
        if (View is null) return;
        if (Errand?.Asking is { } q)
        {
            if (q.Places && Meant(x, y) is { } meant && q.Choices.FirstOrDefault(c => c.Value is int id && id == meant.Id) is { } choice) Answer(choice.Value);
            else if (q.Places) Say("That place does not fit.", false);
            return;
        }
        if (_table is not null)
        {
            ClickTable(x, y);
            return;
        }
        if (Page == DeskPage.Command)
        {
            ClickCommand(x, y, more);
            return;
        }
        _place = (PlaceAt(x, y) ?? Meant(x, y))?.Id;
        if (_place is int id2 && View.Places.First(p => p.Id == id2).Owner is int owner) _nation = owner;
    }

    /// <summary>
    /// What a pointer that rests on the map is told.
    /// </summary>
    public string Tip(double x, double y)
    {
        if (View is null) return "";
        if (_table is null && Page == DeskPage.Command && _armies.Count > 0 && Errand is null && Meant(x, y) is { } to)
        {
            return Peaceful(to) is { } other ? $"{to.Name}: at peace with {other.Name}. Right click: {(CanDeclare ? "declare war and march" : "they will not let you pass")}"
                : Hostile(to) ? $"Right click: attack {to.Name}" : $"Right click: march to {to.Name}";
        }
        if (ArmyAt(x, y) is { } m)
        {
            string armies = m.Armies.Count == 1 ? $"{m.First.Name}: {Told.N(m.Troops)} troops, {(m.First.InBattle ? "in battle" : Words.Name(m.First.Mission).ToLowerInvariant())}" : $"{m.Armies.Count} armies of {NationName(m.First.Faction)}: {Told.N(m.Troops)} troops";
            return armies;
        }
        return PlaceAt(x, y) is { } p ? $"{p.Name}, {p.Tier} of {NationName(p.Owner)}" : "";
    }

    // ───────────── The side of the map ─────────────

    /// <summary>
    /// The next (1) or the last (-1) event that happened somewhere, brought into the middle of the map.
    /// </summary>
    public void Step(int by)
    {
        var some = Happened();
        if (some.Count == 0) return;

        int at = some.FindIndex(e => e.Seq == _event);
        var next = some[at < 0 ? 0 : (at + by + some.Count) % some.Count];
        _event = next.Seq;
        Show(next);
    }

    List<NewsView> Happened() => View is null ? [] : [.. View.News.Where(e => e.Site is int s && s >= 0 && !PublicMap.IsHidden(e.Category)).OrderByDescending(e => e.Seq).Take(20)];

    void Show(NewsView e)
    {
        if (View!.Places.FirstOrDefault(p => p.Id == e.Site) is { } p) Look(p);
    }

    void Look(PlaceView p)
    {
        _place = p.Id;
        Chart.Focus(p.MapX, p.MapY, Math.Max(Chart.Zoom, 3));
    }

    Column MapSide()
    {
        var rows = new List<Row>();
        if (_place is int id && View!.Places.FirstOrDefault(p => p.Id == id) is { } place) PlaceRows(rows, place);
        else rows.Add(Text("hint", "Drag the map, turn the wheel to come closer, and click a place to read about it.", Tone.Mute));

        foreach (var b in View!.Battles.Take(6))
        {
            if (b == View.Battles[0]) rows.Add(Head("battles", $"Battles being fought · {View.Battles.Count}"));
            rows.Add(new Row($"battle.{b.Id}", RowKind.Card, PlaceName(b.Site)) { More = string.Join(" against ", b.Sides.Select(s => NationName(s))), Value = $"day {b.Start}", MoreTone = Tone.Bad, Run = () => { if (View.Places.FirstOrDefault(p => p.Id == b.Site) is { } p) Look(p); } });
        }
        var news = Happened();
        if (news.Count > 0) rows.Add(Head("events", "What happened lately"));
        rows.AddRange(news.Select(e => new Row($"event.{e.Seq}", RowKind.Card, PlaceName(e.Site))
        {
            More = e.Text, Value = $"day {e.Day}", Chosen = e.Seq == _event, Colour = View.Nation(e.Faction)?.Colour, Run = () => { _event = e.Seq; Show(e); },
        }));
        return new("side", "沙", "The map", 1, rows);
    }

    void PlaceRows(List<Row> rows, PlaceView p)
    {
        var owner = View!.Nation(p.Owner);
        rows.Add(new Row("place", RowKind.Card, p.Name) { More = $"{Words.Name(p.Tier)}{(p.Capital ? ", a capital" : "")}", Value = p.Besieged ? "under siege" : "", Tone = Tone.Plain, Colour = owner?.Colour, Chosen = true });
        rows.Add(Fact("place.owner", "Nation", owner?.Name ?? "nobody", Tone.Gold));
        rows.Add(Fact("place.garrison", "Garrison", Told.N(p.Garrison)));
        if (p.People is double people) rows.Add(Fact("place.people", "People", Told.N(people)));
        if (p.Terrain.Length > 0) rows.Add(Fact("place.ground", "Ground", Words.Name(p.Terrain)));
        if (p.Colony is not null) rows.Add(Fact("place.colony", "Colony", Words.Name(p.Colony)));
        if (owner is not null) rows.Add(Buttons("place.go", new Press("place.nation", "About this nation", () => { _nation = owner.Id; Turn(DeskPage.Realm); })));
        foreach (var a in View.Armies.Where(a => a.Site == p.Id).OrderByDescending(a => a.Troops).Take(6))
        {
            rows.Add(new Row($"here.{a.Id}", RowKind.Card, a.Name) { Value = Told.N(a.Troops), More = $"{Words.Name(a.Mission)} · morale {Told.N(a.Morale)}", Colour = View.Nation(a.Faction)?.Colour });
        }
    }
}
