using System.Collections;
using System.Collections.Frozen;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ArtOfWar.Together.Wire;

/// <summary>
/// A type that cannot be carried, or bytes that are not what its shape writes.
/// </summary>
public sealed class WireException(string message) : Exception(message);

/// <summary>
/// The bytes being read, with the limits that keep a bad or hostile message from costing more than its own size.
/// </summary>
/// <param name="reader">Reads a stream that holds one value and nothing else.</param>
/// <param name="strict">Refuse what the sender's own code could not have made: nothing where its type says there is something, an enum value
/// without a name, a number that is none. For what a player's game sends to a server.</param>
public sealed class WireSource(BinaryReader reader, bool strict)
{
    const int MostDepth = 32;

    int _depth;

    public BinaryReader Reader => reader;
    public bool Strict => strict;

    /// <summary>
    /// A count of things that take at least a byte each, so one the bytes left cannot hold is a lie.
    /// </summary>
    public int Count()
    {
        int n = reader.Read7BitEncodedInt();
        if (n < 0 || n > reader.BaseStream.Length - reader.BaseStream.Position) throw new WireException($"a list of {n} things in {reader.BaseStream.Length} bytes");
        return n;
    }

    public void Deeper()
    {
        if (++_depth > MostDepth) throw new WireException("things inside things without end");
    }

    public void Back() => _depth--;

    public void End()
    {
        if (reader.BaseStream.Position != reader.BaseStream.Length) throw new WireException("more bytes than the value has");
    }
}

/// <summary>
/// How the values of one type are written to bytes and read back, worked out from the type itself: numbers, text, enums, and structs, classes and
/// records field by field (the private ones too, so what is read is what was written), and arrays, lists, sets and dictionaries of those. Both ends
/// work it out from the same code, so the bytes name no type and no field, and cannot make anything the code does not declare. A delegate stays
/// behind: there is nothing in its place at the other end. Anything else (an interface, an object of no known class) is refused when the shape is made.
/// </summary>
public abstract class Shape
{
    /// <summary>
    /// How many levels of objects a value may have when it is written: more means it holds itself.
    /// </summary>
    const int MostDepth = 32;

    static readonly Dictionary<Type, Fields> Classes = [];

    public abstract void Write(BinaryWriter writer, object value, int depth);
    public abstract object Read(WireSource source);

    /// <summary>
    /// The shape of <paramref name="type"/>; a class keeps the fields above <paramref name="stop"/> in its family to itself.
    /// </summary>
    public static Shape Of(Type type, Type? stop = null) => stop is null ? Make(type, null) : new Fields(type, stop);

    /// <param name="nulls">What the code says of nulls where the type is used, for the things inside it.</param>
    internal static Shape Make(Type type, NullabilityInfo? nulls)
    {
        if (Leaf.Of(type) is { } leaf) return leaf;
        if (type.IsEnum) return new Enumerated(type);
        if (type.IsArray && type.GetArrayRank() == 1) return new Sequence(type, type.GetElementType()!, nulls?.ElementType);
        if (Sequence.Element(type) is { } element) return new Sequence(type, element, nulls?.GenericTypeArguments.FirstOrDefault());
        if (Map.Entry(type) is { } entry) return new Map(type, entry.Key, entry.Value, nulls);
        if (Nullable.GetUnderlyingType(type) is not null) throw new WireException($"{type} has to be in a slot"); // Slot.Of takes it apart
        if (type.IsByRefLike || type.IsPointer || type.IsInterface || type.IsAbstract || type.IsArray || type == typeof(object)
            || type == typeof(IntPtr) || type == typeof(UIntPtr) || typeof(MemberInfo).IsAssignableFrom(type))
            throw new WireException($"{type} cannot be carried");
        if (!type.IsValueType && type.Assembly == typeof(object).Assembly) throw new WireException($"{type} cannot be carried");

        lock (Classes)
        {
            if (!Classes.TryGetValue(type, out var made)) Classes[type] = made = new Fields(type, null);
            return made;
        }
    }

    internal static int Deeper(int depth, Type type) => depth < MostDepth ? depth + 1 : throw new WireException($"{type} holds itself");
}

/// <summary>
/// A place that holds a value or nothing: a field, or an element of a list. A type that may be null takes a byte that says whether it is.
/// </summary>
sealed class Slot
{
    readonly Type _type;
    readonly bool _flag, _mayBeNull, _stays;
    readonly Lazy<Shape> _shape; // made when first used: a class may hold others of its own kind

    Slot(Type type, NullabilityInfo? nulls)
    {
        var inner = Nullable.GetUnderlyingType(type);
        _type = type;
        _stays = typeof(Delegate).IsAssignableFrom(type);
        _flag = inner is not null || !type.IsValueType;
        _mayBeNull = inner is not null || nulls?.WriteState is NullabilityState.Nullable || nulls?.ReadState is NullabilityState.Nullable;
        _shape = new Lazy<Shape>(() => Shape.Make(inner ?? type, nulls));
    }

    public static Slot Of(Type type, NullabilityInfo? nulls) => new(type, nulls);

    public void Write(BinaryWriter writer, object? value, int depth)
    {
        if (_stays) return;
        if (_flag) writer.Write(value is not null);
        if (value is not null) _shape.Value.Write(writer, value, depth);
    }

    public object? Read(WireSource source)
    {
        if (_stays) return null;
        if (!_flag || source.Reader.ReadBoolean()) return _shape.Value.Read(source);
        return !source.Strict || _mayBeNull ? null : throw new WireException($"nothing where there is always a {_type.Name}");
    }

    /// <summary>
    /// Makes the shapes inside, so a type that cannot be carried is found when the program starts and not when it is first sent.
    /// </summary>
    public void Check(HashSet<Type> seen)
    {
        if (_stays) return;
        if (_shape.Value is Fields f) f.Check(seen);
        else if (_shape.Value is Sequence s) s.Check(seen);
        else if (_shape.Value is Map m) m.Check(seen);
    }
}

/// <summary>
/// A number, a truth, a letter or a text.
/// </summary>
sealed class Leaf(Action<BinaryWriter, object> write, Func<WireSource, object> read) : Shape
{
    static readonly Dictionary<Type, Leaf> All = new()
    {
        [typeof(bool)] = new((w, v) => w.Write((bool)v), s => s.Reader.ReadBoolean()),
        [typeof(byte)] = new((w, v) => w.Write((byte)v), s => s.Reader.ReadByte()),
        [typeof(sbyte)] = new((w, v) => w.Write((sbyte)v), s => s.Reader.ReadSByte()),
        [typeof(short)] = new((w, v) => w.Write((short)v), s => s.Reader.ReadInt16()),
        [typeof(ushort)] = new((w, v) => w.Write((ushort)v), s => s.Reader.ReadUInt16()),
        [typeof(int)] = new((w, v) => w.Write((int)v), s => s.Reader.ReadInt32()),
        [typeof(uint)] = new((w, v) => w.Write((uint)v), s => s.Reader.ReadUInt32()),
        [typeof(long)] = new((w, v) => w.Write((long)v), s => s.Reader.ReadInt64()),
        [typeof(ulong)] = new((w, v) => w.Write((ulong)v), s => s.Reader.ReadUInt64()),
        [typeof(char)] = new((w, v) => w.Write((ushort)(char)v), s => (char)s.Reader.ReadUInt16()),
        [typeof(float)] = new((w, v) => w.Write((float)v), s => Finite(s, s.Reader.ReadSingle())),
        [typeof(double)] = new((w, v) => w.Write((double)v), s => Finite(s, s.Reader.ReadDouble())),
        [typeof(string)] = new((w, v) => w.Write((string)v), s => s.Reader.ReadString()),
    };

    public static Leaf? Of(Type type) => All.GetValueOrDefault(type);

    public override void Write(BinaryWriter writer, object value, int depth) => write(writer, value);
    public override object Read(WireSource source) => read(source);

    static object Finite(WireSource source, float v) => !source.Strict || float.IsFinite(v) ? v : throw new WireException("a number that is none");
    static object Finite(WireSource source, double v) => !source.Strict || double.IsFinite(v) ? v : throw new WireException("a number that is none");
}

sealed class Enumerated(Type type) : Shape
{
    readonly Shape _number = Leaf.Of(Enum.GetUnderlyingType(type))!;
    readonly bool _flags = type.IsDefined(typeof(FlagsAttribute));

    public override void Write(BinaryWriter writer, object value, int depth) => _number.Write(writer, Convert.ChangeType(value, Enum.GetUnderlyingType(type)), depth);

    public override object Read(WireSource source)
    {
        object value = Enum.ToObject(type, _number.Read(source));
        return !source.Strict || _flags || Enum.IsDefined(type, value) ? value : throw new WireException($"no {type.Name} {value}");
    }
}

/// <summary>
/// A struct, a class or a record: its instance fields, the oldest ancestor's first.
/// </summary>
sealed class Fields : Shape
{
    readonly Type _type;
    readonly (FieldInfo Field, Slot Slot)[] _fields;

    public Fields(Type type, Type? stop)
    {
        _type = type;
        var nulls = new NullabilityInfoContext();
        var family = new Stack<Type>();
        for (var t = type; t is not null && t != stop && t != typeof(object) && t != typeof(ValueType); t = t.BaseType) family.Push(t);
        _fields = [.. family.SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(f => f.MetadataToken))
            .Select(f => (f, Slot.Of(f.FieldType, Nulls(nulls, f))))];
    }

    /// <summary>
    /// What the code says of nulls in a field; for the hidden field of a property, what it says of the property.
    /// </summary>
    static NullabilityInfo? Nulls(NullabilityInfoContext nulls, FieldInfo field)
    {
        if (field.FieldType.IsValueType && !field.FieldType.IsGenericType) return null;
        int end = field.Name.IndexOf(">k__BackingField", StringComparison.Ordinal);
        if (end > 1 && field.DeclaringType!.GetProperty(field.Name[1..end], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } property)
            return nulls.Create(property);
        return nulls.Create(field);
    }

    public override void Write(BinaryWriter writer, object value, int depth)
    {
        if (value.GetType() != _type) throw new WireException($"a {value.GetType()} where the code says {_type}");
        depth = Deeper(depth, _type);
        foreach (var (field, slot) in _fields) slot.Write(writer, field.GetValue(value), depth);
    }

    public override object Read(WireSource source)
    {
        source.Deeper();
        object value = RuntimeHelpers.GetUninitializedObject(_type);
        foreach (var (field, slot) in _fields) field.SetValue(value, slot.Read(source));
        source.Back();
        return value;
    }

    public void Check(HashSet<Type> seen)
    {
        if (!seen.Add(_type)) return;
        foreach (var (_, slot) in _fields) slot.Check(seen);
    }
}

/// <summary>
/// An array, a list or a set. One declared by an interface comes back as an array (a list where it may be added to, a set where it is one).
/// </summary>
sealed class Sequence : Shape
{
    static readonly Type[] Read0 = [typeof(IReadOnlyList<>), typeof(IReadOnlyCollection<>), typeof(IEnumerable<>)];
    static readonly Type[] Lists = [typeof(List<>), typeof(IList<>), typeof(ICollection<>)];
    static readonly Type[] Sets = [typeof(HashSet<>), typeof(ISet<>), typeof(IReadOnlySet<>), typeof(SortedSet<>), typeof(FrozenSet<>)];

    readonly Type _element;
    readonly Slot _slot;
    readonly Type? _made; // null: an array
    readonly bool _set, _sorted;
    readonly MethodInfo? _freeze;

    public Sequence(Type type, Type element, NullabilityInfo? nulls)
    {
        (_element, _slot) = (element, Slot.Of(element, nulls));
        var shape = type.IsArray ? null : type.GetGenericTypeDefinition();
        _set = Sets.Contains(shape);
        _sorted = shape == typeof(SortedSet<>);
        if (shape == typeof(FrozenSet<>)) _freeze = typeof(FrozenSet).GetMethod(nameof(FrozenSet.ToFrozenSet))!.MakeGenericMethod(element);
        _made = _set ? (_sorted ? typeof(SortedSet<>) : typeof(HashSet<>)).MakeGenericType(element) : Lists.Contains(shape) ? typeof(List<>).MakeGenericType(element) : null;
    }

    public static Type? Element(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() is var d && (Read0.Contains(d) || Lists.Contains(d) || Sets.Contains(d)) ? type.GetGenericArguments()[0] : null;

    public override void Write(BinaryWriter writer, object value, int depth)
    {
        object?[] all = [.. ((IEnumerable)value).Cast<object?>()];
        if (_set && _element == typeof(string)) writer.Write(Texts.IgnoreCase(value));
        writer.Write7BitEncodedInt(all.Length);
        foreach (object? one in all) _slot.Write(writer, one, depth);
    }

    public override object Read(WireSource source)
    {
        bool ignoreCase = _set && _element == typeof(string) && source.Reader.ReadBoolean();
        int n = source.Count();
        var array = Array.CreateInstance(_element, n);
        for (int i = 0; i < n; i++) array.SetValue(_slot.Read(source), i);
        if (_made is null) return array;
        if (_freeze is not null) return _freeze.Invoke(null, [array, _element == typeof(string) ? Texts.Equality(ignoreCase) : null])!;
        return _set && _element == typeof(string)
            ? Activator.CreateInstance(_made, array, _sorted ? Texts.Order(ignoreCase) : Texts.Equality(ignoreCase))!
            : Activator.CreateInstance(_made, array)!;
    }

    public void Check(HashSet<Type> seen) => _slot.Check(seen);
}

/// <summary>
/// A dictionary, sorted, frozen or neither.
/// </summary>
sealed class Map : Shape
{
    static readonly Type[] Plain = [typeof(Dictionary<,>), typeof(IDictionary<,>), typeof(IReadOnlyDictionary<,>)];

    readonly Slot _key, _value;
    readonly Type _made;
    readonly bool _sorted, _texts;
    readonly MethodInfo? _freeze;
    readonly PropertyInfo _entryKey, _entryValue;

    public Map(Type type, Type key, Type value, NullabilityInfo? nulls)
    {
        _key = Slot.Of(key, nulls?.GenericTypeArguments.ElementAtOrDefault(0));
        _value = Slot.Of(value, nulls?.GenericTypeArguments.ElementAtOrDefault(1));
        _sorted = type.GetGenericTypeDefinition() == typeof(SortedDictionary<,>);
        _texts = key == typeof(string);
        _made = (_sorted ? typeof(SortedDictionary<,>) : typeof(Dictionary<,>)).MakeGenericType(key, value);
        var entry = typeof(KeyValuePair<,>).MakeGenericType(key, value);
        (_entryKey, _entryValue) = (entry.GetProperty("Key")!, entry.GetProperty("Value")!);
        if (type.GetGenericTypeDefinition() == typeof(FrozenDictionary<,>))
            _freeze = typeof(FrozenDictionary).GetMethods().First(m => m.Name == nameof(FrozenDictionary.ToFrozenDictionary) && m.GetGenericArguments().Length == 2 && m.GetParameters()[0].ParameterType.GetGenericArguments()[0].IsGenericType)
                .MakeGenericMethod(key, value);
    }

    public static (Type Key, Type Value)? Entry(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() is var d && (Plain.Contains(d) || d == typeof(SortedDictionary<,>) || d == typeof(FrozenDictionary<,>)) && type.GetGenericArguments() is [var k, var v] ? (k, v) : null;

    public override void Write(BinaryWriter writer, object value, int depth)
    {
        object[] all = [.. ((IEnumerable)value).Cast<object>()];
        if (_texts) writer.Write(Texts.IgnoreCase(value));
        writer.Write7BitEncodedInt(all.Length);
        foreach (object one in all)
        {
            _key.Write(writer, _entryKey.GetValue(one), depth);
            _value.Write(writer, _entryValue.GetValue(one), depth);
        }
    }

    public override object Read(WireSource source)
    {
        bool ignoreCase = _texts && source.Reader.ReadBoolean();
        int n = source.Count();
        var map = (IDictionary)(_texts ? Activator.CreateInstance(_made, _sorted ? Texts.Order(ignoreCase) : Texts.Equality(ignoreCase)) : Activator.CreateInstance(_made))!;
        for (int i = 0; i < n; i++)
        {
            object key = _key.Read(source) ?? throw new WireException("an entry without a key");
            map[key] = _value.Read(source);
        }
        return _freeze?.Invoke(null, [map, _texts ? Texts.Equality(ignoreCase) : null]) ?? map;
    }

    public void Check(HashSet<Type> seen)
    {
        _key.Check(seen);
        _value.Check(seen);
    }
}

/// <summary>
/// How a set or a dictionary of texts tells them apart: letter by letter, or as if capitals were small.
/// </summary>
static class Texts
{
    /// <summary>
    /// Asked of the collection itself, by trying: it is the only thing all of them can answer.
    /// </summary>
    public static bool IgnoreCase(object collection) =>
        collection.GetType().GetProperty("Comparer")?.GetValue(collection) is { } c && (c.Equals(StringComparer.OrdinalIgnoreCase) || c is IEqualityComparer<string> e && e.Equals("a", "A") || c is IComparer<string> o && o.Compare("a", "A") == 0);

    // As object: Activator picks the constructor by what it is given, and a StringComparer is both.
    public static IEqualityComparer<string> Equality(bool ignoreCase) => ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    public static IComparer<string> Order(bool ignoreCase) => ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
