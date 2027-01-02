using ArtOfWar.CombatMode.Lua;
using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

public class LuaAndDataTests
{
    static readonly CombatRules Rules = new(new CombatTuning());
    static readonly string Brains = Path.Combine(AppContext.BaseDirectory, "lua", "brains");

    static BrainFighter Fighter(MainStats stats, long tick = 600, bool attacking = false, float distance = 0, float staminaFill = 1)
    {
        var s = FighterState.Fresh(Rules, stats, GearBonus.None, 0);
        s.Stamina = s.MaxStamina * staminaFill;
        return new BrainFighter(s, attacking, distance, tick);
    }

    [Fact]
    public void Shipped_brains_load_in_priority_order()
    {
        var log = new List<string>();
        var brains = new CombatBrains(Brains, new CombatTuning(), log.Add);
        Assert.Equal(["duelist", "brute", "default"], brains.Names);
        Assert.DoesNotContain(log, l => l.Contains("skipped"));
    }

    [Fact]
    public void The_default_brain_blocks_a_swing_and_punishes_an_opening()
    {
        var brains = new CombatBrains(Brains, new CombatTuning(), _ => { });
        var npc = Fighter(new MainStats(10, 10, 10, 10, 10, 10));
        Assert.Equal(Guard.Block, brains.Decide(3, npc, Fighter(MainStats.Novice, attacking: true, distance: 20)).Guard);

        var open = Fighter(MainStats.Novice, distance: 20);
        open.State.OpenUntil = 10_000;
        Assert.True(brains.Decide(3, npc, open).Heavy);
    }

    [Fact]
    public void Decisions_repeat_for_the_same_tick_and_fighter()
    {
        var brains = new CombatBrains(Brains, new CombatTuning(), _ => { });
        var duelist = Fighter(new MainStats(40, 40, 60, 40, 60, 60));
        var foe = Fighter(MainStats.Novice, attacking: true, distance: 15);
        var first = Enumerable.Range(0, 20).Select(i => brains.Decide(7, duelist with { Tick = 1000 + i }, foe)).ToList();
        var again = Enumerable.Range(0, 20).Select(i => brains.Decide(7, duelist with { Tick = 1000 + i }, foe)).ToList();
        Assert.Equal(first, again);
        Assert.Contains(first, a => a.Guard == Guard.Parry);
    }

    [Fact]
    public void A_runaway_brain_is_cut_off_and_turned_off()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "loop.lua"), "return { decide = function() while true do end end }");
        var log = new List<string>();
        var brains = new CombatBrains(dir, new CombatTuning(), log.Add);
        Assert.Equal(BrainAnswer.Default, brains.Decide(1, Fighter(MainStats.Novice), Fighter(MainStats.Novice)));
        Assert.Contains(log, l => l.Contains("turned off"));
    }

    [Fact]
    public void Brains_cannot_reach_the_file_system()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "io.lua"), "return { decide = function() io.open('x', 'w') return { guard = 'block' } end }");
        var brains = new CombatBrains(dir, new CombatTuning(), _ => { });
        Assert.Equal(BrainAnswer.Default, brains.Decide(1, Fighter(MainStats.Novice), Fighter(MainStats.Novice)));
    }

    [Fact]
    public void Shipped_stand_ins_read_with_their_bonuses()
    {
        var log = new List<string>();
        var items = StandIns.Load(Path.Combine(AppContext.BaseDirectory, "config", "stand-ins.json"), log.Add);
        Assert.Empty(log);
        Assert.Equal(3, items.Items.Count);
        Assert.All(items.Items, i => Assert.StartsWith("aow_cm_", i.Id));
        Assert.Equal(20, items.Bonus("aow_cm_guard_bracers")!.Value.Poise);
        Assert.Null(items.Bonus("aow_cm_stamina_tonic"));
        Assert.Equal(0.6f, items.Find("aow_cm_stamina_tonic")!.RestoreStamina);
    }

    [Fact]
    public void Every_art_file_the_config_names_ships_with_the_mod()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..");
        var items = StandIns.Load(Path.Combine(AppContext.BaseDirectory, "config", "stand-ins.json"));
        var mounts = MountList.Load(Path.Combine(AppContext.BaseDirectory, "config", "mounts.json"));
        var horses = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"));
        var named = items.Items.SelectMany(i => i.Files.Values)
            .Concat(mounts.Kinds.Select(k => k.SaddleMesh)).Append(mounts.ArrowMesh)
            .Concat(horses.Race.Files.Values).Concat(horses.Animal.Files.Values).Concat(horses.Barding.Files.Values)
            .Where(f => f.Length > 0).Distinct();
        foreach (string file in named) Assert.True(File.Exists(Path.Combine(root, "assets", file)), $"assets/{file} is missing");
    }

    [Fact]
    public void A_horse_has_no_horns()
    {
        // It is a copy of the game's bull, whose body gives two: an Animal Horn is 42314-changes_otto.mod.
        var horses = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"));
        Assert.Contains("42314-changes_otto.mod", horses.Animal.Without.GetValueOrDefault("death items", []));
    }
}
