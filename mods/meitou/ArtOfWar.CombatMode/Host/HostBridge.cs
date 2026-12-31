// The few places combat mode reaches past Meitou's public mod API, each behind a try so a game update that moves them turns the feature off with a
// log line instead of breaking the mod:
//  - the camera: Meitou has no mod hook to place the gameplay camera, so a Harmony prefix on CameraRig.Update puts combat mode's camera in its place
//    while combat mode is on (the strategy camera neither moves nor pans meanwhile, and picks up where the character stands when it ends);
//  - mouse clicks on the world: a prefix on PlayerInterface.MouseDown/MouseUp keeps left and right clicks from selecting and moving while combat
//    mode is on (clicks on the HUD still work);
//  - the gamepad and the raw mouse: the Vulkan host's Silk.NET input context (GameLoop._silkInput). The Metal (macOS) host has none: there the
//    keyboard and mouse work through the game's own input state, and a controller does not yet.
// Needs MeitouPublicized (the csproj); checked against MeitouClient v0.31.1.
using System.Numerics;
using HarmonyLib;
using Meitou.Game;
using Meitou.Game.Host.Cameras;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Silk.NET.Input;
using EngineButton = Meitou.Game.Host.Input.MouseButton;

namespace ArtOfWar.CombatMode.Host;

static class HostBridge
{
    /// <summary>
    /// The camera combat mode wants this frame, or null to leave the game's camera alone. Host thread only.
    /// </summary>
    public static CameraState? Camera;

    /// <summary>
    /// Where the strategy camera should look when combat mode hands it back (the character's feet).
    /// </summary>
    public static Vector2? HandBackPivot;

    /// <summary>
    /// World clicks are combat mode's while this is set.
    /// </summary>
    public static volatile bool TakesClicks;

    static Action<string> _log = _ => { };

    public static void Patch(Harmony harmony, Action<string> log)
    {
        _log = log;
        TryPatch(harmony, AccessTools.Method(typeof(CameraRig), nameof(CameraRig.Update)), nameof(CameraUpdate), "camera");
        TryPatch(harmony, AccessTools.Method(typeof(PlayerInterface), nameof(PlayerInterface.MouseDown)), nameof(MouseDown), "world clicks");
        TryPatch(harmony, AccessTools.Method(typeof(PlayerInterface), nameof(PlayerInterface.MouseUp)), nameof(MouseUp), "world clicks");
    }

    static void TryPatch(Harmony harmony, System.Reflection.MethodBase? target, string prefix, string what)
    {
        try
        {
            if (target is null) throw new MissingMethodException(what);
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(HostBridge), prefix));
        }
        catch (Exception e)
        {
            _log($"{what} bridge off ({e.GetType().Name}: {e.Message}); combat mode runs without it");
        }
    }

    static bool CameraUpdate(CameraRig __instance)
    {
        if (HandBackPivot is { } pivot)
        {
            __instance.MovePivot(pivot);
            HandBackPivot = null;
        }
        if (Camera is not { } camera) return true;

        __instance._states.Push(camera);
        return false;
    }

    static bool MouseDown(PlayerInterface __instance, EngineButton button, Vector2 p, ref bool __result)
    {
        if (!TakesClicks || button is not (EngineButton.Left or EngineButton.Right) || __instance.OverHud(p)) return true;

        __result = true;
        return false;
    }

    static bool MouseUp(PlayerInterface __instance, EngineButton button, Vector2 p) =>
        !TakesClicks || button is not (EngineButton.Left or EngineButton.Right) || __instance.OverHud(p);

    /// <summary>
    /// Whether a key or mouse button is held now, from the game's own input state.
    /// </summary>
    public static bool Held(ModFrame frame, Binding binding)
    {
        try
        {
            return frame._host.Session.Input.IsHeld(binding);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// The window's Silk.NET input (gamepads, raw mouse), or null on hosts without one.
    /// </summary>
    public static IInputContext? Input(ModFrame frame)
    {
        try
        {
            return frame._host.GameLoop?._silkInput;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
