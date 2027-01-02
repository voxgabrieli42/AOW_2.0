using System.Text.Json;
using ArtOfWar.Core.Hosting;
using MoonSharp.Interpreter;

namespace ArtOfWar.Core.Tests;

/// <summary>
/// The magistrates in the game (docs/mechanics/CITIES.md "In the game"): what the game mod writes for them each strategic day (<see cref="CityFeed"/>), and
/// the KenshiLua script that reads it (src/ArtOfWar.Meitou/mod/scripts/init/magistrate.lua), run in MoonSharp, as the game runs its KenshiLua
/// mods, against the parts of KenshiLua's API it uses: a mod's own files, json, the world's doors, door orders (queued, at most 16 a tick, and
/// carried out by the world after the tick, as KenshiLuaHost.MaxActionsPerTick and the world's commands have it), and coroutines that wait.
/// </summary>
public class MagistrateTests
{
    const double Extent = 147456;

    // Two nations at war on a world put on the game's towns; b's army at its own place beside a's place `border`.
    static (World W, Faction A, Faction B, Site Border, Army Foe) AtWar(bool anchored = true)
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 4, StartFactions: 3));
        if (anchored)
        {
            var rng = new Rng(5);
            Assert.True(Anchoring.Anchor(w, [.. Enumerable.Range(0, 200).Select(i => new RealPlace($"Town {i}", (i % 5 + rng.Range(0, 0.8)) / 5, (i % 3 + rng.Range(0, 0.9)) / 3, i % 3, i % 60))]));
        }
        Sim.Reindex(w);
        var border = w.Sites.First(s => s.Owner is int o && s.Neighbors.Any(n => w.Sites[n].Owner is int p && p != o)); // where two nations meet
        var from = w.Sites[border.Neighbors.First(n => w.Sites[n].Owner is int p && p != border.Owner)];
        var (a, b) = (w.Factions.Get(border.Owner!.Value)!, w.Factions.Get(from.Owner!.Value)!);
        Sim.DeclareWar(w, a.Id, b.Id);
        from.Garrison = 300;
        var raised = Armies.RaiseArmy(w, b.Id, from.Id, 100, null);
        Assert.True(raised.Ok, raised.Reason);
        return (w, a, b, border, w.Armies.Get((int)raised["army"]!)!);
    }

    static JsonElement Place(string doc, int id) => JsonDocument.Parse(doc).RootElement.GetProperty("places").EnumerateArray().First(p => p.GetProperty("id").GetInt32() == id);

    [Fact]
    public void The_feed_says_where_each_place_stands_in_the_game_and_whether_an_enemy_is_near()
    {
        var (w, a, _, border, foe) = AtWar();
        string doc = CityFeed.Json(w, Extent);
        var p = Place(doc, border.Id);
        Assert.Equal(Math.Round((border.X / w.Size * 2 - 1) * Extent, 1), p.GetProperty("x").GetDouble());
        Assert.Equal(Math.Round((border.Y / w.Size * 2 - 1) * Extent, 1), p.GetProperty("z").GetDouble());
        Assert.Equal((a.Id, a.Name, Cities.MagistrateOf(w, border)?.Name), (p.GetProperty("owner").GetInt32(), p.GetProperty("nation").GetString(), p.TryGetProperty("magistrate", out var k) ? k.GetString() : null));
        Assert.True(p.GetProperty("threat").GetBoolean(), "an enemy army a day's march away");
        Assert.False(p.GetProperty("siege").GetBoolean());
        Assert.Equal(w.Sites.Count(s => s.Owner is int o && w.Factions.Has(o)), JsonDocument.Parse(doc).RootElement.GetProperty("places").GetArrayLength());

        foe.Site = border.Id;
        p = Place(CityFeed.Json(w, Extent), border.Id);
        Assert.True(p.GetProperty("siege").GetBoolean() && p.GetProperty("threat").GetBoolean(), "the enemy at its gate");

        Assert.False(p.GetProperty("opened").GetBoolean());
        Sim.Log(w, "treachery", "somebody opened the gate", new(A: foe.Faction, B: a.Id, Site: border.Id));
        Assert.True(Place(CityFeed.Json(w, Extent), border.Id).GetProperty("opened").GetBoolean(), "a spy opened it");
        w.Tick += CityFeed.Opened;
        Assert.False(Place(CityFeed.Json(w, Extent), border.Id).GetProperty("opened").GetBoolean(), "not for ever");
    }

    [Fact]
    public void A_world_not_on_the_game_towns_tells_the_magistrates_nothing()
    {
        var doc = JsonDocument.Parse(CityFeed.Json(AtWar(anchored: false).W, Extent)).RootElement;
        Assert.False(doc.GetProperty("anchored").GetBoolean());
        Assert.Equal(0, doc.GetProperty("places").GetArrayLength());
    }

    // ───────────── the script ─────────────

    const string KenshiLua = """
        itemType = { BUILDING = 1, CHARACTER = 2, DOOR = 9 }
        budget, budget_next, most = 16, nil, 0
        local queued = {}
        local function order(d, field, value) -- a world action: queued while the tick has some left, carried out after it
          if budget <= 0 then return false end
          budget = budget - 1
          queued[#queued + 1] = function() d[field] = value end
          return true
        end
        local DoorMT = { __index = {
          isGate = function(d) return d.gate end, isBroken = function(d) return d.broken end, isPlayer = function(d) return d.player end,
          isOpen = function(d) return d.open end, isLocked = function(d) return d.locked end,
          openDoor = function(d) return order(d, "open", true) end, closeDoor = function(d) return order(d, "open", false) end,
          lockDoor = function(d) return order(d, "locked", true) end, unlockDoor = function(d) return order(d, "locked", false) end,
        } }
        doors = {}
        function door(t) t.gate = t.gate ~= false; t.open = t.open == true; t.locked = t.locked == true; doors[t.building] = setmetatable(t, DoorMT) end
        function getGameWorld()
          local function all() local out = {}; for _, d in pairs(doors) do out[#out + 1] = d end; return out end
          return { getDoors = function() return all() end,
            getObjectsWithinSphere = function(_, pos, r, kind) -- as KenshiLua has it: a circle on the ground, round x and z (or y)
              local out, cx, cz = {}, pos.x or 0, pos.z or pos.y or 0
              if kind ~= itemType.DOOR and kind ~= itemType.BUILDING then return out end
              for _, d in ipairs(all()) do if (d.x - cx) ^ 2 + (d.z - cz) ^ 2 <= r * r then out[#out + 1] = d end end
              return out
            end }
        end
        io = { open = function(path) local t = __file(path); if t == nil then return nil end; return { read = function() return t end, close = function() return true end } end }
        json = { decode = function(s) return __decode(s) end }
        local tasks = {}
        Meitou = { spawn = function(fn) tasks[#tasks + 1] = coroutine.create(fn); return #tasks end, wait = function(s) coroutine.yield(s) end }
        function step() -- one look of the script: a tick, after which the world carries out what was queued
          local start = budget_next or 16
          budget, budget_next = start, nil
          for _, t in ipairs(tasks) do
            if coroutine.status(t) ~= "dead" then
              local ok, err = coroutine.resume(t)
              if not ok then error(err) end
            end
          end
          most = math.max(most, start - budget)
          for _, f in ipairs(queued) do f() end
          queued = {}
        end
        function state(id) local d = doors[id]; return (d.open and "open" or "shut") .. "," .. (d.locked and "locked" or "free") end
        """;

    sealed class Game
    {
        public readonly Script Lua = new(CoreModules.Preset_Default);
        public string? Cities;

        public Game()
        {
            Lua.Globals["__file"] = (Func<string, string?>)(path => path == "cities.json" ? Cities : null);
            Lua.Globals["__decode"] = (Func<string, DynValue>)Decode;
            Lua.DoString(KenshiLua);
        }

        // KenshiLua's json.decode: nil for anything but a string holding valid JSON.
        DynValue Decode(string text)
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                return ToLua(doc.RootElement);
            }
            catch (JsonException)
            {
                return DynValue.Nil;
            }
        }

        DynValue ToLua(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                {
                    var t = new Table(Lua);
                    foreach (var p in e.EnumerateObject()) t.Set(p.Name, ToLua(p.Value));
                    return DynValue.NewTable(t);
                }
                case JsonValueKind.Array:
                {
                    var t = new Table(Lua);
                    int i = 0;
                    foreach (var x in e.EnumerateArray()) t.Set(++i, ToLua(x));
                    return DynValue.NewTable(t);
                }
                case JsonValueKind.String: return DynValue.NewString(e.GetString());
                case JsonValueKind.Number: return DynValue.NewNumber(e.GetDouble());
                case JsonValueKind.True: return DynValue.True;
                case JsonValueKind.False: return DynValue.False;
                default: return DynValue.Nil;
            }
        }

        public void Start() => Lua.DoString(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "lua", "magistrate.lua")));

        public void Step() => Lua.Call(Lua.Globals["step"]);

        public void Door(string id, double x, double z, string more = "") => Lua.DoString($"door{{ building = '{id}', x = {x}, z = {z}{more} }}");

        public string State(string id) => Lua.Call(Lua.Globals["state"], id).String;
    }

    static string Feed(int day, params (double X, double Z, bool Threat, bool Opened)[] places) => JsonSerializer.Serialize(new
    {
        v = 1, day, anchored = true,
        places = places.Select((p, i) => new { id = i, name = $"Town {i}", x = p.X, z = p.Z, owner = 1, nation = "The Holy Nation", siege = false, threat = p.Threat, opened = p.Opened }),
    });

    [Fact]
    public void Under_threat_the_magistrate_closes_and_locks_the_towns_gates_and_unlocks_them_when_it_has_passed()
    {
        var g = new Game();
        g.Door("gate", 100, 100, ", open = true");
        g.Door("far", 5000, 0, ", open = true");
        g.Door("theirs", 150, 50, ", open = true, player = true");
        g.Door("house", 120, 80, ", gate = false, open = true");
        g.Door("barred", -100, 0, ", locked = true");
        g.Door("broken", 0, 120, ", open = true, broken = true");
        g.Cities = Feed(10, (0, 0, true, false));
        g.Start();
        g.Step();
        Assert.Equal("shut,locked", g.State("gate"));
        Assert.Equal(("open,free", "open,free", "open,free", "open,free"), (g.State("far"), g.State("theirs"), g.State("house"), g.State("broken")));
        Assert.Equal("shut,locked", g.State("barred"));
        g.Step(); // it looks once more after giving orders, and finds them carried out

        g.Lua.DoString("doors.gate.open = true"); g.Step();
        Assert.Equal("open,locked", g.State("gate")); // the same day: left as it is

        g.Cities = Feed(11, (0, 0, false, false)); g.Step();
        Assert.Equal("open,free", g.State("gate"));
        Assert.Equal("shut,locked", g.State("barred")); // it was not the magistrate who locked it

        g.Cities = Feed(12, (0, 0, true, false)); g.Step();
        Assert.Equal("shut,locked", g.State("gate"));
        g.Cities = Feed(13, (0, 0, true, true)); g.Step();
        Assert.Equal(("open,free", "open,free"), (g.State("gate"), g.State("barred"))); // a spy opened them
    }

    [Fact]
    public void With_more_gates_than_a_tick_has_actions_it_gets_through_them_over_a_few_looks()
    {
        var g = new Game();
        for (int i = 0; i < 12; i++) g.Door($"g{i}", 100 * Math.Cos(i), 100 * Math.Sin(i), ", open = true");
        g.Cities = Feed(1, (0, 0, true, false));
        g.Start();
        g.Step();
        Assert.Equal(8, Enumerable.Range(0, 12).Count(i => g.State($"g{i}") == "shut,locked")); // 16 orders: 8 gates closed and locked
        g.Step();
        Assert.All(Enumerable.Range(0, 12), i => Assert.Equal("shut,locked", g.State($"g{i}")));
        g.Cities = Feed(2, (0, 0, false, false));
        g.Step();
        Assert.All(Enumerable.Range(0, 12), i => Assert.Equal("shut,free", g.State($"g{i}")));
        Assert.Equal(16, g.Lua.Globals.Get("most").Number);
    }

    [Fact]
    public void A_lock_the_tick_had_no_action_left_for_is_not_the_magistrates_to_undo()
    {
        var g = new Game();
        g.Door("gate", 0, 0, ", open = true");
        g.Cities = Feed(1, (0, 0, true, false));
        g.Start();
        g.Lua.DoString("budget_next = 1"); g.Step();
        Assert.Equal("shut,free", g.State("gate")); // closed; the lock was refused
        g.Lua.DoString("doors.gate.locked = true"); g.Step(); // somebody else locked it
        g.Cities = Feed(2, (0, 0, false, false)); g.Step();
        Assert.Equal("shut,locked", g.State("gate"));
    }

    [Fact]
    public void The_gates_of_a_town_that_leaves_the_feed_are_let_go()
    {
        var g = new Game();
        g.Door("gate", 0, 0, ", open = true");
        g.Cities = Feed(1, (0, 0, true, false));
        g.Start();
        g.Step();
        Assert.Equal("shut,locked", g.State("gate"));
        g.Cities = Feed(2); g.Step();
        Assert.Equal("shut,free", g.State("gate"));
    }

    [Fact]
    public void Without_a_feed_the_magistrate_does_nothing()
    {
        var g = new Game();
        g.Door("gate", 0, 0, ", open = true");
        g.Start();
        for (int i = 0; i < 3; i++) g.Step();
        Assert.Equal("open,free", g.State("gate"));
        g.Cities = "{ not json"; g.Step();
        Assert.Equal("open,free", g.State("gate"));
    }
}
