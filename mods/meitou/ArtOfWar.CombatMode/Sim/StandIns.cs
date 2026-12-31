// Stand-in items: combat mode's own gear, in the game now, with art to come. config/stand-ins.json lists them. Each is made in the data phase as a
// copy of a vanilla record (the first "template" name found, else the first record of its type that has a mesh), renamed, with the listed file
// fields over the copy's. Swapping in the real art is an edit of that file's "files" (or of the record in FCS, which wins over the code's copy
// only if its data mod loads later); the item ids stay, so saves keep the items.
using System.Text.Json;
using System.Text.Json.Serialization;
using ArtOfWar.CombatMode.Rules;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// One stand-in item as config/stand-ins.json gives it.
/// </summary>
public sealed record StandInItem
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";

    /// <summary>
    /// The FCS record type by name: Item, Armour, Weapon.
    /// </summary>
    public string Type { get; init; } = "Item";

    public string Description { get; init; } = "";

    /// <summary>
    /// Vanilla record names to copy, tried in order (string id or untranslated name).
    /// </summary>
    public List<string> Template { get; init; } = [];

    /// <summary>
    /// File fields to set over the copy's (mesh, ground mesh, icon...): the real art goes here.
    /// </summary>
    public Dictionary<string, string> Files { get; init; } = [];

    /// <summary>
    /// Number fields to set over the copy's (value, weight kg...).
    /// </summary>
    public Dictionary<string, float> Floats { get; init; } = [];

    public float Poise { get; init; }
    public float StaminaRegen { get; init; }
    public float ParryWindowSeconds { get; init; }

    /// <summary>
    /// For a drink: the share of maximum stamina it gives back at once.
    /// </summary>
    public float RestoreStamina { get; init; }

    public GearBonus Bonus => new(Poise, StaminaRegen, ParryWindowSeconds);
}

/// <summary>
/// The stand-in list, read once per session from the mod's folder.
/// </summary>
public sealed class StandIns
{
    sealed record File
    {
        public List<StandInItem> Items { get; init; } = [];
    }

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    readonly Dictionary<string, StandInItem> _byId;

    public IReadOnlyList<StandInItem> Items { get; }

    public StandIns(IReadOnlyList<StandInItem> items)
    {
        Items = items;
        _byId = items.Where(i => i.Id.Length > 0).GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
    }

    public static StandIns Empty { get; } = new([]);

    public static StandIns Load(string path, Action<string>? log = null)
    {
        if (!System.IO.File.Exists(path)) return Empty;
        try
        {
            return new(JsonSerializer.Deserialize<File>(System.IO.File.ReadAllText(path), Json)?.Items ?? []);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"stand-ins {Path.GetFileName(path)} not read ({e.Message})");
            return Empty;
        }
    }

    public StandInItem? Find(string record) => _byId.GetValueOrDefault(record);

    /// <summary>
    /// The combat bonus of a worn item, or null when it is not one of ours or gives none.
    /// </summary>
    public GearBonus? Bonus(string record) =>
        Find(record) is { } item && item.Bonus != GearBonus.None ? item.Bonus : null;

    /// <summary>
    /// Adds every stand-in to the game data (the data phase). A stand-in whose id is already a record (a data mod made the real one) is left alone.
    /// </summary>
    public void AddTo(ModDataContext data)
    {
        foreach (var item in Items)
        {
            if (item.Id.Length == 0 || item.Name.Length == 0) continue;
            if (data.Data.Find(item.Id) is not null)
            {
                data.Log($"{item.Id}: already in the game data, stand-in not made");
                continue;
            }
            if (!Enum.TryParse<FcsRecordType>(item.Type, true, out var type))
            {
                data.LogError($"{item.Id}: unknown record type {item.Type}");
                continue;
            }

            var template = PickTemplate(data, item, type);
            var record = data.Add(item.Id, type, item.Name);
            if (template is not null) CopyFields(template, record);
            if (item.Description.Length > 0) record.Strings["description"] = item.Description;
            foreach (var (key, path) in item.Files) record.Filenames[key] = path;
            foreach (var (key, value) in item.Floats) record.Floats[key] = value;
            data.Log($"{item.Id}: stand-in \"{item.Name}\" made from {(template is null ? "nothing (no template found)" : template.ToString())}");
        }
    }

    static Meitou.Data.GameRecord? PickTemplate(ModDataContext data, StandInItem item, FcsRecordType type)
    {
        foreach (string name in item.Template)
        {
            if (data.Data.Find(name) is { } byId && byId.Type == type) return byId;
            var byName = data.Data.OfTypeInGameOrder(type).FirstOrDefault(r => string.Equals(r.BaseName, name, StringComparison.OrdinalIgnoreCase));
            if (byName is not null) return byName;
        }
        return data.Data.OfTypeInGameOrder(type).FirstOrDefault(r => r.GetPath("mesh").Length > 0);
    }

    static void CopyFields(Meitou.Data.GameRecord from, FcsRecord to)
    {
        foreach (var (k, v) in from.Bools) to.Bools[k] = v;
        foreach (var (k, v) in from.Floats) to.Floats[k] = v;
        foreach (var (k, v) in from.Ints) to.Ints[k] = v;
        foreach (var (k, v) in from.Vector3S) to.Vector3S[k] = v;
        foreach (var (k, v) in from.Vector4S) to.Vector4S[k] = v;
        foreach (var (k, v) in from.Strings) to.Strings[k] = v;
        foreach (var (k, v) in from.Filenames) to.Filenames[k] = v;
        foreach (string list in from.ReferenceLists)
        {
            to.References[list] = [.. from.GetReferences(list).Select(r => new FcsReference(r.TargetStringId, r.Values.Value0, r.Values.Value1, r.Values.Value2))];
        }
    }
}
