namespace ArtOfWar.Core.Hosting;

/// <summary>
/// Which events of the strategic world to say on screen, and when. A view of another world (a new game, a load, a server met for the first time) is
/// taken as it is: its past is not announced.
/// </summary>
public sealed class NewsTicker(HostSettings settings)
{
    /// <summary>
    /// Events of a game's own world said at most at once, so a busy day does not flood the line; the rest follow.
    /// </summary>
    const int AtOnce = 3;

    readonly HashSet<string> _types = [.. settings.Notices];
    readonly List<string> _served = [.. settings.ServedNotices];
    int _epoch = -1, _last;
    double _quietUntil;

    /// <summary>
    /// What to say of <paramref name="view"/> now.
    /// </summary>
    /// <param name="view">The latest view.</param>
    /// <param name="seconds">A clock that only goes forward.</param>
    public IReadOnlyList<NewsView> Next(StrategicView view, double seconds)
    {
        if (view.Epoch != _epoch || view.LastSeq < _last) // also a server started again on another world, whose epochs begin anew
        {
            (_epoch, _last, _quietUntil) = (view.Epoch, view.LastSeq, seconds + settings.ServedEvery);
            return [];
        }
        if (view.LastSeq == _last) return [];

        if (view.Served)
        {
            if (seconds < _quietUntil) return [];

            var weightiest = view.News.Where(e => e.Seq > _last && _served.Contains(e.Type)).OrderBy(e => _served.IndexOf(e.Type)).ThenByDescending(e => e.Seq).FirstOrDefault();
            _last = view.LastSeq;
            if (weightiest is null) return [];

            _quietUntil = seconds + settings.ServedEvery;
            return [weightiest];
        }

        var say = new List<NewsView>();
        foreach (var e in view.News)
        {
            if (e.Seq <= _last) continue;
            if (say.Count == AtOnce) return say; // the rest the next time

            _last = e.Seq;
            if (_types.Contains(e.Type)) say.Add(e);
        }
        _last = Math.Max(_last, view.LastSeq);
        return say;
    }
}
