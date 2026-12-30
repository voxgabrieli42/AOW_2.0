using System.Reflection;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;
using ArtOfWar.MeitouMod;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Network;
using Meitou.Simulation.Player;
using World = Meitou.Simulation.World;

/// <summary>
/// Orders and the war table as a player gives them from inside the game, through Meitou's own command bytes and checks (docs/platform/MEITOU.md "The orders
/// window"): the seat is the connection's, a low rank is turned away at the door and told why, an order that came as a command does to the strategic
/// world what <c>Hierarchy.IssueOrder</c> does, the war table is marked and looked at, and the orders window, drawn by the game's own UiHost, sends the same.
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

        // The window, drawn by the game's own interface host
        var sent = new List<SimCommand>();
        var window = new OrdersWindow("art-of-war", sent.Add, () => s.World.Tick);
        var host = new UiHost();
        using var module = host.Register(window);
        UiRect[] slots = [new(0, 0, 1280, 720)];
        IReadOnlyList<UiControl> Draw() => host.Arrange(UiMode.Meitou, 1280, 720, new UiBindings(), new Dictionary<string, UiRect> { [UiSlots.Overlay] = slots[0] });
        void Look() => window.Show(s.World.Snapshot.Extra<StrategicView>(), s.World.Snapshot.Extra<CitizensView>(), 1);
        void Press(string name)
        {
            var control = Draw().First(c => c.Name.EndsWith(name));
            if (!host.Dispatch(control)) throw new InvalidOperationException($"{name} took no click");
        }
        Look();
        check(Draw().Count == 0, "the window is shut until its key is pressed");
        window.Toggle();
        var shown = Draw();
        check(shown.Any(c => c.Caption?.Contains("Zhuge Liang, marshal of") == true), $"it shows the player's nation and rank ({shown.Count} controls)");
        Press("tab.Army");
        Press($"army.{army.Id}");
        Press($"place.{w.Sites[nation.Capital].Neighbors[1]}");
        sent.Clear();
        Press("hold");
        check(sent.Count == 1 && ((CitizenCommand)sent[0]).Request == OrderForms.Hold(army.Id), "Hold sends the order to the army chosen");
        Press("march");
        check(sent.Count == 2 && ((CitizenCommand)sent[1]).Request == OrderForms.March(army.Id, w.Sites[nation.Capital].Neighbors[1]), "March sends it to the place chosen");
        Press("attack");
        check(sent.Count == 2 && window.Status.StartsWith("An attack is on a place of another nation"), "an attack on a place of one's own nation is not sent");
        Press("tab.Table");
        Press("view");
        check(sent.Count == 3 && ((CitizenCommand)sent[2]).Request == OrderForms.Table(army.Id), "the war table button asks for the army's table");
        // what the window sent is what the server takes; its answer comes back to the window
        foreach (var command in sent.Skip(1).Take(1).Cast<CitizenCommand>()) s.Send(1, command.Request);
        Look();
        check(window.Status.StartsWith("Server: "), $"and the server's answer is the window's last line: {window.Status}");
        check(s.Errors.Count == 0, $"no errors logged ({string.Join("; ", s.Errors)})");
    }
}
