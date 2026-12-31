using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The world of a server everybody shares: it can begin with the one the Node server kept, is never replaced by accident, and answers the desktop client.
/// </summary>
public class ServerWorldTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), $"aow-{Guid.NewGuid():n}.json");

    static string NodeSave()
    {
        using var packed = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "golden", "save.json.gz")), CompressionMode.Decompress);
        using var text = new StreamReader(packed, Encoding.UTF8);
        return text.ReadToEnd();
    }

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void The_nodes_servers_world_goes_on_at_the_games_pace()
    {
        File.WriteAllText(_file, NodeSave());
        var node = Persist.Deserialize(NodeSave());
        var host = new StrategicHost(new HostSettings { DaysPerGameHour = 2 }) { BeginWith = _file, Careful = true };
        host.Advance(1000, 1);
        Assert.Null(host.Trouble);
        Assert.Equal(Persist.Serialize(node), Persist.Serialize(host.World!));
        host.Advance(1000.5, 1);
        Assert.Equal(node.Tick + 1, host.World!.Tick);

        // From then on it is in the game's own save, and the file is no longer looked at.
        using var save = new MemoryStream();
        host.Write(save);
        File.WriteAllText(_file, "gone");
        save.Position = 0;
        var later = new StrategicHost(host.Settings) { BeginWith = _file, Careful = true };
        later.Read(save);
        later.Advance(1001, 1);
        Assert.Equal((node.Tick + 2, (string?)null), (later.World!.Tick, later.Trouble));
    }

    [Theory]
    [InlineData("not a world")]
    [InlineData("{}")]
    [InlineData(null)]
    public void A_world_to_begin_with_that_cannot_be_read_is_not_replaced_by_a_new_one(string? text)
    {
        if (text is not null) File.WriteAllText(_file, text);
        var host = new StrategicHost(new HostSettings()) { BeginWith = _file, Careful = true };
        host.Advance(0, 1);
        host.Advance(1, 1);
        Assert.Null(host.World);
        Assert.Contains(_file, host.Trouble);
    }

    [Fact]
    public void A_damaged_save_is_kept_as_it_was()
    {
        byte[] damaged = [0x41, 0x6F, 0x57, 0x31, 1, 0, 0, 0, 1, 9, 9, 9];
        var host = new StrategicHost(new HostSettings()) { Careful = true };
        Assert.Throws<InvalidDataException>(() => host.Read(new MemoryStream(damaged)));
        host.Advance(5, 1);
        Assert.Null(host.World);
        using var save = new MemoryStream();
        host.Write(save);
        Assert.Equal(damaged, save.ToArray());
    }

    [Fact]
    public void The_client_finds_its_way_through_the_api()
    {
        var host = new StrategicHost(new HostSettings { Seed = 7 });
        StrategicHost? given = null;
        var errors = new List<string>();
        var api = new MapApi(() => given, () => { }, () => 1797388617439, errors.Add);
        string key = new('a', 64);
        (int Status, JsonNode Body) Ask(string method, string path, string? body = null, string? army = null, string? auth = null)
        {
            var r = api.Answer(method, path, name => name == "name" ? "Ana" : name == "army" ? army : null, auth ?? $"Bearer {key}", body is null ? null : Encoding.UTF8.GetBytes(body));
            return (r.Status, JsonNode.Parse(r.Body)!);
        }

        Assert.Equal(503, Ask("GET", "/v1/map").Status);
        given = host;
        Assert.Equal(503, Ask("GET", "/v1/map").Status);
        host.Advance(0, 1);
        var w = host.World!;
        Assert.Equal(120, Ask("GET", "/v1/map").Body["sites"]!.AsArray().Count);
        var first = api.Answer("GET", "/v1/map", _ => null, null, null);
        Assert.Equal(first.Tag, api.Answer("GET", "/v1/map", _ => null, null, null).Tag);
        Assert.Equal((409, "offline"), Ask("POST", "/v1/play", "{\"name\":\"Ana\"}") is var (status, no) ? (status, (string?)no["code"]) : default);

        Citizens.Join(w, "key_1", "Ana");
        var nation = w.Factions.Values.First(f => Armies.ArmiesOf(w, f.Id).Count == 0);
        Assert.Equal(200, Ask("POST", "/v1/play", $"{{\"name\":\"Ana\",\"newName\":\"Mulan\",\"faction\":{{\"choice\":\"join\",\"id\":{nation.Id}}}}}").Status);
        Assert.NotEqual(first.Tag, api.Answer("GET", "/v1/map", _ => null, null, null).Tag);
        Assert.Equal("Mulan", (string?)Ask("GET", "/v1/me").Body["you"]!["name"]);
        Assert.Equal(nation.Id, (int)Ask("GET", "/v1/realm").Body["nation"]!["id"]!);
        Assert.Equal(200, Ask("GET", "/v1/table").Status);
        Assert.Equal((404, "table_lost"), Ask("GET", "/v1/table", army: "5") is var (s, b) ? (s, (string?)b["code"]) : default);
        Assert.False((bool)Ask("POST", "/v1/order", "{\"name\":\"Ana\",\"order\":{\"type\":\"raise_army\",\"amount\":5}}").Body["order"]!["ok"]!);

        Assert.Equal(401, Ask("GET", "/v1/me", auth: "Bearer nonsense").Status);
        Assert.Equal(403, Ask("GET", "/v1/me", auth: $"Bearer {new string('b', 64)}").Status);
        Assert.Equal(404, Ask("GET", "/v1/secrets").Status);
        Assert.Equal(405, Ask("POST", "/v1/map", "{}").Status);
        Assert.Equal(405, Ask("DELETE", "/v1/map").Status);
        foreach (string bad in (string[])["", "{", "{\"a\":1,\"a\":2}", new string(' ', 5000)]) Assert.Equal(400, Ask("POST", "/v1/play", bad).Status);
        foreach (string odd in (string[])["null", "[]", "5"]) Assert.Equal(400, Ask("POST", "/v1/table", odd).Status);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Days_and_requests_take_turns()
    {
        var host = new StrategicHost(new HostSettings { Seed = 7, DaysPerGameHour = 1, MaxDaysPerTick = 1 });
        host.Advance(0, 1);
        Citizens.Join(host.World!, "key_1", "Ana");
        var errors = new List<string>();
        var api = new MapApi(() => host, () => { }, () => 0, errors.Add);
        string auth = $"Bearer {new string('a', 64)}";
        byte[] play = Encoding.UTF8.GetBytes("{\"name\":\"Ana\",\"newName\":\"Mulan\",\"faction\":{\"choice\":\"join\",\"id\":1}}"), order = Encoding.UTF8.GetBytes("{\"name\":\"Ana\",\"order\":{\"type\":\"conspire\"}}");
        Assert.Equal(200, api.Answer("POST", "/v1/play", _ => null, auth, play).Status);
        using var done = new CancellationTokenSource();
        var asking = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            int n = 0;
            do
            {
                api.Answer("GET", (n % 3) switch { 0 => "/v1/map", 1 => "/v1/me", _ => "/v1/realm" }, _ => "Ana", auth, null);
                api.Answer("POST", "/v1/order", _ => null, auth, order);
                n++;
            }
            while (!done.IsCancellationRequested);
            return n;
        })).ToList();
        for (int day = 1; day <= 300; day++)
        {
            lock (host.Gate) host.Advance(day, 1);
            lock (host.Gate) _ = host.View();
        }
        done.Cancel();
        Assert.All(await Task.WhenAll(asking), n => Assert.True(n > 0));
        Assert.Equal(300, host.World!.Tick);
        Assert.Empty(errors);
    }
}
