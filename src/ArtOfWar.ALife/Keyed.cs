namespace ArtOfWar.ALife;

/// <summary>
/// What a keyed draw is for. A draw is named by who draws, when and why, so two purposes never share a number and adding a purpose changes no
/// draw that existed before. The values are saved in nothing, but they are part of every result: never renumber them.
/// </summary>
public enum Purpose
{
    Graph = 1,
    Trait = 2,
    Role = 3,
    Life = 4,
    Start = 5,
    Decide = 6,
    Road = 7,
    Pair = 8,
    Attrition = 9,
    Market = 10,
    Kin = 11,
    Name = 12,
}

/// <summary>
/// Chance without state. The strategic layer draws from one saved generator, so one more draw anywhere changes everything after it; here a
/// number is a function of (seed, entity, time, purpose, n) and nothing else. Looking at somebody, or deciding for one person before another,
/// cannot change what anybody draws.
/// </summary>
public static class Keyed
{
    /// <summary>
    /// SplitMix64's step: a bijection of 64 bits that spreads every input bit over the whole word.
    /// </summary>
    public static ulong Mix(ulong x)
    {
        x += 0x9e3779b97f4a7c15UL;
        x = (x ^ (x >> 30)) * 0xbf58476d1ce4e5b9UL;
        x = (x ^ (x >> 27)) * 0x94d049bb133111ebUL;
        return x ^ (x >> 31);
    }

    public static ulong Hash(ulong seed, long entity, long time, Purpose purpose, int n = 0)
    {
        ulong h = Mix(seed);
        h = Mix(h ^ (ulong)entity);
        h = Mix(h ^ (ulong)time);
        return Mix(h ^ ((ulong)(uint)purpose << 32 | (uint)n));
    }

    /// <summary>
    /// A number from 0 to <paramref name="n"/> - 1 out of a hash (0 when <paramref name="n"/> is not positive), by multiplying, not by remainder.
    /// </summary>
    public static int Below(ulong hash, int n) => n <= 0 ? 0 : (int)(((hash >> 32) * (ulong)n) >> 32);

    /// <summary>
    /// A number from <paramref name="lo"/> to <paramref name="hi"/>, both included.
    /// </summary>
    public static int Between(ulong hash, int lo, int hi) => lo + Below(hash, hi - lo + 1);

    /// <summary>
    /// True <paramref name="perMille"/> times in a thousand.
    /// </summary>
    public static bool Happens(ulong hash, int perMille) => Below(hash, 1000) < perMille;
}
