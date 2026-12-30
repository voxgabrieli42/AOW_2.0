namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// The words of the command and court pages for the server's keys (client/rekenshi/battlemap/src/words.hpp).
/// </summary>
static class Words
{
    public sealed record Term(string Key, string Name, string More = "");

    public static readonly Term[] Offices =
    [
        new("chancellor", "Counsellor-in-chief", "Holds the realm together, and rules while the emperor cannot."),
        new("palace_secretary", "Palace Secretariat", "Drafts the edicts. Without it they take much longer."),
        new("chancellery", "Chancellery", "Reviews the edicts and sends back the harmful ones."),
        new("imperial_secretary", "Imperial Secretariat", "Carries the edicts out, and makes building cheaper."),
        new("censor", "Censorate", "Finds bribes, corruption and plots."),
        new("field_commander", "High Field Commander", "Goes from army to army to take command."),
        new("cavalry_general", "General of Cavalry", "Takes command of an army and makes it march faster."),
        new("treasurer", "Chamberlain of the National Treasury", "Collects the taxes and oversees the colonies."),
        new("guard_chamberlain", "Chamberlain of the Palace Guard", "Commands the capital army."),
        new("justice_chamberlain", "Chamberlain of Justice", "Enforces the law."),
        new("envoy_chamberlain", "Chamberlain of Dependencies", "Deals with other nations, bandits and barbarians."),
    ];

    public static readonly Term[] Edicts =
    [
        new("proclamation", "Proclamation", "Your own words, read to the whole realm."),
        new("tax_relief", "Tax relief", "Less income for a season; the people are grateful."),
        new("heavy_tax", "Heavy tax", "More income; unity suffers."),
        new("war_levy", "Levy for war", "Garrisons fill much faster; unity suffers a little."),
        new("austerity", "Austerity", "Officials earn less, and like you less."),
        new("open_granaries", "Open the granaries", "Grain for everyone: unity rises at once."),
        new("amnesty", "Amnesty", "The prisons open. The law is respected less."),
        new("public_works", "Public works", "Building is cheaper for a season."),
        new("condemn", "Condemnation", "Denounce another nation. Send it abroad to shame them."),
    ];

    public static readonly Term[] UnitOrders =
    [
        new("line", "Line", "Fight in line: no bonus, no risk."), new("assault", "Assault", "Hits harder and loses more."),
        new("hold", "Hold", "Defends well and hardly attacks."), new("flank", "Flank", "Very strong while others hold the enemy in front."),
        new("skirmish", "Skirmish", "Fewer losses, a little more of everything."), new("forage", "Forage", "Finds food for the army; bad in a fight."),
        new("reserve", "Reserve", "Rests and lifts morale."), new("sabotage", "Sabotage", "Special forces weaken walls and forts."),
    ];

    /// <summary>The war table's pieces: their name, and the character that stands on them.</summary>
    public static readonly Term[] Pieces =
    [
        new("squad", "Squad", "兵"), new("vehicle", "Vehicle", "車"), new("camp", "Camp", "營"), new("fort", "Fort", "壘"), new("city", "City", "城"), new("bridge", "Bridge", "橋"),
        new("road", "Road", "路"), new("march", "March", "行"), new("front", "Front", "陣"), new("occupation", "Occupied land", "占"),
    ];

    static readonly Dictionary<string, string> Others = new()
    {
        ["war_party"] = "War party", ["loyalist"] = "Loyalists", ["reform"] = "Reformers", ["taxes"] = "Taxes", ["garrisons"] = "Garrisons", ["officials"] = "Pay of officials",
        ["estates"] = "Estates of princes", ["draft"] = "being drafted", ["review"] = "under review", ["done"] = "over", ["sent back"] = "sent back by the Chancellery", ["convoy"] = "Supplies",
        ["idle"] = "in camp", ["march"] = "marching", ["attack"] = "attacking", ["siege"] = "besieging", ["raid"] = "raiding", ["return"] = "going home",
    };

    public static string Of(Term[] list, string key) => list.FirstOrDefault(t => t.Key == key)?.Name ?? Name(key);

    public static string More(Term[] list, string key) => list.FirstOrDefault(t => t.Key == key)?.More ?? "";

    /// <summary>A key as somebody would say it: <c>war_party</c>, War party.</summary>
    public static string Name(string key)
    {
        if (Others.TryGetValue(key, out string? known)) return known;
        string said = key.Replace('_', ' ');
        return said.Length == 0 ? "" : char.ToUpperInvariant(said[0]) + said[1..];
    }
}
