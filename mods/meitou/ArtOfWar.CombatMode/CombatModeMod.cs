// Art of War: combat mode. Take direct control of one of your characters and fight it yourself, in third or first person, with keyboard and
// mouse or a controller: light and heavy attacks, block, parry, riposte and dodge, paid for in stamina, and poise that decides who staggers.
// Stamina and poise come from the character's main stats (athletics, toughness, strength, dexterity, melee defence). NPCs near a combat-mode
// player fight with Lua brains (lua/brains/*.lua). Stand-in gear (config/stand-ins.json) puts combat mode's items in the game until the real art lands.
// Horses (config/horses.json) roam wild, are sold by livestock caravans and stables, and carry their own speed, strength and fear; the Beast
// Taming skill calms and tames them. Design and status: docs/mechanics/COMBAT-MODE.md.
using ArtOfWar.CombatMode.Host;
using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace ArtOfWar.CombatMode;

/// <summary>
/// The mod's entry: adds the stand-in items in the data phase, then registers the system, the controls, the camera and the HUD.
/// </summary>
public sealed class CombatModeMod : IMod, IModDataPhase
{
    public void EditData(ModDataContext context)
    {
        StandIns.Load(Path.Combine(context.Folder, "config", "stand-ins.json"), context.LogError).AddTo(context);
        HorseConfig.Load(Path.Combine(context.Folder, "config", "horses.json"), context.LogError).AddTo(context);
    }

    /// <summary>
    /// The Beast Taming skill: how well a character calms a horse it rides and tames wild ones.
    /// </summary>
    static ModSkill BeastTaming(ModContext context) => context.AddSkill(new ModSkill("artofwar.beasttaming", "Beast Taming", SkillColumn.Thievery)
    {
        Description = "Handling animals: calming a horse under fire and taming wild ones.",
        Affects = ["A ridden horse's fear (up to 75% less at 100)", "Chance a panicked horse throws you", "Taming chance and time", "At 20 you are a horse trainer: only one breaks in a wild horse"],
        Training = ["Standing near while a horse trainer breaks in a wild horse (up to 20)", "Taming wild horses (more when it works)", "Riding through danger"],
        Start = 1,
        Group = "Riding",
    });

    public void Initialize(ModContext context)
    {
        var tuning = CombatTuning.Load(Path.Combine(context.Folder, "config", "tuning.json"), context.LogError);
        var standIns = StandIns.Load(Path.Combine(context.Folder, "config", "stand-ins.json"), context.LogError);
        var mounts = MountList.Load(Path.Combine(context.Folder, "config", "mounts.json"), context.LogError);
        var horseConfig = HorseConfig.Load(Path.Combine(context.Folder, "config", "horses.json"), context.LogError);
        var horses = new HorseSetup(horseConfig, new HorseRules(horseConfig.Tuning), BeastTaming(context), context.Population);
        var rules = new CombatRules(tuning);
        var view = new CombatModeView();
        string brains = Path.Combine(context.Folder, "lua", "brains");

        context.RegisterCommand("set", new CombatModeSetCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("intent", new CombatIntentCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("mount", new CombatMountToggleCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("tame", new HorseTameCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        var carrier = context.Carrier(1);
        context.AddSystem(CombatModeSystem.Name,
            _ => new CombatModeSystem(rules, standIns, mounts, carrier, mounts.ArrowMesh, brains, horses, view, context.Log),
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

        // The dev console (and whoever drives the game through its control channel): what horses and trainers are about, and the menu's "Tame".
        context.AddConsoleCommand("horses", "horses", "the horses of the loaded world and who of the players' has the horse trainer's trade", _ =>
        {
            var all = view.Horses;
            var wild = all.Where(h => h.Value.Wild).Select(h => h.Key).OrderBy(id => id.Slot).ToList();
            string trainers = string.Join(", ", view.Tamers.OrderBy(p => p.Key.Slot).Select(p =>
                $"{HorseConsole.Name(p.Key.Slot, p.Key.Generation)} Beast Taming {p.Value:0}{(horses.Rules.IsTrainer(p.Value) ? " (a horse trainer)" : "")}"));
            return $"{all.Count} horse(s), {wild.Count} of them wild{(wild.Count > 0 ? ": " + string.Join(" ", wild.Take(12).Select(id => HorseConsole.Name(id.Slot, id.Generation))) : "")}. "
                + $"The trade asks Beast Taming {horses.Rules.Tuning.TrainerSkill:0}. The players' characters: {(trainers.Length > 0 ? trainers : "none read yet")}";
        });
        context.AddConsoleCommand("horse-tame", "horse-tame <c:slot.gen>", "the first selected character goes to break in that wild horse (a horse trainer's work), as the menu's Tame does", c =>
        {
            if (c.Selected.Count == 0) return "select a character first";
            if (c.Arguments.Count == 0 || HorseConsole.ParseId(c.Arguments[0]) is not { } named) return "which horse? horse-tame <c:slot.gen> (the horses command lists the wild ones)";

            var tamer = c.Selected[0];
            var horse = new CharacterId(named.Slot, named.Generation);
            string who = HorseConsole.Name(tamer.Slot, tamer.Generation);
            if (HorseConsole.Refusal(who, view.Tamers.TryGetValue(tamer, out float level) ? level : null, horses.Rules.Tuning.TrainerSkill,
                    view.Horses.TryGetValue(horse, out var seen) ? seen.Wild : null) is { } no)
                return no;

            c.Enqueue(new HorseTame(tamer, horse) { Tick = c.Tick });
            return $"{who} goes to break in {c.Arguments[0]}";
        });

        var controller = new CombatController(context, view, tuning);
        var toggle = context.AddKeyAction("toggle", "Combat mode", controller.Toggle, Binding.Of(Key.F));
        toggle.After = InputAction.ToggleSneak;
        context.AddKeyAction("view", "Combat mode: first / third person", controller.ToggleView, Binding.Of(Key.V));
        context.AddKeyAction("mount", "Combat mode: mount / dismount", controller.ToggleMount, Binding.Of(Key.G));
        context.AddFrame(controller.Frame);
        context.AddUi(new CombatHud(view, controller, horses.Rules));
        HostBridge.Patch(context.Harmony, context.Log);
    }
}

/// <summary>
/// Stamina and poise bars on the character panel, and combat mode's keys while it is on.
/// </summary>
sealed class CombatHud(CombatModeView view, CombatController controller, HorseRules trade) : IUiExtension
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

        registration.AddCharacterPanelLines(context =>
            view.Horses.TryGetValue(context.Character.Id, out var horse) ? HorseLines(horse) : []);

        // "Tame" on a wild horse, for the first selected character: only a horse trainer breaks one in, and the row says so to anybody else.
        registration.AddCharacterMenuVerbs(context =>
        {
            if (context.Selected.Count == 0 || !view.Horses.TryGetValue(context.Target.Id, out var horse) || !horse.Wild) return [];

            var tamer = context.Selected[0];
            var target = context.Target.Id;
            if (view.Tamers.TryGetValue(tamer, out float level) && !trade.IsTrainer(level))
                return [new UiMenuVerb($"Tame (a horse trainer's work: Beast Taming {trade.Tuning.TrainerSkill:0}, yours {level:0})", () => { }) { Unavailable = true }];

            return [new UiMenuVerb("Tame", () => context.Enqueue(new HorseTame(tamer, target) { Tick = context.Tick }))];
        });

        registration.AddKeyInput(input => controller.Active && input.Kind == UiKeyInputKind.Down && Taken.Contains(input.Key));
    }

    static IEnumerable<UiCharacterLine> HorseLines(HorseView h)
    {
        var p = h.Profile;
        string fear = p.Fear switch { < 0.45f => "steady", < 0.8f => "calm", < 1.1f => "wary", < 1.4f => "skittish", _ => "flighty" };
        string age = HorseRules.AgeWord(h.Age);
        string state = h.Bolting ? " (bolting!)" : h.Wild ? " (wild: a horse trainer can break it in)" : "";
        return
        [
            new UiCharacterLine("Horse", $"{age} ({h.Age * 100:0}){state}",
                Tooltip: "A horse's speed, strength and fear come from its age, how young it still is, its battles and its breed."),
            new UiCharacterLine("Speed", $"x{p.Speed:0.00}", Bar: Math.Clamp(p.Speed / 1.4f, 0, 1),
                Tooltip: $"Running speed against a grown average horse (breed x{h.Breed.Speed:0.00}). Quickest just after it grows up."),
            new UiCharacterLine("Strength", $"x{p.Strength:0.00}", Bar: Math.Clamp(p.Strength / 1.4f, 0, 1),
                Tooltip: $"Strength and carrying against a grown average horse (breed x{h.Breed.Strength:0.00}). Grows with age, fades when old."),
            new UiCharacterLine("Fear", $"{fear} ({p.Fear:0.00})", Bar: Math.Clamp(p.Fear / 1.6f, 0, 1),
                Tooltip: "How easily it panics and bolts or throws its rider. Young horses are flighty; battles and age steady it; Beast Taming calms it."),
            new UiCharacterLine("Battles", $"{h.Experience:0.0} ({p.Seasoned * 100:0}% seasoned)", Bar: p.Seasoned,
                Tooltip: "Combat experience: time under danger and hits taken. A seasoned horse is calmer, a little stronger and faster."),
        ];
    }

    static float Fill(float value, float max) => max > 0 ? Math.Clamp(value / max, 0, 1) : 0;
}
