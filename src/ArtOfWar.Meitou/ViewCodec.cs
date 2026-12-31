using ArtOfWar.Core.Hosting;
using Meitou.Simulation.Network;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// Carries the view to the games of a server's players, which run no strategic world. It is asked for with every snapshot and changes once a strategic
/// day, so a view is packed once; the engine sends it again only when it has changed.
/// </summary>
sealed class ViewCodec : ISnapshotExtraCodec<StrategicView>
{
    /// <summary>
    /// More than any view packs to.
    /// </summary>
    const int Most = 2 << 20;

    (StrategicView View, byte[] Packed)? _last;

    public void Write(BinaryWriter writer, StrategicView view)
    {
        var last = _last;
        if (last is null || !ReferenceEquals(last.Value.View, view)) _last = last = (view, ViewPacket.Pack(view));
        writer.Write7BitEncodedInt(last.Value.Packed.Length);
        writer.Write(last.Value.Packed);
    }

    public StrategicView Read(BinaryReader reader)
    {
        int length = reader.Read7BitEncodedInt();
        if (length is <= 0 or > Most) throw new InvalidDataException("not a view");
        byte[] packed = reader.ReadBytes(length);
        return packed.Length == length ? ViewPacket.Unpack(packed) : throw new InvalidDataException("half a view");
    }
}
