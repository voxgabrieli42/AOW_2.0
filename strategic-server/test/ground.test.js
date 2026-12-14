import test from 'node:test';
import assert from 'node:assert/strict';
import { createWorld, declareWar, raiseArmy } from '../src/sim.js';
import { stepArmies } from '../src/armies.js';
import { kitEffect, CAUSES, showBattle } from '../src/battle.js';
import { GROUND, groundOf } from '../src/ground.js';

const day = (w) => { stepArmies(w); w.tick++; };
// Two nations at war, nobody playing; B's army comes to A's border place, whose ground is set.
function clash(seed0, terrain, kit = {}) {
  for (let seed = seed0; seed < seed0 + 60; seed++) {
    const w = createWorld({ seed, startFactions: 2, bots: 0 }); w.squads.clear();
    const [a, b] = [...w.factions.values()];
    for (const f of [a, b]) { f.ai = true; f.treasury = 9000; f.panicLaw = 'forgive'; }
    for (const from of w.sites) for (const n of from.neighbors) {
      const target = w.sites[n]; if (from.owner !== a.id || target.owner !== b.id) continue;
      declareWar(w, a.id, b.id); from.garrison = 400; target.garrison = 320; from.terrain = terrain;
      const A = w.armies.get(raiseArmy(w, a.id, { from: from.id, troops: 200, ...(kit.a ? { kit: kit.a } : {}) }).army);
      const B = w.armies.get(raiseArmy(w, b.id, { from: target.id, troops: 160, ...(kit.b ? { kit: kit.b } : {}) }).army);
      A.general = null; B.general = null; B.site = from.id; B.supply = 20;
      return { w, a, b, A, B, from };
    }
  }
  throw new Error('no bordering nations found');
}
function fought(t) {
  let bt = null; for (let i = 0; i < 80; i++) { day(t.w); bt ??= [...t.w.battles.values()][0] ?? null; if (bt?.result) break; }
  assert.ok(bt, 'a battle was fought'); return bt;
}
const sideOfFaction = (bt, fid) => bt.sides.find((s) => s.faction === fid);

test('on plains the ground changes nothing', () => {
  const army = { troops: 120, kit: { bulls: 6, dogs: 20, fire_arrows: 1 } };
  assert.deepEqual(kitEffect(army, GROUND.plains), kitEffect(army));
  assert.equal(groundOf({ terrain: 'nowhere' }), GROUND.plains); assert.equal(groundOf(null), GROUND.plains);
  for (const g of Object.values(GROUND)) for (const c of [...Object.keys(g.mix), ...Object.keys(g.lost)]) assert.ok(CAUSES.includes(c), c);
});

test('beasts are worth most on open ground, and least in a swamp', () => {
  const army = { troops: 150, kit: { bulls: 10 } }, at = (t) => kitEffect(army, GROUND[t]);
  for (const t of ['forest', 'hills', 'swamp', 'mountain', 'desert']) {
    assert.ok(at(t).attack < at('plains').attack, `${t}: attack`); assert.ok(at(t).fear < at('plains').fear, `${t}: fear`);
  }
  assert.ok(at('swamp').attack < at('forest').attack);
});

test('in a swamp the men who came drown; those who hold the place know its paths', () => {
  const t = clash(1, 'swamp'), bt = fought(t);
  assert.ok(sideOfFaction(bt, t.b.id).dead.drowned > 0, 'the strangers drowned');
  assert.equal(sideOfFaction(bt, t.a.id).dead.drowned, 0, 'the holders did not');
  assert.equal(showBattle(t.w, bt).ground, 'swamp');
  const p = clash(1, 'plains'), bp = fought(p);
  for (const s of bp.sides) assert.equal(s.dead.drowned, 0, 'nobody drowns on plains');
});

test('fire arrows burn more men in a forest', () => {
  const burnt = (terrain) => { const t = clash(1, terrain, { b: { fire_arrows: true } }), bt = fought(t), s = sideOfFaction(bt, t.a.id); return s.dead.fire / Math.max(1e-9, Object.values(s.dead).reduce((x, y) => x + y, 0)); };
  assert.ok(burnt('forest') > burnt('plains'));
});

test('the desert heat wears down the strangers, not those who hold the place', () => {
  const morale = (terrain) => { const { w, A, B } = clash(1, terrain); day(w); return [A.morale, B.morale]; };
  const [pa, pb] = morale('plains'), [da, db] = morale('desert');
  assert.equal(da, pa, 'the holders are used to it'); assert.equal(db, pb - 1, 'the strangers wilt');
});
