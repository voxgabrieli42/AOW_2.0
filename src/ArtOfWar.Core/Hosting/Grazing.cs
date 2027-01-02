namespace ArtOfWar.Core.Hosting;

/// <summary>
/// What the game says of the land round its towns (docs/mechanics/HORSES.md "In the game"): where a mod spreads wild herds over the game's biomes by their
/// climate, the herds' share of a biome's roaming squads is how well horses live there, and the nations' herds follow it
/// (<see cref="RealPlace.Pasture"/>, <see cref="Anchoring.Graze"/>) in place of the terrain the strategic world made up for the place.
/// </summary>
public static class Grazing
{
    /// <summary>
    /// What a biome carries, 0 to 1: the weight of its wild <paramref name="herds"/> among <paramref name="all"/> its roaming squads, against
    /// the share herds have on the best land (<paramref name="shareAtBest"/>). A biome where nothing but herds roams is the best land; one
    /// with no herd, or where nothing roams, carries none.
    /// </summary>
    public static double Pasture(double herds, double all, double shareAtBest)
    {
        if (!(herds > 0) || !(all > 0)) return 0;
        if (!(shareAtBest > 0)) return 1;

        return Math.Clamp(herds / all / shareAtBest, 0, 1);
    }
}
