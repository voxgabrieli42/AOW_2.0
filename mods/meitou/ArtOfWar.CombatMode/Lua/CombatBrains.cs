// Lua combat brains: scripts in the mod's lua/brains/ folder decide how NPC fighters near a combat-mode player meet their foes (block, parry,
// dodge or leave it to the game), whether they commit to heavy blows and when they back off. MoonSharp, the Lua the game itself ships
// (Meitou.Lua), runs them in the world's serial step, so a brain sees one settled tick and its answers apply the same on every machine.
//
// Each file returns a table:
//   return {
//     name = "duelist", priority = 10,                  -- the highest priority whose match() is true decides for a fighter
//     match = function(me) return me.stats.melee_defence > 40 end,   -- optional; no match() means "everyone"
//     decide = function(me, foe, ctx) return { guard = "parry", heavy = false, retreat = false } end,
//   }
// `me` and `foe`: stamina, max_stamina, poise, max_poise, exhausted, open, attacking, distance (foe only), stats = { strength, toughness,
// dexterity, athletics, melee_attack, melee_defence }. `ctx`: tick, roll() (a repeatable 0..1 number), tuning numbers.
// guard: "auto" (the game's own choice), "none", "block", "parry", "dodge".
using ArtOfWar.CombatMode.Rules;
using MoonSharp.Interpreter;

namespace ArtOfWar.CombatMode.Lua;

/// <summary>
/// What a brain answered for one fighter.
/// </summary>
public readonly record struct BrainAnswer(Guard Guard, bool Heavy, bool Retreat)
{
    public static BrainAnswer Default { get; } = new(Guard.Auto, false, false);
}

/// <summary>
/// The facts a brain gets about a fighter.
/// </summary>
public readonly record struct BrainFighter(FighterState State, bool Attacking, float Distance, long Tick)
{
    public bool Exhausted => State.Exhausted(Tick);

    public bool Open => State.Open(Tick);
}

/// <summary>
/// The loaded brains. One instance per world; not thread-safe (called only from the serial step).
/// </summary>
public sealed class CombatBrains
{
    /// <summary>
    /// How many Lua instructions one decision may take before it is cut off (a runaway loop gives the default answer and a log line).
    /// </summary>
    const int InstructionBudget = 20_000;

    sealed record Brain(string Name, string File, double Priority, Closure? Match, Closure Decide);

    readonly Script _script;
    readonly List<Brain> _brains = [];
    readonly Action<string> _log;
    readonly HashSet<string> _faulted = [];
    long _rollTick;
    int _rollSlot;
    uint _rollCount;

    public IReadOnlyList<string> Names => [.. _brains.Select(b => b.Name)];

    public CombatBrains(string folder, CombatTuning tuning, Action<string> log)
    {
        _log = log;
        // No io, os, load or require: a brain reads what it is given and answers.
        _script = new Script(CoreModules.Preset_HardSandbox);
        var math = _script.Globals.Get("math").Table;
        math["random"] = DynValue.NewCallback((_, _) => DynValue.NewNumber(Roll()));
        math["randomseed"] = DynValue.NewCallback((_, _) => DynValue.Nil);
        _script.Globals["tuning"] = TuningTable(tuning);

        if (!Directory.Exists(folder))
        {
            _log($"no brains folder {folder}: NPCs fight as the game makes them");
            return;
        }
        foreach (string file in Directory.GetFiles(folder, "*.lua").Order(StringComparer.Ordinal)) LoadFile(file);
        _brains.Sort((a, b) => b.Priority != a.Priority ? b.Priority.CompareTo(a.Priority) : string.CompareOrdinal(a.Name, b.Name));
        _log($"brains: {string.Join(", ", _brains.Select(b => $"{b.Name} ({b.Priority})"))}");
    }

    void LoadFile(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        try
        {
            var result = _script.DoString(File.ReadAllText(file), null, Path.GetFileName(file));
            if (result.Type != DataType.Table || result.Table.Get("decide").Type != DataType.Function)
            {
                _log($"brain {name}: the file must return a table with a decide function; skipped");
                return;
            }
            var t = result.Table;
            var match = t.Get("match");
            var priority = t.Get("priority");
            var shown = t.Get("name");
            _brains.Add(new(shown.Type == DataType.String ? shown.String : name, file, priority.Type == DataType.Number ? priority.Number : 0,
                match.Type == DataType.Function ? match.Function : null, t.Get("decide").Function));
        }
        catch (InterpreterException e)
        {
            _log($"brain {name}: {e.DecoratedMessage ?? e.Message}; skipped");
        }
    }

    /// <summary>
    /// The decision for a fighter facing a foe; the default answer when no brain matches or the brain fails.
    /// </summary>
    public BrainAnswer Decide(int slot, in BrainFighter me, in BrainFighter foe)
    {
        if (_brains.Count == 0) return BrainAnswer.Default;

        _rollTick = me.Tick;
        _rollSlot = slot;
        _rollCount = 0;
        var meTable = FighterTable(me, false);
        foreach (var brain in _brains)
        {
            if (_faulted.Contains(brain.Name)) continue;
            if (brain.Match is not null && !Truthy(Run(brain, brain.Match, meTable))) continue;

            var answer = Run(brain, brain.Decide, meTable, FighterTable(foe, true), Context(me.Tick));
            return answer is { Type: DataType.Table } ? Read(answer.Table) : BrainAnswer.Default;
        }
        return BrainAnswer.Default;
    }

    DynValue? Run(Brain brain, Closure function, params object[] args)
    {
        try
        {
            var co = _script.CreateCoroutine(function).Coroutine;
            co.AutoYieldCounter = InstructionBudget;
            var result = co.Resume(args);
            if (co.State == CoroutineState.Dead) return result;

            Fault(brain, $"over {InstructionBudget} instructions");
            return null;
        }
        catch (InterpreterException e)
        {
            Fault(brain, e.DecoratedMessage ?? e.Message);
            return null;
        }
    }

    void Fault(Brain brain, string why)
    {
        _faulted.Add(brain.Name);
        _log($"brain {brain.Name} turned off for this world: {why}");
    }

    static bool Truthy(DynValue? v) => v is not null && v.CastToBool();

    static BrainAnswer Read(Table t)
    {
        var guard = t.Get("guard") is { Type: DataType.String } g ? g.String.ToLowerInvariant() switch
        {
            "none" => Guard.None,
            "block" => Guard.Block,
            "parry" => Guard.Parry,
            "dodge" => Guard.Dodge,
            _ => Guard.Auto,
        } : Guard.Auto;
        return new(guard, t.Get("heavy").CastToBool(), t.Get("retreat").CastToBool());
    }

    Table FighterTable(in BrainFighter f, bool withDistance)
    {
        var t = new Table(_script);
        var s = f.State;
        t["stamina"] = s.Stamina;
        t["max_stamina"] = s.MaxStamina;
        t["poise"] = s.Poise;
        t["max_poise"] = s.MaxPoise;
        t["exhausted"] = f.Exhausted;
        t["open"] = f.Open;
        t["attacking"] = f.Attacking;
        t["blocking"] = s.Blocking;
        if (withDistance) t["distance"] = f.Distance;
        var stats = new Table(_script);
        stats["strength"] = s.Stats.Strength;
        stats["toughness"] = s.Stats.Toughness;
        stats["dexterity"] = s.Stats.Dexterity;
        stats["athletics"] = s.Stats.Athletics;
        stats["melee_attack"] = s.Stats.MeleeAttack;
        stats["melee_defence"] = s.Stats.MeleeDefence;
        t["stats"] = stats;
        return t;
    }

    Table Context(long tick)
    {
        var t = new Table(_script);
        t["tick"] = tick;
        t["roll"] = DynValue.NewCallback((_, _) => DynValue.NewNumber(Roll()));
        return t;
    }

    Table TuningTable(CombatTuning tuning)
    {
        var t = new Table(_script);
        foreach (var p in typeof(CombatTuning).GetProperties())
        {
            if (p.PropertyType == typeof(float)) t[p.Name] = (double)(float)p.GetValue(tuning)!;
        }
        return t;
    }

    /// <summary>
    /// A repeatable number in [0, 1) from the tick, the fighter and how many rolls it made this decision: the same on every machine and run.
    /// </summary>
    double Roll()
    {
        ulong x = (ulong)_rollTick * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)_rollSlot * 0xC2B2AE3D27D4EB4FUL ^ ++_rollCount * 0x165667B19E3779F9UL;
        x ^= x >> 33;
        x *= 0xFF51AFD7ED558CCDUL;
        x ^= x >> 33;
        x *= 0xC4CEB9FE1A85EC53UL;
        x ^= x >> 33;
        return (x >> 11) * (1.0 / (1UL << 53));
    }
}
