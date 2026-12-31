using Meitou.Modding;
using Meitou.Simulation;
using SolarSystem;

namespace SolarSystem.Mod;

public sealed class SolarSystemMod : IMod
{
    public const string SystemName = "solar-system";

    public void Initialize(ModContext context)
    {
        var path = Path.Combine(context.Folder, "data", "system.json");
        var definition = SystemDefinition.Load(path);
        context.AddSystem(SystemName, _ => new SolarSystemTick(definition), SystemAnchor.End);
        context.AddFrame(frame => PlaceSky(context, frame));
        context.Log($"{definition.Bodies.Count} bodies from {path}, step {definition.StepSeconds} s, relativity x{definition.RelativityScale}");
    }

    /// <summary>
    /// Each frame, the sky of the latest snapshot (published by <see cref="SolarSystemTick"/>) in place of the game's.
    /// </summary>
    static void PlaceSky(ModContext context, ModFrame frame)
    {
        if (frame.Snapshot.Extra<SkyView>() is { } view) context.Sky.Place(SkyPlacing.ToPlacement(view));
    }
}
