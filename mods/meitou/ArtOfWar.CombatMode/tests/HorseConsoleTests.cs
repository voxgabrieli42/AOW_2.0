using ArtOfWar.CombatMode.Rules;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// The console's horse commands ("horses", "horse-tame"): how a character is named, and what the taming command answers before it lets
/// somebody go for a horse.
/// </summary>
public class HorseConsoleTests
{
    [Fact]
    public void A_character_is_named_as_the_game_names_it()
    {
        Assert.Equal((12, 3), HorseConsole.ParseId("c:12.3"));
        Assert.Equal((0, 0), HorseConsole.ParseId("c:0.0"));
        Assert.Null(HorseConsole.ParseId("12.3"));
        Assert.Null(HorseConsole.ParseId("c:12"));
        Assert.Null(HorseConsole.ParseId("c:-1.0"));
        Assert.Null(HorseConsole.ParseId("c:a.b"));
        Assert.Null(HorseConsole.ParseId(""));
        Assert.Equal("c:12.3", HorseConsole.Name(12, 3));
    }

    [Fact]
    public void Only_a_horse_trainer_is_let_go_for_a_wild_horse_and_the_others_are_told_why()
    {
        Assert.Null(HorseConsole.Refusal("Mu", level: 20, trade: 20, wild: true));
        Assert.Null(HorseConsole.Refusal("Mu", level: 64, trade: 20, wild: true));
        Assert.Equal("Mu is no horse trainer (Beast Taming 3, the trade asks 20): only a horse trainer breaks in a wild horse. The trade is learnt by standing near while one works",
            HorseConsole.Refusal("Mu", level: 3, trade: 20, wild: true));
        Assert.Equal("how well Mu handles horses is not known yet: ask again in a moment", HorseConsole.Refusal("Mu", level: null, trade: 20, wild: true));
        Assert.Equal("no such horse in the loaded world", HorseConsole.Refusal("Mu", level: 50, trade: 20, wild: null));
        Assert.Equal("that horse is somebody's already", HorseConsole.Refusal("Mu", level: 50, trade: 20, wild: false));
    }
}
