using ArtOfWar.Strategic.Js;

namespace ArtOfWar.Strategic;

/// <summary>
/// The strategic server's seeded generator (strategic-server/src/rng.js, mulberry32), bit for bit: the same seed gives the same draws and the
/// same saved state as the Node server.
/// </summary>
public sealed class Rng
{
    /// <summary>
    /// The generator's state as rng.js holds it: <c>seed &gt;&gt;&gt; 0</c> (0..2^32-1) until the first draw, an int32 after.
    /// </summary>
    long _a;

    public Rng(double seed) => _a = JsInt.ToUint32(seed);

    public double Next()
    {
        int a = unchecked((int)(_a + 0x6d2b79f5L));
        _a = a;

        uint ua = (uint)a;
        int t = unchecked((int)((ua ^ (ua >> 15)) * (uint)(1 | a)));
        uint ut = (uint)t;
        t = unchecked((t + (int)((ut ^ (ut >> 7)) * (uint)(61 | t))) ^ t);
        return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296.0;
    }

    /// <summary>
    /// The state to save; <see cref="SetState"/> with it continues the exact sequence (rng.js <c>getState</c>).
    /// </summary>
    public double GetState() => _a;

    public void SetState(double v) => _a = JsInt.ToInt32(v);

    /// <summary>
    /// <c>Math.floor(next() * n)</c>.
    /// </summary>
    public int Int(double n) => (int)Math.Floor(Next() * n);

    public double Range(double lo, double hi) => lo + Next() * (hi - lo);

    public bool Chance(double p) => Next() < p;

    /// <summary>
    /// A random element; an empty list still consumes a draw and gives the default, as JavaScript's <c>undefined</c>.
    /// </summary>
    public T Pick<T>(IReadOnlyList<T> items)
    {
        int i = (int)Math.Floor(Next() * items.Count);
        return i < items.Count ? items[i] : default!;
    }

    public IList<T> Shuffle<T>(IList<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = (int)Math.Floor(Next() * (i + 1));
            (items[i], items[j]) = (items[j], items[i]);
        }
        return items;
    }
}
