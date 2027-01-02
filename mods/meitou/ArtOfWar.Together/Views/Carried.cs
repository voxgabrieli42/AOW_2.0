using System.IO.Compression;
using System.Text;
using Meitou.Simulation.Network;

namespace ArtOfWar.Together.Views;

/// <summary>
/// What the creators' windows read, on its way from the server to the players' games: each thing as bytes, under its name. It never changes once
/// made. The engine gives every seat the same one, so a clan's is also in the others' games, where nothing shows it (docs/platform/MODS.md).
/// </summary>
sealed class Carried
{
    /// <summary>
    /// All of it, ready to send: it is asked for with every snapshot and changes far less often.
    /// </summary>
    readonly byte[] _packed;

    Carried(IReadOnlyDictionary<string, byte[]> things, byte[] packed, bool here) => (Things, _packed, Here) = (things, packed, here);

    public IReadOnlyDictionary<string, byte[]> Things { get; }

    /// <summary>
    /// Made by a world on this machine, whose windows need nothing from here.
    /// </summary>
    public bool Here { get; }

    public static readonly Carried Nothing = Of([]);

    public static Carried Of(Dictionary<string, byte[]> things)
    {
        using var packed = new MemoryStream();
        using (var press = new BrotliStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        using (var writer = new BinaryWriter(press, Encoding.UTF8))
        {
            writer.Write7BitEncodedInt(things.Count);
            foreach (var (name, bytes) in things)
            {
                writer.Write(name);
                writer.Write7BitEncodedInt(bytes.Length);
                writer.Write(bytes);
            }
        }
        return new(things, packed.ToArray(), here: true);
    }

    public sealed class Codec : ISnapshotExtraCodec<Carried>
    {
        /// <summary>
        /// More than any server's windows hold.
        /// </summary>
        const int Most = 16 << 20;

        public void Write(BinaryWriter writer, Carried carried)
        {
            writer.Write7BitEncodedInt(carried._packed.Length);
            writer.Write(carried._packed);
        }

        public Carried Read(BinaryReader reader)
        {
            byte[] packed = reader.ReadBytes(reader.Read7BitEncodedInt());
            using var open = new BinaryReader(new BrotliStream(new MemoryStream(packed, writable: false), CompressionMode.Decompress), Encoding.UTF8);
            var things = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            int left = Most;
            for (int n = open.Read7BitEncodedInt(); n > 0; n--)
            {
                string name = open.ReadString();
                int length = open.Read7BitEncodedInt();
                if (length < 0 || (left -= length) < 0) throw new InvalidDataException($"{name} is too much");
                things[name] = open.ReadBytes(length);
            }
            return new(things, packed, here: false);
        }
    }
}
