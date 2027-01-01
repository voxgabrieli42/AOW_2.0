using System.Numerics;
using Meitou.Data.World;
using SolarSystem;

namespace SolarSystem.Mod;

/// <summary>
/// Turns the simulated sky into the game's placed sky (Meitou <c>ModContext.Sky</c>): the sun, its visible share in an eclipse, and the two
/// planets the game draws, Moon then Moon2.
/// </summary>
public static class SkyPlacing
{
    public static readonly string[] PlanetNames = ["Moon", "Moon2"];

    public static SkyPlacement ToPlacement(SkyView view)
    {
        var planets = PlanetNames.Select(name => Planet(view.Bodies.Single(b => b.Name == name))).ToArray();
        return new SkyPlacement(ToVector(view.Sun.Direction), (float)Math.Clamp(view.SunVisible, 0, 1), planets);
    }

    /// <summary>
    /// A planet at its simulated place. Its spin stays 0: Moon is locked and always shows Kenshi one face.
    /// </summary>
    static PlanetPlacement Planet(SkyBody body) => new(ToVector(body.Direction), (float)Math.Sin(body.AngularRadius), 0);

    static Vector3 ToVector(Vec3d v) => Vector3.Normalize(new Vector3((float)v.X, (float)v.Y, (float)v.Z));
}
