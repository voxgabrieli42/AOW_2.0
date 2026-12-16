// Art of War: naval. Boats on Kenshi's water as Meitou carriers: step aboard (U), take the helm (N) and sail with W/S (throttle notches) and
// A/D (rudder) or a controller's stick, or right-click the sea with the helmsman selected to sail there. Rowers on the benches and the wind in
// the sails drive the hull; it runs aground, rams and sinks. Ferries sail their routes between islands (config/routes.json), and islands are
// raised out of the sea with terrain patches (config/islands.json). An army crosses by boarding transports and landing ("Land everyone").
// Design and status: docs/NAVAL.md.
using ArtOfWar.Naval.Host;
using ArtOfWar.Naval.Rules;
using ArtOfWar.Naval.Sim;
using Meitou.Data.World;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace ArtOfWar.Naval;

public sealed class NavalMod : IMod
{
    public const string Id = "artofwar.naval";

    static ModSkill Seamanship(ModContext context) => context.AddSkill(new ModSkill("artofwar.seamanship", "Seamanship", SkillColumn.Thievery)
    {
        Description = "Handling a boat: trimming the sails and putting the helm over.",
        Affects = ["Sail power (up to 25% more at 100)", "How sharply the boat answers the helm"],
        Training = ["Steering a boat under way"],
        Start = 1,
        Group = "Sailing",
    });

    public void Initialize(ModContext context)
    {
        string config = Path.Combine(context.Folder, "config");
        var hulls = HullList.Load(Path.Combine(config, "hulls.json"), context.LogError);
        var routes = RouteList.Load(Path.Combine(config, "routes.json"), context.LogError);
        var islands = IslandList.Load(Path.Combine(config, "islands.json"), context.LogError);
        var tuning = NavalTuning.Load(Path.Combine(config, "tuning.json"), context.LogError);
        var terrain = context.Terrain;

        float? Ground(float x, float z)
        {
            try
            {
                float h = terrain.HeightAt(x, z);
                return float.IsFinite(h) ? h : null;
            }
            catch (Exception)
            {
                return null; // no heightmap here (a headless world): the water counts as deep
            }
        }

        void Raise(World world) => RaiseIslands(terrain, islands, context.Log);

        var setup = new NavalSetup(Id, hulls, routes, tuning, Seamanship(context), Ground, Raise, context.Log);

        context.RegisterCommand("launch", new NavalLaunchCodec(), (world, c) => NavalCommandRules.Owns(world, c, c.By));
        context.RegisterCommand("board", new NavalBoardCodec(), (world, c) => NavalCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("leave", new NavalLeaveCodec(), (world, c) => NavalCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("helm", new NavalHelmCodec(), (world, c) => NavalCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("steer", new NavalSteerCodec(), (world, c) => NavalCommandRules.Owns(world, c, c.Character));
        context.RegisterCommand("land", new NavalLandCodec(), (world, c) => NavalCommandRules.Owns(world, c, c.By));
        context.RegisterSnapshotExtra("boats", new NavalViewCodec());
        context.AddSystem(NavalSystem.Name, _ => new NavalSystem(setup), SystemAnchor.Before(StandardParts.Movement));

        var controller = new NavalController(context, hulls, tuning, Id, Ground);
        context.AddKeyAction("board", "Boats: board / go ashore", controller.BoardOrLeave, Binding.Of(Key.U));
        context.AddKeyAction("helm", "Boats: take / leave the helm", controller.ToggleHelm, Binding.Of(Key.N));
        context.AddKeyAction("launch", "Boats: launch a boat at the pointer (Ctrl: next hull)", controller.Launch, Binding.Of(Key.Z));
        context.AddFrame(controller.Frame);
        context.AddWorldObjects(controller.Pick);
        context.AddObjectPanels(controller.Panel);
        context.AddUi(new NavalHud(controller));
    }

    /// <summary>
    /// Raises each enabled island: a terrain patch of its own id, owning only the samples it lifts above the ground as the world was made. Setting
    /// a patch of an id already in force replaces it, so this is safe at every world start and after a load.
    /// </summary>
    static void RaiseIslands(ModTerrain terrain, IslandList islands, Action<string> log)
    {
        foreach (var island in islands.Islands.Where(i => i.Enabled))
        {
            if (Islands.Box(island) is not { } box)
            {
                log($"island {island.Id}: off the map or wider than one patch");
                continue;
            }
            var under = terrain.ReadBaseSamples(box.Column0, box.Row0, box.Columns, box.Rows);
            var samples = Islands.Samples(island, box, under);
            if (samples.OwnedCount == 0)
            {
                log($"island {island.Id}: the ground there is already above it; nothing raised");
                continue;
            }
            terrain.Set(new TerrainPatch($"island.{island.Id}", samples.Column0, samples.Row0, samples.Columns, samples.Rows, samples.Raw, samples.Owned));
        }
        foreach (var id in terrain.Ids.Where(i => i.StartsWith("island.", StringComparison.Ordinal)).ToList())
        {
            if (!islands.Islands.Any(i => i.Enabled && $"island.{i.Id}" == id)) terrain.Remove(id); // an island taken out of the config
        }
    }
}

/// <summary>
/// The helm's keys while steering, the boat's lines on its helmsman's panel, and right-click verbs on a boat.
/// </summary>
sealed class NavalHud(NavalController controller) : IUiExtension
{
    static readonly HashSet<Key> Taken = [Key.W, Key.A, Key.S, Key.D, Key.Space];

    public string Id => NavalMod.Id;

    public void Register(UiRegistration registration)
    {
        registration.AddKeyInput(input => controller.Steering && input.Kind == UiKeyInputKind.Down && Taken.Contains(input.Key));
        registration.AddMenuVerbs(controller.Verbs);
    }
}
