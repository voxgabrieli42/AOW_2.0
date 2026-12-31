using System.Text;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Aggro;

namespace ArtOfWar.Together.Clans;

/// <summary>
/// Whose a thing is that a creator's mod keeps for "the player" and that lasts (<see cref="Guests.Guest.Belongings"/>): a friend three days away. Saved
/// with the world, by the clan's id: its number may be another after a load.
/// </summary>
sealed class Belongings : ITickSystem, IModSaveData
{
    /// <summary>
    /// The type, and the clan of the last one made.
    /// </summary>
    readonly Dictionary<string, string> _owners = new(StringComparer.Ordinal);

    public void Give(World world, Type type, int faction)
    {
        if (world.SystemOf<AggroSystem>()?.Relations is { } relations) _owners[type.FullName!] = relations.Record(faction).Id;
    }

    /// <summary>
    /// The clan's faction; -1: nobody's that is known.
    /// </summary>
    public int OwnerOf(World world, Type type) =>
        _owners.TryGetValue(type.FullName!, out string? id) && world.SystemOf<AggroSystem>()?.Relations is { } relations ? relations.IndexOf(id) : -1;

    public void Write(Stream stream)
    {
        using var to = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        to.Write(_owners.Count);
        foreach (var (type, id) in _owners.OrderBy(o => o.Key, StringComparer.Ordinal))
        {
            to.Write(type);
            to.Write(id);
        }
    }

    public void Read(Stream stream)
    {
        using var from = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        _owners.Clear();
        for (int left = from.ReadInt32(); left > 0; left--) _owners[from.ReadString()] = from.ReadString();
    }
}
