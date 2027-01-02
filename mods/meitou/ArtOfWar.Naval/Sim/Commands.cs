// The naval commands, each with its wire form so a joined player's orders reach the server (Meitou's networked commands, API 9). A boat is
// named by its number (the carrier's number), which every machine shares from the snapshot.
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace ArtOfWar.Naval.Sim;

/// <summary>
/// Puts a new boat of <paramref name="Hull"/> on the water at (x, z) facing <paramref name="Yaw"/>, owned by the faction of
/// <paramref name="By"/>. The shipwright's work and price are not yet in: for now a player launches one from the shore it stands on.
/// </summary>
public sealed record NavalLaunch(CharacterId By, string Hull, float X, float Z, float Yaw) : SimCommand;

/// <summary>
/// Sends a character aboard a boat: it steps aboard when in reach, else walks to the boat's side first.
/// </summary>
public sealed record NavalBoard(CharacterId Character, int Boat) : SimCommand;

/// <summary>
/// Takes a character off its boat: ashore when land or a pier is in reach, else over the side to swim.
/// </summary>
public sealed record NavalLeave(CharacterId Character) : SimCommand;

/// <summary>
/// A character aboard takes the helm of its boat, or gives it up.
/// </summary>
public sealed record NavalHelm(CharacterId Character, bool Take) : SimCommand;

/// <summary>
/// The helmsman's stick or keys: throttle and rudder, -1 to 1. Sent a few times a second while they change.
/// </summary>
public sealed record NavalSteer(CharacterId Character, float Throttle, float Rudder) : SimCommand;

/// <summary>
/// Lands everyone of the faction of <paramref name="By"/> aboard the boat (an army going ashore): those in reach of land step off, the rest
/// wait.
/// </summary>
public sealed record NavalLand(CharacterId By, int Boat) : SimCommand;

static class Wire
{
    public static void Write(BinaryWriter w, CharacterId id)
    {
        w.Write(id.Slot);
        w.Write(id.Generation);
    }

    public static CharacterId ReadId(BinaryReader r) => new(r.ReadInt32(), r.ReadInt32());

    public static float Finite(float v) => float.IsFinite(v) ? v : 0;
}

sealed class NavalLaunchCodec : ICommandCodec<NavalLaunch>
{
    public void Write(BinaryWriter w, NavalLaunch c)
    {
        Wire.Write(w, c.By);
        w.Write(c.Hull);
        w.Write(c.X);
        w.Write(c.Z);
        w.Write(c.Yaw);
    }

    public NavalLaunch Read(BinaryReader r, long tick) =>
        new(Wire.ReadId(r), r.ReadString(), Wire.Finite(r.ReadSingle()), Wire.Finite(r.ReadSingle()), Wire.Finite(r.ReadSingle())) { Tick = tick };
}

sealed class NavalBoardCodec : ICommandCodec<NavalBoard>
{
    public void Write(BinaryWriter w, NavalBoard c)
    {
        Wire.Write(w, c.Character);
        w.Write(c.Boat);
    }

    public NavalBoard Read(BinaryReader r, long tick) => new(Wire.ReadId(r), r.ReadInt32()) { Tick = tick };
}

sealed class NavalLeaveCodec : ICommandCodec<NavalLeave>
{
    public void Write(BinaryWriter w, NavalLeave c) => Wire.Write(w, c.Character);

    public NavalLeave Read(BinaryReader r, long tick) => new(Wire.ReadId(r)) { Tick = tick };
}

sealed class NavalHelmCodec : ICommandCodec<NavalHelm>
{
    public void Write(BinaryWriter w, NavalHelm c)
    {
        Wire.Write(w, c.Character);
        w.Write(c.Take);
    }

    public NavalHelm Read(BinaryReader r, long tick) => new(Wire.ReadId(r), r.ReadBoolean()) { Tick = tick };
}

sealed class NavalSteerCodec : ICommandCodec<NavalSteer>
{
    public void Write(BinaryWriter w, NavalSteer c)
    {
        Wire.Write(w, c.Character);
        w.Write(c.Throttle);
        w.Write(c.Rudder);
    }

    public NavalSteer Read(BinaryReader r, long tick) =>
        new(Wire.ReadId(r), Math.Clamp(Wire.Finite(r.ReadSingle()), -1, 1), Math.Clamp(Wire.Finite(r.ReadSingle()), -1, 1)) { Tick = tick };
}

sealed class NavalLandCodec : ICommandCodec<NavalLand>
{
    public void Write(BinaryWriter w, NavalLand c)
    {
        Wire.Write(w, c.By);
        w.Write(c.Boat);
    }

    public NavalLand Read(BinaryReader r, long tick) => new(Wire.ReadId(r), r.ReadInt32()) { Tick = tick };
}

/// <summary>
/// A seat may order only its own faction's characters.
/// </summary>
static class NavalCommandRules
{
    public static bool Owns(World world, SimCommand command, CharacterId character)
    {
        if (!world.Characters.TryResolveNext(character, out int slot) || world.Characters.Cold(slot) is not { } cold) return false;

        return world.Players.SeatOf(command) is { } seat ? seat.Faction.Includes(cold) : cold.IsPlayer;
    }
}
