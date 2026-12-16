using System.Reflection;
using ArtOfWar.Together.Clans;
using ArtOfWar.Together.Guests;
using ArtOfWar.Together.Views;
using ArtOfWar.Together.Wire;
using Meitou.Modding;
using Meitou.Simulation;

namespace ArtOfWar.Together;

/// <summary>
/// The mod's entry (meitou.json). The creators' mods were written for a game with one player. On a server of clans a joined player's game has no
/// world of its own: what the player does in those mods never leaves it, and the server runs them for a player who is not there. This mod stands
/// between the two without touching their files: it carries their commands to the server (<see cref="Commands"/>), makes "the player" mean every
/// clan there (<see cref="ClanPatches"/>), and brings back what their windows show (<see cref="ViewSystem"/>, <see cref="StandIns"/>).
/// </summary>
public sealed class TogetherMod : IMod
{
    public void Initialize(ModContext context)
    {
        var here = new List<(Guest Guest, Assembly Code)>();
        var watches = new List<Watch>();
        foreach (var guest in Known.All)
        {
            if (!context.HasDependency(guest.Id) || context.Dependency<IMod>(guest.Id) is not { } mod) continue; // not on this server's list
            var code = mod.GetType().Assembly;
            here.Add((guest, code));
            int commands = Commands.Register(context, guest, code), places = ClanPatches.Apply(context, guest, code), before = watches.Count;
            foreach (var view in guest.Views)
            {
                try { watches.Add(new Watch(guest.Id, code.GetType(view.System) ?? throw new WireException("there is no such system"), view)); }
                catch (WireException e) { context.LogError($"{guest.Id}: {view.System}.{view.Path} is not shown to the players: {e.Message}"); }
            }
            context.Log($"{guest.Id}: {commands} commands cross to the server, {places} places serve every clan, {watches.Count - before} views come back (tried with {guest.Tested})");
        }

        Jobs.Register(context);
        context.Log($"{Squads.Open(context)} ways into a player's squad are open to every clan");
        context.AddSystem("belongings", _ => new Belongings(), SystemAnchor.End);
        context.RegisterSnapshotExtra("views", new Carried.Codec());
        context.AddSystem("views", _ => new ViewSystem(watches, context.LogError), SystemAnchor.End);
        context.AddFrame(new StandIns(context, here, watches).Frame);
    }
}
