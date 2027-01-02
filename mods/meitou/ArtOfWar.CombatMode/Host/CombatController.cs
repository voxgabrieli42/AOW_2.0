// The player's side of combat mode, on the host's thread once a frame: reads the keyboard, mouse and controller, turns the camera, and sends the
// controlled character's intent to the world as commands. Nothing here changes the world directly.
//
// Keyboard and mouse (while combat mode is on; the two toggles are rebindable on the Controls page):
//   F toggle combat mode (on the selected character)   V third / first person   WASD move   mouse look
//   left click light attack, hold for a heavy one       right button block (hold), tap it just before a blow to parry   Q parry
//   Space dodge   Tab lock on / off
// Controller (Xbox names; any pad the window's GLFW knows):
//   left stick move   right stick look   RB light   RT heavy   LB block / parry   LT parry   B dodge   R3 lock on   View third / first person
//   D-pad up toggle combat mode   Y mount / dismount
// Riding (G mounts the nearest of your faction's rideable animals; config/mounts.json): WASD or left stick steer the mount, left click / LB strike
// left, right click / RB strike right, R / RT shoot the bow at the locked target or the nearest enemy ahead.
using System.Numerics;
using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Meitou.Game.Host.Cameras;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Silk.NET.Input;
using EngineButton = Meitou.Game.Host.Input.MouseButton;

namespace ArtOfWar.CombatMode.Host;

/// <summary>
/// Third person over the shoulder, or first person from the head.
/// </summary>
public enum CameraView : byte
{
    ThirdPerson,
    FirstPerson,
}

sealed class CombatController(ModContext mod, CombatModeView view, CombatTuning tuning)
{
    const float MouseSensitivity = 0.0035f;
    const float StickTurnRate = 2.6f;
    const float StickDeadzone = 0.18f;
    const float MinPitch = -1.2f, MaxPitch = 1.2f;

    // Kenshi's world is in tenths of a metre: a human is about 18 tall.
    const float ChestHeight = 15, ThirdPersonBoom = 38, ShoulderOffset = 6, EyeHeight = 17.5f, MountedLift = 12;

    /// <summary>
    /// How often a held stick or key is sent again while nothing else changes.
    /// </summary>
    const double ResendSeconds = 0.15;

    public CameraView View { get; private set; } = CameraView.ThirdPerson;

    /// <summary>
    /// Whether a character is in combat mode on this machine (its keys are then combat mode's).
    /// </summary>
    public bool Active => !_active.IsNone;

    CharacterId _active = CharacterId.None;
    CharacterId _target = CharacterId.None;
    CharacterId _shotTarget = CharacterId.None;
    float _yaw, _pitch = 0.25f;
    bool _yawSet;
    Vector2? _lastMouse;
    double _lightHeldFor = -1;
    double _sinceSend;
    Vector2 _lastMove;
    bool _lastGuard;
    readonly Dictionary<string, bool> _was = [];
    IGamepad? _pad;
    bool _rawCursor;

    #region Toggles

    /// <summary>
    /// The toggle key: combat mode on the selected (or shown) character, or off.
    /// </summary>
    public void Toggle(ModKeyContext key) => Toggle(key.Frame, key.Selected, key.Enqueue, key.Tick);

    void Toggle(ModFrame? frame, IReadOnlyList<CharacterId> selected, Action<SimCommand> enqueue, long tick)
    {
        if (!_active.IsNone)
        {
            enqueue(new CombatModeSet(_active, false) { Tick = tick });
            Leave(frame);
            return;
        }
        var pick = selected.Count > 0 ? selected[0] : frame?.Shown ?? CharacterId.None;
        if (pick.IsNone)
        {
            frame?.Notify("Combat mode: select a character first", true);
            return;
        }
        enqueue(new CombatModeSet(pick, true) { Tick = tick });
        _active = pick;
        _yawSet = false;
        frame?.Notify("Combat mode on");
    }

    /// <summary>
    /// The right-click row "Ride": that character fights and rides in person from now on, and gets on that mount, or off the one it rides.
    /// </summary>
    public void Ride(CharacterId rider, CharacterId mount, Action<SimCommand> enqueue, long tick)
    {
        if (_active != rider)
        {
            if (!_active.IsNone) enqueue(new CombatModeSet(_active, false) { Tick = tick });
            _active = CharacterId.None;
            Toggle(null, [rider], enqueue, tick);
        }
        enqueue(new CombatMountToggle(rider, mount) { Tick = tick });
    }

    /// <summary>
    /// The mount key: onto the nearest of the faction's rideable animals, or off.
    /// </summary>
    public void ToggleMount(ModKeyContext key)
    {
        if (!_active.IsNone) key.Enqueue(new CombatMountToggle(_active, CharacterId.None) { Tick = key.Tick });
    }

    public void ToggleView(ModKeyContext key)
    {
        View = View == CameraView.ThirdPerson ? CameraView.FirstPerson : CameraView.ThirdPerson;
        key.Frame?.Notify(View == CameraView.ThirdPerson ? "Third person" : "First person");
    }

    void Leave(ModFrame? frame)
    {
        if (frame is not null && Find(frame.Snapshot, _active) is { } c) HostBridge.HandBackPivot = new Vector2(c.Position.X, c.Position.Z);
        _active = CharacterId.None;
        _target = CharacterId.None;
        HostBridge.Camera = null;
        HostBridge.TakesClicks = false;
        if (frame is not null) Cursor(frame, false);
        frame?.Notify("Combat mode off");
    }

    #endregion

    #region Frame

    public void Frame(ModFrame frame)
    {
        _pad = HostBridge.Input(frame)?.Gamepads.FirstOrDefault(p => p.IsConnected);
        if (Pressed("pad.toggle", PadButton(ButtonName.DPadUp))) Toggle(frame, frame.Selected, mod.Enqueue, frame.Tick);
        if (Pressed("pad.view", PadButton(ButtonName.Back)))
            View = View == CameraView.ThirdPerson ? CameraView.FirstPerson : CameraView.ThirdPerson;

        if (_active.IsNone) return;
        if (Pressed("pad.mount", PadButton(ButtonName.Y))) mod.Enqueue(new CombatMountToggle(_active, CharacterId.None) { Tick = frame.Tick });

        // The world dropped the character (died, loaded another game, another seat took it): leave quietly.
        var me = Find(frame.Snapshot, _active);
        bool known = view.Controlled.Contains(_active);
        if (me is null || me.Down || (!known && _sinceSend > 1))
        {
            Leave(frame);
            return;
        }

        float dt = (float)Math.Clamp(frame.Seconds, 0, 0.1);
        if (!_yawSet)
        {
            _yaw = me.Yaw + MathF.PI;
            _yawSet = true;
        }
        HostBridge.TakesClicks = frame.UiVisible;
        Cursor(frame, frame.UiVisible && frame.OpenScreens.Count == 0);
        Look(frame, dt);

        bool mounted = view.Fighters.TryGetValue(_active, out var fv) && fv.Mounted;
        var move = Move(frame);
        var pressed = mounted ? SaddlePresses(frame, me) : Presses(frame, dt);
        bool guard = !mounted && (Down(frame, EngineButton.Right) || PadButton(ButtonName.LeftBumper));
        if (Pressed("lock", Key(frame, Meitou.Game.Host.Input.Key.Tab) || PadButton(ButtonName.LeftStick)))
            _target = _target.IsNone ? PickTarget(frame.Snapshot, me, tuning.LockOnRange) : CharacterId.None;
        if (!_target.IsNone && Find(frame.Snapshot, _target) is not { Down: false }) _target = CharacterId.None;

        _sinceSend += frame.Seconds;
        bool changed = pressed != CombatPress.None || guard != _lastGuard || Vector2.Distance(move, _lastMove) > 0.15f;
        if (changed || (move != Vector2.Zero && _sinceSend >= ResendSeconds))
        {
            mod.Enqueue(new CombatIntent(_active, move.X, move.Y, guard, pressed, _shotTarget.IsNone ? _target : _shotTarget) { Tick = frame.Tick });
            _shotTarget = CharacterId.None;
            _sinceSend = 0;
            _lastMove = move;
            _lastGuard = guard;
        }

        HostBridge.Camera = Camera(frame, me, mounted);
        Moments(frame);
    }

    void Look(ModFrame frame, float dt)
    {
        if (HostBridge.Input(frame)?.Mice.FirstOrDefault() is { } mouse && _rawCursor)
        {
            var p = mouse.Position;
            if (_lastMouse is { } last)
            {
                var d = p - last;
                _yaw -= d.X * MouseSensitivity;
                _pitch += d.Y * MouseSensitivity;
            }
            _lastMouse = p;
        }
        else _lastMouse = null;

        if (_pad is { } pad && pad.Thumbsticks.Count > 1)
        {
            var s = pad.Thumbsticks[1];
            _yaw -= Dead(s.X) * StickTurnRate * dt;
            _pitch += Dead(s.Y) * StickTurnRate * dt;
        }

        _pitch = Math.Clamp(_pitch, MinPitch, MaxPitch);
    }

    /// <summary>
    /// The move as a world direction (x, z) from the camera's heading.
    /// </summary>
    Vector2 Move(ModFrame frame)
    {
        float forward = 0, right = 0;
        if (Key(frame, Meitou.Game.Host.Input.Key.W)) forward += 1;
        if (Key(frame, Meitou.Game.Host.Input.Key.S)) forward -= 1;
        if (Key(frame, Meitou.Game.Host.Input.Key.D)) right += 1;
        if (Key(frame, Meitou.Game.Host.Input.Key.A)) right -= 1;
        if (_pad is { } pad && pad.Thumbsticks.Count > 0)
        {
            forward -= Dead(pad.Thumbsticks[0].Y);
            right += Dead(pad.Thumbsticks[0].X);
        }
        var input = new Vector2(right, forward);
        if (input.LengthSquared() < 0.01f) return Vector2.Zero;
        if (input.LengthSquared() > 1) input = Vector2.Normalize(input);

        // The camera sits at yaw round the character, so "ahead" is the other way.
        var ahead = new Vector2(-MathF.Sin(_yaw), -MathF.Cos(_yaw));
        var side = new Vector2(-ahead.Y, ahead.X);
        return ahead * input.Y + side * input.X;
    }

    CombatPress Presses(ModFrame frame, float dt)
    {
        var p = CombatPress.None;

        // Left click: a tap is a light attack, a hold past the heavy threshold a heavy one, on release.
        bool left = Down(frame, EngineButton.Left);
        if (left) _lightHeldFor = _lightHeldFor < 0 ? 0 : _lightHeldFor + dt;
        else if (_lightHeldFor >= 0)
        {
            p |= _lightHeldFor >= tuning.HeavyHoldSeconds ? CombatPress.Heavy : CombatPress.Light;
            _lightHeldFor = -1;
        }

        if (Pressed("pad.light", PadButton(ButtonName.RightBumper))) p |= CombatPress.Light;
        if (Pressed("pad.heavy", PadTrigger(1) > 0.5f)) p |= CombatPress.Heavy;
        if (Pressed("guard", Down(frame, EngineButton.Right) || PadButton(ButtonName.LeftBumper))) p |= CombatPress.Guard;
        if (Pressed("parry", Key(frame, Meitou.Game.Host.Input.Key.Q) || PadTrigger(0) > 0.5f)) p |= CombatPress.Parry;
        if (Pressed("dodge", Key(frame, Meitou.Game.Host.Input.Key.Space) || PadButton(ButtonName.B))) p |= CombatPress.Dodge;
        return p;
    }

    /// <summary>
    /// From the saddle: left click or LB strikes left, right click or RB strikes right, R or RT shoots the bow at the locked target (or the
    /// nearest enemy ahead of the camera).
    /// </summary>
    CombatPress SaddlePresses(ModFrame frame, CharacterSnapshot me)
    {
        var p = CombatPress.None;
        _lightHeldFor = -1;
        if (Pressed("saddle.left", Down(frame, EngineButton.Left) || PadButton(ButtonName.LeftBumper))) p |= CombatPress.StrikeLeft;
        if (Pressed("saddle.right", Down(frame, EngineButton.Right) || PadButton(ButtonName.RightBumper))) p |= CombatPress.StrikeRight;
        if (Pressed("saddle.shoot", Key(frame, Meitou.Game.Host.Input.Key.R) || PadTrigger(1) > 0.5f))
        {
            _shotTarget = _target.IsNone ? PickTarget(frame.Snapshot, me, tuning.BowRange) : _target;
            if (!_shotTarget.IsNone) p |= CombatPress.Shoot;
            else frame.Notify("No target for the bow", true);
        }
        return p;
    }

    CameraState Camera(ModFrame frame, CharacterSnapshot me, bool mounted)
    {
        if (!_target.IsNone && Find(frame.Snapshot, _target) is { } target)
        {
            var d = target.Position - me.Position;
            if (d.X * d.X + d.Z * d.Z > 1) _yaw = MathF.Atan2(-d.X, -d.Z);
        }

        var back = new Vector3(MathF.Cos(_pitch) * MathF.Sin(_yaw), MathF.Sin(_pitch), MathF.Cos(_pitch) * MathF.Cos(_yaw));
        if (View == CameraView.FirstPerson)
        {
            var head = mod.DrawnAt(EffectAnchor.Bone(_active, "Bip01 Head")) ?? me.Position + new Vector3(0, EyeHeight + (mounted ? MountedLift : 0), 0);
            var eye = head - back * 1.5f;
            var look = eye - back * 50;
            return new CameraState(eye, -back, Vector3.UnitY, look, _yaw, _pitch, 1.5f, false);
        }

        var chest = me.Position + new Vector3(0, mounted ? ChestHeight + MountedLift : ChestHeight, 0);
        var shoulder = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back)) * ShoulderOffset;
        var pivot = chest + shoulder;
        var eyeAt = CameraState.EyeFor(pivot, _yaw, _pitch, ThirdPersonBoom);
        return new CameraState(eyeAt, Vector3.Normalize(pivot - eyeAt), Vector3.UnitY, pivot, _yaw, _pitch, ThirdPersonBoom, false);
    }

    void Moments(ModFrame frame)
    {
        while (view.TryTakeMoment(out var m))
        {
            if (m.Who != _active) continue;
            string? text = m.What switch
            {
                CombatMoment.Parry => "Parry! Strike now for a riposte",
                CombatMoment.GuardBreak => "Guard broken",
                CombatMoment.Riposte => "Riposte!",
                CombatMoment.PoiseBreak => "Staggered",
                CombatMoment.Mounted => "Mounted",
                CombatMoment.Dismounted => "Dismounted",
                _ => null,
            };
            if (text is not null) frame.Notify(text, m.What is CombatMoment.GuardBreak or CombatMoment.PoiseBreak);
        }
    }

    #endregion

    #region Reads

    static CharacterSnapshot? Find(WorldSnapshot snapshot, CharacterId id)
    {
        foreach (var c in snapshot.Characters)
        {
            if (c.Id == id) return c;
        }
        return null;
    }

    /// <summary>
    /// The nearest standing character of another faction in front of the camera, within lock-on range.
    /// </summary>
    CharacterId PickTarget(WorldSnapshot snapshot, CharacterSnapshot me, float range)
    {
        var ahead = new Vector2(-MathF.Sin(_yaw), -MathF.Cos(_yaw));
        CharacterId best = CharacterId.None;
        float bestScore = float.MaxValue;
        foreach (var c in snapshot.Characters)
        {
            if (c.Id == me.Id || c.Down || c.Faction == me.Faction) continue;

            var d = new Vector2(c.Position.X - me.Position.X, c.Position.Z - me.Position.Z);
            float dist = d.Length();
            if (dist > range || dist < 0.01f) continue;

            float facing = Vector2.Dot(d / dist, ahead);
            if (facing < 0.3f) continue;

            float score = dist * (2 - facing);
            if (score < bestScore)
            {
                bestScore = score;
                best = c.Id;
            }
        }
        return best;
    }

    static bool Key(ModFrame frame, Meitou.Game.Host.Input.Key key) => HostBridge.Held(frame, Binding.Of(key));

    static bool Down(ModFrame frame, EngineButton button) => frame.Held(button);

    bool PadButton(ButtonName name)
    {
        if (_pad is null) return false;
        foreach (var b in _pad.Buttons)
        {
            if (b.Name == name) return b.Pressed;
        }
        return false;
    }

    float PadTrigger(int index) => _pad is { } pad && pad.Triggers.Count > index ? pad.Triggers[index].Position : 0;

    static float Dead(float v) => MathF.Abs(v) < StickDeadzone ? 0 : (v - MathF.Sign(v) * StickDeadzone) / (1 - StickDeadzone);

    /// <summary>
    /// True on the frame a held input starts.
    /// </summary>
    bool Pressed(string name, bool now)
    {
        bool was = _was.GetValueOrDefault(name);
        _was[name] = now;
        return now && !was;
    }

    void Cursor(ModFrame frame, bool raw)
    {
        if (raw == _rawCursor) return;
        _rawCursor = raw;
        _lastMouse = null;
        if (HostBridge.Input(frame)?.Mice.FirstOrDefault() is { } mouse) mouse.Cursor.CursorMode = raw ? CursorMode.Raw : CursorMode.Normal;
    }

    #endregion
}
