using System.Collections;

namespace ArtOfWar.Core.Js;

/// <summary>
/// A JavaScript <c>Map</c>: iteration follows insertion order, and an iteration in progress skips entries deleted before it reaches them and
/// visits entries added meanwhile (the strategic server deletes plots, armies and squads while it walks their maps).
/// </summary>
public sealed class JsMap<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>> where TKey : notnull
{
    struct Slot
    {
        public TKey Key;
        public TValue Value;
        public bool Live;
    }

    readonly List<Slot> _slots = [];
    readonly Dictionary<TKey, int> _index = [];
    int _iterating;
    int _dead;

    public int Size => _index.Count;

    public bool Has(TKey key) => _index.ContainsKey(key);

    /// <summary>
    /// The value, or the default (JavaScript's <c>undefined</c>) for a missing key.
    /// </summary>
    public TValue? Get(TKey key) => _index.TryGetValue(key, out int i) ? _slots[i].Value : default;

    /// <summary>
    /// <c>map.get(key)</c> (the default for a missing key) and <c>map.set(key, value)</c>.
    /// </summary>
    public TValue this[TKey key]
    {
        get => Get(key)!;
        set => Set(key, value);
    }

    public bool TryGet(TKey key, out TValue value)
    {
        bool found = _index.TryGetValue(key, out int i);
        value = found ? _slots[i].Value : default!;
        return found;
    }

    /// <summary>
    /// Replaces the value of a present key in place (its position stays); a new key goes to the end.
    /// </summary>
    public JsMap<TKey, TValue> Set(TKey key, TValue value)
    {
        if (_index.TryGetValue(key, out int i))
        {
            var slot = _slots[i];
            slot.Value = value;
            _slots[i] = slot;
            return this;
        }

        _index[key] = _slots.Count;
        _slots.Add(new Slot { Key = key, Value = value, Live = true });
        return this;
    }

    public bool Delete(TKey key)
    {
        if (!_index.Remove(key, out int i)) return false;

        _slots[i] = default;
        _dead++;
        Compact();
        return true;
    }

    public void Clear()
    {
        _index.Clear();
        for (int i = 0; i < _slots.Count; i++) _slots[i] = default;
        _dead = _slots.Count;
        Compact();
    }

    public IEnumerable<TKey> Keys
    {
        get
        {
            foreach (var entry in this) yield return entry.Key;
        }
    }

    public IEnumerable<TValue> Values
    {
        get
        {
            foreach (var entry in this) yield return entry.Value;
        }
    }

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        _iterating++;
        try
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].Live) yield return new(_slots[i].Key, _slots[i].Value);
            }
        }
        finally
        {
            _iterating--;
            Compact();
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// Drops dead slots once they are many and no iteration holds a position.
    /// </summary>
    void Compact()
    {
        if (_iterating > 0 || _dead < 32 || _dead * 2 < _slots.Count) return;

        _slots.RemoveAll(s => !s.Live);
        _dead = 0;
        for (int i = 0; i < _slots.Count; i++) _index[_slots[i].Key] = i;
    }
}

/// <summary>
/// A JavaScript <c>Set</c> with the same ordering and iteration rules as <see cref="JsMap{TKey, TValue}"/>.
/// </summary>
public sealed class JsSet<T> : IEnumerable<T> where T : notnull
{
    readonly JsMap<T, bool> _map = new();

    public JsSet()
    {
    }

    public JsSet(IEnumerable<T> items)
    {
        foreach (var item in items) _map.Set(item, true);
    }

    public int Size => _map.Size;

    public bool Has(T item) => _map.Has(item);

    public JsSet<T> Add(T item)
    {
        if (!_map.Has(item)) _map.Set(item, true);
        return this;
    }

    public bool Delete(T item) => _map.Delete(item);

    public void Clear() => _map.Clear();

    public IEnumerator<T> GetEnumerator() => _map.Keys.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// A JavaScript object used as a dictionary keyed by ids (faction or member ids). An object's integer-like keys iterate in ascending order,
/// whatever order they were added in, so this is sorted; <c>Object.entries</c> and friends take a snapshot, so deleting while iterating is
/// safe.
/// </summary>
public sealed class JsIdObject<T> : IEnumerable<KeyValuePair<int, T>>
{
    readonly SortedDictionary<int, T> _entries = [];

    public JsIdObject()
    {
    }

    public JsIdObject(IEnumerable<KeyValuePair<int, T>> entries)
    {
        foreach (var (k, v) in entries) _entries[k] = v;
    }

    public int Count => _entries.Count;

    public bool Has(int key) => _entries.ContainsKey(key);

    /// <summary>
    /// <c>o[key]</c>: the default (JavaScript's <c>undefined</c>, read as 0 by <c>|| 0</c>) for a missing key.
    /// </summary>
    public T this[int key]
    {
        get => _entries.TryGetValue(key, out var v) ? v : default!;
        set => _entries[key] = value;
    }

    public bool TryGet(int key, out T value) => _entries.TryGetValue(key, out value!);

    public bool Delete(int key) => _entries.Remove(key);

    public void Clear() => _entries.Clear();

    public List<int> Keys => [.. _entries.Keys];

    public List<T> Values => [.. _entries.Values];

    public IEnumerator<KeyValuePair<int, T>> GetEnumerator() => _entries.ToList().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public static class JsArray
{
    /// <summary>
    /// <c>list.splice(list.indexOf(item), 1)</c>: removes the item, or the last element when it is not there (indexOf gives -1).
    /// </summary>
    public static void SpliceOut<T>(this List<T> list, T item)
    {
        int i = list.IndexOf(item);
        if (i < 0) i = list.Count - 1;
        if (i >= 0) list.RemoveAt(i);
    }

    /// <summary>
    /// <c>Array.prototype.sort(compare)</c>: stable (V8's TimSort keeps equal elements in order), in place; a NaN comparison counts as equal.
    /// Only for comparators without side effects; the strategic server has no other kind.
    /// </summary>
    public static List<T> SortJs<T>(this List<T> list, Func<T, T, double> compare)
    {
        var comparer = Comparer<T>.Create((a, b) =>
        {
            double c = compare(a, b);
            return c < 0 ? -1 : c > 0 ? 1 : 0;
        });
        var sorted = list.OrderBy(x => x, comparer).ToList();
        list.Clear();
        list.AddRange(sorted);
        return list;
    }
}
