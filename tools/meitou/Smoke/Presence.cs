using System.Net.Http.Headers;
using System.Numerics;
using System.Reflection;
using System.Text.Json.Nodes;
using ArtOfWar.Bridge;
using ArtOfWar.Core.Hosting;
using ArtOfWar.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Player;

/// <summary>
/// Who plays on a Meitou server, as the mod reads it and as the strategic server hears it. A dedicated server's world without a window, game data
/// or network: the players are seated with the engine's own internal call, since the join command needs the game's data. The half that needs a
/// strategic server runs when the environment names one (tools/meitou/presence.sh starts a throwaway one).
/// </summary>
static class Presence
{
    const string Ana = "key_0123456789abcdef0123456789abcdef", Bo = "steam_76561198000000001";

    public static async Task Run(Action<bool, string> check)
    {
        var bridge = BridgeSettings.FromEnvironment(Environment.GetEnvironmentVariable);
        var lines = new List<string>();
        void Log(string line)
        {
            lock (lines) lines.Add(line);
        }

        var players = new SeatedPlayers(bridge ?? new BridgeSettings("127.0.0.1", 4099, "smoke", new byte[32]), Log, Log);
        var strategic = new StrategicSystem(new HostSettings(), Log, standby: true);
        var world = new World(new WorldSettings { Seed = 7, Server = new ServerScaling() }, new OpenGroundWalkability((_, _) => 0), [strategic, new PresenceSystem(players)]);
        world.Players.Mode = PlayerMode.SharedCoop;
        world.RunTick();
        check(players.Present().Count == 0, "an empty server reports nobody (seat 0 is the server's own)");

        var addSeat = typeof(PlayerRoster).GetMethod("AddSeat", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(PlayerFaction), typeof(string), typeof(string)])
            ?? throw new MissingMethodException("PlayerRoster.AddSeat(PlayerFaction, string, string): this Meitou seats players another way");
        void Join(string id, string name) => addSeat.Invoke(world.Players, [world.Players.Factions[0], id, name]);
        Join(Ana, "Zhuge Liang");
        Join(Bo, "Guan Yu");
        world.RunTicks(2);
        var here = players.Present();
        check(here.Select(p => (p.Id, p.Name)).SequenceEqual([(Ana, "Zhuge Liang"), (Bo, "Guan Yu")]), $"two players at their seats: {string.Join(", ", here.Select(p => $"{p.Name} ({p.Id[..8]}…)"))}");

        world.Players.Seats[1].ViewPosition = new Vector3(-51200, 0, 2700);
        world.RunTicks(31);
        var ana = players.Present()[0];
        check(ana is { X: -51200, Z: 2700 }, $"where a player is comes with them ({ana.X}, {ana.Z})");

        world.Players.Seats[2].Away = true; // the hub does this when the connection ends; no tick runs after it
        check(players.Present().Select(p => p.Id).SequenceEqual([Ana]), "a player who leaves while the game stands still is gone at once");
        world.Players.Seats[2].Away = false;

        check(strategic.Host.World is null && world.Snapshot.Extra<StrategicView>() is null, "a server that reports to the strategic server runs no strategic world of its own");

        using var save = new MemoryStream();
        strategic.Write(save);
        save.Position = 0;
        var loaded = new StrategicSystem(new HostSettings(), Log, standby: true);
        loaded.Read(save);
        check(loaded.Host.World is null && save.Position == save.Length, $"and its saves are written and read without one ({save.Length} bytes)");

        var alone = new World(new WorldSettings { Seed = 7 }, new OpenGroundWalkability((_, _) => 0), [new PresenceSystem(players)]);
        alone.RunTicks(40);
        check(players.Present().Count == 2, "a player's own game reports nothing");

        if (bridge is null || Environment.GetEnvironmentVariable("AOW_MAP_API") is not { Length: > 0 } api)
        {
            players.Link.Dispose();
            Console.WriteLine("     (no strategic server named: tools/meitou/presence.sh runs the rest)");
            return;
        }

        // The strategic server's side, asked as the desktop client asks it
        using var http = new HttpClient { BaseAddress = new Uri(api) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new string('a', 64));
        async Task<JsonNode> Ask(string path) => JsonNode.Parse(await (await http.GetAsync(path)).Content.ReadAsStringAsync())!;
        async Task<bool> Until(string path, Func<JsonNode, bool> holds)
        {
            for (int i = 0; i < 100; i++)
            {
                if (holds(await Ask(path))) return true;
                world.RunTicks(3);
                await Task.Delay(200);
            }
            return false;
        }

        string me = "/v1/me?name=Zhuge%20Liang", table = "/v1/table?name=Zhuge%20Liang";
        check(await Until(me, m => (bool?)m["player"]?["online"] == true), "the strategic server sees the player of the Meitou world online");
        string? answer = (string?)(await Ask(table))["code"];
        check(answer == "no_character", $"the war table no longer answers \"connect to the game server first\" (now: {answer})");
        world.Players.Seats[1].Away = true;
        check(await Until(me, m => (bool?)m["player"]?["online"] == false), "and offline once they have left");
        players.Link.Dispose();
        lock (lines) check(lines.Count == 1 && lines[0].StartsWith("connected to the strategic server"), $"the log says so once: {string.Join(" | ", lines)}");
    }
}
