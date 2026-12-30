namespace ArtOfWar.ALife;

/// <summary>
/// The tables people live by: hours, rates and curves, all whole numbers. They are part of every result, so a change here is a new version of
/// the rules (<see cref="Version"/>) and old saves are not continued under it.
/// </summary>
public static class Rules
{
    /// <summary>
    /// Saved with a world. A world saved under other rules is refused, not silently continued differently.
    /// </summary>
    public const int Version = 1;

    public const int Day = 1440;

    /// <summary>
    /// The threat from which a place is dangerous: people think of leaving, and the chronicle says so.
    /// </summary>
    public const int Danger = 250;

    /// <summary>
    /// How much somebody wants sleep by how rested they are (0, 100, .. 1000).
    /// </summary>
    public static readonly int[] Tired = [1000, 960, 880, 760, 620, 470, 330, 210, 120, 50, 0];

    /// <summary>
    /// How much somebody wants company by how much they have had.
    /// </summary>
    public static readonly int[] Lonely = [1000, 930, 830, 700, 560, 420, 300, 190, 100, 40, 0];

    /// <summary>
    /// How fit for work somebody is by how rested they are.
    /// </summary>
    public static readonly int[] Fit = [100, 300, 550, 750, 880, 950, 1000, 1000, 1000, 1000, 1000];

    /// <summary>
    /// A curve read at <paramref name="x"/> (0 to 1000), straight between its eleven points.
    /// </summary>
    public static int At(int[] curve, int x)
    {
        x = Math.Clamp(x, 0, 1000);
        int i = Math.Min(9, x / 100);
        return curve[i] + (curve[i + 1] - curve[i]) * (x - i * 100) / 100;
    }

    /// <summary>
    /// Where a role works, or null for somebody with no work.
    /// </summary>
    public static PostKind? PostOf(Role role) => role switch
    {
        Role.Farmer => PostKind.Field,
        Role.Miner => PostKind.Mine,
        Role.Artisan => PostKind.Workshop,
        Role.Trader => PostKind.Market,
        Role.Guard => PostKind.Gate,
        Role.Keeper => PostKind.Tavern,
        _ => null,
    };

    /// <summary>
    /// The hours a role works: from <c>From</c> up to, not including, <c>To</c>, past midnight when <c>To</c> is the smaller. Half the guards
    /// keep the night (<paramref name="id"/> decides which half).
    /// </summary>
    public static (int From, int To) Shift(Role role, int id) => role switch
    {
        Role.Farmer => (5, 17),
        Role.Miner => (6, 16),
        Role.Artisan => (7, 17),
        Role.Trader => (8, 16),
        Role.Guard => id % 2 == 0 ? (6, 18) : (18, 6),
        Role.Keeper => (15, 1),
        _ => (0, 0),
    };

    /// <summary>
    /// The hours somebody keeps to their bed, whether or not they are tired: the night, or the day for those who work the night.
    /// </summary>
    public static (int From, int To) Bed(Role role, int id) => role switch
    {
        Role.Guard when id % 2 != 0 => (9, 17),
        Role.Keeper => (2, 10),
        _ => (21, 5),
    };

    public static bool Within((int From, int To) shift, int hour)
        => shift.From < shift.To ? hour >= shift.From && hour < shift.To : shift.From > shift.To && (hour >= shift.From || hour < shift.To);

    /// <summary>
    /// The minutes from <paramref name="hour"/> o'clock to the end of a shift that <paramref name="hour"/> is within.
    /// </summary>
    public static int Left((int From, int To) shift, int hour) => ((shift.To - hour + 24) % 24) * 60;

    static readonly string[] s_start = ["A", "Ba", "Ca", "Do", "E", "Fe", "Ga", "Ha", "I", "Jo", "Ka", "Le", "Mo", "Na", "O", "Pe", "Ri", "Sa", "To", "U", "Ve", "Ya", "Ze"];
    static readonly string[] s_middle = ["", "", "ra", "li", "no", "sha", "ke", "mi", "ro", "ta", "zu", "de"];
    static readonly string[] s_end = ["n", "s", "ko", "ra", "th", "l", "m", "ris", "do", "ne", "ka", "x", "shi", "r"];
    static readonly string[] s_by = ["", "", "", " the Quiet", " Longstride", " One-Eye", " of the Dust", " Ironhand", " the Younger", " Redscarf", " the Lame", " Saltfoot"];

    /// <summary>
    /// A person's name: always the same for the same world and person, so it is never saved.
    /// </summary>
    public static string Name(ulong seed, int id)
    {
        string name = s_start[Keyed.Below(Keyed.Hash(seed, id, 0, Purpose.Name, 1), s_start.Length)]
            + s_middle[Keyed.Below(Keyed.Hash(seed, id, 0, Purpose.Name, 2), s_middle.Length)]
            + s_end[Keyed.Below(Keyed.Hash(seed, id, 0, Purpose.Name, 3), s_end.Length)];
        return name + s_by[Keyed.Below(Keyed.Hash(seed, id, 0, Purpose.Name, 4), s_by.Length)];
    }
}
