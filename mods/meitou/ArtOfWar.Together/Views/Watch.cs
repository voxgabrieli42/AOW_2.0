using System.Reflection;
using ArtOfWar.Together.Guests;
using ArtOfWar.Together.Wire;
using Meitou.Simulation;

namespace ArtOfWar.Together.Views;

/// <summary>
/// One thing a creator's window reads: where it is in its mod's system, how it goes into bytes, and what it was last time.
/// </summary>
sealed class Watch
{
    readonly MemberInfo[] _way;
    readonly FieldInfo _at;
    readonly Shape _shape;
    readonly bool _live;
    object? _last;

    /// <param name="system">The type of the mod's system it is in.</param>
    public Watch(string guest, Type system, View view)
    {
        (Name, System, _live) = ($"{guest}/{view.System}/{view.Path}", system, view.Live);
        string[] steps = view.Path.Split('.');
        var type = system;
        _way = new MemberInfo[steps.Length - 1];
        for (int i = 0; i < _way.Length; i++)
        {
            _way[i] = (MemberInfo?)type.GetProperty(steps[i], All) ?? Field(type, steps[i]);
            type = _way[i] is PropertyInfo p ? p.PropertyType : ((FieldInfo)_way[i]).FieldType;
        }
        _at = Field(type, steps[^1]);
        _shape = Shape.Of(_at.FieldType);
        (_shape as Fields)?.Check([]);
        _live |= _at.FieldType.IsValueType;
    }

    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// A field by its name, or the one that holds a parameter of the type's own constructor.
    /// </summary>
    static FieldInfo Field(Type type, string name) =>
        type.GetField(name, All) ?? type.GetField($"<{name}>P", All) ?? type.GetField($"<{name}>k__BackingField", All) ?? throw new WireException($"{type} has no {name}");

    public string Name { get; }
    public Type System { get; }
    public byte[] Bytes { get; private set; } = [];

    object? Holder(object system) => _way.Aggregate((object?)system, (at, step) => at is null ? null : step is PropertyInfo p ? p.GetValue(at) : ((FieldInfo)step).GetValue(at));

    /// <summary>
    /// Looks at it in the server's world; whether it is another than last time.
    /// </summary>
    public bool Look(World world)
    {
        object? value = world.Systems.FirstOrDefault(s => s.GetType() == System) is { } system && Holder(system) is { } holder ? _at.GetValue(holder) : null;
        if (!_live && ReferenceEquals(value, _last)) return false; // these are replaced whole, never changed
        _last = value;
        byte[] bytes = value is null ? [] : Packed.Write(_shape, value);
        if (bytes.AsSpan().SequenceEqual(Bytes)) return false;
        Bytes = bytes;
        return true;
    }

    /// <summary>
    /// Puts what the server sent into the stand-in, unless it is there already.
    /// </summary>
    public void Show(object standIn, byte[] bytes)
    {
        if (ReferenceEquals(_last, standIn) && bytes.AsSpan().SequenceEqual(Bytes)) return;
        if (bytes.Length > 0 && Holder(standIn) is { } holder) _at.SetValue(holder, Packed.Read(_shape, bytes));
        (_last, Bytes) = (standIn, bytes);
    }
}
