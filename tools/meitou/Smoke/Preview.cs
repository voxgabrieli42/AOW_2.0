using System.Text.Json;
using System.Text.Json.Nodes;
using ArtOfWar.Bridge;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;
using ArtOfWar.Core.Hosting.Desk;
using ArtOfWar.MeitouMod;
using Meitou.Data.Ui;
using Meitou.Game.Ui;

/// <summary>
/// The Art of War window as the game's own interface host lays it out, page by page, for somebody who rules an empire: written as lists of controls, which
/// tools/meitou/theme/preview.js turns into pictures. The world, the map server and the player's line to it are the real ones.
/// </summary>
static class Preview
{
    const string Ana = "Ana of the Red Banner";

    static readonly string Key = new('b', 64);

    public static async Task<int> Run(string to)
    {
        Directory.CreateDirectory(to);
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var errors = new List<string>();
        var host = new StrategicHost(new HostSettings { Seed = 7 });
        host.Advance(0, 1);
        var w = host.World!;
        while (w.Tick < 2500 && !(w.Tick > 300 && w.Factions.Values.Any(f => f.Empire is not null && Armies.ArmiesOf(w, f.Id).Count > 1))) Sim.Step(w);
        Citizens.Join(w, "key_1", Ana); // at the game, as the map API asks
        host.Changed();
        using var server = new MapServer(port, new MapApi(() => host, () => { }, () => 0, errors.Add), errors.Add);
        server.Start();
        string key = Path.Combine(to, "player.key"), handOff = Path.Combine(to, "ingame.json");
        File.WriteAllText(key, Key);
        File.WriteAllText(handOff, new JsonObject { ["map"] = $"http://127.0.0.1:{port}", ["name"] = Ana, ["keyFile"] = key }.ToJsonString());

        using var link = new PlayerLink(handOff, errors.Add, TimeSpan.FromMilliseconds(100));
        string folder = Path.Combine(AppContext.BaseDirectory, "mod");
        var window = new ArtWindow("art-of-war", folder, _ => { }, () => 0, link);
        var ui = new UiHost();
        ui.Diagnostic += d => errors.Add($"{d.Operation}: {d.Error}");
        using var module = ui.Register(window, folder);
        window.Toggle();
        var nation = w.Factions.Values.First(f => f.Empire is not null && Armies.ArmiesOf(w, f.Id).Count > 1);

        CitizensView? Seats() => link.News.Realm is { } r ? new([new CitizenView(1, nation.Id, r.GetProperty("you").GetProperty("member").GetInt32(), Ana, "", "ruler")]) : null;
        (int W, int H) size = (1280, 720);
        IReadOnlyList<UiControl> Draw() => ui.Arrange(UiMode.Meitou, size.W, size.H, new UiBindings(), new Dictionary<string, UiRect> { [UiSlots.Overlay] = new(0, 0, size.W, size.H) });
        async Task Until(Func<DeskNews, bool> so)
        {
            for (int i = 0; i < 200 && !so(link.News); i++)
            {
                window.Show(host.View(), Seats(), 1);
                await Task.Delay(50);
            }
            if (!so(link.News)) throw new TimeoutException($"{link.News.Problem} | {link.News.Answer} | {string.Join("; ", errors)}");
            window.Show(host.View(), Seats(), 1);
        }
        void Press(string argument) => ui.Dispatch(Draw().FirstOrDefault(c => c.Argument.EndsWith(argument)) ?? throw new InvalidOperationException($"no {argument}"));
        void Save(string name) => File.WriteAllText(Path.Combine(to, $"{name}.json"), JsonSerializer.Serialize(new
        {
            width = size.W, height = size.H,
            controls = Draw().Select(c => new
            {
                c.Name, c.Type, c.Caption, x = c.Bounds.X, y = c.Bounds.Y, w = c.Bounds.Width, h = c.Bounds.Height, back = Of(c.Background), ink = c.TextColour is { } t ? Of(t) : null, c.TextScale, properties = c.Properties,
                clip = c.Clip is { } k ? new[] { k.X, k.Y, k.Width, k.Height } : null,
            }),
        }));
        static float[] Of(System.Numerics.Vector4 v) => [v.X, v.Y, v.Z, v.W];

        await Until(n => n.Me is not null && n.Ground is not null);
        link.Send(new PlayWish(null, Ana, null));
        await Until(n => n.Me?.GetProperty("characters").GetArrayLength() > 0);
        Press("page.You");
        Save("you-new");
        link.Send(new PlayWish(link.News.Me!.Value.GetProperty("character").GetInt32(), null, nation.Id));
        await Until(n => n.Realm is not null);
        lock (host.Gate)
        {
            Hierarchy.RulerOf(nation)!.Rank = "marshal";
            nation.Members.First(m => m.Name == Ana).Rank = "ruler";
            nation.Treasury = 24000;
        }
        await Until(n => n.Realm?.GetProperty("you").GetProperty("rank").GetString() == "ruler");

        foreach (var page in Enum.GetValues<DeskPage>())
        {
            Press($"page.{page}");
            Save(page.ToString().ToLowerInvariant());
        }
        Press("page.Map");
        var army = host.View()!.Armies.First(a => a.Faction == nation.Id);
        window.Desk.Chart.Focus(army.MapX, army.MapY, 3.2);
        window.Desk.Click(army.MapX, army.MapY);
        window.Toggle();
        window.Toggle();
        Save("map-near");
        Press("page.Command");
        Press($"army.{army.Id}");
        Save("command-army");
        Press("/table");
        lock (host.Gate)
        {
            var ruler = nation.Members.First(m => m.Name == Ana);
            var here = Armies.ArmiesOf(w, nation.Id).First(a => a.Id == army.Id);
            var at = w.Sites[here.Site];
            foreach (string edit in new[] { $$"""{"op":"add","kind":"camp","label":"Main camp","at":[{{at.X}},{{at.Y}}]}""", $$"""{"op":"add","kind":"fort","side":"enemy","label":"Watch this","at":[{{at.X + 40}},{{at.Y - 30}}]}""",
                $$"""{"op":"add","kind":"march","label":"At dawn","path":[[{{at.X}},{{at.Y}}],[{{at.X + 25}},{{at.Y + 20}}],[{{at.X + 60}},{{at.Y + 10}}]]}""" }) WarTables.Edit(w, nation, ruler, army.Id, (JsonObject)JsonNode.Parse(edit)!);
        }
        await Until(n => n.Table?.GetProperty("markers").GetArrayLength() == 3);
        Save("command-table");
        Press("page.Court");
        foreach (var tab in Enum.GetValues<CourtTab>())
        {
            Press($"tab.{tab}");
            if (tab == CourtTab.Court) Press(Draw().Last(c => c.Argument.Contains("people/person.")).Argument);
            Save($"court-{tab.ToString().ToLowerInvariant()}");
        }
        Press("page.Command");
        Press("/raise");
        Save("command-ask");
        Press("page.Map");
        window.Desk.Chart.Fit();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 100; i++) Draw();
        double still = clock.Elapsed.TotalMilliseconds / 100;
        clock.Restart();
        for (int i = 0; i < 100; i++)
        {
            window.Key(Meitou.Game.Host.Input.Key.F, false, false); // drawn anew
            Draw();
        }
        Console.WriteLine($"the whole map: {still:0.0} ms a frame as it is, {clock.Elapsed.TotalMilliseconds / 100:0.0} ms drawn anew");
        size = (1024, 720);
        Press("page.Court");
        Save("court-small");
        foreach (string error in errors) Console.WriteLine(error);
        return errors.Count == 0 ? 0 : 1;
    }
}
