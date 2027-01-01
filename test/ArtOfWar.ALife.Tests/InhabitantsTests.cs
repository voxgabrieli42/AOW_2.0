using ArtOfWar.ALife.Hosting;
using ArtOfWar.Core;

namespace ArtOfWar.ALife.Tests;

public class InhabitantsTests
{
    static World NewWorld(double seed) => Sim.CreateWorld(new WorldOptions(Seed: seed, Sites: 60));

    [Fact]
    public void The_strategic_world_runs_the_same_days_with_or_without_its_people()
    {
        var alone = NewWorld(3);
        var peopled = NewWorld(3);
        var people = Inhabitants.Of(peopled);
        for (int day = 0; day < 400; day++)
        {
            Sim.Step(alone);
            Sim.Step(peopled);
            Assert.True(people.Follow(peopled));
        }
        Assert.Equal(Persist.Serialize(alone), Persist.Serialize(peopled));
        Assert.Equal(400L * Inhabitants.MinutesPerDay, people.Life.Now);
        Assert.True(people.Life.Count > 0);
    }

    [Fact]
    public void The_same_strategic_world_has_the_same_people_however_slowly_they_are_run()
    {
        var a = NewWorld(5);
        var b = NewWorld(5);
        var whole = Inhabitants.Of(a);
        var slow = Inhabitants.Of(b);
        for (int day = 0; day < 300; day++)
        {
            Sim.Step(a);
            Sim.Step(b);
            whole.Follow(a);
            slow.Follow(b, budget: 40); // falls behind, and is told of each day all the same
        }
        while (!slow.Follow(b, budget: 5000)) { }
        Assert.Equal(whole.Life.Hash(), slow.Life.Hash());
    }

    [Fact]
    public void People_live_where_the_strategic_world_says_and_no_more_than_it_says()
    {
        var w = NewWorld(7);
        var people = Inhabitants.Of(w);
        var life = people.Life;
        Assert.Equal(w.Sites.Count, life.Graph.Places.Count);
        Assert.True(life.Graph.Connected);
        Assert.Equal(w.Sites.Sum(s => s.Neighbors.Count) / 2, life.Graph.Edges.Count);
        Assert.Equal(w.Sites[0].Name, life.Graph.Places[0].Name);

        for (int day = 1; day <= 720; day++)
        {
            Sim.Step(w);
            people.Follow(w);
            if (day % 24 != 0) continue; // the people's midnight: the number and the names agree
            for (int i = 0; i < w.Sites.Count; i++)
            {
                Assert.True(life.Nameless(i) >= 0, $"day {day}: {w.Sites[i].Name} follows more people than live there");
            }
        }
        // What the people were told is what the world says, but for a danger still fading. The last day's news takes effect a minute on.
        life.AdvanceTo(life.Now + 1);
        for (int i = 0; i < w.Sites.Count; i++)
        {
            var said = StrategicMap.StateOf(w, w.Sites[i]);
            var told = life.PlaceNow(i);
            Assert.Equal(said.Owner, told.Owner);
            Assert.Equal(said.Population, told.Population);
            Assert.InRange(told.Threat, said.Threat, 1000);
        }
        Assert.True(life.Happened(EventKind.CameOfAge) > 0);
        Assert.All(life.Chronicle().Where(e => e.Tag != 0), e => Assert.InRange(e.Tag, 1, w.Tick));
    }

    [Fact]
    public void Danger_is_read_off_what_the_strategic_world_holds()
    {
        var w = NewWorld(9);
        var s = w.Sites[0];
        s.Unrest = null;
        s.Conquered = null;
        int quiet = StrategicMap.Threat(w, s);
        s.Conquered = w.Tick;
        Assert.True(StrategicMap.Threat(w, s) >= 500);
        s.Conquered = null;
        s.Unrest = Cities.Rises;
        Assert.Equal(Math.Min(1000, quiet + 300), StrategicMap.Threat(w, s));
        Assert.InRange(StrategicMap.StateOf(w, s).Population, 0, int.MaxValue);
    }
}
