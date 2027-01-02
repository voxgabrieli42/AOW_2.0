using ArtOfWar.CombatMode.Rules;
using Meitou.Simulation.Network;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// Carries the horse board from a server to the games of the players who joined (MeitouClient docs/modding.md "Networked snapshot extras"):
/// the board's own bytes, with their length.
/// </summary>
sealed class HorseBoardCodec : ISnapshotExtraCodec<HorseBoard>
{
    /// <summary>
    /// More than the board of any loaded world takes.
    /// </summary>
    const int Most = 4 << 20;

    public void Write(BinaryWriter writer, HorseBoard board)
    {
        byte[] packed = board.Packed;
        writer.Write7BitEncodedInt(packed.Length);
        writer.Write(packed);
    }

    public HorseBoard Read(BinaryReader reader)
    {
        int length = reader.Read7BitEncodedInt();
        if (length is < 0 or > Most) throw new InvalidDataException($"a horse board of {length} bytes");

        return HorseBoard.Unpack(reader.ReadBytes(length));
    }
}
