// What the running world publishes about its boats with each snapshot (Meitou "Snapshot extras"), so the host draws them from the same tick as
// the characters, and the wire form that carries it from a one-world server to its players ("Networked snapshot extras", API 9).
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace ArtOfWar.Naval.Sim;

public sealed record BoatView(int Number, string Hull, string Name, string Mesh, Vector3 Position, Quaternion Rotation, float Speed, float HullHp,
    float HullMax, bool Sunk, bool Aground, int Faction, CharacterId Helmsman, int Aboard, int Capacity, string Route, string Status)
{
    /// <summary>
    /// Everyone aboard but the helmsman.
    /// </summary>
    public IReadOnlyList<CharacterId> People { get; init; } = [];
}

public sealed record NavalView(IReadOnlyList<BoatView> Boats, float WindToward, float WindStrength)
{
    public static NavalView Empty { get; } = new([], 0, 0);

    public BoatView? Boat(int number)
    {
        foreach (var b in Boats)
            if (b.Number == number) return b;
        return null;
    }
}

sealed class NavalViewCodec : ISnapshotExtraCodec<NavalView>
{
    public void Write(BinaryWriter w, NavalView view)
    {
        w.Write(view.WindToward);
        w.Write(view.WindStrength);
        w.Write(view.Boats.Count);
        foreach (var b in view.Boats)
        {
            w.Write(b.Number);
            w.Write(b.Hull);
            w.Write(b.Name);
            w.Write(b.Mesh);
            w.Write(b.Position.X);
            w.Write(b.Position.Y);
            w.Write(b.Position.Z);
            w.Write(b.Rotation.X);
            w.Write(b.Rotation.Y);
            w.Write(b.Rotation.Z);
            w.Write(b.Rotation.W);
            w.Write(b.Speed);
            w.Write(b.HullHp);
            w.Write(b.HullMax);
            w.Write(b.Sunk);
            w.Write(b.Aground);
            w.Write(b.Faction);
            Wire.Write(w, b.Helmsman);
            w.Write(b.Aboard);
            w.Write(b.Capacity);
            w.Write(b.Route);
            w.Write(b.Status);
            w.Write(b.People.Count);
            foreach (var id in b.People) Wire.Write(w, id);
        }
    }

    public NavalView Read(BinaryReader r)
    {
        float toward = r.ReadSingle(), strength = r.ReadSingle();
        int count = Math.Clamp(r.ReadInt32(), 0, 4096);
        var boats = new List<BoatView>(count);
        for (int i = 0; i < count; i++)
        {
            int number = r.ReadInt32();
            string hull = r.ReadString(), name = r.ReadString(), mesh = r.ReadString();
            var position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var rotation = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            float speed = r.ReadSingle(), hp = r.ReadSingle(), max = r.ReadSingle();
            bool sunk = r.ReadBoolean(), aground = r.ReadBoolean();
            int faction = r.ReadInt32();
            var helmsman = Wire.ReadId(r);
            int aboard = r.ReadInt32(), capacity = r.ReadInt32();
            string route = r.ReadString(), status = r.ReadString();
            int people = Math.Clamp(r.ReadInt32(), 0, 4096);
            var ids = new CharacterId[people];
            for (int k = 0; k < people; k++) ids[k] = Wire.ReadId(r);
            boats.Add(new BoatView(number, hull, name, mesh, position, rotation, speed, hp, max, sunk, aground, faction, helmsman, aboard, capacity, route, status)
            {
                People = ids,
            });
        }
        return new NavalView(boats, toward, strength);
    }
}
