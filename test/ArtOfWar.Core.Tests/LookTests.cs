using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// What the player sees of Art of War's look: one colour for a nation everywhere, and the theme and loading tips that go with the mod.
/// </summary>
public partial class LookTests
{
    static string ModFile(string name, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "ArtOfWar.Meitou", "mod", name));

    [Theory] // the same as strategic-server/test/mapapi.test.js
    [InlineData(1, "#c9402c")]
    [InlineData(5, "#d6cebc")]
    [InlineData(13, "#da7d70")]
    [InlineData(25, "#8d2d1f")]
    [InlineData(61, "#c9402c")]
    [InlineData(0, "#c9402c")]
    public void Nations_have_the_node_servers_colours(int id, string colour) => Assert.Equal(colour, PublicMap.ColourOf(id));

    [Fact]
    public void The_games_map_and_the_client_agree()
    {
        for (int id = 1; id <= 60; id++)
        {
            var (r, g, b) = StrategicHost.ColourOf(id);
            Assert.Equal(PublicMap.ColourOf(id), $"#{(int)Math.Round(r * 255):x2}{(int)Math.Round(g * 255):x2}{(int)Math.Round(b * 255):x2}");
        }
        Assert.Equal(60, Enumerable.Range(1, 60).Select(PublicMap.ColourOf).Distinct().Count());
    }

    [Fact]
    public void The_theme_holds_only_what_Meitou_reads() // it skips a key it does not know and a colour it cannot read without a word
    {
        string[] keys = ["plate", "plateTintTop", "plateTintBottom", "plateRim", "plateRimSoft", "wellFill", "wellBorder", "paper", "paperLight", "main", "secondary",
            "title", "bad", "badBright", "good", "brass", "brassLight", "barColourLife", "barColourRobot", "barColourHunger"];
        var theme = JsonDocument.Parse(ModFile("ui-theme.json")).RootElement;
        Assert.Equal("aow-lacquer", theme.GetProperty("id").GetString()); // players' settings hold it: it never changes
        Assert.Equal(keys.Order(), theme.GetProperty("colors").EnumerateObject().Select(c => c.Name).Order());
        Assert.All(theme.GetProperty("colors").EnumerateObject(), c => Assert.Matches(Colour(), c.Value.GetString()!));
        Assert.InRange(theme.GetProperty("rustOpacity").GetDouble(), 0.25, 0.9);
        Assert.InRange(theme.GetProperty("plateOpacity").GetDouble(), 0.5, 1);
    }

    [Fact]
    public void Tips_fit_the_loading_screen()
    {
        var tips = ModFile("tips.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(tips.Length >= 15);
        Assert.Equal(tips.Length, tips.Distinct().Count());
        Assert.All(tips, t => Assert.InRange(t.Length, 20, 172)); // four lines of the box at 1080 rows
        Assert.All(tips, t => Assert.All(t, c => Assert.InRange(c, ' ', '~'))); // the box's font
    }

    [GeneratedRegex("^#[0-9a-f]{6}([0-9a-f]{2})?$")]
    private static partial Regex Colour();
}
