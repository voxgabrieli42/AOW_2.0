using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// The horse trainer's trade: who may break in a wild horse, how the trade is learnt, and how somebody of the trade who is no player's goes
/// about it.
/// </summary>
public class TrainerTests
{
    static readonly HorseRules Rules = new(new HorseTuning());

    [Fact]
    public void Only_somebody_of_the_trade_breaks_in_a_wild_horse()
    {
        Assert.False(Rules.IsTrainer(1));
        Assert.False(Rules.IsTrainer(19.9f));
        Assert.True(Rules.IsTrainer(20));
        Assert.True(Rules.IsTrainer(80));
        Assert.True(new HorseRules(new HorseTuning { TrainerSkill = 0 }).IsTrainer(1)); // a server may open the trade to everybody
    }

    [Fact]
    public void Watching_a_trainer_at_work_teaches_the_trade_and_no_further()
    {
        Assert.Equal(3, Rules.Watched(1));
        float level = 1;
        int horses = 0;
        while (!Rules.IsTrainer(level))
        {
            level = Rules.Watched(level);
            horses++;
        }
        Assert.Equal((10, 20f), (horses, level));
        Assert.Equal(20, Rules.Watched(19.5f));
        Assert.Equal(35, Rules.Watched(35)); // somebody of the trade learns nothing by looking on
    }

    [Fact]
    public void Somebody_of_the_trade_has_a_skill_of_their_own_that_stays_with_the_person()
    {
        Assert.Equal(Rules.TradeLevel(7), Rules.TradeLevel(7));
        var levels = Enumerable.Range(1, 300).Select(i => Rules.TradeLevel((ulong)i)).ToList();
        Assert.All(levels, l => Assert.InRange(l, 40, 75));
        Assert.All(levels, l => Assert.True(Rules.IsTrainer(l)));
        Assert.True(levels.Max() - levels.Min() > 25, "they differ");
    }

    [Fact]
    public void A_trainer_goes_for_the_nearest_free_horse_in_sight()
    {
        (int Horse, float Distance, bool Free)[] seen = [(4, 700, true), (9, 300, false), (2, 450, true), (7, 2000, true)];
        Assert.Equal(2, Rules.PickHorse(seen)); // 9 is nearer, but somebody is at it already; 7 is out of sight
        Assert.Null(Rules.PickHorse([(7, 2000, true)]));
        Assert.Null(Rules.PickHorse([(9, 300, false)]));
        Assert.Null(Rules.PickHorse([]));
    }

    [Fact]
    public void A_tamer_has_reached_a_horse_when_they_stand_by_it_on_the_same_ground()
    {
        Assert.True(Rules.Reached(flat: 25, height: 5));
        Assert.True(Rules.Reached(flat: 30, height: -20));
        Assert.False(Rules.Reached(flat: 35, height: 0));
        Assert.False(Rules.Reached(flat: 9, height: 34));  // on a ledge over the horse is not beside it
        Assert.False(Rules.Reached(flat: 9, height: -34));
    }

    [Fact]
    public void A_trainer_lets_a_horse_they_could_not_come_near_be_for_a_while()
    {
        Assert.True(Rules.GiveUpTicks > Rules.RestTicks);
        Assert.Equal(300 * CombatRules.TicksPerSecond, Rules.GiveUpTicks);
    }

    [Fact]
    public void A_trainer_with_a_full_string_or_just_done_with_a_horse_lets_the_others_be()
    {
        Assert.True(Rules.TrainerGoes(kept: 5, tick: 100, restUntil: 100));
        Assert.False(Rules.TrainerGoes(kept: 6, tick: 100, restUntil: 0));
        Assert.False(Rules.TrainerGoes(kept: 0, tick: 99, restUntil: 100));
        Assert.True(Rules.RestTicks > 0);
    }

    [Fact]
    public void A_town_of_a_people_that_rides_on_land_that_carries_horses_keeps_a_trainer_of_its_own()
    {
        var shipped = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json")).Trainers;
        Assert.True(shipped.KeepsAt(town: true, HorseLand.Few, rides: true, players: false));
        Assert.True(shipped.KeepsAt(town: true, HorseLand.Many, rides: true, players: false));
        Assert.False(shipped.KeepsAt(town: true, HorseLand.None, rides: true, players: false));  // no horse lives there: nothing to break in
        Assert.False(shipped.KeepsAt(town: false, HorseLand.Many, rides: true, players: false)); // a camp, a ruin, a nest
        Assert.False(shipped.KeepsAt(town: true, HorseLand.Many, rides: false, players: false)); // a hive, the fogmen
        Assert.False(shipped.KeepsAt(town: true, HorseLand.Many, rides: true, players: true));   // a player's own town: its people are its trainers
        Assert.False(new HorseTrainers { InTowns = false }.KeepsAt(town: true, HorseLand.Many, rides: true, players: false));

        // The tag says which town a trainer is of after a load, when the game has given every squad a new number.
        Assert.Equal("trainer:Stack@-1235.5678", HorseTrainers.TownTag("Stack", -1234.6f, 5678.2f));
        Assert.Equal(HorseTrainers.TownTag("Stack", -1234.6f, 5678.2f), HorseTrainers.TownTag("Stack", -1235.4f, 5677.9f));
        Assert.NotEqual(HorseTrainers.TownTag("Stack", 0, 0), HorseTrainers.TownTag("Bad Teeth", 0, 0));
    }

    [Fact]
    public void The_shipped_config_names_whose_trade_it_is()
    {
        var log = new List<string>();
        var config = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"), log.Add);
        Assert.Empty(log);
        Assert.Equal("aow_horse_trainer", config.Trainers.Trainer.Id);
        Assert.Equal("Horse Trainer", config.Trainers.Trainer.Name);
        Assert.NotEmpty(config.Trainers.Trainer.Template);
        Assert.Equal("aow_faction_horses", config.Trainers.Strings.Id);
        // The leader of the horse traders and the lone horse trainer have the trade; a caravan guard or a wild herd has not.
        Assert.True(config.IsTradeSquad("aow_horse_traders"));
        Assert.True(config.IsTradeSquad("aow_horse_trainer"));
        Assert.False(config.IsTradeSquad("aow_wild_horse_herd"));
        Assert.False(config.IsTradeSquad(null));
        Assert.Equal("string", config.SquadKind("aow_faction_horses", "Horses"));
        Assert.Equal("trainer", config.SquadKind("aow_horse_trainer", "Horse Trainer"));
    }
}
