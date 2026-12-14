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
    public void Saves_from_another_program_are_refused()
    {
        Assert.Throws<InvalidDataException>(() => Persist.Deserialize("{\"version\":2,\"world\":{\"sites\":[]}}"));
        Assert.Throws<InvalidDataException>(() => Persist.Deserialize("not json"));
    }
}
