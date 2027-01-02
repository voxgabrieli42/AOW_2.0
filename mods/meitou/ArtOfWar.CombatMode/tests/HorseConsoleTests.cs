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
    public void Anybody_is_let_go_for_a_wild_horse_and_told_when_there_is_none_to_go_for()
    {
        Assert.Null(HorseConsole.Refusal(wild: true));
        Assert.Equal("no such horse in the loaded world", HorseConsole.Refusal(wild: null));
        Assert.Equal("that horse is somebody's already", HorseConsole.Refusal(wild: false));
    }
}
