using System.Text;

namespace ArtOfWar.ALife;

public sealed partial class Life
{
    const uint Magic = 0x4546494c; // "LIFE"

    /// <summary>
    /// The version of the layout <see cref="Write"/> writes.
    /// </summary>
    public const int SaveVersion = 1;

    /// <summary>
    /// Writes the whole world. Two worlds in the same state write the same bytes, whatever the order things happened to be held in memory:
    /// people go lowest id first, and what can be worked out from them (who is due, which posts are taken) is not written at all.
    /// </summary>
    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write(SaveVersion);
        w.Write(Rules.Version);
        w.Write(_g.Hash);

        w.Write(_s.Seed);
        w.Write(_s.NamedPerMille);
        w.Write(_s.NamedCap);
        w.Write(_s.ChronicleCap);
        w.Write(_s.DepartedCap);
        w.Write(_s.MemoryCap);
        w.Write(_s.RelationCap);
        w.Write(_s.Speed);
        w.Write(_s.MinLife);
        w.Write(_s.MaxLife);

        w.Write(_now);
        w.Write(_nextDay);
        w.Write(_nextPerson);
        w.Write(_nextEvent);
        w.Write(_decisions);

        w.Write(_pop.Length);
        for (int i = 0; i < _pop.Length; i++)
        {
            w.Write(_pop[i]);
            w.Write(_owner[i]);
            w.Write(_threat[i]);
            w.Write(_cause[i]);
        }
        w.Write(_closed.Length);
        foreach (bool c in _closed) w.Write(c);

        var ids = People();
        w.Write(ids.Count);
        foreach (int id in ids)
        {
            var p = _people[id];
            w.Write(p.Id);
            w.Write(p.Born);
            w.Write(p.Dies);
            w.Write(p.Home);
            w.Write((byte)p.Role);
            w.Write(p.Bold);
            w.Write(p.Greed);
            w.Write(p.Sociable);
            w.Write(p.Rest);
            w.Write(p.Company);
            w.Write(p.Coin);
            w.Write((byte)p.Activity);
            w.Write(p.Since);
            w.Write(p.Until);
            w.Write(p.Place);
            w.Write(p.Way);
            w.Write(p.Toward);
            w.Write(p.Goal);
            w.Write((byte)p.Errand);
            w.Write(p.Stake);
            w.Write(p.Fear);
            w.Write(p.Post);
            w.Write((byte)p.Chose);
            w.Write((byte)p.Second);
            w.Write(p.Score);
            w.Write(p.SecondScore);
            w.Write(p.Bonds.Count);
            foreach (var b in p.Bonds)
            {
                w.Write(b.Other);
                w.Write(b.Kin);
                w.Write(b.Strength);
            }
            w.Write(p.Memory.Count);
            foreach (long m in p.Memory) w.Write(m);
        }

        w.Write(_commands.Count);
        foreach (var c in _commands)
        {
            w.Write(c.Minute);
            w.Write((byte)c.Kind);
            w.Write(c.Target);
            w.Write(c.A);
            w.Write(c.B);
            w.Write(c.C);
            w.Write(c.Tag);
        }

        w.Write(_chronicle.Count);
        foreach (var e in _chronicle)
        {
            w.Write(e.Id);
            w.Write(e.Minute);
            w.Write((byte)e.Kind);
            w.Write(e.Actor);
            w.Write(e.Other);
            w.Write(e.Place);
            w.Write(e.Cause);
            w.Write(e.Tag);
        }
        w.Write(_departed.Count);
        foreach (var d in _departed)
        {
            w.Write(d.Id);
            w.Write(d.Home);
            w.Write(d.Born);
            w.Write(d.Minute);
            w.Write((byte)d.How);
        }
        w.Write(_counts.Length);
        foreach (long n in _counts) w.Write(n);
    }

    /// <summary>
    /// Reads a world written by <see cref="Write"/> back onto the map it lived on. A save of another map, of other rules, or cut short, is
    /// refused (<see cref="InvalidDataException"/>).
    /// </summary>
    public static Life Read(Stream stream, WorldGraph graph)
    {
        try
        {
            using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            if (r.ReadUInt32() != Magic) throw new InvalidDataException("not a saved world of people");
            int version = r.ReadInt32();
            if (version != SaveVersion) throw new InvalidDataException($"the save is in layout {version}; this reads layout {SaveVersion}");
            int rules = r.ReadInt32();
            if (rules != Rules.Version) throw new InvalidDataException($"the world was saved under rules {rules}; these are rules {Rules.Version}");
            if (r.ReadUInt64() != graph.Hash) throw new InvalidDataException("the world was saved on another map");

            var settings = new LifeSettings
            {
                Seed = r.ReadUInt64(),
                NamedPerMille = r.ReadInt32(),
                NamedCap = r.ReadInt32(),
                ChronicleCap = r.ReadInt32(),
                DepartedCap = r.ReadInt32(),
                MemoryCap = r.ReadInt32(),
                RelationCap = r.ReadInt32(),
                Speed = r.ReadInt32(),
                MinLife = r.ReadInt32(),
                MaxLife = r.ReadInt32(),
            };
            Life life;
            try
            {
                life = new Life(settings, graph);
            }
            catch (ArgumentException e)
            {
                throw new InvalidDataException(e.Message, e);
            }
            life._now = r.ReadInt64();
            life._nextDay = r.ReadInt64();
            life._nextPerson = r.ReadInt32();
            life._nextEvent = r.ReadInt64();
            life._decisions = r.ReadInt64();

            int places = Expect(r, graph.Places.Count, "places");
            for (int i = 0; i < places; i++)
            {
                life._pop[i] = r.ReadInt32();
                life._owner[i] = r.ReadInt32();
                life._threat[i] = r.ReadInt32();
                life._cause[i] = r.ReadInt64();
            }
            int ways = Expect(r, graph.Edges.Count, "ways");
            for (int i = 0; i < ways; i++) life._closed[i] = r.ReadBoolean();

            int people = r.ReadInt32();
            if (people < 0) throw new InvalidDataException("a negative count of people");
            for (int n = 0; n < people; n++)
            {
                var p = new Person
                {
                    Id = r.ReadInt32(),
                    Born = r.ReadInt32(),
                    Dies = r.ReadInt32(),
                    Home = r.ReadInt32(),
                    Role = (Role)r.ReadByte(),
                    Bold = r.ReadInt16(),
                    Greed = r.ReadInt16(),
                    Sociable = r.ReadInt16(),
                    Rest = r.ReadInt16(),
                    Company = r.ReadInt16(),
                    Coin = r.ReadInt32(),
                    Activity = (Activity)r.ReadByte(),
                    Since = r.ReadInt64(),
                    Until = r.ReadInt64(),
                    Place = r.ReadInt32(),
                    Way = r.ReadInt32(),
                    Toward = r.ReadInt32(),
                    Goal = r.ReadInt32(),
                    Errand = (Errand)r.ReadByte(),
                    Stake = r.ReadInt32(),
                    Fear = r.ReadInt64(),
                    Post = r.ReadSByte(),
                    Chose = (Choice)r.ReadByte(),
                    Second = (Choice)r.ReadByte(),
                    Score = r.ReadInt16(),
                    SecondScore = r.ReadInt16(),
                };
                int bonds = r.ReadInt32();
                if (bonds < 0 || bonds > settings.RelationCap) throw new InvalidDataException($"person {p.Id} has {bonds} bonds");
                for (int i = 0; i < bonds; i++) p.Bonds.Add(new Bond { Other = r.ReadInt32(), Kin = r.ReadBoolean(), Strength = r.ReadInt16() });
                int memory = r.ReadInt32();
                if (memory < 0 || memory > settings.MemoryCap) throw new InvalidDataException($"person {p.Id} remembers {memory} events");
                for (int i = 0; i < memory; i++) p.Memory.Add(r.ReadInt64());

                if (p.Home < 0 || p.Home >= places || p.Place < 0 || p.Place >= places || p.Way < -1 || p.Way >= ways
                    || p.Toward < -1 || p.Toward >= places || p.Goal < -1 || p.Goal >= places || p.Post < -1 || p.Post >= WorldGraph.PostKinds
                    || (p.Way >= 0) != (p.Activity == Activity.Travel) || p.Until < life._now)
                {
                    throw new InvalidDataException($"person {p.Id} is nowhere on the map, or due in the past");
                }
                if (!life._people.TryAdd(p.Id, p)) throw new InvalidDataException($"person {p.Id} is saved twice");
            }

            int commands = r.ReadInt32();
            if (commands < 0) throw new InvalidDataException("a negative count of commands");
            for (int i = 0; i < commands; i++)
            {
                life._commands.Add(new Command(r.ReadInt64(), (CommandKind)r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt64()));
            }
            int events = r.ReadInt32();
            if (events < 0 || events > settings.ChronicleCap) throw new InvalidDataException($"{events} events kept, over the cap");
            for (int i = 0; i < events; i++)
            {
                life._chronicle.Enqueue(new LifeEvent(r.ReadInt64(), r.ReadInt64(), (EventKind)r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(),
                    r.ReadInt64(), r.ReadInt64()));
            }
            int departed = r.ReadInt32();
            if (departed < 0 || departed > settings.DepartedCap) throw new InvalidDataException($"{departed} departed kept, over the cap");
            for (int i = 0; i < departed; i++)
            {
                life._departed.Enqueue(new Departed(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt64(), (EventKind)r.ReadByte()));
            }
            Expect(r, EventKinds, "kinds of event");
            for (int i = 0; i < EventKinds; i++) life._counts[i] = r.ReadInt64();

            life.Derive();
            return life;
        }
        catch (EndOfStreamException e)
        {
            throw new InvalidDataException("the save is cut short", e);
        }
    }

    static int Expect(BinaryReader r, int expected, string what)
    {
        int n = r.ReadInt32();
        return n == expected ? n : throw new InvalidDataException($"the save holds {n} {what}; the map and rules have {expected}");
    }

    /// <summary>
    /// Works out again what is never saved: who lives where, which posts are taken, who sits in which tavern in the order they sat down, and
    /// when each person is next due.
    /// </summary>
    void Derive()
    {
        foreach (var p in _people.Values.OrderBy(p => p.Id))
        {
            _residents[p.Home].Add(p.Id);
            if (p.Post >= 0) _busy[p.Place * WorldGraph.PostKinds + p.Post]++;
            _due.Enqueue(p.Id, (p.Until, p.Id));
        }
        foreach (var p in _people.Values.Where(p => p.Activity == Activity.Tavern).OrderBy(p => p.Since).ThenBy(p => p.Id)) _guests[p.Place].Add(p.Id);
    }

    /// <summary>
    /// A number that is the same for two worlds in the same state and, as good as always, different otherwise: the hash of what
    /// <see cref="Write"/> writes.
    /// </summary>
    public ulong Hash()
    {
        using var bytes = new MemoryStream();
        Write(bytes);
        var h = new Fnv();
        h.Add(bytes.GetBuffer().AsSpan(0, (int)bytes.Length));
        return h.Value;
    }
}
