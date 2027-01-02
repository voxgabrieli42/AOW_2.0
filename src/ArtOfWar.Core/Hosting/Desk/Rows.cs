using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Hosting.Desk;

public enum DeskPage { Map, Realm, Command, Court, You }

public enum CourtTab { Court, Edicts, Treasury, Colonies, Abroad }

/// <summary>The parts of the realm page: the nations themselves, and where the player and their nation stand with them.</summary>
public enum RealmTab { Factions, Reputation }

public enum Tone { Plain, Mute, Good, Bad, Gold }

/// <summary>
/// A button: what it says and does. Its <paramref name="Id"/> is its own on the page, so that a click finds it whatever moved meanwhile.
/// </summary>
public sealed record Press(string Id, string Text, Action Run, bool Main = false, string Hint = "");

public enum RowKind
{
    /// <summary>A paragraph.</summary>
    Text,

    /// <summary>A small heading.</summary>
    Head,

    /// <summary>A name and its value on one line, with a bar under it when there is a <see cref="Row.Part"/>.</summary>
    Fact,

    /// <summary>Something that can be chosen: a name, a value and a second line, and buttons of its own.</summary>
    Card,

    /// <summary>Buttons beside each other.</summary>
    Presses,

    /// <summary>A box to type in.</summary>
    Field,
}

public sealed record Row(string Id, RowKind Kind, string Text = "")
{
    public string More { get; init; } = "";

    public string Value { get; init; } = "";

    public Tone Tone { get; init; }

    public Tone MoreTone { get; init; } = Tone.Mute;

    /// <summary>A nation's colour, for a mark at the row's edge.</summary>
    public (double R, double G, double B)? Colour { get; init; }

    /// <summary>The nation's banner, shown in place of the mark.</summary>
    public BannerFace? Banner { get; init; }

    /// <summary>How full the row's bar is, 0 to 1; null: no bar.</summary>
    public double? Part { get; init; }

    public bool Chosen { get; init; }

    public Action? Run { get; init; }

    public IReadOnlyList<Press> Presses { get; init; } = [];

    /// <summary>How many buttons stand beside each other.</summary>
    public int Across { get; init; } = 2;

    /// <summary>What is typed so far, and who is told when it changes.</summary>
    public string Typed { get; init; } = "";

    public Action<string>? Type { get; init; }

    /// <summary>The most letters a field takes.</summary>
    public int Most { get; init; } = 40;

    /// <summary>What Enter does in the box.</summary>
    public Action? Enter { get; init; }
}

/// <param name="Weight">Its share of the page's width.</param>
public sealed record Column(string Id, string Han, string Title, double Weight, IReadOnlyList<Row> Rows);

/// <summary>
/// What the player asks of the server.
/// </summary>
public abstract record Wish;

/// <summary>Orders, one after another; the first that is refused ends them.</summary>
/// <param name="Chained">Each order has a point only when the one before it was accepted (war, then the march): the first refusal ends them.</param>
public sealed record OrdersWish(IReadOnlyList<JsonObject> Orders, bool Chained = false) : Wish;

/// <summary>A change to the pieces on an army's war table.</summary>
public sealed record TableWish(int Army, JsonObject Edit) : Wish;

/// <summary>A character chosen (<paramref name="Character"/>) or made (<paramref name="NewName"/>), and the nation it enters, if any.</summary>
public sealed record PlayWish(int? Character, string? NewName, int? Join) : Wish;

/// <summary>The same as the console's <c>nation</c>: over the game's own connection.</summary>
public sealed record CitizenWish(CitizenRequest Request) : Wish;

/// <summary>
/// What the map API told the player who asked with their key.
/// </summary>
/// <param name="Problem">Why there is no realm: no nation, no character, nobody online, or a server that does not answer.</param>
/// <param name="Serial">Counts the answers to wishes.</param>
public sealed record DeskNews(JsonElement? Me = null, JsonElement? Realm = null, string Problem = "", JsonElement? Table = null, string TableProblem = "", MapGround? Ground = null,
    int Serial = 0, bool Ok = false, string Answer = "");
