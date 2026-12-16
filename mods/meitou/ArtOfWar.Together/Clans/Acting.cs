using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;

namespace ArtOfWar.Together.Clans;

/// <summary>
/// Who "the player" is while a creator's mod runs on a server with many. Its code asks <c>world.Player</c>, the first seat: on a server of clans that
/// is the server's own, with nobody and nothing. <see cref="ClanPatches"/> puts these questions in its place.
/// </summary>
public static class Acting
{
    /// <param name="World">The world the work is in.</param>
    /// <param name="Faction">The clan the work is for.</param>
    /// <param name="View">One of its players, as the game sees them; null when none has been here since the server started.</param>
    public sealed record Clan(World World, int Faction, PlayerState? View);

    /// <summary>
    /// The clan the method running on this thread works for; null: it works for all of them.
    /// </summary>
    [ThreadStatic] static Clan? _now;

    /// <summary>
    /// In the place of <c>world.Player</c>.
    /// </summary>
    public static PlayerState Player(World world) => _now?.View ?? world.Player;

    /// <summary>
    /// In the place of <c>owner == world.Player.Faction</c>: 1 when it is the acting clan's, or any player's when none is acting.
    /// </summary>
    public static int IsPlayers(int owner, World world) =>
        (_now is { } clan ? owner == clan.Faction : owner == world.Player.Faction || world.Players.Of(owner) is not null) ? 1 : 0;

    /// <summary>
    /// In the place of <c>world.Post(message)</c>: news for the acting clan, or for every player when none is acting.
    /// </summary>
    public static void Post(World world, string message)
    {
        if (_now is { } clan && world.Players.Of(clan.Faction) is { } faction) world.Post(faction, message);
        else world.PostAll(message);
    }

    /// <summary>
    /// After <c>new</c> of something the mod keeps for a player: it is the acting clan's.
    /// </summary>
    public static void Made(object kept)
    {
        if (_now is { } clan) clan.World.SystemOf<Belongings>()?.Give(clan.World, kept.GetType(), clan.Faction);
    }

    /// <summary>
    /// Starts the work of the clan <paramref name="whose"/> belongs to; <see cref="End"/> takes back what this returns.
    /// </summary>
    public static Clan? Begin(World world, object? whose)
    {
        var before = _now;
        if (Of(world, whose) is { } clan) _now = clan;
        return before;
    }

    public static void End(Clan? before) => _now = before;

    static Clan? Of(World world, object? whose)
    {
        if (whose is SimCommand command) return world.Players.SeatOf(command) is { } seat ? new(world, seat.Faction.Index, world.Players.ViewOf(seat)) : null;

        int owner = whose switch
        {
            BuildSite site => site.Owner,
            Machine machine => world.Buildings.Find(machine.Site)?.Owner ?? -1,
            Fixture fixture => fixture.Owner >= 0 ? fixture.Owner : world.Buildings.Find(fixture.Building)?.Owner ?? -1,
            CharacterCold cold => cold.Faction,
            CharacterId id => FactionOf(world, id),
            int slot => world.Characters.Cold(slot)?.Faction ?? -1,
            DialogueAct act => world.Players.Of(FactionOf(world, act.Speaker)) is { } speaker ? speaker.Index : FactionOf(world, act.Target),
            string id => world.Buildings.Find(id)?.Owner ?? -1,
            null => -1,
            _ => world.SystemOf<Belongings>()?.OwnerOf(world, whose.GetType()) ?? -1,
        };
        if (world.Players.Of(owner) is not { } faction) return null;
        return new(world, owner, world.Players.Seats.FirstOrDefault(s => s.Faction == faction) is { } one ? world.Players.ViewOf(one) : null);
    }

    static int FactionOf(World world, CharacterId id) => world.Characters.TryResolveNext(id, out int slot) ? world.Characters.Cold(slot)?.Faction ?? -1 : -1;
}
