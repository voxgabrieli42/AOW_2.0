using System.Globalization;

namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// What the console's horse commands say ("horses", "horse-tame": CombatModeMod.cs registers them). Plain values, so the tests read them.
/// </summary>
public static class HorseConsole
{
    /// <summary>
    /// The slot and generation of a character named as the game names it ("c:12.3"); null for anything else.
    /// </summary>
    public static (int Slot, int Generation)? ParseId(string text)
    {
        if (!text.StartsWith("c:", StringComparison.Ordinal)) return null;

        int dot = text.IndexOf('.', 2);
        if (dot < 0) return null;

        return int.TryParse(text.AsSpan(2, dot - 2), NumberStyles.None, CultureInfo.InvariantCulture, out int slot)
            && int.TryParse(text.AsSpan(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int generation)
            ? (slot, generation)
            : null;
    }

    public static string Name(int slot, int generation) => string.Create(CultureInfo.InvariantCulture, $"c:{slot}.{generation}");

    /// <summary>
    /// Why <paramref name="who"/> is not let go for a horse, or null when they are: <paramref name="level"/> is their Beast Taming (null: not
    /// read yet), <paramref name="trade"/> the level of the horse trainer's trade, <paramref name="wild"/> whether the horse is nobody's (null:
    /// no such horse).
    /// </summary>
    public static string? Refusal(string who, float? level, float trade, bool? wild)
    {
        if (level is not float l) return $"how well {who} handles horses is not known yet: ask again in a moment";
        if (l < trade)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{who} is no horse trainer (Beast Taming {l:0}, the trade asks {trade:0}): only a horse trainer breaks in a wild horse. The trade is learnt by standing near while one works");
        }
        return wild switch { null => "no such horse in the loaded world", false => "that horse is somebody's already", _ => null };
    }
}
