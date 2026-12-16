using ArtOfWar.Core.Hosting;
using Meitou.Modding;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The <c>nation</c> command of the game's console: the nations and one's place among them, entering, founding and leaving one, and orders to it. On a
/// server the request goes there, and the answer comes back among the clan's messages.
/// </summary>
static class NationConsole
{
    public const string Help = "the nations of Art of War: join one, found one from your town, lead it";

    public static string Run(ConsoleCommandContext console)
    {
        if (console.Snapshot.Extra<StrategicView>() is not { } view) return "The nations are not in this game: on this server they are led from the Hall of Art Of War Online.";

        if (console.Arguments.Count == 0) return CitizenDesk.Describe(view, console.Snapshot.Extra<CitizensView>()?.At(console.Snapshot.Viewer.SeatId));

        var (request, error) = CitizenDesk.Parse(console.Arguments, view);
        if (request is null) return error!;

        console.Enqueue(new CitizenCommand(request) { Tick = console.Tick });
        return "Sent. The answer comes with your clan's messages.";
    }
}
