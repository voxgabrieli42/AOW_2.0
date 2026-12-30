using Meitou.Modding;
using Meitou.Simulation;
using SolarSystem;

namespace SolarSystem.Mod;

/// <summary>
/// Integrates the system up to the game clock once a tick (serial, after every standard system), hashes it, saves it in the mod's sidecar
/// file and publishes the sky seen from the camera's planet with each snapshot (<c>WorldSnapshot.Extra&lt;SkyView&gt;()</c>).
/// A new world starts from the definition at game hour 0 and catches up to the clock on its first tick.
/// </summary>
public sealed class SolarSystemTick(SystemDefinition definition) : ITickSystem, IStateHashed, IModSaveData, ISnapshotSource
{
    readonly Integrator _integrator = new(definition.RelativityScale);
    SystemState _state = SystemBuilder.Build(definition);

    public SystemState State => _state;

    public void SlowWorld(World world) => _integrator.AdvanceTo(_state, world.GameHours * definition.SecondsPerGameHour);

    public object? Publish(World world) => SkyView.Compute(_state, definition, world.GameHours);

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_state.StepCount);
        foreach (var b in _state.Bodies)
        {
            hasher.Add(b.Position.X);
            hasher.Add(b.Position.Y);
            hasher.Add(b.Position.Z);
            hasher.Add(b.Velocity.X);
            hasher.Add(b.Velocity.Y);
            hasher.Add(b.Velocity.Z);
            hasher.Add(b.ClockLag);
        }
    }

    public void Write(Stream stream) => StateFile.Write(_state, stream);

    public void Read(Stream stream)
    {
        var saved = StateFile.Read(stream, definition);
        if (saved is not null) _state = saved;
    }
}
