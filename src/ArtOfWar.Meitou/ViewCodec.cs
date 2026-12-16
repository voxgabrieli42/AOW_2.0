using ArtOfWar.Core.Hosting;
using Meitou.Simulation.Network;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The strategic view as a networked snapshot extra (Meitou's code-mod API 9): a server's world sends it to every joined game, whose map, notices
/// and report read it with <c>WorldSnapshot.Extra&lt;StrategicView&gt;()</c> as in a player's own game. Meitou sends it when its bytes change,
/// which is once a strategic day.
/// </summary>
sealed class ViewCodec : ISnapshotExtraCodec<StrategicView>
{
    public void Write(BinaryWriter writer, StrategicView extra) => StrategicViewCodec.Write(writer, extra);

    public StrategicView Read(BinaryReader reader) => StrategicViewCodec.Read(reader);
}
