using System.IO.Compression;
using System.Text.Json;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// Saves against persist.js (golden/save.json and save.json.gz, written by tools/trace/save.trace.mjs): C# reads a Node save completely,
/// writes it back without losing a field, and goes on from it exactly as Node goes on from the same save.
/// </summary>
public class PersistTests
{
    static readonly JsonElement Trace = Golden.Load("save");

    static string NodeSave()
    {
        using var gz = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "golden", "save.json.gz")), CompressionMode.Decompress);
        using var reader = new StreamReader(gz);
        return reader.ReadToEnd();
    }

    [Fact]
    public void A_node_save_loads_and_goes_on_as_in_node()
    {
        var w = Persist.Deserialize(NodeSave());
        string[] hashes = [.. Trace.GetProperty("hashes").EnumerateArray().Select(h => h.GetString()!)];
        Assert.Equal(Trace.GetProperty("tick").GetInt32(), w.Tick);
        Assert.True(hashes[0] == WorldJson.Hash(WorldJson.DayText(w, w.Seq)), "the loaded world differs from the one Node loads");
        for (int t = 1; t < hashes.Length; t++)
        {
            int before = w.Seq;
            Sim.Step(w);
            Assert.True(hashes[t] == WorldJson.Hash(WorldJson.DayText(w, before)), $"day {t} after loading differs from Node's");
        }
    }

    [Fact]
    public void A_node_save_is_written_back_whole()
    {
        string text = NodeSave();
        Assert.Equal(WorldJson.CanonicalOfJson(text), WorldJson.Canonical(WorldJson.Save(Persist.Deserialize(text))));
    }

    [Fact]
    public void A_world_saved_and_loaded_in_csharp_goes_on_the_same()
    {
        var a = Sim.CreateWorld(new WorldOptions(Seed: 42, Bots: 2));
        Sim.Run(a, 300);
        string text = Persist.Serialize(a);
        var b = Persist.Deserialize(text);
        Assert.Equal(text, Persist.Serialize(b));
        for (int t = 1; t <= 120; t++)
        {
            int sa = a.Seq, sb = b.Seq;
            Sim.Step(a);
            Sim.Step(b);
            Assert.True(WorldJson.DayText(a, sa) == WorldJson.DayText(b, sb), $"the loaded world went its own way on day {t}");
        }
    }

    [Fact]
    public void A_world_with_a_market_is_kept_whole_but_not_stepped()
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(NodeSave())!;
        root["world"]!["trade"] = System.Text.Json.Nodes.JsonNode.Parse(
            "{\"next\":3,\"purses\":{\"__map\":[[\"kmp:Ana\",{\"cats\":120,\"goods\":[]}]]},\"trades\":{\"__map\":[]},\"company\":40}");
        string text = root.ToJsonString();
        var w = Persist.Deserialize(text);
        Assert.NotNull(w.Trade);
        Assert.Equal(WorldJson.CanonicalOfJson(text), WorldJson.Canonical(WorldJson.Save(w)));
        Assert.Throws<NotSupportedException>(() => Sim.Step(w));
    }

    [Fact]
    public void Accounts_keep_what_players_js_wrote_and_take_what_the_simulation_set()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 5));
        Sim.Run(w, 30);
        var f = w.Factions.Values.First();
        var data = (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(
            "{\"uid\":\"kmp:Ana\",\"name\":\"Ana\",\"key\":\"k1\",\"faction\":null,\"member\":null,\"online\":true,\"session\":\"secret\"," +
            "\"characters\":[{\"id\":1,\"name\":\"Ana\",\"faction\":null,\"member\":null}],\"character\":1}")!;
        var account = new Account(data);
        w.Accounts.Set("kmp:Ana", account);
        account.Faction = f.Id;
        account.Member = f.Members[0].Id;
        account.Characters.First().Faction = f.Id;

        var back = Persist.Deserialize(Persist.Serialize(w)).Accounts.Get("kmp:Ana")!;
        Assert.Equal(f.Id, back.Faction);
        Assert.Equal(f.Members[0].Id, back.Member);
        Assert.Equal(f.Id, back.Characters.Single().Faction);
        Assert.Equal("k1", back.Data["key"]!.GetValue<string>());
        Assert.Equal(1, back.Data["character"]!.GetValue<double>());
        Assert.Null(back.Data["session"]); // never saved, as in persist.js
    }

    [Fact]
    public void Saves_from_another_program_are_refused()
    {
        Assert.Throws<InvalidDataException>(() => Persist.Deserialize("{\"version\":2,\"world\":{\"sites\":[]}}"));
        Assert.Throws<InvalidDataException>(() => Persist.Deserialize("not json"));
    }
}
