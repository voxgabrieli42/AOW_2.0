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
        context.AddSystem(SystemName, _ => new StrategicSystem(settings, context.LogError), SystemAnchor.End);
        context.AddSystem($"{SystemName}.siege", _ => new SiegeSystem(context.Log), SystemAnchor.End);
        context.AddFrame(notices.Show);
        context.AddKeyAction("report", "Art of War: the nations", Report, Key.N);
        context.AddUi(new WarMap(context.Id));
        context.AddUi(new WarTable($"{context.Id}.table"));
        context.Log($"{settings.Sites} places, {settings.StartFactions} nations, {settings.DaysPerGameHour} days a game hour ({file})");
    }

    static void Report(ModKeyContext key)
    {
        if (key.Snapshot.Extra<StrategicView>() is { } view) key.Frame?.Notify(StrategicHost.Report(view));
    }
}
