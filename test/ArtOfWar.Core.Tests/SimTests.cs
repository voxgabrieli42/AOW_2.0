using System.Text.Json;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The whole daily step against the Node server (golden/sim.json, written by tools/trace/sim.trace.mjs): worlds of computer-led nations
/// and scripted players run for over a thousand days must hash the same, day after day, as the Node world does. A mismatch names the
/// ten-day window; tools/parity finds the day and the differing fields.
/// </summary>
public class SimTests
{
    static readonly JsonElement Trace = Golden.Load("sim");

    public static TheoryData<int> Runs => Golden.Indices(Trace.GetProperty("runs"));

    [Theory]
    [MemberData(nameof(Runs))]
    public void Every_day_matches_node(int run)
    {
        var r = Trace.GetProperty("runs")[run];
        double seed = r.GetProperty("seed").GetDouble();
        int bots = r.GetProperty("bots").GetInt32(), ticks = r.GetProperty("ticks").GetInt32();
        string[] hashes = [.. r.GetProperty("hashes").EnumerateArray().Select(h => h.GetString()!)];

        var w = Sim.CreateWorld(new WorldOptions(Seed: seed, Bots: bots));
        Assert.True(hashes[0] == WorldJson.Hash(WorldJson.DayText(w, 0)), $"seed {seed}: the new world differs from Node's");
        for (int t = 1; t <= ticks; t++)
        {
            int before = w.Seq;
            Sim.Step(w);
            if (t % 10 != 0 && t != ticks) continue;
            Assert.True(hashes[t] == WorldJson.Hash(WorldJson.DayText(w, before)),
                $"seed {seed}, {bots} bots: the world differs from Node's on one of days {Math.Max(1, t - 9)} to {t} (tools/parity finds which)");
        }

        foreach (var e in r.GetProperty("events").EnumerateObject()) Assert.Equal(e.Value.GetInt32(), w.Stats.Events[e.Name]);
        Assert.Equal(r.GetProperty("factions").GetInt32(), w.Factions.Size);
        Assert.Equal(r.GetProperty("armies").GetInt32(), w.Armies.Size);
    }

    /// <summary>
    /// The golden runs are only worth as much as what happens in them: every system of the daily step must have had its say.
    /// </summary>
    [Fact]
    public void The_runs_reach_every_system()
    {
        var seen = new HashSet<string>();
        foreach (var r in Trace.GetProperty("runs").EnumerateArray())
        {
            foreach (var e in r.GetProperty("events").EnumerateObject()) seen.Add(e.Name);
        }
        string[] systems =
        [
            "war", "civil_war", "peace", "alliance", "alliance_broken", "captured", "razed", "founded", "colony", "secession", "collapse", "extinct",
            "disaster", "trade", "route_cut", "raid", "bounty_placed", "bounty_claimed", "spy", "spy_caught", "presence", "player_faction", "tribute",
            "vassal", "army_raised", "army_arrived", "army_battle", "army_routed", "parley", "duel", "terms_broken", "war_cry", "battle_end",
            "law_decree", "trial", "expelled", "empire", "empire_fell", "dynasty", "office", "scandal", "abduction", "plot_found", "command", "edict",
            "envoy", "gift", "enlisted", "agro_colony", "promotion", "succession", "refusal", "court",
        ];
        string[] missing = [.. systems.Where(s => !seen.Contains(s))];
        Assert.True(missing.Length == 0, $"never happened in the golden runs: {string.Join(", ", missing)}");
    }
}
