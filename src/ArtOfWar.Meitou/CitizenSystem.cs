using System.Numerics;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;
using Meitou.Simulation;
using Meitou.Simulation.Player;
using World = Meitou.Simulation.World;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The players as people of the strategic world: each seat's identity (<c>key_…</c>, <c>steam_…</c>) is an account, at the game or asleep, and what
/// its player asks (<see cref="CitizenCommand"/>) is done here, in the tick's serial input phase, and answered to their clan alone. Everybody is told
/// who serves which nation (<see cref="CitizensView"/>).
/// </summary>
public sealed class CitizenSystem(Action<string> logError) : ISnapshotSource
{
    /// <summary>
    /// The account of the player of a game of their own, whose seat has no identity.
    /// </summary>
    public const string Alone = "host";

    /// <summary>
    /// Requests of one player taken in a tick; somebody who types never sends two.
    /// </summary>
    const int PerTick = 3;

    const float MapExtent = 147456;

    int _epoch;
    StrategicView? _seen;
    CitizensView? _shown;
    bool _asked;

    /// <summary>
    /// Whether the server takes a request at all (the command's <c>allow</c>): a sound one, of somebody who is at the game.
    /// </summary>
    internal static bool Allows(World world, CitizenCommand command) =>
        command.Request.IsSound && world.Players.SeatOf(command) is { Away: false } seat && IdentityOf(world, seat) is not null;

    /// <summary>
    /// The account a seat plays under. A dedicated server's own seat 0 is nobody's.
    /// </summary>
    static string? IdentityOf(World world, PlayerSeat seat) =>
        seat.Id == 0 ? (world.Settings.Server is null ? Alone : null) : Citizens.IsUid(seat.PlayerId) ? seat.PlayerId : null;

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        Dictionary<int, int>? taken = null;
        foreach (var command in commands)
        {
            if (command is not CitizenCommand ask || !Allows(world, ask)) continue;

            var seat = world.Players.SeatOf(command)!;
            taken ??= [];
            int n = taken[seat.Id] = taken.GetValueOrDefault(seat.Id) + 1;
            if (n > PerTick)
            {
                if (n == PerTick + 1) world.Post(command, "One thing at a time.");
                continue;
            }
            world.Post(command, Answer(world, seat, ask.Request));
            _asked = true;
        }
    }

    string Answer(World world, PlayerSeat seat, CitizenRequest request)
    {
        if (world.SystemOf<StrategicSystem>() is not { Standby: false } strategic) return "The nations of this server are led from the Hall of Art Of War Online.";

        try
        {
            if (strategic.Host.World is not { } w) return "The nations are not here yet: ask again in a moment.";
            var account = Citizens.Join(w, IdentityOf(world, seat)!, seat.Name);
            return CitizenDesk.Do(strategic.Host, account, request, request.Act == CitizenAct.Found ? TownOf(world, seat.Faction) : null);
        }
        catch (Exception e) // one player's request must not stop the world everybody is in
        {
            logError($"a request of {seat.Name} failed ({request.Act}, {request.Text}): {e}");
            return "That could not be done: the server's log says why.";
        }
    }

    /// <summary>
    /// The clan's largest town: its finished buildings and the clan's living people round it, by the Node server's rules for founding.
    /// </summary>
    static OwnTown? TownOf(World world, PlayerFaction clan)
    {
        OwnTown? best = null;
        foreach (var town in world.Buildings.Towns)
        {
            if (town.Owner != clan.Index) continue;

            int buildings = world.Buildings.All.Count(b => b.Town == town.Number && b.Owner == clan.Index && b is { Complete: true, Destroyed: false, Parent: null, MountedOn: null });
            if (best is not null && buildings <= best.Buildings) continue;

            best = new OwnTown(buildings, PeopleNear(world, clan, town.Position), Fraction(town.Position.X), Fraction(town.Position.Z));
        }
        return best;
    }

    static double Fraction(float at) => Math.Clamp((at + MapExtent) / (2.0 * MapExtent), 0, 1);

    static int PeopleNear(World world, PlayerFaction clan, Vector3 town)
    {
        var table = world.Characters;
        double near = Banners.Founding.Near;
        int n = 0;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { Animal: null } c || !clan.Includes(c) || c.Medical is { Dead: true }) continue;

            ref readonly var at = ref table.Previous[slot];
            if (at.Alive && Vector2.DistanceSquared(new(at.Position.X, at.Position.Z), new(town.X, town.Z)) < near * near) n++;
        }
        return n;
    }

    /// <summary>
    /// Keeps the accounts' presence with the seats: a nation whose ruler is away is under protection.
    /// </summary>
    public void SlowWorld(World world)
    {
        if (world.SystemOf<StrategicSystem>() is not { Standby: false } strategic || strategic.Host.World is not { } w) return;

        bool server = world.Settings.Server is not null;
        if (_epoch != strategic.Host.Epoch)
        {
            _epoch = strategic.Host.Epoch;
            if (server) Citizens.EveryoneLeft(w); // a loaded world: those who are here come in below
        }
        foreach (var seat in world.Players.Seats)
        {
            if (IdentityOf(world, seat) is not { } id) continue;

            var account = w.Accounts.Get(id);
            if (seat.Away)
            {
                if (account is null || !account.Online) continue;
                Citizens.Leave(w, account);
            }
            else if (server && (account is null || !account.Online)) Citizens.Join(w, id, seat.Name);
            else continue;
            strategic.Host.Changed();
            _asked = true;
        }
    }

    public object? Publish(World world)
    {
        if (world.SystemOf<StrategicSystem>() is not { Standby: false } strategic || strategic.Host.World is not { } w) return null;

        var view = strategic.Host.View();
        if (_shown is not null && !_asked && ReferenceEquals(view, _seen)) return _shown;

        (_seen, _asked) = (view, false);
        var now = CitizenDesk.Show(w, world.Players.Seats.Where(s => !s.Away)
            .Select(s => (s.Id, Account: IdentityOf(world, s) is { } id ? w.Accounts.Get(id) : null)).Where(x => x.Account is not null).Select(x => (x.Id, x.Account!)));
        return _shown = now.Same(_shown) ? _shown : now;
    }
}
