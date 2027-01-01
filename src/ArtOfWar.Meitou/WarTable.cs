using Meitou.Game.Ui;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The war table in an army's mobile headquarters: selecting the tent (a building whose record id starts with <see cref="TentPrefix"/>)
/// shows "War table" on its panel, and the button opens the Art of War menu on its Command page, where each army has its war table.
/// Meitou's "Building panel buttons": the source runs on the host thread, possibly every frame, so it only reads its context; the press changes
/// nothing in the world, so it queues no command.
/// </summary>
sealed class WarTable(string id, Action open) : IUiExtension
{
    /// <summary>
    /// The headquarters tents' record ids in the Art Of War data mod (made in FCS).
    /// </summary>
    public const string TentPrefix = "aow_hq_tent";

    public string Id => id;

    public void Register(UiRegistration registration) => registration.AddBuildingActions(Actions);

    internal IEnumerable<UiBuildingAction> Actions(UiBuildingContext context) => Buttons(context.Building.Record);

    internal IEnumerable<UiBuildingAction> Buttons(string? record) =>
        IsTent(record) ? [new UiBuildingAction("War table", "Plan with the iron pieces: opens the Art of War menu (F1) on your armies", open)] : [];

    internal static bool IsTent(string? record) => record is not null && record.StartsWith(TentPrefix, StringComparison.OrdinalIgnoreCase);
}
