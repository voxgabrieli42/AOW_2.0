using System.Numerics;
using ArtOfWar.Core;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using World = Meitou.Simulation.World;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// Building destruction (docs/mechanics/SIEGE.md): siege ammunition that lands next to a town building damages it by its wall material
/// (<see cref="Siege"/>), fire pots and bombs set timber burning, and at 0 Meitou turns the building into its ruin
/// (<c>world.Fixtures.DamageBuilding</c>, Meitou 0.28+). Serial, in the tick (SlowWorld): every client of a shared world does the same.
/// </summary>
/// <remarks>
/// Kenshi's only projectiles are bolts, so a siege engine is a turret or weapon whose <c>live ammo</c> mesh is one of the <c>aow_ammo_*</c>
/// meshes (<see cref="Siege.WeaponOfAmmo"/>); harpoon bolts count as ballista bolts. Rams and elephant charges have no projectile: other code
/// queues them with <see cref="Strike"/>. Meitou only damages buildings of registered towns that are not the player's and that have a ruin
/// (a <c>destroyed mesh</c>, or a wall gate).
/// </remarks>
public sealed class SiegeSystem(Action<string> log) : ITickSystem, IStateHashed, ITownBuildingObserver
{
    /// <summary>Kenshi units from a building's origin within which a landing counts as hitting it (wall segments are about 20 m long).</summary>
    public const float Reach = 150;

    readonly HashSet<int> _stuck = [];
    readonly HashSet<int> _now = [];
    readonly Queue<(string Building, SiegeWeapon Weapon, int Attacker)> _strikes = new();
    readonly Fires _fires = new();
    long _lastTick = -1;

    /// <summary>Town buildings that became ruins since this world started (by siege or otherwise).</summary>
    public int Breaches { get; private set; }

    /// <summary>
    /// Queues a hit without a projectile (a ram, an elephant charge) on town building <paramref name="building"/> (its key) for faction
    /// <paramref name="attacker"/> (-1 none); applied at the next SlowWorld. Call it from the tick's serial phases only.
    /// </summary>
    public void Strike(string building, SiegeWeapon weapon, int attacker = -1) => _strikes.Enqueue((building, weapon, attacker));

    public void SlowWorld(World world)
    {
        bool first = _lastTick < 0;
        double seconds = first ? 0 : (world.Tick - _lastTick) * world.TickSeconds;
        _lastTick = world.Tick;

        while (_strikes.TryDequeue(out var s))
            if (MaterialOf(world, s.Building) is { } m) Hit(world, s.Building, m, s.Weapon, 1, s.Attacker);

        Landings(world, first);

        foreach (var (building, share) in _fires.Advance(seconds))
            if (share > 0 && !world.Fixtures.DamageBuilding(world, building, (float)share)) _fires.Douse(building);
    }

    /// <summary>
    /// The bolts that stuck since the last look, each hitting the buildings around it. The first look (a new or loaded world) only notes the
    /// bolts already stuck, so a load does not hit with them again.
    /// </summary>
    void Landings(World world, bool first)
    {
        if (world.SystemOf<CombatSystem>() is not { } combat) return;

        _now.Clear();
        foreach (var p in combat.PublishProjectiles())
        {
            if (!p.Stuck) continue;
            _now.Add(p.Id);
            if (!_stuck.Add(p.Id)) continue;
            if (Siege.WeaponOfAmmo(p.Mesh) is { } weapon && !first) Landed(world, p.Position, weapon);
        }

        _stuck.IntersectWith(_now);   // cleared bolts' ids may be used again
    }

    /// <summary>A landing at <paramref name="at"/>: the nearest building in reach takes the full hit, others in the weapon's splash half.</summary>
    void Landed(World world, Vector3 at, SiegeWeapon weapon)
    {
        if (world.SystemOf<PopulationSystem>()?.Data is not { } data) return;

        float splash = (float)Siege.Splash(weapon);
        string? nearest = null;
        float best = float.MaxValue;
        var near = new List<(string Key, float Distance)>();

        foreach (var site in data.Sites)
            foreach (var b in site.Buildings)
            {
                float d = Vector2.Distance(new Vector2(b.Position.X, b.Position.Z), new Vector2(at.X, at.Z));
                if (d > Reach + splash) continue;
                near.Add((b.Key, d));
                if (d <= Reach && (d < best || (d == best && string.CompareOrdinal(b.Key, nearest) < 0))) (nearest, best) = (b.Key, d);
            }

        foreach (var (key, d) in near.OrderBy(n => n.Key, StringComparer.Ordinal))
        {
            double scale = key == nearest ? 1 : d <= splash ? 0.5 : 0;
            if (scale > 0 && MaterialOf(world, key) is { } m) Hit(world, key, m, weapon, scale, -1);
        }
    }

    void Hit(World world, string building, WallMaterial material, SiegeWeapon weapon, double scale, int attacker)
    {
        double share = Siege.Share(material, weapon) * scale;
        if (share <= 0) return;
        if (!world.Fixtures.DamageBuilding(world, building, (float)share, attacker)) return;
        if (Siege.SetsFire(weapon) && world.Fixtures.Condition(building) > 0) _fires.Ignite(building, material);
    }

    /// <summary>The wall material of a building by its record id; null when it is not a town building Meitou would let a mod damage.</summary>
    static WallMaterial? MaterialOf(World world, string building)
    {
        if (!world.Fixtures.CanRuin(world, building) || world.SystemOf<PopulationSystem>()?.Data is not { } data) return null;

        foreach (var site in data.Sites)
            foreach (var b in site.Buildings)
                if (b.Key == building) return Siege.MaterialOf(b.BuildingId);

        return null;
    }

    public void BuildingDamaged(World world, in TownBuildingDamage damage) { }

    public void BuildingRuinChanged(World world, in TownBuildingRuin ruin)
    {
        _fires.Douse(ruin.Building);
        if (!ruin.Destroyed) return;
        Breaches++;
        log($"siege: {ruin.Building} is a ruin");
    }

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(Breaches);
        hasher.Add(_strikes.Count);
        foreach (var (building, left) in _fires.Entries())
        {
            hasher.Add(Stable(building));
            hasher.Add(left);
        }
    }

    /// <summary>A hash of a string that is the same in every process (string.GetHashCode is randomised).</summary>
    static ulong Stable(string s)
    {
        ulong h = 14695981039346656037UL;
        foreach (char c in s) h = (h ^ c) * 1099511628211UL;
        return h;
    }
}
