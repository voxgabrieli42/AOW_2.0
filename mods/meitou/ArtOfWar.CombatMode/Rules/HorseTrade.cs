// What a horse looks like, what it is worth, and how a dealer buys and sells. A horse's size and its beauty are rolled from its lasting id, as its
// breed is: it keeps them for life, and beauty fades with age. Its worth comes from what it can do (speed counts most, then strength), its size, its
// beauty, its temper and the years it has left; most horses cost about the same, and a few cost several times that and are sought after. A stable in
// a town asks and pays more than nomads do, and has room for more.
namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// What people call a horse of that worth.
/// </summary>
public enum HorseRank : byte
{
    Nag,
    Common,
    Fine,

    /// <summary>Sought after: about one grown horse in thirty.</summary>
    Prized,

    /// <summary>The best there are.</summary>
    Heavenly,
}

public sealed partial class HorseRules
{
    const ulong SizeSalt = 0x73697a65UL, BeautySalt = 0x626561757479UL;

    /// <summary>A roll in [0, 1) that belongs to a horse for life.</summary>
    static float Own(ulong seed, ulong salt) => (Mix(Mix(seed ^ salt) + salt) >> 40) / (float)(1 << 24);

    /// <summary>
    /// The size of the horse with lasting id <paramref name="seed"/>, against an average horse of its age (1).
    /// </summary>
    public float Size(ulong seed) => 1 + Tuning.SizeSpread * (2 * Own(seed, SizeSalt) - 1);

    /// <summary>
    /// How beautiful the horse is at that age, 0 to 100: most are middling (the mean of two rolls), and a foal or an old horse shows less of it.
    /// </summary>
    public float Beauty(ulong seed, float age)
    {
        float born = 100 * (Own(seed, BeautySalt) + Own(seed, BeautySalt + 1)) / 2;
        var t = Tuning;
        float shown = age <= t.AdultAge ? Lerp(t.FoalBeauty, 1, age / t.AdultAge) : Lerp(1, t.OldBeauty, (age - t.PrimeEndAge) / (t.OldAge - t.PrimeEndAge));
        return Math.Clamp(born * shown, 0, 100);
    }

    /// <summary>
    /// What a horse is worth in cats: <see cref="HorseTuning.WorthBase"/> for a grown horse with nothing remarkable about it.
    /// </summary>
    public long Worth(HorseProfile profile, float size, float beauty, float age)
    {
        var t = Tuning;
        float does = MathF.Pow(MathF.Max(profile.Speed, 0.1f), t.WorthBySpeed) * MathF.Pow(MathF.Max(profile.Strength, 0.1f), t.WorthByStrength);
        float looks = MathF.Pow(MathF.Max(size, 0.1f), t.WorthBySize) * (0.5f + 1.5f * MathF.Pow(Math.Clamp(beauty, 0, 100) / 100, 1.5f));
        float temper = Math.Clamp(1.25f - 0.25f * profile.Fear, 0.7f, 1.2f) * (1 + t.WorthSeasoned * Math.Clamp(profile.Seasoned, 0, 1));
        float years = age <= t.AdultAge ? Lerp(t.FoalWorth, 1, age / t.AdultAge) : Lerp(1, t.OldWorth, (age - t.PrimeEndAge) / (t.OldAge - t.PrimeEndAge));
        return Round(t.WorthBase * does * looks * temper * years);
    }

    /// <summary>
    /// A round sum of cats, never under 500.
    /// </summary>
    static long Round(float cats) => Math.Max(500, (long)MathF.Round(cats / 50) * 50);

    public HorseRank Rank(long worth)
    {
        float times = worth / MathF.Max(1, Tuning.WorthBase);
        return times switch { < 0.5f => HorseRank.Nag, < 1.6f => HorseRank.Common, < 3 => HorseRank.Fine, < 5 => HorseRank.Prized, _ => HorseRank.Heavenly };
    }

    /// <summary>
    /// What such a dealer asks for a horse of that worth, and pays for one.
    /// </summary>
    public long Ask(long worth, DealerKind kind) => Round(worth * (kind == DealerKind.Stable ? Tuning.StableAsks : Tuning.NomadsAsk));

    /// <inheritdoc cref="Ask"/>
    public long Pays(long worth, DealerKind kind) => Round(worth * (kind == DealerKind.Stable ? Tuning.StablePays : Tuning.NomadsPay));

    /// <summary>
    /// How many more horses such a dealer takes in with <paramref name="has"/> of them already.
    /// </summary>
    public int Room(DealerKind kind, int has) => Math.Max(0, (kind == DealerKind.Stable ? Tuning.StableRoom : Tuning.NomadsRoom) - has);

    /// <summary>
    /// How near the dealer or the horse somebody stands to close a deal, and how near the dealer the horse is: a stable's paddock is beside the house.
    /// </summary>
    public const float DealRange = 250, DealHorseRange = 600;

    /// <summary>
    /// Whether a deal can be closed where they stand: beside the dealer, or beside a horse the dealer has at hand.
    /// </summary>
    public static bool NearEnough(float dealer, float horse, float horseFromDealer) =>
        horseFromDealer <= DealHorseRange && MathF.Min(dealer, horse) <= DealRange;

    /// <summary>
    /// Why a deal is not closed, or null when it is: the dealer stands <paramref name="near"/>, the <paramref name="price"/> is still the one the
    /// player was <paramref name="shown"/>, a buyer has the <paramref name="money"/>, and a dealer who buys has <paramref name="room"/>.
    /// </summary>
    public static HorseMoment? NoDeal(bool near, int room, long money, long price, long shown, bool sells)
    {
        if (!near) return HorseMoment.TooFar;
        if (price != shown) return HorseMoment.OtherPrice;
        if (sells) return room > 0 ? null : HorseMoment.NoRoom;
        return money >= price ? null : HorseMoment.NoMoney;
    }
}
