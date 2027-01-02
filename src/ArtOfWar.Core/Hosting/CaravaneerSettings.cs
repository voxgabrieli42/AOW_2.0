using System.Globalization;

namespace ArtOfWar.Core.Hosting;

/// <summary>
/// The Red Caravaneer as a person of the game's world (docs/mechanics/TRADE.md "In the world"): what he is made from and how he deals. Every list names
/// records of the game by name or id, the first one found counts.
/// </summary>
public sealed record CaravaneerSettings
{
    /// <summary>Whether he walks the world; without him his records are made all the same, so that a save that knows them stays whole.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>His name, and his squad's.</summary>
    public string Name { get; init; } = "Red Caravaneer";
    public string Squad { get; init; } = "Crimson Caravan";

    /// <summary>The colours of his clothes, RRGGBB: the cloth and its trim.</summary>
    public string Cloth { get; init; } = "E22222";
    public string Trim { get; init; } = "8E1212";

    /// <summary>The CHARACTERs he may be a copy of (a hiver who trades), and the RACEs he is of when none of a hive is found.</summary>
    public IReadOnlyList<string> Likeness { get; init; } = ["Hive Trader", "Hive Caravan Boss"];
    public IReadOnlyList<string> Races { get; init; } = ["Hive Prince", "Hive Worker Drone", "Hive Soldier Drone"];

    /// <summary>The wandering traders' SQUAD_TEMPLATEs his own may be a copy of, and the FACTIONs he may belong to.</summary>
    public IReadOnlyList<string> Caravans { get; init; } = ["Hive Caravan", "Caravan"];
    public IReadOnlyList<string> Factions { get; init; } = ["Traders Guild"];

    /// <summary>The ARMOURs to dye red for him, at most one for each part of the body.</summary>
    public IReadOnlyList<string> Clothes { get; init; } = ["Dustcoat", "Turban", "Tagelmust", "Samurai Clothpants", "Turtleneck", "Wooden Sandals"];

    /// <summary>The least level of his fighting skills and strength.</summary>
    public int Skill { get; init; } = 60;

    /// <summary>Days of the game until he is back after he was killed.</summary>
    public double DaysAway { get; init; } = 3;

    /// <summary>Seconds of the game between two deals with the people around him; 0, he deals with players only.</summary>
    public double DealEvery { get; init; } = 45;

    /// <summary>A colour of these settings as the game keeps one: 24 bits, red first.</summary>
    public static int Rgb(string colour) => int.Parse(colour, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

    internal void Check(Action<bool, string> need)
    {
        static bool Colour(string? c) => c is { Length: 6 } && c.All(char.IsAsciiHexDigit);
        need(!string.IsNullOrWhiteSpace(Name) && Name.Length <= 60 && !string.IsNullOrWhiteSpace(Squad) && Squad.Length <= 60, "caravaneer.name and caravaneer.squad must be 1 to 60 characters");
        need(Colour(Cloth) && Colour(Trim), "caravaneer.cloth and caravaneer.trim must be colours, RRGGBB");
        foreach (var (key, list) in new[] { ("likeness", Likeness), ("races", Races), ("caravans", Caravans), ("factions", Factions), ("clothes", Clothes) })
            need(list is not null && list.All(n => !string.IsNullOrWhiteSpace(n)), $"caravaneer.{key} must be a list of names or ids");
        need(Skill is >= 1 and <= 100, "caravaneer.skill must be 1 to 100");
        need(double.IsFinite(DaysAway) && DaysAway is >= 0 and <= 1000, "caravaneer.daysAway must be 0 to 1000");
        need(double.IsFinite(DealEvery) && DealEvery is >= 0 and <= 86400, "caravaneer.dealEvery must be 0 to 86400 seconds");
    }
}
