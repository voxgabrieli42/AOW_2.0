using System.IO.Compression;
using System.Text.Json;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// Worlds saved by an older version, which go on in this one as they do in Node and look the same. Only run by <c>tools/parity/upgrade.sh</c>, which makes
/// them from the older version's code.
/// </summary>
public class UpgradeTests
{
    [Fact]
    public void Worlds_of_the_version_before_go_on_as_in_node()
    {
        if (Environment.GetEnvironmentVariable("AOW_UPGRADE_WORLDS") is not { } made)
        {
            Assert.Skip("run by tools/parity/upgrade.sh");
            return;
        }
        int worlds = 0, views = 0;
        using var all = JsonDocument.Parse(File.ReadAllText(made));
        foreach (var c in all.RootElement.EnumerateArray())
        {
            using var packed = new GZipStream(new MemoryStream(c.GetProperty("save").GetBytesFromBase64()), CompressionMode.Decompress);
            using var reader = new StreamReader(packed);
            string text = reader.ReadToEnd(), what = $"seed {c.GetProperty("seed")}, day {c.GetProperty("tick")} ({c.GetProperty("held")})";
            var seen = Persist.Deserialize(text);
            foreach (var v in c.GetProperty("views").EnumerateArray())
            {
                var f = seen.Factions.Get(v[0].GetInt32())!;
                string view = WorldJson.Json(Realm.Of(seen, f, Hierarchy.MemberOf(f, v[1].GetInt32())!));
                Assert.True(WorldJson.CanonicalOfJson(v[2].GetString()!) == WorldJson.CanonicalOfJson(view), $"{what}: member {v[1]} of nation {f.Id} sees something else");
                views++;
            }
            var w = Persist.Deserialize(text);
            string[] hashes = [.. c.GetProperty("hashes").EnumerateArray().Select(h => h.GetString()!)];
            Assert.True(hashes[0] == WorldJson.Hash(WorldJson.DayText(w, w.Seq)), $"{what}: the loaded world differs");
            for (int t = 1; t < hashes.Length; t++)
            {
                int before = w.Seq;
                Sim.Step(w);
                Assert.True(hashes[t] == WorldJson.Hash(WorldJson.DayText(w, before)), $"{what}: day {t} after loading differs");
            }
            worlds++;
        }
        Assert.True(worlds > 30 && views > 300, $"{worlds} worlds, {views} views");
    }
}
