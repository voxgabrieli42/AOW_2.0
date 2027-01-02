using ArtOfWar.CombatMode.Rules;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// Taming a wild horse as a player's character does it: creeping up without the horse noticing, then riding it out, try after try.
/// </summary>
public class WhispererTests
{
    static readonly HorseRules Rules = new(new HorseTuning());

    const float Front = 1, Side = 0, Behind = -1;

    #region Creeping up

    [Fact]
    public void A_wild_horse_notices_nobody_beyond_its_wary_range()
    {
        Assert.Equal(float.PositiveInfinity, Rules.NoticeSeconds(distance: 301, Front, sneaking: false, stealth: 1, fear: 1));
        Assert.True(float.IsFinite(Rules.NoticeSeconds(distance: 300, Front, sneaking: false, stealth: 1, fear: 1)));
    }

    [Fact]
    public void Somebody_walking_upright_is_noticed_within_a_second_whatever_their_skill()
    {
        Assert.Equal(1, Rules.NoticeSeconds(300, Front, sneaking: false, stealth: 100, fear: 1), 3);
        Assert.Equal(1, Rules.NoticeSeconds(300, Behind, sneaking: false, stealth: 100, fear: 1), 3); // it hears what it does not see
        Assert.True(Rules.NoticeSeconds(60, Front, sneaking: false, stealth: 100, fear: 1) < 0.5f);
    }

    [Fact]
    public void A_sneaker_has_longer_the_better_they_sneak()
    {
        float novice = Rules.NoticeSeconds(30, Front, sneaking: true, stealth: 1, fear: 1);
        float thief = Rules.NoticeSeconds(30, Front, sneaking: true, stealth: 50, fear: 1);
        float master = Rules.NoticeSeconds(30, Front, sneaking: true, stealth: 100, fear: 1);
        Assert.True(novice < thief && thief < master, $"{novice} {thief} {master}");
        Assert.InRange(novice, 3.5f, 4.5f);
        Assert.InRange(master, 14f, 16f);
    }

    [Fact]
    public void A_sneaker_has_longer_behind_the_horse_and_at_the_edge_of_its_range()
    {
        float front = Rules.NoticeSeconds(150, Front, sneaking: true, stealth: 20, fear: 1);
        Assert.Equal(front * 2.5f, Rules.NoticeSeconds(150, Behind, sneaking: true, stealth: 20, fear: 1), 3);
        Assert.True(Rules.NoticeSeconds(150, Side, sneaking: true, stealth: 20, fear: 1) > front);
        Assert.True(Rules.NoticeSeconds(290, Front, sneaking: true, stealth: 20, fear: 1) > front);
    }

    [Fact]
    public void A_skittish_horse_notices_sooner_than_a_steady_one()
    {
        float average = Rules.NoticeSeconds(150, Front, sneaking: true, stealth: 20, fear: 1);
        Assert.Equal(average / 1.5f, Rules.NoticeSeconds(150, Front, sneaking: true, stealth: 20, fear: 1.5f), 3);
        Assert.True(Rules.NoticeSeconds(150, Front, sneaking: true, stealth: 20, fear: 0.5f) > average);
    }

    [Fact]
    public void What_a_horse_has_noticed_grows_with_everybody_near_and_fades_when_it_is_alone()
    {
        float one = Rules.Noticing(0, seconds: 0.5f, rate: 1 / 4f);
        Assert.Equal(0.125f, one, 4);
        Assert.Equal(0.25f, Rules.Noticing(0, seconds: 0.5f, rate: 1 / 4f + 1 / 4f), 4); // two people: twice as soon
        Assert.False(Rules.Noticed(0.99f));
        Assert.True(Rules.Noticed(1));

        float alone = Rules.Noticing(0.5f, seconds: 0.5f, rate: 0);
        Assert.Equal(0.375f, alone, 4);
        Assert.Equal(0, Rules.Noticing(0.05f, seconds: 0.5f, rate: 0));
    }

    [Fact]
    public void A_horse_that_bolts_alarms_the_horses_beside_it()
    {
        Assert.Equal(0.7f, Rules.Alarmed(0.2f), 4);
        Assert.True(Rules.Noticed(Rules.Alarmed(0.6f)));
    }

    /// <summary>
    /// The game's own sneaking speed (units a second): a novice creeps at 23, whoever sneaks well keeps nearly their run.
    /// </summary>
    static float SneakSpeed(float stealth, float run = 80)
    {
        float s = Math.Clamp(stealth, 0, 100) / 100;
        float capped = 12 + (run - 12) * Math.Clamp((s - 0.1f) / 0.8f, 0, 1);
        return MathF.Min(run, capped) + 11;
    }

    /// <summary>
    /// Whether the horse notices somebody who sneaks straight up to it from the edge of its range, before they are near enough to get on.
    /// </summary>
    static bool SeenComing(float stealth, float bearing, float fear)
    {
        const float Step = 0.5f;
        float meter = 0;
        for (float d = Rules.Tuning.WaryRange; d > Rules.Tuning.TameReach; d -= SneakSpeed(stealth) * Step)
        {
            meter = Rules.Noticing(meter, Step, 1 / Rules.NoticeSeconds(d, bearing, sneaking: true, stealth, fear));
            if (Rules.Noticed(meter)) return true;
        }
        return false;
    }

    [Fact]
    public void A_poor_sneak_reaches_a_horse_only_from_behind_and_not_a_flighty_one()
    {
        Assert.True(SeenComing(stealth: 5, Front, fear: 1));
        Assert.False(SeenComing(stealth: 5, Behind, fear: 1));
        Assert.True(SeenComing(stealth: 5, Behind, fear: 1.6f));
    }

    [Fact]
    public void A_fair_sneak_reaches_a_calm_horse_from_the_front_and_a_good_one_any_horse()
    {
        Assert.False(SeenComing(stealth: 30, Front, fear: 1));
        Assert.True(SeenComing(stealth: 30, Front, fear: 1.5f));
        Assert.False(SeenComing(stealth: 60, Front, fear: 1.6f));
    }

    #endregion

    #region Setting out

    [Fact]
    public void Somebody_sent_for_a_free_wild_horse_sets_out()
    {
        Assert.Null(HorseRules.CannotSetOut(there: true, wild: true, HorseHands.Free));
    }

    [Fact]
    public void A_trainer_who_only_walks_up_to_a_horse_makes_way_for_a_players_person()
    {
        Assert.Null(HorseRules.CannotSetOut(there: true, wild: true, HorseHands.TrainerComing));
        Assert.Equal(HorseMoment.Taken, HorseRules.CannotSetOut(there: true, wild: true, HorseHands.TrainerAtWork));
    }

    [Fact]
    public void Nobody_is_turned_away_from_a_horse_without_a_word()
    {
        Assert.Equal(HorseMoment.Taken, HorseRules.CannotSetOut(there: true, wild: true, HorseHands.PlayersPerson));
        Assert.Equal(HorseMoment.NotWild, HorseRules.CannotSetOut(there: true, wild: false, HorseHands.Free));
        Assert.Equal(HorseMoment.Gone, HorseRules.CannotSetOut(there: false, wild: false, HorseHands.Free));
    }

    [Fact]
    public void Somebody_creeping_up_waits_for_a_horse_that_runs_from_something_else_and_a_rider_cannot()
    {
        Assert.True(HorseRules.KeepsAtIt(riding: false, bolting: true));
        Assert.True(HorseRules.KeepsAtIt(riding: false, bolting: false));
        Assert.True(HorseRules.KeepsAtIt(riding: true, bolting: false));
        Assert.False(HorseRules.KeepsAtIt(riding: true, bolting: true));
    }

    #endregion

    #region Riding it out

    [Fact]
    public void The_players_people_may_all_try_and_of_the_others_only_a_horse_trainer()
    {
        Assert.True(Rules.MayTame(players: true, whisperer: 1));
        Assert.False(Rules.MayTame(players: false, whisperer: 1));
        Assert.True(Rules.MayTame(players: false, whisperer: 20));
    }

    [Fact]
    public void A_try_ends_with_the_horse_tamed_or_the_rider_thrown_or_another_try()
    {
        float tame = Rules.TameChance(whisperer: 1, fear: 1), off = Rules.BuckOffChance(whisperer: 1, fear: 1);

        Assert.Equal(RideOutcome.Tamed, Rules.RideAttempt(1, 1, tameRoll: tame - 0.01f, throwRoll: 0));
        Assert.Equal(RideOutcome.Thrown, Rules.RideAttempt(1, 1, tameRoll: tame + 0.01f, throwRoll: off - 0.01f));
        Assert.Equal(RideOutcome.Again, Rules.RideAttempt(1, 1, tameRoll: tame + 0.01f, throwRoll: off + 0.01f));
    }

    [Fact]
    public void Skill_keeps_the_rider_on_and_a_flighty_horse_throws_more()
    {
        Assert.Equal(0.496f, Rules.BuckOffChance(whisperer: 1, fear: 1), 3);
        Assert.Equal(0.125f, Rules.BuckOffChance(whisperer: 100, fear: 1), 3);
        Assert.True(Rules.BuckOffChance(whisperer: 1, fear: 1.6f) > 0.75f);
        Assert.Equal(0.05f, Rules.BuckOffChance(whisperer: 100, fear: 0.1f), 3); // any horse throws somebody sometimes
        Assert.Equal(0.9f, Rules.BuckOffChance(whisperer: 1, fear: 2), 3);
    }

    /// <summary>
    /// The chance that a ride ends with the horse tamed, however many tries it takes.
    /// </summary>
    static float Tames(float whisperer, float fear)
    {
        float tame = Rules.TameChance(whisperer, fear), off = Rules.BuckOffChance(whisperer, fear);
        return tame / (1 - (1 - tame) * (1 - off));
    }

    [Fact]
    public void A_novice_loses_more_horses_than_they_tame_and_a_master_hardly_any()
    {
        Assert.InRange(Tames(whisperer: 1, fear: 1), 0.35f, 0.47f);
        Assert.InRange(Tames(whisperer: 1, fear: 1.5f), 0.15f, 0.28f);
        Assert.InRange(Tames(whisperer: 50, fear: 1), 0.75f, 0.87f);
        Assert.True(Tames(whisperer: 100, fear: 1) > 0.95f);
    }

    [Fact]
    public void Every_try_teaches_and_a_tamed_horse_teaches_most()
    {
        var t = Rules.Tuning;
        Assert.True(t.TameMountGain > 0 && t.TameMountGain < t.TameFailGain && t.TameFailGain < t.TameGain);
    }

    #endregion
}
