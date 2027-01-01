// Taming a wild horse as a player's character does it: creep up on it without being noticed, get on, and ride it out try after try. A wild
// horse is wary of the players' people, its tamer and anybody else alike: it notices whoever comes within its range, at once when they walk
// upright and slowly when they sneak (the better their Stealth the slower, and slower still from behind), and a horse that has noticed
// somebody bolts. Whoever reaches it unnoticed gets on; the horse bucks, and each try ends with the horse tamed (Horse Whisperer against the
// horse's fear), the rider thrown, or another try. Those who are no player's tame as before: only a horse trainer, who walks up and calms it.
namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// How one try at riding a wild horse out ends.
/// </summary>
public enum RideOutcome : byte
{
    /// <summary>The horse gives in: it is the rider's.</summary>
    Tamed,

    /// <summary>Neither gave in: the rider tries again without getting off.</summary>
    Again,

    /// <summary>The horse threw its rider and bolts.</summary>
    Thrown,
}

public sealed partial class HorseRules
{
    /// <summary>
    /// Seconds a wild horse of that <paramref name="fear"/> takes to notice one of the players' people who stays <paramref name="distance"/>
    /// from it at that bearing (<paramref name="cosBearing"/>: 1 straight in front of the horse, -1 right behind it); infinite beyond its wary
    /// range. Walking upright they are noticed within a second anywhere round it; sneaking, later the better their
    /// <paramref name="stealth"/> (0 to 100), later behind the horse and later far from it.
    /// </summary>
    public float NoticeSeconds(float distance, float cosBearing, bool sneaking, float stealth, float fear)
    {
        var t = Tuning;
        if (!(distance <= t.WaryRange) || t.WaryRange <= 0) return float.PositiveInfinity;

        float near = 1 - Math.Clamp(distance / t.WaryRange, 0, 1);
        float nerve = MathF.Max(fear, 0.3f);
        if (!sneaking) return MathF.Max(0.05f, t.WaryUprightSeconds * Lerp(1, 0.3f, near) / nerve);

        float skill = Lerp(t.SneakNoticeSeconds, MathF.Max(t.SneakNoticeSeconds, t.SneakNoticeSecondsAtFullSkill), Math.Clamp(stealth, 0, 100) / 100);
        float behind = Lerp(1, MathF.Max(1, t.WaryBehind), (1 - Math.Clamp(cosBearing, -1, 1)) / 2);
        float far = Lerp(MathF.Max(1, t.WaryFar), 1, near);
        return MathF.Max(0.05f, skill * behind * far / nerve);
    }

    /// <summary>
    /// What a horse has noticed (0 nothing, 1 somebody is there) after <paramref name="seconds"/> more: it grows by <paramref name="rate"/>
    /// a second (the sum of one over <see cref="NoticeSeconds"/> of everybody in range) and fades while nobody is.
    /// </summary>
    public float Noticing(float meter, float seconds, float rate) =>
        rate > 0 ? MathF.Max(0, meter) + rate * seconds : MathF.Max(0, meter - Tuning.NoticeFadePerSecond * seconds);

    public bool Noticed(float meter) => meter >= 1;

    /// <summary>
    /// What a horse has noticed once a horse beside it bolted.
    /// </summary>
    public float Alarmed(float meter) => MathF.Max(0, meter) + MathF.Max(0, Tuning.AlarmShare);

    /// <summary>
    /// Whether somebody may set out to tame a wild horse: any of the <paramref name="players"/>' people (how it goes is their skill's
    /// matter), and of the others only a horse trainer.
    /// </summary>
    public bool MayTame(bool players, float whisperer) => players || IsTrainer(whisperer);

    /// <summary>
    /// The chance a try that did not tame the horse ends with the rider thrown: more on a skittish horse, less with Horse Whisperer, and
    /// never none.
    /// </summary>
    public float BuckOffChance(float whisperer, float fear) =>
        Math.Clamp(Tuning.BuckOff * MathF.Max(fear, 0) * (1 - Calm(whisperer)), 0.05f, 0.9f);

    /// <summary>
    /// How a try ends, by two rolls in [0, 1): the horse is tamed when <paramref name="tameRoll"/> is under <see cref="TameChance"/>; else
    /// the rider is thrown when <paramref name="throwRoll"/> is under <see cref="BuckOffChance"/>; else they try again.
    /// </summary>
    public RideOutcome RideAttempt(float whisperer, float fear, float tameRoll, float throwRoll)
    {
        if (tameRoll < TameChance(whisperer, fear)) return RideOutcome.Tamed;
        return throwRoll < BuckOffChance(whisperer, fear) ? RideOutcome.Thrown : RideOutcome.Again;
    }

    /// <summary>
    /// Ticks one try lasts for a rider of that skill.
    /// </summary>
    public int RideTicks(float whisperer) => Math.Max(1, CombatRules.Ticks(TameSeconds(whisperer)));

    /// <summary>
    /// Ticks between two bucks of a horse that is ridden out.
    /// </summary>
    public int BuckTicks => Math.Max(1, CombatRules.Ticks(Tuning.BuckSeconds));
}
