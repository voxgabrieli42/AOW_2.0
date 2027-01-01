using System.Text.Json;
using System.Text.Json.Nodes;
using static ArtOfWar.Core.Hosting.Desk.Told;

namespace ArtOfWar.Core.Hosting.Desk;

public sealed partial class WarDesk
{
    int? _person;

    /// <summary>The part of the court shown; a nation that is no empire has only the court itself and the other nations.</summary>
    public CourtTab Tab { get; private set; }

    JsonElement Empire => Realm.At("empire");

    /// <summary>
    /// The parts of the realm page and of the court page, or nothing on the others.
    /// </summary>
    public IReadOnlyList<Press> Tabs()
    {
        if (Page == DeskPage.Realm) return RealmTabs();
        if (Page != DeskPage.Court || Realm is null || Errand is not null) return [];

        Press To(CourtTab tab, string name) => new($"tab.{tab}", name, () => (Tab, _said) = (tab, ""), Tab == tab);
        List<Press> all = [To(CourtTab.Court, "Court")];
        if (Empire.IsObject()) all.AddRange([To(CourtTab.Edicts, "Edicts"), To(CourtTab.Treasury, "Treasury"), To(CourtTab.Colonies, "Colonies")]);
        all.Add(To(CourtTab.Abroad, "Other nations"));
        if (Can("proclaim_empire")) all.Add(new("proclaim", "Proclaim the empire", () => Send(Order("proclaim_empire"))));
        return all;
    }

    IReadOnlyList<Column> CourtPage()
    {
        if (!_linked) return [new("court", "殿", "The court", 1, PlainCourt())];
        if (Closed() is { } closed) return [new("court", "殿", "The court", 1, [closed])];

        bool empire = Empire.IsObject();
        if (!empire && Tab is not (CourtTab.Court or CourtTab.Abroad)) Tab = CourtTab.Court;
        return Tab switch
        {
            CourtTab.Edicts => EdictsTab(),
            CourtTab.Treasury => TreasuryTab(),
            CourtTab.Colonies => ColoniesTab(),
            CourtTab.Abroad => AbroadTab(),
            _ => empire ? [OfficesColumn(), PeopleColumn(), PersonColumn()] : [StateColumn(), PeopleColumn(), PersonColumn()],
        };
    }

    // ───────────── The court ─────────────

    Column StateColumn()
    {
        var n = Realm.At("nation");
        var rows = new List<Row>
        {
            Fact("leader", "Ruler", n.Str("leader"), Tone.Gold), Fact("treasury", "Treasury", Cats(n.Amount("treasury")), Tone.Gold), Fact("unity", "Unity", $"{n.Num("cohesion")}", Mood(n.Num("cohesion")), n.Num("cohesion") / 100.0),
            Fact("justice", "Justice", $"{n.Num("justice")}", Mood(n.Num("justice")), n.Num("justice") / 100.0), Fact("places", "Places", $"{n.Num("places")}"),
        };
        if (Realm.At("you").Str("rank") == "ruler" && !Can("proclaim_empire")) rows.Add(Text("proclaim.at", $"With {n.Num("proclaimAt")} places you can proclaim an empire.", Tone.Mute));
        return new("state", "国", n.Str("name"), 0.8, rows);
    }

    Column OfficesColumn()
    {
        var n = Realm.At("nation");
        var rows = new List<Row>
        {
            Fact("dynasty", "Dynasty", Empire.Str("dynasty"), Tone.Gold), Fact("treasury", "Treasury", Cats(n.Amount("treasury")), Tone.Gold),
            Fact("unity", "Unity", $"{n.Num("cohesion")}", Mood(n.Num("cohesion"))), Fact("justice", "Justice", $"{n.Num("justice")}", Mood(n.Num("justice"))),
        };
        foreach (var o in Empire.List("offices"))
        {
            string key = o.Str("id");
            var holder = o.At("holder");
            int? held = holder.IsObject() ? holder.Id() : null;
            rows.Add(new Row($"office.{key}", RowKind.Card, Words.Of(Words.Offices, key))
            {
                More = held is null ? $"Vacant. {Words.More(Words.Offices, key)}" : $"{holder.Str("name")}. {Words.More(Words.Offices, key)}", MoreTone = held is null ? Tone.Bad : Tone.Mute,
                Chosen = held is not null && held == _person, Run = held is null ? null : () => _person = held, Across = 1,
                Presses = !Can("appoint_office") ? [] : [new($"appoint.{key}", held is null ? "Appoint" : "Replace", () => Start(Order("appoint_office", ("office", key)), [Who("member", Words.Of(Words.Offices, key), p => Serves(p) && p.Id() != held)]))],
            });
        }
        return new("offices", "官", "Offices of state", 1.1, rows);
    }

    Column PeopleColumn()
    {
        var all = People.ToList();
        return new("people", "人", $"People · {all.Count} of {Realm.At("nation").Num("memberCap")}", 1.1, [.. all.Select(p =>
        {
            int id = p.Id();
            string more = p.Str("style");
            if (p.Has("house") && p.Has("office")) more += $" · {Words.Of(Words.Offices, p.Str("office"))}";
            if (p.Has("age") && p.Has("house")) more += $" · {p.Num("age")} years";
            more = p.Is("captive") ? "Held by another nation" : p.Has("jailed") ? $"{more} · in jail" : p.Is("away") ? $"{more} · on a mission" : more;
            return new Row($"person.{id}", RowKind.Card, p.Str("name") + (p.Is("player") ? " (player)" : ""))
            {
                Value = $"loyalty {p.Num("loyalty")}", More = $"{more} · skill {p.Num("skill")}", MoreTone = p.Is("captive") ? Tone.Bad : p.Has("house") ? Tone.Gold : Tone.Mute, Tone = p.Has("jailed") ? Tone.Mute : Tone.Plain,
                Chosen = id == _person, Run = () => _person = id,
            };
        })]);
    }

    Column PersonColumn()
    {
        if (People.FirstOrDefault(p => p.Id() == _person) is { ValueKind: JsonValueKind.Object } p) return new("person", "人", p.Str("name"), 1, PersonRows(p));

        var rows = new List<Row> { Text("hint", "Click somebody to see what you can do.", Tone.Mute) };
        PlotRows(rows);
        return new("person", "密", "Secrets", 1, rows);
    }

    List<Row> PersonRows(JsonElement p)
    {
        int id = p.Id();
        var rows = new List<Row>
        {
            Text("style", p.Str("style"), Tone.Gold), Fact("loyalty", "Loyalty", $"{p.Num("loyalty")}", Mood(p.Num("loyalty")), p.Num("loyalty") / 100.0), Fact("skill", "Skill", $"{p.Num("skill")}", part: p.Num("skill") / 100.0),
        };
        if (p.Has("age")) rows.Add(Fact("age", "Age", $"{p.Num("age")}"));
        rows.Add(Fact("lives", "Lives in", PlaceName(p.Whole("site"))));
        if (p.Has("fief")) rows.AddRange([Fact("fief", "Estate", PlaceName(p.Whole("fief")), Tone.Gold), Fact("guard", "Own troops", $"{p.Num("guard")}")]);
        if (p.Has("warden")) rows.Add(Fact("warden", "Warden of", PlaceName(p.Whole("warden"))));
        if (p.At("colony") is { ValueKind: JsonValueKind.Object } c) rows.Add(Fact("colony", c.Str("role") == "governor" ? "Tax governor of" : "Tax magistrate of", PlaceName(c.Whole("site"))));

        var l = new List<Press>();
        void Add(string type, string text, Action run)
        {
            if (Can(type)) l.Add(new($"do.{type}", text, run));
        }
        JsonObject With(string type) => Order(type, ("member", id));
        bool ruler = p.Str("rank") == "ruler", empire = Empire.IsObject(), free = !p.Has("jailed") && !p.Is("child") && !p.Is("away") && !ruler && p.Str("house") != "empress";
        string house = p.Str("house");
        if (p.Is("captive")) Add("ransom", "Pay the ransom", () => Send(With("ransom")));
        if (free && empire)
        {
            Add("appoint_office", "Give an office", () => Start(With("appoint_office"), [Among("office", "Which office?", [.. Words.Offices.Select(o => new Choice(o.Name, o.More, o.Key))])]));
            if (p.Has("office")) Add("dismiss_office", "Dismiss", () => Send(With("dismiss_office")));
            var fiefs = People.Where(x => x.Has("fief")).ToList();
            if (!p.Has("fief"))
            {
                Add("enfeoff", house.Length == 0 ? "Make a duke" : "Grant an estate", () => Start(With("enfeoff"),
                    [Where("site", "Which place becomes the estate?", z => !z.Is("capital") && !fiefs.Any(x => x.Whole("fief") == z.Id()), z => $"population {N(z.Num("pop"))}")]));
                Add("assign_warden", "Warden of an estate", () => Start(With("assign_warden"),
                    [Among("site", "Which princedom shall they watch?", [.. fiefs.Select(x => new Choice(PlaceName(x.Whole("fief")), $"{x.Str("style")} {x.Str("name")}", x.Num("fief")))])]));
            }
            else
            {
                Add("call_banners", "Call up the troops", () => Send(With("call_banners")));
                Add("revoke_fief", "Take the estate", () => Send(With("revoke_fief")));
            }
            Add("send_envoy", "Send as envoy", () => Start(With("send_envoy"), [Land("faction", "To which nation?"), Among("proposal", "What do they ask for?", [.. Proposals.Select(x => new Choice(Words.Name(x), "", x))])]));
        }
        if (empire && !ruler && !p.Has("jailed"))
        {
            if (house is "prince" or "kin") Add("name_heir", "Name as heir", () => Send(With("name_heir")));
            if (house.Length == 0) Add("adopt", "Adopt into the house", () => Send(With("adopt")));
        }
        if (l.Count > 0) rows.Add(Buttons("do", l));
        rows.Add(Buttons("end", new Press("person.close", "Close", () => _person = null)));
        return rows;
    }

    static readonly string[] Proposals = ["peace", "alliance", "trade", "vassalage"];

    /// <summary>
    /// A rebellion in secret, for anybody but the ruler.
    /// </summary>
    void PlotRows(List<Row> rows)
    {
        var plot = Realm.At("plot");
        if (plot.IsObject())
        {
            rows.AddRange([Head("plot", "Your conspiracy"), Fact("support", "Support", $"{plot.Num("support")} %", plot.Num("support") >= 50 ? Tone.Good : Tone.Gold, plot.Num("support") / 100.0), Fact("number", "Number for friends", $"{plot.Id()}")]);
            if (plot.Is("backed")) rows.Add(Fact("backed", "Foreign gold", "yes"));
            rows.Add(Text("plotters", string.Join(", ", plot.List("people").Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).Take(24)), Tone.Mute));
            List<Press> l = [new("fund", "Gather support", () => Send(Order("fund_plot"))), new("leave", "Leave it", () => Send(Order("leave_plot")))];
            if (plot.Is("leads")) l.Insert(0, new("rise", "Rise up!", () => Send(Order("rise")), Main: true));
            rows.Add(Buttons("plot.do", l));
        }
        else if (Can("conspire"))
        {
            rows.AddRange([Head("plot", "A secret rebellion"), Text("plot.how", "Gather people in secret and break away with part of the land. The Censorate may find out.", Tone.Mute)]);
            rows.Add(Buttons("plot.do", new Press("conspire", "Begin one", () => Send(Order("conspire"))), new Press("join_plot", "Join a friend's", () => Start(Order("join_plot"), [Typed("id", "The number your friend gave you")]))));
        }
    }

    // ───────────── Edicts ─────────────

    IReadOnlyList<Column> EdictsTab()
    {
        bool may = Can("issue_edict");
        var decree = Words.Edicts.Select(o =>
        {
            int cost = Empire.At("prices").Num(o.Key);
            return new Row($"edict.{o.Key}", RowKind.Card, o.Name) { Value = cost > 0 ? Cats(cost) : "", More = o.More, Across = 1, Presses = may ? [new($"decree.{o.Key}", "Decree", () => Decree(o.Key))] : [] };
        }).ToList();
        var done = Empire.List("edicts").ToList();
        var reign = done.Select(x =>
        {
            string stage = x.Str("stage"), kind = x.Str("type");
            int id = x.Id();
            return new Row($"issued.{id}", RowKind.Card, kind == "proclamation" ? $"“{x.Str("text")}”" : Words.Of(Words.Edicts, kind))
            {
                More = $"{Words.Name(stage)} · {x.Str("by")}", MoreTone = stage == "in force" ? Tone.Good : stage == "sent back" ? Tone.Bad : Tone.Mute, Across = 1,
                Presses = Can("send_edict") && x.Is("sendable") ? [new($"send.{id}", "Send abroad", () => Start(Order("send_edict", ("id", id)), [Land("faction", "To which nation does the messenger go?")]))] : [],
            };
        }).ToList();
        if (reign.Count == 0) reign.Add(Text("none", "None yet.", Tone.Mute));
        reign.Insert(0, Fact("reach", "Heard in", $"{Empire.Num("reach")} % of the land", part: Empire.Num("reach") / 100.0));
        return [new("decree", "令", "Decree", 1, decree), new("reign", "诏", "Edicts of this reign", 1, reign)];
    }

    void Decree(string edict)
    {
        List<Func<JsonObject, Question>> asks = [];
        if (edict == "proclamation") asks.Add(Typed("text", "Your words to the realm"));
        if (edict == "condemn") asks.Add(Land("target", "Whom do you condemn?"));
        if (edict is "heavy_tax" or "war_levy" or "austerity")
        {
            asks.Add(Among("force", "The Chancellery may send a harsh edict back.", [new("Let them review it", "", false), new("Insist", "It passes, but unity suffers.", true)]));
        }
        Start(Order("issue_edict", ("edict", edict)), asks);
    }

    // ───────────── The treasury ─────────────

    IReadOnlyList<Column> TreasuryTab()
    {
        var n = Realm.At("nation");
        var budget = new List<Row>
        {
            Fact("treasury", "Treasury", Cats(n.Amount("treasury")), Tone.Gold), Fact("revenue", "Income a day", Cats(Empire.Amount("revenue"))), Fact("grain", "Grain of the state", N(Empire.Amount("grain"))),
            Fact("guard", "Capital army", N(Empire.Amount("guard"))), Text("shares", "Every ten days, this share of the spare money goes to each fund:", Tone.Mute),
        };
        foreach (string fund in (string[])["war", "cities", "politics"])
        {
            int share = Empire.At("budget").Num(fund);
            budget.Add(Fact($"fund.{fund}", $"{Words.Name(fund)}, {share} %", Cats(Empire.At("funds").Amount(fund)), Tone.Gold, share / 100.0));
            if (Can("set_budget")) budget.Add(Buttons($"share.{fund}", Share(-5, "Less"), Share(5, "More")));
            Press Share(int by, string text) => new($"share.{fund}.{by}", text, () => Send(Order("set_budget", (fund, Math.Clamp(share + by, 0, 100)))));
        }

        var ledger = new List<Row>();
        double sum = 0;
        if (Empire.At("ledger") is { ValueKind: JsonValueKind.Object } last)
        {
            foreach (var line in last.EnumerateObject().Where(x => x.Value.ValueKind == JsonValueKind.Number))
            {
                double v = last.Amount(line.Name);
                sum += v;
                ledger.Add(Fact($"ledger.{line.Name}", Words.Name(line.Name), (v > 0 ? "+" : "") + N(v), v < 0 ? Tone.Bad : Tone.Good));
            }
        }
        ledger.Add(Fact("balance", "Balance", (sum > 0 ? "+" : "") + N(sum), sum < 0 ? Tone.Bad : Tone.Good));
        int pay = Empire.Num("pay");
        ledger.AddRange([Head("officials", "Officials"), Fact("pay", "Pay", $"{pay} %"), Text("pay.how", "Badly paid officials are easy to bribe.", Tone.Mute)]);
        if (Can("set_pay")) ledger.Add(Buttons("pay.do", Pay(-10, "Less"), Pay(10, "More")));
        Press Pay(int by, string text) => new($"pay.{by}", text, () => Send(Order("set_pay", ("amount", Math.Clamp(pay + by, 0, 300)))));
        string method = Empire.Str("method");
        if (Can("set_recruitment")) ledger.Add(new Row("method", RowKind.Presses) { Across = 3, Presses = [.. new[] { "recommendation", "examination", "patronage" }.Select(m => new Press($"method.{m}", Words.Name(m), () => Send(Order("set_recruitment", ("method", m))), m == method))] });
        else ledger.Add(Fact("method", "Chosen by", Words.Name(method)));
        var hire = new List<Press>();
        if (Can("recruit_official")) hire.Add(new("recruit", "Recruit one", () => Send(Order("recruit_official"))));
        bool delegated = Empire.Is("delegate");
        if (Can("delegate")) hire.Add(new("delegate", delegated ? "I appoint them myself" : "Fill vacancies for me", () => Send(Order("delegate", ("on", !delegated)))));
        if (hire.Count > 0) ledger.Add(Buttons("hire", hire));

        var works = new List<Row>();
        foreach (var (key, what) in new[] { ("loyalist", "unity rises"), ("reform", "justice rises"), ("war_party", "more recruits") })
        {
            works.Add(new Row($"movement.{key}", RowKind.Card, Words.Name(key))
            {
                More = what, Part = Math.Clamp(Empire.At("movements").Num(key) / 200.0, 0, 1), Across = 1,
                Presses = Can("sponsor_movement") ? [new($"sponsor.{key}", "Sponsor", () => Start(Order("sponsor_movement", ("movement", key)), [Gold(Words.Name(key))]))] : [],
            });
        }
        works.Add(Head("expand", "Expand a place"));
        works.AddRange(Realm.List("places").Select(p =>
        {
            int id = p.Id(), done = p.Num("expanded");
            return new Row($"expand.{id}", RowKind.Card, p.Str("name")) { Value = $"{done} of 4", Tone = p.Is("capital") ? Tone.Gold : Tone.Plain, Across = 1, Presses = Can("expand_city") && done < 4 ? [new($"grow.{id}", Cats(p.Num("expandCost")), () => Send(Order("expand_city", ("site", id))))] : [] };
        }));
        return [new("budget", "财", "Budget", 1, budget), new("ledger", "帐", "The last 30 days", 1, ledger), new("works", "城", "Movements and cities", 1, works)];
    }

    // ───────────── Colonies ─────────────

    IReadOnlyList<Column> ColoniesTab()
    {
        var all = Realm.List("colonies").ToList();
        var rows = new List<Row>();
        if (Can("found_colony")) rows.Add(Buttons("found", new Press("found.farm", "Settle peasants", () => Settle(false)), new Press("found.military", "Give land to troops", () => Settle(true))));
        if (all.Count == 0) rows.Add(Text("none", "None yet. Troops farm and hold the land you conquered; peasants farm inland with livestock of the state. The state takes 60% of each harvest.", Tone.Mute));
        foreach (var o in all) ColonyRows(rows, o);
        return [new("colonies", "屯", $"Colonies · {all.Count} of {Math.Max(1, Realm.At("nation").Num("places") / 4)}", 1, rows)];
    }

    void Settle(bool military)
    {
        var used = Realm.List("colonies").Select(z => z.Num("site")).Concat(People.Where(z => z.Has("fief")).Select(z => z.Num("fief"))).ToHashSet();
        Start(Order("found_colony", ("kind", military ? "military" : "farm")),
        [
            Where("site", military ? "Where do the troops get land? Only where you conquered it lately." : "Where do the peasants settle? Inland, away from other nations.",
                p => !p.Is("capital") && !used.Contains(p.Id()) && (military ? p.Is("taken") && p.Num("garrison") >= 8 : p.Num("pop") >= 15), p => $"garrison {N(p.Num("garrison"))} · population {N(p.Num("pop"))}"),
            Count("amount", "How many settlers?", [6, 10, 15, 20, 30, 50, 80, 120, 200], d =>
            {
                var p = Realm.List("places").FirstOrDefault(x => x.Id() == Drafted(d, "site"));
                return (int)(military ? p.Num("garrison") * 0.8 : p.Num("pop") * 0.4);
            }),
        ]);
    }

    void ColonyRows(List<Row> rows, JsonElement o)
    {
        int at = o.Num("site");
        bool military = o.Str("kind") == "military", remits = o.Is("remit");
        rows.Add(new Row($"colony.{at}", RowKind.Card, o.Str("name"))
        {
            Value = military ? "military colony" : "farming colony",
            More = $"{o.Num("men")} men · {o.Num("women")} women · {o.Num("children")} children · {o.Num("houses")} houses · {o.Num("livestock")} livestock · granary {o.Num("granary")} · "
                + $"{(military ? $"{o.Num("weapons")} weapons · {(o.Is("feedsItself") ? "feeds itself" : "supplied by the capital")}" : $"{o.Num("quartered")} soldiers")} · last harvest {o.Num("harvest")} · {o.Num("sent")} cats sent",
        });
        var l = new List<Press>();
        foreach (string role in (string[])["governor", "magistrate"])
        {
            if (Can("appoint_colony")) l.Add(new($"{role}.{at}", $"Tax {role}: {(o.Has(role) ? o.Str(role) : "vacant")}", () => Start(Order("appoint_colony", ("site", at), ("role", role)), [Who("member", $"Who is the tax {role}?", Serves)])));
        }
        if (Can("set_remittance")) l.Add(new($"remit.{at}", remits ? "Sends its surplus" : "Keeps its surplus", () => Send(Order("set_remittance", ("site", at), ("on", !remits)))));
        if (Can("give_livestock")) l.Add(new($"livestock.{at}", "Give livestock", () => Start(Order("give_livestock", ("site", at)), [Count("amount", "How many animals? 3 cats each.", [5, 10, 20, 50, 100], _ => (int)Math.Min(int.MaxValue, Purse("cities") / 3))])));
        if (!military && Can("quarter_troops"))
        {
            int have = Realm.List("places").FirstOrDefault(p => p.Id() == at).Num("garrison") + o.Num("quartered");
            l.Add(new($"quarter.{at}", "Quarter troops", () => Start(Order("quarter_troops", ("site", at)), [Count("amount", "How many soldiers live in the village?", [0, 5, 10, 20, 40, 80, 150], _ => have)])));
        }
        if (l.Count > 0) rows.Add(new Row($"colony.do.{at}", RowKind.Presses) { Across = 3, Presses = l });
    }

    // ───────────── Other nations ─────────────

    IReadOnlyList<Column> AbroadTab()
    {
        var around = Realm.List("abroad").ToList();
        var chosen = around.FirstOrDefault(a => a.Id() == _nation) is { ValueKind: JsonValueKind.Object } c ? c : around.FirstOrDefault();
        var rows = new List<Row>();
        foreach (var p in Realm.List("proposals"))
        {
            int id = p.Id();
            if (rows.Count == 0) rows.Add(Head("envoys", "Envoys waiting"));
            Press Reply(bool yes) => new($"reply.{id}.{yes}", yes ? "Accept" : "Refuse", () => Send(Order("answer_proposal", ("id", id), ("on", yes))), yes);
            rows.Add(new Row($"proposal.{id}", RowKind.Card, $"{p.Str("name")}: {Words.Name(p.Str("what"))}") { Tone = Tone.Gold, Presses = Can("answer_proposal") ? [Reply(true), Reply(false)] : [] });
        }
        rows.Add(Head("around", "Nations around"));
        rows.AddRange(around.Select(p =>
        {
            int id = p.Id();
            return new Row($"around.{id}", RowKind.Card, p.Str("name"))
            {
                Colour = View!.Nation(id)?.Colour, Chosen = chosen.IsObject() && id == chosen.Id(), Run = () => _nation = id, MoreTone = p.Is("war") ? Tone.Bad : p.Is("ally") ? Tone.Good : Tone.Mute,
                More = $"{(p.Is("war") ? "at war" : p.Is("ally") ? "ally" : "at peace")} · {Places(p.Num("places"))}{(p.Is("empire") ? " · empire" : "")}",
            };
        }));
        foreach (var (b, first) in Realm.List("bands").Select((b, i) => (b, i == 0)))
        {
            int id = b.Id(), price = b.Num("price");
            if (first) rows.Add(Head("bands", "Bandits nearby"));
            var l = new List<Press>();
            if (Can("enlist")) l.Add(new($"band.enlist.{id}", "Enlist", () => Start(Order("enlist", ("band", id)), [Means(price)])));
            if (Can("gift")) l.Add(new($"band.gift.{id}", "Gift", () => Start(Order("gift", ("band", id)), [Gold("A gift worth how much?")])));
            rows.Add(new Row($"band.{id}", RowKind.Card, $"{b.Num("size")} at {PlaceName(b.Whole("site"))}") { More = $"favour {b.Num("favour")}", Presses = l });
        }
        if (!chosen.IsObject()) return [new("around", "邻", "Other nations", 1, rows)];

        return [new("around", "邻", "Other nations", 1, rows), new("foreign", "使", chosen.Str("name"), 1.15, ForeignRows(chosen)), new("secrets", "密", "Secrets of their court", 1, SecretRows(chosen))];
    }

    static Func<JsonObject, Question> Means(int price) => Among("means", "How do you win them over?",
        [new("With gold", Cats(price), "gold"), new("By force", "You must be much stronger, and they will not love you.", "force"), new("Good will", "Needs 60 favour. Earn it with gifts.", "goodwill")]);

    List<Row> ForeignRows(JsonElement p)
    {
        int id = p.Id();
        var rows = new List<Row>();
        if (View!.Nation(id) is { } n) rows.AddRange([Fact("ruler", "Ruler", n.Leader, Tone.Gold), Fact("power", "Power", N(n.Standing.Score)), Fact("troops", "Troops", N(n.Standing.Troops))]);
        rows.Add(Fact("favour", "Favour they hold for you", $"{p.Num("favour")}", p.Num("favour") >= 60 ? Tone.Good : Tone.Plain, p.Num("favour") / 100.0));
        if (p.Has("spies")) rows.Add(Fact("spies", "Your spies there", $"{p.Num("spies")} %", part: p.Num("spies") / 100.0));

        var l = new List<Press>();
        JsonObject With(string type) => Order(type, ("faction", id));
        if (Can("send_envoy"))
        {
            foreach (string what in Proposals.Where(x => x == "peace" == p.Is("war")))
            {
                l.Add(new($"envoy.{what}", $"Envoy: {Words.Name(what).ToLowerInvariant()}", () => Start(Order("send_envoy", ("faction", id), ("proposal", what)), [Who("member", "Who goes as envoy?", Serves)])));
            }
        }
        if (Can("gift")) l.Add(new("gift", "Send a gift", () => Start(With("gift"), [Gold("A gift worth how much?")])));
        if (Can("enlist") && p.Has("tribePrice")) l.Add(new("enlist", "Take into service", () => Start(With("enlist"), [Means(p.Num("tribePrice"))])));
        if (Can("send_spies")) l.Add(new("spy", "Send spies · 25 cats", () => Send(With("send_spies"))));
        if (Can("agitate")) l.Add(new("agitate", "Pay agitators", () => Start(With("agitate"), [Gold("How much for the enemies of their government?")])));
        if (Can("declare_war") && !p.Is("war")) l.Add(new("war", "Declare war", () => Start(With("declare_war"), [Sure($"Declare war on {p.Str("name")}?", "Yes: war")])));
        if (l.Count > 0) rows.Add(Buttons("do", l));

        var road = Realm.List("messengers").ToList();
        if (road.Count > 0) rows.Add(Head("road", "Your people on the road"));
        rows.AddRange(road.Select((z, i) => Text($"road.{i}", $"{Words.Name(z.Str("kind"))} · {PlaceName(z.Whole("site"))} to {PlaceName(z.Whole("to"))}", Tone.Mute)));
        return rows;
    }

    List<Row> SecretRows(JsonElement p)
    {
        if (p.At("people").ValueKind != JsonValueKind.Array) return [Text("closed", "Only the ruler, the counsellor-in-chief, the Censorate and the Chamberlain of Dependencies see this.", Tone.Mute)];

        int nation = p.Id();
        return [.. p.List("people").Select(z =>
        {
            int id = z.Id(), hold = z.Num("hold");
            JsonObject With(string type) => Order(type, ("faction", nation), ("member", id));
            var l = new List<Press>();
            if (z.Is("player")) { }
            else if (z.Is("captive"))
            {
                if (Can("release_captive")) l.AddRange([Free("free", "Let go"), Free("puppet", "Send home as a puppet")]);
            }
            else
            {
                if (Can("bribe")) l.Add(new($"bribe.{id}", "Bribe", () => Start(With("bribe"), [Gold("How much?")])));
                if (Can("threaten")) l.Add(new($"threaten.{id}", "Threaten", () => Send(With("threaten"))));
                if (Can("abduct")) l.Add(new($"abduct.{id}", "Abduct", () => Send(With("abduct"))));
            }
            Press Free(string how, string text) => new($"{how}.{id}", text, () => Send(Order("release_captive", ("faction", nation), ("member", id), ("as", how))));
            return new Row($"secret.{id}", RowKind.Card, z.Str("name"))
            {
                More = z.Str("style") + (z.Is("player") ? " · a player" : ""), Value = z.Is("captive") ? "your captive" : hold >= 60 ? "serves you" : hold > 0 ? $"yours {hold} %" : "", Presses = l, Across = 3,
            };
        })];
    }

    // ───────────── Without the client ─────────────

    /// <summary>
    /// The court over the game's own connection: its people are listed among the player's messages, by number.
    /// </summary>
    List<Row> PlainCourt()
    {
        if (You is null) return [Text("none", "Serve a nation first: the You page lists those that take recruits.", Tone.Mute), Text("client", Needs, Tone.Mute)];

        Press Do(string what, string text) => new($"court.{what}", text, () => Ask(_panel.Order(what)));
        return
        [
            Text("client", $"The whole court, the edicts and the treasury: {Needs}", Tone.Mute), Head("numbers", "Orders by number"),
            Text("numbers.how", "The people of the court and their numbers are listed among your messages.", Tone.Mute), Buttons("list", new Press("court.list", "List the court", () => Wish(new CitizenWish(OrderForms.Court())))),
            new Row("member", RowKind.Field, "Member number") { Typed = _panel.Member, Type = t => _panel.Member = t }, new Row("word", RowKind.Field, "Rank or job") { Typed = _panel.Word, Type = t => _panel.Word = t },
            Text("words", $"Ranks: {string.Join(", ", OrderForms.Ranks)}. Jobs: {string.Join(", ", Hierarchy.Jobs)}.", Tone.Mute),
            new Row("court.do", RowKind.Presses) { Across = 3, Presses = [Do("promote", "Promote"), Do("demote", "Demote"), Do("job", "Give a job"), Do("fire", "Dismiss"), Do("jail", "Jail"), Do("release", "Release")] },
        ];
    }
}
