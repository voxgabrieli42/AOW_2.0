using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// Horses at war: how many horses the game's armies take along, by the land they come from, and when those who are no player's ride them.
/// </summary>
public class ArmyHorseTests
{
    static readonly HorseConfig Shipped = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"));
    static readonly HorseRules Rules = new(new HorseTuning());

    [Fact]
    public void An_army_takes_horses_by_its_people_and_by_the_land_it_roams()
    {
        var a = Shipped.Armies;
        Assert.Equal((6, 8), a.Horses(12, 16, HorseLand.Many)); // one for every two on rich grass
        Assert.Equal((4, 5), a.Horses(12, 16, HorseLand.Some));
        Assert.Equal((2, 2), a.Horses(12, 16, HorseLand.Few));  // a desert army has few
        Assert.Equal((0, 0), a.Horses(12, 16, HorseLand.None)); // and one from a land where no horse lives none
        Assert.Equal((0, 1), a.Horses(1, 4, HorseLand.Few));
        Assert.Equal((0, 0), a.Horses(0, 0, HorseLand.Many));
        Assert.Equal((20, 29), a.Horses(39, 58, HorseLand.Many));
    }

    [Fact]
    public void Hives_fogmen_and_machines_take_none_and_a_squad_of_no_faction_is_left_alone()
    {
        var a = Shipped.Armies;
        Assert.True(a.Rides("United Cities"));
        Assert.True(a.Rides("The Holy Nation"));
        Assert.True(a.Rides("Shek Kingdom"));
        Assert.False(a.Rides("Fogmen"));
        Assert.False(a.Rides("western hive")); // any case
        Assert.False(a.Rides("Skeletons"));
        Assert.False(a.Rides(""));
        Assert.False(a.Rides(null));
    }

    [Fact]
    public void An_army_that_roams_nowhere_is_of_the_land_of_its_factions_other_armies()
    {
        var a = Shipped.Armies;
        Assert.Equal(HorseLand.Many, HorseArmies.Best([HorseLand.Few, HorseLand.Many, HorseLand.None]));
        Assert.Null(HorseArmies.Best([]));
        Assert.Equal(HorseLand.Many, a.LandOf("The Holy Nation", own: HorseLand.Many, others: HorseLand.Few)); // where it roams itself comes first
        Assert.Equal(HorseLand.Some, a.LandOf("United Cities", own: null, others: HorseLand.Some));
        Assert.Equal(HorseLand.Few, a.LandOf("Shek Kingdom", own: null, others: null));                        // the config says where a people is from
        Assert.Equal(HorseLand.Few, a.LandOf("Nobody We Know", own: null, others: null));                       // else as a poor land
    }

    [Fact]
    public void Somebody_who_is_no_players_rides_while_their_squad_travels_in_peace()
    {
        // Not its leader, whom the others follow; not in a fight nor down; only once the squad has marched a while, outside every town.
        int marched = Rules.NpcMarchTicks;
        Assert.True(Rules.NpcMounts(leader: false, fit: true, danger: 0, marchedTicks: marched, inTown: false));
        Assert.False(Rules.NpcMounts(leader: true, fit: true, danger: 0, marchedTicks: marched, inTown: false));
        Assert.False(Rules.NpcMounts(leader: false, fit: false, danger: 0, marchedTicks: marched, inTown: false));
        Assert.False(Rules.NpcMounts(leader: false, fit: true, danger: 0.2f, marchedTicks: marched, inTown: false));
        Assert.False(Rules.NpcMounts(leader: false, fit: true, danger: 0, marchedTicks: marched - 1, inTown: false)); // a few steps are no march
        Assert.False(Rules.NpcMounts(leader: false, fit: true, danger: 0, marchedTicks: marched, inTown: true));     // nobody rides about a town
        Assert.False(new HorseRules(new HorseTuning { NpcRiding = false }).NpcMounts(leader: false, fit: true, danger: 0, marchedTicks: marched, inTown: false));
    }

    [Fact]
    public void A_squad_marches_while_its_leader_keeps_moving_and_starts_again_after_a_halt()
    {
        Assert.Equal(15, Rules.Marched(0, leaderSpeed: 30, ticks: 15));
        Assert.Equal(45, Rules.Marched(30, leaderSpeed: 30, ticks: 15));
        Assert.Equal(0, Rules.Marched(300, leaderSpeed: 1, ticks: 15)); // it halted
        Assert.True(Rules.NpcMarchTicks > 0);
    }

    [Fact]
    public void They_get_off_at_the_first_danger_and_when_the_squad_has_stood_a_while()
    {
        Assert.False(Rules.NpcGetsOff(danger: 0, stoodTicks: 0, fromLeader: 100, inTown: false));
        Assert.True(Rules.NpcGetsOff(danger: 0.1f, stoodTicks: 0, fromLeader: 100, inTown: false)); // to fight on foot
        Assert.False(Rules.NpcGetsOff(danger: 0, stoodTicks: Rules.NpcStandTicks - 1, fromLeader: 100, inTown: false));
        Assert.True(Rules.NpcGetsOff(danger: 0, stoodTicks: Rules.NpcStandTicks, fromLeader: 100, inTown: false)); // the squad has arrived, or camps
        Assert.True(Rules.NpcGetsOff(danger: 0, stoodTicks: 0, fromLeader: 2000, inTown: false)); // the horse fell behind: on foot after the squad
        Assert.True(Rules.NpcGetsOff(danger: 0, stoodTicks: 0, fromLeader: 100, inTown: true));   // the squad has come into a town
    }

    [Fact]
    public void Only_an_army_that_takes_the_road_has_war_horses()
    {
        // One that roams a biome, or that no town keeps (a force sent against somebody); a garrison, a headquarters or a watchtower has none.
        Assert.True(HorseArmies.TakesTheRoad(roams: true, ofATown: false));
        Assert.True(HorseArmies.TakesTheRoad(roams: true, ofATown: true));
        Assert.True(HorseArmies.TakesTheRoad(roams: false, ofATown: false));
        Assert.False(HorseArmies.TakesTheRoad(roams: false, ofATown: true));
    }

    [Fact]
    public void The_shipped_config_says_which_squads_are_armies()
    {
        var a = Shipped.Armies;
        Assert.True(a.Enabled);
        Assert.Equal(0.5f, a.Many);
        Assert.True(a.Some < a.Many && a.Few < a.Some && a.Few > 0);
        Assert.Contains("Fogmen", a.Never);
    }
}
