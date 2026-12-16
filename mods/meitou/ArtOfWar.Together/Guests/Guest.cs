namespace ArtOfWar.Together.Guests;

/// <summary>
/// A creator's mod this one serves, and what it has to know about it. Its files are never changed and nothing of it is copied here: these are the
/// names its own code uses, looked up in the mod the game has loaded, and a name a newer version no longer has is logged and left out.
/// </summary>
/// <param name="Id">The mod's id in its manifest. It is also in this mod's own (meitou.json, <c>dependencies</c>), so the game loads that one first.</param>
/// <param name="Tested">The version these were read from and tried with.</param>
public sealed record Guest(string Id, string Tested)
{
    /// <summary>
    /// What a player does in its windows and menus, which would otherwise stay in that player's own game.
    /// </summary>
    public CommandRule[] Commands { get; init; } = [];

    /// <summary>
    /// Work it does for one clan at a time. Everywhere else "the player's" means any clan's (<see cref="Clans.Acting"/>).
    /// </summary>
    public Turn[] Turns { get; init; } = [];

    /// <summary>
    /// Types of which it keeps one at a time for "the player", and which last: each is of the clan at whose turn it was made, also after a load
    /// (<see cref="Clans.Belongings"/>).
    /// </summary>
    public string[] Belongings { get; init; } = [];

    /// <summary>
    /// What its windows and menus read, taken from the server's world to every player's game.
    /// </summary>
    public View[] Views { get; init; } = [];

    /// <summary>
    /// The static fields where it keeps its newest system, when its windows look for it there (type and field).
    /// </summary>
    public string[] Latest { get; init; } = [];
}

/// <summary>
/// A command that crosses to the server, and whose things it may name: the server refuses one that names anything of somebody else's.
/// </summary>
/// <param name="Type">The command's type, with its namespace.</param>
public sealed record CommandRule(string Type)
{
    /// <summary>
    /// Its characters, one or a list: every one has to be of the sender's clan.
    /// </summary>
    public string[] Own { get; init; } = [];

    /// <summary>
    /// Its buildings, by id: each has to be the sender's clan's.
    /// </summary>
    public string[] Sites { get; init; } = [];
}

/// <summary>
/// A method that does its work for one clan.
/// </summary>
/// <param name="Type">The type it is in, with its namespace.</param>
/// <param name="Method">Its name.</param>
/// <param name="Whose">Which of its parameters says for whom, and the way on from there when it does not say so itself: "bout.A.Id".</param>
public sealed record Turn(string Type, string Method, string Whose);

/// <summary>
/// One thing a window reads.
/// </summary>
/// <param name="System">The type of the mod's system it is in, with its namespace.</param>
/// <param name="Path">The way there from the system: fields, properties or constructor parameters, the last one a field.</param>
/// <param name="Live">It changes in place. The others are replaced whole and need no second look while they are the same.</param>
public sealed record View(string System, string Path, bool Live = false);
