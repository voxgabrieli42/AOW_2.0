using ArtOfWar.CombatMode.Rules;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// Where horses can live (Rules/HorseHabitat.cs), on the game's own numbers: each climate below is what Kenshi's data says of that biome (its
/// resources' green, arid, swamp and water, its acid ground and water, and the strongest acid rain and sandstorm of its seasons).
/// </summary>
public class HabitatTests
{
    static readonly HabitatTuning T = new();

    static readonly BiomeClimate OkransPride = new(1, 0, 0, 1.5f);
    static readonly BiomeClimate Shem = new(0.1f, 1, 0, 0.6f);
    static readonly BiomeClimate BorderZone = new(0.1f, 1, 0, 0.5f, Sandstorm: 0.8f);
    static readonly BiomeClimate GreatDesert = new(0, 1, 0, 0.2f, Sandstorm: 0.5f);
    static readonly BiomeClimate Swamp = new(0, 0, 1, 2);
    static readonly BiomeClimate Vain = new(0.5f, 0.5f, 0.2f, 1, AcidWater: 0.5f);
    static readonly BiomeClimate Ashlands = new(0, 0, 0, 0);
    static readonly BiomeClimate Deadlands = new(0, 0, 0, 0, AcidGround: 1, AcidWater: 1, AcidRain: 1);
    static readonly BiomeClimate BurningForest = new(0, 0, 1, 2, AcidRain: 0.5f, Sandstorm: 1);
    static readonly BiomeClimate PurpleSands = new(0, 1, 0, 0, Sandstorm: 1);

    static float S(BiomeClimate c) => HorseHabitat.Suitability(c, T);

    static HorseLand L(BiomeClimate c) => HorseHabitat.Land(S(c), T);

    [Fact]
    public void Rich_grassland_with_water_carries_many_herds()
    {
        Assert.Equal(HorseLand.Many, L(OkransPride));
        Assert.True(S(OkransPride) > 0.9f, $"{S(OkransPride)}");
    }

    [Fact]
    public void Arid_scrub_with_some_water_carries_some()
    {
        Assert.Equal(HorseLand.Some, L(Shem));
    }

    [Fact]
    public void Deserts_stormy_borderlands_and_swamps_carry_few()
    {
        Assert.Equal(HorseLand.Few, L(GreatDesert));
        Assert.Equal(HorseLand.Few, L(BorderZone));
        Assert.Equal(HorseLand.Few, L(Swamp));
    }

    [Fact]
    public void The_better_the_land_the_more_it_carries()
    {
        Assert.True(S(OkransPride) > S(Shem) && S(Shem) > S(BorderZone) && S(BorderZone) > S(GreatDesert) && S(GreatDesert) > 0,
            $"{S(OkransPride)} {S(Shem)} {S(BorderZone)} {S(GreatDesert)}");
    }

    [Fact]
    public void No_horse_lives_where_nothing_grows()
    {
        Assert.Equal(0, S(Ashlands));
        Assert.Equal(HorseLand.None, L(Ashlands));
        Assert.Equal(HorseLand.None, L(PurpleSands)); // scrub, but no water at all and the worst storms
    }

    [Fact]
    public void No_horse_lives_where_the_land_burns()
    {
        Assert.Equal(HorseLand.None, L(Deadlands));
        Assert.Equal(HorseLand.None, L(BurningForest));
        // The best grass there is, on acid ground or under the strongest acid rain: still none.
        Assert.Equal(0, S(OkransPride with { AcidGround = 1 }));
        Assert.Equal(0, S(OkransPride with { AcidRain = 1 }));
    }

    [Fact]
    public void Acid_water_alone_thins_the_herds_but_does_not_empty_the_land()
    {
        Assert.Equal(HorseLand.Some, L(Vain));
        Assert.True(S(Vain) < S(Vain with { AcidWater = 0 }));
        Assert.True(S(OkransPride with { AcidWater = 1 }) > 0);
    }

    [Fact]
    public void A_land_without_water_carries_a_quarter_of_what_its_grass_would()
    {
        var wet = new BiomeClimate(1, 0, 0, 1);
        Assert.Equal(S(wet) * 0.25f, S(wet with { Water = 0 }), 4);
        Assert.Equal(S(wet), S(wet with { Water = 2 }), 4); // more than enough is enough
    }

    [Fact]
    public void Grass_and_water_only_ever_add_and_acid_and_storms_only_ever_take_away()
    {
        float[] steps = [0, 0.25f, 0.5f, 0.75f, 1];
        foreach (float green in steps)
            foreach (float arid in steps)
                foreach (float water in steps)
                    foreach (float harm in steps)
                    {
                        var c = new BiomeClimate(green, arid, 0.5f, water, harm * 0.5f, harm, harm * 0.7f, harm);
                        float s = S(c);
                        Assert.InRange(s, 0, 1);
                        Assert.True(S(c with { Green = green + 0.25f }) >= s && S(c with { Arid = arid + 0.25f }) >= s && S(c with { Water = water + 0.25f }) >= s, $"more grass or water took away at {c}");
                        Assert.True(S(c with { AcidGround = c.AcidGround + 0.25f }) <= s && S(c with { AcidWater = c.AcidWater + 0.25f }) <= s
                            && S(c with { AcidRain = c.AcidRain + 0.25f }) <= s && S(c with { Sandstorm = c.Sandstorm + 0.25f }) <= s, $"more acid or storm added at {c}");
                    }
    }

    [Fact]
    public void The_classes_follow_their_thresholds()
    {
        Assert.Equal(HorseLand.None, HorseHabitat.Land(T.Few - 0.01f, T));
        Assert.Equal(HorseLand.Few, HorseHabitat.Land(T.Few, T));
        Assert.Equal(HorseLand.Some, HorseHabitat.Land(T.Some, T));
        Assert.Equal(HorseLand.Many, HorseHabitat.Land(T.Many, T));
        Assert.Equal(HorseLand.Many, HorseHabitat.Land(1, T));
    }

    [Fact]
    public void A_herd_is_as_common_as_the_land_is_good()
    {
        // Herds are three in ten of the roaming squads where the land is best, and fewer as it gets poorer; the weight is what gives that share
        // beside the land's other squads, however many or heavy those are.
        Assert.Equal(30, HorseHabitat.Weight(1, others: 70, shareAtBest: 0.3f, T));       // 30 of 100
        Assert.Equal(15, HorseHabitat.Weight(0.5f, others: 85, shareAtBest: 0.3f, T));    // 15 of 100
        Assert.Equal(584, HorseHabitat.Weight(1, others: 1362, shareAtBest: 0.3f, T));    // the same three in ten among heavy weights
        Assert.Equal(0, HorseHabitat.Weight(T.Few - 0.01f, others: 70, shareAtBest: 0.3f, T)); // no horse lives there
        Assert.Equal(1, HorseHabitat.Weight(0.2f, others: 3, shareAtBest: 0.3f, T));      // where any live, a herd can be met
        Assert.True(HorseHabitat.Weight(1, others: 0, shareAtBest: 0.3f, T) > 0);          // a land with no other squads has only herds
    }

    [Fact]
    public void Herds_never_crowd_out_a_lands_other_squads()
    {
        // Whatever the config asks, herds are at most nine in ten of a land's squads beside others.
        int weight = HorseHabitat.Weight(1, others: 10, shareAtBest: 5, T);
        Assert.Equal(90, weight);
    }

    [Fact]
    public void The_figures_can_be_changed()
    {
        Assert.Equal(HorseLand.None, HorseHabitat.Land(HorseHabitat.Suitability(Shem, T), T with { Few = 0.5f, Some = 0.55f })); // a harder world: scrub carries none
        Assert.True(HorseHabitat.Suitability(BorderZone, T with { StormCut = 0 }) > S(BorderZone));
    }
}
