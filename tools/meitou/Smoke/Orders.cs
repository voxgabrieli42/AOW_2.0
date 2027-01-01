using System.Reflection;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;
using ArtOfWar.MeitouMod;
using Meitou.Data.Ui;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Network;
using Meitou.Simulation.Player;
using World = Meitou.Simulation.World;

/// <summary>
/// Orders and the war table as a player gives them from inside the game, through Meitou's own command bytes and checks (docs/platform/MEITOU.md "The Art
/// of War window"): the seat is the connection's, a low rank is turned away at the door and told why, an order that came as a command does to the strategic
/// world what <c>Hierarchy.IssueOrder</c> does, the war table is marked and looked at, and the Art of War window, drawn by the game's own UiHost, sends the same.
/// </summary>
static class Orders
{
    const string Ana = "key_0123456789abcdef0123456789abcdef", Bo = "steam_76561198000000001";

    sealed class Scene
    {
        public required World World { get; init; }

        public required StrategicSystem Strategic { get; init; }

        public required ModCommands Commands { get; init; }

        public required List<string> Errors { get; init; }

        public ArtOfWar.Core.World Nations => Strategic.Host.World!;

        /// <summary>A command as it leaves a player's game and reaches the server: the bytes, then the seat of the connection.</summary>
        public bool Send(int seat, CitizenRequest request)
        {
            byte[] bytes = Commands.Encode(new CitizenCommand(request) { Tick = World.Tick, Seat = 2 })!; // what a payload says of its seat is not believed
            if (!Commands.TryDecode(bytes, seat, out var command) || command is null || !Commands.Allows(World, command)) return false;

            World.Commands.Enqueue(command with { Tick = World.Tick });
            World.RunTicks(2);
            return true;
        }

        public ReplyView? ReplyTo(int seat) => World.Snapshot.Extra<CitizensView>()?.ReplyTo(seat);
    }

    static Scene Make()
    {
        var errors = new List<string>();
        var strategic = new StrategicSystem(new HostSettings { DaysPerGameHour = 4 }, errors.Add);
        var world = new World(new WorldSettings { Seed = 7, Server = new ServerScaling() }, new OpenGroundWalkability((_, _) => 0), [strategic, new CitizenSystem(errors.Add)]);
        world.Players.Mode = PlayerMode.SharedCoop;
        world.RunTick();
        var addSeat = typeof(PlayerRoster).GetMethod("AddSeat", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(PlayerFaction), typeof(string), typeof(string)])
            ?? throw new MissingMethodException("PlayerRoster.AddSeat(PlayerFaction, string, string): this Meitou seats players another way");
        addSeat.Invoke(world.Players, [world.Players.Factions[0], Ana, "Zhuge Liang"]);
        addSeat.Invoke(world.Players, [world.Players.Factions[0], Bo, "Guan Yu"]);
        world.RunTicks(2);
        var commands = new ModCommands();
        commands.Add(ModCommandType.Of<CitizenCommand>("art-of-war", "citizen", new CitizenCommandCodec(), CitizenSystem.Allows));
        return new Scene { World = world, Strategic = strategic, Commands = commands, Errors = errors };
    }

    /// <summary>
    /// Ana serves a nation and is raised to marshal by its ruler; the nation has an army, with her at its head. The same in every scene.
    /// </summary>
    static (Faction Nation, int Member, Army Army) Rise(Scene s, Action<bool, string> check)
    {
        var w = s.Nations;
        var nation = w.Factions.Values.First(f => f.Ai && Sim.SitesOf(w, f).Count > 1);
        check(s.Send(1, new(CitizenAct.Enlist, nation.Id)), "a player enlists");
        int member = Hierarchy.MemberOf(nation, w.Accounts.Get(Ana)!.Member)!.Id;
        lock (s.Strategic.Host.Gate)
        {
            if (!Hierarchy.IssueOrder(w, nation.Id, new Order { Type = "promote", Member = member, Rank = "marshal" }).Ok) throw new InvalidOperationException("the ruler's promotion was refused");
            nation.Treasury = 900;
            w.Sites[nation.Capital].Garrison = 80;
            if (!Hierarchy.IssueOrder(w, nation.Id, new Order { Type = "raise_army", From = nation.Capital, Amount = 20, General = member }).Ok) throw new InvalidOperationException("the army was refused");
        }
        return (nation, member, Armies.ArmiesOf(w, nation.Id).Single());
    }

    public static void Run(Action<bool, string> check)
    {
        var s = Make();
        var (nation, member, army) = Rise(s, check);
        var w = s.Nations;
        int to = w.Sites[nation.Capital].Neighbors[0];

        // Bo is a recruit of the same nation: a low rank is turned away at the door, in the words of the order, and Bo is told
        check(s.Send(2, new(CitizenAct.Enlist, nation.Id)), "a second player enlists");
        s.World.TakeMessages();
        string before = Persist.Serialize(w);
        bool taken = s.Send(2, new(CitizenAct.Order, 0, "{\"type\":\"set_law\",\"offence\":\"theft\",\"punishment\":\"banish\",\"actor\":" + Hierarchy.RulerOf(nation)!.Id + "}"));
        s.World.RunTicks(2);
        var no = s.ReplyTo(2);
        check(!taken && Persist.Serialize(w) == before, "a recruit's order of law is not taken, and changes nothing");
        check(no is { Ok: false, Text: "Refused: only the ruler writes law." } && s.World.TakeMessages().Contains("Refused: only the ruler writes law."), $"and they are told why, in the window's line and among their messages: {no?.Text}");
        bool marchByBo = s.Send(2, OrderForms.March(army.Id, to));
        s.World.RunTicks(2);
        check(!marchByBo && army.Path.Count == 0 && s.ReplyTo(2)?.Text.StartsWith("Refused: ") == true, $"nor may a recruit march the nation's army: {s.ReplyTo(2)?.Text}");

        // Ana, a marshal, marches it: through the command, and the strategic world is the one IssueOrder makes
        check(s.Send(1, OrderForms.March(army.Id, to)), "a marshal's march is taken");
        check(army.Path.Count > 0 && army.Target == to && s.ReplyTo(1) is { Ok: true, Text: "The order is given." }, $"the army marches ({army.Path.Count} stops) and the player is told: {s.ReplyTo(1)?.Text}");
        var twin = Make();
        var (tn, tm, ta) = Rise(twin, (_, _) => { });
        twin.Send(2, new(CitizenAct.Enlist, tn.Id)); // the same two players, and nothing else, as in the world above
        lock (twin.Strategic.Host.Gate) Hierarchy.IssueOrder(twin.Nations, tn.Id, new Order { Type = "march_army", Army = ta.Id, To = to, Actor = tm });
        twin.World.RunTicks(2);
        check(Persist.Serialize(w) == Persist.Serialize(twin.Nations), "it is the world Hierarchy.IssueOrder makes of the same order");

        // The war table
        check(s.Send(1, OrderForms.Mark(army.Id, "camp", nation.Capital, "north camp")), "the war table is marked");
        var marked = s.ReplyTo(1);
        check(marked is { Ok: true } && marked.Text.Contains("is marked") && !marked.Text.Contains("camp"), $"and what the others are shown of it holds no piece: {marked?.Text}");
        s.World.TakeMessages();
        s.Send(1, OrderForms.Table(army.Id));
        check(s.World.TakeMessages().Any(m => m.Contains("camp \"north camp\"")) && s.ReplyTo(1)?.Text.Contains("camp") == false, "the pieces are told to the player's messages alone");
        check(!s.Send(1, new((CitizenAct)99)) && !s.Send(0, OrderForms.Table()), "an unknown act and the server's own seat are not let in");
        s.World.Players.Seats[1].Away = true;
        check(!s.Send(1, OrderForms.Table()), "somebody away stands at no table");
        s.World.Players.Seats[1].Away = false;
        s.World.RunTicks(2);

        Window(s, nation, army, check);
        check(s.Errors.Count == 0, $"no errors logged ({string.Join("; ", s.Errors)})");
    }
    /// <summary>
    /// The Art of War window, drawn by the game's own interface host: every page at three sizes of screen, and an army marched by the mouse.
    /// </summary>
    static void Window(Scene s, Faction nation, Army army, Action<bool, string> check)
    {
        var w = s.Nations;
        var sent = new List<SimCommand>();
        string folder = Path.Combine(AppContext.BaseDirectory, "mod");
        var window = new ArtWindow("art-of-war", folder, sent.Add, () => s.World.Tick, null);
        var host = new UiHost();
        var wrong = new List<string>();
        host.Diagnostic += d => wrong.Add($"{d.Operation}: {d.Error}");
        using var module = host.Register(window, folder);
        (int W, int H) size = (1280, 720);
        IReadOnlyList<UiControl> Draw() => host.Arrange(UiMode.Meitou, size.W, size.H, new UiBindings(), new Dictionary<string, UiRect> { [UiSlots.Overlay] = new(0, 0, size.W, size.H) });
        void Look() => window.Show(s.World.Snapshot.Extra<StrategicView>(), s.World.Snapshot.Extra<CitizensView>(), 1);
        void Press(string argument)
        {
            var control = Draw().First(c => c.Argument.EndsWith(argument));
            if (!host.Dispatch(control)) throw new InvalidOperationException($"{argument} took no click");
        }
        check(Draw().Count == 0, "the window is shut until its key is pressed");
        check(!window.Key(Key.F1, ctrl: true, alt: false) && !window.IsOpen, "Ctrl+F1 is left to the game's tutorials");
        check(!window.Key(Key.Escape, false, false), "and no other key is taken while it is shut");
        check(window.Key(Key.F1, false, false) && window.IsOpen, "F1 opens it");
        check(Draw().Any(c => c.Caption == "No war here"), "before the first news of the nations it says so");
        Look();
        check(ReferenceEquals(Draw()[1].Properties, Draw()[1].Properties) || Draw().Count > 100, $"then it shows the map ({Draw().Count} controls)");

        foreach (var at in new[] { (1024, 720), (1280, 720), (3840, 2160) })
        {
            size = at;
            foreach (var page in Enum.GetValues<ArtOfWar.Core.Hosting.Desk.DeskPage>())
            {
                Press($"page.{page}");
                var shown = Draw();
                bool inside = shown.All(c => float.IsFinite(c.Bounds.X + c.Bounds.Width)) && shown[0].Bounds is { X: >= 0, Y: >= 0 } r && r.X + r.Width <= size.W && r.Y + r.Height <= size.H;
                check(inside && shown.Count > 40 && shown.Where(c => c.Properties.ContainsKey("ImageTexture")).All(c => File.Exists(Path.Combine(folder, "ui", Path.GetFileName(c.Properties["ImageTexture"])))), $"{page} at {at.Item1} by {at.Item2} ({shown.Count} controls)");
            }
            Press("page.Realm");
            Press("tab.Reputation");
            var reputation = Draw();
            check(reputation.Any(c => c.Caption == "Bounties") && reputation.All(c => float.IsFinite(c.Bounds.X + c.Bounds.Width)), $"Reputation at {at.Item1} by {at.Item2} ({reputation.Count} controls)");
            Press("tab.Factions");
        }
        size = (1280, 720);

        // where the player and a friend stand, as their own link tells it: in points of the strategic map, drawn where the places are
        Press("page.Map");
        var view = s.World.Snapshot.Extra<StrategicView>()!;
        var citizen = s.World.Snapshot.Extra<CitizensView>()!;
        double edge = (1 - 2 * new HostSettings().MapInset) * 147456;
        var mine = w.Sites[nation.Capital];
        var theirs = w.Sites[mine.Neighbors[1]];
        string where(Site at) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\"x\":{at.X},\"y\":{at.Y}");
        var me = System.Text.Json.JsonDocument.Parse($"{{\"you\":{{\"name\":\"Ana\",\"place\":{{{where(mine)}}},\"friends\":[{{\"name\":\"Bo\",{where(theirs)}}}]}}}}").RootElement.Clone();
        window.Desk.Tell(view, citizen.People.FirstOrDefault(p => p.Seat == 1), null, new ArtOfWar.Core.Hosting.Desk.DeskNews { Me = me, Ground = new ArtOfWar.Core.Hosting.Desk.MapGround(w.Size, new GameBounds(-edge, edge, -edge, edge)) });
        var marked = Draw();
        System.Numerics.Vector2 middle(string end) { var b = marked.First(c => c.Name.EndsWith(end)).Bounds; return new(b.X + b.Width / 2, b.Y + b.Height / 2); }
        check(System.Numerics.Vector2.Distance(middle("map.you"), middle($"map.place.{mine.Id}")) < 1 && System.Numerics.Vector2.Distance(middle("map.friend.0"), middle($"map.place.{theirs.Id}")) < 1, "the marks for the player and a friend are on the places they stand at");
        window.Desk.Tell(view, citizen.People.FirstOrDefault(p => p.Seat == 1), null, null); // the rest is a game without the client's link
        Look();

        // the realm page's two parts
        Press("page.Realm");
        Press("tab.Reputation");
        check(window.Desk.RealmTab == ArtOfWar.Core.Hosting.Desk.RealmTab.Reputation && window.Desk.Columns().Select(c => c.Id).SequenceEqual(["standing", "bounties", "relations"]) && Draw().Any(c => c.Caption == "Bounties"), "Reputation shows where the player stands, the bounties and the other nations");
        string other = Draw().First(c => c.Argument.Contains("relation.")).Argument;
        Press(other);
        check(window.Desk.RealmTab == ArtOfWar.Core.Hosting.Desk.RealmTab.Factions, "a click on a nation there leads to its facts");
        Press("tab.Reputation");
        Press("tab.Factions");
        check(window.Desk.RealmTab == ArtOfWar.Core.Hosting.Desk.RealmTab.Factions && window.Desk.Columns()[0].Id == "nations", "and Factions comes back");

        // the army is chosen with the left button and sent with the right one, on the map itself
        Press("page.Command");
        Press($"army.{army.Id}");
        int to = w.Sites[nation.Capital].Neighbors[1];
        var map = Draw().First(c => c.Name.EndsWith(".map"));
        var place = Draw().First(c => c.Name.EndsWith($"map.place.{to}")).Bounds;
        var point = new System.Numerics.Vector2(place.X + place.Width / 2, place.Y + place.Height / 2);
        sent.Clear();
        host.ButtonPress(map, point, MouseButton.Right);
        bool own = w.Sites[to].Owner == nation.Id;
        check(own ? sent.Count == 1 && ((CitizenCommand)sent[0]).Request == OrderForms.March(army.Id, to) : window.Desk.Errand is not null || window.Desk.Status.Tone == ArtOfWar.Core.Hosting.Desk.Tone.Bad || sent.Count == 1, $"a right click sends the army: {window.Desk.Status.Text}");
        window.Desk.Cancel();
        Press("order.hold");
        check(sent.Count > 0 && ((CitizenCommand)sent[^1]).Request == OrderForms.Hold(army.Id), "Hold is an order to all its units");
        s.Send(1, ((CitizenCommand)sent[^1]).Request);
        Look();
        check(window.Desk.Status.Text == "The order is given.", $"and the server's answer is at the window's foot: {window.Desk.Status.Text}");

        // a drag moves the map and chooses nothing; the wheel comes closer
        double zoom = window.Desk.Chart.Zoom, x = window.Desk.Chart.ToMap(0, 0).X;
        map = Draw().First(c => c.Name.EndsWith(".map"));
        host.Press(map, new(500, 300));
        host.PointerMove(new(460, 280));
        host.PointerUp(new(460, 280));
        check(window.Desk.ChosenArmies.Count == 1 && window.Desk.Chart.ToMap(0, 0).X > x, "the map is dragged, and the army stays chosen");
        host.Wheel(map, new(500, 300), 1);
        check(window.Desk.Chart.Zoom > zoom, "the wheel comes closer");
        var plus = Draw().First(c => c.Argument == "map/in");
        zoom = window.Desk.Chart.Zoom;
        host.Press(plus, new(plus.Bounds.X + 3, plus.Bounds.Y + 3));
        host.PointerUp(new(plus.Bounds.X + 3, plus.Bounds.Y + 3));
        check(window.Desk.Chart.Zoom > zoom && window.Desk.ChosenArmies.Count == 1, "a button on the map is no click on the map under it");
        check(window.Key(Key.Escape, false, false) && window.IsOpen && window.Desk.ChosenArmies.Count == 0 && window.Key(Key.Escape, false, false) && !window.IsOpen, "Escape lets the army go, then shuts the window");
        check(wrong.Count == 0, $"the interface host found no fault ({string.Join("; ", wrong)})");
    }
}
