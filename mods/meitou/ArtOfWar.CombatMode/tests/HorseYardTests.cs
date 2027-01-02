using System.Numerics;
using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// Where a stable's horses stand: in the paddock beside the house, not in the house with its people, as the game would have them.
/// </summary>
public class HorseYardTests
{
    static readonly string Folder = AppContext.BaseDirectory;
    static readonly HorseConfig Config = HorseConfig.Load(Path.Combine(Folder, "config", "horses.json"));
    static readonly IReadOnlyList<HorseYard> Yards = HorseYard.Load(Path.Combine(Folder, "leveldata", "stables.json"));

    /// <summary>A paddock whose long side runs north and south, its house to the south.</summary>
    static readonly HorseYard Turned = new("Somewhere", new(1000, 1700), new(1000, 2000), 90, 300, 160);

    [Fact]
    public void Every_town_with_a_stables_house_has_a_paddock_beside_it()
    {
        Assert.Equal(Config.Stable.House.Towns.Order(), Yards.Select(y => y.Town).Order());
        Assert.All(Yards, y =>
        {
            Assert.InRange(Vector2.Distance(y.Middle, y.House), 250, 350);
            Assert.False(y.Holds(y.House));
            Assert.True(y is { Width: > 250, Depth: > 120 });
        });
    }

    [Fact]
    public void Every_stables_house_has_a_number_that_a_save_names_it_by()
    {
        // The game keeps a squad's home as the number of its building. The map's own buildings each have one; a house without lost its people at a load.
        var houses = new List<(string Zone, int Number)>();
        foreach (string path in Directory.EnumerateFiles(Path.Combine(Folder, "leveldata"), "zone.*.zone"))
        {
            byte[] file = File.ReadAllBytes(path);
            string[] zone = Path.GetFileName(path).Split('.');
            int within = int.Parse(zone[2]) * 64 + int.Parse(zone[1]) + 1;
            var numbers = Whole(file, "handleI");

            Assert.Equal(Named(file, Config.Stable.House.House.Id), numbers.Count); // one for each house, none for a fence
            Assert.All(numbers, n => Assert.InRange(n, 100_000, int.MaxValue)); // the map's own go up to some forty thousand
            Assert.All(Whole(file, "handleC"), c => Assert.Equal(within, c));
            Assert.All(Whole(file, "handleCS"), c => Assert.Equal(11111, c));
            Assert.All(Whole(file, "handleTYPE"), t => Assert.Equal(0, t)); // a building
            Assert.Equal(numbers.Count, Whole(file, "handleTYPE").Count);
            Assert.Equal(numbers.Count, Whole(file, "handleS").Count);
            houses.AddRange(numbers.Select(n => (Path.GetFileName(path), n)));
        }
        Assert.Equal(Config.Stable.House.Towns.Count, houses.Distinct().Count());
    }

    /// <summary>The whole numbers a level file holds under a key: the key's length, the key, the number.</summary>
    static List<int> Whole(byte[] file, string key) => [.. Places(file, key).Select(at => BitConverter.ToInt32(file, at))];

    /// <summary>How many times a level file names a record.</summary>
    static int Named(byte[] file, string id) => Places(file, id).Count();

    /// <summary>The places after each text of exactly that length and content.</summary>
    static IEnumerable<int> Places(byte[] file, string text)
    {
        byte[] sought = [.. BitConverter.GetBytes(text.Length), .. System.Text.Encoding.ASCII.GetBytes(text)];
        for (int at = file.AsSpan().IndexOf(sought); at >= 0;)
        {
            yield return at + sought.Length;
            int next = file.AsSpan(at + 1).IndexOf(sought);
            at = next < 0 ? -1 : at + 1 + next;
        }
    }

    [Fact]
    public void A_stable_without_its_file_has_no_paddock()
    {
        Assert.Empty(HorseYard.Load(Path.Combine(Folder, "leveldata", "none.json")));
        string broken = Path.Combine(Path.GetTempPath(), $"aow-stables-{Guid.NewGuid():N}.json");
        File.WriteAllText(broken, "{ \"stables\": [ { \"town\": ");
        try
        {
            string? said = null;
            Assert.Empty(HorseYard.Load(broken, m => said = m));
            Assert.Contains("not read", said);
        }
        finally
        {
            File.Delete(broken);
        }
    }

    [Fact]
    public void A_paddock_holds_what_stands_between_its_fences()
    {
        Assert.True(Turned.Holds(new(1000, 2000)));
        Assert.True(Turned.Holds(new(1000, 2140)));
        Assert.True(Turned.Holds(new(1070, 2000)));
        Assert.False(Turned.Holds(new(1140, 2000))); // over the long side's fence
        Assert.False(Turned.Holds(new(1000, 2160)));
        Assert.False(Turned.Holds(new(1000, 2140), fromTheFence: 20));
    }

    [Fact]
    public void Its_stalls_have_room_for_every_horse_a_stable_takes()
    {
        var stalls = Turned.Stalls;
        Assert.True(stalls.Count >= new HorseTuning().StableRoom, $"{stalls.Count} stalls");
        Assert.All(stalls, s => Assert.True(Turned.Holds(s, fromTheFence: 20), $"{s}"));
        Assert.All(from a in stalls from b in stalls where a != b select Vector2.Distance(a, b), d => Assert.True(d >= 40, $"{d} apart"));
    }

    [Fact]
    public void The_paddock_of_a_dealer_is_that_of_the_house_they_live_in()
    {
        HorseYard[] yards = [Turned, Turned with { Town = "Elsewhere", House = new(9000, 9000), Middle = new(9000, 9300) }];
        Assert.Equal("Somewhere", HorseYard.Of(yards, new(1040, 1650))?.Town);
        Assert.Equal("Elsewhere", HorseYard.Of(yards, new(9040, 9010))?.Town);
        Assert.Null(HorseYard.Of(yards, new(3000, 1700))); // a dealer who lives elsewhere in the town has none
        Assert.Null(HorseYard.Of([], new(1000, 1700)));
    }

    [Fact]
    public void Where_there_is_no_paddock_horses_stand_round_the_house()
    {
        var spots = HorseYard.Round(new(500, 500)).ToList();
        Assert.All(spots, s => Assert.InRange(Vector2.Distance(s, new(500, 500)), 89, 281));
        var far = spots.Select(s => Vector2.Distance(s, new(500, 500))).ToList();
        Assert.All(far.Zip(far.Skip(1)), p => Assert.True(p.Second >= p.First - .01f)); // the nearest first
        Assert.True(spots.Count >= 60);
        Assert.Equal(spots.Count, spots.Distinct().Count());
    }

    [Theory]
    [InlineData(true, true, false, true, YardStep.Put)] // the game makes a squad's horses in its house, upstairs too, and no horse climbs down a stair
    [InlineData(true, true, false, false, YardStep.Put)]
    [InlineData(true, true, true, true, YardStep.Put)] // on a roof over the paddock, whatever that is
    [InlineData(true, false, false, true, YardStep.Lead)] // one sold to the dealer, or come back after it bolted
    [InlineData(true, false, true, true, YardStep.Stay)]
    [InlineData(true, false, false, false, YardStep.Stay)] // round a house without a paddock it stands where it likes
    [InlineData(false, true, false, true, YardStep.Stay)] // ridden, down, in a fight or bolting
    [InlineData(false, false, false, true, YardStep.Stay)]
    public void A_stables_horse_is_put_or_led_into_its_paddock(bool free, bool indoors, bool inYard, bool hasYard, YardStep step) =>
        Assert.Equal(step, HorseYard.Step(free, indoors, inYard, hasYard));

    [Fact]
    public void A_stable_that_stands_empty_gets_its_people()
    {
        // A town a world made before the stable stood there has the house now and nobody in it.
        Assert.True(HorseYard.MovesIn(hasHouse: true, "aow_horse_stable", ["aow_horse_traders", null, "4006-gamedata.base"]));
        Assert.True(HorseYard.MovesIn(hasHouse: true, "aow_horse_stable", []));
        Assert.False(HorseYard.MovesIn(hasHouse: true, "aow_horse_stable", ["4006-gamedata.base", "aow_horse_stable"])); // they live there, here or not yet loaded
        Assert.False(HorseYard.MovesIn(hasHouse: false, "aow_horse_stable", ["aow_horse_traders"])); // a town without the house
        Assert.False(HorseYard.MovesIn(hasHouse: true, "", []));
    }

    [Fact]
    public void A_deal_is_closed_beside_the_dealer_or_beside_the_horse()
    {
        // (the person from the dealer, the person from the horse, the horse from the dealer)
        Assert.True(HorseRules.NearEnough(100, 500, 500));
        Assert.True(HorseRules.NearEnough(500, 60, 500)); // in the paddock, with the dealer in the house
        Assert.False(HorseRules.NearEnough(500, 300, 500)); // beside neither
        Assert.False(HorseRules.NearEnough(100, 40, 700)); // the horse is somewhere else
        Assert.False(HorseRules.NearEnough(900, 20, 900));
    }
}
