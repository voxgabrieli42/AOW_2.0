// Horses in the game data (the data phase). config/horses.json says what to make: the horse race and animal (copies of a vanilla mount, drawn with
// the pipeline's stand-in horse), its barding, a wild herd that roams the biomes where cattle already graze, horses in the livestock caravans'
// strings, and a horse traders' squad that roams with the caravans and keeps a stable in the towns named. Every record keeps its id when the real
// art replaces the stand-in, so saves keep their horses. Meitou surfaces: "Data phase" (MeitouClient docs/modding.md), SQUAD_TEMPLATE "animals"
// (docs/game/factions-squads-towns.md), BIOME_GROUP "homeless spawns", "Buying animals" (docs/game/animals.md).
using System.Text.Json;
using System.Text.Json.Serialization;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// One record config/horses.json makes as a copy of a vanilla one.
/// </summary>
public sealed record HorseRecord
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>
    /// Names (or ids) of the record to copy, first found wins.
    /// </summary>
    public List<string> Template { get; init; } = [];

    public Dictionary<string, string> Files { get; init; } = [];
    public Dictionary<string, float> Floats { get; init; } = [];

    /// <summary>
    /// Reference lists emptied on the copy (a bull's fur would not fit the horse's skeleton).
    /// </summary>
    public List<string> ClearReferences { get; init; } = [];
}

/// <summary>
/// Where horses appear: a count range per squad and the age base (percent; each horse adds a random share of the squad's age spread).
/// </summary>
public sealed record HorseGroup
{
    public int Min { get; init; } = 1;
    public int Max { get; init; } = 3;
    public int AgeBase { get; init; } = 30;
}

/// <summary>
/// The wild herd: a squad template of horses only, added to biomes' roaming spawns.
/// </summary>
public sealed record HorseHerd
{
    public string Id { get; init; } = "aow_wild_horse_herd";
    public string Name { get; init; } = "Wild Horses";
    public HorseGroup Horses { get; init; } = new() { Min = 3, Max = 7, AgeBase = 10 };
    public float AgeRandom { get; init; } = 1.2f;

    /// <summary>
    /// The herd's share of a biome's spawn weights, against the average entry there.
    /// </summary>
    public float WeightShare { get; init; } = 0.6f;

    /// <summary>
    /// Biome group names (any case) that get the herd, besides those found by <see cref="BesideAnimals"/>.
    /// </summary>
    public List<string> Biomes { get; init; } = [];

    /// <summary>
    /// A biome whose roaming spawns already hold a squad with one of these animals (name contains, any case) gets the herd: where cattle graze,
    /// horses roam.
    /// </summary>
    public List<string> BesideAnimals { get; init; } = [];
}

/// <summary>
/// Livestock caravans: existing squads that get horses in their animal strings (sold through their trader's "Buying animals" window).
/// </summary>
public sealed record HorseTraders
{
    public List<string> AddTo { get; init; } = [];
    public HorseGroup Horses { get; init; } = new();
}

/// <summary>
/// The horse traders: a copy of a livestock caravan with a string of horses, roaming where that caravan roams and kept as a stable in the towns
/// named.
/// </summary>
public sealed record HorseStable
{
    public string Id { get; init; } = "aow_horse_traders";
    public string Name { get; init; } = "Horse Traders";
    public List<string> Template { get; init; } = [];
    public HorseGroup Horses { get; init; } = new() { Min = 3, Max = 6, AgeBase = 30 };
    public float AgeRandom { get; init; } = 0.9f;

    /// <summary>
    /// Town names (any case) that keep the horse traders as residents: the stables.
    /// </summary>
    public List<string> Towns { get; init; } = [];
}

/// <summary>
/// config/horses.json.
/// </summary>
public sealed record HorseConfig
{
    public HorseRecord Race { get; init; } = new();
    public HorseRecord Animal { get; init; } = new();
    public HorseRecord Barding { get; init; } = new();
    public HorseHerd Herd { get; init; } = new();
    public HorseTraders Traders { get; init; } = new();
    public HorseStable Stable { get; init; } = new();
    public HorseTuning Tuning { get; init; } = new();

    /// <summary>
    /// Wildlife's faction, which the herd belongs to.
    /// </summary>
    public string WildFaction { get; init; } = "3943-gamedata.base";

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static HorseConfig Load(string path, Action<string>? log = null)
    {
        if (!File.Exists(path)) return new();
        try
        {
            return JsonSerializer.Deserialize<HorseConfig>(File.ReadAllText(path), Json) ?? new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"horses {Path.GetFileName(path)} not read ({e.Message}); horses use the defaults and no horse records are made");
            return new() { Race = new() };
        }
    }

    /// <summary>
    /// Whether a race name is a horse's (the race this file makes).
    /// </summary>
    public bool IsHorseRace(string? raceName) =>
        !string.IsNullOrEmpty(raceName) && Race.Name.Length > 0 && string.Equals(raceName, Race.Name, StringComparison.OrdinalIgnoreCase);

    #region Data phase

    /// <summary>
    /// Adds the horse records and spreads horses through the world's spawns (the data phase).
    /// </summary>
    public void AddTo(ModDataContext data)
    {
        if (Race.Id.Length == 0 || Animal.Id.Length == 0)
        {
            data.Log("horses: no race or animal id in horses.json, no horses made");
            return;
        }

        var race = Make(data, Race, FcsRecordType.Race);
        var barding = Barding.Id.Length > 0 ? Make(data, Barding, FcsRecordType.Container) : null;
        var animal = Make(data, Animal, FcsRecordType.AnimalCharacter);
        if (animal is not null)
        {
            animal.References["race"] = [new FcsReference(Race.Id, 0, 0, 0)];
            animal.References["backpack"] = barding is not null || data.Data.Find(Barding.Id) is not null ? [new FcsReference(Barding.Id, 0, 0, 0)] : [];
        }
        if (race is null && data.Data.Find(Race.Id) is null)
        {
            data.LogError($"horses: no {Race.Id} race (no template found), no horses spawn");
            return;
        }

        MakeHerd(data);
        AddToTraders(data);
        MakeStable(data);
    }

    /// <summary>
    /// A copy of the first template found, under the record's id, with its files and floats laid over; null when the id exists already (a data
    /// mod made the real one) or nothing could be copied.
    /// </summary>
    static FcsRecord? Make(ModDataContext data, HorseRecord spec, FcsRecordType type)
    {
        if (data.Data.Find(spec.Id) is not null)
        {
            data.Log($"horses: {spec.Id} already in the game data, left as it is");
            return null;
        }
        var template = Pick(data, spec.Template, type);
        if (template is null)
        {
            data.Log($"horses: no template for {spec.Id} ({string.Join(", ", spec.Template)}), not made");
            return null;
        }

        var record = data.Add(spec.Id, type, spec.Name.Length > 0 ? spec.Name : template.BaseName);
        Copy(template, record);
        foreach (string list in spec.ClearReferences) record.References[list] = [];
        if (spec.Description.Length > 0) record.Strings["description"] = spec.Description;
        foreach (var (key, path) in spec.Files) record.Filenames[key] = path;
        foreach (var (key, value) in spec.Floats) record.Floats[key] = value;
        data.Log($"horses: {spec.Id} \"{record.Name}\" made from {template}");
        return record;
    }

    void MakeHerd(ModDataContext data)
    {
        if (Herd.Id.Length == 0 || data.Data.Find(Herd.Id) is not null) return;

        var herd = data.Add(Herd.Id, FcsRecordType.SquadTemplate, Herd.Name);
        herd.References["faction"] = [new FcsReference(WildFaction, 0, 0, 0)];
        herd.References["animals"] = [Entry(Herd.Horses)];
        herd.Floats["animal age random"] = Herd.AgeRandom;

        var named = new HashSet<string>(Herd.Biomes, StringComparer.OrdinalIgnoreCase);
        int biomes = 0;
        foreach (var biome in data.Data.OfTypeInGameOrder(FcsRecordType.BiomeGroup))
        {
            var spawns = biome.GetReferences("homeless spawns");
            if (!named.Contains(biome.BaseName) && !spawns.Any(s => HasAnimal(data.Data, s.TargetStringId, Herd.BesideAnimals))) continue;

            float average = spawns.Count > 0 ? (float)spawns.Average(s => Math.Max(0, s.Values.Value0)) : 10;
            int weight = Math.Max(1, (int)MathF.Round(average * Herd.WeightShare));
            data.Edit(biome.StringId).References["homeless spawns"] = [new FcsReference(Herd.Id, weight, 0, 0)];
            biomes++;
        }
        data.Log($"horses: wild herds roam {biomes} biome group(s)");
    }

    void AddToTraders(ModDataContext data)
    {
        int traders = 0;
        foreach (string name in Traders.AddTo)
        {
            foreach (var template in Named(data, name, FcsRecordType.SquadTemplate))
            {
                data.Edit(template.StringId).References["animals"] = [Entry(Traders.Horses)];
                traders++;
            }
        }
        data.Log($"horses: {traders} caravan template(s) lead horses for sale");
    }

    void MakeStable(ModDataContext data)
    {
        if (Stable.Id.Length == 0 || data.Data.Find(Stable.Id) is not null) return;
        if (Pick(data, Stable.Template, FcsRecordType.SquadTemplate) is not { } template)
        {
            data.Log($"horses: no caravan to copy for {Stable.Id} ({string.Join(", ", Stable.Template)}), no horse traders");
            return;
        }

        var stable = data.Add(Stable.Id, FcsRecordType.SquadTemplate, Stable.Name);
        Copy(template, stable);
        stable.References["animals"] = [Entry(Stable.Horses), .. template.GetReferences("animals").Select(Copy)];
        stable.Floats["animal age random"] = Stable.AgeRandom;

        // Roam wherever the caravan it copies roams, at the same weight.
        int biomes = 0;
        foreach (var biome in data.Data.OfTypeInGameOrder(FcsRecordType.BiomeGroup))
        {
            var entry = biome.GetReferences("homeless spawns").FirstOrDefault(s => s.TargetStringId == template.StringId);
            if (entry.TargetStringId is null) continue;
            data.Edit(biome.StringId).References["homeless spawns"] = [new FcsReference(Stable.Id, Math.Max(1, entry.Values.Value0), 0, 0)];
            biomes++;
        }

        int towns = 0;
        foreach (string name in Stable.Towns)
        {
            foreach (var town in Named(data, name, FcsRecordType.Town))
            {
                data.Edit(town.StringId).References["residents"] = [new FcsReference(Stable.Id, 1, 1, 0)];
                towns++;
            }
        }
        data.Log($"horses: {Stable.Id} \"{Stable.Name}\" from {template}, roaming {biomes} biome group(s), a stable in {towns} town(s)");
    }

    FcsReference Entry(HorseGroup group) => new(Animal.Id, Math.Max(0, group.Min), Math.Max(group.Min, group.Max), group.AgeBase);

    static FcsReference Copy(GameReference r) => new(r.TargetStringId, r.Values.Value0, r.Values.Value1, r.Values.Value2);

    /// <summary>
    /// Whether the squad template names an animal whose name contains one of <paramref name="animals"/>.
    /// </summary>
    static bool HasAnimal(GameDatabase db, string templateId, List<string> animals)
    {
        if (animals.Count == 0 || db.Find(templateId) is not { } template) return false;
        foreach (string list in (string[])["animals", "animals2"])
        {
            foreach (var r in template.GetReferences(list))
            {
                if (db.Find(r.TargetStringId) is { } a && animals.Any(n => a.BaseName.Contains(n, StringComparison.OrdinalIgnoreCase))) return true;
            }
        }
        return false;
    }

    static GameRecord? Pick(ModDataContext data, List<string> names, FcsRecordType type)
    {
        foreach (string name in names)
        {
            if (Named(data, name, type).FirstOrDefault() is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// Records of a type with this string id, else this name (any case).
    /// </summary>
    static IEnumerable<GameRecord> Named(ModDataContext data, string name, FcsRecordType type)
    {
        if (data.Data.Find(name) is { } byId && byId.Type == type) return [byId];
        return data.Data.OfTypeInGameOrder(type).Where(r => string.Equals(r.BaseName, name, StringComparison.OrdinalIgnoreCase));
    }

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

    #endregion
}
