using System.Numerics;
using ArtOfWar.Bridge;
using Meitou.Simulation;
using Meitou.Simulation.Player;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// Keeps <see cref="SeatedPlayers"/> up to date from a dedicated server's world, once a second and whenever a seat is added. It only reads the
/// world, so a server with it runs the same world as one without; in a player's own game it does nothing.
/// </summary>
public sealed class PresenceSystem(SeatedPlayers players) : ITickSystem
{
    /// <summary>
    /// Ticks between two looks: a second at the game's normal speed.
    /// </summary>
    const int Every = 30;

    int _seats;

    public void SlowWorld(World world)
    {
        if (world.Settings.Server is null) return;

        int seats = world.Players.Seats.Count;
        if (seats == _seats && world.Tick % Every != 0) return;

        _seats = seats;
        players.Take(world);
    }
}

/// <summary>
/// Who sits at this server's seats, told to the strategic server by a <see cref="PresenceLink"/> of its own. One for the whole run of the server:
/// each world it loads brings a new <see cref="PresenceSystem"/>, which takes over.
/// </summary>
public sealed class SeatedPlayers
{
    readonly PresenceLink _link;
    volatile Seated[] _seated = [];

    /// <summary>
    /// The players for <paramref name="bridge"/>. Nothing is sent before a dedicated server's world runs.
    /// </summary>
    public SeatedPlayers(BridgeSettings bridge, Action<string> log, Action<string> logError) => _link = new PresenceLink(bridge, Present, log, logError);

    public PresenceLink Link => _link;

    sealed record Seated(PlayerSeat Seat, Vector3? Place);

    /// <summary>
    /// The seats and where their players are, from the thread that ticks the world. Seat 0 is the server's own.
    /// </summary>
    internal void Take(World world)
    {
        _seated = [.. world.Players.Seats.Where(s => s.Id > 0).Select(s => new Seated(s, PlaceOf(world, s)))];
        _link.Start();
    }

    /// <summary>
    /// The players connected now, from any thread: whether a seat is away is read at the moment, so a player who leaves while the game is paused, or
    /// as the last of a server that pauses when empty, is seen to leave too.
    /// </summary>
    public IReadOnlyList<PresentPlayer> Present()
    {
        var present = new List<PresentPlayer>();
        foreach (var (seat, place) in _seated)
        {
            if (seat.Away || seat.PlayerName is not { Length: > 0 } name || !BridgeSettings.IsPlayerId(seat.PlayerId)) continue;

            present.Add(new PresentPlayer(seat.PlayerId!, name, place?.X, place?.Z));
        }
        return present;
    }

    /// <summary>
    /// Where a player is: the first selected character of their own faction, else what they look at (as the server's admin map marks them).
    /// </summary>
    internal static Vector3? PlaceOf(World world, PlayerSeat seat)
    {
        var table = world.Characters;
        foreach (var id in seat.Selection)
        {
            if (table.IsAlive(id) && table.Cold(id.Slot) is { } character && character.Faction == seat.Faction.Index) return table.Previous[id.Slot].Position;
        }
        return seat.ViewPosition;
    }
}
