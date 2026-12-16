// Art of War: combat mode. Take direct control of one of your characters and fight it yourself, in third or first person, with keyboard and
// mouse or a controller: light and heavy attacks, block, parry, riposte and dodge, paid for in stamina, and poise that decides who staggers.
// Stamina and poise come from the character's main stats (athletics, toughness, strength, dexterity, melee defence). NPCs near a combat-mode
// player fight with Lua brains (lua/brains/*.lua). Stand-in gear (config/stand-ins.json) puts combat mode's items in the game until the real art lands.
// Design and status: docs/COMBAT-MODE.md.
using ArtOfWar.CombatMode.Host;
using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.CombatMode;

/// <summary>
/// The mod's entry: adds the stand-in items in the data phase, then registers the system, the controls, the camera and the HUD.
/// </summary>
public sealed class CombatModeMod : IMod, IModDataPhase
{
    public void EditData(ModDataContext context) =>
        StandIns.Load(Path.Combine(context.Folder, "config", "stand-ins.json"), context.LogError).AddTo(context);

    public void Initialize(ModContext context)
    {
        var tuning = CombatTuning.Load(Path.Combine(context.Folder, "config", "tuning.json"), context.LogError);
        var standIns = StandIns.Load(Path.Combine(context.Folder, "config", "stand-ins.json"), context.LogError);
        var mounts = MountList.Load(Path.Combine(context.Folder, "config", "mounts.json"), context.LogError);
        var rules = new CombatRules(tuning);
        var view = new CombatModeView();
        string brains = Path.Combine(context.Folder, "lua", "brains");

        context.RegisterCommand("set", new CombatModeSetCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("intent", new CombatIntentCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("mount", new CombatMountToggleCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        var carrier = context.Carrier(1);
        context.AddSystem(CombatModeSystem.Name,
            _ => new CombatModeSystem(rules, standIns, mounts, carrier, mounts.ArrowMesh, brains, view, context.Log),
            SystemAnchor.Before(StandardParts.Combat));

        foreach (var item in standIns.Items.Where(i => i.RestoreStamina > 0))
        {
            float share = item.RestoreStamina;
            context.AddItemUse(item.Id, use =>
            {
                if (use.World.SystemOf<CombatModeSystem>() is not { } system || !system.Drink(use.World, use.User, share)) return false;
                use.Inventory.RemoveOne(use.Item);
                return true;
            });
        }

        var controller = new CombatController(context, view, tuning);
        var toggle = context.AddKeyAction("toggle", "Combat mode", controller.Toggle, Binding.Of(Key.F));
        toggle.After = InputAction.ToggleSneak;
        context.AddKeyAction("view", "Combat mode: first / third person", controller.ToggleView, Binding.Of(Key.V));
        context.AddKeyAction("mount", "Combat mode: mount / dismount", controller.ToggleMount, Binding.Of(Key.G));
        context.AddFrame(controller.Frame);
        context.AddUi(new CombatHud(view, controller));
        HostBridge.Patch(context.Harmony, context.Log);
    }
}

/// <summary>
/// Stamina and poise bars on the character panel, and combat mode's keys while it is on.
/// </summary>
sealed class CombatHud(CombatModeView view, CombatController controller) : IUiExtension
{
    /// <summary>
    /// Keys combat mode takes from the game while a character is in it (Space would pause, Tab and Q have their own meanings).
    /// </summary>
    static readonly HashSet<Key> Taken = [Key.Space, Key.Tab, Key.Q, Key.R, Key.W, Key.A, Key.S, Key.D];

    public string Id => "artofwar.combatmode";

    public void Register(UiRegistration registration)
    {
        registration.AddCharacterPanelLines(context =>
        {
            if (!view.Fighters.TryGetValue(context.Character.Id, out var f)) return [];

            string state = f.Mounted && !f.Exhausted ? "mounted" : f.Exhausted ? "exhausted" : f.Open ? "open" : f.Riposte ? "riposte!" : f.Dodging ? "dodging" : f.Blocking ? "guarding" : "";
            return
            [
                new UiCharacterLine("Stamina", $"{f.Stamina:0}/{f.MaxStamina:0} {state}".TrimEnd(), Bar: Fill(f.Stamina, f.MaxStamina),
                    Tooltip: "Spent by attacks, blocks, parries and dodges; refills from athletics. Out of stamina, the guard breaks."),
                new UiCharacterLine("Poise", $"{f.Poise:0}/{f.MaxPoise:0}", Bar: Fill(f.Poise, f.MaxPoise),
                    Tooltip: "Absorbs stagger; from strength, toughness and worn gear. When it breaks you are knocked back."),
            ];
        });

        registration.AddKeyInput(input => controller.Active && input.Kind == UiKeyInputKind.Down && Taken.Contains(input.Key));
    }

    static float Fill(float value, float max) => max > 0 ? Math.Clamp(value / max, 0, 1) : 0;
}
