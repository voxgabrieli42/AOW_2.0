using System.Globalization;

namespace ArtOfWar.Strategic;

/// <summary>
/// How factionName names a faction (names.js): its archetype and terrain, and where it came from: "start", "band" (a homeless band founded it),
/// "secession" or "successor".
/// </summary>
public sealed record FactionNameOptions(
    string? Archetype = null,
    string? Terrain = null,
    string Origin = "start",
    string? ParentName = null,
    string? Direction = null,
    string? Leader = null);

/// <summary>
/// Lore-flavoured names (strategic-server/src/names.js), drawing from the generator in the same order as the original.
/// </summary>
public static class Names
{
    static readonly string[] SylA = ["Kar", "Vesh", "Tor", "Mal", "Dun", "Sar", "Brek", "Ol", "Zan", "Hol", "Ren", "Gar", "Ith", "Nor", "Quel", "Ash", "Mer", "Skar", "Bel", "Dra"];
    static readonly string[] SylB = ["ath", "iri", "ond", "eka", "um", "ara", "osh", "ek", "ia", "or", "enn", "ul", "ak", "ibel"];
    static readonly string[] First = ["Ghast", "Orren", "Vael", "Brannoch", "Sirek", "Tamsin", "Jorund", "Keth", "Maro", "Ysolde", "Draven", "Pell", "Hesk", "Ulwen", "Corvane", "Nissa"];
    static readonly string[] Last = ["Redhand", "Dustborn", "Ironwell", "Saltcrow", "Blackglass", "Marrow", "Ashgrave", "Sunscar", "Hollowbone", "Thornwick"];

    static readonly Dictionary<string, (string[] Pre, string[] Post)> TerrainWords = new()
    {
        ["desert"] = (["Dust", "Sand", "Glass", "Dune", "Sun"], ["well", "wash", "reach", "flats"]),
        ["plains"] = (["Ash", "Gold", "Wind", "Grass", "Long"], ["field", "mere", "march", "ford"]),
        ["forest"] = (["Briar", "Thorn", "Moss", "Hollow", "Gloom"], ["wood", "glade", "holt", "brake"]),
        ["hills"] = (["Stone", "Rook", "Cairn", "Ridge", "Barrow"], ["hold", "down", "crest", "rise"]),
        ["swamp"] = (["Fen", "Mire", "Rot", "Bog", "Gnat"], ["moor", "sink", "wallow", "reed"]),
        ["mountain"] = (["Iron", "Peak", "Crag", "Anvil", "Frost"], ["spire", "gate", "pass", "tooth"]),
    };

    static readonly string[] WarbandAdj = ["Crimson", "Iron", "Hungry", "Bleak", "Black", "Pale", "Rusted", "Howling", "Scarred", "Broken"];
    static readonly string[] WarbandNoun = ["Reavers", "Hounds", "Banner", "Legion", "Wolves", "Vanguard", "Blades", "Marauders", "Cinders", "Talons"];
    static readonly Func<string, string>[] BuilderForms = [p => $"{p} Concord", p => $"Free Cities of {p}", p => $"The {p} Compact", p => $"Stonewrights of {p}", p => $"{p} Assembly"];
    static readonly Func<string, string>[] OppForms = [p => $"The {p} Ledger", p => $"{p} Brokers", p => $"Merchants' Pact of {p}", p => $"The {p} Syndicate", p => $"Silent Hand of {p}"];
    static readonly Func<string, string>[] GangForms = [l => $"{l}'s Crew", l => $"{l}'s Wanderers", l => $"The {l} Band", l => $"{l}'s Remnant"];
    static readonly string[] Suffixes = ["the Reborn", "Ascendant", "of the Ashes", "Reclaimed", "the Second", "the Third", "Unbroken", "the Younger"];

    /// <summary>
    /// A site name: half the time terrain words, else two syllables. An unknown or missing terrain uses the plains words.
    /// </summary>
    public static string PlaceName(Rng rng, string? terrain = "plains")
    {
        var t = terrain is not null && TerrainWords.TryGetValue(terrain, out var words) ? words : TerrainWords["plains"];
        if (rng.Chance(0.5)) return rng.Pick(t.Pre) + rng.Pick(t.Post);
        return rng.Pick(SylA) + rng.Pick(SylB);
    }

    public static string LeaderName(Rng rng, string? archetype)
    {
        string title = archetype == "warmonger" ? rng.Pick(["Warlord", "Reaver-King", "Blade-Mother"])
            : archetype == "builder" ? rng.Pick(["Steward", "Archon", "High Mason"])
            : rng.Pick(["Broker", "Factor", "Ledger-Master"]);
        return $"{title} {rng.Pick(First)} {rng.Pick(Last)}";
    }

    /// <summary>
    /// A faction name not in <see cref="World.UsedNames"/>, which it then joins. Forty tries by origin and archetype, then an old warband name
    /// revived with a suffix, then "of Age n".
    /// </summary>
    public static string FactionName(World w, FactionNameOptions o)
    {
        var rng = w.Rng;
        for (int i = 0; i < 40; i++)
        {
            string place = PlaceName(rng, o.Terrain ?? "plains");
            string n = Candidate(rng, o, place);
            if (Claim(w, n)) return n;
        }

        return Revived(w);
    }

    /// <summary>
    /// "Northern Eastern"-style direction from one point to another, or "Outer" when they coincide.
    /// </summary>
    public static string Compass(double fromX, double fromY, double toX, double toY)
    {
        double dx = toX - fromX, dy = toY - fromY;
        string ns = Math.Abs(dy) > Math.Abs(dx) * 0.5 ? (dy < 0 ? "Northern" : "Southern") : "";
        string ew = Math.Abs(dx) > Math.Abs(dy) * 0.5 ? (dx < 0 ? "Western" : "Eastern") : "";
        string s = ns + (ns.Length > 0 && ew.Length > 0 ? " " : "") + ew;
        return s.Length > 0 ? s : "Outer";
    }

    /// <summary>
    /// A plain person's name, for faction members.
    /// </summary>
    public static string PersonName(Rng rng) => $"{rng.Pick(First)} {rng.Pick(Last)}";

    static string Candidate(Rng rng, FactionNameOptions o, string place)
    {
        if (o.Origin == "band")
        {
            string full = string.IsNullOrEmpty(o.Leader) ? rng.Pick(First) : o.Leader;
            return rng.Pick(GangForms)(full.Split(' ')[^1]);
        }
        if (o.Origin == "secession" && !string.IsNullOrEmpty(o.ParentName))
            return rng.Pick([$"Free {place}", $"{place} Secessionists", $"The {place} Revolt", $"{o.ParentName} Dissidents", $"New {place}"]);
        if (o.Origin == "successor" && !string.IsNullOrEmpty(o.ParentName))
        {
            string prefix = string.IsNullOrEmpty(o.Direction) ? "" : o.Direction + " ";
            return rng.Pick([$"{prefix}{o.ParentName}", $"{o.ParentName} Remnant", $"{place} Heirs", $"The Fallen {o.ParentName}"]);
        }
        if (o.Archetype == "warmonger")
        {
            string adj = rng.Pick(WarbandAdj), noun = rng.Pick(WarbandNoun);
            return $"{adj} {noun}" + (rng.Chance(0.4) ? $" of {place}" : "");
        }
        return o.Archetype == "builder" ? rng.Pick(BuilderForms)(place) : rng.Pick(OppForms)(place);
    }

    static string Revived(World w)
    {
        string adj = w.Rng.Pick(WarbandAdj), noun = w.Rng.Pick(WarbandNoun);
        string baseName = $"{adj} {noun}";
        foreach (var suffix in Suffixes)
        {
            string n = $"{baseName} {suffix}";
            if (Claim(w, n)) return n;
        }

        string last = $"{baseName} of Age {w.NextFactionId.ToString(CultureInfo.InvariantCulture)}";
        w.UsedNames.Add(last);
        return last;
    }

    static bool Claim(World w, string name)
    {
        if (w.UsedNames.Has(name)) return false;

        w.UsedNames.Add(name);
        return true;
    }
}
