// The host side of the boats: draws each hull where the snapshot has it (between ticks), lets the player pick a boat in the world (its panel and
// right-click verbs), and steers the boat whose helm a selected character holds: W and S move the throttle a notch (like a ship's telegraph:
// full astern to full ahead), A and D hold the rudder over; a controller's left stick gives both at once. Space centres the rudder and stops.
using System.Numerics;
using ArtOfWar.Naval.Rules;
using ArtOfWar.Naval.Sim;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carriers;
using Silk.NET.Input;
using Key = Meitou.Game.Host.Input.Key;

namespace ArtOfWar.Naval.Host;

sealed class NavalController(ModContext mod, HullList hulls, NavalTuning tuning, string modId, Func<float, float, float?> ground)
{
    const float StickDeadzone = 0.2f, ResendSeconds = 0.25f, Notch = 0.25f;

    /// <summary>
    /// How far from a selected character a boat may be for the board key to send it there (units).
    /// </summary>
    const float BoardSearch = 600;

    float _throttle, _sinceSend;
    HelmOrder _lastSent;
    CharacterId _helmsman = CharacterId.None;
    readonly Dictionary<string, bool> _was = [];
    int _launchHull;
    WorldSnapshot? _snapshot;

    /// <summary>
    /// The keys the helm takes from the game while a selected character steers.
    /// </summary>
    public bool Steering => !_helmsman.IsNone;

    static NavalView? ViewOf(WorldSnapshot? snapshot) => snapshot?.Extra<NavalView>();

    #region Keys

    /// <summary>
    /// U: the selected characters go aboard the nearest boat; those already aboard go ashore.
    /// </summary>
    public void BoardOrLeave(ModKeyContext key)
    {
        if (ViewOf(key.Snapshot) is not { } view || key.Selected.Count == 0) return;
        foreach (var id in key.Selected)
        {
            if (BoatHolding(view, id) is not null)
            {
                key.Enqueue(new NavalLeave(id) { Tick = key.Tick });
                continue;
            }
            if (Find(key.Snapshot, id) is not { } c) continue;
            var boat = view.Boats.Where(b => !b.Sunk && b.Aboard < b.Capacity)
                .OrderBy(b => Vector3.Distance(b.Position, c.Position)).FirstOrDefault();
            if (boat is not null && Vector3.Distance(boat.Position, c.Position) <= BoardSearch)
                key.Enqueue(new NavalBoard(id, boat.Number) { Tick = key.Tick });
        }
    }

    /// <summary>
    /// N: the first selected character aboard takes the helm, or gives it up.
    /// </summary>
    public void ToggleHelm(ModKeyContext key)
    {
        if (ViewOf(key.Snapshot) is not { } view) return;
        foreach (var id in key.Selected)
        {
            if (BoatHolding(view, id) is not { } boat) continue;
            bool holding = boat.Helmsman == id;
            key.Enqueue(new NavalHelm(id, !holding) { Tick = key.Tick });
            _throttle = 0;
            return;
        }
        key.Frame?.Notify("Select someone aboard a boat to take the helm", true);
    }

    /// <summary>
    /// Z: puts a boat on the water at the pointer for the first selected character (Ctrl+Z: the next hull class).
    /// </summary>
    public void Launch(ModKeyContext key)
    {
        if (hulls.Kinds.Count == 0 || key.Frame is not { } frame) return;
        if (key.Ctrl)
        {
            _launchHull = (_launchHull + 1) % hulls.Kinds.Count;
            frame.Notify($"Launch: {hulls.Kinds[_launchHull].Name}");
            return;
        }
        if (!tuning.FreeLaunch)
        {
            frame.Notify("Boats are built at a shipwright", true);
            return;
        }
        if (key.Selected.Count == 0 || Find(key.Snapshot, key.Selected[0]) is not { } c || frame.MovePoint(frame.Pointer) is not { } at) return;

        var hull = hulls.Kinds[_launchHull % hulls.Kinds.Count];
        float yaw = Sailing.YawTo(new Vector2(c.Position.X, c.Position.Z), new Vector2(at.X, at.Z));
        key.Enqueue(new NavalLaunch(c.Id, hull.Id, at.X, at.Z, yaw) { Tick = key.Tick });
    }

    #endregion

    #region Frame

    public void Frame(ModFrame frame)
    {
        _snapshot = frame.Snapshot;
        var view = ViewOf(frame.Snapshot);
        Draw(frame, view);
        if (view is null) return;

        // The helmsman: the first selected character holding a helm.
        _helmsman = CharacterId.None;
        foreach (var id in frame.Selected)
        {
            if (view.Boats.Any(b => b.Helmsman == id && !b.Sunk))
            {
                _helmsman = id;
                break;
            }
        }
        if (_helmsman.IsNone || !frame.UiVisible || frame.OpenScreens.Count > 0)
        {
            _throttle = 0;
            return;
        }

        var order = Read(frame);
        _sinceSend += (float)frame.Seconds;
        bool changed = MathF.Abs(order.Throttle - _lastSent.Throttle) > 0.05f || MathF.Abs(order.Rudder - _lastSent.Rudder) > 0.1f;
        if (changed || ((order.Throttle != 0 || order.Rudder != 0) && _sinceSend >= ResendSeconds * 8))
        {
            mod.Enqueue(new NavalSteer(_helmsman, order.Throttle, order.Rudder) { Tick = frame.Tick });
            _lastSent = order;
            _sinceSend = 0;
        }
    }

    HelmOrder Read(ModFrame frame)
    {
        if (Pressed("w", HelmInput.Held(frame, Key.W))) _throttle = MathF.Min(1, _throttle + Notch);
        if (Pressed("s", HelmInput.Held(frame, Key.S))) _throttle = MathF.Max(-0.5f, _throttle - Notch);
        float rudder = 0;
        if (HelmInput.Held(frame, Key.A)) rudder -= 1;
        if (HelmInput.Held(frame, Key.D)) rudder += 1;
        if (Pressed("stop", HelmInput.Held(frame, Key.Space))) _throttle = 0;

        if (HelmInput.Pad(frame) is { } pad && pad.Thumbsticks.Count > 0)
        {
            float y = -Dead(pad.Thumbsticks[0].Y), x = Dead(pad.Thumbsticks[0].X);
            if (MathF.Abs(y) > 0) _throttle = Math.Clamp(y, -0.5f, 1);
            if (MathF.Abs(x) > 0) rudder = x;
            if (Pressed("pad.stop", PadButton(pad, ButtonName.B))) _throttle = 0;
        }
        return new HelmOrder(_throttle, rudder);
    }

    /// <summary>
    /// Each boat's hull, between the last two ticks.
    /// </summary>
    void Draw(ModFrame frame, NavalView? view)
    {
        if (view is null) return;
        var before = ViewOf(frame.PreviousSnapshot);
        float alpha = Math.Clamp(frame.Alpha, 0, 1);
        foreach (var b in view.Boats)
        {
            if (b.Mesh.Length == 0) continue;
            var position = b.Position;
            var rotation = b.Rotation;
            if (before?.Boat(b.Number) is { } p && Vector3.DistanceSquared(p.Position, b.Position) < 400 * 400)
            {
                position = Vector3.Lerp(p.Position, b.Position, alpha);
                rotation = Quaternion.Slerp(p.Rotation, b.Rotation, alpha);
            }
            var transform = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
            mod.Meshes.Draw($"boat{b.Number}", [new ModMesh(b.Mesh, transform)], null, CarrierId.Of(modId, b.Number));
        }
    }

    #endregion

    #region Picking and panels

    /// <summary>
    /// The nearest boat along a pick's ray (its hull as a box from the keel to a little over the deck).
    /// </summary>
    public UiWorldObject? Pick(UiPickContext pick)
    {
        if (ViewOf(pick.Snapshot) is not { } view) return null;
        UiWorldObject? best = null;
        foreach (var b in view.Boats)
        {
            if (hulls.For(b.Hull) is not { } hull) continue;
            var inverse = Quaternion.Conjugate(b.Rotation);
            var o = Vector3.Transform(pick.Origin - b.Position, inverse);
            var d = Vector3.Transform(pick.Direction, inverse);
            var half = new Vector3(hull.Beam / 2, 0, hull.Length / 2);
            if (Slab(o, d, new Vector3(-half.X, -hull.Draft, -half.Z), new Vector3(half.X, hull.DeckHeight + 30, half.Z)) is not { } t) continue;
            if (pick.Obscured(t) || (best is not null && t >= best.T)) continue;
            best = new UiWorldObject(ObjectKey(b.Number), Title(b), b.Position, t);
        }
        return best;
    }

    static float? Slab(Vector3 o, Vector3 d, Vector3 min, Vector3 max)
    {
        float t0 = 0, t1 = float.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            float oi = i == 0 ? o.X : i == 1 ? o.Y : o.Z, di = i == 0 ? d.X : i == 1 ? d.Y : d.Z;
            float lo = i == 0 ? min.X : i == 1 ? min.Y : min.Z, hi = i == 0 ? max.X : i == 1 ? max.Y : max.Z;
            if (MathF.Abs(di) < 1e-6f)
            {
                if (oi < lo || oi > hi) return null;
                continue;
            }
            float a = (lo - oi) / di, b = (hi - oi) / di;
            if (a > b) (a, b) = (b, a);
            t0 = MathF.Max(t0, a);
            t1 = MathF.Min(t1, b);
            if (t0 > t1) return null;
        }
        return t0;
    }

    public UiObjectPanel? Panel(string id)
    {
        var snapshot = _snapshot;
        if (Number(id) is not { } number || ViewOf(snapshot)?.Boat(number) is not { } b) return null;
        string wind = $"{Compass(ViewOf(snapshot)!.WindToward + MathF.PI)} {Beaufort(ViewOf(snapshot)!.WindStrength)}";
        var lines = new List<(string, string)>
        {
            ("Speed", $"{MathF.Abs(b.Speed) / HullKind.UnitsPerMetre * 1.944f:0.0} knots{(b.Speed < -0.5f ? " astern" : "")}"),
            ("Aboard", $"{b.Aboard}/{b.Capacity}{(b.Helmsman.IsNone ? "" : " + helmsman")}"),
            ("Wind", wind),
            ("Position", $"{b.Position.X:0}, {b.Position.Z:0}"),
        };
        if (ground(b.Position.X, b.Position.Z) is { } floor) lines.Add(("Depth", $"{(Sailing.WaterLevel - floor) / HullKind.UnitsPerMetre:0.0} m"));
        if (b.Route.Length > 0) lines.Insert(0, ("Ferry", b.Route));
        return new UiObjectPanel(Title(b))
        {
            Lines = lines,
            Status = b.Status,
            Bad = b.Sunk || b.Aground,
        };
    }

    /// <summary>
    /// Right-click verbs on a boat for the selected characters.
    /// </summary>
    public IEnumerable<UiMenuVerb> Verbs(UiMenuTargetContext context)
    {
        var snapshot = _snapshot;
        if (context.Target.Kind != UiMenuTargetKind.ModObject || context.Target.Id is not { } id || Number(id) is not { } number) yield break;
        if (ViewOf(snapshot)?.Boat(number) is not { Sunk: false } b || context.Selected.Count == 0) yield break;

        var selected = context.Selected.ToList();
        var outside = selected.Where(s => !b.People.Contains(s) && b.Helmsman != s).ToList();
        if (outside.Count > 0)
            yield return new UiMenuVerb(outside.Count == 1 ? "Board" : $"Board ({outside.Count})", () =>
            {
                foreach (var s in outside) context.Enqueue(new NavalBoard(s, number) { Tick = context.Tick });
            });
        var aboard = selected.Where(s => b.People.Contains(s)).ToList();
        if (aboard.Count > 0 && b.Helmsman.IsNone && b.Route.Length == 0)
            yield return new UiMenuVerb("Take the helm", () => context.Enqueue(new NavalHelm(aboard[0], true) { Tick = context.Tick }));
        if (b.People.Count > 0)
            yield return new UiMenuVerb("Land everyone", () => context.Enqueue(new NavalLand(selected[0], number) { Tick = context.Tick }));
    }

    #endregion

    static BoatView? BoatHolding(NavalView view, CharacterId id) =>
        view.Boats.FirstOrDefault(b => !b.Sunk && (b.Helmsman == id || b.People.Contains(id)));

    static CharacterSnapshot? Find(WorldSnapshot? snapshot, CharacterId id) => snapshot?.Characters.FirstOrDefault(c => c.Id == id);

    public static string ObjectKey(int number) => $"boat:{number}";

    static int? Number(string id) => id.StartsWith("boat:", StringComparison.Ordinal) && int.TryParse(id.AsSpan(5), out int n) ? n : null;

    static string Title(BoatView b) => b.Route.Length > 0 ? $"{b.Name} ({b.Route})" : b.Name;

    static string Compass(float toward)
    {
        // The game's yaw: 0 faces +z. Named by the way the wind comes from, with +z as north.
        string[] names = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
        int i = (int)MathF.Round(Sailing.Wrap(toward) / (MathF.Tau / 8));
        return "from " + names[((i % 8) + 8) % 8];
    }

    static string Beaufort(float strength) => strength switch
    {
        < 0.2f => "light air",
        < 0.4f => "gentle breeze",
        < 0.6f => "fresh breeze",
        < 0.8f => "strong breeze",
        _ => "gale",
    };

    static float Dead(float v) => MathF.Abs(v) < StickDeadzone ? 0 : (v - MathF.Sign(v) * StickDeadzone) / (1 - StickDeadzone);

    static bool PadButton(IGamepad pad, ButtonName name)
    {
        foreach (var b in pad.Buttons)
            if (b.Name == name) return b.Pressed;
        return false;
    }

    bool Pressed(string name, bool now)
    {
        bool was = _was.GetValueOrDefault(name);
        _was[name] = now;
        return now && !was;
    }
}
