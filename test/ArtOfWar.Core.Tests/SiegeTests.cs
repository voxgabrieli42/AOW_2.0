namespace ArtOfWar.Core.Tests;

public class SiegeTests
{
    [Theory]
    [InlineData(WallMaterial.Palisade, SiegeWeapon.FirePot, 10)]
    [InlineData(WallMaterial.Palisade, SiegeWeapon.ElephantCharge, 7)]
    [InlineData(WallMaterial.TimberGate, SiegeWeapon.Ram, 3)]
    [InlineData(WallMaterial.Stone, SiegeWeapon.CounterweightTrebuchet, 7)]
    [InlineData(WallMaterial.Stone, SiegeWeapon.Cannon, 8)]
    [InlineData(WallMaterial.BandedStone, SiegeWeapon.AerialBomb, 12)]
    [InlineData(WallMaterial.Brick, SiegeWeapon.Cannon, 4)]
    public void Hits_to_breach(WallMaterial m, SiegeWeapon w, int hits) => Assert.Equal(hits, Siege.HitsToBreach(m, w));

    [Theory]
    [InlineData(WallMaterial.BandedStone, SiegeWeapon.Ram)]
    [InlineData(WallMaterial.BandedStone, SiegeWeapon.CatapultStone)]
    [InlineData(WallMaterial.Stone, SiegeWeapon.ElephantCharge)]
    [InlineData(WallMaterial.Stone, SiegeWeapon.FirePot)]
    [InlineData(WallMaterial.RammedEarth, SiegeWeapon.FirePot)]
    [InlineData(WallMaterial.Brick, SiegeWeapon.BallistaBolt)]
    [InlineData(WallMaterial.IronGate, SiegeWeapon.Burning)]
    [InlineData(WallMaterial.Palisade, SiegeWeapon.Ladder)]
    [InlineData(WallMaterial.Palisade, SiegeWeapon.SiegeTower)]
    public void Some_weapons_cannot_hurt_some_materials(WallMaterial m, SiegeWeapon w)
    {
        Assert.False(Siege.CanBreach(m, w));
        Assert.Null(Siege.HitsToBreach(m, w));
        Assert.Equal(0, Siege.Share(m, w));
    }

    [Fact]
    public void Every_material_falls_to_something_and_withstands_something()
    {
        foreach (var m in Siege.AllMaterials)
        {
            var weapons = Enum.GetValues<SiegeWeapon>();
            Assert.Contains(weapons, w => Siege.CanBreach(m, w));
            Assert.Contains(weapons, w => !Siege.CanBreach(m, w));
        }
    }

    [Fact]
    public void Stronger_materials_hold_longer_against_the_counterweight_trebuchet()
    {
        int? Hits(WallMaterial m) => Siege.HitsToBreach(m, SiegeWeapon.CounterweightTrebuchet);
        Assert.True(Hits(WallMaterial.Palisade) < Hits(WallMaterial.Brick));
        Assert.True(Hits(WallMaterial.Brick) < Hits(WallMaterial.Stone));
        Assert.True(Hits(WallMaterial.Stone) < Hits(WallMaterial.BandedStone));
    }

    [Fact]
    public void Rammed_earth_swallows_cannon_shot_but_brick_does_not()
    {
        Assert.True(Siege.HitsToBreach(WallMaterial.RammedEarth, SiegeWeapon.Cannon) > Siege.HitsToBreach(WallMaterial.Brick, SiegeWeapon.Cannon));
    }

    [Fact]
    public void Share_is_a_fraction_of_whole()
    {
        Assert.Equal(0.15, Siege.Share(WallMaterial.Stone, SiegeWeapon.CounterweightTrebuchet), 12);
        Assert.Equal(0.4, Siege.Share(WallMaterial.TimberGate, SiegeWeapon.Ram), 12);
        foreach (var m in Siege.AllMaterials)
            foreach (var w in Enum.GetValues<SiegeWeapon>())
                Assert.InRange(Siege.Share(m, w), 0, 1);
    }

    [Theory]
    [InlineData("aow_wall_palisade_straight", WallMaterial.Palisade)]
    [InlineData("aow_wall_earth_corner", WallMaterial.RammedEarth)]
    [InlineData("aow_wall_brick_straight", WallMaterial.Brick)]
    [InlineData("aow_wall_stone_corner", WallMaterial.Stone)]
    [InlineData("aow_wall_banded_straight", WallMaterial.BandedStone)]
    [InlineData("aow_wall_palace_corner", WallMaterial.BandedStone)]
    [InlineData("aow_gate_timber", WallMaterial.TimberGate)]
    [InlineData("aow_gate_palisade", WallMaterial.TimberGate)]
    [InlineData("aow_gate_iron", WallMaterial.IronGate)]
    [InlineData("aow_tower_stone", WallMaterial.Stone)]
    [InlineData("aow_castle_keep", WallMaterial.Stone)]
    [InlineData("aow_castle_barracks", WallMaterial.Brick)]
    [InlineData("AOW_PAGODA", WallMaterial.Brick)]
    [InlineData("aow_hq_tent", WallMaterial.Palisade)]
    [InlineData("aow_house_earth_2", WallMaterial.RammedEarth)]
    [InlineData("aow_house_1", WallMaterial.Palisade)]
    [InlineData("Stone Wall Tower", WallMaterial.Stone)]
    public void Material_by_record_id(string id, WallMaterial want) => Assert.Equal(want, Siege.MaterialOf(id));

    [Fact]
    public void Kenshi_buildings_take_the_fallback_and_table_pieces_none()
    {
        Assert.Null(Siege.MaterialOf("Shack", fallback: null));
        Assert.Equal(WallMaterial.Brick, Siege.MaterialOf("Shack", WallMaterial.Brick));
        Assert.Null(Siege.MaterialOf("aow_fig_infantry"));
        Assert.Null(Siege.MaterialOf("aow_ammo_stone"));
    }

    [Theory]
    [InlineData("aow_ammo_stone.mesh", SiegeWeapon.TractionTrebuchet)]
    [InlineData("data/items/siege/aow_ammo_stone_heavy.mesh", SiegeWeapon.CounterweightTrebuchet)]
    [InlineData("aow_ammo_stone_small.mesh", SiegeWeapon.CatapultStone)]
    [InlineData("meshes\\AOW_AMMO_IRON.mesh", SiegeWeapon.Cannon)]
    [InlineData("aow_ammo_bolt.mesh", SiegeWeapon.BallistaBolt)]
    [InlineData("aow_ammo_firepot.mesh", SiegeWeapon.FirePot)]
    [InlineData("aow_ammo_bomb.mesh", SiegeWeapon.AerialBomb)]
    [InlineData("items/weapons/harpoon_bolt.mesh", SiegeWeapon.BallistaBolt)]
    public void Weapon_by_ammo_mesh(string mesh, SiegeWeapon want) => Assert.Equal(want, Siege.WeaponOfAmmo(mesh));

    [Theory]
    [InlineData("crossbow_bolt.mesh")]
    [InlineData("aow_ammo_unknown.mesh")]
    [InlineData("")]
    [InlineData(null)]
    public void Ordinary_bolts_are_no_siege_weapon(string? mesh) => Assert.Null(Siege.WeaponOfAmmo(mesh));

    [Fact]
    public void Fire_burns_timber_for_its_time_then_goes_out()
    {
        var fires = new Fires();
        Assert.True(fires.Ignite("gate", WallMaterial.TimberGate));
        Assert.False(fires.Ignite("keep", WallMaterial.Stone));
        Assert.Equal(1, fires.Count);

        var first = fires.Advance(5);
        Assert.Equal("gate", Assert.Single(first).Building);
        Assert.Equal(20.0 * 5 / 600, first[0].Share, 12);

        var rest = fires.Advance(10);   // only 3 seconds were left
        Assert.Equal(20.0 * 3 / 600, Assert.Single(rest).Share, 12);
        Assert.Equal(0, fires.Count);
        Assert.Empty(fires.Advance(1));
    }

    [Fact]
    public void A_new_fire_hit_starts_the_count_again_and_douse_puts_it_out()
    {
        var fires = new Fires();
        fires.Ignite("b", WallMaterial.Palisade);
        fires.Ignite("a", WallMaterial.Palisade);
        fires.Advance(6);
        fires.Ignite("b", WallMaterial.Palisade);
        Assert.Equal(["a", "b"], fires.Entries().Select(e => e.Building));
        Assert.Equal(Siege.BurnSeconds, fires.Entries().Single(e => e.Building == "b").Left);

        fires.Douse("b");
        Assert.False(fires.IsBurning("b"));
        Assert.True(fires.IsBurning("a"));
    }
}
