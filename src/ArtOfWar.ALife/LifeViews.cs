namespace ArtOfWar.ALife;

/// <summary>
/// Somebody as they are now, for a game, an inspector or a chronicle to show. A copy: changing it changes nobody.
/// </summary>
public sealed record PersonView(
    int Id, string Name, Role Role, int Home, int AgeDays, Activity Activity, Position Position, Errand Errand, int Goal, bool Refugee,
    int Rest, int Company, int Coin, int Bold, int Greed, int Sociable,
    Choice Chose, int Score, Choice Second, int SecondScore, long Since, long Until,
    IReadOnlyList<(int Other, bool Kin, int Strength)> Bonds, IReadOnlyList<long> Memory);

/// <summary>
/// The world counted: what a long run is watched by.
/// </summary>
public sealed record Census(
    long Minute, int People, int Nameless, int OnRoad, int Refugees, int AwayFromHome, long Coin, int MeanAgeDays, long Decisions, long Events,
    IReadOnlyDictionary<Role, int> ByRole, IReadOnlyDictionary<Activity, int> ByActivity, IReadOnlyDictionary<EventKind, long> ByEvent);

public sealed partial class Life
{
    // Everything here only reads. A host may call any of it at any moment, as often as it likes, and the world runs on exactly as it would have.

    public LifeSettings Settings => _s;

    public WorldGraph Graph => _g;

    /// <summary>
    /// The world's minute: 1440 to a day, counted from the world's beginning.
    /// </summary>
    public long Now => _now;

    public int Count => _people.Count;

    /// <summary>
    /// Decisions people have taken since the world began.
    /// </summary>
    public long Decisions => _decisions;

    /// <summary>
    /// The id the next event will have: a host that remembers it can later ask for what happened since (<see cref="EventsSince"/>).
    /// </summary>
    public long NextEvent => _nextEvent;

    /// <summary>
    /// Everybody alive, lowest id first.
    /// </summary>
    public IReadOnlyList<int> People()
    {
        var ids = _people.Keys.ToArray();
        Array.Sort(ids);
        return ids;
    }

    public bool Alive(int id) => _people.ContainsKey(id);

    public PersonView? Look(int id)
    {
        if (!_people.TryGetValue(id, out var p)) return null;
        return new PersonView(p.Id, Rules.Name(_s.Seed, p.Id), p.Role, p.Home, (int)(_now / Rules.Day) - p.Born, p.Activity, Where(p), p.Errand, p.Goal,
            p.Fear != 0 && p.Place != p.Home, p.Rest, p.Company, p.Coin, p.Bold, p.Greed, p.Sociable, p.Chose, p.Score, p.Second, p.SecondScore,
            p.Since, p.Until, [.. p.Bonds.Select(b => (b.Other, b.Kin, (int)b.Strength))], [.. p.Memory]);
    }

    /// <summary>
    /// Where somebody is this minute, worked out from when they set off and when they arrive; null for nobody.
    /// </summary>
    public Position? Where(int id) => _people.TryGetValue(id, out var p) ? Where(p) : null;

    Position Where(Person p)
    {
        if (!p.OnRoad) return new Position(p.Place, -1, -1, 0);
        long whole = Math.Max(1, p.Until - p.Since);
        return new Position(p.Place, p.Way, p.Toward, (int)Math.Clamp((_now - p.Since) * 1000 / whole, 0, 1000));
    }

    /// <summary>
    /// Who is in a place this minute (not those on a way out of it), lowest id first: what a game near that place has to show.
    /// </summary>
    public IReadOnlyList<int> At(int place)
    {
        var ids = _people.Values.Where(p => !p.OnRoad && p.Place == place).Select(p => p.Id).ToArray();
        Array.Sort(ids);
        return ids;
    }

    /// <summary>
    /// Who is walking a way this minute, lowest id first.
    /// </summary>
    public IReadOnlyList<int> On(int way)
    {
        var ids = _people.Values.Where(p => p.Way == way).Select(p => p.Id).ToArray();
        Array.Sort(ids);
        return ids;
    }

    public PlaceState PlaceNow(int place) => new(_pop[place], _owner[place], _threat[place]);

    /// <summary>
    /// How many of a place's inhabitants the world follows by name. They count there wherever they are.
    /// </summary>
    public int Residents(int place) => _residents[place].Count;

    /// <summary>
    /// The rest of a place's inhabitants: a number. Negative only between a fall in population and the next midnight.
    /// </summary>
    public int Nameless(int place) => _pop[place] - _residents[place].Count;

    public bool Closed(int way) => _closed[way];

    /// <summary>
    /// How many posts of a kind are taken in a place.
    /// </summary>
    public int Taken(int place, PostKind kind) => kind == PostKind.Tavern ? _guests[place].Count : _busy[place * WorldGraph.PostKinds + (int)kind];

    /// <summary>
    /// The events still kept, oldest first.
    /// </summary>
    public IReadOnlyList<LifeEvent> Chronicle() => [.. _chronicle];

    /// <summary>
    /// The kept events from <paramref name="id"/> on, oldest first.
    /// </summary>
    public IReadOnlyList<LifeEvent> EventsSince(long id) => [.. _chronicle.Where(e => e.Id >= id)];

    public long Happened(EventKind kind) => _counts[(int)kind];

    /// <summary>
    /// The dead and gone still remembered, oldest first.
    /// </summary>
    public IReadOnlyList<Departed> Remembered() => [.. _departed];

    public string NameOf(int person) => Rules.Name(_s.Seed, person);

    /// <summary>
    /// Why somebody does what they do now, in a sentence: what they chose, how strongly, and over what.
    /// </summary>
    public string Why(int id)
    {
        if (!_people.TryGetValue(id, out var p)) return $"{NameOf(id)} is not among the living.";
        string where = p.OnRoad ? $"on the way from {_g.Places[p.Place].Name} to {_g.Places[p.Toward].Name}" : $"in {_g.Places[p.Place].Name}";
        string need = $"rest {p.Rest}, company {p.Company}, coin {p.Coin}";
        string over = p.SecondScore > 0 ? $" over {Words(p.Second)} ({p.SecondScore})" : "";
        string because = p.Chose switch
        {
            Choice.Flee => $", because {_g.Places[p.Home].Name} is not safe",
            Choice.GoHome when p.Fear != 0 => ", because home is quiet again",
            Choice.Trade when p.Goal >= 0 => $", with {p.Stake} coin of goods for {_g.Places[p.Goal].Name}",
            _ => "",
        };
        return $"{NameOf(id)}, {p.Role.ToString().ToLowerInvariant()} of {_g.Places[p.Home].Name}, is {where}: chose to {Words(p.Chose)} ({p.Score}){over}{because}; {need}.";
    }

    static string Words(Choice c) => c switch
    {
        Choice.Idle => "pass the time",
        Choice.Sleep => "sleep",
        Choice.Work => "work",
        Choice.Tavern => "sit in the tavern",
        Choice.Flee => "flee",
        Choice.GoHome => "go home",
        Choice.Trade => "trade",
        _ => "visit a friend",
    };

    /// <summary>
    /// An event in words.
    /// </summary>
    public string Tell(LifeEvent e)
    {
        string who = e.Actor >= 0 ? NameOf(e.Actor) : "";
        string at = e.Place >= 0 && e.Place < _g.Places.Count ? _g.Places[e.Place].Name : "nowhere";
        string place(int id) => id >= 0 && id < _g.Places.Count ? _g.Places[id].Name : "nowhere";
        string text = e.Kind switch
        {
            EventKind.CameOfAge => $"{who} came of age in {at}",
            EventKind.DiedOfAge => $"{who} died of age in {at}",
            EventKind.KilledOnRoad => $"{who} was killed on the road near {at}",
            EventKind.KilledInFall => $"{who} was killed when {at} fell on hard days",
            EventKind.Slain => $"{who} was slain in {at}",
            EventKind.Robbed => $"{who} was robbed on the road near {at}",
            EventKind.Fled => $"{who} fled {at} for {place(e.Other)}",
            EventKind.TookRefuge => $"{who} took refuge in {at}, out of {place(e.Other)}",
            EventKind.Returned => $"{who} came home to {at}",
            EventKind.Migrated => $"{who} left {at} to live in {place(e.Other)}",
            EventKind.Left => $"{who} left {at} and was not seen again",
            EventKind.Befriended => $"{who} and {NameOf(e.Other)} became friends in {at}",
            EventKind.Mourned => $"{who} mourned {NameOf(e.Other)}",
            EventKind.TookUpArms => $"{who} took up arms after {NameOf(e.Other)} was killed",
            EventKind.ThreatRose => $"{at} grew dangerous",
            EventKind.ThreatEased => $"{at} grew quieter",
            EventKind.OwnerChanged => $"{at} changed hands",
            EventKind.RoadClosed => $"the way between {at} and {place(e.Other)} was cut",
            EventKind.RoadOpened => $"the way between {at} and {place(e.Other)} was opened",
            EventKind.Dwindled => $"{at} lost many of its people",
            _ => e.Kind.ToString(),
        };
        return $"day {e.Minute / Rules.Day}, {e.Minute / 60 % 24:00}:{e.Minute % 60:00}: {text}";
    }

    /// <summary>
    /// The chain of causes behind an event, nearest first, as far back as the chronicle still holds them.
    /// </summary>
    public IReadOnlyList<LifeEvent> Because(long id)
    {
        var chain = new List<LifeEvent>();
        var kept = _chronicle.ToDictionary(e => e.Id);
        while (kept.TryGetValue(id, out var e) && e.Cause != 0 && kept.TryGetValue(e.Cause, out var cause))
        {
            chain.Add(cause);
            id = cause.Id;
        }
        return chain;
    }

    public Census TakeCensus()
    {
        var roles = new SortedDictionary<Role, int>();
        var doing = new SortedDictionary<Activity, int>();
        int road = 0, refugees = 0, away = 0, nameless = 0;
        long coin = 0, age = 0;
        int day = (int)(_now / Rules.Day);
        foreach (var p in _people.Values)
        {
            roles[p.Role] = roles.GetValueOrDefault(p.Role) + 1;
            doing[p.Activity] = doing.GetValueOrDefault(p.Activity) + 1;
            if (p.OnRoad) road++;
            if (p.OnRoad || p.Place != p.Home) away++;
            if (p.Fear != 0 && p.Place != p.Home) refugees++;
            coin += p.Coin + p.Stake;
            age += day - p.Born;
        }
        for (int i = 0; i < _pop.Length; i++) nameless += Math.Max(0, _pop[i] - _residents[i].Count);
        var events = new SortedDictionary<EventKind, long>();
        for (int k = 0; k < EventKinds; k++)
        {
            if (_counts[k] > 0) events[(EventKind)k] = _counts[k];
        }
        return new Census(_now, _people.Count, nameless, road, refugees, away, coin, _people.Count == 0 ? 0 : (int)(age / _people.Count), _decisions,
            _nextEvent - 1, roles, doing, events);
    }
}
