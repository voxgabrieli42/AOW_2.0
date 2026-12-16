namespace ArtOfWar.Core.Hosting;

/// <summary>
/// <see cref="StrategicView"/> as bytes and back: how a server's world reaches the games joined to it, which hold no strategic world of their own.
/// A game mod's networked snapshot extra calls it; nothing here knows the game. Every number travels as it is, so the view read is the view written.
/// </summary>
public static class StrategicViewCodec
{
    /// <summary>
    /// Counted lists longer than this are damage, not a world (a world has some hundreds of places at most).
    /// </summary>
    const int MaxCount = 100_000;

    /// <summary>
    /// The last view written and its bytes: a server encodes its view at every publish and the view changes once a strategic day. One pair, replaced
    /// whole, so a reader on another thread sees a view with its own bytes.
    /// </summary>
    static volatile Encoded? s_last;

    sealed record Encoded(StrategicView View, byte[] Bytes);

    public static void Write(BinaryWriter to, StrategicView view)
    {
        var last = s_last;
        if (last is null || !ReferenceEquals(last.View, view))
        {
            using var buffer = new MemoryStream();
            using (var w = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true)) Fields(w, view);
            s_last = last = new Encoded(view, buffer.ToArray());
        }
        to.Write(last.Bytes);
    }

    static void Fields(BinaryWriter w, StrategicView v)
    {
        w.Write(v.Epoch);
        w.Write(v.Day);
        w.Write(v.LastSeq);
        w.Write(v.Wars);
        w.Write(v.Alliances);
        List(w, v.Nations, n =>
        {
            w.Write(n.Id);
            w.Write(n.Name);
            w.Write(n.Leader);
            w.Write(n.Kind);
            w.Write(n.Empire);
            w.Write(n.Ai);
            w.Write(n.Places);
            w.Write(n.Members);
            w.Write(n.Treasury);
            w.Write(n.Cohesion);
            w.Write(n.Capital);
            Maybe(w, n.Lord);
            w.Write(n.Colour.R);
            w.Write(n.Colour.G);
            w.Write(n.Colour.B);
        });
        List(w, v.Places, p =>
        {
            w.Write(p.Id);
            w.Write(p.Name);
            w.Write(p.MapX);
            w.Write(p.MapY);
            w.Write(p.Tier);
            Maybe(w, p.Owner);
            w.Write(p.Capital);
            w.Write(p.People);
            w.Write(p.Garrison);
            w.Write(p.Terrain);
            Maybe(w, p.Colony);
            w.Write(p.Besieged);
        });
        List(w, v.Armies, a =>
        {
            w.Write(a.Id);
            w.Write(a.Faction);
            w.Write(a.Name);
            w.Write(a.MapX);
            w.Write(a.MapY);
            w.Write(a.Site);
            Maybe(w, a.Next);
            w.Write(a.Troops);
            w.Write(a.Morale);
            w.Write(a.Mission);
            w.Write(a.InBattle);
        });
        List(w, v.Battles, b =>
        {
            w.Write(b.Id);
            w.Write(b.Site);
            w.Write(b.MapX);
            w.Write(b.MapY);
            w.Write(b.Stage);
            List(w, b.Sides, w.Write);
            w.Write(b.Start);
        });
        List(w, v.News, n =>
        {
            w.Write(n.Seq);
            w.Write(n.Day);
            w.Write(n.Type);
            w.Write(n.Category);
            w.Write(n.Text);
            Maybe(w, n.Faction);
            Maybe(w, n.Site);
        });
    }

    /// <summary>
    /// Reads what <see cref="Write"/> wrote. Damaged bytes throw (<see cref="InvalidDataException"/>, <see cref="EndOfStreamException"/>).
    /// </summary>
    public static StrategicView Read(BinaryReader r)
    {
        int epoch = r.ReadInt32(), day = r.ReadInt32(), lastSeq = r.ReadInt32(), wars = r.ReadInt32(), alliances = r.ReadInt32();
        // The arguments are read in the order they stand in, which is the order Fields writes them.
        var nations = List(r, () => new NationView(r.ReadInt32(), r.ReadString(), r.ReadString(), r.ReadString(), r.ReadBoolean(), r.ReadBoolean(), r.ReadInt32(),
            r.ReadInt32(), r.ReadDouble(), r.ReadDouble(), r.ReadInt32(), MaybeInt(r), (r.ReadDouble(), r.ReadDouble(), r.ReadDouble())));
        var places = List(r, () => new PlaceView(r.ReadInt32(), r.ReadString(), r.ReadDouble(), r.ReadDouble(), r.ReadString(), MaybeInt(r), r.ReadBoolean(),
            r.ReadDouble(), r.ReadDouble(), r.ReadString(), MaybeString(r), r.ReadBoolean()));
        var armies = List(r, () => new ArmyView(r.ReadInt32(), r.ReadInt32(), r.ReadString(), r.ReadDouble(), r.ReadDouble(), r.ReadInt32(), MaybeInt(r),
            r.ReadDouble(), r.ReadDouble(), r.ReadString(), r.ReadBoolean()));
        var battles = List(r, () => new BattleView(r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadDouble(), r.ReadString(), List(r, r.ReadInt32), r.ReadInt32()));
        var news = List(r, () => new NewsView(r.ReadInt32(), r.ReadInt32(), r.ReadString(), r.ReadString(), r.ReadString(), MaybeInt(r), MaybeInt(r)));
        return new StrategicView(epoch, day, nations, places, armies, battles, news, lastSeq, wars, alliances);
    }

    static void List<T>(BinaryWriter w, IReadOnlyList<T> items, Action<T> each)
    {
        w.Write(items.Count);
        foreach (var item in items) each(item);
    }

    static List<T> List<T>(BinaryReader r, Func<T> each)
    {
        int n = r.ReadInt32();
        if (n is < 0 or > MaxCount) throw new InvalidDataException($"a list of {n} in a strategic view");
        var items = new List<T>(Math.Min(n, 1024));
        for (int i = 0; i < n; i++) items.Add(each());
        return items;
    }

    static void Maybe(BinaryWriter w, int? v)
    {
        w.Write(v is not null);
        if (v is int i) w.Write(i);
    }

    static void Maybe(BinaryWriter w, string? v)
    {
        w.Write(v is not null);
        if (v is not null) w.Write(v);
    }

    static int? MaybeInt(BinaryReader r) => r.ReadBoolean() ? r.ReadInt32() : null;

    static string? MaybeString(BinaryReader r) => r.ReadBoolean() ? r.ReadString() : null;
}
