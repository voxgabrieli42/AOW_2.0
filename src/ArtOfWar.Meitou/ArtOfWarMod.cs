using ArtOfWar.Bridge;
using ArtOfWar.Core.Hosting;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The mod's entry (meitou.json): the strategic world as a system of the game's tick, its places, armies and battles on the world map, the
/// news of the nations on the notice line, siege damage to town buildings (walls breached into ruins), a key (N by default) that reports on the nations, and the War table button on a headquarters tent.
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
        context.AddSystem(SystemName, _ => new StrategicSystem(settings, context.LogError, standby: players is not null), SystemAnchor.End);
        context.AddSystem($"{SystemName}.citizens", _ => new CitizenSystem(context.LogError), SystemAnchor.End);
        if (players is not null) context.AddSystem($"{SystemName}.presence", _ => new PresenceSystem(players), SystemAnchor.End);
        context.AddSystem($"{SystemName}.siege", _ => new SiegeSystem(context.Log), SystemAnchor.End);
        context.RegisterSnapshotExtra("strategic-view", new ViewCodec());
        context.RegisterSnapshotExtra("citizens", new CitizensCodec());
        context.RegisterCommand("citizen", new CitizenCommandCodec(), CitizenSystem.Allows);
        context.AddConsoleCommand("nation", CitizenDesk.Usage, NationConsole.Help, NationConsole.Run);
        context.AddFrame(notices.Show);
        context.AddKeyAction("report", "Art of War: the nations", Report, Key.N);
        context.AddUi(new WarMap(context.Id));
        context.AddUi(new WarTable($"{context.Id}.table"));
        context.Log($"{settings.Sites} places, {settings.StartFactions} nations, {settings.DaysPerGameHour} days a game hour ({file})");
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

    static void Report(ModKeyContext key)
    {
        if (key.Snapshot.Extra<StrategicView>() is { } view) key.Frame?.Notify(StrategicHost.Report(view));
    }
}
