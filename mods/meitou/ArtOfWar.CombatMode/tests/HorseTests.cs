using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

public class HorseTests
{
    static readonly HorseRules Rules = new(new HorseTuning());
    static readonly HorseBreed Average = HorseBreed.Average;

    [Fact]
    public void A_young_horse_is_fastest_and_an_old_one_slows()
    {
        float foal = Rules.Profile(0.2f, 0, Average).Speed;
        float young = Rules.Profile(0.8f, 0, Average).Speed;
        float prime = Rules.Profile(1.1f, 0, Average).Speed;
        float old = Rules.Profile(1.5f, 0, Average).Speed;
        Assert.True(young > prime && prime > old && young > foal, $"{foal} {young} {prime} {old}");
        Assert.Equal(1.1f, young, 3);
    }

    [Fact]
    public void Strength_grows_with_age_holds_in_its_prime_and_fades_when_old()
    {
        Assert.True(Rules.StrengthByAge(0.3f) < Rules.StrengthByAge(0.7f));
        Assert.Equal(1, Rules.StrengthByAge(0.9f), 3);
        Assert.Equal(1, Rules.StrengthByAge(1.15f), 3);
        Assert.True(Rules.StrengthByAge(1.5f) < 0.85f);
    }

    [Fact]
    public void Youth_makes_a_horse_skittish_and_battles_steady_it()
    {
        float foal = Rules.Profile(0.2f, 0, Average).Fear;
        float grown = Rules.Profile(1, 0, Average).Fear;
        float veteran = Rules.Profile(1, 60, Average).Fear;
        Assert.True(foal > grown && grown > veteran, $"{foal} {grown} {veteran}");
        Assert.True(veteran < 0.45f);
        Assert.True(Rules.Profile(1, 60, Average).Strength > Rules.Profile(1, 0, Average).Strength);
        Assert.True(Rules.Profile(1, 60, Average).Speed > Rules.Profile(1, 0, Average).Speed);
    }

    [Fact]
    public void An_age_has_a_word()
    {
        Assert.Equal("foal", HorseRules.AgeWord(0.1f));
        Assert.Equal("young", HorseRules.AgeWord(0.4f));
        Assert.Equal("prime", HorseRules.AgeWord(0.8f));
        Assert.Equal("prime", HorseRules.AgeWord(1.1f));
        Assert.Equal("mature", HorseRules.AgeWord(1.2f));
        Assert.Equal("old", HorseRules.AgeWord(1.35f));
        Assert.Equal("old", HorseRules.AgeWord(1.5f));
    }

    [Fact]
    public void A_breed_is_fixed_by_the_horse_and_stays_within_its_spread()
    {
        Assert.Equal(Rules.Breed(42), Rules.Breed(42));
        Assert.NotEqual(Rules.Breed(42), Rules.Breed(43));
        for (ulong seed = 1; seed < 500; seed++)
        {
            var b = Rules.Breed(seed);
            foreach (float f in (float[])[b.Speed, b.Strength, b.Spirit]) Assert.InRange(f, 0.85f, 1.15f);
        }
    }

    [Fact]
    public void Danger_through_fear_builds_panic_and_a_calm_rider_holds_it()
    {
        float danger = Rules.Danger(enemies: 3, fighters: 2, recentHit: true);
        float fear = Rules.Profile(0.5f, 0, Average).Fear;
        float alone = 0, ridden = 0;
        for (int i = 0; i < 4; i++)
        {
            alone = Rules.Panic(alone, danger, fear, 0);
            ridden = Rules.Panic(ridden, danger, fear, Rules.Calm(100));
        }
        Assert.True(Rules.Panicked(alone));
        Assert.True(ridden < alone * 0.4f);
        Assert.Equal(0, Rules.Panic(0, 0, fear, 0));
    }

    [Fact]
    public void Skill_shortens_taming_and_raises_its_chance_against_fear()
    {
        Assert.True(Rules.TameSeconds(100) < Rules.TameSeconds(0));
        Assert.True(Rules.TameChance(80, 1) > Rules.TameChance(10, 1));
        Assert.True(Rules.TameChance(50, 1.5f) < Rules.TameChance(50, 0.6f));
        Assert.True(Rules.ThrowChance(1.5f, 100) < Rules.ThrowChance(1.5f, 0));
    }

    [Fact]
    public void Profile_changes_reach_athletics_strength_and_carrying()
    {
        var (athletics, strength, carry) = Rules.StatChanges(new HorseProfile(1.1f, 0.9f, 1, 0));
        Assert.Equal(6, athletics, 3);
        Assert.Equal(-4, strength, 3);
        Assert.Equal(-0.1f, carry, 3);
    }

    [Fact]
    public void A_weak_foals_changes_never_take_a_stat_of_the_game_under_one()
    {
        var foal = new HorseProfile(0.7f, 0.42f, 1.5f, 0);
        var (athletics, strength, carry) = Rules.StatChanges(foal, storedAthletics: 12, storedStrength: 22);
        Assert.Equal(-11, athletics, 3); // (0.7 - 1) x 60 would be -18: it stops at 1
        Assert.Equal(-21, strength, 3);  // (0.42 - 1) x 40 would be -23.2
        Assert.Equal(-0.58f, carry, 3);  // what it carries is its own figure, as before

        var (a2, s2, _) = Rules.StatChanges(new HorseProfile(1.1f, 0.9f, 1, 0), storedAthletics: 30, storedStrength: 30);
        Assert.Equal((6f, -4f), (MathF.Round(a2, 3), MathF.Round(s2, 3))); // a grown horse: as before

        var (a3, s3, _) = Rules.StatChanges(foal, storedAthletics: 0.5f, storedStrength: 0.2f);
        Assert.Equal((0f, 0f), (a3, s3)); // one the game already has under one is not lowered further
    }

    [Fact]
    public void Rolls_repeat_and_spread()
    {
        Assert.Equal(HorseRules.Roll(100, 3, 7), HorseRules.Roll(100, 3, 7));
        var rolls = Enumerable.Range(0, 1000).Select(i => HorseRules.Roll(i, 5, 9)).ToList();
        Assert.All(rolls, r => Assert.InRange(r, 0, 1));
        Assert.InRange(rolls.Average(), 0.45, 0.55);
    }

    [Fact]
    public void Shipped_horse_config_reads_and_names_a_horse_race_the_mounts_ride()
    {
        var log = new List<string>();
        var config = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"), log.Add);
        Assert.Empty(log);
        Assert.Equal("aow_warhorse", config.Race.Id);
        Assert.True(config.IsHorseRace("War Horse"));
        Assert.False(config.IsHorseRace("Bull"));
        Assert.Contains("Merchant Nomads", config.Traders.AddTo);
        Assert.NotEmpty(config.Stable.Towns);

        var mounts = MountList.Load(Path.Combine(AppContext.BaseDirectory, "config", "mounts.json"));
        Assert.Equal("Horse", mounts.For(config.Race.Name)?.Race);
    }
}
