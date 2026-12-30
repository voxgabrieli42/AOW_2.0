// Horses (docs/mechanics/HORSES.md). Wild herds live round every place, as many as its land carries: plains feed many, hills fewer, forest, desert and
// mountain few, a swamp hardly any. Horse trainers (a job of the court, like any other) break them in for their nation, at the place where
// they are; the nation keeps the horses in its stables, and its armies ride them. A mounted army charges harder where the ground lets it
// (battle.js) and marches faster (units.js); horses fall with the men, and those that come home go back to the stables.
// Imports from sim.js are used only inside functions (the modules import each other).
import { sitesOf } from './sim.js';

// What each kind of land carries, as a share of the best. A game that hosts the world may know the land better: `site.pasture` (0 to 1)
// then counts in place of the terrain's.
export const PASTURE = { plains: 1, hills: 0.7, forest: 0.35, desert: 0.25, mountain: 0.2, swamp: 0.1 };
export const HORSES = {
  cap: 300,         // wild horses the best land carries round one place
  start: 0.6,       // a new world's herds, of what the land carries
  growth: 0.004,    // a small herd's growth a day
  strays: 0.0002,   // of what the land carries, wander in each day, so an emptied land is not empty for good
  tame: 0.4,        // a trainer breaks in tame x (0.5 + skill) horses a day
  catchShare: 0.02, // of the herd, the most all the trainers of a place take in a day
  chief: 0.5,       // in a nation with no trainer its ruler sees to the horses at the capital, at this share of a trainer's pace
  stable: 60,       // horses a nation can keep for each place it holds; its trainers rest when the stables are full
  most: 0.5,        // of an army's men, the most that ride
  power: 0.6,       // a horse's worth in a charge, where a man counts 1 (a dog 1, a bull 4, an elephant 12)
  ride: 0.25,       // of the days of a march, what an army saves when every horse it can use is under a rider
};
export const pastureOf = (s) => s.pasture ?? PASTURE[s.terrain] ?? 0;
export const herdCap = (s) => Math.round(HORSES.cap * pastureOf(s));
export const stablesOf = (w, f) => HORSES.stable * sitesOf(w, f).length;
export const trainersAt = (w, f, s) => (s.owner === f.id ? f.members.filter((m) => m.job === 'horse_trainer' && !m.jail && m.site === s.id) : []);
// How many horses an army of that many men takes: those it asks for (all it can use, unless told), of those the nation has.
export const mountsFor = (f, troops, wanted = Infinity) => Math.max(0, Math.min(Math.floor(f.horses || 0), Math.floor(troops * HORSES.most), wanted));
// How much of a march a mounted army saves: all of `ride` when half its men ride.
export const rideFactor = (army) => (army.horses ? 1 - HORSES.ride * Math.min(1, army.horses / (army.troops * HORSES.most)) : 1);

// A day: every herd breeds towards what its land carries, then the trainers take their horses out of it.
export function stepHorses(w) {
  for (const s of w.sites) {
    const cap = herdCap(s);
    s.herd = cap > 0 ? Math.min(cap, (s.herd || 0) + HORSES.growth * (s.herd || 0) * (1 - (s.herd || 0) / cap) + HORSES.strays * cap) : 0;
  }
  for (const f of w.factions.values()) {
    f.horses ??= 0;
    const room = stablesOf(w, f) - f.horses; if (room <= 0) continue;
    let left = room;
    if (!f.members.some((m) => m.job === 'horse_trainer' && !m.jail)) { // nobody has the trade: the ruler sees to the horses of the capital
      const r = f.members.find((m) => m.rank === 'ruler'), s = w.sites[f.capital];
      if (r && !r.jail && s?.owner === f.id && s.herd > 0) { const took = Math.min(HORSES.chief * HORSES.tame * (0.5 + r.skill), s.herd * HORSES.catchShare, left); s.herd -= took; f.horses += took; }
      continue;
    }
    for (const s of sitesOf(w, f)) {
      if (!(s.herd > 0)) continue;
      let most = s.herd * HORSES.catchShare;
      for (const m of trainersAt(w, f, s)) {
        const took = Math.min(HORSES.tame * (0.5 + m.skill), most, left); if (took <= 0) break;
        s.herd -= took; f.horses += took; most -= took; left -= took;
      }
    }
  }
}

// Where a nation's horse trainers should be: its place with the most pasture, the fewest trainers already there deciding between equals.
export function bestPasture(w, f, but = null) {
  let best = null, bestCap = 0, bestThere = 0;
  for (const s of sitesOf(w, f)) {
    const cap = herdCap(s), there = f.members.filter((m) => m !== but && m.job === 'horse_trainer' && m.site === s.id).length;
    if (cap > bestCap || (cap === bestCap && cap > 0 && there < bestThere)) { best = s; bestCap = cap; bestThere = there; }
  }
  return best;
}

// An army that stands in a place of its own nation takes fresh horses out of the stables: `n` of them, or all it can use.
export function remountArmy(w, armyId, n) {
  const fail = (reason) => ({ ok: false, reason });
  const army = w.armies.get(armyId); if (!army) return fail('unknown army');
  const f = w.factions.get(army.faction), s = w.sites[army.site];
  if (s.owner !== army.faction) return fail('only in a place of your own');
  if (n != null && !(n >= 1)) return fail('how many horses?');
  const room = Math.floor(army.troops * HORSES.most) - (army.horses || 0);
  if (room < 1) return fail('it already has all the horses it can use');
  if (!(f.horses >= 1)) return fail('the nation has no horses to give');
  const took = Math.min(room, Math.floor(f.horses), n != null ? Math.floor(n) : Infinity);
  army.horses = (army.horses || 0) + took; f.horses -= took;
  return { ok: true, horses: took };
}
