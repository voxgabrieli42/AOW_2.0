// Horses: each one is its own animal. Its speed, strength and fear of danger come from three things it carries: its age (the game's animal age,
// 0 a foal, 1 a grown horse, 1.5 an old one), how young it still is (a young horse is quick but skittish, an old one steady but slow) and its
// combat experience (battles it lived through). A per-horse breed roll, fixed by the horse's lasting id, makes two horses of one age differ. The
// rider's Horse Whisperer skill calms a frightened horse and is what tames a wild one. The players' people tame by sneaking up and riding the horse
// out (Rules/HorseTaming.cs); among everybody else it is a trade, the horse trainer's. What a horse is worth and how it is dealt in is in
// Rules/HorseTrade.cs, what it wears in Rules/HorseGear.cs. config/horses.json overrides any default here.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArtOfWar.CombatMode.Rules;

/// <summary>
/// A horse's breed: three factors near 1 that never change, rolled from its lasting id (<see cref="HorseRules.Breed"/>).
/// </summary>
public readonly record struct HorseBreed(float Speed, float Strength, float Spirit)
{
    public static HorseBreed Average { get; } = new(1, 1, 1);
}

/// <summary>
/// What a horse is now, worked out from its age, experience and breed (<see cref="HorseRules.Profile"/>).
/// </summary>
/// <param name="Speed">Multiplier on its running speed (1 a grown average horse).</param>
/// <param name="Strength">Multiplier on its strength and carrying (1 a grown average horse).</param>
/// <param name="Fear">How easily it panics: 1 an average grown horse, 1.5 a foal, under 0.4 a war-hardened one.</param>
/// <param name="Seasoned">0 to 1: how much its battles count (1 - e^(-experience / scale)).</param>
public readonly record struct HorseProfile(float Speed, float Strength, float Fear, float Seasoned);

/// <summary>
/// Every tunable horse figure, with its default.
/// </summary>
public sealed record HorseTuning
{
    // Age (the game's animal age: 0 newborn, 1 grown, 1.5 the oldest a spawn makes).
    public float AdultAge { get; init; } = 0.8f;
    public float PrimeEndAge { get; init; } = 1.15f;
    public float OldAge { get; init; } = 1.5f;

    // Speed by age: a foal is slow, a young horse (just grown) is the fastest, an old one slows down.
    public float FoalSpeed { get; init; } = 0.7f;
    public float YouthSpeedBonus { get; init; } = 0.1f;
    public float OldSpeed { get; init; } = 0.75f;

    // Strength by age: grows until grown, holds through its prime, fades a little when old.
    public float FoalStrength { get; init; } = 0.45f;
    public float OldStrength { get; init; } = 0.8f;

    // Fear by age: a foal panics at anything, a grown horse less, an old one least.
    public float FoalFear { get; init; } = 1.6f;
    public float OldFear { get; init; } = 0.85f;

    // Experience: battle points; at ExperienceScale points a horse is 63% seasoned.
    public float ExperienceScale { get; init; } = 20;
    public float SeasonedSpeed { get; init; } = 0.05f;
    public float SeasonedStrength { get; init; } = 0.15f;
    public float SeasonedFearCut { get; init; } = 0.7f;
    public float ExperiencePerDangerSecond { get; init; } = 0.05f;
    public float ExperiencePerHit { get; init; } = 0.5f;

    // Breed spread: each factor is 1 +- this.
    public float BreedSpread { get; init; } = 0.15f;

    // How the profile reaches the game: athletics points per 1.0 of speed, strength points per 1.0 of strength, carry share per 1.0.
    public float AthleticsPerSpeed { get; init; } = 60;
    public float StrengthPerStrength { get; init; } = 40;
    public float CarryPerStrength { get; init; } = 1;

    // Danger, read twice a second within FearRange (world units, 10 a metre).
    public float FearRange { get; init; } = 300;
    public float DangerPerEnemy { get; init; } = 0.2f;
    public float DangerPerFighter { get; init; } = 0.08f;
    public float DangerFromHit { get; init; } = 0.7f;
    public float HitMemorySeconds { get; init; } = 3;

    // Panic: each read keeps PanicKeep of the last and adds danger x fear. Past PanicThreshold the horse bolts (unridden: flees) or throws its rider.
    public float PanicKeep { get; init; } = 0.75f;
    public float PanicThreshold { get; init; } = 1;
    public float ThrowChance { get; init; } = 0.35f;
    public float BoltSeconds { get; init; } = 4;
    public float BoltDistance { get; init; } = 450;
    public float ThrownSeconds { get; init; } = 1.5f;

    // Horse Whisperer (0 to 100): how much a rider calms its horse, and taming wild ones.
    public float CalmAtFullSkill { get; init; } = 0.75f;
    public float TameSecondsBase { get; init; } = 8;
    public float TameSecondsAtFullSkill { get; init; } = 3;
    public float TameChanceBase { get; init; } = 0.25f;
    public float TameChancePerSkill { get; init; } = 0.0065f;
    public float TameReach { get; init; } = 30;
    public float TameGain { get; init; } = 2;
    public float TameFailGain { get; init; } = 0.6f;
    public float RidingGainPerDangerSecond { get; init; } = 0.04f;

    // The trade. Of those who are no player's only a horse trainer breaks in a wild horse: somebody with Horse Whisperer at TrainerSkill (0 opens it
    // to everybody). Whoever of the players' stands within WatchRange while a wild horse is broken in learns WatchLevels levels of it, up to the
    // trade's level and no further.
    public float TrainerSkill { get; init; } = 20;
    public float WatchRange { get; init; } = 400;
    public float WatchLevels { get; init; } = 2;

    // Trainers who are no player's: the skill of those whose trade it is (each has their own between the two), how far they see a wild horse,
    // how many horses of their own they keep about them before they let the others be, and their rest between one horse and the next.
    public float TrainerLevelMin { get; init; } = 40;
    public float TrainerLevelMax { get; init; } = 75;
    public float TrainerSight { get; init; } = 1500;
    public int TrainerString { get; init; } = 6;
    public float TrainerRestSeconds { get; init; } = 40;

    // A horse such a trainer could not come near (it kept away, or stands where no path leads) is let be for this long.
    public float TrainerGiveUpSeconds { get; init; } = 300;

    // Riding for those who are no player's: the people of a squad that has horses ride them while the squad travels in peace. It travels once
    // its leader has kept moving (faster than NpcMoveSpeed units a second) for NpcMarchSeconds, outside every town (NpcTownRange units round a
    // town's buildings count as the town); they get off at the first danger, when the squad has stood for NpcStandSeconds, or in a town.
    public bool NpcRiding { get; init; } = true;
    public float NpcMoveSpeed { get; init; } = 6;
    public float NpcMarchSeconds { get; init; } = 6;
    public float NpcStandSeconds { get; init; } = 8;
    public float NpcTownRange { get; init; } = 300;

    // How near a free horse such a rider gets on, and how far from the squad's leader its horse may fall behind before it gets off and runs.
    public float NpcMountRange { get; init; } = 60;
    public float NpcStrayRange { get; init; } = 450;

    // Creeping up (Rules/HorseTaming.cs). A wild horse keeps away from the players' people: within WaryRange (world units, 10 a metre) it
    // notices them and bolts. Somebody walking upright is noticed within WaryUprightSeconds at the range's edge, sooner nearer. Somebody who
    // sneaks has SneakNoticeSeconds with no Stealth and SneakNoticeSecondsAtFullSkill at 100, in front of the horse and beside it; WaryBehind
    // times that right behind it and WaryFar times that at the range's edge; a skittish horse (fear) takes less. What it has noticed fades by
    // NoticeFadePerSecond while nobody is in range. A horse that bolts adds AlarmShare to what the wild horses within AlarmRange have noticed.
    public float WaryRange { get; init; } = 300;
    public float WaryUprightSeconds { get; init; } = 1;
    public float SneakNoticeSeconds { get; init; } = 3.5f;
    public float SneakNoticeSecondsAtFullSkill { get; init; } = 14;
    public float WaryBehind { get; init; } = 2.5f;
    public float WaryFar { get; init; } = 2;
    public float NoticeFadePerSecond { get; init; } = 0.25f;
    public float AlarmRange { get; init; } = 150;
    public float AlarmShare { get; init; } = 0.5f;

    // Riding it out. Whoever gets on unnoticed rides the horse while it bucks: a try lasts TameSeconds and ends with the horse tamed
    // (TameChance), the rider thrown (BuckOff, times the horse's fear, less with Horse Whisperer) or another try. Getting on teaches
    // TameMountGain, a try that fails TameFailGain, the horse tamed TameGain. Between two bucks the horse jumps BuckHop units.
    public float BuckOff { get; init; } = 0.5f;
    public float TameMountGain { get; init; } = 0.3f;
    public float BuckSeconds { get; init; } = 1.2f;
    public float BuckHop { get; init; } = 60;

    // Looks and trade (Rules/HorseTrade.cs). Each horse's size is 1 +- SizeSpread; its beauty shows less in a foal and an old horse. Its worth is
    // WorthBase cats times its speed, strength and size, each to the power given, times what its beauty, temper, battles and age add or take.
    public float SizeSpread { get; init; } = 0.08f;
    public float FoalBeauty { get; init; } = 0.7f;
    public float OldBeauty { get; init; } = 0.75f;
    public float WorthBase { get; init; } = 12_000;
    public float WorthBySpeed { get; init; } = 4;
    public float WorthByStrength { get; init; } = 2;
    public float WorthBySize { get; init; } = 3;
    public float WorthSeasoned { get; init; } = 0.25f;
    public float FoalWorth { get; init; } = 0.3f;
    public float OldWorth { get; init; } = 0.4f;

    // The dealers: what share of a horse's worth each kind asks and pays, and how many horses they keep at most.
    public float StableAsks { get; init; } = 1.2f;
    public float StablePays { get; init; } = 0.55f;
    public float NomadsAsk { get; init; } = 1;
    public float NomadsPay { get; init; } = 0.45f;
    public int StableRoom { get; init; } = 12;
    public int NomadsRoom { get; init; } = 6;
}

/// <summary>
/// The horse formulas. Pure: no game state, so the tests run them directly.
/// </summary>
public sealed partial class HorseRules(HorseTuning tuning)
{
    public HorseTuning Tuning { get; } = tuning;

    /// <summary>
    /// The breed of the horse with lasting id <paramref name="seed"/>: the same id always gives the same breed.
    /// </summary>
    public HorseBreed Breed(ulong seed)
    {
        ulong h = Mix(seed ^ 0x9e3779b97f4a7c15UL);
        float Next()
        {
            h = Mix(h + 0x632be59bd9b4e019UL);
            return (h >> 40) / (float)(1 << 24);
        }
        float s = Tuning.BreedSpread;
        return new HorseBreed(1 + s * (2 * Next() - 1), 1 + s * (2 * Next() - 1), 1 + s * (2 * Next() - 1));
    }

    /// <summary>
    /// What the horse is now: its speed, strength and fear from age, experience and breed.
    /// </summary>
    /// <param name="size">The horse's build against an average one (<see cref="Size"/>): a bigger horse is stronger.</param>
    public HorseProfile Profile(float age, float experience, HorseBreed breed, float size = 1)
    {
        var t = Tuning;
        float seasoned = Seasoned(experience);
        float speed = SpeedByAge(age) * breed.Speed * (1 + t.SeasonedSpeed * seasoned);
        float strength = StrengthByAge(age) * breed.Strength * size * (1 + t.SeasonedStrength * seasoned);
        float fear = FearByAge(age) * (2 - breed.Spirit) * (1 - t.SeasonedFearCut * seasoned);
        return new HorseProfile(speed, strength, Math.Clamp(fear, 0.05f, 2), seasoned);
    }

    public float Seasoned(float experience) => experience <= 0 ? 0 : 1 - MathF.Exp(-experience / MathF.Max(Tuning.ExperienceScale, 1e-3f));

    /// <summary>
    /// Speed by age alone: rises from a foal's to its best just after growing up, then falls through old age.
    /// </summary>
    public float SpeedByAge(float age)
    {
        var t = Tuning;
        float best = 1 + t.YouthSpeedBonus;
        if (age <= t.AdultAge) return Lerp(t.FoalSpeed, best, age / t.AdultAge);
        if (age <= t.PrimeEndAge) return Lerp(best, 1, (age - t.AdultAge) / (t.PrimeEndAge - t.AdultAge));
        return Lerp(1, t.OldSpeed, (age - t.PrimeEndAge) / (t.OldAge - t.PrimeEndAge));
    }

    /// <summary>
    /// Strength by age alone: grows until grown, holds through the prime, fades when old.
    /// </summary>
    public float StrengthByAge(float age)
    {
        var t = Tuning;
        if (age <= t.AdultAge) return Lerp(t.FoalStrength, 1, age / t.AdultAge);
        if (age <= t.PrimeEndAge) return 1;
        return Lerp(1, t.OldStrength, (age - t.PrimeEndAge) / (t.OldAge - t.PrimeEndAge));
    }

    /// <summary>
    /// Fear by age alone: the younger, the more skittish.
    /// </summary>
    public float FearByAge(float age)
    {
        var t = Tuning;
        if (age <= t.AdultAge) return Lerp(t.FoalFear, 1, age / t.AdultAge);
        return Lerp(1, t.OldFear, (age - t.AdultAge) / (t.OldAge - t.AdultAge));
    }

    /// <summary>
    /// The athletics, strength and carry-share changes that give the game the horse's profile.
    /// </summary>
    public (float Athletics, float Strength, float CarryScale) StatChanges(HorseProfile p) =>
        ((p.Speed - 1) * Tuning.AthleticsPerSpeed, (p.Strength - 1) * Tuning.StrengthPerStrength, (p.Strength - 1) * Tuning.CarryPerStrength);

    /// <summary>
    /// The same changes for a horse whose stats the game stores as <paramref name="storedAthletics"/> and <paramref name="storedStrength"/>:
    /// none of them takes a stat under 1 (a newborn foal's strength would go below nothing), nor lowers one that is under 1 already.
    /// </summary>
    public (float Athletics, float Strength, float CarryScale) StatChanges(HorseProfile p, float storedAthletics, float storedStrength)
    {
        var (athletics, strength, carry) = StatChanges(p);
        return (MathF.Max(athletics, MathF.Min(0, 1 - storedAthletics)), MathF.Max(strength, MathF.Min(0, 1 - storedStrength)), carry);
    }

    /// <summary>
    /// How much danger a horse feels this read: enemies it senses, fights around it, a recent hit on it or its rider. 0 to 2.
    /// </summary>
    public float Danger(int enemies, int fighters, bool recentHit) =>
        Math.Clamp(enemies * Tuning.DangerPerEnemy + fighters * Tuning.DangerPerFighter + (recentHit ? Tuning.DangerFromHit : 0), 0, 2);

    /// <summary>
    /// How much a rider (or tamer) with <paramref name="whisperer"/> takes off the horse's fear: 0 to <see cref="HorseTuning.CalmAtFullSkill"/>.
    /// </summary>
    public float Calm(float whisperer) => Math.Clamp(whisperer, 0, 100) / 100 * Tuning.CalmAtFullSkill;

    /// <summary>
    /// The next panic level: the last one fading, plus this read's danger through the horse's fear and its rider's calm.
    /// </summary>
    public float Panic(float last, float danger, float fear, float calm) =>
        MathF.Max(0, last * Tuning.PanicKeep + danger * fear * (1 - calm));

    public bool Panicked(float panic) => panic >= Tuning.PanicThreshold;

    /// <summary>
    /// The chance a panicked horse throws its rider rather than bolting with it: higher the further past the threshold, lower with the rider's
    /// skill.
    /// </summary>
    public float ThrowChance(float panic, float whisperer) =>
        Math.Clamp(Tuning.ThrowChance * (panic / Tuning.PanicThreshold) * (1 - Calm(whisperer)), 0, 0.95f);

    /// <summary>
    /// Seconds a tamer of <paramref name="whisperer"/> spends calming a wild horse.
    /// </summary>
    public float TameSeconds(float whisperer) =>
        Lerp(Tuning.TameSecondsBase, Tuning.TameSecondsAtFullSkill, Math.Clamp(whisperer, 0, 100) / 100);

    /// <summary>
    /// The chance a taming works: skill against the horse's fear (a foal or a skittish breed is harder, a battle-worn one easier).
    /// </summary>
    public float TameChance(float whisperer, float fear) =>
        Math.Clamp((Tuning.TameChanceBase + Tuning.TameChancePerSkill * Math.Clamp(whisperer, 0, 100)) / MathF.Max(fear, 0.3f), 0.02f, 0.97f);

    /// <summary>
    /// Whether somebody with that much Horse Whisperer has the horse trainer's trade: of those who are no player's only they break in a wild horse.
    /// </summary>
    public bool IsTrainer(float whisperer) => whisperer >= Tuning.TrainerSkill;

    /// <summary>
    /// The Horse Whisperer of somebody who looked on while a wild horse was broken in: a little more, up to the trade's level; somebody of the
    /// trade learns nothing by looking.
    /// </summary>
    public float Watched(float whisperer) =>
        whisperer >= Tuning.TrainerSkill ? whisperer : MathF.Min(Tuning.TrainerSkill, whisperer + MathF.Max(0, Tuning.WatchLevels));

    /// <summary>
    /// The Beast Taming of somebody whose trade it is and who is no player's, with lasting id <paramref name="seed"/>: their own, and always the
    /// same; never under the trade's level.
    /// </summary>
    public float TradeLevel(ulong seed)
    {
        float roll = (Mix(seed ^ 0x7472616465UL) >> 40) / (float)(1 << 24);
        return MathF.Max(Tuning.TrainerSkill, Lerp(Tuning.TrainerLevelMin, MathF.Max(Tuning.TrainerLevelMin, Tuning.TrainerLevelMax), roll));
    }

    /// <summary>
    /// The wild horse a trainer who is no player's goes for: the nearest one in sight that nobody is at already; null when there is none.
    /// </summary>
    public int? PickHorse(IEnumerable<(int Horse, float Distance, bool Free)> seen)
    {
        (int Horse, float Distance)? best = null;
        foreach (var (horse, distance, free) in seen)
        {
            if (!free || distance > Tuning.TrainerSight) continue;
            if (best is null || distance < best.Value.Distance || (distance == best.Value.Distance && horse < best.Value.Horse)) best = (horse, distance);
        }
        return best?.Horse;
    }

    /// <summary>
    /// Whether such a trainer goes for another horse now: not with <see cref="HorseTuning.TrainerString"/> horses of their own about them, nor
    /// before they have rested from the last one.
    /// </summary>
    public bool TrainerGoes(int kept, long tick, long restUntil) => kept < Tuning.TrainerString && tick >= restUntil;

    /// <summary>
    /// Ticks such a trainer rests after a horse, broken in or not.
    /// </summary>
    public int RestTicks => Math.Max(1, CombatRules.Ticks(Tuning.TrainerRestSeconds));

    /// <summary>
    /// Ticks such a trainer lets a horse be that they could not come near.
    /// </summary>
    public int GiveUpTicks => Math.Max(1, CombatRules.Ticks(Tuning.TrainerGiveUpSeconds));

    /// <summary>
    /// Whether a tamer has reached a horse: within <see cref="HorseTuning.TameReach"/> of it over the ground (<paramref name="flat"/>), and no
    /// further than that above or below it (<paramref name="height"/>): somebody on a ledge over the horse is not beside it.
    /// </summary>
    public bool Reached(float flat, float height) => flat <= Tuning.TameReach && MathF.Abs(height) <= Tuning.TameReach;

    /// <summary>
    /// Whether somebody who is no player's gets on a free horse of their squad: not its leader, whom the others follow on foot or mounted;
    /// <paramref name="fit"/> (up, in no fight, at no work that holds them); the horse feels no danger; and the squad has marched a while
    /// (<see cref="Marched"/>), outside every town.
    /// </summary>
    public bool NpcMounts(bool leader, bool fit, float danger, int marchedTicks, bool inTown) =>
        Tuning.NpcRiding && !leader && fit && danger <= 0 && marchedTicks >= NpcMarchTicks && !inTown;

    /// <summary>
    /// How long a squad has marched: <paramref name="marched"/> ticks before, and <paramref name="ticks"/> more while its leader kept moving;
    /// a halt starts the count again.
    /// </summary>
    public int Marched(int marched, float leaderSpeed, int ticks) => leaderSpeed >= Tuning.NpcMoveSpeed ? marched + Math.Max(0, ticks) : 0;

    /// <summary>
    /// Ticks a squad marches before its people get on their horses.
    /// </summary>
    public int NpcMarchTicks => Math.Max(1, CombatRules.Ticks(Tuning.NpcMarchSeconds));

    /// <summary>
    /// Whether such a rider gets off: at the first danger its horse feels (it fights on foot), when the squad has stood still for a while (it
    /// has arrived, or camps), when its horse has fallen <paramref name="fromLeader"/> too far behind the squad's leader, or when the squad
    /// has come into a town.
    /// </summary>
    public bool NpcGetsOff(float danger, int stoodTicks, float fromLeader, bool inTown) =>
        danger > 0 || stoodTicks >= NpcStandTicks || fromLeader > Tuning.NpcStrayRange || inTown;

    /// <summary>
    /// Ticks a squad stands before its riders get off.
    /// </summary>
    public int NpcStandTicks => Math.Max(1, CombatRules.Ticks(Tuning.NpcStandSeconds));

    /// <summary>
    /// A deterministic roll in [0, 1) for one decision: the same inputs give the same roll on every machine.
    /// </summary>
    public static float Roll(long tick, int slot, ulong salt) =>
        (Mix((ulong)tick * 0x9e3779b97f4a7c15UL ^ (ulong)(uint)slot * 0xc2b2ae3d27d4eb4fUL ^ salt) >> 40) / (float)(1 << 24);

    static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL;
        z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL;
        return z ^ (z >> 31);
    }

    /// <summary>
    /// A word for a horse's age (the game's animal age: 0 newborn, 1 grown, 1.5 the oldest a spawn makes).
    /// </summary>
    public static string AgeWord(float age) => age switch { < 0.4f => "foal", < 0.8f => "young", < 1.15f => "prime", < 1.35f => "mature", _ => "old" };

    static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0, 1);
}
