using System.Text;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace ArtOfWar.Together.Wire;

/// <summary>
/// A mod's command on its way from a player's game to the server, as the fields it adds to <see cref="SimCommand"/>: the engine carries the tick
/// beside it and stamps it with the seat it came from.
/// </summary>
public sealed class CommandCodec<T> : ICommandCodec<T> where T : SimCommand
{
    readonly Fields _fields = new(typeof(T), typeof(SimCommand));

    public CommandCodec() => _fields.Check([]);

    public void Write(BinaryWriter writer, T command) => _fields.Write(writer, command, 0);

    public T Read(BinaryReader reader, long tick)
    {
        var source = new WireSource(reader, strict: true);
        var command = (T)_fields.Read(source);
        source.End();
        return (T)((SimCommand)command with { Tick = tick });
    }
}

/// <summary>
/// One value as bytes of its own, through the shape of the type its code declares.
/// </summary>
public static class Packed
{
    public static byte[] Write(Shape shape, object value)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true)) shape.Write(writer, value, 0);
        return stream.ToArray();
    }

    public static object Read(Shape shape, byte[] bytes, bool strict = false)
    {
        using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), Encoding.UTF8);
        var source = new WireSource(reader, strict);
        object value = shape.Read(source);
        source.End();
        return value;
    }
}
