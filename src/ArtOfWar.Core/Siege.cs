namespace ArtOfWar.Core;

/// <summary>
/// What a wall, gate or building is made of. Decides how much it takes before it is breached and which weapons can hurt it at all
/// (docs/mechanics/SIEGE.md).
/// </summary>
public enum WallMaterial
{
    Palisade,
    TimberGate,
    RammedEarth,
    Brick,
    IronGate,
    Stone,
    BandedStone,
}

/// <summary>
/// What hits a wall. Ladders and siege towers do no damage: they are listed so callers can ask and get 0.
/// </summary>
public enum SiegeWeapon
{
    Ladder,
    SiegeTower,
    Ram,
    ElephantCharge,
    TractionTrebuchet,
    CounterweightTrebuchet,
    CatapultStone,
    FirePot,
    BallistaBolt,
    Cannon,
    AerialBomb,
    /// <summary>One second of fire on a burning building (<see cref="Fires"/>).</summary>
    Burning,
}

/// <summary>
/// Siege damage: base damage of a weapon times the multiplier of the material it hits, taken from the material's strength. A multiplier of 0
/// means the weapon cannot hurt that material. A new rule of AOW Online (there is no strategic-server counterpart), kept here so the game
/// mod, the server and the tests share one table. Pure and deterministic: no clocks, no randomness.
/// </summary>
public static class Siege
{
    static readonly WallMaterial[] Materials = Enum.GetValues<WallMaterial>();

    /// <summary>How much damage the material takes before it is breached (becomes its ruin).</summary>
    public static double Strength(WallMaterial m) => m switch
    {
        WallMaterial.Palisade => 400,
        WallMaterial.TimberGate => 600,
        WallMaterial.RammedEarth => 900,
        WallMaterial.Brick => 1200,
        WallMaterial.IronGate => 1500,
        WallMaterial.Stone => 2000,
        WallMaterial.BandedStone => 3000,
        _ => throw new ArgumentOutOfRangeException(nameof(m)),
    };

    /// <summary>Whether fire keeps burning the material after a fire hit.</summary>
    public static bool Burns(WallMaterial m) => m is WallMaterial.Palisade or WallMaterial.TimberGate;

    /// <summary>The weapon's damage per hit before the material's multiplier (per second for <see cref="SiegeWeapon.Burning"/>).</summary>
    public static double BaseDamage(SiegeWeapon w) => w switch
    {
        SiegeWeapon.Ladder or SiegeWeapon.SiegeTower => 0,
        SiegeWeapon.Ram => 120,
        SiegeWeapon.ElephantCharge => 60,
        SiegeWeapon.TractionTrebuchet => 180,
        SiegeWeapon.CounterweightTrebuchet => 300,
        SiegeWeapon.CatapultStone => 150,
        SiegeWeapon.FirePot => 40,
        SiegeWeapon.BallistaBolt => 40,
        SiegeWeapon.Cannon => 250,
        SiegeWeapon.AerialBomb => 350,
        SiegeWeapon.Burning => 20,
        _ => throw new ArgumentOutOfRangeException(nameof(w)),
    };

    // Rows: weapons from Ram on; columns: WallMaterial in declaration order.
    static readonly double[][] Table =
    [
        /* Ram                    */ [1.5, 2.0, 0.5, 0.75, 0.5, 0.25, 0],
        /* ElephantCharge         */ [1.0, 1.0, 0, 0, 0, 0, 0],
        /* TractionTrebuchet      */ [1.25, 1.0, 0.75, 1.0, 0.5, 0.5, 0.25],
        /* CounterweightTrebuchet */ [1.25, 1.0, 0.75, 1.0, 0.75, 1.0, 0.5],
        /* CatapultStone          */ [1.25, 1.0, 0.5, 0.75, 0.25, 0.25, 0],
        /* FirePot                */ [1.0, 1.0, 0, 0.1, 0, 0, 0],
        /* BallistaBolt           */ [0.75, 0.5, 0, 0, 0, 0, 0],
        /* Cannon                 */ [1.5, 1.5, 0.5, 1.25, 1.0, 1.0, 0.75],
        /* AerialBomb             */ [1.5, 1.5, 1.0, 1.25, 1.0, 1.0, 0.75],
        /* Burning                */ [1.0, 1.0, 0, 0, 0, 0, 0],
    ];

    /// <summary>How well the weapon works on the material: 0 cannot hurt it, 1 full damage, above 1 extra.</summary>
    public static double Multiplier(WallMaterial m, SiegeWeapon w) =>
        w is SiegeWeapon.Ladder or SiegeWeapon.SiegeTower ? 0 : Table[(int)w - (int)SiegeWeapon.Ram][(int)m];

    /// <summary>The damage one hit (one second, for burning) of <paramref name="w"/> does to <paramref name="m"/>.</summary>
    public static double Damage(WallMaterial m, SiegeWeapon w) => BaseDamage(w) * Multiplier(m, w);

    /// <summary>Whether the weapon can breach the material at all.</summary>
    public static bool CanBreach(WallMaterial m, SiegeWeapon w) => Damage(m, w) > 0;

    /// <summary>
    /// The share of the material's whole strength one hit takes, 0 to 1: what Meitou's building condition (1 whole, 0 ruin) loses.
    /// </summary>
    public static double Share(WallMaterial m, SiegeWeapon w) => Math.Min(1, Damage(m, w) / Strength(m));

    /// <summary>Hits from whole to breached; null when the weapon cannot breach the material.</summary>
    public static int? HitsToBreach(WallMaterial m, SiegeWeapon w)
    {
        double d = Damage(m, w);
        return d > 0 ? (int)Math.Ceiling(Strength(m) / d) : null;
    }

    /// <summary>Whether a hit sets a burnable material on fire.</summary>
    public static bool SetsFire(SiegeWeapon w) => w is SiegeWeapon.FirePot or SiegeWeapon.AerialBomb;

    /// <summary>Seconds a building burns after a fire hit (a new hit starts the count again).</summary>
    public const double BurnSeconds = 8;

    /// <summary>
    /// Kenshi units around the point of impact within which the weapon also hits other buildings, at half damage (0: only the nearest).
    /// </summary>
    public static double Splash(SiegeWeapon w) => w switch
    {
        SiegeWeapon.AerialBomb => 120,
        SiegeWeapon.Cannon or SiegeWeapon.CounterweightTrebuchet => 40,
        _ => 0,
    };

    /// <summary>
    /// The material of a building by its record id, following docs/genesis/NAMING.md's <c>aow_</c> ids (docs/mechanics/SIEGE.md "Which material a building is"). Any other record (Kenshi's
    /// own buildings) is <paramref name="fallback"/>; null means it cannot be damaged.
    /// </summary>
    public static WallMaterial? MaterialOf(string recordId, WallMaterial? fallback = WallMaterial.Stone)
    {
        string id = recordId.ToLowerInvariant();
        if (!id.StartsWith("aow_", StringComparison.Ordinal)) return fallback;

        foreach (var (prefix, material) in Prefixes)
            if (id.StartsWith(prefix, StringComparison.Ordinal)) return material;

        return id.StartsWith("aow_fig_", StringComparison.Ordinal) || id.StartsWith("aow_ammo_", StringComparison.Ordinal) ? null : WallMaterial.Palisade;
    }

    // Longest prefixes first where they overlap (aow_wall_palace before aow_wall_p...).
    static readonly (string Prefix, WallMaterial Material)[] Prefixes =
    [
        ("aow_wall_palisade", WallMaterial.Palisade),
        ("aow_wall_earth", WallMaterial.RammedEarth),
        ("aow_wall_brick", WallMaterial.Brick),
        ("aow_wall_stone", WallMaterial.Stone),
        ("aow_wall_banded", WallMaterial.BandedStone),
        ("aow_wall_palace", WallMaterial.BandedStone),
        ("aow_gate_iron", WallMaterial.IronGate),
        ("aow_gate_", WallMaterial.TimberGate),
        ("aow_tower_brick", WallMaterial.Brick),
        ("aow_tower_stone", WallMaterial.Stone),
        ("aow_castle_keep", WallMaterial.Stone),
        ("aow_castle_", WallMaterial.Brick),
        ("aow_palace_gate", WallMaterial.BandedStone),
        ("aow_pagoda", WallMaterial.Brick),
        ("aow_paifang", WallMaterial.Stone),
        ("aow_harbour", WallMaterial.Stone),
        ("aow_house_earth", WallMaterial.RammedEarth),
    ];

    /// <summary>
    /// The weapon a projectile stands for, by its <c>live ammo</c> mesh (file name or path): the <c>aow_ammo_*</c> meshes, and Kenshi's harpoon
    /// turret bolts as ballista bolts. Null for anything else (crossbow bolts do not hurt walls).
    /// </summary>
    public static SiegeWeapon? WeaponOfAmmo(string? mesh)
    {
        if (string.IsNullOrEmpty(mesh)) return null;
        string name = mesh.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..].ToLowerInvariant();

        if (name.StartsWith("aow_ammo_", StringComparison.Ordinal))
        {
            string kind = name["aow_ammo_".Length..];
            int dot = kind.IndexOf('.');
            if (dot >= 0) kind = kind[..dot];
            return kind switch
            {
                "stone" => SiegeWeapon.TractionTrebuchet,
                "stone_heavy" => SiegeWeapon.CounterweightTrebuchet,
                "stone_small" => SiegeWeapon.CatapultStone,
                "iron" => SiegeWeapon.Cannon,
                "bolt" => SiegeWeapon.BallistaBolt,
                "firepot" => SiegeWeapon.FirePot,
                "bomb" => SiegeWeapon.AerialBomb,
                _ => null,
            };
        }

        return name.Contains("harpoon", StringComparison.Ordinal) ? SiegeWeapon.BallistaBolt : null;
    }

    /// <summary>Every material, in declaration order.</summary>
    public static IReadOnlyList<WallMaterial> AllMaterials => Materials;
}

/// <summary>
/// Buildings on fire after a <see cref="Siege.SetsFire"/> hit, burning <see cref="Siege.BurnSeconds"/> while their material
/// <see cref="Siege.Burns"/>. Deterministic: buildings are kept and reported in key order.
/// </summary>
public sealed class Fires
{
    readonly SortedDictionary<string, (WallMaterial Material, double Left)> _burning = new(StringComparer.Ordinal);

    public int Count => _burning.Count;

    public bool IsBurning(string building) => _burning.ContainsKey(building);

    /// <summary>Sets a building on fire (or starts its count again). False when the material does not burn.</summary>
    public bool Ignite(string building, WallMaterial material)
    {
        if (!Siege.Burns(material)) return false;
        _burning[building] = (material, Siege.BurnSeconds);
        return true;
    }

    /// <summary>Puts a fire out (the building was ruined or stood up again).</summary>
    public void Douse(string building) => _burning.Remove(building);

    /// <summary>
    /// Burns for <paramref name="seconds"/>: the share of whole each burning building loses (see <see cref="Siege.Share"/>), in key order.
    /// Fires that run out are removed.
    /// </summary>
    public List<(string Building, double Share)> Advance(double seconds)
    {
        var losses = new List<(string, double)>();
        if (seconds <= 0 || _burning.Count == 0) return losses;

        foreach (string key in _burning.Keys.ToArray())
        {
            var (material, left) = _burning[key];
            double burnt = Math.Min(seconds, left);
            losses.Add((key, Siege.Damage(material, SiegeWeapon.Burning) * burnt / Siege.Strength(material)));
            if (left - burnt <= 0) _burning.Remove(key);
            else _burning[key] = (material, left - burnt);
        }

        return losses;
    }

    /// <summary>The fires as hash parts (building key order).</summary>
    public IEnumerable<(string Building, double Left)> Entries() => _burning.Select(kv => (kv.Key, kv.Value.Left));
}
