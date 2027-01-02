using ArtOfWar.Core.Hosting;
using Meitou.Data;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The Red Caravaneer's records (docs/mechanics/TRADE.md "In the world"), made from the game's own when it loads: the red, clothes dyed in it, the hiver who
/// wears them, and the caravan he leads. The records he is made from are looked for by the names in the settings, then by what they are, since
/// game data differs from install to install.
/// </summary>
public static class CaravaneerData
{
    public const string ColourId = "aow_crimson", CharacterId = "aow_red_caravaneer", SquadId = "aow_crimson_caravan";

    /// <summary>What a record's <c>signal func</c> says of a job that is the wandering trader's.</summary>
    const int WanderingTrader = 16;

    /// <summary>The parts of the body he may wear red on, in the game's order.</summary>
    static readonly AttachSlot[] Slots = [AttachSlot.Shirt, AttachSlot.Hat, AttachSlot.Boots, AttachSlot.Body, AttachSlot.Legs];

    static readonly string[] Members = ["squad", "squad2", "choosefrom list"];

    /// <summary>
    /// The new records, in the order they are to be added; none when the game has no hive race or no wandering trader to make him from
    /// (<paramref name="logError"/> says so).
    /// </summary>
    public static List<FcsRecord> Make(GameDatabase db, CaravaneerSettings settings, Action<string> log, Action<string> logError)
    {
        var made = new List<FcsRecord>();
        if (db.Find(SquadId) is not null) return made; // a data mod made the real one

        var caravan = Pick(db, settings.Caravans, FcsRecordType.SquadTemplate, r => Wanders(db, r))
            ?? db.OfTypeInGameOrder(FcsRecordType.SquadTemplate).Where(r => Wanders(db, r)).OrderByDescending(r => Leader(db, r) is { } l && IsHiver(db, l)).FirstOrDefault();
        if (caravan is null)
        {
            logError("no Red Caravaneer: the game has no squad of wandering traders to make his caravan from (caravaneer.caravans)");
            return made;
        }

        var likeness = Pick(db, settings.Likeness, FcsRecordType.Character, r => IsHiver(db, r))
            ?? db.OfTypeInGameOrder(FcsRecordType.SquadTemplate).Where(s => s.GetReferences("vendors").Count > 0).Select(s => Leader(db, s)).FirstOrDefault(l => l is not null && IsHiver(db, l));
        bool hiver = likeness is not null;
        likeness ??= Leader(db, caravan);
        var race = hiver ? RaceOf(db, likeness!)
            : Pick(db, settings.Races, FcsRecordType.Race, _ => true) ?? db.OfTypeInGameOrder(FcsRecordType.Race).FirstOrDefault(IsHive);
        if (likeness is null || race is null)
        {
            logError("no Red Caravaneer: the game has no hive race, or its wandering traders have no leader (caravaneer.races, caravaneer.likeness)");
            return made;
        }

        FcsRecord New(string id, FcsRecordType type, string name)
        {
            var record = new FcsRecord { StringId = id, RecordType = type, Name = name };
            made.Add(record);
            return record;
        }

        var red = New(ColourId, FcsRecordType.ColorData, "Crimson Caravan red");
        red.Ints["color 1"] = CaravaneerSettings.Rgb(settings.Cloth);
        red.Ints["color 2"] = CaravaneerSettings.Rgb(settings.Trim);
        List<FcsReference> dyed = [new(ColourId, 0, 0, 0)];

        // His clothes: copies, so that nobody else's turn red.
        var clothes = new List<FcsReference>();
        var worn = new List<string>();
        foreach (var slot in Slots)
        {
            if (CharacterGenerator.RaceCloses(race, slot) || Garment(db, settings, likeness, race, slot) is not { } garment) continue;

            var item = New($"aow_crimson_{slot.ToString().ToLowerInvariant()}", FcsRecordType.Armour, $"Crimson {garment.Name}");
            Copy(garment, item);
            item.Bools["dont colorise"] = false;
            item.References["color"] = dyed;
            item.References["material"] = [.. garment.GetReferences("material").Where(m => Dyes(db, m)).Select(Copy)];
            clothes.Add(new FcsReference(item.StringId, 1, 100, 0));
            worn.Add(garment.Name);
        }
        if (clothes.Count == 0) logError("the Red Caravaneer has no red clothes: no clothing of the game that his race can wear takes a dye (caravaneer.clothes)");

        var he = New(CharacterId, FcsRecordType.Character, settings.Name);
        Copy(likeness, he);
        he.Bools["is trader"] = true;
        he.Bools["unique"] = false;
        he.References["color"] = dyed;
        foreach (string skill in (string[])["combat stats", "strength"]) he.Ints[skill] = Math.Max(settings.Skill, likeness.GetInt(skill));
        he.References["stats"] = []; // a list of its own would win over the levels above
        // What he wore on a part that has its red piece goes; the rest he keeps, dyed red where it takes a dye.
        var covered = Slots.Where(s => clothes.Any(c => c.TargetStringId.EndsWith("_" + s.ToString().ToLowerInvariant(), StringComparison.Ordinal))).ToHashSet();
        he.References["clothing"] = [.. clothes, .. likeness.GetReferences("clothing").Where(c => db.Find(c.TargetStringId) is { } a && !covered.Contains(SlotOf(a))).Select(Copy)];
        if (!hiver)
        {
            he.References["race"] = [new FcsReference(race.StringId, 100, 0, 0)];
            he.Filenames["body"] = ""; // the likeness's own body is another race's
        }

        var squad = New(SquadId, FcsRecordType.SquadTemplate, settings.Squad);
        Copy(caravan, squad);
        squad.Bools["is trader"] = true; // the game's Caravan has goods to sell but is not marked so, and is never stocked
        squad.References["leader"] = [new FcsReference(CharacterId, 1, 1, 0)];
        // His people wear his colour wherever their clothes have none of their own.
        var people = new Dictionary<string, string>();
        foreach (string list in Members)
        {
            var copies = new List<FcsReference>();
            foreach (var who in caravan.GetReferences(list))
            {
                if (db.Find(who.TargetStringId) is not { Type: FcsRecordType.Character } person)
                {
                    copies.Add(Copy(who));
                    continue;
                }
                if (!people.TryGetValue(person.StringId, out string? id))
                {
                    id = people[person.StringId] = $"aow_crimson_hand_{people.Count + 1}";
                    var hand = New(id, FcsRecordType.Character, person.Name);
                    Copy(person, hand);
                    hand.References["color"] = dyed;
                }
                copies.Add(new FcsReference(id, who.Values.Value0, who.Values.Value1, who.Values.Value2));
            }
            if (copies.Count > 0) squad.References[list] = copies;
        }
        var faction = Pick(db, settings.Factions, FcsRecordType.Faction, _ => true);
        if (faction is not null) squad.References["faction"] = [new FcsReference(faction.StringId, 0, 0, 0)];

        log($"{settings.Name}: made from {likeness} ({race.Name}), in red {(worn.Count > 0 ? string.Join(", ", worn) : "nothing")}; {settings.Squad} from {caravan}, of {faction?.Name ?? "that squad's faction"}");
        return made;
    }

    /// <summary>
    /// What he wears on a part of the body: one of the settings' that takes a dye, else what his likeness wears there, else the first piece of the
    /// game's that does, those the game itself dyes first.
    /// </summary>
    static GameRecord? Garment(GameDatabase db, CaravaneerSettings settings, GameRecord likeness, GameRecord race, AttachSlot slot)
    {
        bool Fits(GameRecord a) => a.Type == FcsRecordType.Armour && SlotOf(a) == slot && !a.GetBool("is locked") && !a.GetBool("unique")
            && a.GetReferences("material").Any(m => Dyes(db, m)) && RaceLimiter.Allows(a, race);

        return Pick(db, settings.Clothes, FcsRecordType.Armour, Fits)
            ?? likeness.GetReferences("clothing").Select(c => db.Find(c.TargetStringId)).FirstOrDefault(a => a is not null && Fits(a))
            ?? db.OfTypeInGameOrder(FcsRecordType.Armour).Where(Fits).OrderBy(ItemColours.HasDontColorise).FirstOrDefault();
    }

    static AttachSlot SlotOf(GameRecord armour) => (AttachSlot)armour.GetInt("slot", (int)AttachSlot.Body);

    /// <summary>Whether a material shows a dye: only one with a colour map does.</summary>
    static bool Dyes(GameDatabase db, GameReference material) => db.Find(material.TargetStringId)?.GetPath("color map") is { Length: > 0 };

    static bool Wanders(GameDatabase db, GameRecord squad) => squad.GetReferences("vendors").Count > 0 && Leader(db, squad) is not null
        && squad.GetReferences("AI packages").Any(p => db.Find(p.TargetStringId)?.GetInt("signal func") == WanderingTrader);

    static GameRecord? Leader(GameDatabase db, GameRecord squad) =>
        squad.GetReferences("leader") is [var first, ..] && db.Find(first.TargetStringId) is { Type: FcsRecordType.Character } leader ? leader : null;

    static bool IsHive(GameRecord race) => race.BaseName.Contains("hive", StringComparison.OrdinalIgnoreCase);

    static GameRecord? RaceOf(GameDatabase db, GameRecord character) =>
        character.GetReferences("race") is [var first, ..] ? db.Find(first.TargetStringId) : null;

    /// <summary>Whether every race the record may be made of is a hive's.</summary>
    static bool IsHiver(GameDatabase db, GameRecord character) =>
        character.GetReferences("race") is { Count: > 0 } races && races.All(r => db.Find(r.TargetStringId) is { } race && IsHive(race));

    static GameRecord? Pick(GameDatabase db, IReadOnlyList<string> names, FcsRecordType type, Func<GameRecord, bool> fits)
    {
        foreach (string name in names)
        {
            if (db.Find(name) is { } byId && byId.Type == type && fits(byId)) return byId;
            if (db.OfTypeInGameOrder(type).FirstOrDefault(r => string.Equals(r.BaseName, name, StringComparison.OrdinalIgnoreCase) && fits(r)) is { } byName) return byName;
        }
        return null;
    }

    static FcsReference Copy(GameReference r) => new(r.TargetStringId, r.Values.Value0, r.Values.Value1, r.Values.Value2);

    static void Copy(GameRecord from, FcsRecord to)
    {
        foreach (var (k, v) in from.Bools) to.Bools[k] = v;
        foreach (var (k, v) in from.Floats) to.Floats[k] = v;
        foreach (var (k, v) in from.Ints) to.Ints[k] = v;
        foreach (var (k, v) in from.Vector3S) to.Vector3S[k] = v;
        foreach (var (k, v) in from.Vector4S) to.Vector4S[k] = v;
        foreach (var (k, v) in from.Strings) to.Strings[k] = v;
        foreach (var (k, v) in from.Filenames) to.Filenames[k] = v;
        foreach (string list in from.ReferenceLists) to.References[list] = [.. from.GetReferences(list).Select(Copy)];
    }
}
