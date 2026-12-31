using System.Numerics;
using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

public class MountTests
{
    // Facing +Z (yaw 0): the rider's right hand is -X in the game's right-handed, Y-up world.
    static readonly Vector3 Mount = Vector3.Zero;

    [Fact]
    public void Right_is_minus_x_when_facing_plus_z()
    {
        Assert.Equal(new Vector2(0, 1), MountRules.Forward(0));
        Assert.Equal(-1, MountRules.Right(0).X, 3);
    }

    [Fact]
    public void A_strike_finds_only_targets_on_its_side_and_in_reach()
    {
        var onRight = new Vector3(-20, 0, 5);
        var onLeft = new Vector3(20, 0, 5);
        Assert.True(MountRules.InStrike(Mount, 0, onRight, StrikeSide.Right, 32, out _));
        Assert.False(MountRules.InStrike(Mount, 0, onRight, StrikeSide.Left, 32, out _));
        Assert.True(MountRules.InStrike(Mount, 0, onLeft, StrikeSide.Left, 32, out _));
        Assert.False(MountRules.InStrike(Mount, 0, new Vector3(-50, 0, 0), StrikeSide.Right, 32, out _));
        Assert.False(MountRules.InStrike(Mount, 0, new Vector3(0, 0, 20), StrikeSide.Right, 32, out _));   // dead ahead: not a side
        Assert.False(MountRules.InStrike(Mount, 0, new Vector3(-5, 0, -25), StrikeSide.Right, 32, out _)); // behind
    }

    [Fact]
    public void Strikes_turn_with_the_mount()
    {
        float yaw = MathF.PI / 2; // facing +X: right is +Z... (-fz, fx) = (0, 1)
        Assert.True(MountRules.InStrike(Mount, yaw, new Vector3(0, 0, 20), StrikeSide.Right, 32, out _));
        Assert.True(MountRules.InStrike(Mount, yaw, new Vector3(0, 0, -20), StrikeSide.Left, 32, out _));
    }

    [Fact]
    public void Closer_and_squarer_targets_score_better()
    {
        MountRules.InStrike(Mount, 0, new Vector3(-10, 0, 0), StrikeSide.Right, 32, out float near);
        MountRules.InStrike(Mount, 0, new Vector3(-25, 0, 10), StrikeSide.Right, 32, out float far);
        Assert.True(near < far);
    }

    [Fact]
    public void Shipped_mounts_match_race_names_loosely()
    {
        var log = new List<string>();
        var mounts = MountList.Load(Path.Combine(AppContext.BaseDirectory, "config", "mounts.json"), log.Add);
        Assert.Empty(log);
        Assert.Equal("Bull", mounts.For("Pack Bull")!.Race);
        Assert.Equal("Horse", mounts.For("horse")!.Race);
        Assert.Null(mounts.For("Greenlander"));
        Assert.Null(mounts.For(null));
        Assert.Equal(new Vector3(0, 7, 0), mounts.For("Bull")!.Seat);
    }

    [Fact]
    public void Saddle_damage_grows_with_the_stats()
    {
        var rules = new CombatRules(new CombatTuning());
        var strong = new MainStats(80, 50, 70, 50, 50, 50);
        Assert.True(rules.MountedStrikeDamage(strong) > rules.MountedStrikeDamage(MainStats.Novice));
        Assert.True(rules.BowDamage(strong) > rules.BowDamage(MainStats.Novice));
        Assert.Equal(CombatRules.Ticks(1.4f), rules.BowCooldownTicks);
    }
}
