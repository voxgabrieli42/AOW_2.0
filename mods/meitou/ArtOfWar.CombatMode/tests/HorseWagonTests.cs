using System.Text.Json;
using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// The dealers' places and goods: the wagon and the horse that draws it, the stables' houses, the camp and what is sold.
/// </summary>
public class HorseWagonTests
{
    static readonly string Folder = AppContext.BaseDirectory;
    static readonly HorseConfig Config = HorseConfig.Load(Path.Combine(Folder, "config", "horses.json"));

    [Fact]
    public void One_grown_horse_of_the_string_draws_the_wagon_and_always_the_same_one()
    {
        (ulong Seed, float Age)[] string1 = [(900, 1.2f), (40, 0.3f), (300, 0.9f), (700, 1.5f)];
        Assert.Equal(300UL, HorseRules.DraftHorse(string1)); // the foal of seed 40 is too young
        Assert.Equal(300UL, HorseRules.DraftHorse(string1.Reverse()));
        Assert.Equal(700UL, HorseRules.DraftHorse(string1.Where(h => h.Seed != 300))); // that one died: the next takes its place
        Assert.Null(HorseRules.DraftHorse([(40, 0.3f), (41, 0.2f)])); // foals only
        Assert.Null(HorseRules.DraftHorse([]));
    }

    [Fact]
    public void The_horse_traders_on_the_road_have_the_wagon_and_nobody_else()
    {
        Assert.True(Config.DrawsWagon("aow_horse_traders", inTown: false));
        Assert.False(Config.DrawsWagon("aow_horse_traders", inTown: true)); // those who stay in a town without a house
        Assert.False(Config.DrawsWagon("aow_horse_camp_traders", inTown: false)); // theirs stands in the camp
        Assert.False(Config.DrawsWagon("aow_horse_stable", inTown: true));
        Assert.False(Config.DrawsWagon("42336-rebirth.mod", inTown: false));
        Assert.False(Config.DrawsWagon(null, inTown: false));
    }

    [Fact]
    public void A_camp_is_nomads_and_a_stable_in_any_house_is_a_stable()
    {
        Assert.Equal(DealerKind.Nomads, Config.DealerOf("aow_horse_camp_traders", "Horse Traders", inTown: true)); // a camp is a place of its own
        Assert.Equal(DealerKind.Stable, Config.DealerOf("aow_horse_stable_swamp", "Horse Stable", inTown: true));
        Assert.Equal("stable", Config.SquadKind("aow_horse_camp_traders", "Horse Traders"));
    }

    [Fact]
    public void Every_piece_the_config_names_is_in_the_mods_folder()
    {
        string[] files = [Config.Stable.Wagon.Mesh, Config.Stable.Wagon.CampMesh, .. Config.Saddle.Files.Values, .. Config.Barding.Files.Values];
        Assert.All(files.Where(f => f.Length > 0), f => Assert.True(File.Exists(Path.Combine(Folder, "assets", f)), f));
        Assert.Contains(Config.Saddle.Files, f => f.Key == "mesh" && f.Value == "aow_riding_saddle.mesh");
    }

    [Fact]
    public void A_town_has_its_stable_in_one_way_only()
    {
        var house = Config.Stable.House;
        Assert.NotEmpty(house.Towns);
        Assert.Empty(house.Towns.Intersect(house.SwampTowns, StringComparer.OrdinalIgnoreCase));
        Assert.Contains("Squin", house.Towns);
        Assert.Contains("Shark", house.SwampTowns);
        // It keeps the hours of the game's own shops. The shop it is a copy of gives its keeper nothing to do by day, so that one never got up again.
        Assert.Equal(["2824-gamedata.base", "Shop"], house.Hours);
    }

    [Fact]
    public void The_level_data_puts_up_a_house_for_every_town_that_is_said_to_have_one()
    {
        // tools/meitou/Stables writes where each stable stands beside the zone files.
        string file = Path.Combine(Folder, "leveldata", "stables.json");
        Assert.True(File.Exists(file), "leveldata/stables.json");
        using var made = JsonDocument.Parse(File.ReadAllText(file));
        var towns = made.RootElement.GetProperty("stables").EnumerateArray().Select(s => s.GetProperty("town").GetString()!).ToList();
        Assert.Equal(Config.Stable.House.Towns.Order(StringComparer.Ordinal), towns.Order(StringComparer.Ordinal));
        foreach (var stable in made.RootElement.GetProperty("stables").EnumerateArray())
        {
            foreach (var zone in stable.GetProperty("zones").EnumerateArray())
                Assert.True(File.Exists(Path.Combine(Folder, "leveldata", zone.GetString()!)), zone.GetString());
        }
    }

    [Fact]
    public void Dealers_sell_blueprints_more_often_than_finished_barding()
    {
        var goods = Config.Stable.Goods;
        Assert.True(goods.SaddleBlueprint > 0 && goods.BardingBlueprint > 0 && goods.Saddle > 0 && goods.Materials > 0);
        Assert.True(goods.Barding < goods.Saddle);
        Assert.NotEmpty(Config.Benches);
    }

    [Fact]
    public void A_wagon_carries_no_more_than_a_wagon_load()
    {
        // With the caravan's own 200 the game loaded it with a dozen saddles and half a dozen bardings: gear for an army, there to be robbed.
        var goods = Config.Stable.Goods;
        Assert.InRange(goods.OnTheRoad, goods.InACamp, 80);
        Assert.InRange(goods.InACamp, goods.InAStable, 40);
    }
}
