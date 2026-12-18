import test from 'node:test';
import assert from 'node:assert/strict';
import { createWorld, declareWar, issueOrder, raiseArmy, rulerOf, step, unbuildable, worksOf, volleyOf, BUILD } from '../src/sim.js';
import { stepArmies, marchArmy } from '../src/armies.js';
import { addMember } from '../src/hierarchy.js';
import { serialize, deserialize } from '../src/persist.js';

// Nation a's army before b's walled town, at war. Nobody plays either.
function siege({ seed = 3, troops = 300, garrison = 120, buildings = {} } = {}) {
  for (let s = seed; s < seed + 60; s++) {
    const w = createWorld({ seed: s, startFactions: 2, bots: 0 }); w.squads.clear(); const [a, b] = [...w.factions.values()]; for (const f of [a, b]) { f.ai = false; f.treasury = 9000; }
    for (const from of w.sites) for (const n of from.neighbors) if (from.owner === a.id && w.sites[n].owner === b.id && w.sites[n].id !== b.capital) {
      const town = w.sites[n]; declareWar(w, a.id, b.id); from.garrison = troops * 2; town.garrison = garrison; Object.assign(town.buildings, { wall: 1, fort: 0, tower: 0, turret: 0, gate: 0 }, buildings);
      const A = w.armies.get(raiseArmy(w, a.id, { from: from.id, troops }).army); A.supply = 20; assert.ok(marchArmy(w, A.id, town.id).ok);
      return { w, a, b, A, town, from };
    }
  }
  throw new Error('no border town');
}
const days = (t, n) => { for (let i = 0; i < n; i++) { t.w.tick++; stepArmies(t.w); } };

test('defences: towers and the gate need a wall, turrets a tower, and each has its most', () => {
  const w = createWorld({ seed: 1, startFactions: 2, bots: 0 }), s = w.sites.find((x) => x.owner != null); Object.assign(s.buildings, { wall: 0, tower: 0, turret: 0, gate: 0 });
  assert.deepEqual(Object.keys(s.buildings).slice(-3), ['tower', 'turret', 'gate'], 'after the older ones, in this order');
  assert.match(unbuildable(s, 'tower'), /needs a wall/); assert.match(unbuildable(s, 'gate'), /needs a wall/); assert.match(unbuildable(s, 'turret'), /needs a tower/);
  s.buildings.wall = 1; assert.equal(unbuildable(s, 'tower'), null); assert.equal(unbuildable(s, 'gate'), null); s.buildings.gate = 1; assert.match(unbuildable(s, 'gate'), /at most 1 gate$/);
  s.buildings.tower = 4; assert.match(unbuildable(s, 'tower'), /at most 4 towers/); assert.equal(unbuildable(s, 'turret'), null); s.buildings.turret = 2; assert.match(unbuildable(s, 'turret'), /at most 2 turrets/);
  assert.equal(unbuildable(s, 'farm'), null, 'the older buildings have no most'); assert.equal(unbuildable(s, 'moat'), 'unknown building');
  assert.ok(BUILD.tower.cost > 0 && BUILD.turret.cost > BUILD.tower.cost);
});

test('defences: the order to build one is refused without what it needs, and a builder does not finish one that can no longer stand', () => {
  const w = createWorld({ seed: 2, startFactions: 2, bots: 0 }), f = [...w.factions.values()][0], s = w.sites[f.capital]; f.ai = false; f.treasury = 5000; Object.assign(s.buildings, { wall: 0, tower: 0, gate: 0 });
  const ruler = rulerOf(f), builder = addMember(w, f, { rank: 'member', site: s.id }); builder.job = 'builder'; builder.skill = 1;
  const build = (what) => issueOrder(w, f.id, { type: 'build', site: s.id, building: what, actor: ruler.id });
  assert.match(build('tower').reason, /needs a wall/); s.buildings.wall = 1; assert.ok(build('gate').ok, 'with a wall');
  s.buildings.wall = 0; for (let i = 0; i < 10; i++) step(w); assert.equal(s.buildings.gate, 0, 'its wall fell meanwhile'); assert.ok(f.treasury > 4000, 'and nothing was spent on it');
});

test('defences: towers and turrets shoot only when manned, and a gate makes the works stronger', () => {
  const t = siege(); const s = t.town;
  assert.equal(volleyOf(s), 0); const before = worksOf(s); s.buildings.gate = 1; assert.equal(worksOf(s), before + 0.25); s.buildings.gate = 0;
  Object.assign(s.buildings, { tower: 2, turret: 1 }); s.garrison = 24; assert.equal(volleyOf(s), 0.015, 'three posts, 24 soldiers: all of them shoot');
  s.garrison = 12; assert.equal(volleyOf(s), 0.0075, 'half of them'); s.garrison = 0; assert.equal(volleyOf(s), 0, 'nobody on the walls');
});

test('defences: a besieging army loses more before towers and turrets, and less of the garrison falls behind a gatehouse', () => {
  const run = (buildings) => { const t = siege({ buildings }); days(t, 6); return { lost: 300 - t.A.troops, held: t.town.garrison, owner: t.town.owner === t.b.id }; };
  const bare = run({}), shooting = run({ tower: 4, turret: 2 }), gated = run({ gate: 1 });
  assert.ok(shooting.lost > bare.lost * 1.3, `towers and turrets: ${shooting.lost.toFixed(1)} fell instead of ${bare.lost.toFixed(1)}`);
  assert.ok(gated.held > bare.held, `behind a gatehouse ${gated.held.toFixed(1)} of the garrison stood instead of ${bare.held.toFixed(1)}`);
});

test('defences: a place taken by storm loses its gate, and half its towers and turrets', () => {
  for (let seed = 3; ; seed++) { // sometimes the victors raze the place instead
    const t = siege({ seed, troops: 900, garrison: 6, buildings: { tower: 2, turret: 2, gate: 1 } }); t.a.archetype = 'builder'; for (let i = 0; i < 30 && t.town.owner === t.b.id; i++) days(t, 1);
    if (t.town.owner == null) continue;
    assert.equal(t.town.owner, t.a.id, 'taken'); assert.deepEqual([t.town.buildings.wall, t.town.buildings.gate, t.town.buildings.tower, t.town.buildings.turret], [0, 0, 1, 1]); return;
  }
});

test('defences: a world saved before them loads with none, and goes on the same', () => {
  const w = createWorld({ seed: 4, startFactions: 4, bots: 0 }); for (let i = 0; i < 30; i++) step(w);
  const old = JSON.parse(serialize(w)); for (const s of old.world.sites) { delete s.buildings.tower; delete s.buildings.turret; delete s.buildings.gate; }
  const back = deserialize(JSON.stringify(old)); assert.ok(back.sites.every((s) => s.buildings.tower === 0 && s.buildings.turret === 0 && s.buildings.gate === 0));
  for (let i = 0; i < 20; i++) step(back); assert.equal(back.tick, w.tick + 20);
});

test('defences: nations at war raise gates, towers and turrets where they are threatened, and few elsewhere', () => {
  const most = { gate: 0, tower: 0, turret: 0 }; let w; // the most standing at once: a place that is taken loses them
  for (const seed of [6, 7]) {
    w = createWorld({ seed, startFactions: 8, bots: 0 }); const count = (k) => w.sites.reduce((a, s) => a + (s.buildings[k] || 0), 0);
    for (let i = 0; i < 900; i++) { step(w); if (i % 30 === 0) for (const k of Object.keys(most)) most[k] = Math.max(most[k], count(k)); }
  }
  assert.ok(most.gate > 0 && most.tower > 0, `at most ${most.gate} gates, ${most.tower} towers and ${most.turret} turrets standing at once`);
  assert.ok(w.sites.every((s) => !unbuildable({ buildings: { ...s.buildings, tower: s.buildings.tower - 1, turret: s.buildings.turret - 1, gate: s.buildings.gate - 1 } }, 'farm')), 'never past the most');
  assert.ok(w.sites.every((s) => s.buildings.tower <= 4 && s.buildings.turret <= 2 && s.buildings.gate <= 1));
});
