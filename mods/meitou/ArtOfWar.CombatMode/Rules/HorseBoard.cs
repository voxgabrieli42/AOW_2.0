// The horse board: what the running world tells every player's game about horses. The world that runs the horses makes one whenever
// something changed (twice a second, and at once when something happened); the game's snapshot carries it to the interface, and from a server
// to the games of the players who joined (Sim/HorseBoardCodec.cs), where nothing else of the mod's running world exists. Plain values only,
// so the tests read and write it without the game.
using System.Globalization;

namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// What a horse wears on its back.
/// </summary>
public enum SaddleKind : byte
{
    None,

    /// <summary>A riding saddle.</summary>
    Plain,

    /// <summary>Barding: a war saddle with armour.</summary>
    War,
}

/// <summary>
/// The two kinds of horse dealer.
/// </summary>
public enum DealerKind : byte
{
    /// <summary>A stable with its house, in a town.</summary>
    Stable,

    /// <summary>Nomads who camp beside their wagon.</summary>
    Nomads,
}

/// <summary>
/// Something that happened to somebody handling a horse, for the player's notice line.
/// </summary>
public enum HorseMoment : byte
{
    /// <summary>The horse noticed whoever crept up on it.</summary>
    SawYou,

    /// <summary>Somebody else came near a horse that was being ridden out.</summary>
    Spooked,

    GotOn,
    TryAgain,
    Thrown,
    Tamed,

    /// <summary>A horse was sold to a dealer for <see cref="BoardEvent.Amount"/>.</summary>
    Sold,

    /// <summary>A dealer would not take the horse: no room for more.</summary>
    NoRoom,

    /// <summary>The horse gave in, and the player's squads had no place for it.</summary>
    NoPlace,

    /// <summary>The character was told to leave the horse it was at.</summary>
    LetBe,

    /// <summary>Somebody else is at the horse: another of the players' people, or a horse trainer who has it in hand.</summary>
    Taken,

    /// <summary>The horse belongs to somebody by now.</summary>
    NotWild,

    /// <summary>The horse died, or is no longer in the loaded world.</summary>
    Gone,

    /// <summary>The character went down or into a fight while it was at the horse.</summary>
    BrokenOff,

    /// <summary>A horse was bought from a dealer for <see cref="BoardEvent.Amount"/>.</summary>
    Bought,

    /// <summary>The buyer has less than the horse costs.</summary>
    NoMoney,

    /// <summary>The horse's price is no longer the one the player was shown.</summary>
    OtherPrice,

    /// <summary>The dealer is not near enough to close a deal.</summary>
    TooFar,

    /// <summary>Somebody would ride a horse that wears no saddle.</summary>
    NoSaddle,

    /// <summary>The horse that was being crept up on took fright at somebody else.</summary>
    Startled,
}

/// <summary>
/// One horse of the loaded world.
/// </summary>
/// <param name="Noticed">What a wild horse has noticed of the people near it: 0 nothing, 1 it bolts.</param>
/// <param name="Size">Its build against an average horse of its age (1).</param>
/// <param name="Beauty">0 to 100.</param>
/// <param name="Worth">What it is worth in cats.</param>
/// <param name="Dealer">The index in <see cref="HorseBoard.Dealers"/> of the dealer who has it for sale; -1 none.</param>
/// <param name="RiderSlot">Who is on its back (-1 nobody).</param>
public sealed record BoardHorse(int Slot, int Generation, float Age, float Experience, float Speed, float Strength, float Fear, float Seasoned,
    float BreedSpeed, float BreedStrength, bool Wild, bool Bolting, float Noticed, float Size, float Beauty, long Worth, SaddleKind Saddle, int Dealer,
    int RiderSlot, int RiderGeneration);

/// <summary>
/// One of the players' people: how well they handle horses and sneak, and the wild horse they are at (slot -1: none).
/// </summary>
/// <param name="Try">Which try of riding the horse out this is (1 the first; 0 while still creeping up).</param>
public sealed record BoardHandler(int Slot, int Generation, float Whisperer, float Stealth, int HorseSlot, int HorseGeneration, bool Riding, int Try);

/// <summary>
/// A horse dealer in the loaded world: who to talk to, where, how many more horses they take and what share of a horse's worth they pay.
/// </summary>
public sealed record BoardDealer(int Slot, int Generation, DealerKind Kind, string Name, float X, float Z, int Room, float Pays);

/// <summary>
/// Something that happened, numbered in the order it happened.
/// </summary>
public sealed record BoardEvent(long Serial, long Tick, int Slot, int Generation, HorseMoment What, int OtherSlot, int OtherGeneration, long Amount);

/// <summary>
/// The board of one moment. It never changes once made.
/// </summary>
public sealed record HorseBoard(long Tick, IReadOnlyList<BoardHorse> Horses, IReadOnlyList<BoardHandler> Handlers, IReadOnlyList<BoardDealer> Dealers,
    IReadOnlyList<BoardEvent> Events)
{
    /// <summary>
    /// The first bytes of a packed board: its name and the version of its layout.
    /// </summary>
    public const uint Format = 0x31424841; // "AHB1"

    /// <summary>
    /// More of anything than a loaded world holds: a count above it is no board's.
    /// </summary>
    const int Most = 20_000;

    public static HorseBoard Empty { get; } = new(0, [], [], [], []);

    byte[]? _packed;
    Dictionary<(int, int), BoardHorse>? _horses;
    Dictionary<(int, int), BoardHandler>? _handlers;

    /// <summary>
    /// A copy with something changed (<c>with</c>) packs and looks up afresh: what the original worked out is not the copy's.
    /// </summary>
    HorseBoard(HorseBoard original) => (Tick, Horses, Handlers, Dealers, Events) = (original.Tick, original.Horses, original.Handlers, original.Dealers, original.Events);

    /// <summary>
    /// The board as bytes, made once: a server sends it with every snapshot and it changes far less often.
    /// </summary>
    public byte[] Packed => _packed ??= Pack();

    public BoardHorse? Horse(int slot, int generation) =>
        (_horses ??= Horses.ToDictionary(h => (h.Slot, h.Generation))).GetValueOrDefault((slot, generation));

    public BoardHandler? Handler(int slot, int generation) =>
        (_handlers ??= Handlers.ToDictionary(h => (h.Slot, h.Generation))).GetValueOrDefault((slot, generation));

    /// <summary>
    /// The events a game that has shown everything up to <paramref name="serial"/> has still to show, oldest first.
    /// </summary>
    public IEnumerable<BoardEvent> EventsAfter(long serial) => Events.Where(e => e.Serial > serial).OrderBy(e => e.Serial);

    /// <summary>
    /// The notice line for a moment.
    /// </summary>
    public static string Line(HorseMoment moment, long amount) => moment switch
    {
        HorseMoment.SawYou => "The horse saw you coming and bolted",
        HorseMoment.Startled => "Somebody else came near and the horse bolted",
        HorseMoment.Spooked => "Somebody came too near: the horse is spooked and throws its rider",
        HorseMoment.GotOn => "On its back: hold on",
        HorseMoment.TryAgain => "It has not given in yet: trying again",
        HorseMoment.Thrown => "Thrown: the horse bolts",
        HorseMoment.Tamed => "The horse is tamed: it is yours",
        HorseMoment.Sold => string.Create(CultureInfo.InvariantCulture, $"Horse sold for c.{amount:N0}"),
        HorseMoment.NoRoom => "They have no room for another horse",
        HorseMoment.NoPlace => "No room among your people for another animal: the horse goes free",
        HorseMoment.LetBe => "You let the horse be",
        HorseMoment.Taken => "Somebody else is at that horse already",
        HorseMoment.NotWild => "That horse is somebody's already",
        HorseMoment.Gone => "The horse is gone",
        HorseMoment.BrokenOff => "No time for the horse now: the taming is broken off",
        HorseMoment.Bought => string.Create(CultureInfo.InvariantCulture, $"Horse bought for c.{amount:N0}"),
        HorseMoment.NoMoney => "You cannot pay for that horse",
        HorseMoment.OtherPrice => "The price is another one by now: look again",
        HorseMoment.TooFar => "The dealer is too far away",
        HorseMoment.NoSaddle => "That horse has no saddle: buy one from a horse dealer or make one, and put it in the horse's pack slot",
        _ => "",
    };

    /// <summary>
    /// Who of a selection does something about a horse: the first who is one of the players' people. The game selects a horse that was just named,
    /// and a horse tames and buys nothing.
    /// </summary>
    public (int Slot, int Generation)? FirstPerson(IEnumerable<(int Slot, int Generation)> selected)
    {
        foreach (var (slot, generation) in selected)
        {
            if (Handler(slot, generation) is not null) return (slot, generation);
        }
        return null;
    }

    /// <summary>
    /// How near a dealer a horse stands to be sold to them (world units).
    /// </summary>
    public const float SellRange = 500;

    /// <summary>
    /// The nearest dealer a horse at that place can be sold to; null when none is near.
    /// </summary>
    public BoardDealer? DealerNear(float x, float z) =>
        Dealers.Select(d => (Dealer: d, Far: MathF.Sqrt((d.X - x) * (d.X - x) + (d.Z - z) * (d.Z - z)))).Where(d => d.Far <= SellRange).OrderBy(d => d.Far).Select(d => d.Dealer).FirstOrDefault();

    /// <summary>
    /// The word for a horse of that rank.
    /// </summary>
    public static string Word(HorseRank rank) => rank switch
    {
        HorseRank.Nag => "a nag", HorseRank.Common => "common", HorseRank.Fine => "a fine horse", HorseRank.Prized => "sought after", _ => "a heavenly horse",
    };

    /// <summary>
    /// What a horse wears, in words.
    /// </summary>
    public static string Word(SaddleKind saddle) => saddle switch
    {
        SaddleKind.Plain => "riding saddle", SaddleKind.War => "barding (a war saddle)", _ => "none: it cannot be ridden",
    };

    /// <summary>
    /// The right-click row for riding a horse of the player's own, and whether the person of that slot and generation can pick it: how to get off it
    /// again when they are on it, else what is missing first. <paramref name="distance"/> is theirs from the horse.
    /// </summary>
    public static (string Caption, bool Can) RideRow(BoardHorse horse, int slot, int generation, float distance, float reach) =>
        horse.RiderSlot == slot && horse.RiderGeneration == generation ? ("Get off", true)
        : horse.RiderSlot >= 0 ? ("Ride (somebody is on it)", false)
        : !HorseRules.MayRide(horse: true, horse.Saddle) ? ("Ride (it needs a saddle)", false)
        : horse.Bolting ? ("Ride (it is bolting)", false)
        : distance > reach ? ("Ride (go up to it first)", false)
        : ("Ride", true);

    /// <summary>
    /// Whether a moment is bad news (the notice line's colour).
    /// </summary>
    public static bool Bad(HorseMoment moment) => moment is not (HorseMoment.GotOn or HorseMoment.TryAgain or HorseMoment.Tamed or HorseMoment.Sold or HorseMoment.Bought or HorseMoment.LetBe);

    byte[] Pack()
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Format);
            w.Write(Tick);

            w.Write7BitEncodedInt(Horses.Count);
            foreach (var h in Horses)
            {
                w.Write7BitEncodedInt(h.Slot);
                w.Write7BitEncodedInt(h.Generation);
                w.Write(h.Age);
                w.Write(h.Experience);
                w.Write(h.Speed);
                w.Write(h.Strength);
                w.Write(h.Fear);
                w.Write(h.Seasoned);
                w.Write(h.BreedSpeed);
                w.Write(h.BreedStrength);
                w.Write((byte)((h.Wild ? 1 : 0) | (h.Bolting ? 2 : 0)));
                w.Write(h.Noticed);
                w.Write(h.Size);
                w.Write(h.Beauty);
                w.Write7BitEncodedInt64(h.Worth);
                w.Write((byte)h.Saddle);
                w.Write7BitEncodedInt(h.Dealer + 1);
                w.Write7BitEncodedInt(h.RiderSlot + 1);
                w.Write7BitEncodedInt(h.RiderGeneration + 1);
            }

            w.Write7BitEncodedInt(Handlers.Count);
            foreach (var p in Handlers)
            {
                w.Write7BitEncodedInt(p.Slot);
                w.Write7BitEncodedInt(p.Generation);
                w.Write(p.Whisperer);
                w.Write(p.Stealth);
                w.Write7BitEncodedInt(p.HorseSlot + 1);
                w.Write7BitEncodedInt(p.HorseGeneration + 1);
                w.Write(p.Riding);
                w.Write7BitEncodedInt(p.Try);
            }

            w.Write7BitEncodedInt(Dealers.Count);
            foreach (var d in Dealers)
            {
                w.Write7BitEncodedInt(d.Slot);
                w.Write7BitEncodedInt(d.Generation);
                w.Write((byte)d.Kind);
                w.Write(d.Name);
                w.Write(d.X);
                w.Write(d.Z);
                w.Write7BitEncodedInt(d.Room);
                w.Write(d.Pays);
            }

            w.Write7BitEncodedInt(Events.Count);
            foreach (var e in Events)
            {
                w.Write7BitEncodedInt64(e.Serial);
                w.Write(e.Tick);
                w.Write7BitEncodedInt(e.Slot);
                w.Write7BitEncodedInt(e.Generation);
                w.Write((byte)e.What);
                w.Write7BitEncodedInt(e.OtherSlot + 1);
                w.Write7BitEncodedInt(e.OtherGeneration + 1);
                w.Write7BitEncodedInt64(e.Amount);
            }
        }
        return stream.ToArray();
    }

    /// <summary>
    /// The board of those bytes. Throws for bytes that are no board: <see cref="InvalidDataException"/> for another layout or a count no
    /// board holds, <see cref="EndOfStreamException"/> for one cut short.
    /// </summary>
    public static HorseBoard Unpack(byte[] packed)
    {
        using var r = new BinaryReader(new MemoryStream(packed, writable: false), System.Text.Encoding.UTF8);
        if (packed.Length < sizeof(uint) || r.ReadUInt32() != Format) throw new InvalidDataException("not a horse board of this version");

        int Count()
        {
            int n = r.Read7BitEncodedInt();
            return n is >= 0 and <= Most ? n : throw new InvalidDataException($"a horse board with {n} of something");
        }

        long tick = r.ReadInt64();

        var horses = new BoardHorse[Count()];
        for (int i = 0; i < horses.Length; i++)
        {
            int slot = r.Read7BitEncodedInt(), generation = r.Read7BitEncodedInt();
            float age = r.ReadSingle(), experience = r.ReadSingle(), speed = r.ReadSingle(), strength = r.ReadSingle(), fear = r.ReadSingle(),
                seasoned = r.ReadSingle(), breedSpeed = r.ReadSingle(), breedStrength = r.ReadSingle();
            byte flags = r.ReadByte();
            float noticed = r.ReadSingle(), size = r.ReadSingle(), beauty = r.ReadSingle();
            long worth = r.Read7BitEncodedInt64();
            var saddle = (SaddleKind)r.ReadByte();
            int dealer = r.Read7BitEncodedInt() - 1, riderSlot = r.Read7BitEncodedInt() - 1, riderGeneration = r.Read7BitEncodedInt() - 1;
            horses[i] = new BoardHorse(slot, generation, age, experience, speed, strength, fear, seasoned, breedSpeed, breedStrength, (flags & 1) != 0,
                (flags & 2) != 0, noticed, size, beauty, worth, saddle, dealer, riderSlot, riderGeneration);
        }

        var handlers = new BoardHandler[Count()];
        for (int i = 0; i < handlers.Length; i++)
        {
            handlers[i] = new BoardHandler(r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), r.ReadSingle(), r.ReadSingle(), r.Read7BitEncodedInt() - 1,
                r.Read7BitEncodedInt() - 1, r.ReadBoolean(), r.Read7BitEncodedInt());
        }

        var dealers = new BoardDealer[Count()];
        for (int i = 0; i < dealers.Length; i++)
        {
            dealers[i] = new BoardDealer(r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), (DealerKind)r.ReadByte(), r.ReadString(), r.ReadSingle(), r.ReadSingle(),
                r.Read7BitEncodedInt(), r.ReadSingle());
        }

        var events = new BoardEvent[Count()];
        for (int i = 0; i < events.Length; i++)
        {
            events[i] = new BoardEvent(r.Read7BitEncodedInt64(), r.ReadInt64(), r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), (HorseMoment)r.ReadByte(),
                r.Read7BitEncodedInt() - 1, r.Read7BitEncodedInt() - 1, r.Read7BitEncodedInt64());
        }

        return new HorseBoard(tick, horses, handlers, dealers, events);
    }
}
