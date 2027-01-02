namespace ArtOfWar.Bridge;

/// <summary>
/// Where the strategic server's bridge is and what proves this game server to it (docs/platform/BRIDGE.md "Handshake and authentication"). It comes from the
/// environment of the server's process, never from a mod's folder: players load the same mod folder, and the key must not reach them.
/// </summary>
/// <param name="Host">The strategic server's address for game servers (<c>AOW_BRIDGE_HOST</c>, 127.0.0.1).</param>
/// <param name="Port">Its port (<c>AOW_BRIDGE_PORT</c>, 4042).</param>
/// <param name="GameId">This game server's name on the bridge (<c>AOW_GAME_ID</c>, meitou-1): a second connection with the same one replaces the first.</param>
/// <param name="Key">The shared key: the strategic server's <c>data/bridge.key</c> (<c>AOW_BRIDGE_KEYFILE</c> names a copy of it).</param>
public sealed record BridgeSettings(string Host, int Port, string GameId, byte[] Key)
{
    public const int DefaultPort = 4042;

    /// <summary>
    /// The settings in the environment <paramref name="get"/> reads, or null when <c>AOW_BRIDGE_KEYFILE</c> is not set: this game does not talk to a
    /// strategic server. A key file that cannot be read or is not a key, and a bad port or name, throw <see cref="InvalidDataException"/> with the
    /// reason; the key itself is never in a message.
    /// </summary>
    public static BridgeSettings? FromEnvironment(Func<string, string?> get)
    {
        string? file = get("AOW_BRIDGE_KEYFILE");
        if (string.IsNullOrWhiteSpace(file)) return null;

        string text;
        try
        {
            text = File.ReadAllText(file).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException($"AOW_BRIDGE_KEYFILE: {file} cannot be read ({e.Message})", e);
        }
        if (text.Length != 64 || !text.All(char.IsAsciiHexDigit))
            throw new InvalidDataException($"AOW_BRIDGE_KEYFILE: {file} is not a bridge key (64 hexadecimal digits, the strategic server's data/bridge.key)");

        string host = Or(get("AOW_BRIDGE_HOST"), "127.0.0.1"), port = Or(get("AOW_BRIDGE_PORT"), DefaultPort.ToString()), id = Or(get("AOW_GAME_ID"), "meitou-1");
        if (!int.TryParse(port, out int number) || number is < 1 or > 65535) throw new InvalidDataException("AOW_BRIDGE_PORT must be a port, 1 to 65535");
        if (id.Length > 48 || !id.All(IsIdCharacter)) throw new InvalidDataException("AOW_GAME_ID must be 1 to 48 letters, digits or _.:-");
        return new BridgeSettings(host, number, id, Convert.FromHexString(text));
    }

    static string Or(string? value, string otherwise) => string.IsNullOrWhiteSpace(value) ? otherwise : value.Trim();

    /// <summary>
    /// Whether the bridge takes <paramref name="id"/> as a player's id: 1 to 64 letters, digits or <c>_.:-</c>.
    /// </summary>
    public static bool IsPlayerId(string? id) => id is { Length: >= 1 and <= 64 } && id.All(IsIdCharacter);

    static bool IsIdCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-';

    /// <summary>
    /// Keeps the key out of logs.
    /// </summary>
    public override string ToString() => $"{GameId} -> {Host}:{Port}";
}
