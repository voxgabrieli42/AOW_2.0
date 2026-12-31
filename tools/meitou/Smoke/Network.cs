using System.Reflection;
using ArtOfWar.Core.Hosting;
using ArtOfWar.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Network;
using Meitou.Simulation.Player;

/// <summary>
/// The mod on a server: what joined games are sent, and what their players ask, through Meitou's own registrations and bytes but no connection.
/// Two players are seated with the engine's internal call, since the join command needs the game's data.
/// </summary>
static class Network
{
    const string Ana = "key_0123456789abcdef0123456789abcdef", Bo = "steam_76561198000000001";

    public static void Run(Action<bool, string> check)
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

        var extras = new ModSnapshotExtras();
        extras.Add(ModExtraType.Of("art-of-war", "nations", new ViewCodec()));
        extras.Add(ModExtraType.Of("art-of-war", "citizens", new CitizensCodec()));
        var commands = new ModCommands();
        commands.Add(ModCommandType.Of<CitizenCommand>("art-of-war", "citizen", new CitizenCommandCodec(), CitizenSystem.Allows));

        // What a joined game holds after a frame, and how many bytes it took.
        (StrategicView? View, CitizensView? Citizens, int Bytes) Joined()
        {
            var blobs = extras.Encode(world.Snapshot.Extras);
            var made = extras.Decode(blobs);
            using var view = new MemoryStream();
            new ViewCodec().Write(new BinaryWriter(view), world.Snapshot.Extra<StrategicView>()!);
            return (made.OfType<StrategicView>().SingleOrDefault(), made.OfType<CitizensView>().SingleOrDefault(), (int)view.Length);
        }

        var first = Joined();
        var sent = world.Snapshot.Extra<StrategicView>()!;
        check(first.View is { } v && v.Day == sent.Day && v.Nations.SequenceEqual(sent.Nations) && v.Places.SequenceEqual(sent.Places) && v.News.SequenceEqual(sent.News),
            $"a joined game gets the server's nations, places and news ({first.Bytes} bytes before packing)");

        // A request as it leaves a player's game and reaches the server: the bytes, then the seat of the connection.
        bool Ask(int seat, CitizenRequest request)
        {
            byte[] bytes = commands.Encode(new CitizenCommand(request) { Tick = world.Tick, Seat = 2 })!; // what a payload says of its seat is not believed
            if (!commands.TryDecode(bytes, seat, out var command) || command is null || !commands.Allows(world, command)) return false;
            world.Commands.Enqueue(command with { Tick = world.Tick });
            world.RunTicks(2);
            return true;
        }
        int nation = sent.Nations[0].Id;
        check(Ask(1, new(CitizenAct.Enlist, nation)), "a player's request is taken");
        var people = Joined().Citizens!;
        check(people.At(1) is { } you && you.Nation == nation && you.Name == "Zhuge Liang" && people.At(2) is null, $"it is theirs, by the connection's seat: {people.At(1)}");
        check(!Ask(0, new(CitizenAct.Enlist, nation)), "the server's own seat is nobody");
        check(!Ask(1, new(CitizenAct.Order, 0, new string('x', CitizenRequest.MaxText + 1))) && !Ask(1, new((CitizenAct)77)), "an endless request and an unknown one are not let in");
        check(Ask(1, new(CitizenAct.Order, 0, "{\"type\":\"recruit\",\"type\":1}")) && !Ask(1, new(CitizenAct.Order, 0, "{\"type\":\"expel\",\"member\":1}")), "a garbled order is only refused, and a presumptuous one is turned away at the door");

        world.Players.Seats[1].Away = true;
        world.RunTicks(2);
        check(!Ask(1, new(CitizenAct.Resign)) && Joined().Citizens!.People.Count == 0, "somebody who left asks nothing and is not shown");
        world.Players.Seats[1].Away = false;
        world.RunTicks(2);
        check(Joined().Citizens!.At(1)?.Nation == nation, "and is in their nation when they come back");

        // A game of one's own: no server, no connection, and a seat without an identity.
        var own = new StrategicSystem(new HostSettings(), errors.Add);
        var alone = new World(new WorldSettings { Seed = 7 }, new OpenGroundWalkability((_, _) => 0), [own, new CitizenSystem(errors.Add)]);
        alone.RunTicks(2);
        alone.TakeMessages();
        alone.Commands.Enqueue(new CitizenCommand(new(CitizenAct.Enlist, nation)) { Tick = alone.Tick });
        alone.RunTicks(2);
        var answers = alone.TakeMessages();
        check(answers.Any(a => a.StartsWith("You now serve")) && alone.Snapshot.Extra<CitizensView>()?.At(0)?.Nation == nation, $"in a game of one's own it works the same: {string.Join(" | ", answers)}");
        check(errors.Count == 0, $"no errors logged ({string.Join("; ", errors)})");
    }
}
