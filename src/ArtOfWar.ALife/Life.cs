namespace ArtOfWar.ALife;

/// <summary>
/// A world of people. Each of them is somebody: a name, a home, a trade, a few things they need and a few people they care for. They sleep,
/// work, drink, travel, flee and die on a <see cref="WorldGraph"/>, minute by minute of the world's own time, whether or not anybody looks.
///
/// It runs on events, not on ticks: each person has one next moment at which they decide again, and between two moments what happens to them
/// is worked out in one step. Nothing is drawn from a shared generator (<see cref="Keyed"/>), nothing reads a clock, a file or a game, and
/// looking at the world changes nothing in it. So a world's whole course is its settings, its map and the commands it was given
/// (<see cref="Apply"/>): run again, it is the same world, minute for minute, however the running was cut into steps.
///
/// How many people live in a place is the host's to say (<see cref="Command.SetPlace"/>): a strategic layer, or a game's own rules. Of those,
/// the world follows a share by name; the rest stay a number. When the number falls below those followed, it is the world that says who died
/// or left, and when it rises, who came of age.
/// </summary>
public sealed partial class Life
{
    const int EventKinds = 20;

    readonly LifeSettings _s;
    readonly WorldGraph _g;

    long _now;
    long _nextDay = Rules.Day;
    int _nextPerson = 1;
    long _nextEvent = 1;
    long _decisions;

    readonly int[] _pop, _owner, _threat;

    /// <summary>
    /// The last event that changed each place: what somebody who flees it, or dies in it, does so because of.
    /// </summary>
    readonly long[] _cause;

    readonly bool[] _closed;
    readonly Dictionary<int, Person> _people = [];

    /// <summary>
    /// Commands not yet due, by minute and then in the order they were given.
    /// </summary>
    readonly List<Command> _commands = [];

    readonly Queue<LifeEvent> _chronicle = new();
    readonly Queue<Departed> _departed = new();
    readonly long[] _counts = new long[EventKinds];

    // What follows is worked out from the people, never saved: who is due when, which posts are taken, who sits in which tavern, who lives where.
    readonly PriorityQueue<int, (long, int)> _due = new();
    readonly int[] _busy;
    readonly List<int>[] _guests;
    readonly List<int>[] _residents;
    readonly Dictionary<int, int[]> _trees = [];

    Life(LifeSettings settings, WorldGraph graph)
    {
        if (settings.Speed <= 0) throw new ArgumentException("people must walk at some speed", nameof(settings));
        if (settings.MinLife <= 0 || settings.MaxLife < settings.MinLife) throw new ArgumentException("lives must have a length", nameof(settings));
        if (settings.NamedPerMille is < 0 or > 1000 || settings.NamedCap < 0) throw new ArgumentException("the share of people followed is out of range", nameof(settings));
        if (settings.ChronicleCap < 1 || settings.DepartedCap < 0 || settings.MemoryCap < 0 || settings.RelationCap < 0) throw new ArgumentException("a cap is out of range", nameof(settings));
        _s = settings;
        _g = graph;
        int places = graph.Places.Count;
        _pop = new int[places];
        _owner = new int[places];
        _threat = new int[places];
        _cause = new long[places];
        _closed = new bool[graph.Edges.Count];
        _busy = new int[places * WorldGraph.PostKinds];
        _guests = new List<int>[places];
        _residents = new List<int>[places];
        for (int i = 0; i < places; i++)
        {
            _guests[i] = [];
            _residents[i] = [];
        }
    }

    /// <summary>
    /// A new world at minute 0: each place as the host says it is, with its share of people already living there.
    /// </summary>
    public static Life Create(LifeSettings settings, WorldGraph graph, IReadOnlyList<PlaceState> places)
    {
        if (places.Count != graph.Places.Count) throw new ArgumentException($"{places.Count} places described for a map of {graph.Places.Count}", nameof(places));
        var life = new Life(settings, graph);
        for (int i = 0; i < places.Count; i++)
        {
            life._pop[i] = Math.Max(0, places[i].Population);
            life._owner[i] = places[i].Owner;
            life._threat[i] = Math.Clamp(places[i].Threat, 0, 1000);
        }
        for (int i = 0; i < places.Count; i++)
        {
            for (int n = life.Quota(i); n > 0; n--) life.Promote(i, 0, first: true);
        }
        return life;
    }

    /// <summary>
    /// Gives the world a command. It takes effect at its minute, or at the next minute if that one is already past, before anybody decides
    /// anything in that minute. A host that wants the same world however slowly it is run stamps each command with a minute still to come.
    /// </summary>
    public void Apply(Command c)
    {
        switch (c.Kind)
        {
            case CommandKind.SetPlace:
                if (c.Target < 0 || c.Target >= _pop.Length) throw new ArgumentOutOfRangeException(nameof(c), $"place {c.Target} is not on the map");
                break;
            case CommandKind.SetRoad:
                if (c.Target < 0 || c.Target >= _closed.Length) throw new ArgumentOutOfRangeException(nameof(c), $"way {c.Target} is not on the map");
                break;
            case CommandKind.Kill:
                break; // somebody already dead, or never born, is nobody: the command does nothing
            default:
                throw new ArgumentOutOfRangeException(nameof(c), $"unknown command {c.Kind}");
        }
        c = c with { Minute = Math.Max(c.Minute, _now + 1) };
        int at = _commands.Count;
        while (at > 0 && _commands[at - 1].Minute > c.Minute) at--;
        _commands.Insert(at, c);
    }

    /// <summary>
    /// Runs the world up to <paramref name="minute"/>, taking at most <paramref name="budget"/> steps (a step is one command, one midnight
    /// or one person's decision). True when it got there; false when the budget ran out first, and the world stands at the last step taken
    /// (<see cref="Now"/>): call again to go on. The budget counts steps, never time on a clock, so it changes how long a run takes and
    /// nothing else.
    /// </summary>
    public bool AdvanceTo(long minute, int budget = int.MaxValue)
    {
        if (minute < _now) throw new ArgumentOutOfRangeException(nameof(minute), $"the world is at minute {_now} and does not go back to {minute}");
        while (true)
        {
            long command = _commands.Count > 0 ? _commands[0].Minute : long.MaxValue;
            long due = NextDue();
            long next = Math.Min(command, Math.Min(_nextDay, due));
            if (next > minute)
            {
                _now = minute;
                return true;
            }
            if (budget <= 0) return false;
            budget--;
            _now = next;
            if (command == next)
            {
                var c = _commands[0];
                _commands.RemoveAt(0);
                Obey(c);
            }
            else if (_nextDay == next)
            {
                KeepDay(next);
                _nextDay += Rules.Day;
            }
            else
            {
                var p = _people[_due.Dequeue()];
                _decisions++;
                Wake(p, next);
            }
        }
    }

    /// <summary>
    /// The minute of the next decision due, dropping the entries of people who died before theirs came.
    /// </summary>
    long NextDue()
    {
        while (_due.TryPeek(out int id, out var when))
        {
            if (_people.TryGetValue(id, out var p) && p.Until == when.Item1) return when.Item1;
            _due.Dequeue();
        }
        return long.MaxValue;
    }

    ulong H(long entity, long time, Purpose purpose, int n = 0) => Keyed.Hash(_s.Seed, entity, time, purpose, n);

    int Quota(int place) => Math.Min(_pop[place], Math.Min(_s.NamedCap, (int)((long)_pop[place] * _s.NamedPerMille / 1000)));

    // ---- commands ----

    void Obey(Command c)
    {
        switch (c.Kind)
        {
            case CommandKind.SetPlace:
            {
                int place = c.Target, threat = Math.Clamp(c.C, 0, 1000);
                int was = _threat[place], held = _owner[place];
                _pop[place] = Math.Max(0, c.A);
                _owner[place] = c.B;
                _threat[place] = threat;
                long why = 0;
                if (c.B != held) _cause[place] = why = Emit(EventKind.OwnerChanged, -1, c.B, place, 0, c.Tag);
                if (threat >= Rules.Danger && was < Rules.Danger) _cause[place] = Emit(EventKind.ThreatRose, -1, -1, place, why, c.Tag);
                else if (threat < Rules.Danger && was >= Rules.Danger) _cause[place] = Emit(EventKind.ThreatEased, -1, -1, place, why, c.Tag);
                break;
            }
            case CommandKind.SetRoad:
            {
                bool closed = c.A == 0;
                if (_closed[c.Target] == closed) break;
                _closed[c.Target] = closed;
                _trees.Clear();
                var e = _g.Edges[c.Target];
                Emit(closed ? EventKind.RoadClosed : EventKind.RoadOpened, -1, e.B, e.A, 0, c.Tag);
                break;
            }
            case CommandKind.Kill:
                if (_people.TryGetValue(c.Target, out var p)) Die(p, EventKind.Slain, 0, c.Tag);
                break;
        }
    }

    // ---- midnight: the number and the names are made to agree ----

    void KeepDay(long minute)
    {
        int day = (int)(minute / Rules.Day);
        for (int place = 0; place < _pop.Length; place++)
        {
            var here = _residents[place];
            if (here.Count > _pop[place])
            {
                // Fewer live here than the world follows here: it says who is no longer among them.
                int n = here.Count - _pop[place];
                long why = _cause[place] = Emit(EventKind.Dwindled, -1, -1, place, _cause[place]);
                foreach (int id in here.OrderBy(id => H(id, day, Purpose.Attrition)).ThenBy(id => id).Take(n).ToList())
                {
                    var p = _people[id];
                    bool present = !p.OnRoad && p.Place == place;
                    if (present && _threat[place] >= 400)
                    {
                        Die(p, EventKind.KilledInFall, why, 0);
                        continue;
                    }
                    // Somebody away stays where they are if it has room; anybody else moves to the neighbour with most.
                    int to = !present && !p.OnRoad && _pop[p.Place] > _residents[p.Place].Count ? p.Place : Room(place);
                    if (to < 0)
                    {
                        Gone(p, EventKind.Left, why, 0);
                        continue;
                    }
                    here.Remove(id);
                    Lodge(to, id);
                    p.Home = to;
                    Remember(p, Emit(EventKind.Migrated, id, to, place, why));
                }
            }
            int quota = Quota(place);
            for (int add = Math.Min(quota - here.Count, Math.Max(1, quota / 8)); add > 0; add--) Promote(place, minute, first: false);
        }
    }

    /// <summary>
    /// Counts somebody among a place's residents. The list is kept lowest id first, so it is the same list however the world came to it
    /// (run without a break, or saved and read back).
    /// </summary>
    void Lodge(int place, int id)
    {
        var list = _residents[place];
        int at = list.BinarySearch(id);
        if (at < 0) list.Insert(~at, id);
    }

    /// <summary>
    /// The neighbour, by an open way, with the most room for one more followed person; -1 when none has any.
    /// </summary>
    int Room(int place)
    {
        int best = -1, room = 0;
        foreach (int way in _g.WaysFrom(place))
        {
            if (_closed[way]) continue;
            int o = _g.Edges[way].Other(place);
            int r = _pop[o] - _residents[o].Count;
            if (r > room || (r == room && r > 0 && o < best))
            {
                best = o;
                room = r;
            }
        }
        return best;
    }

    /// <summary>
    /// One of a place's nameless many becomes somebody.
    /// </summary>
    void Promote(int place, long t, bool first)
    {
        int id = _nextPerson++;
        int day = (int)(t / Rules.Day);
        var p = new Person
        {
            Id = id,
            Home = place,
            Place = place,
            Bold = (short)Keyed.Below(H(id, 0, Purpose.Trait, 1), 1001),
            Greed = (short)Keyed.Below(H(id, 0, Purpose.Trait, 2), 1001),
            Sociable = (short)Keyed.Below(H(id, 0, Purpose.Trait, 3), 1001),
            Rest = (short)Keyed.Between(H(id, 0, Purpose.Start, 1), 500, 1000),
            Company = (short)Keyed.Between(H(id, 0, Purpose.Start, 2), 300, 800),
            Activity = Activity.Idle,
            Since = t,
            Until = t + 1 + Keyed.Below(H(id, 0, Purpose.Start, 4), 60),
        };
        p.Role = RoleIn(place, id);
        p.Coin = Keyed.Between(H(id, 0, Purpose.Start, 3), 10, 60) * (p.Role == Role.Trader ? 4 : 1);

        // The world begins with people of every age; later, those who come of age are young.
        int life = Keyed.Between(H(id, 0, Purpose.Life, 1), _s.MinLife, _s.MaxLife);
        int lived = (int)((long)life * Keyed.Between(H(id, 0, Purpose.Life, 2), first ? 150 : 200, first ? 900 : 450) / 1000);
        p.Born = day - lived;
        p.Dies = day + Math.Max(1, life - lived);

        var here = _residents[place];
        for (int n = 0; n < 2 && here.Count > 0; n++)
        {
            var kin = _people[here[Keyed.Below(H(id, 0, Purpose.Kin, n), here.Count)]];
            if (Bound(p, kin.Id) > 0 || !HasRoom(p) || !HasRoom(kin)) continue;
            p.Bonds.Add(new Bond { Other = kin.Id, Kin = true, Strength = 800 });
            kin.Bonds.Add(new Bond { Other = id, Kin = true, Strength = 800 });
        }

        _people.Add(id, p);
        Lodge(place, id);
        _due.Enqueue(id, (p.Until, id));
        if (!first) Emit(EventKind.CameOfAge, id, -1, place, 0);
    }

    Role RoleIn(int place, int id)
    {
        var at = _g.Places[place];
        Span<int> weight =
        [
            1, // a drifter
            at.PostsOf(PostKind.Field),
            at.PostsOf(PostKind.Mine),
            at.PostsOf(PostKind.Workshop),
            at.PostsOf(PostKind.Market),
            at.PostsOf(PostKind.Gate),
            (at.PostsOf(PostKind.Tavern) + 3) / 4,
        ];
        int total = 0;
        foreach (int w in weight) total += w;
        int r = Keyed.Below(H(id, 0, Purpose.Role), total);
        for (int i = 0; i < weight.Length; i++)
        {
            if (r < weight[i]) return (Role)i;
            r -= weight[i];
        }
        return Role.Drifter;
    }

    // ---- a person's moment ----

    void Wake(Person p, long t)
    {
        Settle(p, t);
        if (p.Dies <= t / Rules.Day)
        {
            Die(p, EventKind.DiedOfAge, 0, 0);
            return;
        }
        if (p.OnRoad && !Arrive(p, t)) return;
        Decide(p, t);
    }

    /// <summary>
    /// What the time just spent did to somebody, worked out in one step from how long it lasted; what they held is given up.
    /// </summary>
    void Settle(Person p, long t)
    {
        long minutes = t - p.Since;
        int rest = 0, company = 0, coin = 0, paid = 0;
        switch (p.Activity)
        {
            case Activity.Idle:
                rest = -15;
                company = p.Place == p.Home && AmongKin(p) ? 25 : -20; // time at home with one's own costs nothing
                break;
            case Activity.Sleep:
                rest = p.Place == p.Home || p.Post == (sbyte)PostKind.Bed ? 110 : 60; // a bed, or the ground
                company = -5;
                if (minutes >= 240) paid = p.Place == p.Home ? 16 : p.Post == (sbyte)PostKind.Bed ? 24 : 8; // a day's bed and board
                break;
            case Activity.Work:
                rest = -45;
                company = p.Role is Role.Keeper or Role.Trader ? 15 : -10;
                coin = p.Role == Role.Trader ? 3 : 2;
                break;
            case Activity.Tavern:
                rest = -15;
                company = 160;
                coin = -3;
                break;
            case Activity.Travel:
                rest = -40;
                company = -15;
                break;
        }
        p.Rest = (short)Math.Clamp(p.Rest + rest * minutes / 60, 0, 1000);
        p.Company = (short)Math.Clamp(p.Company + company * minutes / 60, 0, 1000);
        p.Coin = (int)Math.Max(0, p.Coin + coin * minutes / 60 - paid);
        Release(p);
    }

    /// <summary>
    /// True when kin or a friend of somebody lives in the same town.
    /// </summary>
    bool AmongKin(Person p)
    {
        foreach (var b in p.Bonds)
        {
            if (_people.TryGetValue(b.Other, out var o) && o.Home == p.Home) return true;
        }
        return false;
    }

    void Release(Person p)
    {
        if (p.Post >= 0)
        {
            _busy[p.Place * WorldGraph.PostKinds + p.Post]--;
            p.Post = -1;
        }
        if (p.Activity == Activity.Tavern) _guests[p.Place].Remove(p.Id);
    }

    /// <summary>
    /// The end of a way: what the road did to them, and what they came for if this is where they were going. False when they died on it.
    /// </summary>
    bool Arrive(Person p, long t)
    {
        var e = _g.Edges[p.Way];
        int from = p.Place;
        p.Place = p.Toward;
        p.Way = p.Toward = -1;

        int unrest = Math.Max(_threat[e.A], _threat[e.B]);
        int danger = e.Danger + unrest / 20 + _g.Regions[_g.Places[p.Place].Region].Threat / 40;
        if (p.Role == Role.Guard) danger /= 2;
        if (Keyed.Happens(H(p.Id, t, Purpose.Road, 0), danger))
        {
            long cause = _threat[p.Place] >= Rules.Danger ? _cause[p.Place] : _threat[from] >= Rules.Danger ? _cause[from] : 0;
            if (Keyed.Happens(H(p.Id, t, Purpose.Road, 1), Math.Clamp(160 - p.Bold / 10 + unrest / 10, 40, 400)))
            {
                Die(p, EventKind.KilledOnRoad, cause, 0);
                return false;
            }
            p.Coin -= p.Coin / 2;
            p.Stake = 0;
            Remember(p, Emit(EventKind.Robbed, p.Id, -1, p.Place, cause));
            if (p.Errand == Errand.Trade)
            {
                p.Errand = Errand.Home; // nothing left to sell
                p.Goal = p.Home;
            }
        }
        if (p.Place == p.Goal) Reach(p, t);
        return true;
    }

    void Reach(Person p, long t)
    {
        p.Goal = -1;
        switch (p.Errand)
        {
            case Errand.Trade:
                p.Coin += p.Stake + (int)((long)p.Stake * Demand(p.Place, t) / 2000);
                p.Stake = 0;
                TurnHome(p);
                break;
            case Errand.Flee:
                Remember(p, Emit(EventKind.TookRefuge, p.Id, p.Home, p.Place, p.Fear));
                p.Errand = Errand.None;
                break;
            case Errand.Visit:
                p.Company = (short)Math.Min(1000, p.Company + 350);
                TurnHome(p);
                break;
            case Errand.Home:
                if (p.Place != p.Home)
                {
                    TurnHome(p); // home moved while they walked
                    break;
                }
                if (p.Fear != 0)
                {
                    Remember(p, Emit(EventKind.Returned, p.Id, -1, p.Place, _cause[p.Place] != 0 ? _cause[p.Place] : p.Fear));
                    p.Fear = 0;
                }
                p.Errand = Errand.None;
                break;
        }
    }

    void TurnHome(Person p)
    {
        p.Errand = p.Place == p.Home ? Errand.None : Errand.Home;
        p.Goal = p.Place == p.Home ? -1 : p.Home;
    }

    /// <summary>
    /// How well goods sell in a place: it changes every five days.
    /// </summary>
    int Demand(int place, long t) => Keyed.Below(H(place, t / (5 * Rules.Day), Purpose.Market), 1000);

    /// <summary>
    /// Somebody chooses what to do next: every choice open to them is given a score from what they need, what they are, the hour and the
    /// place, and the best wins. The score and the runner-up are kept, so the choice can be explained (<see cref="Why"/>).
    /// </summary>
    void Decide(Person p, long t)
    {
        int hour = (int)(t / 60 % 24);
        int here = p.Place;
        bool home = here == p.Home, night = hour >= 21 || hour < 5;
        int threat = _threat[here];
        var place = _g.Places[here];
        Span<int> score = stackalloc int[8];
        int goal = -1;

        // In their own hours people go to bed out of habit and stay there; outside them, only as tiredness drives them.
        var shift = Rules.Shift(p.Role, p.Id);
        var bed = Rules.Bed(p.Role, p.Id);
        bool bedtime = Rules.Within(bed, hour);
        int tired = Rules.At(Rules.Tired, p.Rest);
        score[(int)Choice.Idle] = 120;
        score[(int)Choice.Sleep] = p.Rest < 120 ? 900 : bedtime ? Math.Max(450, tired) : tired * 350 / 1000;

        if (home && threat < 600 && Rules.PostOf(p.Role) is { } post && Rules.Within(shift, hour)
            && (p.Role == Role.Keeper ? place.PostsOf(PostKind.Tavern) > 0 : Free(here, post)))
        {
            score[(int)Choice.Work] = Math.Max(1, (620 + p.Greed / 8 - Comfort(p)) * Rules.At(Rules.Fit, p.Rest) / 1000);
        }
        if (p.Coin >= 3 && threat < 600 && Free(here, PostKind.Tavern))
        {
            score[(int)Choice.Tavern] = Rules.At(Rules.Lonely, p.Company) * (hour >= 17 ? 1000 : 300) / 1000 * (500 + p.Sociable / 2) / 1000;
        }

        if (p.Goal >= 0)
        {
            // Already going somewhere: go on, unless it is night or they can go no further.
            goal = p.Goal;
            score[(int)ChoiceOf(p.Errand)] = p.Errand == Errand.Flee ? 950 : night ? 380 : 720;
        }
        else
        {
            if (p.Role != Role.Guard && threat >= Rules.Danger && Safer(here) is >= 0 and var refuge)
            {
                score[(int)Choice.Flee] = Math.Min(1000, threat + (600 - p.Bold) / 2);
                goal = refuge;
            }
            if (!home)
            {
                // A refugee goes back when home is quiet again; anybody else away from home just goes.
                bool refugee = p.Fear != 0;
                if (!refugee || _threat[p.Home] < 150) score[(int)Choice.GoHome] = night ? 350 : refugee ? 850 : 780;
            }
            else if (threat < Rules.Danger)
            {
                if (p.Role == Role.Trader && hour is >= 5 and < 10 && p.Coin >= 20 && p.Rest >= 350 && Market(here, t) is >= 0)
                {
                    score[(int)Choice.Trade] = Math.Max(1, 760 - Comfort(p));
                }
                if (hour is >= 6 and < 13 && p.Company < 350 && FriendAway(p) >= 0) score[(int)Choice.Visit] = 300 + p.Sociable / 4;
            }
        }

        int best = 0, second = 0;
        for (int c = 0; c < score.Length; c++)
        {
            if (score[c] <= 0) continue;
            score[c] += Keyed.Below(H(p.Id, t, Purpose.Decide, c), 40);
            if (score[c] > score[best])
            {
                second = best;
                best = c;
            }
            else if (c != best && (second == best || score[c] > score[second]))
            {
                second = c;
            }
        }
        p.Chose = (Choice)best;
        p.Score = (short)score[best];
        p.Second = (Choice)second;
        p.SecondScore = (short)(second == best ? 0 : score[second]);

        switch (p.Chose)
        {
            case Choice.Sleep:
            {
                int rate = home || Take(p, PostKind.Bed) ? 110 : 60;
                int needed = (1000 - p.Rest) * 60 / rate;
                if (bedtime) needed = Math.Max(needed, Rules.Left(bed, hour) - (int)(t % 60));
                Begin(p, t, Activity.Sleep, Math.Clamp(needed, 120, 540));
                break;
            }
            case Choice.Work:
                if (p.Role != Role.Keeper) Take(p, Rules.PostOf(p.Role)!.Value);
                Begin(p, t, Activity.Work, Math.Clamp(Rules.Left(shift, hour) - (int)(t % 60), 60, 240));
                break;
            case Choice.Tavern:
                Meet(p, t);
                _guests[here].Add(p.Id);
                Begin(p, t, Activity.Tavern, 120);
                break;
            case Choice.Flee:
                if (p.Goal < 0)
                {
                    p.Errand = Errand.Flee;
                    p.Goal = goal;
                    p.Fear = _cause[here];
                    Remember(p, Emit(EventKind.Fled, p.Id, goal, here, _cause[here]));
                }
                Walk(p, t);
                break;
            case Choice.GoHome:
                p.Errand = Errand.Home;
                p.Goal = p.Home;
                Walk(p, t);
                break;
            case Choice.Trade:
                if (p.Goal < 0)
                {
                    p.Errand = Errand.Trade;
                    p.Goal = Market(here, t);
                    p.Stake = Math.Min(300, p.Coin * 3 / 4); // what one person carries
                    p.Coin -= p.Stake;
                }
                Walk(p, t);
                break;
            case Choice.Visit:
                if (p.Goal < 0)
                {
                    p.Errand = Errand.Visit;
                    p.Goal = FriendAway(p);
                }
                Walk(p, t);
                break;
            default:
                Begin(p, t, Activity.Idle, 60);
                break;
        }
    }

    /// <summary>
    /// How much less somebody cares to earn for the coin they already have: the comfortable work less, and spend.
    /// </summary>
    static int Comfort(Person p) => Math.Min(500, p.Coin / 6);

    static Choice ChoiceOf(Errand errand) => errand switch
    {
        Errand.Trade => Choice.Trade,
        Errand.Flee => Choice.Flee,
        Errand.Visit => Choice.Visit,
        _ => Choice.GoHome,
    };

    void Begin(Person p, long t, Activity activity, int minutes)
    {
        p.Activity = activity;
        p.Since = t;
        p.Until = t + minutes;
        _due.Enqueue(p.Id, (p.Until, p.Id));
    }

    /// <summary>
    /// Sets somebody on the next way towards their goal. With no way there (a road was cut), the journey is given up: goods go back into the
    /// purse, and they wait where they are.
    /// </summary>
    void Walk(Person p, long t)
    {
        if (!_trees.TryGetValue(p.Place, out var tree)) _trees[p.Place] = tree = _g.Tree(p.Place, _closed);
        var route = _g.Follow(tree, p.Place, p.Goal);
        if (route is null || route.Length == 0)
        {
            p.Goal = -1;
            p.Coin += p.Stake;
            p.Stake = 0;
            p.Errand = Errand.None;
            if (p.Place == p.Home) p.Fear = 0; // never got away: not a refugee
            Begin(p, t, Activity.Idle, 60);
            return;
        }
        var e = _g.Edges[route[0]];
        p.Way = e.Id;
        p.Toward = e.Other(p.Place);
        Begin(p, t, Activity.Travel, (int)Math.Max(1, (e.Cost + 10L * _s.Speed - 1) / (10L * _s.Speed)));
    }

    bool Free(int place, PostKind kind)
    {
        int posts = _g.Places[place].PostsOf(kind);
        return kind == PostKind.Tavern ? _guests[place].Count < posts : _busy[place * WorldGraph.PostKinds + (int)kind] < posts;
    }

    bool Take(Person p, PostKind kind)
    {
        if (!Free(p.Place, kind)) return false;
        _busy[p.Place * WorldGraph.PostKinds + (int)kind]++;
        p.Post = (sbyte)kind;
        return true;
    }

    /// <summary>
    /// The neighbour to flee to: clearly quieter than here, the quietest of them, the nearest among equals. -1 when nowhere near is.
    /// </summary>
    int Safer(int here)
    {
        int best = -1;
        foreach (int way in _g.WaysFrom(here))
        {
            if (_closed[way]) continue;
            int o = _g.Edges[way].Other(here);
            if (_threat[o] > _threat[here] - 150) continue;
            if (best < 0 || _threat[o] < _threat[best]) best = o; // ways come nearest id first; equal threat keeps the first
        }
        return best;
    }

    /// <summary>
    /// Where a trader would take goods today: the place within two ways where they sell best, less the walk, the danger and any unrest
    /// there. -1 when nowhere is worth the journey.
    /// </summary>
    int Market(int here, long t)
    {
        int best = -1, worth = 299;
        foreach (int first in _g.WaysFrom(here))
        {
            if (_closed[first]) continue;
            var a = _g.Edges[first];
            int near = a.Other(here);
            Consider(near, a.Cost, a.Danger);
            foreach (int next in _g.WaysFrom(near))
            {
                if (_closed[next]) continue;
                var b = _g.Edges[next];
                int far = b.Other(near);
                if (far != here) Consider(far, a.Cost + b.Cost, a.Danger + b.Danger);
            }
        }
        return best;

        void Consider(int to, long cost, int danger)
        {
            if (_g.Places[to].PostsOf(PostKind.Market) == 0) return;
            int w = Demand(to, t) - (int)(cost / 200) - danger * 6 - _threat[to] / 2;
            if (w > worth || (w == worth && best >= 0 && to < best))
            {
                best = to;
                worth = w;
            }
        }
    }

    /// <summary>
    /// The home of the first living friend or kin who lives one open way from here, or -1.
    /// </summary>
    int FriendAway(Person p)
    {
        foreach (var b in p.Bonds)
        {
            if (!_people.TryGetValue(b.Other, out var o) || o.Home == p.Place) continue;
            foreach (int way in _g.WaysFrom(p.Place))
            {
                if (!_closed[way] && _g.Edges[way].Other(p.Place) == o.Home) return o.Home;
            }
        }
        return -1;
    }

    // ---- bonds ----

    /// <summary>
    /// How much <paramref name="p"/> cares for <paramref name="other"/>, 0 when not at all.
    /// </summary>
    static int Bound(Person p, int other)
    {
        foreach (var b in p.Bonds)
        {
            if (b.Other == other) return b.Strength;
        }
        return 0;
    }

    /// <summary>
    /// True when somebody can care for one more: a free place among their bonds, or one held by the dead.
    /// </summary>
    bool HasRoom(Person p)
    {
        if (p.Bonds.Count < _s.RelationCap) return true;
        int dead = p.Bonds.FindIndex(b => !_people.ContainsKey(b.Other));
        if (dead < 0) return false;
        p.Bonds.RemoveAt(dead);
        return true;
    }

    /// <summary>
    /// Sitting down in a tavern, somebody falls in with one of those already there: each comes to care a little more for the other, and
    /// past a point they are friends.
    /// </summary>
    void Meet(Person p, long t)
    {
        var guests = _guests[p.Place];
        if (guests.Count == 0) return;
        var o = _people[guests[Keyed.Below(H(p.Id, t, Purpose.Pair), guests.Count)]];
        bool friends = Warm(p, o.Id) | Warm(o, p.Id);
        if (friends) Emit(EventKind.Befriended, Math.Min(p.Id, o.Id), Math.Max(p.Id, o.Id), p.Place, 0);
    }

    /// <summary>
    /// True when this meeting is the one that makes <paramref name="other"/> a friend.
    /// </summary>
    bool Warm(Person p, int other)
    {
        const int step = 60, friend = 300;
        for (int i = 0; i < p.Bonds.Count; i++)
        {
            var b = p.Bonds[i];
            if (b.Other != other) continue;
            bool became = !b.Kin && b.Strength < friend && b.Strength + step >= friend;
            b.Strength = (short)Math.Min(1000, b.Strength + step);
            p.Bonds[i] = b;
            return became;
        }
        if (HasRoom(p)) p.Bonds.Add(new Bond { Other = other, Strength = step });
        return false;
    }

    // ---- endings ----

    /// <summary>
    /// Somebody dies. Those who cared for them learn of it and mourn; kin of somebody killed, if they are bold, take up arms.
    /// </summary>
    void Die(Person p, EventKind how, long cause, long tag)
    {
        long death = Gone(p, how, cause, tag);
        bool killed = how is EventKind.KilledOnRoad or EventKind.KilledInFall or EventKind.Slain;
        foreach (var b in p.Bonds)
        {
            if (!_people.TryGetValue(b.Other, out var o) || Bound(o, p.Id) == 0) continue;
            Remember(o, Emit(EventKind.Mourned, o.Id, p.Id, o.Place, death));
            o.Company = (short)Math.Max(0, o.Company - 300);
            if (killed && b.Kin && o.Bold >= 650 && o.Role != Role.Guard && GuardsOf(o.Home) < 2 * _g.Places[o.Home].PostsOf(PostKind.Gate))
            {
                o.Role = Role.Guard;
                Remember(o, Emit(EventKind.TookUpArms, o.Id, p.Id, o.Place, death));
            }
        }
    }

    /// <summary>
    /// The guards among a place's followed residents. A town arms no more than its gates can use, by day and by night.
    /// </summary>
    int GuardsOf(int place)
    {
        int n = 0;
        foreach (int id in _residents[place])
        {
            if (_people[id].Role == Role.Guard) n++;
        }
        return n;
    }

    /// <summary>
    /// Takes somebody out of the world, dead or gone, and remembers them. Returns the event.
    /// </summary>
    long Gone(Person p, EventKind how, long cause, long tag)
    {
        long ev = Emit(how, p.Id, -1, p.Place, cause, tag);
        Release(p);
        _residents[p.Home].Remove(p.Id);
        _people.Remove(p.Id);
        _departed.Enqueue(new Departed(p.Id, p.Home, p.Born, _now, how));
        while (_departed.Count > _s.DepartedCap) _departed.Dequeue();
        return ev;
    }

    long Emit(EventKind kind, int actor, int other, int place, long cause, long tag = 0)
    {
        long id = _nextEvent++;
        _chronicle.Enqueue(new LifeEvent(id, _now, kind, actor, other, place, cause, tag));
        while (_chronicle.Count > _s.ChronicleCap) _chronicle.Dequeue();
        _counts[(int)kind]++;
        return id;
    }

    void Remember(Person p, long ev)
    {
        if (_s.MemoryCap == 0) return;
        p.Memory.Add(ev);
        if (p.Memory.Count > _s.MemoryCap) p.Memory.RemoveAt(0);
    }
}
