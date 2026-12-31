using ArtOfWar.Bridge;

namespace ArtOfWar.Bridge.Tests;

public class BridgeSettingsTests
{
    const string Key = "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff";

    static Func<string, string?> Env(params (string Name, string Value)[] set) => name => set.FirstOrDefault(s => s.Name == name).Value;

    static string KeyFile(string text)
    {
        string file = Path.Combine(Path.GetTempPath(), $"aow-key-{Guid.NewGuid():N}");
        File.WriteAllText(file, text);
        return file;
    }

    [Fact]
    public void Without_a_key_file_there_is_no_bridge() => Assert.Null(BridgeSettings.FromEnvironment(Env(("AOW_BRIDGE_HOST", "10.0.0.1"))));

    [Fact]
    public void The_key_file_is_the_strategic_servers_own()
    {
        var s = BridgeSettings.FromEnvironment(Env(("AOW_BRIDGE_KEYFILE", KeyFile(Key + "\n"))))!;
        Assert.Equal(("127.0.0.1", 4042, "meitou-1"), (s.Host, s.Port, s.GameId));
        Assert.Equal(Convert.FromHexString(Key), s.Key);
        Assert.DoesNotContain("0011", s.ToString());
        var other = BridgeSettings.FromEnvironment(Env(("AOW_BRIDGE_KEYFILE", KeyFile(Key)), ("AOW_BRIDGE_HOST", "strategy.example"), ("AOW_BRIDGE_PORT", "4052"), ("AOW_GAME_ID", "meitou-eu.1")))!;
        Assert.Equal(("strategy.example", 4052, "meitou-eu.1"), (other.Host, other.Port, other.GameId));
    }

    [Fact]
    public void What_cannot_work_is_refused_without_showing_the_key()
    {
        string bad = KeyFile(Key[..60] + "zzzz");
        var e = Assert.Throws<InvalidDataException>(() => BridgeSettings.FromEnvironment(Env(("AOW_BRIDGE_KEYFILE", bad))));
        Assert.DoesNotContain(Key[..8], e.Message);
        Assert.Throws<InvalidDataException>(() => BridgeSettings.FromEnvironment(Env(("AOW_BRIDGE_KEYFILE", "/no/such/file"))));
        Assert.Throws<InvalidDataException>(() => BridgeSettings.FromEnvironment(Env(("AOW_BRIDGE_KEYFILE", KeyFile(Key)), ("AOW_BRIDGE_PORT", "70000"))));
        Assert.Throws<InvalidDataException>(() => BridgeSettings.FromEnvironment(Env(("AOW_BRIDGE_KEYFILE", KeyFile(Key)), ("AOW_GAME_ID", "my server"))));
    }

    [Theory]
    [InlineData("key_00112233445566778899aabbccddeeff", true)] // a Meitou player's identity
    [InlineData("steam_76561198000000000", true)]
    [InlineData("kmp:Cao_Cao", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("two words", false)]
    [InlineData("key_0011223344556677889900112233445566778899001122334455667788990011x", false)]
    public void Player_ids_are_the_ones_the_bridge_takes(string? id, bool taken) => Assert.Equal(taken, BridgeSettings.IsPlayerId(id));
}
