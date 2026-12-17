using ArtOfWar.Together.Wire;
using HarmonyLib;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;

namespace ArtOfWar.Together.Guests;

/// <summary>
/// Gives characters a job some mod added ("Hitch here", "Work as: Storehouse hauler").
/// </summary>
/// <param name="Type">The job's type: a number the game has no name for.</param>
public sealed record GiveModJob(IReadOnlyList<CharacterId> Characters, int Type, string Site) : SimCommand;

/// <summary>
/// The jobs mods add. The game gives them with its own <see cref="AddJob"/>, but the server takes from a player's game only job types it has a name
/// for (seen in Meitou 0.31.1 and 0.32.0: <c>WireEnums</c>, strict on the hub's side), so none could be given in a joined game. There the command is
/// changed for one of ours, and the server gives itself the game's own, for the same seat: the game's own rules for the job then decide.
/// </summary>
sealed class Jobs : ITickSystem
{
    public static void Register(ModContext context)
    {
        context.RegisterCommand("job", new CommandCodec<GiveModJob>(), new Ownership<GiveModJob>(new CommandRule(nameof(GiveModJob)) { Own = [nameof(GiveModJob.Characters)], Sites = [] }).Allows);
        context.AddSystem("jobs", _ => new Jobs(), SystemAnchor.End);
        if (AccessTools.Method("Meitou.Game.Host.Replica.ReplicaSession:Enqueue", [typeof(SimCommand)]) is { } enqueue) context.Harmony.Patch(enqueue, prefix: new HarmonyMethod(typeof(Jobs), nameof(Change)));
        else context.LogError("this Meitou sends a joined player's commands elsewhere: the jobs mods add cannot be given there");
    }

    static void Change(ref SimCommand __0)
    {
        if (__0 is AddJob job && !Enum.IsDefined(job.Type)) __0 = new GiveModJob(job.Characters, (int)job.Type, job.Site) { Tick = job.Tick };
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var give in commands.OfType<GiveModJob>())
            if (world.SystemOf<PlayerSystem>()?.Extensions?.JobOffers.Any(o => (int)o.Type == give.Type) == true)
                world.Commands.Enqueue(new AddJob(give.Characters, (TaskType)give.Type, give.Site) { Tick = world.Tick + 1, Seat = give.Seat });
    }
}
