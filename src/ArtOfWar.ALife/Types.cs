namespace ArtOfWar.ALife;

/// <summary>
/// What somebody is in their town. It gives them a place of work (<see cref="Rules.PostOf"/>) and the hours they keep.
/// </summary>
public enum Role : byte
{
    Drifter,
    Farmer,
    Miner,
    Artisan,
    Trader,
    Guard,
    Keeper,
}

public enum Activity : byte
{
    Idle,
    Sleep,
    Work,
    Tavern,
    Travel,
}

/// <summary>
/// What somebody can choose to do next. Each choice that takes them out of town is a journey with an <see cref="Errand"/>.
/// </summary>
public enum Choice : byte
{
    Idle,
    Sleep,
    Work,
    Tavern,
    Flee,
    GoHome,
    Trade,
    Visit,
}

/// <summary>
/// Why somebody is on the road, or away from home.
/// </summary>
public enum Errand : byte
{
    None,
    Trade,
    Flee,
    Home,
    Visit,
}

/// <summary>
/// Something that happened. Every kind is counted for ever; the events themselves are kept up to <see cref="LifeSettings.ChronicleCap"/>.
/// The numbers are saved: add kinds at the end.
/// </summary>
public enum EventKind : byte
{
    /// <summary>
    /// One of a town's nameless many became somebody the world follows.
    /// </summary>
    CameOfAge,
    DiedOfAge,
    KilledOnRoad,

    /// <summary>
    /// Died when their town had fewer left alive than the world followed there, in danger.
    /// </summary>
    KilledInFall,

    /// <summary>
    /// Killed where a game showed them, by what happened there (<see cref="Command.Kill"/>).
    /// </summary>
    Slain,
    Robbed,

    /// <summary>
    /// Left a town in danger. <see cref="LifeEvent.Other"/> is the place they made for.
    /// </summary>
    Fled,

    /// <summary>
    /// Reached the place they fled to. <see cref="LifeEvent.Other"/> is the home they left.
    /// </summary>
    TookRefuge,
    Returned,

    /// <summary>
    /// Moved home because their town holds fewer people now. <see cref="LifeEvent.Other"/> is the new home.
    /// </summary>
    Migrated,

    /// <summary>
    /// Left the map: their town shrank and no town near had room.
    /// </summary>
    Left,

    /// <summary>
    /// Two people became friends. <see cref="LifeEvent.Other"/> is the second of them.
    /// </summary>
    Befriended,

    /// <summary>
    /// Learned that <see cref="LifeEvent.Other"/>, kin or friend, is dead.
    /// </summary>
    Mourned,

    /// <summary>
    /// Became a guard after kin died by violence.
    /// </summary>
    TookUpArms,
    ThreatRose,
    ThreatEased,

    /// <summary>
    /// A place changed hands. <see cref="LifeEvent.Other"/> is its new owner as the host numbers them, -1 for nobody.
    /// </summary>
    OwnerChanged,

    /// <summary>
    /// A way was cut. <see cref="LifeEvent.Place"/> and <see cref="LifeEvent.Other"/> are its two ends.
    /// </summary>
    RoadClosed,
    RoadOpened,

    /// <summary>
    /// A place came to hold fewer people than the world followed there: some of them died of it, moved or left.
    /// </summary>
    Dwindled,
}

/// <summary>
/// One thing that happened: who (<paramref name="Actor"/>, a person, or -1 when it happened to a place), to or with what
/// (<paramref name="Other"/>, a person or a place as the kind says, or -1), where, when, and because of which earlier event
/// (<paramref name="Cause"/>, 0 for none). <paramref name="Tag"/> is whatever the host passed with the command that began it, so a host can
/// tie a flight from a town to its own record of the siege.
/// </summary>
public readonly record struct LifeEvent(long Id, long Minute, EventKind Kind, int Actor, int Other, int Place, long Cause, long Tag);

/// <summary>
/// What the host says of a place: how many live there in all (the nameless and the followed together), who holds it (the host's own number,
/// -1 for nobody) and how dangerous it is now, 0 to 1000.
/// </summary>
public readonly record struct PlaceState(int Population, int Owner, int Threat);

public enum CommandKind : byte
{
    SetPlace,
    SetRoad,
    Kill,
}

/// <summary>
/// Something the host tells the world, to take effect at <paramref name="Minute"/>. Everything from outside comes in as one of these, so a
/// world's whole course is its seed, its map and its commands.
/// </summary>
public readonly record struct Command(long Minute, CommandKind Kind, int Target, int A, int B, int C, long Tag)
{
    /// <summary>
    /// A place's people, owner and danger as they are from <paramref name="minute"/> on.
    /// </summary>
    public static Command SetPlace(long minute, int place, PlaceState state, long tag = 0)
        => new(minute, CommandKind.SetPlace, place, state.Population, state.Owner, state.Threat, tag);

    /// <summary>
    /// A way cut, or opened again.
    /// </summary>
    public static Command SetRoad(long minute, int way, bool open, long tag = 0) => new(minute, CommandKind.SetRoad, way, open ? 1 : 0, 0, 0, tag);

    /// <summary>
    /// Somebody died where a game showed them.
    /// </summary>
    public static Command Kill(long minute, int person, long tag = 0) => new(minute, CommandKind.Kill, person, 0, 0, 0, tag);
}

/// <summary>
/// How a world of people is set up. All of it is saved with the world; none of it may change while the world runs.
/// </summary>
public sealed record LifeSettings
{
    public ulong Seed { get; init; } = 1;

    /// <summary>
    /// How many of each thousand inhabitants the world follows by name.
    /// </summary>
    public int NamedPerMille { get; init; } = 50;

    /// <summary>
    /// The most people followed in one place, however many live there.
    /// </summary>
    public int NamedCap { get; init; } = 40;

    public int ChronicleCap { get; init; } = 4096;

    /// <summary>
    /// How many of the dead and gone are remembered by name.
    /// </summary>
    public int DepartedCap { get; init; } = 512;

    public int MemoryCap { get; init; } = 8;

    public int RelationCap { get; init; } = 6;

    /// <summary>
    /// Paces walked in a minute on a road.
    /// </summary>
    public int Speed { get; init; } = 2;

    /// <summary>
    /// The shortest and longest life, in days.
    /// </summary>
    public int MinLife { get; init; } = 500;

    public int MaxLife { get; init; } = 1400;
}

/// <summary>
/// Somebody one cares for: kin from the start, or a friend made over time.
/// </summary>
struct Bond
{
    public int Other;
    public bool Kin;
    public short Strength;
}

/// <summary>
/// One person. Everything here is saved and hashed. A game shows them when a player is near and tells the world what happened to them; it
/// never owns them.
/// </summary>
sealed class Person
{
    public int Id;

    /// <summary>
    /// The days they were born and will die of age, if nothing else kills them first.
    /// </summary>
    public int Born, Dies;

    public int Home;
    public Role Role;

    /// <summary>
    /// What they are like, 0 to 1000, fixed for life.
    /// </summary>
    public short Bold, Greed, Sociable;

    /// <summary>
    /// How rested they are and how much company they have had, 0 to 1000, and the coin they carry.
    /// </summary>
    public short Rest, Company;

    public int Coin;

    public Activity Activity;

    /// <summary>
    /// When what they do now began, and when it ends: their next decision.
    /// </summary>
    public long Since, Until;

    /// <summary>
    /// Where they are; on the road, the place they left.
    /// </summary>
    public int Place;

    /// <summary>
    /// The way they walk and the place at its end, or -1 when they are somewhere.
    /// </summary>
    public int Way = -1, Toward = -1;

    /// <summary>
    /// Where their journey ends, or -1.
    /// </summary>
    public int Goal = -1;

    public Errand Errand;

    /// <summary>
    /// Coin a trader has put into goods on this journey.
    /// </summary>
    public int Stake;

    /// <summary>
    /// The event that drove them from home (0 when they are not a refugee).
    /// </summary>
    public long Fear;

    /// <summary>
    /// The post they hold where they are (a <see cref="PostKind"/>), or -1.
    /// </summary>
    public sbyte Post = -1;

    /// <summary>
    /// The last decision, kept so anybody can ask why: what won, with what score, and what came second.
    /// </summary>
    public Choice Chose, Second;

    public short Score, SecondScore;

    public List<Bond> Bonds = [];

    /// <summary>
    /// Events they remember, oldest first.
    /// </summary>
    public List<long> Memory = [];

    public bool OnRoad => Way >= 0;
}

/// <summary>
/// Where somebody is at a minute: at <paramref name="Place"/>, or on <paramref name="Way"/> from <paramref name="Place"/> to
/// <paramref name="Toward"/>, <paramref name="PerMille"/> thousandths along it. A game turns it into a point of its own map.
/// </summary>
public readonly record struct Position(int Place, int Way, int Toward, int PerMille)
{
    public bool OnRoad => Way >= 0;
}

/// <summary>
/// Somebody who died or left, as they are remembered.
/// </summary>
public readonly record struct Departed(int Id, int Home, int Born, long Minute, EventKind How);
