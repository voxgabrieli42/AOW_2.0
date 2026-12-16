// Art of War: squads that fight on their own. With "Fight on their own" ticked in the squad overview's AI tab, the player's squad members pick
// enemies themselves: idle members attack hostile enemies their squad senses nearby, spread so that each enemy gets about its fair share of
// attackers, and members already fighting re-pick the same way when their target falls. Orders the player gives always win.
//
// Meitou's own surfaces (MeitouClient docs/modding.md): a tick system ("Tick systems") that orders members in its serial step ("Ordering
// characters"), a target score filter ("Target choice") for the game's own re-picks, a squad AI tab option ("Squad AI tab options") whose state
// the system saves ("Persistence").
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.SquadTactics;

/// <summary>
/// The mod's entry: registers the auto-engage system and the AI tab option.
/// </summary>
public sealed class SquadTacticsMod : IMod
{
    /// <summary>
    /// Registers the system (after combat, so it reads this tick's fights) and the interface.
    /// </summary>
    public void Initialize(ModContext context)
    {
        var toggle = new TacticsToggle();
        context.AddSystem(AutoEngageSystem.Name, _ => new AutoEngageSystem(toggle), SystemAnchor.AfterPart(StandardParts.Combat));
        context.AddUi(new SquadTacticsUi(toggle));
    }
}

/// <summary>
/// The option as the interface sees it: the running world's system publishes it, the AI tab reads it on the host's thread.
/// </summary>
sealed class TacticsToggle
{
    /// <summary>
    /// Whether the player's squads fight on their own, as the running world last published it.
    /// </summary>
    volatile bool _on;

    /// <summary>
    /// The published value.
    /// </summary>
    public bool On
    {
        get => _on;
        set => _on = value;
    }
}

/// <summary>
/// The AI tab's tick button. The source runs on every layout pass while the tab is open, so it only reads the published value; a press queues
/// the command the system applies in its serial step.
/// </summary>
sealed class SquadTacticsUi(TacticsToggle toggle) : IUiExtension
{
    /// <summary>
    /// The tooltip of the tick button.
    /// </summary>
    const string Tip = "Squad members pick their own targets: idle members attack enemies the squad can see nearby and spread out across them "
        + "instead of all piling onto one. Orders you give still come first; Passive characters stay out and Hold keeps them in place.";

    public string Id => "artofwar.squadtactics";

    public void Register(UiRegistration registration) =>
        registration.AddSquadAiOptions(context =>
        [
            new UiSquadAiOption("Fight on their own", Tip, toggle.On, () => context.Enqueue(new SetTactics(!toggle.On) { Tick = context.Tick })),
        ]);
}

/// <summary>
/// Turns the option on or off (the AI tab's press).
/// </summary>
public sealed record SetTactics(bool On) : SimCommand;
