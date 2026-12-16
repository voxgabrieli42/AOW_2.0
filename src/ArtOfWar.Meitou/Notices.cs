using ArtOfWar.Core.Hosting;
using Meitou.Modding;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// Shows the strategic world's notable events on the game's notice line as they happen, on the host's thread from the published view. A view of
/// another world (a new game, a load) is taken as it is: its past is not announced.
/// </summary>
sealed class Notices(HostSettings settings)
{
    /// <summary>
    /// Notices shown at most in one frame, so a busy day does not flood the line.
    /// </summary>
    const int PerFrame = 3;

    readonly HashSet<string> _types = [.. settings.Notices];
    int _epoch = -1, _last;

    public void Show(ModFrame frame)
    {
        if (frame.Snapshot.Extra<StrategicView>() is not { } view) return;
        if (view.Epoch != _epoch || view.LastSeq < _last) // also a server started again on another world, whose epochs begin anew
        {
            (_epoch, _last) = (view.Epoch, view.LastSeq);
            return;
        }
        int shown = 0;
        foreach (var e in view.News)
        {
            if (e.Seq <= _last) continue;
            if (shown == PerFrame) return; // the rest wait for the next frames
            _last = e.Seq;
            if (!_types.Contains(e.Type)) continue;
            frame.Notify(e.Text);
            shown++;
        }
        _last = Math.Max(_last, view.LastSeq);
    }
}
