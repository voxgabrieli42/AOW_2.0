using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// Saddles: what a horse wears, and who is ridden with one.
/// </summary>
public class SaddleTests
{
    static readonly HorseConfig Config = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"));

    [Fact]
    public void A_horse_wears_a_riding_saddle_or_barding_or_nothing()
    {
        Assert.Equal(SaddleKind.Plain, Config.SaddleOf("aow_riding_saddle"));
        Assert.Equal(SaddleKind.War, Config.SaddleOf("aow_warhorse_barding"));
        Assert.Equal(SaddleKind.None, Config.SaddleOf("43948-rebirth.mod")); // a bull's bags are no saddle
        Assert.Equal(SaddleKind.None, Config.SaddleOf(null));
    }

    [Fact]
    public void A_horse_is_ridden_with_a_saddle_and_other_mounts_as_ever()
    {
        Assert.True(HorseRules.MayRide(horse: true, SaddleKind.Plain));
        Assert.True(HorseRules.MayRide(horse: true, SaddleKind.War));
        Assert.False(HorseRules.MayRide(horse: true, SaddleKind.None));
        Assert.True(HorseRules.MayRide(horse: false, SaddleKind.None)); // a bull or a garru
    }

    [Fact]
    public void A_wild_horse_loses_what_a_world_made_before_had_put_on_it()
    {
        // Every horse of such a world wore barding, the wild ones too; taming one is no way to a war saddle.
        Assert.True(HorseRules.ShedsSaddle(wild: true, SaddleKind.War));
        Assert.True(HorseRules.ShedsSaddle(wild: true, SaddleKind.Plain));
        Assert.False(HorseRules.ShedsSaddle(wild: true, SaddleKind.None));
        Assert.False(HorseRules.ShedsSaddle(wild: false, SaddleKind.War)); // an army's, and a player's own, keep theirs
    }

    [Fact]
    public void A_wild_horse_wears_nothing_and_a_dealers_horse_may()
    {
        Assert.False(Config.ComesSaddled("aow_wild_horse_herd_few", "Wild Horses"));
        Assert.False(Config.ComesSaddled("aow_horse_stable", "Horse Stable")); // a saddle is bought or made, not thrown in
        Assert.False(Config.ComesSaddled("aow_horse_traders", "Horse Traders"));
        Assert.True(Config.ComesSaddled("42019-rebirth.mod", "Escaped holy servants")); // an army's war horses wear their barding
    }

    [Fact]
    public void A_saddle_is_made_of_leather_and_cloth_and_barding_takes_more()
    {
        // Fabrics and Leather, in the order of the leather bench's own two input slots.
        string[] bench = ["584-gamedata.base", "2292-gamedata.base"];
        Assert.Equal(bench, Config.Saddle.Ingredients.Select(i => i.Item));
        Assert.Equal(bench, Config.Barding.Ingredients.Select(i => i.Item));
        Assert.All(Config.Saddle.Ingredients, i => Assert.True(i.Each > 0));
        Assert.True(Config.Barding.Ingredients.Sum(i => i.Each) > Config.Saddle.Ingredients.Sum(i => i.Each));

        // Making one pays: what goes into it costs a good part less than the piece, at the game's own prices.
        var prices = new Dictionary<string, int> { ["584-gamedata.base"] = 300, ["2292-gamedata.base"] = 400 };
        Assert.All([Config.Saddle, Config.Barding], made => Assert.InRange(
            made.Ingredients.Sum(i => i.Each * prices[i.Item]) / (float)made.Ints["value"], 0.6f, 0.8f));
    }

    [Fact]
    public void Barding_is_dearer_than_a_riding_saddle_and_carries_more()
    {
        Assert.True(Config.Barding.Ints["value"] > 2 * Config.Saddle.Ints["value"]);
        Assert.True(Config.Saddle.Ints["storage size width"] * Config.Saddle.Ints["storage size height"] < 20 * 20); // the barding keeps a pack bull's bags
    }

    [Fact]
    public void Whoever_gets_on_a_horse_with_no_saddle_is_told_what_it_needs()
    {
        string line = HorseBoard.Line(HorseMoment.NoSaddle, 0);
        Assert.Contains("saddle", line);
        Assert.True(HorseBoard.Bad(HorseMoment.NoSaddle));
        Assert.Equal("none: it cannot be ridden", HorseBoard.Word(SaddleKind.None));
        Assert.NotEqual(HorseBoard.Word(SaddleKind.Plain), HorseBoard.Word(SaddleKind.War));
    }

    [Fact]
    public void A_rider_takes_the_nearest_mount_that_can_be_ridden()
    {
        // (distance, is it a horse, what it wears)
        Assert.Equal(1, HorseRules.Mount([(3, true, SaddleKind.None), (5, true, SaddleKind.Plain), (4, true, SaddleKind.None), (9, false, SaddleKind.None)], 20));
        Assert.Equal(0, HorseRules.Mount([(8, false, SaddleKind.None), (9, true, SaddleKind.War)], 20));
        Assert.Equal(-1, HorseRules.Mount([(3, true, SaddleKind.None)], 20)); // only one without a saddle: nobody gets on
        Assert.Equal(-1, HorseRules.Mount([(25, true, SaddleKind.War)], 20)); // too far
        Assert.Equal(-1, HorseRules.Mount([], 20));
    }

    [Fact]
    public void The_ride_row_says_what_is_missing()
    {
        // The row on a horse of the player's own: what it says to the person who is selected, and whether it can be picked.
        static (string, bool) Row(SaddleKind saddle, float distance, bool bolting = false, int rider = -1) => HorseBoard.RideRow(
            new BoardHorse(40, 1, Age: 1, Experience: 0, Speed: 1, Strength: 1, Fear: 1, Seasoned: 0, BreedSpeed: 1, BreedStrength: 1, Wild: false, Bolting: bolting,
                Noticed: 0, Size: 1, Beauty: 50, Worth: 5_000, Saddle: saddle, Dealer: -1, RiderSlot: rider, RiderGeneration: rider < 0 ? -1 : 3),
            slot: 7, generation: 3, distance, reach: 40);

        Assert.Equal(("Ride", true), Row(SaddleKind.Plain, 12));
        Assert.Equal(("Ride", true), Row(SaddleKind.War, 40));
        Assert.Equal(("Ride (it needs a saddle)", false), Row(SaddleKind.None, 12));
        Assert.Equal(("Ride (it needs a saddle)", false), Row(SaddleKind.None, 500, bolting: true)); // the first thing to see to
        Assert.Equal(("Ride (it is bolting)", false), Row(SaddleKind.Plain, 12, bolting: true));
        Assert.Equal(("Ride (go up to it first)", false), Row(SaddleKind.Plain, 41));
        Assert.Equal(("Get off", true), Row(SaddleKind.Plain, 0, rider: 7));
        Assert.Equal(("Get off", true), Row(SaddleKind.Plain, 14, bolting: true, rider: 7)); // at a gallop the rider is drawn a step behind the horse
        Assert.Equal(("Ride (somebody is on it)", false), Row(SaddleKind.Plain, 12, rider: 8));
    }
}
