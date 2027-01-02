using System.Reflection;
using ArtOfWar.Core.Hosting.Desk;
using ArtOfWar.MeitouMod;
using Meitou.Content;
using Meitou.Data.Ui;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;

/// <summary>
/// How the Art of War menu is reached (docs/platform/MEITOU.md "The Art of War window"): the keys the mod asks the game for, F1 against the game's own
/// bindings and interface host, the button where the classic HUD had the tutorials', and the headquarters tent's button.
/// </summary>
static class Menu
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Run(Action<bool, string> check)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "mod");
        var context = Initialize(folder);
        var registrations = context.GetType().GetProperty("Pending", All)!.GetValue(context)!;
        T Registered<T>(string name) => (T)registrations.GetType().GetProperty(name, All)!.GetValue(registrations)!;

        var keys = Registered<List<ModKeyAction>>("KeyActions");
        check(keys is [{ Name: "menu" }] && keys[0].Defaults.Count == 0, $"the mod asks for one key action, the menu, with no default ({string.Join(", ", keys.Select(k => k.Name))})");

        var bindings = new InputBindings();
        var left = bindings.UseModActions(keys, null);
        bool Held(Key key) => Enum.GetValues<InputAction>().Any(a => bindings.Get(a).Contains(Binding.Of(key)));
        check(left.Count == 0 && bindings.Get(InputAction.ToggleHelp).Contains(Binding.Of(Key.F1)) && !Held(Key.U) && !Held(Key.Z),
            "in the game's own bindings F1 is still toggle_help's, and U and Z are nobody's");
        var wished = new ModKeyAction[] { Action("menu", Key.F1) };
        check(new InputBindings().UseModActions(wished, null) is [var why] && why.Contains("left out"), "a key action could not have taken F1 by default: Meitou leaves it out");

        var window = Registered<List<IUiExtension>>("Ui").OfType<ArtWindow>().Single();
        var host = new UiHost();
        var wrong = new List<string>();
        host.Diagnostic += d => wrong.Add($"{d.Operation}: {d.Error}");
        using var module = host.Register(window, folder);
        var empty = new World(new WorldSettings { Seed = 1 }, new OpenGroundWalkability((_, _) => 0), []);
        empty.RunTick();
        bool Press(Key key, bool ctrl = false) => (bool)typeof(UiHost).GetMethod("KeyInputTaken", All)!.Invoke(host,
            [new UiKeyInput(UiKeyInputKind.Down, key, [], empty.Snapshot, () => 0, _ => { }) { Ctrl = ctrl }])!;
        check(Press(Key.F1) && window.IsOpen, "F1 reaches the menu as an interface key, before the game's bindings, and opens it");
        check(Press(Key.F1) && !window.IsOpen, "and shuts it");
        check(!Press(Key.F1, ctrl: true) && !window.IsOpen && bindings.Matches(InputAction.ToggleHelp, Key.F1, KeyModifiers.Ctrl), "Ctrl+F1 goes on to the tutorials");

        // The classic HUD: any control stands in for the game's own button, which only its name tells apart
        host.Arrange(UiMode.Meitou, 1280, 720, new UiBindings(), new Dictionary<string, UiRect>());
        window.Toggle();
        var any = host.Arrange(UiMode.Meitou, 1280, 720, new UiBindings(), new Dictionary<string, UiRect> { [UiSlots.Overlay] = new(0, 0, 1280, 720) })[0];
        window.Toggle();
        List<UiControl> hud = [any with { Name = ArtWindow.HelpButton, Caption = "HLP", Bounds = new UiRect(10, 600, 60, 30) }];
        var viewType = typeof(UiHost).Assembly.GetType("Meitou.Game.Ui.ScreenView")!;
        object view = viewType.GetConstructors(All).First(c => c.GetParameters().Length == 8).Invoke(["hud", "hud", null, null, null, empty.Snapshot, (Func<long>)(() => 0), (Action<SimCommand>)(_ => { })]);
        typeof(UiHost).GetMethod("ArrangeScreenControls", All)!.Invoke(host, [view, hud, UiMode.Meitou, 1280, 720]);
        var mine = hud.LastOrDefault(c => c.Name != ArtWindow.HelpButton);
        check(hud[0].Caption == "AOW" && mine is not null && mine.Bounds == hud[0].Bounds, $"the classic HUD's tutorials button says AOW and ours lies over it ({hud.Count} controls)");
        check(mine is not null && host.DispatchScreen("hud", mine.Name) && window.IsOpen, "and a click on it opens the menu, not the tutorials");
        window.Toggle();

        // The headquarters tent
        var tent = Registered<List<IUiExtension>>("Ui").OfType<WarTable>().Single();
        var button = tent.Buttons("aow_hq_tent_large").SingleOrDefault();
        check(button is not null && !tent.Buttons("house").Any(), "the War table button is on a headquarters tent and no other building");
        var pressed = button is null ? null : button.GetType().GetProperties(All).FirstOrDefault(p => p.PropertyType == typeof(Action))?.GetValue(button) as Action;
        pressed?.Invoke();
        check(window.IsOpen && window.Desk.Page == DeskPage.Command, "and it opens the menu on the armies and their war tables");
        check(wrong.Count == 0, $"the interface host found no fault ({string.Join("; ", wrong)})");
    }

    /// <summary>
    /// The mod's entry, run as Meitou runs it, with what it registers kept for a look.
    /// </summary>
    static ModContext Initialize(string folder)
    {
        var game = typeof(ModContext).Assembly;
        var info = new ModInfo("ArtOfWar", Path.Combine(folder, "ArtOfWar.mod"), default);
        var manifest = new CodeModManifest("ArtOfWar.Meitou.dll", 10, [], "0.0.0");
        var mod = Activator.CreateInstance(game.GetType("Meitou.Modding.LoadedMod")!, All, null, [info, manifest], null)!;
        var registry = Activator.CreateInstance(game.GetType("Meitou.Modding.ModRegistry")!, true)!;
        var context = (ModContext)typeof(ModContext).GetConstructors(All).Single().Invoke([mod, registry, null, null, null, new Dictionary<string, string>(), null]);
        new ArtOfWarMod().Initialize(context);
        return context;
    }

    static ModKeyAction Action(string name, Key key) => (ModKeyAction)typeof(ModKeyAction).GetConstructors(All).Single().Invoke(
        ["art-of-war", "Art of War", name, name, (Action<ModKeyContext>)(_ => { }), new List<Binding> { Binding.Of(key) }]);
}
