// Art of War: combat mode. Take direct control of one of your characters and fight it yourself, in third or first person, with keyboard and
// mouse or a controller: light and heavy attacks, block, parry, riposte and dodge, paid for in stamina, and poise that decides who staggers.
// Stamina and poise come from the character's main stats (athletics, toughness, strength, dexterity, melee defence). NPCs near a combat-mode
// player fight with Lua brains (lua/brains/*.lua). Stand-in gear (config/stand-ins.json) puts combat mode's items in the game until the real art lands.
// Horses (config/horses.json) roam wild, are sold by livestock caravans and stables, and carry their own speed, strength and fear; a wild one
// is tamed by sneaking up to it and riding it out, with the Horse Whisperer skill. Design and status: docs/mechanics/COMBAT-MODE.md, docs/mechanics/HORSES.md.
using ArtOfWar.CombatMode.Host;
using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace ArtOfWar.CombatMode;

/// <summary>
/// The mod's entry: adds the stand-in items in the data phase, then registers the system, the controls, the camera and the HUD.
/// </summary>
public sealed class CombatModeMod : IMod, IModDataPhase
{
    public void EditData(ModDataContext context)
    {
        StandIns.Load(Path.Combine(context.Folder, "config", "stand-ins.json"), context.LogError).AddTo(context);
        HorseConfig.Load(Path.Combine(context.Folder, "config", "horses.json"), context.LogError).AddTo(context);
    }

    /// <summary>
    /// The Horse Whisperer skill: how well a character rides a wild horse out and calms the horse it rides. Its id is the one the skill had
    /// as "Beast Taming", so a save keeps the levels its people had.
    /// </summary>
    static ModSkill Whisperer(ModContext context) => context.AddSkill(new ModSkill("artofwar.beasttaming", "Horse Whisperer", SkillColumn.Thievery)
    {
        Description = "Handling horses: riding a wild one out until it gives in, and calming the horse you ride under fire.",
        Affects = ["Chance each try at a wild horse tames it", "Chance it throws you, and how long a try lasts", "A ridden horse's fear (up to 75% less at 100)", "Chance a panicked horse throws you"],
        Training = ["Getting on a wild horse unnoticed (Stealth gets you there)", "Every try at riding it out (most when it gives in)", "Riding through danger", "Standing near while a horse trainer breaks one in (up to 20)"],
        Start = 1,
        Group = "Riding",
    });

    /// <summary>
    /// The first of the players' people among the selected characters of a console command (<see cref="HorseBoard.FirstPerson"/>).
    /// </summary>
    static CharacterId? Person(ConsoleCommandContext c) =>
        c.Snapshot.Extra<HorseBoard>()?.FirstPerson(c.Selected.Select(id => (id.Slot, id.Generation))) is { } who ? new CharacterId(who.Slot, who.Generation) : null;

    public void Initialize(ModContext context)
    {
        var tuning = CombatTuning.Load(Path.Combine(context.Folder, "config", "tuning.json"), context.LogError);
        var standIns = StandIns.Load(Path.Combine(context.Folder, "config", "stand-ins.json"), context.LogError);
        var mounts = MountList.Load(Path.Combine(context.Folder, "config", "mounts.json"), context.LogError);
        var horseConfig = HorseConfig.Load(Path.Combine(context.Folder, "config", "horses.json"), context.LogError);
        var horses = new HorseSetup(horseConfig, new HorseRules(horseConfig.Tuning), Whisperer(context), context.Population,
            HorseYard.Load(Path.Combine(context.Folder, "leveldata", "stables.json"), context.LogError));
        var rules = new CombatRules(tuning);
        var view = new CombatModeView();
        string brains = Path.Combine(context.Folder, "lua", "brains");

        context.RegisterCommand("set", new CombatModeSetCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("intent", new CombatIntentCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("mount", new CombatMountToggleCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("tame", new HorseTameCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));

        context.RegisterCommand("horse-deal", new HorseDealCodec(), (world, c) => CombatCommandRules.Owns(world, c, c.Character));

        // The horse board crosses from a server to the players who joined: their games run no world of their own to read horses from.
        context.RegisterSnapshotExtra("horses", new HorseBoardCodec());
        var carrier = context.Carrier(1);
        context.AddSystem(CombatModeSystem.Name,
            _ => new CombatModeSystem(rules, standIns, mounts, carrier, mounts.ArrowMesh, brains, horses, view, context.Log),
            SystemAnchor.Before(StandardParts.Combat));

        foreach (var item in standIns.Items.Where(i => i.RestoreStamina > 0))
        {
            float share = item.RestoreStamina;
            context.AddItemUse(item.Id, use =>
            {
                if (use.World.SystemOf<CombatModeSystem>() is not { } system || !system.Drink(use.World, use.User, share)) return false;
                use.Inventory.RemoveOne(use.Item);
                return true;
            });
        }

        // The dev console (and whoever drives the game through its control channel): what horses are about, how well the players' people handle
        // them, what happened lately, and the menu's "Tame".
        context.AddConsoleCommand("horses", "horses", "the horses of the loaded world and how well the players' people handle them", c =>
        {
            if (c.Snapshot.Extra<HorseBoard>() is not { } board) return "nothing is known of horses here yet";

            var wild = board.Horses.Where(h => h.Wild).ToList();
            string people = string.Join(", ", board.Handlers.Select(p =>
            {
                string at = p.HorseSlot < 0 ? "" : p.Riding
                    ? $" (riding {HorseConsole.Name(p.HorseSlot, p.HorseGeneration)} out, try {p.Try})"
                    : $" (creeping up on {HorseConsole.Name(p.HorseSlot, p.HorseGeneration)})";
                return string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{HorseConsole.Name(p.Slot, p.Generation)} Horse Whisperer {p.Whisperer:0.#} Stealth {p.Stealth:0}{at}");
            }));
            string some = string.Join(" ", wild.OrderByDescending(h => h.Bolting).ThenByDescending(h => h.Noticed).Take(12).Select(h => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{HorseConsole.Name(h.Slot, h.Generation)}{(h.Bolting ? "(bolting)" : h.Noticed > 0 ? $"(alarm {h.Noticed * 100:0}%)" : "")}")));
            var own = c.Snapshot.Characters.Where(x => x.IsPlayer).Select(x => board.Horse(x.Id.Slot, x.Id.Generation)).OfType<BoardHorse>()
                .Select(h => $"{HorseConsole.Name(h.Slot, h.Generation)} ({HorseBoard.Word(h.Saddle)})").ToList();
            return $"{board.Horses.Count} horse(s), {wild.Count} of them wild{(wild.Count > 0 ? ": " + some : "")}. "
                + $"The players' horses and their saddles: {(own.Count > 0 ? string.Join(", ", own) : "none")}. "
                + $"The players' people: {(people.Length > 0 ? people : "none")}";
        });
        context.AddConsoleCommand("horse-tame", "horse-tame <c:slot.gen>", "the first selected character sneaks up on that wild horse to ride it out, as the menu's Tame does; again, it leaves the horse be", c =>
        {
            if (Person(c) is not { } tamer) return "select a character first";
            if (c.Arguments.Count == 0 || HorseConsole.ParseId(c.Arguments[0]) is not { } named) return "which horse? horse-tame <c:slot.gen> (the horses command lists the wild ones)";
            if (HorseConsole.Refusal(c.Snapshot.Extra<HorseBoard>()?.Horse(named.Slot, named.Generation)?.Wild) is { } no) return no;

            c.Enqueue(new HorseTame(tamer, new CharacterId(named.Slot, named.Generation)) { Tick = c.Tick });
            return $"{HorseConsole.Name(tamer.Slot, tamer.Generation)} goes for {c.Arguments[0]}";
        });
        context.AddConsoleCommand("horse-news", "horse-news", "what happened lately to those handling horses", c =>
        {
            if (c.Snapshot.Extra<HorseBoard>() is not { Events.Count: > 0 } board) return "nothing happened lately";

            return string.Join("; ", board.Events.Select(e => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"#{e.Serial} tick {e.Tick} {HorseConsole.Name(e.Slot, e.Generation)}: {HorseBoard.Line(e.What, e.Amount)}")));
        });

        var controller = new CombatController(context, view, tuning);
        var toggle = context.AddKeyAction("toggle", "Combat mode", controller.Toggle, Binding.Of(Key.F));
        toggle.After = InputAction.ToggleSneak;
        context.AddKeyAction("view", "Combat mode: first / third person", controller.ToggleView, Binding.Of(Key.V));
        context.AddKeyAction("mount", "Combat mode: mount / dismount", controller.ToggleMount, Binding.Of(Key.G));
        context.AddConsoleCommand("horse-dealers", "horse-dealers", "the horse dealers of the loaded world, and every horse they have for sale with its price", c =>
        {
            if (c.Snapshot.Extra<HorseBoard>() is not { } board) return "nothing is known of horses here yet";
            if (board.Dealers.Count == 0) return "no horse dealer in the loaded world";

            return string.Join("; ", board.Dealers.Select((d, i) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{HorseConsole.Name(d.Slot, d.Generation)} {d.Name} ({d.Kind}) at {d.X:0} {d.Z:0}, room for {d.Room}: ") + string.Join(", ", board.Horses.Where(h => h.Dealer == i)
                    .Select(h => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"{HorseConsole.Name(h.Slot, h.Generation)} c.{horses.Rules.Ask(h.Worth, d.Kind)} ({horses.Rules.Rank(h.Worth)}, speed {h.Speed:0.00}, strength {h.Strength:0.00}, size {h.Size:0.00}, beauty {h.Beauty:0})")))));
        });
        context.AddConsoleCommand("horse-deal", "horse-deal <c:slot.gen>", "the first selected character buys that horse from its dealer, or sells it to the nearest one if it is theirs, as the menu does", c =>
        {
            if (Person(c) is not { } person) return "select a character first";
            if (c.Arguments.Count == 0 || HorseConsole.ParseId(c.Arguments[0]) is not { } named) return "which horse? horse-deal <c:slot.gen>";
            if (c.Snapshot.Extra<HorseBoard>() is not { } board || board.Horse(named.Slot, named.Generation) is not { Wild: false } horse) return "no such horse to deal in";

            bool sells = c.Snapshot.Characters.Any(x => x.Id == new CharacterId(named.Slot, named.Generation) && x.IsPlayer);
            var at = c.Snapshot.Characters.FirstOrDefault(x => x.Id == new CharacterId(named.Slot, named.Generation))?.Position ?? default;
            if ((sells ? board.DealerNear(at.X, at.Z) : horse.Dealer >= 0 ? board.Dealers[horse.Dealer] : null) is not { } dealer) return "no horse dealer near it";

            long price = sells ? horses.Rules.Pays(horse.Worth, dealer.Kind) : horses.Rules.Ask(horse.Worth, dealer.Kind);
            c.Enqueue(new HorseDeal(person, new CharacterId(named.Slot, named.Generation), new CharacterId(dealer.Slot, dealer.Generation), sells, price) { Tick = c.Tick });
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(sells ? "sells" : "buys")} {c.Arguments[0]} for c.{price} {(sells ? "to" : "from")} {dealer.Name}");
        });

        context.AddConsoleCommand("horse-ride", "horse-ride <c:slot.gen>", "the first selected character gets on that horse or other mount, as the menu's Ride does; again, it gets off", c =>
        {
            if (Person(c) is not { } rider) return "select a character first";
            if (c.Arguments.Count == 0 || HorseConsole.ParseId(c.Arguments[0]) is not { } named) return "which horse? horse-ride <c:slot.gen>";

            var mount = new CharacterId(named.Slot, named.Generation);
            var (from, to) = (c.Snapshot.Characters.FirstOrDefault(x => x.Id == rider), c.Snapshot.Characters.FirstOrDefault(x => x.Id == mount));
            if (from is null || to is null || from == to || !to.IsPlayer || to.Faction != from.Faction) return "that is no animal of yours here";
            if (c.Snapshot.Extra<HorseBoard>()?.Horse(named.Slot, named.Generation) is { } horse
                && HorseBoard.RideRow(horse, rider.Slot, rider.Generation, System.Numerics.Vector3.Distance(from.Position, to.Position), tuning.MountRange) is { Can: false } row)
                return row.Caption;

            controller.Ride(rider, mount, c.Enqueue, c.Tick);
            return $"{HorseConsole.Name(rider.Slot, rider.Generation)}: on or off {c.Arguments[0]}";
        });

        var hud = new CombatHud(view, controller, horses.Rules, tuning.MountRange, context.LogError);
        context.AddFrame(frame =>
        {
            controller.Frame(frame);
            hud.Frame(frame);
        });
        context.AddUi(hud);
        HostBridge.Patch(context.Harmony, context.Log);
        HorseWindow.Patch(context.Harmony, context.Log);
    }
}

/// <summary>
/// Stamina and poise bars on the character panel, combat mode's keys while it is on, and what the interface shows of horses: a horse's lines,
/// the "Tame" row on a wild one, and the notice line for what happens to the player's own people at a horse. Everything about horses comes
/// from the horse board in the game's snapshot, so a player who joined a server sees what the server's world knows.
/// </summary>
sealed class CombatHud(CombatModeView view, CombatController controller, HorseRules rules, float mountRange, Action<string> logError) : IUiExtension
{
    /// <summary>
    /// Keys combat mode takes from the game while a character is in it (Space would pause, Tab and Q have their own meanings).
    /// </summary>
    static readonly HashSet<Key> Taken = [Key.Space, Key.Tab, Key.Q, Key.R, Key.W, Key.A, Key.S, Key.D];

    /// <summary>The newest board a frame saw: the right-click menu has no snapshot of its own.</summary>
    volatile HorseBoard _board = HorseBoard.Empty;

    /// <summary>The snapshot of that frame: where everybody stands.</summary>
    volatile WorldSnapshot? _seen;

    /// <summary>The viewing player's faction.</summary>
    volatile int _mine = -1;

    /// <summary>The last event this game has shown, and the world it was of.</summary>
    long _shown = -1;
    int _world = -1;
    bool _broken;

    public string Id => "artofwar.combatmode";

    /// <summary>
    /// Once a frame: takes the newest board and puts what happened to the viewer's own people on the notice line, each thing once.
    /// </summary>
    public void Frame(ModFrame frame)
    {
        if (_broken) return;
        try
        {
            var board = frame.Snapshot.Extra<HorseBoard>() ?? HorseBoard.Empty;
            _board = board;
            _seen = frame.Snapshot;
            _mine = frame.Snapshot.Viewer.Faction;
            if (frame.WorldNumber != _world || (board.Events.Count > 0 && board.Events.Max(e => e.Serial) < _shown))
            {
                _world = frame.WorldNumber;
                _shown = -1;
            }
            foreach (var e in board.EventsAfter(_shown))
            {
                _shown = e.Serial;
                if (Mine(frame.Snapshot, e.Slot, e.Generation)) frame.Notify(HorseBoard.Line(e.What, e.Amount), HorseBoard.Bad(e.What));
            }
        }
        catch (Exception e)
        {
            _broken = true;
            logError($"horses: the notice line stopped ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary>
    /// Whether the character is one of the viewing player's own.
    /// </summary>
    static bool Mine(WorldSnapshot snapshot, int slot, int generation)
    {
        var id = new CharacterId(slot, generation);
        foreach (var c in snapshot.Characters)
        {
            if (c.Id == id) return c.IsPlayer && c.Faction == snapshot.Viewer.Faction;
        }
        return false;
    }

    public void Register(UiRegistration registration)
    {
        registration.AddCharacterPanelLines(context =>
        {
            if (!view.Fighters.TryGetValue(context.Character.Id, out var f)) return [];

            string state = f.Mounted && !f.Exhausted ? "mounted" : f.Exhausted ? "exhausted" : f.Open ? "open" : f.Riposte ? "riposte!" : f.Dodging ? "dodging" : f.Blocking ? "guarding" : "";
            return
            [
                new UiCharacterLine("Stamina", $"{f.Stamina:0}/{f.MaxStamina:0} {state}".TrimEnd(), Bar: Fill(f.Stamina, f.MaxStamina),
                    Tooltip: "Spent by attacks, blocks, parries and dodges; refills from athletics. Out of stamina, the guard breaks."),
                new UiCharacterLine("Poise", $"{f.Poise:0}/{f.MaxPoise:0}", Bar: Fill(f.Poise, f.MaxPoise),
                    Tooltip: "Absorbs stagger; from strength, toughness and worn gear. When it breaks you are knocked back."),
            ];
        });

        registration.AddCharacterPanelLines(context =>
            context.Snapshot.Extra<HorseBoard>() is { } board && board.Horse(context.Id.Slot, context.Id.Generation) is { } horse ? HorseLines(horse, board) : []);

        // "Tame" on a wild horse, for the first selected character: it sneaks up and rides the horse out. On the horse it is at already, the
        // row calls it off.
        registration.AddCharacterMenuVerbs(context =>
        {
            var board = _board;
            var target = context.Target.Id;
            if (board.Horse(target.Slot, target.Generation) is not { Wild: true } || Person(context) is not { } tamer) return [];
            if (board.Handler(tamer.Slot, tamer.Generation) is not { } handler) return [];

            bool atIt = handler.HorseSlot == target.Slot && handler.HorseGeneration == target.Generation;
            string caption = !atIt ? "Tame (sneak up, then ride it out)" : handler.Riding ? "Jump off (the horse goes free)" : "Leave the horse be";
            return [new UiMenuVerb(caption, () => context.Enqueue(new HorseTame(tamer, target) { Tick = context.Tick }))];
        });

        // "Ride" on a horse of the player's own, and what it lacks when it cannot be ridden.
        registration.AddCharacterMenuVerbs(context =>
        {
            var target = context.Target;
            if (!target.IsPlayer || target.Faction != _mine || _board.Horse(target.Id.Slot, target.Id.Generation) is not { Wild: false } horse || Person(context) is not { } rider) return [];

            var at = _seen?.Characters.FirstOrDefault(x => x.Id == rider)?.Position;
            float distance = at is { } p ? System.Numerics.Vector3.Distance(p, target.Position) : float.MaxValue;
            var (caption, can) = HorseBoard.RideRow(horse, rider.Slot, rider.Generation, distance, mountRange);
            return [new UiMenuVerb(caption, () => { if (can) controller.Ride(rider, target.Id, context.Enqueue, context.Tick); }) { Unavailable = !can }];
        });

        // "Buy" on a horse a dealer has for sale, and "Sell" on the player's own beside a dealer: both at the horse's own price.
        registration.AddCharacterMenuVerbs(context =>
        {
            var board = _board;
            var target = context.Target;
            if (board.Horse(target.Id.Slot, target.Id.Generation) is not { Wild: false } horse || Person(context) is not { } person) return [];

            bool sells = target.IsPlayer && target.Faction == _mine;
            var dealer = sells ? board.DealerNear(target.Position.X, target.Position.Z) : horse.Dealer >= 0 && horse.Dealer < board.Dealers.Count ? board.Dealers[horse.Dealer] : null;
            if (dealer is null) return [];

            long price = sells ? rules.Pays(horse.Worth, dealer.Kind) : rules.Ask(horse.Worth, dealer.Kind);
            string cats = price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            var who = new CharacterId(dealer.Slot, dealer.Generation);
            if (sells && dealer.Room <= 0) return [new UiMenuVerb($"Sell to {dealer.Name} (no room for another horse)", () => { }) { Unavailable = true }];

            return [new UiMenuVerb(sells ? $"Sell to {dealer.Name} (c.{cats})" : $"Buy (c.{cats})", () => context.Enqueue(new HorseDeal(person, target.Id, who, sells, price) { Tick = context.Tick }))];
        });

        registration.AddKeyInput(input => controller.Active && input.Kind == UiKeyInputKind.Down && Taken.Contains(input.Key));
    }

    CharacterId? Person(UiMenuContext context) =>
        _board.FirstPerson(context.Selected.Select(id => (id.Slot, id.Generation))) is { } who ? new CharacterId(who.Slot, who.Generation) : null;

    IEnumerable<UiCharacterLine> HorseLines(BoardHorse h, HorseBoard board)
    {
        string fear = h.Fear switch { < 0.45f => "steady", < 0.8f => "calm", < 1.1f => "wary", < 1.4f => "skittish", _ => "flighty" };
        string age = HorseRules.AgeWord(h.Age);
        string state = h.Bolting ? " (bolting!)" : h.Wild ? " (wild)" : "";
        yield return new UiCharacterLine("Horse", $"{age} ({h.Age * 100:0}){state}",
            Tooltip: "A horse's speed, strength and fear come from its age, how young it still is, its battles and its breed.");
        if (h.Wild)
        {
            yield return new UiCharacterLine("Alarm", $"{h.Noticed * 100:0}%", Bar: Math.Clamp(h.Noticed, 0, 1),
                Tooltip: "What it has noticed of your people near it: full, it bolts. Sneak up (right-click, Tame), from behind if you sneak poorly, and keep everybody else away. Then ride it out.");
        }
        yield return new UiCharacterLine("Speed", $"x{h.Speed:0.00}", Bar: Math.Clamp(h.Speed / 1.4f, 0, 1),
            Tooltip: $"Running speed against a grown average horse (breed x{h.BreedSpeed:0.00}). Quickest just after it grows up.");
        yield return new UiCharacterLine("Strength", $"x{h.Strength:0.00}", Bar: Math.Clamp(h.Strength / 1.4f, 0, 1),
            Tooltip: $"Strength and carrying against a grown average horse (breed x{h.BreedStrength:0.00}). Grows with age, fades when old.");
        yield return new UiCharacterLine("Size", $"x{h.Size:0.00}", Bar: Math.Clamp((h.Size - 0.8f) / 0.4f, 0, 1),
            Tooltip: "Its build against an average horse of its age, for life. A big horse is stronger and costs more.");
        yield return new UiCharacterLine("Beauty", $"{h.Beauty:0}", Bar: Math.Clamp(h.Beauty / 100, 0, 1),
            Tooltip: "0 to 100, its own for life. At its best from the time it is grown until it ages; most are about 50, and one in a hundred is a wonder.");
        yield return new UiCharacterLine("Fear", $"{fear} ({h.Fear:0.00})", Bar: Math.Clamp(h.Fear / 1.6f, 0, 1),
            Tooltip: "How easily it panics and bolts or throws its rider, and how soon a wild one notices you. Young horses are flighty; battles and age steady it; Horse Whisperer calms it.");
        yield return new UiCharacterLine("Battles", $"{h.Experience:0.0} ({h.Seasoned * 100:0}% seasoned)", Bar: h.Seasoned,
            Tooltip: "Combat experience: time under danger and hits taken. A seasoned horse is calmer, a little stronger and faster.");
        if (!h.Wild)
        {
            yield return new UiCharacterLine("Saddle", HorseBoard.Word(h.Saddle),
                Tooltip: "What it wears in its pack slot. A horse is ridden with a saddle on: buy one from a horse dealer, or buy the blueprint there and make it of leather and cloth at a leather bench. Barding is a war saddle: dearer, with a pack animal's bags.");
        }
        yield return new UiCharacterLine("Worth", $"c.{h.Worth.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} ({HorseBoard.Word(rules.Rank(h.Worth))})",
            Tooltip: "From its speed most of all, then its strength, size, beauty, temper, battles and the years it has left. A stable asks more than this and pays about half; nomads ask it and pay less.");
        if (h.Dealer >= 0 && h.Dealer < board.Dealers.Count)
        {
            var dealer = board.Dealers[h.Dealer];
            yield return new UiCharacterLine("For sale", $"c.{rules.Ask(h.Worth, dealer.Kind).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}",
                Tooltip: $"Right-click it to buy it from {dealer.Name}, or talk to them.");
        }
    }

    static float Fill(float value, float max) => max > 0 ? Math.Clamp(value / max, 0, 1) : 0;
}
