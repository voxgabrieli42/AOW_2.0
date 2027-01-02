// What a horse carries: the saddle it is ridden with, and the nomads' wagon. A horse is ridden with a saddle on its back (a riding saddle, or barding);
// bulls and garrus as they are, and a wild horse is ridden out bareback (Rules/HorseTaming.cs). One horse of the traders' string draws their wagon.
namespace ArtOfWar.CombatMode.Rules;

public sealed partial class HorseRules
{
    /// <summary>
    /// Whether somebody gets on a mount: a horse is ridden with a saddle on its back, any other mount as it is.
    /// </summary>
    public static bool MayRide(bool horse, SaddleKind saddle) => !horse || saddle != SaddleKind.None;

    /// <summary>
    /// Whether a horse loses what it wears: a wild one does. In a world made before saddles every horse wore barding, the wild ones too.
    /// </summary>
    public static bool ShedsSaddle(bool wild, SaddleKind saddle) => wild && saddle != SaddleKind.None;

    /// <summary>
    /// Which of the mounts <paramref name="near"/> somebody gets on: the nearest within <paramref name="reach"/> that can be ridden; -1 none.
    /// </summary>
    public static int Mount(IReadOnlyList<(float Distance, bool Horse, SaddleKind Saddle)> near, float reach)
    {
        int best = -1;
        for (int i = 0; i < near.Count; i++)
        {
            var (distance, horse, saddle) = near[i];
            if (distance <= reach && MayRide(horse, saddle) && (best < 0 || distance < near[best].Distance)) best = i;
        }
        return best;
    }

    /// <summary>
    /// A horse draws a wagon from this age on (1 full grown).
    /// </summary>
    const float DraftAge = 0.6f;

    /// <summary>
    /// The lasting id of the horse of a string that draws its wagon: the same one as long as it lives, whatever their order; null when none is grown.
    /// </summary>
    public static ulong? DraftHorse(IEnumerable<(ulong Seed, float Age)> horses)
    {
        ulong? first = null;
        foreach (var (seed, age) in horses)
        {
            if (age >= DraftAge && !(first <= seed)) first = seed;
        }
        return first;
    }
}
