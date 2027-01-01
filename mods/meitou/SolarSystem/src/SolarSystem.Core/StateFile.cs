namespace SolarSystem;

/// <summary>
/// The saved system: a version, the step count and each body's name, position, velocity and clock lag, as raw doubles so a load continues
/// bit for bit.
/// </summary>
public static class StateFile
{
    const int Version = 1;

    public static void Write(SystemState state, Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(Version);
        w.Write(state.StepSeconds);
        w.Write(state.StepCount);
        w.Write(state.Bodies.Length);
        foreach (var b in state.Bodies)
        {
            w.Write(b.Name);
            WriteVector(w, b.Position);
            WriteVector(w, b.Velocity);
            w.Write(b.ClockLag);
        }
    }

    /// <summary>
    /// The saved state, or null when it was saved with another version, step or set of bodies than <paramref name="definition"/> has now:
    /// the system then starts again from the definition and catches up with the clock.
    /// </summary>
    public static SystemState? Read(Stream stream, SystemDefinition definition)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (r.ReadInt32() != Version) return null;

        double step = r.ReadDouble();
        long count = r.ReadInt64();
        int n = r.ReadInt32();
        if (step != definition.StepSeconds || n != definition.Bodies.Count) return null;

        var bodies = new Body[n];
        for (int i = 0; i < n; i++)
        {
            var d = definition.Bodies[i];
            if (r.ReadString() != d.Name) return null;
            bodies[i] = new Body { Name = d.Name, Mass = d.Mass, Radius = d.Radius, Position = ReadVector(r), Velocity = ReadVector(r), ClockLag = r.ReadDouble() };
        }

        return new SystemState(bodies, step, count);
    }

    static void WriteVector(BinaryWriter w, Vec3d v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
    }

    static Vec3d ReadVector(BinaryReader r) => new(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
}
