using ArtOfWar.CombatMode.Rules;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

public class CombatRulesTests
{
    static readonly CombatRules Rules = new(new CombatTuning());
    static readonly MainStats Veteran = new(Strength: 80, Toughness: 70, Dexterity: 60, Athletics: 90, MeleeAttack: 70, MeleeDefence: 65);

    [Fact]
    public void Pools_grow_with_the_main_stats()
    {
        Assert.Equal(60 + 0.8f + 0.4f, Rules.MaxStamina(MainStats.Novice), 3);
        Assert.True(Rules.MaxStamina(Veteran) > 2 * Rules.MaxStamina(MainStats.Novice));
        Assert.True(Rules.MaxPoise(Veteran, GearBonus.None) > Rules.MaxPoise(MainStats.Novice, GearBonus.None));
        Assert.Equal(Rules.MaxPoise(Veteran, GearBonus.None) + 20, Rules.MaxPoise(Veteran, new GearBonus(20, 0, 0)), 3);
    }

    [Fact]
    public void Skill_makes_actions_cheaper_but_never_free()
    {
        Assert.True(Rules.DodgeCost(Veteran) < Rules.DodgeCost(MainStats.Novice));
        var master = new MainStats(500, 500, 500, 500, 500, 500);
        Assert.True(Rules.DodgeCost(master) >= Rules.Tuning.DodgeCost * 0.5f - 0.001f);
        Assert.True(Rules.BlockCost(Veteran, 60) > Rules.BlockCost(Veteran, 10));
    }

    [Fact]
    public void Windows_widen_with_dexterity()
    {
        Assert.True(Rules.ParryWindowTicks(Veteran, GearBonus.None) > Rules.ParryWindowTicks(MainStats.Novice, GearBonus.None));
        Assert.True(Rules.DodgeIFrameTicks(Veteran) > Rules.DodgeIFrameTicks(MainStats.Novice));
        Assert.Equal(CombatRules.Ticks(0.15f + 0.003f), Rules.ParryWindowTicks(MainStats.Novice, GearBonus.None));
    }

    [Fact]
    public void Running_out_of_stamina_breaks_the_guard_until_it_passes()
    {
        var f = FighterState.Fresh(Rules, MainStats.Novice, GearBonus.None, 0);
        f.Blocking = true;
        Assert.True(f.Spend(Rules, f.MaxStamina + 5, 10));
        Assert.Equal(0, f.Stamina);
        Assert.True(f.Exhausted(11));
        Assert.False(f.Blocking);
        Assert.False(f.Spend(Rules, 1, 12));
        for (long t = 11; t < 11 + Rules.ExhaustedTicks + 30; t++) f.Regen(Rules, t);
        Assert.False(f.Exhausted(11 + Rules.ExhaustedTicks + 30));
        Assert.True(f.Stamina > 0);
    }

    [Fact]
    public void Stamina_waits_after_a_spend_before_it_refills()
    {
        var f = FighterState.Fresh(Rules, Veteran, GearBonus.None, 0);
        f.Spend(Rules, 50, 100);
        float after = f.Stamina;
        f.Regen(Rules, 101);
        Assert.Equal(after, f.Stamina);
        f.Regen(Rules, 100 + Rules.StaminaRegenDelayTicks);
        Assert.True(f.Stamina > after);
    }

    [Fact]
    public void Poise_absorbs_stagger_then_breaks_and_refills()
    {
        var f = FighterState.Fresh(Rules, MainStats.Novice, GearBonus.None, 0);
        Assert.False(f.TakePoise(Rules, f.MaxPoise / 2, 5));
        Assert.True(f.TakePoise(Rules, f.MaxPoise, 6));
        Assert.Equal(f.MaxPoise, f.Poise);
    }

    [Fact]
    public void A_guard_raised_just_before_the_blow_is_a_parry()
    {
        var f = FighterState.Fresh(Rules, Veteran, GearBonus.None, 0);
        f.GuardPressedAt = 200;
        Assert.True(f.IsParry(Rules, 200 + Rules.ParryWindowTicks(Veteran, GearBonus.None)));
        Assert.False(f.IsParry(Rules, 201 + Rules.ParryWindowTicks(Veteran, GearBonus.None)));
    }

    [Fact]
    public void Refresh_keeps_how_full_the_pools_are()
    {
        var f = FighterState.Fresh(Rules, MainStats.Novice, GearBonus.None, 0);
        f.Stamina = f.MaxStamina / 2;
        f.Refresh(Rules, Veteran, GearBonus.None);
        Assert.Equal(f.MaxStamina / 2, f.Stamina, 3);
    }

    [Fact]
    public void Shipped_tuning_file_matches_the_defaults()
    {
        var shipped = CombatTuning.Load(Path.Combine(AppContext.BaseDirectory, "config", "tuning.json"));
        Assert.Equal(new CombatTuning(), shipped);
    }
}
