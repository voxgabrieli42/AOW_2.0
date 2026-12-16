using Meitou.Simulation;

namespace ArtOfWar.CombatMode.Sim;

/// <summary>
/// Puts a player character into combat mode or takes it out. Only one character a player controls at a time: switching to another releases the
/// first.
/// </summary>
public sealed record CombatModeSet(CharacterId Character, bool On) : SimCommand;

/// <summary>
/// Buttons that went down since the last intent.
/// </summary>
[Flags]
public enum CombatPress : byte
{
    None = 0,
    Light = 1,
    Heavy = 2,
    Dodge = 4,
    Guard = 8,
    Parry = 16,
    StrikeLeft = 32,
    StrikeRight = 64,
    Shoot = 128,
}

/// <summary>
/// What the controlled character's player is doing this moment: the stick or keys as a world direction (x, z; length up to 1), buttons held and
/// pressed, and the locked target (none: the nearest enemy in front). Sent by the host a few times a second while anything changes, and at once on a
/// press.
/// </summary>
public sealed record CombatIntent(CharacterId Character, float MoveX, float MoveZ, bool GuardHeld, CombatPress Pressed,
    CharacterId Target) : SimCommand;

/// <summary>
/// The commands' wire form, so a joined player's combat mode reaches the server (Meitou's networked commands, API 9).
/// </summary>
sealed class CombatModeSetCodec : Meitou.Simulation.Network.ICommandCodec<CombatModeSet>
{
    public void Write(BinaryWriter writer, CombatModeSet command)
    {
        writer.Write(command.Character.Slot);
        writer.Write(command.Character.Generation);
        writer.Write(command.On);
    }

    public CombatModeSet Read(BinaryReader reader, long tick) =>
        new(new CharacterId(reader.ReadInt32(), reader.ReadInt32()), reader.ReadBoolean()) { Tick = tick };
}

/// <inheritdoc cref="CombatModeSetCodec"/>
sealed class CombatIntentCodec : Meitou.Simulation.Network.ICommandCodec<CombatIntent>
{
    public void Write(BinaryWriter writer, CombatIntent command)
    {
        writer.Write(command.Character.Slot);
        writer.Write(command.Character.Generation);
        writer.Write(command.MoveX);
        writer.Write(command.MoveZ);
        writer.Write(command.GuardHeld);
        writer.Write((byte)command.Pressed);
        writer.Write(command.Target.Slot);
        writer.Write(command.Target.Generation);
    }

    public CombatIntent Read(BinaryReader reader, long tick)
    {
        var who = new CharacterId(reader.ReadInt32(), reader.ReadInt32());
        float x = reader.ReadSingle(), z = reader.ReadSingle();
        bool guard = reader.ReadBoolean();
        var pressed = (CombatPress)reader.ReadByte();
        var target = new CharacterId(reader.ReadInt32(), reader.ReadInt32());
        if (!float.IsFinite(x) || !float.IsFinite(z)) x = z = 0;
        return new(who, x, z, guard, pressed, target) { Tick = tick };
    }
}

/// <summary>
/// A seat may drive only its own faction's characters.
/// </summary>
static class CombatCommandRules
{
    public static bool Owns(World world, SimCommand command, CharacterId character)
    {
        if (!world.Characters.TryResolveNext(character, out int slot) || world.Characters.Cold(slot) is not { } cold) return false;

        // A world without seats (single player before the roster is made) has only the player's own characters to drive.
        return world.Players.SeatOf(command) is { } seat ? seat.Faction.Includes(cold) : cold.IsPlayer;
    }
}
