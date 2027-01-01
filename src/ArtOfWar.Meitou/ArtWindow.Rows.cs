using ArtOfWar.Core.Hosting.Desk;
using Meitou.Game.Ui;

namespace ArtOfWar.MeitouMod;

internal sealed partial class ArtWindow
{
    sealed partial class Painter
    {
        /// <summary>
        /// A column: a sheet with its title, and its rows in a list that scrolls.
        /// </summary>
        UiNode Column(Column column, float x, float y, float w, float h)
        {
            float u = _u, inner = w - 2, pad = 10 * u, wide = inner - 2 * pad - 14; // 14: the game's scroll bar
            var sheet = Box($"{column.Id}.sheet", _look.Panel, new(new(-2, 1), new(-2, 1), 1, 1),
                Text($"{column.Id}.han", column.Han, At(pad, 5 * u, 30 * u, 28 * u), 1.35f, Theme.Cinnabar), Text($"{column.Id}.title", Cut(column.Title, inner - 2 * pad - 32 * u, 1.2f), At(pad + 30 * u, 7 * u, inner - pad - 30 * u, 24 * u), 1.2f, Theme.PaperInk),
                Box($"{column.Id}.rule", _look.Rule, At(pad, 33 * u, inner - 2 * pad, Math.Max(1, u))));
            var list = new UiNode(Name($"{column.Id}.{_desk.Sight}.list"), UiNodeKind.ScrollView) { Placement = At(pad, 39 * u, inner - 2 * pad + 6 * u, h - 2 - 44 * u), Style = _look.Clear, Flow = UiFlow.Column, Gap = 5 * u, ScrollStep = 48 * u };
            foreach (var row in column.Rows) list.Children.Add(Row(column.Id, row, wide));
            sheet.Children.Add(list);
            return Box($"{column.Id}.column", _look.Edge, At(x, y, w, h), sheet);
        }

        UiNode Row(string column, Row row, float w)
        {
            string id = $"{column}/{row.Id}";
            return row.Kind switch
            {
                RowKind.Text => Lines(id, row.Text, w, 0.95f, Theme.Ink(row.Tone)),
                RowKind.Head => HeadRow(id, row, w),
                RowKind.Fact => FactRow(id, row, w),
                RowKind.Field => FieldRow(id, row, w),
                RowKind.Presses => Grid(id, row.Presses, row.Across, w, 0),
                _ => CardRow(id, row, w),
            };
        }

        UiNode Lines(string id, string text, float w, float size, System.Numerics.Vector4 ink)
        {
            var lines = Wrap(text, w, size, 40);
            float line = LineOf(size) * _u;
            var box = Box(id, _look.Clear, new(w, line * Math.Max(1, lines.Count) + 2 * _u));
            for (int i = 0; i < lines.Count; i++) box.Children.Add(Text($"{id}.{i}", lines[i], At(0, i * line, w + 4, line + 2 * _u), size, ink));
            return box;
        }

        UiNode HeadRow(string id, Row row, float w) => Box(id, _look.Clear, new(w, 26 * _u),
            Text($"{id}.text", Cut(row.Text, w, 1.02f), At(0, 4 * _u, w, 20 * _u), 1.02f, Theme.RedDeep), Box($"{id}.line", _look.Rule, At(0, 24 * _u, w, Math.Max(1, _u))));

        UiNode FactRow(string id, Row row, float w)
        {
            float u = _u, value = Math.Min(WidthOf(row.Value, 0.95f), w * 0.72f), name = w - value - 8 * u;
            var lines = Wrap(row.Value, value + 1, 0.95f, 6);
            float line = LineOf(0.95f) * u, h = line * Math.Max(1, lines.Count) + (row.Part is null ? 2 : 9) * u;
            var box = Box(id, _look.Clear, new(w, h), Text($"{id}.name", Cut(row.Text, name, 0.95f), At(0, 0, name + 6 * u, line + 2 * u), 0.95f, Theme.Mute, tip: WidthOf(row.Text, 0.95f) > name ? row.Text : ""));
            for (int i = 0; i < lines.Count; i++) box.Children.Add(Text($"{id}.value.{i}", lines[i], At(0, i * line, w, line + 2 * u), 0.95f, Theme.Ink(row.MoreTone), _look.Right));
            if (row.Part is double part) box.Children.Add(Meter(id, part, row.MoreTone, 0, h - 7 * u, w));
            return box;
        }

        /// <summary>
        /// A nation's banner: a cloth of its colour, its stripe, and the character of its emblem in ink.
        /// </summary>
        IEnumerable<UiNode> Banner(string id, BannerFace face, float x, float y, float w)
        {
            const float Cell = 1f / BannerFace.Across;
            float column = face.Glyph % BannerFace.Across * Cell, line = face.Glyph / BannerFace.Across * Cell, stripe = face.Stripe is null ? 0 : w * 0.11f;
            yield return Picture($"{id}.banner", _look.Picture("banner"), At(x, y, w, w * 1.3f), Theme.Of(face.Field));
            if (face.Stripe is { } colour) yield return Picture($"{id}.stripe", _look.Picture("plain"), At(x + w * 0.05f, y + w * 0.05f, w * 0.9f, stripe), Theme.Of(colour));
            yield return new UiNode(Name($"{id}.han"), UiNodeKind.Image)
            {
                Image = _look.Picture("banner-han"), ImageCrop = UiImageCrop.Uv(column, line, column + Cell, line + Cell), Tint = Theme.Of(face.Ink), Placement = At(x + w * 0.06f, y + w * 0.07f + stripe, w * 0.88f, w * 0.88f),
            };
        }

        /// <summary>
        /// A gauge of an old machine: lit segments on a dark strip.
        /// </summary>
        UiNode Meter(string id, double part, Tone tone, float x, float y, float w)
        {
            float full = w * (float)Math.Clamp(double.IsFinite(part) ? part : 0, 0, 1);
            var track = Box($"{id}.meter", _look.Track, At(x, y, w, 5 * _u));
            if (full >= 1) track.Children.Add(Box($"{id}.meter.full", _look.Bar(tone), At(0, 0, full, 5 * _u)));
            track.Children.Add(Picture($"{id}.meter.gaps", _look.Picture("gaps"), At(0, 0, w, 5 * _u), Theme.Gauge));
            return track;
        }

        UiNode FieldRow(string id, Row row, float w)
        {
            float u = _u, name = row.Text.Length == 0 ? 0 : Math.Min(w * 0.45f, WidthOf(row.Text, 0.95f) + 10 * u);
            var box = Box(id, _look.Clear, new(w, 28 * u));
            if (name > 0) box.Children.Add(Text($"{id}.name", row.Text, At(0, 5 * u, name, 20 * u), 0.95f, Theme.Mute));
            if (row.Type is { } type) _own._typed[id] = type;
            if (row.Enter is { } enter) Does(id, enter);
            box.Children.Add(new UiNode(Name($"{id}.field"), UiNodeKind.TextBox) { Text = row.Typed, Style = _look.Field, TextScale = Size(0.95f), MaxLength = row.Most, Focus = row.Id == "typed", Action = _own._act, Argument = id, Placement = At(name, 0, w - name, 27 * u) });
            return box;
        }

        /// <summary>
        /// Buttons in rows of <paramref name="across"/>; one whose words need more room gets a row to itself.
        /// </summary>
        UiNode Grid(string id, IReadOnlyList<Press> presses, int across, float w, float x, float height = 27)
        {
            float u = _u, gap = 5 * u, h = height * u, each = (w - gap * (across - 1)) / across;
            var box = Box($"{id}.grid", _look.Clear, new(w, 0));
            int column = 0;
            float top = 0;
            var placed = new List<UiNode>();
            for (int i = 0; i < presses.Count; i++)
            {
                bool wide = across > 1 && WidthOf(presses[i].Text, 0.92f) + 10 * u > each;
                if (wide && column > 0 || column == across) (column, top) = (0, top + h + gap);
                bool alone = column == 0 && (wide || i == presses.Count - 1 && across == 2 && presses.Count == 1);
                float bw = wide ? w : alone ? Math.Min(w, Math.Max(each, WidthOf(presses[i].Text, 0.92f) + 24 * u)) : each;
                placed.Add(Button($"{id}/{presses[i].Id}", presses[i], At(column * (each + gap), top, bw, h), bw));
                if (wide) (column, top) = (0, top + h + gap);
                else column++;
            }
            float total = column > 0 ? top + h : Math.Max(0, top - gap);
            box = Box($"{id}.grid", _look.Clear, new(w, Math.Max(1, total), x));
            box.Children.AddRange(placed);
            return box;
        }

        /// <summary>
        /// A card: a colour at its edge, a title with a figure at the right, a line or two beneath, a measure, and its buttons (one stands at its right).
        /// </summary>
        UiNode CardRow(string id, Row row, float w)
        {
            float u = _u, left = (row.Banner is not null ? 44 : row.Colour is null ? 9 : 14) * u, beside = row.Presses.Count > 0 && row.Across == 1 ? Math.Min(w * 0.36f, row.Presses.Max(p => WidthOf(p.Text, 0.92f)) + 20 * u) : 0;
            float room = w - left - 8 * u - (beside > 0 ? beside + 8 * u : 0), value = Math.Min(room * 0.6f, WidthOf(row.Value, 0.92f)), title = room - (value > 0 ? value + 8 * u : 0);
            var names = Wrap(row.Text, title, 1, 2);
            var more = row.More.Length == 0 ? [] : Wrap(row.More, room, 0.85f, 6);
            float y = 5 * u, line = LineOf(1) * u, small = LineOf(0.85f) * u;
            var inside = new List<UiNode>();
            if (row.Banner is { } banner) inside.AddRange(Banner(id, banner, 7 * u, 5 * u, 30 * u));
            else if (row.Colour is { } colour) inside.Add(Picture($"{id}.colour", _look.Picture("stone"), At(3 * u, 5 * u, 7 * u, 14 * u), Theme.Of(colour)));
            for (int i = 0; i < names.Count; i++) inside.Add(Text($"{id}.text.{i}", names[i], At(left, y + i * line, title + 6 * u, line + 2 * u), 1, Theme.Ink(row.Tone)));
            if (value > 0) inside.Add(Text($"{id}.value", Cut(row.Value, value + 1, 0.92f), At(left, y + 1 * u, room, line + 2 * u), 0.92f, Theme.OldGold, _look.Right));
            y += Math.Max(1, names.Count) * line;
            for (int i = 0; i < more.Count; i++) inside.Add(Text($"{id}.more.{i}", more[i], At(left, y + i * small, room + 6 * u, small + 2 * u), 0.85f, Theme.Ink(row.MoreTone)));
            y += more.Count * small + 5 * u;
            if (row.Part is double part)
            {
                inside.Add(Meter(id, part, Tone.Plain, left, y - 1 * u, room));
                y += 8 * u;
            }
            if (beside > 0)
            {
                y = Math.Max(y, (row.Presses.Count * 30 + 6) * u);
                for (int i = 0; i < row.Presses.Count; i++) inside.Add(Button($"{id}/{row.Presses[i].Id}", row.Presses[i], At(w - 2 - beside - 5 * u, (4 + i * 30) * u, beside, 26 * u), beside));
            }
            else if (row.Presses.Count > 0)
            {
                var grid = Grid(id, row.Presses, row.Across, w - left - 8 * u, left, 25);
                inside.Add(new UiNode(Name($"{id}.presses")) { Style = _look.Clear, Placement = At(0, y, w, grid.Placement.Height.Pixels), Children = { grid } });
                y += grid.Placement.Height.Pixels + 6 * u;
            }
            var face = new UiNode(Name($"{id}.face"), row.Run is null ? UiNodeKind.Panel : UiNodeKind.Button)
            {
                Placement = new(new(-2, 1), new(-2, 1), 1, 1), Style = row.Chosen ? _look.CardChosen : row.Run is null ? _look.Card : _look.CardOpen, Action = row.Run is null ? "" : _own._act, Argument = row.Run is { } run ? Does(id, run) : "",
            };
            face.Children.AddRange(inside);
            return Box(id, row.Chosen ? _look.Frame : _look.Edge, new(w, y + 2), face);
        }
    }
}
