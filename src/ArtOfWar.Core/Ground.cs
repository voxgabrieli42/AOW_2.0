namespace ArtOfWar.Core;

/// <summary>
/// What the ground does to a battle (strategic-server/src/ground.js). Plains change nothing; elsewhere the ground decides how much beasts
/// are worth, how men die, how quickly they lose heart, whether strangers wilt in the heat and how many wounded live. The holder's advantage
/// of hills and mountains is already the place's defense (<see cref="WorldGen.Terrains"/>); it is not counted twice.
/// </summary>
/// <param name="Beasts">Worth of a charge of beasts.</param>
/// <param name="Fear">Panic.</param>
/// <param name="Heat">Morale lost a day by those who do not hold the place.</param>
/// <param name="Wounds">Wounded dying on the road.</param>
/// <param name="Fire">Worth of fire arrows.</param>
/// <param name="Mix">Change to the causes of death, in the order ground.js lists them.</param>
/// <param name="Lost">More change to the causes of death, for those who do not hold the place.</param>
public sealed record Ground(
    string Name,
    double Beasts,
    double Fear,
    double Heat,
    double Wounds,
    double Fire,
    IReadOnlyList<KeyValuePair<string, double>> Mix,
    IReadOnlyList<KeyValuePair<string, double>> Lost)
{
    public static readonly Ground Plains = new("plains", 1, 1, 0, 1, 1, [], []);
    public static readonly Ground Forest = new("forest", 0.6, 1.25, 0, 1, 1.8, [new("arrow", -0.1), new("cut", 0.1)], []);
    public static readonly Ground Hills = new("hills", 0.8, 1, 0, 1, 1, [new("fall", 0.05)], [new("fall", 0.03)]);
    public static readonly Ground Swamp = new("swamp", 0.4, 1.15, 0, 1.3, 0.5, [new("cut", -0.05)], [new("drowned", 0.15)]);
    public static readonly Ground Mountain = new("mountain", 0.5, 1, 0, 1.2, 1, [new("fall", 0.1)], [new("fall", 0.05)]);
    public static readonly Ground Desert = new("desert", 0.9, 1, 1, 1.6, 1, [], []);

    /// <summary>
    /// The table in ground.js's order.
    /// </summary>
    public static readonly IReadOnlyList<Ground> All = [Plains, Forest, Hills, Swamp, Mountain, Desert];

    /// <summary>
    /// <c>groundOf</c>: the ground of a terrain, plains for an unknown or missing one.
    /// </summary>
    public static Ground Of(string? terrain) => terrain switch
    {
        "forest" => Forest,
        "hills" => Hills,
        "swamp" => Swamp,
        "mountain" => Mountain,
        "desert" => Desert,
        _ => Plains,
    };

    public static Ground Of(Site? site) => Of(site?.Terrain);
}
