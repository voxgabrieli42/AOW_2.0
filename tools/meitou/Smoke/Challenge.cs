using System.Reflection;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;
using ArtOfWar.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Player;
using World = Meitou.Simulation.World;

/// <summary>
/// Single combat as somebody who plays on a server lives it (docs/mechanics/DUELS.md): a general of the enemy calls them out, their game says so, once, and what
/// they type answers it.
/// </summary>
static class Challenge
{
    const string Ana = "key_0123456789abcdef0123456789abcdef";

    public static void Run(Action<bool, string> check)
    {
        var errors = new List<string>();
        var strategic = new StrategicSystem(new HostSettings { DaysPerGameHour = 0.001 }, errors.Add); // no day passes by itself here
        var world = new World(new WorldSettings { Seed = 7, Server = new ServerScaling() }, new OpenGroundWalkability((_, _) => 0), [strategic, new CitizenSystem(errors.Add)]);
        world.Players.Mode = PlayerMode.SharedCoop;
        world.RunTick();
        var addSeat = typeof(PlayerRoster).GetMethod("AddSeat", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(PlayerFaction), typeof(string), typeof(string)])
            ?? throw new MissingMethodException("PlayerRoster.AddSeat(PlayerFaction, string, string): this Meitou seats players another way");
        addSeat.Invoke(world.Players, [world.Players.Factions[0], Ana, "Guan Yu"]);
        world.RunTicks(2);

        IReadOnlyList<string> Ask(CitizenRequest request)
        {
            world.TakeMessages();
            world.Commands.Enqueue(new CitizenCommand(request) { Tick = world.Tick, Seat = 1 });
            world.RunTicks(2);
            return world.TakeMessages();
        }
        var w = strategic.Host.World!;
        var ours = w.Factions.Values.First();
        var theirs = w.Factions.Values.Last();
        Ask(new(CitizenAct.Enlist, ours.Id));
        var me = ours.Members.First(m => m.Name == "Guan Yu");

        // Both nations before one town, the player at the head of their own, in the fight.
        Battle battle;
        Fighter them;
        lock (strategic.Host.Gate)
        {
            foreach (var f in (Faction[])[ours, theirs]) (f.Ai, f.Treasury) = (false, 9000);
            (me.Rank, me.Skill) = ("marshal", 0.6);
            var caller = Hierarchy.AddMember(w, theirs, "marshal", "Hua Xiong", site: theirs.Capital, loyalty: 90);
            caller.Skill = 0.6;
            var from = w.Sites.First(s => s.Owner == ours.Id && s.Neighbors.Any(n => w.Sites[n].Owner is null));
            var to = w.Sites[from.Neighbors.First(n => w.Sites[n].Owner is null)];
            (to.Owner, from.Garrison, to.Garrison) = (theirs.Id, 900, 900);
            Sim.DeclareWar(w, ours.Id, theirs.Id);
            bool raised = Armies.RaiseArmy(w, ours.Id, from.Id, 400, me.Id).Ok & Armies.RaiseArmy(w, theirs.Id, to.Id, 400, caller.Id).Ok;
            check(raised, "two armies take the field, one of them the player's");
            w.Armies.Values.First(a => a.General == caller.Id).Site = from.Id;
            do
            {
                w.Tick++;
                Armies.StepArmies(w);
                battle = w.Battles!.Values.First();
                battle.Duel = null;
            }
            while (battle.Stage != "fight");
            int side = battle.Sides[0].Faction == theirs.Id ? 0 : 1;
            them = Duels.FightersOf(w, battle, side).First(x => x.M == caller);
            Duels.Offer(w, battle, side, them, Duels.FightersOf(w, battle, 1 - side).First(x => x.M == me), true);
        }
        world.TakeMessages();
        world.RunTicks(95); // three looks
        var said = world.TakeMessages();
        check(said.Count(s => s.StartsWith("Hua Xiong calls you to single combat at ")) == 1 && said[0].Contains("nation order answer_duel on=yes"), $"their game tells them once: {string.Join(" | ", said)}");

        var view = strategic.Host.View()!;
        var typed = CitizenDesk.Parse("order answer_duel on=yes".Split(' '), view).Request!;
        var answer = Ask(typed);
        check(answer.Any(a => a.StartsWith("The order is given")) && Duels.Running(battle.Duel), $"what they type answers it, and the duel begins: {string.Join(" | ", answer)}");
        var plan = Ask(CitizenDesk.Parse("order duel_plan order=ggp as=honour method=spare".Split(' '), view).Request!);
        check(plan.Any(a => a.StartsWith("The order is given")) && battle.Duel!.Plans![1] == "ggp", $"and so do their plans: {string.Join(" | ", plan)}");
        check(Ask(CitizenDesk.Parse("order duel_strike".Split(' '), view).Request!).Any(a => a.Contains("the worst disgrace")), "to break in has to be meant");
        world.RunTicks(95);
        check(world.TakeMessages().Count == 0, "nothing is said again");
        check(errors.Count == 0, $"no errors logged ({string.Join("; ", errors)})");
    }
}
