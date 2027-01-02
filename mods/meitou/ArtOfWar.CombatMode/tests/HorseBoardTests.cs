using ArtOfWar.CombatMode.Rules;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// The horse board: what the running world tells every player's game about horses, as it crosses from a server to the players who joined.
/// </summary>
public class HorseBoardTests
{
    static HorseBoard Sample() => new(
        Tick: 9_000,
        Horses:
        [
            new BoardHorse(12, 3, Age: 0.9f, Experience: 4.5f, Speed: 1.08f, Strength: 0.97f, Fear: 1.2f, Seasoned: 0.2f, BreedSpeed: 1.05f,
                BreedStrength: 0.95f, Wild: true, Bolting: false, Noticed: 0.4f, Size: 1.04f, Beauty: 71, Worth: 5_400, Saddle: SaddleKind.None,
                Dealer: -1, RiderSlot: -1, RiderGeneration: -1),
            new BoardHorse(40, 1, Age: 1.3f, Experience: 0, Speed: 0.9f, Strength: 1.1f, Fear: 0.6f, Seasoned: 0, BreedSpeed: 1, BreedStrength: 1,
                Wild: false, Bolting: true, Noticed: 0, Size: 0.96f, Beauty: 93.5f, Worth: 31_250, Saddle: SaddleKind.War, Dealer: 0,
                RiderSlot: 7, RiderGeneration: 2),
        ],
        Handlers: [new BoardHandler(7, 2, Whisperer: 14.5f, Stealth: 31, HorseSlot: 12, HorseGeneration: 3, Riding: true, Try: 2)],
        Dealers: [new BoardDealer(55, 1, DealerKind.Stable, "Horse Traders", X: 1200.5f, Z: -340.25f, Room: 3, Pays: 0.5f)],
        Events: [new BoardEvent(Serial: 41, Tick: 8_990, Slot: 7, Generation: 2, HorseMoment.TryAgain, OtherSlot: 12, OtherGeneration: 3, Amount: 0)]);

    [Fact]
    public void A_board_reads_back_as_it_was_written()
    {
        var board = Sample();
        var read = HorseBoard.Unpack(board.Packed);

        Assert.Equal(board.Tick, read.Tick);
        Assert.Equal(board.Horses, read.Horses);
        Assert.Equal(board.Handlers, read.Handlers);
        Assert.Equal(board.Dealers, read.Dealers);
        Assert.Equal(board.Events, read.Events);
    }

    [Fact]
    public void An_empty_board_is_a_few_bytes_and_reads_back_empty()
    {
        var read = HorseBoard.Unpack(HorseBoard.Empty.Packed);

        Assert.True(HorseBoard.Empty.Packed.Length <= 16);
        Assert.Empty(read.Horses);
        Assert.Empty(read.Handlers);
        Assert.Empty(read.Dealers);
        Assert.Empty(read.Events);
    }

    [Fact]
    public void A_board_finds_a_horse_and_a_handler_by_their_ids()
    {
        var board = Sample();

        Assert.Equal(71, board.Horse(12, 3)?.Beauty);
        Assert.Null(board.Horse(12, 4)); // the slot has somebody else now
        Assert.Equal(14.5f, board.Handler(7, 2)?.Whisperer);
        Assert.Null(board.Handler(8, 2));
    }

    [Fact]
    public void The_one_who_does_something_about_a_horse_is_the_first_person_selected_and_never_a_horse()
    {
        var board = Sample();

        Assert.Equal((7, 2), board.FirstPerson([(40, 1), (7, 2)])); // the game selects a horse that was just named
        Assert.Equal((7, 2), board.FirstPerson([(7, 2)]));
        Assert.Null(board.FirstPerson([(40, 1)]));
        Assert.Null(board.FirstPerson([]));
    }

    [Fact]
    public void A_horse_is_sold_to_the_nearest_dealer_and_to_none_far_away()
    {
        var board = Sample();

        Assert.Equal("Horse Traders", board.DealerNear(1300, -340)?.Name);
        Assert.Null(board.DealerNear(2000, -340));
    }

    [Fact]
    public void Bytes_that_are_no_board_are_refused_and_never_read_as_one()
    {
        Assert.Throws<InvalidDataException>(() => HorseBoard.Unpack([1, 2, 3]));

        byte[] cut = Sample().Packed[..^5];
        Assert.ThrowsAny<IOException>(() => HorseBoard.Unpack(cut));

        // A count no board holds: nothing of that size is made for it.
        byte[] huge = [.. HorseBoard.Empty.Packed];
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(HorseBoard.Format);
            writer.Write(0L);
            writer.Write7BitEncodedInt(int.MaxValue);
            writer.Flush();
            huge = stream.ToArray();
        }
        Assert.Throws<InvalidDataException>(() => HorseBoard.Unpack(huge));
    }

    [Fact]
    public void The_events_a_game_has_not_shown_yet_are_those_after_the_last_one_it_showed()
    {
        var board = Sample() with
        {
            Events =
            [
                new BoardEvent(40, 8_900, 7, 2, HorseMoment.GotOn, 12, 3, 0),
                new BoardEvent(41, 8_990, 7, 2, HorseMoment.TryAgain, 12, 3, 0),
                new BoardEvent(42, 9_000, 7, 2, HorseMoment.Tamed, 12, 3, 0),
            ],
        };

        Assert.Equal([41L, 42L], board.EventsAfter(40).Select(e => e.Serial));
        Assert.Empty(board.EventsAfter(42));
        Assert.Equal(3, board.EventsAfter(-1).Count());
    }

    [Theory]
    [InlineData(HorseMoment.SawYou, "The horse saw you coming and bolted")]
    [InlineData(HorseMoment.Startled, "Somebody else came near and the horse bolted")]
    [InlineData(HorseMoment.Spooked, "Somebody came too near: the horse is spooked and throws its rider")]
    [InlineData(HorseMoment.GotOn, "On its back: hold on")]
    [InlineData(HorseMoment.TryAgain, "It has not given in yet: trying again")]
    [InlineData(HorseMoment.Thrown, "Thrown: the horse bolts")]
    [InlineData(HorseMoment.Tamed, "The horse is tamed: it is yours")]
    [InlineData(HorseMoment.NoPlace, "No room among your people for another animal: the horse goes free")]
    [InlineData(HorseMoment.LetBe, "You let the horse be")]
    [InlineData(HorseMoment.Taken, "Somebody else is at that horse already")]
    [InlineData(HorseMoment.NotWild, "That horse is somebody's already")]
    [InlineData(HorseMoment.Gone, "The horse is gone")]
    [InlineData(HorseMoment.BrokenOff, "No time for the horse now: the taming is broken off")]
    public void Each_moment_of_a_taming_has_a_line_for_the_player(HorseMoment moment, string line)
    {
        Assert.Equal(line, HorseBoard.Line(moment, amount: 0));
    }
}
