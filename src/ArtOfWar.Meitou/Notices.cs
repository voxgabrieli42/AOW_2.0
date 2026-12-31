using System.Diagnostics;
using ArtOfWar.Core.Hosting;
using Meitou.Modding;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// Shows the strategic world's notable events on the game's notice line as they happen, on the host's thread from the published view
/// (<see cref="NewsTicker"/> says which and when).
/// </summary>
sealed class Notices(HostSettings settings)
{
    readonly NewsTicker _ticker = new(settings);
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public void Show(ModFrame frame)
    {
        if (frame.Snapshot.Extra<StrategicView>() is not { } view) return;

        foreach (var e in _ticker.Next(view, _clock.Elapsed.TotalSeconds)) frame.Notify(e.Text);
    }
}
