namespace ArtOfWar.ALife.Tests;

static class Worlds
{
    public static PlaceState[] States(WorldGraph g, ulong seed)
        => [.. g.Places.Select(p => new PlaceState(Keyed.Between(Keyed.Hash(seed, p.Id, 0, Purpose.Graph, 99), 100, 900), p.Id % 5, g.Regions[p.Region].Threat))];

    public static Life New(ulong seed = 7, int places = 40, LifeSettings? settings = null)
    {
        var g = SyntheticGraph.Make(seed, places);
        return Life.Create((settings ?? new LifeSettings()) with { Seed = seed }, g, States(g, seed));
    }

    public static byte[] Bytes(Life life)
    {
        using var s = new MemoryStream();
        life.Write(s);
        return s.ToArray();
    }

    /// <summary>
    /// A troubled fortnight for a world: a town in danger from day 2, a road cut on day 3, a town emptied on day 4, calm again on day 8.
    /// </summary>
    public static void Trouble(Life life)
    {
        var g = life.Graph;
        int town = 3, emptied = 5;
        life.Apply(Command.SetPlace(2 * Rules.Day + 30, town, life.PlaceNow(town) with { Threat = 800 }, tag: 41));
        life.Apply(Command.SetRoad(3 * Rules.Day, g.WaysFrom(town)[0], open: false));
        life.Apply(Command.SetPlace(4 * Rules.Day - 10, emptied, life.PlaceNow(emptied) with { Population = 4 }));
        life.Apply(Command.SetPlace(8 * Rules.Day, town, life.PlaceNow(town) with { Threat = 0 }, tag: 42));
        life.Apply(Command.SetRoad(8 * Rules.Day, g.WaysFrom(town)[0], open: true));
    }
}

public class LifeTests
{
    [Fact]
    public void The_same_seed_map_and_commands_make_the_same_world()
    {
        var a = Worlds.New();
        var b = Worlds.New();
        Worlds.Trouble(a);
        Worlds.Trouble(b);
        a.AdvanceTo(12 * Rules.Day);
        b.AdvanceTo(12 * Rules.Day);
        Assert.Equal(Worlds.Bytes(a), Worlds.Bytes(b));
        Assert.True(a.Decisions > 1000);

        var other = Worlds.New(seed: 8);
        other.AdvanceTo(12 * Rules.Day);
        Assert.NotEqual(a.Hash(), other.Hash());
    }

    [Fact]
    public void However_the_run_is_cut_into_steps_the_world_is_the_same()
    {
        var whole = Worlds.New();
        Worlds.Trouble(whole);
        Assert.True(whole.AdvanceTo(10 * Rules.Day));

        var cut = Worlds.New();
        Worlds.Trouble(cut);
        int calls = 0;
        for (long minute = 97; minute < 10 * Rules.Day; minute += 97)
        {
            while (!cut.AdvanceTo(minute, budget: 13)) calls++;
        }
        while (!cut.AdvanceTo(10 * Rules.Day, budget: 1)) calls++;
        Assert.True(calls > 1000);
        Assert.Equal(whole.Hash(), cut.Hash());
    }

    [Fact]
    public void A_world_saved_and_read_back_goes_on_as_if_never_stopped()
    {
        var whole = Worlds.New();
        Worlds.Trouble(whole);
        whole.AdvanceTo(11 * Rules.Day);

        var first = Worlds.New();
        Worlds.Trouble(first);
        first.AdvanceTo(3 * Rules.Day + 500, budget: int.MaxValue);
        first.AdvanceTo(5 * Rules.Day, budget: 777); // stopped in the middle of a minute, with commands still waiting
        var saved = Worlds.Bytes(first);

        var back = Life.Read(new MemoryStream(saved), first.Graph);
        Assert.Equal(saved, Worlds.Bytes(back)); // nothing lost, nothing reordered
        Assert.Equal(first.Now, back.Now);
        back.AdvanceTo(11 * Rules.Day);
        Assert.Equal(whole.Hash(), back.Hash());
    }

    [Fact]
    public void Looking_changes_nothing()
    {
        var quiet = Worlds.New();
        var watched = Worlds.New();
        Worlds.Trouble(quiet);
        Worlds.Trouble(watched);
        for (long minute = 60; minute <= 9 * Rules.Day; minute += 60)
        {
            quiet.AdvanceTo(minute);
            watched.AdvanceTo(minute);
            foreach (int id in watched.People())
            {
                watched.Look(id);
                watched.Where(id);
                watched.Why(id);
            }
            for (int place = 0; place < watched.Graph.Places.Count; place++) watched.At(place);
            foreach (var e in watched.Chronicle())
            {
                watched.Tell(e);
                watched.Because(e.Id);
            }
            watched.TakeCensus();
            watched.Hash();
        }
        Assert.Equal(quiet.Hash(), watched.Hash());
    }

    [Fact]
    public void The_number_and_the_names_agree_at_every_midnight_and_nothing_outgrows_its_cap()
    {
        var settings = new LifeSettings { ChronicleCap = 300, DepartedCap = 20 };
        var life = Worlds.New(settings: settings);
        Worlds.Trouble(life);
        var g = life.Graph;
        long last = 0;
        for (int day = 1; day <= 40; day++)
        {
            life.AdvanceTo((long)day * Rules.Day);
            for (int place = 0; place < g.Places.Count; place++)
            {
                Assert.True(life.Nameless(place) >= 0, $"day {day}: {g.Places[place].Name} follows more people than live there");
                foreach (PostKind kind in Enum.GetValues<PostKind>())
                {
                    Assert.InRange(life.Taken(place, kind), 0, g.Places[place].PostsOf(kind));
                }
            }
            int residents = 0;
            for (int place = 0; place < g.Places.Count; place++) residents += life.Residents(place);
            Assert.Equal(life.Count, residents); // everybody lives somewhere, once

            foreach (int id in life.People())
            {
                var p = life.Look(id)!;
                Assert.InRange(p.Rest, 0, 1000);
                Assert.InRange(p.Company, 0, 1000);
                Assert.True(p.Coin >= 0);
                Assert.True(p.Until >= life.Now);
                Assert.True(p.Bonds.Count <= settings.RelationCap);
                Assert.True(p.Memory.Count <= settings.MemoryCap);
                Assert.Equal(p.Activity == Activity.Travel, p.Position.OnRoad);
                if (p.Position.OnRoad)
                {
                    var way = g.Edges[p.Position.Way];
                    Assert.True((way.A == p.Position.Place && way.B == p.Position.Toward) || (way.B == p.Position.Place && way.A == p.Position.Toward));
                    Assert.InRange(p.Position.PerMille, 0, 1000);
                }
            }
            var kept = life.Chronicle();
            Assert.True(kept.Count <= settings.ChronicleCap);
            Assert.True(life.Remembered().Count <= settings.DepartedCap);
            foreach (var e in kept)
            {
                Assert.True(e.Cause < e.Id, "an event is caused by an earlier one");
                Assert.True(e.Minute <= life.Now);
            }
            Assert.True(life.NextEvent >= last);
            last = life.NextEvent;
        }
        Assert.True(life.Count > 200);
        Assert.True(life.Happened(EventKind.CameOfAge) > 0);
    }

    [Fact]
    public void Danger_drives_people_out_and_calm_brings_them_home_each_for_a_reason()
    {
        var life = Worlds.New();
        int town = 3;
        int before = life.At(town).Count;
        Assert.True(before >= 5);
        life.Apply(Command.SetPlace(Rules.Day, town, life.PlaceNow(town) with { Threat = 800 }, tag: 41));
        life.AdvanceTo(3 * Rules.Day);

        var events = life.Chronicle();
        var rose = events.Single(e => e.Kind == EventKind.ThreatRose);
        Assert.Equal(41, rose.Tag);
        Assert.Equal(town, rose.Place);
        var fled = events.Where(e => e.Kind == EventKind.Fled).ToList();
        Assert.NotEmpty(fled);
        Assert.All(fled, e =>
        {
            Assert.Equal(town, e.Place);
            Assert.Equal(rose.Id, e.Cause);
            Assert.True(e.Minute >= rose.Minute && e.Id > rose.Id); // nobody flees before the danger
        });
        var refuge = events.Where(e => e.Kind == EventKind.TookRefuge).ToList();
        Assert.NotEmpty(refuge);
        Assert.All(refuge, e => Assert.Equal(rose.Id, e.Cause));
        Assert.Equal(rose, life.Because(refuge[0].Id)[0]);
        Assert.True(life.At(town).Count < before);
        Assert.True(life.TakeCensus().Refugees > 0);

        // Guards stay at their post: whoever fled and is a guard now became one afterwards, when kin of theirs was killed.
        var armed = events.Where(e => e.Kind == EventKind.TookUpArms).ToDictionary(e => e.Actor, e => e.Id);
        Assert.All(fled.Where(e => life.Look(e.Actor)?.Role == Role.Guard), e => Assert.True(armed[e.Actor] > e.Id));

        life.Apply(Command.SetPlace(4 * Rules.Day, town, life.PlaceNow(town) with { Threat = 0 }, tag: 42));
        life.AdvanceTo(8 * Rules.Day);
        var eased = life.Chronicle().Single(e => e.Kind == EventKind.ThreatEased);
        var home = life.Chronicle().Where(e => e.Kind == EventKind.Returned).ToList();
        Assert.NotEmpty(home);
        Assert.All(home, e =>
        {
            Assert.Equal(town, e.Place);
            Assert.Equal(eased.Id, e.Cause);
        });
        Assert.Equal(0, life.TakeCensus().Refugees);
    }

    [Fact]
    public void When_a_town_shrinks_the_world_says_who_went()
    {
        var life = Worlds.New();
        int town = 5;
        int followed = life.Residents(town);
        Assert.True(followed > 4);
        life.Apply(Command.SetPlace(100, town, life.PlaceNow(town) with { Population = 4 }));
        life.AdvanceTo(Rules.Day);

        Assert.Equal(4, life.Residents(town));
        Assert.Equal(0, life.Nameless(town));
        long gone = life.Happened(EventKind.Migrated) + life.Happened(EventKind.Left) + life.Happened(EventKind.KilledInFall);
        Assert.Equal(followed - 4, gone);
        Assert.Equal(0, life.Happened(EventKind.KilledInFall)); // a quiet town empties by leaving, not dying

        // In a town that falls, those still inside die of it.
        var fallen = Worlds.New();
        fallen.Apply(Command.SetPlace(100, town, new PlaceState(0, -1, 900)));
        fallen.AdvanceTo(Rules.Day);
        Assert.Equal(0, fallen.Residents(town));
        Assert.True(fallen.Happened(EventKind.KilledInFall) > 0);
        var death = fallen.Chronicle().First(e => e.Kind == EventKind.KilledInFall);
        Assert.Equal([EventKind.Dwindled, EventKind.ThreatRose, EventKind.OwnerChanged], fallen.Because(death.Id).Select(e => e.Kind));
    }

    [Fact]
    public void A_death_in_the_game_is_mourned_in_the_world()
    {
        var life = Worlds.New();
        var victim = life.People().Select(id => life.Look(id)!).First(p => p.Bonds.Any(b => b.Kin));
        life.Apply(Command.Kill(30, victim.Id, tag: 9));
        life.AdvanceTo(60);

        Assert.False(life.Alive(victim.Id));
        Assert.Null(life.Look(victim.Id));
        var slain = life.Chronicle().Single(e => e.Kind == EventKind.Slain);
        Assert.Equal(victim.Id, slain.Actor);
        Assert.Equal(9, slain.Tag);
        var mourners = life.Chronicle().Where(e => e.Kind == EventKind.Mourned).ToList();
        Assert.Equal(victim.Bonds.Count, mourners.Count);
        Assert.All(mourners, e =>
        {
            Assert.Equal(slain.Id, e.Cause);
            Assert.Contains(e.Id, life.Look(e.Actor)!.Memory);
        });
        Assert.Contains(life.Remembered(), d => d.Id == victim.Id && d.How == EventKind.Slain);
        Assert.Contains("not among the living", life.Why(victim.Id));

        life.Apply(Command.Kill(90, victim.Id)); // already dead: nothing happens
        life.AdvanceTo(120);
        Assert.Equal(1, life.Happened(EventKind.Slain));
    }

    [Fact]
    public void People_keep_hours_travel_and_make_friends()
    {
        var life = Worlds.New(places: 60);
        life.AdvanceTo(20 * Rules.Day + 3 * 60); // three in the morning
        var census = life.TakeCensus();
        Assert.True(census.ByActivity[Activity.Sleep] > census.People / 2, "most people sleep at night");

        life.AdvanceTo(20 * Rules.Day + 11 * 60); // eleven in the morning
        census = life.TakeCensus();
        Assert.True(census.ByActivity[Activity.Work] > census.People / 3, "many people work by day");
        Assert.True(census.OnRoad > 0, "somebody is on the road");
        Assert.True(life.Happened(EventKind.Befriended) > 0);

        int traveller = life.People().First(id => life.Where(id)!.Value.OnRoad);
        var at = life.Where(traveller)!.Value;
        life.AdvanceTo(life.Now + 1);
        var later = life.Where(traveller);
        Assert.True(later is null || !later.Value.OnRoad || later.Value.Way != at.Way || later.Value.PerMille >= at.PerMille);
        Assert.Contains("chose to", life.Why(traveller));
    }

    [Fact]
    public void A_cut_road_is_not_walked()
    {
        var life = Worlds.New();
        var g = life.Graph;
        for (int way = 0; way < g.Edges.Count; way += 2) life.Apply(Command.SetRoad(10, way, open: false));
        life.AdvanceTo(12 * 60); // those already walking a cut way finish it
        life.AdvanceTo(6 * Rules.Day);
        Assert.Equal((g.Edges.Count + 1) / 2, life.Happened(EventKind.RoadClosed));
        for (int way = 0; way < g.Edges.Count; way += 2) Assert.Empty(life.On(way));
    }

    [Fact]
    public void A_save_of_another_map_or_a_broken_one_is_refused()
    {
        var life = Worlds.New();
        life.AdvanceTo(Rules.Day);
        var saved = Worlds.Bytes(life);

        Assert.Throws<InvalidDataException>(() => Life.Read(new MemoryStream(saved), SyntheticGraph.Make(99, 40)));
        Assert.Throws<InvalidDataException>(() => Life.Read(new MemoryStream(saved, 0, saved.Length / 2), life.Graph));
        Assert.Throws<InvalidDataException>(() => Life.Read(new MemoryStream(new byte[64]), life.Graph));
        Assert.Throws<ArgumentOutOfRangeException>(() => life.Apply(Command.SetPlace(0, 4000, default)));
        Assert.Throws<ArgumentOutOfRangeException>(() => life.AdvanceTo(life.Now - 1));
    }
}

public class GraphTests
{
    [Fact]
    public void A_map_from_a_seed_is_one_country_and_always_the_same()
    {
        var a = SyntheticGraph.Make(7, 120);
        var b = SyntheticGraph.Make(7, 120);
        Assert.Equal(a.Hash, b.Hash);
        Assert.NotEqual(a.Hash, SyntheticGraph.Make(8, 120).Hash);
        Assert.Equal(120, a.Places.Count);
        Assert.True(a.Connected);
        Assert.All(a.Places, p => Assert.True(a.WaysFrom(p.Id).Count >= 1));
    }

    [Fact]
    public void A_route_is_the_cheapest_way_and_goes_round_a_cut()
    {
        var g = new WorldGraph(
            [new Region(0, "Plain", 0)],
            Enumerable.Range(0, 4).Select(i => new Place(i, $"P{i}", PlaceKind.Village, 0, i, 0, new int[WorldGraph.PostKinds])),
            [
                new Edge(0, 0, 1, 100, RoadKind.Road, 0),
                new Edge(1, 1, 3, 100, RoadKind.Road, 0),
                new Edge(2, 0, 2, 50, RoadKind.Wild, 0), // shorter, but open country: dearer than the road
                new Edge(3, 2, 3, 50, RoadKind.Wild, 0),
            ]);
        Assert.Equal(new[] { 0, 1 }, g.Route(0, 3));
        Assert.Equal(new[] { 1, 0 }, g.Route(3, 0));
        Assert.Empty(g.Route(2, 2)!);

        var cut = new bool[4];
        cut[1] = true;
        Assert.Equal(new[] { 2, 3 }, g.Route(0, 3, cut));
        cut[3] = true;
        Assert.Null(g.Route(0, 3, cut));
    }

    [Fact]
    public void A_map_written_as_a_document_reads_back_the_same()
    {
        var g = SyntheticGraph.Make(3, 30);
        string json = g.ToJson();
        var back = WorldGraph.FromJson(json);
        Assert.Equal(g.Hash, back.Hash);
        Assert.Contains("\"tavern\"", json);

        Assert.Throws<InvalidDataException>(() => WorldGraph.FromJson(json.Replace("\"format\": 1", "\"format\": 2")));
        Assert.Throws<ArgumentException>(() => new WorldGraph([new Region(0, "R", 0)],
            [new Place(0, "A", PlaceKind.Town, 0, 0, 0, new int[WorldGraph.PostKinds])], [new Edge(0, 0, 0, 10, RoadKind.Road, 0)]));
    }
}

public class KeyedTests
{
    [Fact]
    public void A_draw_is_a_function_of_its_key_and_nothing_else()
    {
        // Pinned: every saved world depends on these numbers staying what they are.
        Assert.Equal(Keyed.Hash(1, 2, 3, Purpose.Decide, 4), Keyed.Hash(1, 2, 3, Purpose.Decide, 4));
        Assert.Equal(0xe220a8397b1dcdafUL, Keyed.Mix(0));
        Assert.NotEqual(Keyed.Hash(1, 2, 3, Purpose.Decide, 4), Keyed.Hash(1, 2, 3, Purpose.Road, 4));
        Assert.NotEqual(Keyed.Hash(1, 2, 3, Purpose.Decide, 4), Keyed.Hash(1, 3, 2, Purpose.Decide, 4));

        var seen = new int[10];
        for (int i = 0; i < 100_000; i++)
        {
            int n = Keyed.Below(Keyed.Hash(5, i, 0, Purpose.Trait), 10);
            Assert.InRange(n, 0, 9);
            seen[n]++;
        }
        Assert.All(seen, n => Assert.InRange(n, 9_500, 10_500));
        Assert.Equal(0, Keyed.Below(123, 0));
        Assert.Equal(7, Keyed.Between(123, 7, 7));
    }

    [Fact]
    public void Curves_are_read_in_whole_numbers()
    {
        Assert.Equal(1000, Rules.At(Rules.Tired, 0));
        Assert.Equal(0, Rules.At(Rules.Tired, 1000));
        Assert.Equal(545, Rules.At(Rules.Tired, 450));
        Assert.Equal(1000, Rules.At(Rules.Tired, -5));
        Assert.True(Rules.Within(Rules.Shift(Role.Keeper, 1), 0));
        Assert.False(Rules.Within(Rules.Shift(Role.Keeper, 1), 2));
        Assert.True(Rules.Within(Rules.Shift(Role.Guard, 1), 23));
        Assert.False(Rules.Within(Rules.Shift(Role.Drifter, 1), 12));
        Assert.Equal(120, Rules.Left(Rules.Shift(Role.Farmer, 1), 15));
        Assert.Equal(9, SyntheticGraph.Root(99));
        Assert.Equal(Rules.Name(1, 5), Rules.Name(1, 5));
    }
}
