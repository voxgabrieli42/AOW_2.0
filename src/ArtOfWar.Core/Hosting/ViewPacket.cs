using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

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

    static readonly JsonSerializerOptions Options = new() { IncludeFields = true, Converters = { new Standings() } }; // a colour is a tuple

    /// <summary>
    /// A nation's standing as numbers alone, <c>[arms, land, wealth, diplomacy, trade, troops, allies, wars]</c>: every player is sent every nation's.
    /// </summary>
    sealed class Standings : JsonConverter<NationStanding>
    {
        public override NationStanding Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var a = document.RootElement;
            if (a.ValueKind != JsonValueKind.Array || a.GetArrayLength() != 8) throw new JsonException("not a standing");

            int N(int i) => a[i].GetInt32();
            List<int> Ids(int i) => [.. a[i].EnumerateArray().Select(x => x.GetInt32())];
            return new(N(0) + N(1) + N(2) + N(3) + N(4), N(0), N(1), N(2), N(3), N(4), N(5), Ids(6), Ids(7));
        }

        public override void Write(Utf8JsonWriter writer, NationStanding s, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (int n in (int[])[s.Military, s.Territory, s.Economy, s.Diplomacy, s.Trade, s.Troops]) writer.WriteNumberValue(n);
            foreach (var ids in (IReadOnlyList<int>[])[s.Allies, s.Wars])
            {
                writer.WriteStartArray();
                foreach (int id in ids) writer.WriteNumberValue(id);
                writer.WriteEndArray();
            }
            writer.WriteEndArray();
        }
    }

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
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException or FormatException)
        {
            throw new InvalidDataException($"not a view: {e.Message}", e);
        }
    }
}
