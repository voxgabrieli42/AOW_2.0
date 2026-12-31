using System.Collections.Frozen;
using System.Text;
using ArtOfWar.Together.Wire;
using Xunit;

namespace ArtOfWar.Together.Tests;

public enum Grain { Coarse, Fine = 7 }

[Flags] public enum Orders { None, Hold = 1, Block = 2 }

public readonly record struct Who(int Slot, int Generation);

/// <summary>
/// Like the things the creators' mods publish: records, read-only lists, a name that may be missing, sets of their own.
/// </summary>
public sealed record Stock(string Record, int Count, Grain Grain);

public sealed record House(string Site, string? Custom, IReadOnlyList<Stock> Holds, IReadOnlyDictionary<string, float> Rates, (int Town, string Item)[] Held)
{
    public Grain? Priority { get; init; }
    public Func<string, int>? Room { get; init; }
}

public sealed class Filter
{
    readonly SortedDictionary<string, Grain>[] _levels = [new(StringComparer.Ordinal), new(StringComparer.Ordinal)];
    readonly HashSet<string> _kept = new(StringComparer.OrdinalIgnoreCase);
    int _version;

    public void Put(int scope, string key, Grain level) => (_levels[scope][key], _version) = (level, _version + 1);
    public void Keep(string key) => _kept.Add(key);
    public Grain? Level(int scope, string key) => _levels[scope].TryGetValue(key, out var level) ? level : null;
    public bool Kept(string key) => _kept.Contains(key);
    public int Version => _version;
}

public sealed class Ring { public Ring? Next; }

public sealed record Order(IReadOnlyList<Who> Throwers, Who Target, string Site, Grain Scope, float Far = 0, Orders Set = Orders.None);

public sealed record Loose(object Anything);

public sealed class ShapeTests
{
    static byte[] Write(object value, Type? type = null)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true)) Shape.Of(type ?? value.GetType()).Write(writer, value, 0);
        return stream.ToArray();
    }

    static T Read<T>(byte[] bytes, bool strict = false, Type? type = null)
    {
        var source = new WireSource(new BinaryReader(new MemoryStream(bytes), Encoding.UTF8), strict);
        object value = Shape.Of(type ?? typeof(T)).Read(source);
        source.End();
        return (T)value;
    }

    static T There<T>(T value) where T : notnull => Read<T>(Write(value, typeof(T)));

    [Fact]
    public void A_view_arrives_as_it_left_but_for_what_is_code()
    {
        var house = new House("1-zone22.34-INGAME", null, [new("42159-gamedata.base", 8, Grain.Fine), new("carne seca, 肉", 3, Grain.Coarse)], new Dictionary<string, float> { ["iron"] = 1.5f }, [(3, "plates")])
            { Priority = Grain.Fine, Room = _ => 5 };
        var there = There(house);
        Assert.Equal((house.Site, null, Grain.Fine), (there.Site, there.Custom, there.Priority));
        Assert.Equal(house.Holds, there.Holds);
        Assert.Equal(house.Rates, there.Rates);
        Assert.Equal(house.Held, there.Held);
        Assert.Null(there.Room);
    }

    [Fact]
    public void Private_fields_and_how_texts_are_told_apart_come_along()
    {
        var filter = new Filter();
        filter.Put(1, "Food", Grain.Fine);
        filter.Keep("Meat");
        var there = There(filter);
        Assert.Equal((Grain.Fine, null, 1), (there.Level(1, "Food"), there.Level(1, "food"), there.Version));
        Assert.True(there.Kept("MEAT"));
        there.Put(0, "Iron", Grain.Coarse); // and it goes on working
        Assert.Equal(Grain.Coarse, there.Level(0, "Iron"));
    }

    [Fact]
    public void Frozen_sets_and_dictionaries_come_back_frozen()
    {
        var bound = new Dictionary<int, Stock> { [4] = new("goat", 1, Grain.Coarse) }.ToFrozenDictionary();
        Assert.Equal(bound, Read<FrozenDictionary<int, Stock>>(Write(bound, typeof(FrozenDictionary<int, Stock>)), type: typeof(FrozenDictionary<int, Stock>)));
        var sites = new[] { "a", "b" }.ToFrozenSet(StringComparer.Ordinal);
        Assert.Equal(sites.Order(), Read<FrozenSet<string>>(Write(sites, typeof(FrozenSet<string>)), type: typeof(FrozenSet<string>)).Order());
        var ids = new[] { new Who(1, 0), new Who(53, 2) }.ToFrozenSet();
        Assert.True(Read<FrozenSet<Who>>(Write(ids, typeof(FrozenSet<Who>)), type: typeof(FrozenSet<Who>)).SetEquals(ids));
    }

    [Fact]
    public void What_holds_itself_is_refused_and_does_not_hang()
    {
        var ring = new Ring();
        ring.Next = ring;
        Assert.Throws<WireException>(() => Write(ring));
        Assert.NotNull(There(new Ring { Next = new Ring() }).Next);
    }

    [Fact]
    public void Nothing_without_a_known_class_is_carried() => Assert.Throws<WireException>(() => Write(new Loose("x")));

    static readonly Order Good = new([new(1, 0), new(53, 0)], new(7, 1), "1-zone22.34-INGAME", Grain.Fine, 2.5f, Orders.Hold | Orders.Block);

    [Fact]
    public void A_players_order_arrives_whole()
    {
        var there = Read<Order>(Write(Good), strict: true);
        Assert.Equal(Good.Throwers, there.Throwers);
        Assert.Equal(Good with { Throwers = [] }, there with { Throwers = [] });
    }

    [Fact]
    public void A_player_cannot_send_what_their_game_could_not_have_made()
    {
        Assert.Throws<WireException>(() => Read<Order>(Write(Good with { Scope = (Grain)3 }), strict: true)); // no such value
        Assert.Throws<WireException>(() => Read<Order>(Write(Good with { Far = float.NaN }), strict: true));
        Assert.Throws<WireException>(() => Read<Order>(Write(Good with { Site = null! }), strict: true)); // nothing where there is always a text
        Assert.Throws<WireException>(() => Read<Order>(Write(Good with { Throwers = null! }), strict: true));
        Assert.Throws<WireException>(() => Read<Order>([.. Write(Good), 0], strict: true)); // and more
        Assert.ThrowsAny<IOException>(() => Read<Order>(Write(Good)[..^3], strict: true)); // and less
        Assert.Null(Read<House>(Write(new House("a", null, [], new Dictionary<string, float>(), [])), strict: true).Custom); // a text that may be missing
    }

    /// <summary>
    /// A hostile player: a short message that claims a list of two thousand million characters must not cost the server more than its own bytes.
    /// </summary>
    [Fact]
    public void A_list_is_never_longer_than_the_bytes_that_came()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(true);
            writer.Write7BitEncodedInt(int.MaxValue);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<WireException>(() => Read<Order>(stream.ToArray(), strict: true));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 5_000_000);
    }

    /// <summary>
    /// Every way one byte of a good message can be wrong: it is refused or it is some other order, never anything worse.
    /// </summary>
    [Fact]
    public void Any_changed_byte_is_refused_or_harmless()
    {
        byte[] good = Write(Good);
        for (int i = 0; i < good.Length; i++)
            foreach (byte b in new byte[] { 0, 1, 2, 0x7F, 0x80, 0xFF })
            {
                byte[] bad = [.. good];
                bad[i] = b;
                try { Assert.NotNull(Read<Order>(bad, strict: true).Throwers); }
                catch (Exception e) when (e is WireException or IOException or FormatException or ArgumentException) { }
            }
    }
}
