using ArtOfWar.Core.Hosting;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// What a player asks of the nations, from their game to the one that runs the world. Who asks is the command's seat, which Meitou stamps from the
/// connection it came over.
/// </summary>
public sealed record CitizenCommand(CitizenRequest Request) : SimCommand;

/// <summary>
/// The command's wire form (Meitou's networked commands, code-mod API 9).
/// </summary>
sealed class CitizenCommandCodec : ICommandCodec<CitizenCommand>
{
    public void Write(BinaryWriter writer, CitizenCommand command)
    {
        writer.Write((byte)command.Request.Act);
        writer.Write(command.Request.Nation);
        writer.Write(command.Request.Text);
    }

    public CitizenCommand Read(BinaryReader reader, long tick) =>
        new(new CitizenRequest((CitizenAct)reader.ReadByte(), reader.ReadInt32(), reader.ReadString())) { Tick = tick };
}

/// <summary>
/// The citizens' view as a networked snapshot extra, like <see cref="ViewCodec"/>.
/// </summary>
sealed class CitizensCodec : ISnapshotExtraCodec<CitizensView>
{
    public void Write(BinaryWriter writer, CitizensView extra) => CitizensView.Write(writer, extra);

    public CitizensView Read(BinaryReader reader) => CitizensView.Read(reader);
}
