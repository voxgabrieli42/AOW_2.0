using System.IO.Compression;
using System.Text.Json;

namespace ArtOfWar.Core.Hosting;

/// <summary>
/// A view as bytes, for a server to send to the games of its players, who run no strategic world: JSON under Brotli, about a twentieth of what the
/// world's map weighs. Both sides have the same mod, so the form needs no version.
/// </summary>
public static class ViewPacket
{
    /// <summary>
    /// More than any view unpacks to: a reader takes the bytes from somebody else.
    /// </summary>
    const int Most = 8 << 20;

    static readonly JsonSerializerOptions Options = new() { IncludeFields = true }; // a colour is a tuple

    public static byte[] Pack(StrategicView view)
    {
        using var packed = new MemoryStream();
        using (var press = new BrotliStream(packed, CompressionLevel.Optimal, leaveOpen: true)) JsonSerializer.Serialize(press, view, Options);
        return packed.ToArray();
    }

    /// <summary>
    /// The view <see cref="Pack"/> packed. Anything else throws <see cref="InvalidDataException"/>.
    /// </summary>
    public static StrategicView Unpack(byte[] packed)
    {
        try
        {
            using var open = new BrotliStream(new MemoryStream(packed, writable: false), CompressionMode.Decompress);
            using var text = new MemoryStream();
            var part = new byte[81920];
            for (int n; (n = open.Read(part)) > 0;)
            {
                if (text.Length + n > Most) throw new InvalidDataException("too much for a view");
                text.Write(part, 0, n);
            }
            var view = JsonSerializer.Deserialize<StrategicView>(text.GetBuffer().AsSpan(0, (int)text.Length), Options);
            return view is { Nations: not null, Places: not null, Armies: not null, Battles: not null, News: not null } ? view : throw new InvalidDataException("not a view");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        {
            throw new InvalidDataException($"not a view: {e.Message}", e);
        }
    }
}
