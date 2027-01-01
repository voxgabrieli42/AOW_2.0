using System.Numerics;
using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;
using Meitou.Game.Ui;

namespace ArtOfWar.MeitouMod;

internal sealed partial class ArtWindow
{
    Lands? _lands;
    IReadOnlyList<PlaceView>? _landsOf;
    List<Stroke> _strokes = [];

    /// <summary>
    /// The nations' borders, made again only when the places are news.
    /// </summary>
    List<Stroke> Strokes()
    {
        var view = _desk.View!;
        if (ReferenceEquals(_landsOf, view.Places)) return _strokes;

        _landsOf = view.Places;
        _lands = Lands.Between(view.Places, _lands);
        return _strokes = _lands.Strokes([.. view.Places.Select(p => view.Nation(p.Owner) is null ? null : p.Owner)]);
    }

    sealed partial class Painter
    {
        /// <summary>
        /// The map: the game's own under thin paper when the client has a picture of it, the nations' borders, places, armies, battles, and the open war table.
        /// </summary>
        UiNode Map(float w, float h, (float X, float Y) corner)
        {
            var chart = _desk.Chart;
            chart.Frame(w, h);
            _own._map = corner;
            var view = _desk.View!;
            float u = _u;
            var map = new UiNode(Name("map"))
            {
                Style = _look.Clear, Placement = At(0, 0, w, h), Action = _own._act, Argument = "map", Pointer = UiPointerEvents.Release | UiPointerEvents.Drag | UiPointerEvents.Wheel | UiPointerEvents.Buttons,
            };
            if (_own._link?.Picture is { } picture)
            {
                var (x0, y0) = chart.ToScreen(0, 0);
                map.Children.Add(Picture("map.ground", picture, At((float)x0, (float)y0, (float)chart.Scale, (float)chart.Scale), opacity: 0.45f));
            }
            var edge = _look.Picture("edge");
            int number = 0;
            foreach (var s in _own.Strokes())
            {
                var ((ax, ay), (bx, by)) = (chart.ToScreen(s.X1, s.Y1), chart.ToScreen(s.X2, s.Y2));
                if (Math.Max(ax, bx) < -30 || Math.Min(ax, bx) > w + 30 || Math.Max(ay, by) < -30 || Math.Min(ay, by) > h + 30 || view.Nation(s.Nation) is not { } nation) continue;
                map.Children.Add(Line($"border.{number++}", edge, ax, ay, bx, by, 13 * u, inward: 6.5f * u, Theme.Of(nation.Colour), 0.95f));
            }

            bool near = chart.Zoom >= 2.4;
            foreach (var p in view.Places)
            {
                if (On(p.MapX, p.MapY, w, h, 60) is not { } at) continue;
                var nation = view.Nation(p.Owner);
                float size = (p.Capital ? 15 : p.Tier switch { "city" => 13, "town" => 11, "village" => 9, _ => 7 }) * u * (near ? 1.25f : 1);
                if (_desk.Page == DeskPage.Map && p.Id == _desk.ChosenPlace) map.Children.Add(Mark($"place.{p.Id}.ring", "ring", at, size + 12 * u, Theme.Cinnabar));
                map.Children.Add(Mark($"place.{p.Id}", "disc", at, size, nation is null ? Theme.Unowned : Theme.Of(nation.Colour), _desk.Tip(p.MapX, p.MapY)));
                if (p.Capital) map.Children.Add(Mark($"place.{p.Id}.capital", "capital", (at.X, at.Y - size / 2 - 4 * u), 11 * u));
                if (p.Besieged) map.Children.Add(Mark($"place.{p.Id}.siege", "ring", at, size + 8 * u, Theme.Cinnabar));
                if (!near && !p.Capital) continue;
                float wide = WidthOf(p.Name, 0.78f) + 8 * u;
                map.Children.Add(Text($"place.{p.Id}.name", p.Name, At(at.X - wide / 2, at.Y + size / 2 + 2 * u, wide, 15 * u), 0.78f, Theme.PaperInk, _look.Label));
            }
            foreach (var b in view.Battles)
            {
                if (view.Places.FirstOrDefault(p => p.Id == b.Site) is { } p && On(p.MapX, p.MapY, w, h) is { } at)
                {
                    map.Children.Add(Mark($"battle.{b.Id}", "battle", (at.X + 15 * u, at.Y), 22 * u, tip: $"Battle at {p.Name}: {string.Join(" against ", b.Sides.Select(s => view.Nation(s)?.Name ?? "nobody"))}"));
                }
            }
            foreach (var army in _desk.Armies())
            {
                if (On(army.X, army.Y, w, h) is not { } at) continue;
                var (x, y) = (at.X, at.Y - (float)army.Up * u);
                bool chosen = _desk.Page == DeskPage.Command && army.Armies.Any(a => _desk.ChosenArmies.Contains(a.Id));
                string id = $"army.{army.First.Id}";
                if (chosen) map.Children.Add(Mark($"{id}.ring", "ring", (x, y), 34 * u, Theme.Cinnabar));
                map.Children.Add(Mark(id, "flag", (x, y), 21 * u, view.Nation(army.First.Faction) is { } n ? Theme.Of(n.Colour) : Theme.Unowned, _desk.Tip(army.X, army.Y - army.Up * u / chart.Scale)));
                if (near || chosen) map.Children.Add(Text($"{id}.troops", $"{Math.Round(army.Troops)}", At(x + 11 * u, y - 8 * u, WidthOf($"{Math.Round(army.Troops)}", 0.75f) + 6 * u, 14 * u), 0.75f, Theme.PaperInk, _look.Label));
            }
            foreach (var piece in _desk.Pieces()) Piece(map, piece, w, h);
            int stander = 0;
            foreach (var there in _desk.Standers())
            {
                if (On(there.X, there.Y, w, h) is not { } at) continue;
                string id = there.Self ? "you" : $"friend.{stander++}";
                string called = there.Self ? "You" : there.Name;
                map.Children.Add(Mark(id, "ring", (at.X, at.Y), 18 * u, there.Self ? Theme.PaperInk : Theme.Unowned, $"{called} ({(there.Self ? "where you stand" : "of your nation")})"));
                if (near || there.Self) map.Children.Add(Text($"{id}.name", called, At(at.X + 10 * u, at.Y - 7 * u, WidthOf(called, 0.75f) + 6 * u, 14 * u), 0.75f, Theme.PaperInk, _look.Label));
            }

            Press[] zoom = [new("in", "+", () => _own.Zoom(1), Hint: "Closer"), new("out", "-", () => _own.Zoom(-1), Hint: "Farther"), new("fit", "All", chart.Fit, Hint: "The whole map (F)")];
            for (int i = 0; i < zoom.Length; i++) map.Children.Add(Button($"map/{zoom[i].Id}", zoom[i], At(10 * u, (10 + i * 32) * u, 34 * u, 28 * u), 40 * u));
            if (_desk.Page == DeskPage.Map)
            {
                Press[] step = [new("next", "Next event", () => _desk.Step(1), Hint: "J"), new("last", "Last event", () => _desk.Step(-1), Hint: "K")];
                for (int i = 0; i < step.Length; i++) map.Children.Add(Button($"map/{step[i].Id}", step[i], At(10 * u, h - (70 - i * 32) * u, 84 * u, 28 * u), 84 * u));
            }
            map.Children.Add(Box("map.edge", _look.Rule, At(w - 1, 0, 1, h)));
            return map;
        }

        (float X, float Y)? On(double mx, double my, float w, float h, float beyond = 40)
        {
            var (x, y) = _desk.Chart.ToScreen(mx, my);
            return x < -beyond || y < -beyond || x > w + beyond || y > h + beyond ? null : ((float)x, (float)y);
        }

        /// <summary>
        /// A picture with its middle at a point. One with a tooltip is under the pointer in the map's stead, and passes what is done there on to the map.
        /// </summary>
        UiNode Mark(string id, string picture, (float X, float Y) at, float size, Vector4? tint = null, string tip = "") => new(Name($"map.{id}"), UiNodeKind.Image)
        {
            Image = _look.Picture(picture), Placement = At(MathF.Round(at.X - size / 2), MathF.Round(at.Y - size / 2), MathF.Ceiling(size), MathF.Ceiling(size)), Tint = tint, Tooltip = tip, Pickable = tip.Length > 0, Action = tip.Length > 0 ? _own._act : "", Argument = "map",
        };

        /// <summary>
        /// A picture stretched from one point to another and turned that way, its top along the line; <paramref name="inward"/>: moved to its right side.
        /// </summary>
        UiNode Line(string id, string picture, double ax, double ay, double bx, double by, float thick, float inward, Vector4 tint, float opacity = 1)
        {
            double dx = bx - ax, dy = by - ay, long_ = Math.Sqrt(dx * dx + dy * dy);
            if (long_ < 0.01) (dx, long_) = (0.01, 0.01);
            double cx = (ax + bx) / 2 - dy / long_ * inward, cy = (ay + by) / 2 + dx / long_ * inward;
            float length = (float)long_ + 1.5f;
            return new UiNode(Name($"map.{id}"), UiNodeKind.Image)
            {
                Image = picture, ImageAngle = (float)Math.Atan2(dy, dx), Tint = tint, Opacity = opacity, Placement = At((float)cx - length / 2, (float)cy - thick / 2, length, thick),
            };
        }

        void Piece(UiNode map, TablePiece piece, float w, float h)
        {
            float u = _u;
            var ink = piece.Enemy ? Theme.Cinnabar : Theme.JadeDeep;
            string id = $"piece.{piece.Id}";
            var points = piece.Points.Select(p => _desk.Chart.ToScreen(p.X, p.Y)).ToList();
            int lines = piece.Area && points.Count > 2 ? points.Count : points.Count - 1;
            for (int i = 0; i < lines; i++)
            {
                var ((ax, ay), (bx, by)) = (points[i], points[(i + 1) % points.Count]);
                map.Children.Add(Line($"{id}.line.{i}", _look.Picture("line"), ax, ay, bx, by, (piece.Kind == "front" ? 8 : 5) * u, 0, ink, 0.9f));
            }
            var (x, y) = piece.Id < 0 || piece.Points.Count == 1 ? points[^1] : (points.Average(p => p.X), points.Average(p => p.Y));
            if (piece.Points.Count > 1 && !piece.Area) (x, y) = points[points.Count / 2];
            if (x < -40 || y < -40 || x > w + 40 || y > h + 40) return;

            var at = ((float)x, (float)y);
            string tip = $"{(piece.Label.Length > 0 ? $"{piece.Label} · " : "")}{(piece.Enemy ? "the enemy's" : "ours")}{(piece.By.Length > 0 ? $" · by {piece.By}" : "")}";
            if (piece.Chosen) map.Children.Add(Mark($"{id}.ring", "ring", at, 38 * u, Theme.Gold));
            map.Children.Add(Mark($"{id}.stone", "stone", at, 24 * u, ink, tip));
            map.Children.Add(Text($"map.{id}.sign", piece.Sign, At((float)x - 12 * u, (float)y - 12 * u, 24 * u, 24 * u), 1.1f, Theme.Light, _look.Middle));
            if (piece.Label.Length == 0) return;
            float wide = WidthOf(piece.Label, 0.78f) + 8 * u;
            map.Children.Add(Text($"map.{id}.label", piece.Label, At((float)x - wide / 2, (float)y + 13 * u, wide, 15 * u), 0.78f, ink, _look.Label));
        }
    }
}
