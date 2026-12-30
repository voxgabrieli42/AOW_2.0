using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// A piece on the war table where the map shows it: a mark at one point, or a line (or the edge of an area) through several.
/// </summary>
public sealed record TablePiece(int Id, string Kind, string Sign, bool Enemy, bool Mine, string Label, string By, IReadOnlyList<(double X, double Y)> Points, bool Area, bool Chosen);

public sealed partial class WarDesk
{
    int? _table, _piece;
    string _tool = "", _label = "";
    bool _enemy, _moving;
    readonly List<(double X, double Y)> _path = [];

    /// <summary>The army whose war table is open; its pieces are asked for.</summary>
    public int? TableArmy => _table;

    void OpenTable(int army)
    {
        LeaveTable();
        (_table, _panel.Army) = (army, army);
        if (View?.Armies.FirstOrDefault(a => a.Id == army) is { } a) Chart.Focus(a.MapX, a.MapY, Math.Max(Chart.Zoom, 3));
    }

    void LeaveTable()
    {
        (_table, _piece, _tool, _moving) = (null, null, "", false);
        _path.Clear();
    }

    /// <summary>
    /// The pieces on the open table, and the line being drawn.
    /// </summary>
    public IReadOnlyList<TablePiece> Pieces()
    {
        if (_table is null) return [];

        var pieces = new List<TablePiece>();
        if (News?.Table is { } table && table.Whole("army") == _table && News.Ground is { } ground)
        {
            foreach (var m in table.List("markers"))
            {
                static (double X, double Y)? Point(JsonElement at) => at.ValueKind == JsonValueKind.Array && at.GetArrayLength() == 2 && at[0].ValueKind == JsonValueKind.Number && at[1].ValueKind == JsonValueKind.Number ? (at[0].GetDouble(), at[1].GetDouble()) : null;
                var points = (m.At("path").ValueKind == JsonValueKind.Array ? m.List("path") : [m.At("at")]).Select(Point).OfType<(double X, double Y)>().Select(p => ground.ToMap(p.X, p.Y)).ToList();
                if (points.Count == 0) continue;
                string kind = m.Str("kind");
                pieces.Add(new(m.Id(), kind, Words.More(Words.Pieces, kind), m.Str("side") == "enemy", m.Is("mine"), m.Str("label"), m.Str("by"), points, kind == "occupation", m.Id() == _piece));
            }
        }
        if (_path.Count > 0) pieces.Add(new(-1, _tool, Words.More(Words.Pieces, _tool), _enemy, true, "", "", [.. _path], false, true));
        return pieces;
    }

    static JsonArray At((double X, double Y) p) => new(JsonValue.Create(p.X), JsonValue.Create(p.Y));

    void Edit(JsonObject edit)
    {
        if (_linked) Wish(new TableWish(_table!.Value, edit));
        else Wish(new CitizenWish(new(CitizenAct.Edit, _table!.Value, edit.ToJsonString())));
    }

    void ClickTable(double x, double y)
    {
        if (!_linked) // the game's own connection knows places, not points
        {
            if (_tool.Length == 0 && !_moving || Meant(x, y) is not { } place) return;
            _panel.Place = place.Id;
            _panel.Kind = _tool.Length > 0 ? _tool : _panel.Kind;
            _panel.Word = _label;
            Plain(_moving ? "move" : "mark");
            _moving = false;
            return;
        }
        if (News?.Ground is not { } ground) return;

        if (_moving && _piece is int moved)
        {
            _moving = false;
            Edit(new JsonObject { ["op"] = "move", ["id"] = moved, ["at"] = At(ground.FromMap(x, y)) });
        }
        else if (OrderForms.Points.Contains(_tool)) Edit(Add(new JsonObject { ["at"] = At(ground.FromMap(x, y)) }));
        else if (_tool.Length > 0)
        {
            if (_path.Count < WarTables.MostPoints) _path.Add((x, y));
        }
        else
        {
            _piece = Pieces().Where(p => p.Points.Min(q => Away(x, y, q.X, q.Y)) < Near * Unit * 1.3).MinBy(p => p.Points.Min(q => Away(x, y, q.X, q.Y)))?.Id;
            if (_piece is int id) _label = Pieces().First(p => p.Id == id).Label;
        }
    }

    JsonObject Add(JsonObject edit)
    {
        (edit["op"], edit["kind"], edit["side"], edit["label"]) = ("add", _tool, _enemy ? "enemy" : "own", _label.Trim());
        return edit;
    }

    void Finish()
    {
        int least = _tool == "occupation" ? 3 : 2;
        if (_path.Count < least)
        {
            Say($"Click at least {least} points on the map.", false);
            return;
        }
        var ground = News!.Ground!;
        Edit(Add(new JsonObject { ["path"] = new JsonArray([.. _path.Select(p => (JsonNode?)At(ground.FromMap(p.X, p.Y)))]) }));
        _path.Clear();
    }

    void Tool(string kind)
    {
        (_tool, _piece, _moving) = (_tool == kind ? "" : kind, null, false);
        _path.Clear();
    }

    Column TableSide()
    {
        var army = View!.Armies.FirstOrDefault(a => a.Id == _table);
        var rows = new List<Row>
        {
            Text("table.of", $"The war table of {army?.Name ?? "an army"}. Officers of its nation and its allies see it."),
            Buttons("table.end", new Press("table.close", "Leave the table", LeaveTable)),
        };
        if (_linked && News!.TableProblem.Length > 0) rows.Add(Text("table.problem", $"{News.TableProblem}.", Tone.Bad));

        rows.Add(Head("pieces", "Put a piece down"));
        string[] kinds = _linked ? [.. OrderForms.Points, .. OrderForms.Lines] : OrderForms.Points;
        rows.Add(new Row("tools", RowKind.Presses) { Across = 2, Presses = [.. kinds.Select(k => new Press($"tool.{k}", $"{Words.More(Words.Pieces, k)} {Words.Of(Words.Pieces, k)}", () => Tool(k), _tool == k))] });
        if (_linked) rows.Add(Buttons("side", new Press("side.own", "Ours", () => _enemy = false, !_enemy), new Press("side.enemy", "The enemy's", () => _enemy = true, _enemy)));
        rows.Add(new Row("label", RowKind.Field, "Label") { Typed = _label, Type = t => _label = t });
        if (OrderForms.Lines.Contains(_tool)) rows.Add(Buttons("line", new Press("line.end", $"Finish the line ({_path.Count})", Finish, Main: _path.Count > 1), new Press("line.no", "Start again", _path.Clear)));
        rows.Add(Text("table.how", _moving ? "Click where it goes." : _tool.Length == 0 ? "Click a piece on the map to choose it." : OrderForms.Points.Contains(_tool) ? "Click the map to put it down." : "Click the map from point to point, then finish.", Tone.Mute));

        if (_linked) PieceRows(rows);
        else PlainTable(rows);
        return new("side", "桌", "War table", 1, rows);
    }

    void PieceRows(List<Row> rows)
    {
        var all = Pieces().Where(p => p.Id >= 0).ToList();
        if (all.FirstOrDefault(p => p.Id == _piece) is { } p)
        {
            rows.Add(Head("piece", $"{Words.Of(Words.Pieces, p.Kind)}{(p.Label.Length > 0 ? $": {p.Label}" : "")}"));
            rows.Add(Fact("piece.by", "Put down by", p.By));
            if (p.Mine)
            {
                var l = new List<Press> { new("piece.label", "Give it this label", () => Edit(new JsonObject { ["op"] = "label", ["id"] = p.Id, ["label"] = _label.Trim() })), new("piece.remove", "Take it away", () => Edit(new JsonObject { ["op"] = "remove", ["id"] = p.Id })) };
                if (p.Points.Count == 1) l.Insert(0, new("piece.move", "Move it", () => (_moving, _tool) = (true, ""), _moving));
                rows.Add(Buttons("piece.do", l));
            }
        }
        rows.Add(Head("all", $"On the table · {all.Count}"));
        if (all.Any(x => x.Mine)) rows.Add(Buttons("clear", new Press("clear.go", "Clear our pieces", () => Begin([], [Sure("Take away every piece of your nation?", "Yes, clear them")], _ => Edit(new JsonObject { ["op"] = "clear" })))));
    }

    /// <summary>
    /// The table over the game's own connection: its pieces are listed among the player's messages, by number.
    /// </summary>
    void PlainTable(List<Row> rows)
    {
        rows.Add(Head("numbers", "Pieces by number"));
        rows.Add(Text("numbers.how", "Without the client the table's pieces are listed among your messages.", Tone.Mute));
        rows.Add(new Row("number", RowKind.Field, "Piece number") { Typed = _panel.Piece, Type = t => _panel.Piece = t });
        rows.Add(new Row("numbers.do", RowKind.Presses)
        {
            Across = 2,
            Presses =
            [
                new("numbers.view", "List them", () => Plain("view")), new("numbers.move", "Move it", () => (_moving, _tool) = (true, ""), _moving), new("numbers.label", "Label it", () => { _panel.Word = _label; Plain("label"); }),
                new("numbers.remove", "Take it away", () => Plain("remove")), new("numbers.clear", "Clear ours", () => Plain("clear")),
            ],
        });
    }

    void Plain(string what) => Ask(_panel.Table(what));

    void Ask((CitizenRequest? Request, string? Error) asked)
    {
        if (asked.Request is { } request) Wish(new CitizenWish(request));
        else Say(asked.Error ?? "", false);
    }
}
