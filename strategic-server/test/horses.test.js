// Horses (docs/mechanics/HORSES.md): wild herds round every place, by its land; horse trainers, who break them in for their nation; the nation's stock;
// and the armies that ride them.
import test from 'node:test';
import assert from 'node:assert/strict';
import { createWorld, declareWar, issueOrder, raiseArmy, rulerOf, step } from '../src/sim.js';
import { stepArmies, disbandArmy, armiesOf } from '../src/armies.js';
import { addMember, JOBS } from '../src/hierarchy.js';
import { kitEffect, wearKit } from '../src/battle.js';
import { marchFactor } from '../src/units.js';
import { GROUND } from '../src/ground.js';
import { realmOf } from '../src/realm.js';
import { cleanOrder } from '../src/bridge.js';
import { serialize, deserialize } from '../src/persist.js';
import { HORSES, PASTURE, pastureOf, herdCap, stablesOf, stepHorses, mountsFor, remountArmy, trainersAt } from '../src/horses.js';

// A world of nations that nobody plays and no AI runs, each with gold; `f` is the first, with its capital `home`.
function quiet({ seed = 3, n = 2 } = {}) {
  const w = createWorld({ seed, startFactions: n, bots: 0 }); w.squads.clear();
  for (const f of w.factions.values()) { f.ai = false; f.treasury = 9000; f.protectedUntil = 0; for (const m of f.members) if (m.job === 'horse_trainer') m.job = 'unassigned'; } // no trainers but the test's own
  const f = [...w.factions.values()][0], home = w.sites[f.capital]; home.garrison = 200;
  return { w, f, home, other: [...w.factions.values()][1] };
}
const send = (w, f, o, m = rulerOf(f)) => issueOrder(w, f.id, { ...cleanOrder(o), actor: m.id }); // as an order comes over the network
const trainer = (w, f, site, skill = 0.6) => { const m = addMember(w, f, { rank: 'member', job: 'horse_trainer', site: site.id }); m.skill = skill; return m; };

test('horses: the land decides how many wild horses live round a place', () => {
  assert.deepEqual(Object.keys(PASTURE).sort(), ['desert', 'forest', 'hills', 'mountain', 'plains', 'swamp']);
  assert.ok(PASTURE.plains > PASTURE.hills && PASTURE.hills > PASTURE.forest && PASTURE.forest > PASTURE.desert && PASTURE.desert > PASTURE.mountain && PASTURE.mountain > PASTURE.swamp && PASTURE.swamp > 0);
  const w = createWorld({ seed: 5, startFactions: 3, bots: 0 });
  for (const s of w.sites) {
    assert.equal(herdCap(s), Math.round(HORSES.cap * PASTURE[s.terrain]));
    assert.equal(s.herd, Math.round(herdCap(s) * HORSES.start), `${s.terrain}: a new world's herds stand at ${HORSES.start} of what the land carries`);
  }
  assert.equal(herdCap({ terrain: 'plains' }), 300); assert.equal(herdCap({ terrain: 'swamp' }), 30);
  // A game that hosts the world says what the land is really like there: that counts in place of the terrain.
  assert.equal(pastureOf({ terrain: 'plains', pasture: 0 }), 0); assert.equal(herdCap({ terrain: 'swamp', pasture: 1 }), 300); assert.equal(herdCap({ terrain: 'plains', pasture: 0.27 }), 81);
});

test('horses: a herd grows towards what its land carries, strays come back to an empty one, and dead land stays empty', () => {
  const { w } = quiet(), plains = w.sites.find((s) => s.terrain === 'plains'), dead = w.sites.find((s) => s !== plains);
  plains.herd = 30; dead.pasture = 0; dead.herd = 0;
  let last = plains.herd;
  for (let d = 0; d < 400; d++) { stepHorses(w); assert.ok(plains.herd >= last && plains.herd <= herdCap(plains)); last = plains.herd; }
  assert.ok(plains.herd > 100, `after 400 days ${plains.herd}`);
  for (let d = 0; d < 4000; d++) stepHorses(w);
  assert.ok(plains.herd > herdCap(plains) * 0.97 && plains.herd <= herdCap(plains));
  assert.equal(dead.herd, 0);
  plains.herd = 0; stepHorses(w); assert.ok(plains.herd > 0, 'strays'); for (let d = 0; d < 1500; d++) stepHorses(w); assert.ok(plains.herd > 50);
});

test('horses: a horse trainer breaks in wild horses of the place they are at, for their nation', () => {
  const { w, f, home, other } = quiet(); home.terrain = 'plains'; delete home.pasture; home.herd = 200;
  assert.ok(JOBS.includes('horse_trainer'));
  rulerOf(f).jail = { until: 1e9 }; // the ruler would see to the horses in a nation without trainers (below): here he cannot
  assert.equal(f.horses, 0); stepHorses(w); assert.equal(f.horses, 0, 'nobody tames them by themselves');
  const m = trainer(w, f, home, 0.6); assert.deepEqual(trainersAt(w, f, home).map((x) => x.id), [m.id]);
  const herd = home.herd; stepHorses(w);
  const took = HORSES.tame * (0.5 + 0.6); assert.ok(Math.abs(f.horses - took) < 1e-9, `${f.horses}`);
  assert.ok(home.herd < herd + 1 && home.herd > herd - took - 1e-9, 'they come out of the herd, which goes on breeding');
  // More skill, more horses; a second trainer at the same place, more again.
  const before = f.horses; m.skill = 0.9; stepHorses(w); assert.ok(f.horses - before > took);
  const two = trainer(w, f, home, 0.9), b2 = f.horses; stepHorses(w); assert.ok(Math.abs(f.horses - b2 - 2 * HORSES.tame * 1.4) < 1e-9);
  // Not from a place the nation does not hold, not from jail, and not more than a share of the herd a day.
  two.site = w.sites.find((s) => s.owner === other.id).id; m.jail = { until: w.tick + 50 }; const b3 = f.horses; stepHorses(w); assert.equal(f.horses, b3);
  m.jail = null; home.herd = 4; const b4 = f.horses; stepHorses(w); const few = f.horses - b4; assert.ok(few > 0 && few <= (home.herd + few) * HORSES.catchShare + 1e-9 && few < took, `${few}`);
  home.herd = 0; home.pasture = 0; const b5 = f.horses; stepHorses(w); assert.equal(f.horses, b5, 'no herd, no horses');
});

test('horses: in a nation with no horse trainer its ruler sees to the horses, at half a trainer\'s pace', () => {
  const { w, f, home } = quiet(); home.terrain = 'plains'; delete home.pasture; home.herd = 200;
  const ruler = rulerOf(f); ruler.site = home.id; ruler.skill = 0.7;
  stepHorses(w); assert.ok(Math.abs(f.horses - HORSES.chief * HORSES.tame * (0.5 + 0.7)) < 1e-9, `${f.horses}`); assert.equal(HORSES.chief, 0.5);
  // Only at the capital's own herd, not from jail, and not once somebody has the trade.
  ruler.jail = { until: w.tick + 9 }; let before = f.horses; stepHorses(w); assert.equal(f.horses, before);
  ruler.jail = null; const m = trainer(w, f, home, 0.7); before = f.horses; stepHorses(w); assert.ok(Math.abs(f.horses - before - HORSES.tame * 1.2) < 1e-9, 'the trainer alone');
  m.job = 'unassigned'; home.herd = 0; home.pasture = 0; before = f.horses; stepHorses(w); assert.equal(f.horses, before, 'a capital without a herd gives none');
});

test('horses: a nation keeps no more horses than its places can stable', () => {
  const { w, f, home } = quiet(); home.terrain = 'plains'; delete home.pasture; home.herd = 250; trainer(w, f, home, 0.9);
  const cap = stablesOf(w, f); assert.equal(cap, HORSES.stable * w.sites.filter((s) => s.owner === f.id).length);
  f.horses = cap - 0.1; stepHorses(w); assert.ok(Math.abs(f.horses - cap) < 1e-9, 'the last stall is filled');
  const herd = home.herd; stepHorses(w); assert.equal(f.horses, cap, 'and the trainers rest'); assert.ok(home.herd >= herd, 'while the herd breeds on');
  f.horses = cap + 40; stepHorses(w); assert.equal(f.horses, cap + 40, 'horses it already has are not turned out');
});

test('horses: a nation makes some of its people horse trainers and sends them where the herds are', () => {
  const w = createWorld({ seed: 11, startFactions: 4, bots: 0 }); w.squads.clear();
  for (let d = 0; d < 240; d++) step(w);
  const nations = [...w.factions.values()].filter((f) => f.ai !== false);
  assert.ok(nations.length >= 2);
  let trainers = 0;
  for (const f of nations) {
    const own = w.sites.filter((s) => s.owner === f.id), best = Math.max(...own.map(herdCap));
    for (const m of f.members.filter((x) => x.job === 'horse_trainer')) {
      trainers++; const at = w.sites[m.site];
      assert.equal(at.owner, f.id, 'they work in their own nation\'s land'); assert.ok(herdCap(at) >= best * 0.5, `${m.name} went where the herds are (${herdCap(at)} of ${best})`);
    }
    assert.ok(f.horses >= 0);
  }
  assert.ok(trainers >= 2, `${trainers} trainers`);
  assert.ok(nations.some((f) => f.horses > 5), 'and they have horses to show for it');
  for (const s of w.sites) assert.ok(s.herd >= 0 && s.herd <= herdCap(s) + 1e-9);
});

test('horses: an army takes horses from its nation\'s stock, for half of its men at most', () => {
  const { w, f, home } = quiet();
  // Raises an army out of a stock of that many horses: the horses it rides and those left in the stables.
  const raise = (stock, opts) => {
    f.horses = stock; home.garrison = 200;
    const r = raiseArmy(w, f.id, { from: home.id, ...opts }); if (!r.ok) return r;
    const out = { horses: w.armies.get(r.army).horses, left: f.horses }; w.armies.delete(r.army); return out;
  };
  assert.deepEqual(raise(0, { troops: 40 }), { horses: undefined, left: 0 }, 'a nation without horses raises men on foot');
  assert.deepEqual(raise(500, { troops: 40 }), { horses: 20, left: 480 }); f.horses = 500; assert.equal(mountsFor(f, 40), 20);
  const few = raise(7.9, { troops: 30 }); assert.equal(few.horses, 7, 'only whole horses, and only those it has'); assert.ok(Math.abs(few.left - 0.9) < 1e-9);
  assert.deepEqual(raise(500, { troops: 20, horses: 0 }), { horses: undefined, left: 500 });
  assert.deepEqual(raise(500, { troops: 20, horses: 4 }), { horses: 4, left: 496 });
  assert.match(raise(500, { troops: 20, horses: 11 }).reason, /at most 10/);
  assert.match(raise(500, { troops: 20, horses: -1 }).reason, /horses/);
});

test('horses: a mounted army hits harder where the ground lets it charge, and marches faster', () => {
  const foot = { troops: 100 }, half = { troops: 100, horses: 50 }, some = { troops: 100, horses: 20 };
  assert.equal(kitEffect(foot, GROUND.plains).attack, 1);
  const plains = kitEffect(half, GROUND.plains).attack, swamp = kitEffect(half, GROUND.swamp).attack, forest = kitEffect(half, GROUND.forest).attack;
  assert.ok(Math.abs(plains - (1 + 0.5 * HORSES.power)) < 1e-9, `${plains}`);
  assert.ok(plains > forest && forest > swamp && swamp > 1);
  assert.ok(kitEffect(some, GROUND.plains).attack > 1 && kitEffect(some, GROUND.plains).attack < plains);
  assert.equal(kitEffect(half, GROUND.plains).fear, 1, 'men are used to horses: they frighten nobody as elephants do');
  // Horses climb no walls: in a siege they count for nothing, while bulls and elephants still batter the gate.
  assert.equal(kitEffect(half, GROUND.plains, true).attack, 1);
  assert.equal(kitEffect({ troops: 100, horses: 50, kit: { bulls: 6 } }, GROUND.plains, true).attack, kitEffect({ troops: 100, kit: { bulls: 6 } }, GROUND.plains).attack);
  // With bulls as well, the charge is still capped.
  assert.ok(kitEffect({ troops: 100, horses: 50, kit: { elephants: 2, bulls: 6 } }, GROUND.plains).attack <= 1.4 + 1e-9);
  const f = { members: [{ id: 1, office: 'cavalry_general', rank: 'officer' }] };
  assert.equal(marchFactor(f, { ...foot, general: null }), 1);
  assert.ok(Math.abs(marchFactor(f, { ...half, general: null }) - (1 - HORSES.ride)) < 1e-9);
  assert.ok(marchFactor(f, { ...some, general: null }) < 1 && marchFactor(f, { ...some, general: null }) > 1 - HORSES.ride);
  assert.ok(Math.abs(marchFactor(f, { ...half, general: 1 }) - 0.7 * (1 - HORSES.ride)) < 1e-9, 'the General of Cavalry quickens it further');
});

test('horses: horses fall with the men, and those that come home go back to the stock', () => {
  const { w, f, home } = quiet(); f.horses = 100;
  const a = w.armies.get(raiseArmy(w, f.id, { from: home.id, troops: 60 }).army); assert.equal(a.horses, 30);
  a.troops = 30; wearKit(a, 60); assert.equal(a.horses, 15, 'half the men, half the horses');
  const stock = f.horses; assert.ok(disbandArmy(w, a.id).ok); assert.equal(f.horses, stock + 15);
  // An army that ends abroad takes its horses with it.
  const b = w.armies.get(raiseArmy(w, f.id, { from: home.id, troops: 60 }).army), abroad = w.sites.find((s) => s.owner !== f.id);
  b.site = abroad.id; const left = f.horses; disbandArmy(w, b.id); assert.equal(f.horses, left);
  // Leaving men in a garrison at home leaves their horses in the stables.
  home.garrison = 200; const c = w.armies.get(raiseArmy(w, f.id, { from: home.id, troops: 60 }).army), s0 = f.horses;
  assert.ok(send(w, f, { type: 'station_troops', army: c.id, amount: 30 }).ok); assert.equal(c.horses, 15); assert.equal(f.horses, s0 + 15);
});

test('horses: an army standing in its own land takes fresh horses', () => {
  const { w, f, home } = quiet();
  const a = w.armies.get(raiseArmy(w, f.id, { from: home.id, troops: 40 }).army); assert.equal(a.horses, undefined);
  assert.match(remountArmy(w, a.id).reason, /no horses/);
  f.horses = 12; let r = remountArmy(w, a.id); assert.ok(r.ok); assert.equal(r.horses, 12); assert.equal(a.horses, 12); assert.equal(f.horses, 0);
  f.horses = 50; r = remountArmy(w, a.id, 3); assert.equal(a.horses, 15); assert.equal(f.horses, 47);
  r = remountArmy(w, a.id); assert.equal(a.horses, 20, 'up to half the men'); assert.equal(f.horses, 42);
  assert.match(remountArmy(w, a.id).reason, /already/);
  a.site = w.sites.find((s) => s.owner !== f.id).id; a.horses = 0; assert.match(remountArmy(w, a.id).reason, /own/);
  // Over the network, by whoever commands it.
  a.site = home.id; assert.ok(send(w, f, { type: 'remount', army: a.id, amount: 5 }).ok); assert.equal(a.horses, 5);
  assert.ok(send(w, f, { type: 'raise_army', from: home.id, amount: 20, horses: 6 }).ok); assert.equal([...w.armies.values()].at(-1).horses, 6);
});

test('horses: a nation at war mounts its armies by itself', () => {
  const w = createWorld({ seed: 21, startFactions: 4, bots: 0 }); w.squads.clear();
  for (const f of w.factions.values()) { f.horses = 400; f.treasury = 5000; f.protectedUntil = 0; }
  const [a, b] = [...w.factions.values()]; declareWar(w, a.id, b.id);
  let mounted = 0, raised = 0;
  for (let d = 0; d < 400; d++) { step(w); for (const x of w.armies.values()) { raised++; if (x.horses > 0) mounted++; assert.ok(!(x.horses > x.troops * HORSES.most + 1), 'never more horses than half the men'); } }
  assert.ok(raised > 0 && mounted / raised > 0.8, `${mounted} of ${raised} army-days mounted`);
});

test('horses: saved and loaded with the world; an older save gets herds by its land and no horses', () => {
  const { w, f, home } = quiet(); f.horses = 33.5; home.herd = 17.25; home.pasture = 0.4;
  const a = w.armies.get(raiseArmy(w, f.id, { from: home.id, troops: 40 }).army);
  const back = deserialize(serialize(w));
  assert.equal(back.factions.get(f.id).horses, f.horses); assert.equal(back.sites[home.id].herd, 17.25); assert.equal(back.sites[home.id].pasture, 0.4); assert.equal(back.armies.get(a.id).horses, a.horses);
  const old = JSON.parse(serialize(w)); for (const s of old.world.sites) { delete s.herd; delete s.pasture; } for (const [, x] of old.world.factions.__map) delete x.horses;
  const up = deserialize(JSON.stringify(old));
  for (const s of up.sites) assert.equal(s.herd, Math.round(herdCap(s) * HORSES.start));
  for (const x of up.factions.values()) assert.equal(x.horses, 0);
});

test('horses: a nation sees its horses, its trainers and the herds of its land', () => {
  const { w, f, home } = quiet(); f.horses = 61.7; home.herd = 120.4; trainer(w, f, home);
  const a = w.armies.get(raiseArmy(w, f.id, { from: home.id, troops: 40 }).army);
  const realm = realmOf(w, f, rulerOf(f));
  assert.deepEqual(realm.horses, { stock: 41, stables: HORSES.stable * w.sites.filter((s) => s.owner === f.id).length, trainers: 1, most: HORSES.most });
  assert.equal(realm.armies.find((x) => x.id === a.id).horses, 20);
  const place = realm.places.find((p) => p.id === home.id); assert.equal(place.herd, 120); assert.equal(place.pasture, herdCap(home));
  assert.ok(realm.you.may.includes('remount'));
  // Anybody may be made a horse trainer, a player too: it is a job like any other.
  const m = addMember(w, f, { rank: 'member', site: home.id });
  assert.ok(send(w, f, { type: 'assign_job', member: m.id, job: 'horse_trainer' }).ok); assert.equal(m.job, 'horse_trainer');
});
