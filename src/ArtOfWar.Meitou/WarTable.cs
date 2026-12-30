using System.Diagnostics;
using Meitou.Game.Ui;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The war table in an army's mobile headquarters: selecting the tent (a building whose record id starts with <see cref="TentPrefix"/>)
/// shows "War table" on its panel, and the button opens the table in the Art Of War Online client (<c>artofwar://table</c>), where the
/// officers plan with the iron pieces (docs/platform/CLIENT.md). Meitou's "Building panel buttons": the source runs on the host thread, possibly
/// every frame, so it only reads its context; the press changes nothing in the world, so it queues no command.
/// </summary>
sealed class WarTable(string id) : IUiExtension
{
    /// <summary>
    /// The headquarters tents' record ids in the Art Of War data mod (made in FCS).
    /// </summary>
    public const string TentPrefix = "aow_hq_tent";

    public string Id => id;

    public void Register(UiRegistration registration) => registration.AddBuildingActions(Actions);

    internal static IEnumerable<UiBuildingAction> Actions(UiBuildingContext context) =>
        IsTent(context.Building.Record)
            ? [new UiBuildingAction("War table", "Stand at the map table and plan with the iron pieces (opens Art Of War Online)", Open)]
            : [];

    internal static bool IsTent(string? record) => record is not null && record.StartsWith(TentPrefix, StringComparison.OrdinalIgnoreCase);

    static void Open()
    {
        try { Process.Start(new ProcessStartInfo("artofwar://table") { UseShellExecute = true }); }
        catch (Exception e) { Console.Error.WriteLine($"art-of-war: cannot open the war table ({e.Message}); is Art Of War Online installed?"); }
    }
}
