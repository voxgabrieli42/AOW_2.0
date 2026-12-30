using System.Text.Json;
using System.Text.Json.Nodes;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// Saving and resuming a world exactly (strategic-server/src/persist.js): the random generator's state is saved too, so a restored world
/// continues identically to the one that was saved. Saves are interchangeable with the Node server's, both ways; fields this model does
/// not know are kept and written back.
/// </summary>
public static class Persist
{
    const string NotASave = "not a recognised world save (version mismatch or corrupt file)";

    public static string Serialize(World w) => WorldJson.Json(WorldJson.Save(w));

    public static World Deserialize(string text)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = 512 });
        }
        catch (JsonException e)
        {
            throw new InvalidDataException(NotASave, e);
        }
        if (root is not JsonObject d || d["version"] is not JsonValue v || v.GetValueKind() != JsonValueKind.Number || v.GetValue<double>() != WorldJson.Version
            || d["world"] is not JsonObject wo || wo["sites"] is not JsonArray)
            throw new InvalidDataException(NotASave);

        var noCourt = new HashSet<Faction>();
        var w = ReadWorld(new Reader(wo), noCourt);
        w.Rng = new Rng(w.Seed);
        w.Rng.SetState(Number(d["rngState"]));
        Migrate(w, noCourt);
        Sim.Reindex(w);
        return w;
    }

    /// <summary>
    /// Writes to a temporary file and renames it, so a crash mid-save never leaves a half-written world behind. Returns the size.
    /// </summary>
    public static long SaveToFile(World w, string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string tmp = file + ".tmp";
        File.WriteAllText(tmp, Serialize(w));
        File.Move(tmp, file, overwrite: true);
        return new FileInfo(file).Length;
    }

    public static World? LoadFromFile(string file) => File.Exists(file) ? Deserialize(File.ReadAllText(file)) : null;

    /// <summary>
    /// Saves written by an older version lack the fields later features added: they get neutral defaults, so an old world keeps running.
    /// </summary>
    static void Migrate(World w, HashSet<Faction> noCourt)
    {
        if (Sim.Or0(w.NextArmyId) == 0) w.NextArmyId = 1;
        if (Sim.Or0(w.NextMessengerId) == 0) w.NextMessengerId = 1;
        w.Battles ??= new JsMap<int, Battle>();
        if (Sim.Or0(w.NextBattleId ?? 0) == 0) w.NextBattleId = 1;
        if (Sim.Or0(w.NextPlotId) == 0) w.NextPlotId = 1;
        if (Sim.Or0(w.NextBountyId) == 0) w.NextBountyId = 1;
        if (Sim.Or0(w.NextMemberId) == 0) w.NextMemberId = 1;
        foreach (var f in w.Factions.Values)
        {
            if (f.Members.Count == 0 || noCourt.Contains(f)) Hierarchy.InitHierarchy(w, f); // a save from before courts existed gets a fresh court
        }
    }

    // ───────────── Reading ─────────────

    /// <summary>
    /// The fields of a JSON object, remembering which were read so the rest can be kept.
    /// </summary>
    sealed class Reader(JsonObject o)
    {
        readonly HashSet<string> _read = [];

        public JsonNode? this[string key]
        {
            get
            {
                _read.Add(key);
                return o[key];
            }
        }

        public bool Has(string key) => o[key] is not null;

        public JsonObject? Rest()
        {
            JsonObject? rest = null;
            foreach (var (k, v) in o)
            {
                if (_read.Contains(k) || k is "session" or "_mods") continue;
                (rest ??= [])[k] = v?.DeepClone();
            }
            return rest;
        }
    }

    static Reader Obj(JsonNode? n) => new(n as JsonObject ?? throw new InvalidDataException(NotASave));

    /// <summary>
    /// A number as JavaScript would read it from a save: a missing field or null is NaN here only where the server would compute with
    /// undefined; callers use <see cref="NumberOrNull"/> for optional fields.
    /// </summary>
    static double Number(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<double>() : JsMath.NaN;

    public static double? NumberOrNull(JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.TryGetValue(out double d) ? d : v.Deserialize<double>() : null;

    static int Int(JsonNode? n) => NumberOrNull(n) is double d && !double.IsNaN(d) ? (int)d : 0;

    public static int? IntOrNull(JsonNode? n) => NumberOrNull(n) is double d ? (int)d : null;

    static string Str(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : "";

    static string? StrOrNull(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

    static bool Bool(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.True;

    static bool? BoolOrNull(JsonNode? n) => n is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValueKind() == JsonValueKind.True : null;

    static List<T> List<T>(JsonNode? n, Func<JsonNode?, T> item) => n is JsonArray a ? [.. a.Select(item)] : [];

    static List<int> Ints(JsonNode? n) => List(n, Int);

    static JsMap<TKey, TValue> Map<TKey, TValue>(JsonNode? n, Func<JsonNode?, TKey> key, Func<JsonNode?, TValue> value) where TKey : notnull
    {
        var map = new JsMap<TKey, TValue>();
        if (n is JsonObject o && o["__map"] is JsonArray entries)
        {
            foreach (var e in entries.OfType<JsonArray>()) map.Set(key(e[0]), value(e.Count > 1 ? e[1] : null));
        }
        return map;
    }

    static JsSet<T> Set<T>(JsonNode? n, Func<JsonNode?, T> item) where T : notnull
    {
        var set = new JsSet<T>();
        if (n is JsonObject o && o["__set"] is JsonArray items)
        {
            foreach (var x in items) set.Add(item(x));
        }
        return set;
    }

    static JsIdObject<double> IdObject(JsonNode? n)
    {
        var obj = new JsIdObject<double>();
        if (n is JsonObject o)
        {
            foreach (var (k, v) in o)
            {
                if (int.TryParse(k, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int id)) obj[id] = Number(v);
            }
        }
        return obj;
    }

    static JsIdObject<double>? IdObjectOrNull(JsonNode? n) => n is JsonObject ? IdObject(n) : null;

    /// <summary>
    /// A dictionary of numbers whose key order matters, in the order the save wrote it.
    /// </summary>
    static JsMap<string, double> Numbers(JsonNode? n)
    {
        var map = new JsMap<string, double>();
        if (n is JsonObject o)
        {
            foreach (var (k, v) in o) map.Set(k, Number(v));
        }
        return map;
    }

    static World ReadWorld(Reader r, HashSet<Faction> noCourt)
    {
        var w = new World
        {
            Seed = Number(r["seed"]), Size = Number(r["size"]), Rng = new Rng(0), Tick = Int(r["tick"]), Sites = List(r["sites"], n => ReadSite(Obj(n))),
            Factions = Map(r["factions"], Int, n => ReadFaction(Obj(n), noCourt)),
            Squads = Map(r["squads"], Int, n => ReadSquad(Obj(n))),
            Wars = Map(r["wars"], Str, n => ReadWar(Obj(n))),
            Alliances = Set(r["alliances"], Str),
            Truces = Map(r["truces"], Str, Int),
            Events = List(r["events"], n => ReadEvent(Obj(n))),
            History = List(r["history"], n => ReadSummary(Obj(n))),
            UsedNames = Set(r["usedNames"], Str),
            Chronicle = Map(r["chronicle"], Int, n => ReadChronicle(Obj(n))),
            Routes = Map(r["routes"], Str, n => ReadRoute(Obj(n))),
            Vassals = Map(r["vassals"], Int, n => ReadVassal(Obj(n))),
            Accounts = Map(r["accounts"], Str, n => new Account(n as JsonObject ?? [])),
            Armies = Map(r["armies"], Int, n => ReadArmy(Obj(n))),
            Messengers = Map(r["messengers"], Int, n => ReadMessenger(Obj(n))),
            Plots = Map(r["plots"], Int, n => ReadPlot(Obj(n))),
            Bounties = List(r["bounties"], n => ReadBounty(Obj(n))),
        };
        var stats = Obj(r["stats"] ?? new JsonObject());
        foreach (var (k, v) in Numbers(stats["events"])) w.Stats.Events.Set(k, (int)v);
        w.Stats.PeakEver = IntOrNull(stats["peakEver"]);
        w.Seq = Int(r["seq"]);
        w.NextFactionId = Int(r["nextFactionId"]);
        w.NextSquadId = Int(r["nextSquadId"]);
        w.Bots = Ints(r["bots"]);
        w.NextArmyId = IntOrNull(r["nextArmyId"]) ?? 0;
        w.NextMessengerId = IntOrNull(r["nextMessengerId"]) ?? 0;
        w.NextPlotId = IntOrNull(r["nextPlotId"]) ?? 0;
        w.NextBountyId = IntOrNull(r["nextBountyId"]) ?? 0;
        w.NextMemberId = IntOrNull(r["nextMemberId"]) ?? 0;
        w.Activity = NumberOrNull(r["activity"]) ?? 1;
        w.OnlinePlayers = IntOrNull(r["onlinePlayers"]) ?? 0;
        w.BotQueue = r["botQueue"] is JsonArray q ? Ints(q) : null;
        w.Battles = r.Has("battles") ? Map(r["battles"], Int, n => ReadBattle(Obj(n))) : null;
        w.NextBattleId = IntOrNull(r["nextBattleId"]);
        w.Trade = r["trade"] is JsonObject trade ? (JsonObject)trade.DeepClone() : null;
        w.Extra = r.Rest();
        return w;
    }

    static GameEvent ReadEvent(Reader r) => new()
    {
        Seq = Int(r["seq"]), Tick = Int(r["tick"]), Type = Str(r["type"]), Category = Str(r["category"]), Text = Str(r["text"]),
        Faction = IntOrNull(r["faction"]), A = IntOrNull(r["a"]), B = IntOrNull(r["b"]), Site = IntOrNull(r["site"]),
    };

    static Summary ReadSummary(Reader r) => new(
        Int(r["tick"]), Int(r["factions"]), Int(r["ownedSites"]), Int(r["totalSites"]), Int(r["squads"]), Int(r["wars"]), Int(r["alliances"]),
        Int(r["cities"]), Int(r["towns"]), Str(r["top"]), Int(r["topSites"]));

    static Chronicle ReadChronicle(Reader r) => new()
    {
        Id = Int(r["id"]), Name = Str(r["name"]), Leader = Str(r["leader"]), Archetype = Str(r["archetype"]), Kind = Str(r["kind"]), Born = Int(r["born"]),
        Died = IntOrNull(r["died"]), Cause = StrOrNull(r["cause"]), Parent = IntOrNull(r["parent"]), Events = List(r["events"], n => ReadEvent(Obj(n))),
    };

    static Site ReadSite(Reader r)
    {
        var s = new Site
        {
            Id = Int(r["id"]), X = Number(r["x"]), Y = Number(r["y"]), Terrain = Str(r["terrain"]), Defense = Number(r["defense"]), Fertility = Number(r["fertility"]),
            Ore = Number(r["ore"]), Name = StrOrNull(r["name"]), Neighbors = Ints(r["neighbors"]), Owner = IntOrNull(r["owner"]), Pop = Number(r["pop"]),
            Tier = Int(r["tier"]), Garrison = Number(r["garrison"]), Buildings = Numbers(r["buildings"]),
        };
        foreach (var k in (string[])["fort", "tower", "turret", "gate"]) if (!s.Buildings.Has(k)) s.Buildings.Set(k, 0); // migrate: forts came later, and towers, turrets and gates after them
        s.Pasture = NumberOrNull(r["pasture"]);
        s.Herd = NumberOrNull(r["herd"]) ?? JsMath.Round(HorseRules.HerdCap(s) * HorseRules.Start); // migrate: a save from before horses gets herds by its land
        s.Colony = r["colony"] is JsonObject c ? ReadColony(new Reader(c)) : null;
        s.Conquered = IntOrNull(r["conquered"]);
        s.Expanded = NumberOrNull(r["expanded"]);
        s.Announced = IntOrNull(r["_announced"]);
        if (r["magistrate"] is JsonObject mg)
            s.Magistrate = new Magistrate { Name = Str(mg["name"]), Skill = Number(mg["skill"]), Loyalty = Number(mg["loyalty"]), Since = Int(mg["since"]), Member = IntOrNull(mg["member"]) };
        s.Unrest = NumberOrNull(r["unrest"]);
        s.From = IntOrNull(r["from"]);
        s.Extra = r.Rest();
        return s;
    }

    static Colony ReadColony(Reader r) => new()
    {
        Kind = Str(r["kind"]), Since = Int(r["since"]), Men = Number(r["men"]), Women = Number(r["women"]), Children = Number(r["children"]),
        Houses = Number(r["houses"]), Livestock = Number(r["livestock"]), Granary = Number(r["granary"]), Weapons = Number(r["weapons"]),
        Quartered = Number(r["quartered"]), Remit = Bool(r["remit"]), SelfSufficient = Bool(r["selfSufficient"]), Harvest = Number(r["harvest"]),
        Sent = Number(r["sent"]),
    };

    static Faction ReadFaction(Reader r, HashSet<Faction> noCourt)
    {
        var f = new Faction
        {
            Id = Int(r["id"]), Kind = Str(r["kind"]), Ai = Bool(r["ai"]), Bot = Bool(r["bot"]), Archetype = Str(r["archetype"]), Leader = Str(r["leader"]),
            Name = Str(r["name"]), Capital = Int(r["capital"]), Treasury = Number(r["treasury"]), Cohesion = Number(r["cohesion"]), Parent = IntOrNull(r["parent"]),
            Born = Int(r["born"]), PeakSites = Int(r["peakSites"]), Momentum = NumberOrNull(r["momentum"]) ?? 0, Online = BoolOrNull(r["online"]) ?? true,
            OfflineLosses = IntOrNull(r["offlineLosses"]) ?? 0, Spies = IdObject(r["spies"]), Grudge = IdObject(r["grudge"]),
            Horses = NumberOrNull(r["horses"]) ?? 0,
            Agents = r["agents"] is JsonArray ags ? [.. ags.Select(n => ReadAgent(Obj(n)))] : [], // a save from before spies were people has none
            Intel = r["intel"] is JsonArray its ? [.. its.Select(n => ReadIntel(Obj(n)))] : [],
            Members = List(r["members"], n => ReadMember(Obj(n))),
            Justice = Number(r["justice"]), Research = Number(r["research"]), Tech = Int(r["tech"]),
            Favour = IdObjectOrNull(r["favour"]), SpyLog = IdObjectOrNull(r["_spyLog"]),
            Dist = r.Has("_dist") ? Map(r["_dist"], Int, Int) : null,
            ArmyCooldown = IntOrNull(r["armyCooldown"]), Agitated = IntOrNull(r["agitated"]), Spied = IntOrNull(r["spied"]),
            ProtectedUntil = IntOrNull(r["protectedUntil"]), PanicLaw = StrOrNull(r["panicLaw"]), Faithless = IntOrNull(r["faithless"]),
            NextProposal = IntOrNull(r["nextProposal"]),
        };
        if (r["laws"] is not JsonObject) noCourt.Add(f);
        foreach (var (k, v) in r["laws"] as JsonObject ?? []) f.Laws.Set(k, Str(v));
        if (r["crime"] is JsonObject c)
        {
            var cr = new Reader(c);
            f.Crime = new Crime
            {
                Committed = Int(cr["committed"]), Caught = Int(cr["caught"]), Unpunished = Numbers(cr["unpunished"]), ByOffence = Numbers(cr["byOffence"]),
            };
        }
        f.Empire = r["empire"] is JsonObject e ? ReadEmpire(new Reader(e)) : null;
        f.Proposals = r["proposals"] is JsonArray ps
            ? [.. ps.Select(p => Obj(p)).Select(p => new Proposal(Int(p["id"]), Int(p["from"]), Str(p["what"]), Int(p["until"])))]
            : null;
        f.Extra = r.Rest();
        return f;
    }

    static Agent ReadAgent(Reader o) => new()
    {
        Id = Int(o["id"]), Name = Str(o["name"]), In = Int(o["in"]), Member = ReadMember(Obj(o["member"])), Since = Int(o["since"]),
        Reports = Int(o["reports"]), Last = IntOrNull(o["last"]),
    };

    static IntelReport ReadIntel(Reader o) => new()
    {
        Site = Int(o["site"]), Day = Int(o["day"]), By = Str(o["by"]), Owner = IntOrNull(o["owner"]), Garrison = Number(o["garrison"]), Pop = Number(o["pop"]),
        Works = Numbers(o["works"]),
        Magistrate = o["magistrate"] is JsonObject k ? new IntelKeeper(Str(k["name"]), Number(k["skill"]), Number(k["loyalty"])) : null,
    };

    static Member ReadMember(Reader r)
    {
        var m = new Member
        {
            Id = Int(r["id"]), Name = Str(r["name"]), Kind = Str(r["kind"]), Rank = Str(r["rank"]), Job = Str(r["job"]), Site = Int(r["site"]),
            Skill = Number(r["skill"]), Loyalty = Number(r["loyalty"]), Temper = Number(r["temper"]), Joined = Int(r["joined"]),
            Record = Int(r["record"]), Rebel = Bool(r["rebel"]), House = StrOrNull(r["house"]), Office = StrOrNull(r["office"]), Fief = IntOrNull(r["fief"]),
            Guard = NumberOrNull(r["guard"]), Warden = IntOrNull(r["warden"]), Mission = IntOrNull(r["mission"]), Born = IntOrNull(r["born"]),
            Ambition = NumberOrNull(r["ambition"]), Wealth = NumberOrNull(r["wealth"]), Horse = StrOrNull(r["horse"]), Threatened = IntOrNull(r["threatened"]),
            Hurt = IntOrNull(r["hurt"]),
        };
        if (r["jail"] is JsonObject j)
        {
            var jr = new Reader(j);
            m.Jail = new Jail { Until = Int(jr["until"]), Offence = Str(jr["offence"]), By = IntOrNull(jr["by"]) };
        }
        if (r["order"] is JsonObject o)
        {
            var or = new Reader(o);
            m.Order = new MemberOrder
            {
                Type = Str(or["type"]), Site = IntOrNull(or["site"]), Building = StrOrNull(or["building"]), From = IntOrNull(or["from"]), To = IntOrNull(or["to"]),
                Amount = NumberOrNull(or["amount"]), Remaining = Int(or["remaining"]), Issued = Int(or["issued"]),
            };
        }
        if (r["colony"] is JsonObject c)
        {
            var cr = new Reader(c);
            m.Colony = new MemberColony { Site = Int(cr["site"]), Role = Str(cr["role"]) };
        }
        if (r["sway"] is JsonObject s)
        {
            var sr = new Reader(s);
            m.Sway = new Sway { By = Int(sr["by"]), S = Number(sr["s"]), How = Str(sr["how"]) };
        }
        m.Cover = r["cover"] is JsonObject cv ? IntOrNull(cv["for"]) : null;
        m.Extra = r.Rest();
        return m;
    }

    static Empire ReadEmpire(Reader r)
    {
        var ledger = r["ledger"] is JsonObject l ? new Reader(l) : null;
        return new Empire
        {
            Since = Int(r["since"]), Dynasty = Str(r["dynasty"]), Method = Str(r["method"]), Pay = Number(r["pay"]), Budget = Numbers(r["budget"]),
            Funds = Numbers(r["funds"]), Grain = Number(r["grain"]), Guard = Number(r["guard"]), Edicts = List(r["edicts"], n => ReadEdict(Obj(n))),
            NextEdict = Int(r["nextEdict"]), Movements = Numbers(r["movements"]), Reach = Number(r["reach"]), Delegate = Bool(r["delegate"]),
            Ledger = new Ledger { Now = Numbers(ledger?["now"]), Last = Numbers(ledger?["last"]) },
            Revenue = Number(r["revenue"]),
        };
    }

    static Edict ReadEdict(Reader r) => new()
    {
        Id = Int(r["id"]), Type = Str(r["type"]), Text = Str(r["text"]), Target = IntOrNull(r["target"]), By = Str(r["by"]), Issued = Int(r["issued"]),
        Stage = Str(r["stage"]), At = Int(r["at"]), Force = Bool(r["force"]), Sent = IntOrNull(r["sent"]), Until = IntOrNull(r["until"]),
    };

    static Squad ReadSquad(Reader r) => new()
    {
        Id = Int(r["id"]), Size = Number(r["size"]), Site = Int(r["site"]), Born = Int(r["born"]), Favour = IdObjectOrNull(r["favour"]),
    };

    static War ReadWar(Reader r)
    {
        var x = new War
        {
            A = Int(r["a"]), B = Int(r["b"]), Start = Int(r["start"]), Exh = IdObject(r["exh"]), Civil = Bool(r["civil"]),
            Reason = StrOrNull(r["reason"]) is { Length: > 0 } reason ? reason : "conquest",
        };
        if (r["score"] is JsonObject) x.Score = IdObject(r["score"]);
        else
        {
            x.Score[x.A] = 0;
            x.Score[x.B] = 0;
        }
        return x;
    }

    static TradeRoute ReadRoute(Reader r) => new()
    {
        A = Int(r["a"]), B = Int(r["b"]), Path = Ints(r["path"]), Since = Int(r["since"]), Volume = Number(r["volume"]), Guard = Bool(r["guard"]),
        Raided = Int(r["raided"]), Caravans = Int(r["caravans"]),
    };

    static Vassalage ReadVassal(Reader r) => new() { Lord = Int(r["lord"]), Since = Int(r["since"]), Until = Int(r["until"]) };

    static Army ReadArmy(Reader r)
    {
        var a = new Army
        {
            Id = Int(r["id"]), Faction = Int(r["faction"]), General = IntOrNull(r["general"]), Troops = Number(r["troops"]), Elite = NumberOrNull(r["elite"]),
            Morale = Number(r["morale"]), Supply = Number(r["supply"]), Site = Int(r["site"]), Path = Ints(r["path"]), Progress = Int(r["progress"]),
            Mission = Str(r["mission"]), Target = IntOrNull(r["target"]), Born = Int(r["born"]), IdleSince = Int(r["idleSince"]), Fought = Int(r["fought"]),
            Kit = r["kit"] is JsonObject ? Numbers(r["kit"]) : null, Levy = BoolOrNull(r["levy"]), Detached = BoolOrNull(r["detached"]),
            Name = StrOrNull(r["name"]), NextUnit = IntOrNull(r["nextUnit"]), Wounded = NumberOrNull(r["wounded"]), Discipline = IntOrNull(r["discipline"]),
            Cross = BoolOrNull(r["cross"]), Horses = NumberOrNull(r["horses"]),
        };
        a.Units = r["units"] is JsonArray us ? [.. us.Select(u => ReadUnit(Obj(u)))] : null;
        if (r["incoming"] is JsonObject i)
        {
            var ir = new Reader(i);
            a.Incoming = new Incoming(Int(ir["member"]), Int(ir["at"]));
        }
        a.Extra = r.Rest();
        return a;
    }

    static Unit ReadUnit(Reader r)
    {
        var l = Obj(r["leader"] ?? new JsonObject());
        return new Unit
        {
            Id = Int(r["id"]), Name = Str(r["name"]), N = Number(r["n"]), Order = Str(r["order"]),
            Leader = new UnitLeader(Str(l["name"]), Number(l["skill"]), IntOrNull(l["member"])),
            Special = Bool(r["special"]), Train = StrOrNull(r["train"]), Panic = IntOrNull(r["panic"]), Xp = NumberOrNull(r["xp"]),
            Men = r["men"] is JsonArray ? Ints(r["men"]) : null,
        };
    }

    static Messenger ReadMessenger(Reader r)
    {
        var l = Obj(r["load"] ?? new JsonObject());
        return new Messenger
        {
            Id = Int(r["id"]), Kind = Str(r["kind"]), Faction = Int(r["faction"]), Site = Int(r["site"]), To = Int(r["to"]), ToFaction = IntOrNull(r["toFaction"]),
            Path = Ints(r["path"]), Progress = Int(r["progress"]), Member = IntOrNull(r["member"]), Left = Int(r["left"]),
            Load = new MessengerLoad
            {
                Home = BoolOrNull(l["home"]), Grain = NumberOrNull(l["grain"]), Cats = NumberOrNull(l["cats"]), Weapons = NumberOrNull(l["weapons"]),
                Proposal = StrOrNull(l["proposal"]), Type = StrOrNull(l["type"]), Text = StrOrNull(l["text"]), Target = IntOrNull(l["target"]),
            },
        };
    }

    static Plot ReadPlot(Reader r)
    {
        var p = new Plot
        {
            Id = Int(r["id"]), Faction = Int(r["faction"]), Leader = Int(r["leader"]), People = Ints(r["people"]), Support = Number(r["support"]),
            Secrecy = Number(r["secrecy"]), Born = Int(r["born"]), Stirred = IntOrNull(r["stirred"]),
        };
        foreach (var (k, v) in IdObject(r["backers"])) p.Backers[k] = v;
        return p;
    }

    static Bounty ReadBounty(Reader r) => new()
    {
        Id = Int(r["id"]), Issuer = Int(r["issuer"]), Target = Int(r["target"]), Amount = Number(r["amount"]), Placed = Int(r["placed"]), Expires = Int(r["expires"]),
    };

    static Battle ReadBattle(Reader r)
    {
        var b = new Battle
        {
            Id = Int(r["id"]), Site = Int(r["site"]), Start = Int(r["start"]), Sides = List(r["sides"], n => ReadSide(Obj(n))), Stage = Str(r["stage"]),
            Until = Int(r["until"]), Notes = List(r["notes"], n => { var x = Obj(n); return new BattleNote(Int(x["day"]), Str(x["text"])); }),
            Fallen = List(r["fallen"], n => ReadFallen(Obj(n))), Begun = BoolOrNull(r["begun"]), Orders = IntOrNull(r["orders"]),
        };
        if (r["duel"] is JsonObject d) b.Duel = ReadDuel(new Reader(d));
        if (r["duels"] is JsonArray) b.Duels = List(r["duels"], n => ReadDuel(Obj(n)));
        if (r["result"] is JsonObject res)
        {
            var rr = new Reader(res);
            b.Result = new BattleResult(IntOrNull(rr["winner"]), Int(rr["day"]), Str(rr["how"]));
        }
        return b;
    }

    static Duel ReadDuel(Reader r)
    {
        static T[]? Two<T>(JsonNode? n, Func<JsonNode?, T> each) => n is JsonArray { Count: 2 } a ? [each(a[0]), each(a[1])] : null;
        var answer = r["answer"];
        return new Duel
        {
            By = Int(r["by"]), From = Int(r["from"]), To = Int(r["to"]), Names = Two(r["names"], StrOrNull), Day = Int(r["day"]), Amid = BoolOrNull(r["amid"]), Until = IntOrNull(r["until"]),
            Answer = StrOrNull(answer) == "fought" ? DuelAnswer.Fought : BoolOrNull(answer) switch { true => DuelAnswer.Yes, false => DuelAnswer.No, null => DuelAnswer.None },
            Winner = IntOrNull(r["winner"]), Loser = IntOrNull(r["loser"]), Fate = StrOrNull(r["fate"]), Kept = BoolOrNull(r["kept"]), Exchange = IntOrNull(r["exchange"]),
            Began = IntOrNull(r["began"]), Full = Two(r["full"], Int), Marks = Two(r["marks"], Int), Mounted = BoolOrNull(r["mounted"]), Thrown = IntOrNull(r["thrown"]),
            Weaker = IntOrNull(r["weaker"]),
            Blows = r["blows"] is JsonArray blows ? [.. blows.OfType<JsonArray>().Select(x => new Blow(IntOrNull(x[0]), Int(x[1]), x.Count > 2 ? StrOrNull(x[2]) : null, x.Count > 3 ? StrOrNull(x[3]) : null))] : null,
            Plans = Two(r["plans"], StrOrNull), Wills = Two(r["wills"], StrOrNull), Mercies = Two(r["mercies"], StrOrNull), Cheers = Two(r["cheers"], IntOrNull),
            Strike = IntOrNull(r["strike"]), Foul = IntOrNull(r["foul"]), Over = IntOrNull(r["over"]), End = StrOrNull(r["end"]),
        };
    }

    static BattleSide ReadSide(Reader r)
    {
        var s = new BattleSide
        {
            Faction = Int(r["faction"]), Armies = Ints(r["armies"]), Dead = Numbers(r["dead"]), Wounded = Number(r["wounded"]), Panics = Int(r["panics"]),
            Punished = Number(r["punished"]), Cried = Bool(r["cried"]), CriedOn = IntOrNull(r["criedOn"]),
            Out = r["out"] is JsonArray ? Ints(r["out"]) : null, Heart = IntOrNull(r["heart"]), Leave = BoolOrNull(r["leave"]),
        };
        if (r["leader"] is JsonObject l)
        {
            var lr = new Reader(l);
            s.Leader = new SideLeader
            {
                Id = Int(lr["id"]), Name = Str(lr["name"]), Rank = Str(lr["rank"]), Player = Bool(lr["player"]), Legend = Number(lr["legend"]),
                Horse = StrOrNull(lr["horse"]), Umbrella = BoolOrNull(lr["umbrella"]), Guard = NumberOrNull(lr["guard"]),
            };
        }
        return s;
    }

    static Fallen ReadFallen(Reader r) => new()
    {
        Id = Int(r["id"]), Name = Str(r["name"]), Faction = Int(r["faction"]), Player = Bool(r["player"]), Rank = Str(r["rank"]),
        Wounds = List(r["wounds"], n => { var x = Obj(n); return new Wound(Int(x["day"]), Str(x["type"])); }),
        First = Int(r["first"]), State = Str(r["state"]), Since = IntOrNull(r["since"]), Died = IntOrNull(r["died"]), Cause = StrOrNull(r["cause"]),
        Revived = IntOrNull(r["revived"]),
    };
}
