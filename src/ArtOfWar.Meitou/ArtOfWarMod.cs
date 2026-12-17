using ArtOfWar.Bridge;
using ArtOfWar.Core.Hosting;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The mod's entry (meitou.json): the strategic world as a system of the game's tick, its places, armies and battles on the world map, the
/// news of the nations on the notice line, siege damage to town buildings (walls breached into ruins), a key (U by default) that reports on the nations, and the War table button on a headquarters tent.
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
        var players = PlayersAtSeats(context);
        var (served, nations) = NationsElsewhere(context, settings);
        nations?.Start();
        context.RegisterSnapshotExtra("nations", new ViewCodec());
        context.RegisterSnapshotExtra("citizens", new CitizensCodec());
        context.RegisterCommand("citizen", new CitizenCommandCodec(), CitizenSystem.Allows);
        context.AddConsoleCommand("nation", CitizenDesk.Usage, NationConsole.Help, NationConsole.Run);
        context.AddSystem(SystemName, _ => new StrategicSystem(settings, context.LogError, standby: players is not null || served, elsewhere: () => nations?.View), SystemAnchor.End);
        context.AddSystem($"{SystemName}.citizens", _ => new CitizenSystem(context.LogError), SystemAnchor.End);
        if (players is not null) context.AddSystem($"{SystemName}.presence", _ => new PresenceSystem(players), SystemAnchor.End);
        context.AddSystem($"{SystemName}.siege", _ => new SiegeSystem(context.Log), SystemAnchor.End);
        context.AddFrame(notices.Show);
        context.AddKeyAction("report", "Art of War: the nations", Report, Key.U); // N is taken by Storage, G by our Combat Mode (docs/MODS.md)
        context.AddUi(new WarMap(context.Id));
        context.AddUi(new WarTable($"{context.Id}.table"));
        context.Log(served ? "the nations are the strategic server's" : $"{settings.Sites} places, {settings.StartFactions} nations, {settings.DaysPerGameHour} days a game hour ({file})");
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

    static void Report(ModKeyContext key)
    {
        if (key.Snapshot.Extra<StrategicView>() is { } view) key.Frame?.Notify(StrategicHost.Report(view));
    }
}
