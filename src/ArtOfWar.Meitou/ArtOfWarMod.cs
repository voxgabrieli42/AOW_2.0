using ArtOfWar.Bridge;
using ArtOfWar.Core.Hosting;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The mod's entry (meitou.json): the strategic world as a system of the game's tick, its places, armies and battles on the world map, the
/// news of the nations on the notice line, siege damage to town buildings (walls breached into ruins), a key (U by default) that reports on the nations, the Art of War window (F1), and the War table button on a headquarters tent.
/// On a server whose environment names the strategic server, the nations are that server's: they are read from its map and sent to every player's game.
/// </summary>
public sealed class ArtOfWarMod : IMod
{
    public const string SystemName = "art-of-war";

    public void Initialize(ModContext context)
    {
        string file = Path.Combine(context.Folder, "artofwar.json");
        var settings = HostSettings.Load(file);
        var notices = new Notices(settings);
        var players = MapServer.PortFrom(Environment.GetEnvironmentVariable) is null ? PlayersAtSeats(context) : null; // nobody to tell: the nations are here
        var here = NationsHere(context);
        var (served, nations) = here is null ? NationsElsewhere(context, settings) : (false, null);
        nations?.Start();
        context.RegisterSnapshotExtra("nations", new ViewCodec());
        context.RegisterSnapshotExtra("citizens", new CitizensCodec());
        context.RegisterCommand("citizen", new CitizenCommandCodec(), CitizenSystem.Allows);
        context.AddConsoleCommand("nation", CitizenDesk.Usage, NationConsole.Help, NationConsole.Run);
        context.AddSystem(SystemName, _ => new StrategicSystem(settings, context.LogError, standby: players is not null || served, elsewhere: () => nations?.View,
            shared: here is not null, beginWith: here is not null ? BeginWith : null, feed: Path.Combine(context.Folder, "cities.json")), SystemAnchor.End);
        context.AddSystem($"{SystemName}.citizens", _ => new CitizenSystem(context.LogError, here), SystemAnchor.End);
        if (players is not null) context.AddSystem($"{SystemName}.presence", _ => new PresenceSystem(players), SystemAnchor.End);
        context.AddSystem($"{SystemName}.siege", _ => new SiegeSystem(context.Log), SystemAnchor.End);
        context.AddSystem($"{SystemName}.towns", _ => new TownSystem(settings, context.Id, context.Log, context.LogError), SystemAnchor.End);
        context.AddFrame(notices.Show);
        context.AddKeyAction("report", "Art of War: the nations", Report, Key.U); // N is taken by Storage, G by our Combat Mode (docs/platform/MODS.md)
        context.AddUi(new WarMap(context.Id));
        context.AddUi(new WarTable($"{context.Id}.table"));
        var window = new ArtWindow(context.Id, context.Folder, context.Enqueue, () => context.Tick, PlayerLink.FromEnvironment(Environment.GetEnvironmentVariable, context.LogError));
        context.AddUi(window);
        context.AddFrame(window.Frame);
        context.AddKeyAction("window", "Art of War: the war window (also F1)", window.Toggle); // F1 itself comes to it as an interface key: the game holds it for the tutorials
        AddTheme(context);
        if (here is not null) context.Log($"the desktop client is answered on port {MapServer.PortFrom(Environment.GetEnvironmentVariable)}");
        context.Log(served ? "the nations are the strategic server's" : $"{settings.Sites} places, {settings.StartFactions} nations, {settings.DaysPerGameHour} days a game hour ({file})");
    }

    /// <summary>
    /// Our theme for Meitou's interface, which the player may choose in Settings, Interface. Meitou 0.31.1 has a reader for the ui-theme.json in a
    /// mod's folder but never calls it, so it is handed over here. A theme that cannot be read is logged: it is no reason to be without the nations.
    /// </summary>
    static void AddTheme(ModContext context)
    {
        try
        {
            context.MeitouUi.AddThemeJson(File.ReadAllText(Path.Combine(context.Folder, "ui-theme.json")));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            context.LogError($"the interface theme is not offered: {e.Message}");
        }
    }

    /// <summary>
    /// On a server whose environment names a bridge key (<see cref="BridgeSettings.FromEnvironment"/>): the players it reports to the strategic
    /// server. Null everywhere else. A key that cannot be used is logged and the server runs without: to drop the mod here would make the server
    /// refuse every player who has it.
    /// </summary>
    static SeatedPlayers? PlayersAtSeats(ModContext context)
    {
        try
        {
            return BridgeSettings.FromEnvironment(Environment.GetEnvironmentVariable) is { } bridge ? new SeatedPlayers(bridge, context.Log, context.LogError) : null;
        }
        catch (InvalidDataException e)
        {
            context.LogError($"players will not show as online on the strategic server: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// The nations of the strategic server, when the server's environment names its map (<see cref="MapFeed.Variable"/>). An address that cannot be used
    /// is logged, and this game then has no nations rather than some of its own that nobody else sees.
    /// </summary>
    static (bool Served, MapFeed? Nations) NationsElsewhere(ModContext context, HostSettings settings)
    {
        try
        {
            var feed = MapFeed.FromEnvironment(Environment.GetEnvironmentVariable, settings.News, context.Log, context.LogError);
            return (feed is not null, feed);
        }
        catch (InvalidDataException e)
        {
            context.LogError($"the nations of the strategic server are not shown: {e.Message}");
            return (true, null);
        }
    }

    /// <summary>
    /// The world a server begins with the first time, as the Node server saved it; <see cref="StrategicHost.BeginWith"/>.
    /// </summary>
    static string? BeginWith => Environment.GetEnvironmentVariable("AOW_WORLD_FROM") is { Length: > 0 } file ? file : null;

    /// <summary>
    /// The nations of this game for the desktop client, on a server whose environment says so (<see cref="MapServer.Variable"/>). Here a fault stops the mod:
    /// a server whose players cannot reach their nations should not look as if it ran.
    /// </summary>
    static ServedNations? NationsHere(ModContext context)
    {
        if (MapServer.PortFrom(Environment.GetEnvironmentVariable) is not int port) return null;

        var here = new ServedNations(context.LogError);
        new MapServer(port, here.Api, context.LogError).Start();
        return here;
    }

    static void Report(ModKeyContext key)
    {
        if (key.Snapshot.Extra<StrategicView>() is { } view) key.Frame?.Notify(StrategicHost.Report(view));
    }
}
