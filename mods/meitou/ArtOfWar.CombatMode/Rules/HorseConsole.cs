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
    /// Why nobody is sent for a horse, or null when somebody may go: <paramref name="wild"/> says whether the horse is nobody's (null: no
    /// such horse). Anybody of the players' may try a wild one; how it goes is a matter of their Stealth and Horse Whisperer.
    /// </summary>
    public static string? Refusal(bool? wild) =>
        wild switch { null => "no such horse in the loaded world", false => "that horse is somebody's already", _ => null };
}
