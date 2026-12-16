using ArtOfWar.Together.Clans;
using ArtOfWar.Together.Guests;
using Meitou.Modding;

namespace ArtOfWar.Together;

/// <summary>
/// The mod's entry (meitou.json). The creators' mods were written for a game with one player. On a server of clans a joined player's game has no
/// world of its own: what the player does in those mods never leaves it, and the server runs them for a player who is not there. This mod stands
/// between the two without touching their files: it carries their commands to the server (<see cref="Commands"/>) and makes "the player" mean every
/// clan there (<see cref="ClanPatches"/>).
/// </summary>
public sealed class TogetherMod : IMod
{
    public void Initialize(ModContext context)
    {
        foreach (var guest in Known.All)
        {
            if (!context.HasDependency(guest.Id) || context.Dependency<IMod>(guest.Id) is not { } mod) continue; // not on this server's list
            var code = mod.GetType().Assembly;
            int commands = Commands.Register(context, guest, code), places = ClanPatches.Apply(context, guest, code);
            context.Log($"{guest.Id}: {commands} commands cross to the server, {places} places serve every clan (tried with {guest.Tested})");
        }
    }
}
