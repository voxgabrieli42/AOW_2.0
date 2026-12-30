using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// How the herds are spread over the game's biomes: what a biome's data says of its climate (<see cref="HorseHabitat.Climate"/>) and what that
/// makes of the herds there (<see cref="HorseConfig.Judge"/>), with the shipped config. The game's records are read by a thin layer over these
/// (Sim/HorseData.cs), which is tried in the game itself.
/// </summary>
public class HorseBiomeTests
{
    static readonly HorseConfig Shipped = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"));

    const int Nothing = 0, Dust = 1, Acid = 2; // a WEATHER's "affect type"

    static HorseBiome Judge(HorseConfig config, string name, BiomeClimate? climate, int[] others, bool cattle = false, float amount = 1) =>
        config.Judge("biome." + name, name, climate, cattle, others, amount);

    [Fact]
    public void The_climate_takes_the_strongest_acid_rain_and_the_strongest_storm_of_any_season()
    {
        var climate = HorseHabitat.Climate(green: 0.1f, arid: 1, swamp: 0, water: 0.5f, acidGround: 0.4f, acidWater: 0.33f,
            weathers: [(Nothing, 0.9f), (Dust, 0.8f), (Acid, 0.2f), (Dust, 0.5f), (Acid, 0.5f)]);
        // A weather that does nothing to those out in it counts for nothing, however strong.
        Assert.Equal(new BiomeClimate(0.1f, 1, 0, 0.5f, AcidGround: 0.4f, AcidWater: 0.33f, AcidRain: 0.5f, Sandstorm: 0.8f), climate);
        Assert.Equal(new BiomeClimate(1, 0, 0, 1.5f), HorseHabitat.Climate(1, 0, 0, 1.5f, 0, 0, []));
    }

    [Fact]
    public void A_rich_land_gets_large_herds_and_many_of_them()
    {
        var horses = Judge(Shipped, "Grassland", new BiomeClimate(1, 0, 0, 1.5f), [10, 30], amount: 1.5f);
        Assert.Equal(HorseLand.Many, horses.Land);
        Assert.Equal(1, horses.Suitability, 3);
        Assert.Equal(17, horses.HerdWeight); // three in ten beside the others' 40
        Assert.Equal(57, horses.Weights);
        Assert.Equal(17 / 57f, horses.HerdShare, 4);
        Assert.Equal(0.3f, Shipped.Herd.ShareAtBest);
        Assert.Equal(("biome.Grassland", "Grassland", 1.5f), (horses.Id, horses.Name, horses.SpawnAmount));
    }

    [Fact]
    public void A_poor_land_gets_few_and_a_dead_one_none_even_where_cattle_roam()
    {
        var desert = Judge(Shipped, "The Great Desert", new BiomeClimate(0, 1, 0, 0.2f, Sandstorm: 0.5f), [10, 10, 10]);
        Assert.Equal(HorseLand.Few, desert.Land);
        Assert.Equal(2, desert.HerdWeight); // six in a hundred beside the others' 30
        Assert.InRange(desert.HerdShare, 0.04f, 0.08f);

        var dreg = Judge(Shipped, "Dreg", new BiomeClimate(0, 0, 0, 0.4f), [10], cattle: true);
        Assert.Equal((HorseLand.None, 0, 10, 0f), (dreg.Land, dreg.HerdWeight, dreg.Weights, dreg.HerdShare));
    }

    [Fact]
    public void Where_the_data_says_nothing_of_the_climate_horses_go_where_cattle_do()
    {
        var withCattle = Judge(Shipped, "Bull country", null, [10, 10], cattle: true);
        Assert.Null(withCattle.Climate);
        Assert.Equal(HorseLand.Some, withCattle.Land);
        Assert.Equal(Shipped.Habitat.Unknown, withCattle.Suitability);
        Assert.Equal(HorseLand.None, Judge(Shipped, "Bandit country", null, [10]).Land);
    }

    [Fact]
    public void The_config_can_name_lands_that_always_or_never_have_horses()
    {
        var config = Shipped with { Herd = Shipped.Herd with { Biomes = ["ashlands"], Never = ["VENGE"] } };
        var ash = new BiomeClimate(0, 0, 0, 0);
        var lush = new BiomeClimate(1, 0, 0, 1.5f);

        Assert.Equal(HorseLand.Some, Judge(config, "Ashlands", ash, [10]).Land);
        Assert.Equal(HorseLand.None, Judge(Shipped with { Herd = Shipped.Herd with { Biomes = [], Never = [] } }, "Ashlands", ash, [10]).Land);
        Assert.Equal((HorseLand.None, 0), (Judge(config, "Venge", lush, [10]).Land, Judge(config, "Venge", lush, [10]).HerdWeight));
        Assert.Equal(HorseLand.Many, Judge(config, "Okran's Pride", lush, [10]).Land); // a named land is no worse for being named
        Assert.Equal(HorseLand.Many, Judge(config with { Herd = config.Herd with { Biomes = ["okran's pride"] } }, "Okran's Pride", lush, [10]).Land);
    }

    [Fact]
    public void A_land_with_no_other_roaming_squads_still_gets_its_herds()
    {
        var empty = Judge(Shipped, "Arm of Okran", new BiomeClimate(1, 0, 0, 1.5f), []);
        Assert.Equal(HorseLand.Many, empty.Land);
        Assert.True(empty.HerdWeight > 0);
        Assert.Equal(1, empty.HerdShare);
    }

    [Fact]
    public void The_shipped_config_has_three_sizes_of_herd_and_names_the_lands_the_data_cannot_judge()
    {
        var herd = Shipped.Herd;
        Assert.True(herd.Few.Max < herd.Horses.Max && herd.Horses.Max < herd.Many.Max, "a poorer land has smaller herds");
        Assert.True(herd.Few.Min <= herd.Horses.Min && herd.Horses.Min <= herd.Many.Min);
        HorseLand[] lands = [HorseLand.Few, HorseLand.Some, HorseLand.Many];
        Assert.Equal(3, lands.Select(herd.IdFor).Distinct().Count());
        Assert.Equal(herd.Id, herd.IdFor(HorseLand.Some)); // the id older saves know
        Assert.All(lands, land => Assert.True(herd.IsHerd(herd.IdFor(land))));
        Assert.False(herd.IsHerd(Shipped.Stable.Id));
        Assert.False(herd.IsHerd(null));
        Assert.Same(herd.Few, herd.GroupFor(HorseLand.Few));
        Assert.Same(herd.Horses, herd.GroupFor(HorseLand.Some));
        Assert.Same(herd.Many, herd.GroupFor(HorseLand.Many));
        Assert.Contains("NONE", herd.Never);  // the map's unpainted rest
        Assert.Contains("Venge", herd.Never); // its light burns by day, which no figure of its climate says
    }
}
