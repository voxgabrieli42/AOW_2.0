using System.Numerics;
using System.Text.Json.Nodes;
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
public sealed class CitizenSystem(Action<string> logError, ServedNations? nations = null) : ISnapshotSource, IWorldReady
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
        if (world.Tick % Every == 0) CallOut(world);
    }

    readonly HashSet<string> _called = [];

    /// <summary>
    /// Tells a player whom somebody has called to single combat, once for each challenge: it waits for an answer no more than two days.
    /// </summary>
    void CallOut(World world)
    {
        if (_strategic?.Host is not { } host) return;

        List<(int Seat, string Challenge, string Text)> calls;
        lock (host.Gate)
        {
            if (host.World is not { } w) return;
            calls = CitizenDesk.Calls(w, _seated.Where(s => !s.Seat.Away).Select(s => (s.Seat.Id, Account: w.Accounts.Get(s.Account))).Where(x => x.Account is not null).Select(x => (x.Id, x.Account!)));
        }
        _called.RemoveWhere(x => !calls.Any(c => c.Challenge == x));
        foreach (var (seat, challenge, text) in calls)
        {
            if (_called.Add(challenge) && _seated.FirstOrDefault(s => s.Seat.Id == seat) is { } player) world.Post(player.Seat.Faction, text);
        }
    }

    string Answer(World world, PlayerSeat seat, CitizenRequest request)
    {
        if (world.SystemOf<StrategicSystem>() is not { Standby: false } strategic) return "The nations of this server are led from the Hall of Art Of War Online.";

        try
        {
            var town = request.Act == CitizenAct.Found ? TownOf(world, seat.Faction) : null;
            lock (strategic.Host.Gate)
            {
                if (strategic.Host.World is not { } w) return "The nations are not here yet: ask again in a moment.";

                var account = Citizens.Join(w, IdentityOf(world, seat)!, seat.Name);
                return CitizenDesk.Do(strategic.Host, account, request, town);
            }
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
    /// A player at a seat: whether they are away is read from the seat itself, at the moment it matters.
    /// </summary>
    sealed record Seated(PlayerSeat Seat, string Account, Vector3? Place);

    /// <summary>
    /// Ticks between two looks at where everybody is: a second at the game's normal speed.
    /// </summary>
    const int Every = 30;

    volatile Seated[] _seated = [];
    int _seats = -1;
    bool _server;
    StrategicSystem? _strategic;

    /// <summary>
    /// The host of the world these players live in, or null while another one is in charge or the game has none yet.
    /// </summary>
    internal StrategicHost? Host => _strategic?.Host;

    public void Ready(World world, bool fromSave)
    {
        Look(world);
        nations?.InCharge(this);
    }

    void Look(World world)
    {
        _strategic = world.SystemOf<StrategicSystem>() is { Standby: false } strategic ? strategic : null;
        _server = world.Settings.Server is not null;
        _seats = world.Players.Seats.Count;
        _seated = [.. world.Players.Seats.Select(s => (Seat: s, Id: IdentityOf(world, s))).Where(s => s.Id is not null).Select(s => new Seated(s.Seat, s.Id!, _server ? SeatedPlayers.PlaceOf(world, s.Seat) : null))];
    }

    public void SlowWorld(World world)
    {
        if (world.Players.Seats.Count != _seats || world.Tick % Every == 0 || _strategic is null) Look(world);
        if (_strategic is null) return;

        lock (_strategic.Host.Gate) Settle();
        nations?.InCharge(this);
    }

    /// <summary>
    /// Keeps the accounts' presence with the seats: a nation whose ruler is away is under protection. With the world held; from any thread, so that a
    /// server that stands still knows who has left.
    /// </summary>
    internal void Settle()
    {
        if (_strategic?.Host is not { World: { } w } host) return;

        if (_epoch != host.Epoch)
        {
            _epoch = host.Epoch;
            if (_server) Citizens.EveryoneLeft(w); // a loaded world: those who are here come in below
        }
        foreach (var (seat, id, place) in _seated)
        {
            var account = w.Accounts.Get(id);
            if (seat.Away)
            {
                if (account is null || !account.Online) continue;
                Citizens.Leave(w, account);
            }
            else if (_server && account is not { Online: true }) account = Citizens.Join(w, id, seat.Name);
            else
            {
                if (place is { } at && account is not null) account.Data["pos"] = new JsonObject { ["x"] = at.X, ["z"] = at.Z };
                continue;
            }
            host.Changed();
            _asked = true;
        }
    }

    public object? Publish(World world)
    {
        if (_strategic?.Host is not { } host) return null;

        lock (host.Gate)
        {
            if (host.World is not { } w) return null;

            var view = host.View();
            if (_shown is not null && !_asked && ReferenceEquals(view, _seen)) return _shown;

            (_seen, _asked) = (view, false);
            var now = CitizenDesk.Show(w, _seated.Where(s => !s.Seat.Away).Select(s => (s.Seat.Id, Account: w.Accounts.Get(s.Account))).Where(x => x.Account is not null).Select(x => (x.Id, x.Account!)));
            return _shown = now.Same(_shown) ? _shown : now;
        }
    }
}

/// <summary>
/// The nations of this server, served to the desktop client. One for the whole run of the server: each world it loads brings new systems, which take
/// over (<see cref="InCharge"/>).
/// </summary>
public sealed class ServedNations
{
    volatile CitizenSystem? _citizens;

    public ServedNations(Action<string> logError) =>
        Api = new MapApi(() => _citizens?.Host, () => _citizens?.Settle(), () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), logError);

    public MapApi Api { get; }

    internal void InCharge(CitizenSystem citizens) => _citizens = citizens;
}
