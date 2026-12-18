import test from 'node:test';
import assert from 'node:assert/strict';
import { createWorld, declareWar, issueOrder, raiseArmy, rulerOf, step, reindex } from '../src/sim.js';
import { stepArmies, marchArmy } from '../src/armies.js';
import { addMember, courtOf, memberOf } from '../src/hierarchy.js';
import { stepCities } from '../src/cities.js';
import { stepIntrigue } from '../src/intrigue.js';
import { stepSpies, agentsOf, intelOf, freshIntel, REPORT, FRESH, MOST_AGENTS, betray } from '../src/spies.js';
import { realmOf } from '../src/realm.js';
import { cleanOrder } from '../src/bridge.js';
import { serialize, deserialize } from '../src/persist.js';

// Two nations side by side at peace, nobody playing either, and somebody of a fit to be sent.
function pair({ seed = 1 } = {}) {
  for (let s = seed; s < seed + 80; s++) {
    const w = createWorld({ seed: s, startFactions: 2, bots: 0 }); w.squads.clear(); const [a, b] = [...w.factions.values()];
    for (const f of w.factions.values()) { f.ai = false; f.treasury = 9000; f.protectedUntil = 0; }
    for (const from of w.sites) for (const id of from.neighbors) if (from.owner === a.id && w.sites[id].owner === b.id && id !== b.capital) {
      stepCities(w); const m = addMember(w, a, { rank: 'member', site: a.capital, loyalty: 80, name: 'Ren Ashgrave' }); m.skill = 0.8;
      return { w, a, b, m, from, to: w.sites[id] };
    }
  }
  throw new Error('no neighbours');
}
const send = (w, f, o, by = rulerOf(f)) => issueOrder(w, f.id, { ...cleanOrder(o), actor: by.id }); // as it comes over the network
const sent = (t) => { const r = send(t.w, t.a, { type: 'send_spy', faction: t.b.id, member: t.m.id }); assert.ok(r.ok, r.reason); return memberOf(t.b, r.agent); };
const days = (w, k) => { for (let i = 0; i < k; i++) { w.tick++; stepCities(w); stepSpies(w); } };

test('spies: one of your own goes over as a recruit under their own name, and nobody there can tell', () => {
  const t = pair(), { w, a, b, m } = t, x = sent(t);
  assert.ok(!memberOf(a, m.id), 'gone from home'); assert.equal(x.name, 'Ren Ashgrave'); assert.equal(x.rank, 'recruit'); assert.equal(x.skill, 0.8); assert.deepEqual(x.cover, { for: a.id });
  assert.deepEqual(agentsOf(a).map((y) => [y.id, y.in, y.member.id]), [[x.id, b.id, m.id]]);
  assert.ok(!JSON.stringify(courtOf(w, b)).includes('cover'), 'their court shows nothing'); assert.ok(!JSON.stringify(realmOf(w, b, rulerOf(b))).includes(`"for":${a.id}`), 'nor their realm');
  const mine = realmOf(w, a, rulerOf(a)).agents[0]; assert.deepEqual([mine.name, mine.in, mine.rank, mine.reports], ['Ren Ashgrave', b.id, 'recruit', 0]);
  assert.ok(!w.events.some((e) => JSON.stringify(e).includes('Ren Ashgrave')), 'no news of it');
});

test('spies: who may be sent, and how many', () => {
  const t = pair(), { w, a, b } = t, try_ = (m, by) => send(w, a, { type: 'send_spy', faction: b.id, member: m.id }, by);
  assert.match(try_(rulerOf(a)).reason, /lower station/); const p = addMember(w, a, { rank: 'member', kind: 'player' }); assert.match(try_(p).reason, /decides for themselves/);
  const gov = addMember(w, a, { rank: 'governor' }); assert.match(try_(gov).reason, /lower station/); const j = addMember(w, a, { rank: 'member' }); j.jail = { until: w.tick + 9 }; assert.match(try_(j).reason, /locked up/);
  const keeper = addMember(w, a, { rank: 'member' }); assert.ok(send(w, a, { type: 'appoint_magistrate', site: t.from.id, member: keeper.id }).ok); assert.match(try_(keeper).reason, /keep a place/);
  assert.match(try_(t.m, addMember(w, a, { rank: 'member' })).reason, /office does not decide/);
  b.protectedUntil = w.tick + 10; assert.match(try_(t.m).reason, /under protection/); b.protectedUntil = 0;
  for (let i = 0; i < MOST_AGENTS; i++) assert.ok(try_(addMember(w, a, { rank: 'member' })).ok); assert.match(try_(t.m).reason, /at most 4/);
});

test('spies: they rise only as the nation they serve raises them, see more the higher they stand, and report home every so often', () => {
  const t = pair(), { w, a, b } = t, x = sent(t); x.site = t.to.id; const keeper = t.to.magistrate; keeper.skill = 0.3; keeper.loyalty = 0; b.archetype = 'builder';
  w.rng.chance = () => false; // nobody unmasks them in this test
  days(w, REPORT - 1); assert.equal(a.intel.length, 0); days(w, 1);
  const r = intelOf(a, t.to.id); assert.deepEqual([r.by, r.owner, r.garrison, r.day], ['Ren Ashgrave', b.id, Math.round(t.to.garrison), w.tick]); assert.deepEqual(Object.keys(r.works), ['wall', 'fort', 'tower', 'turret', 'gate']);
  assert.equal(r.magistrate.name, t.to.magistrate.name); assert.equal(a.intel.length, 1, 'a recruit sees the place they serve in'); assert.equal(agentsOf(a)[0].reports, 1);
  x.rank = 'officer'; days(w, REPORT); const near = t.to.neighbors.filter((n) => w.sites[n].owner === b.id); assert.equal(a.intel.length, 1 + near.length, 'an officer, the land round it');
  x.rank = 'governor'; days(w, REPORT); reindex(w); assert.equal(a.intel.length, w.sites.filter((s) => s.owner === b.id).length, 'a governor, all of it');
  const shown = realmOf(w, a, rulerOf(a)).intel.find((e) => e.site === t.to.id); assert.deepEqual([shown.name, shown.ownerName, shown.age], [t.to.name, b.name, 0]);
  x.rank = 'recruit'; x.site = b.capital; days(w, FRESH + REPORT); assert.ok(!freshIntel(w, a, t.to.id), 'an old report'); assert.ok(intelOf(a, t.to.id), 'kept all the same');
});

test('spies: the higher they stand and the better the magistrate, the sooner they are unmasked; then held, or put to death by a hard nation', () => {
  const life = (rank, skill) => { let sum = 0; for (let seed = 1; seed <= 12; seed++) { const t = pair({ seed }), { w, b } = t, x = sent(t); x.rank = rank; x.site = t.to.id; t.to.magistrate.skill = skill; t.to.magistrate.loyalty = 90; b.archetype = 'builder'; let k = 0; while (x.cover && memberOf(b, x.id) && k < 2000) { days(w, 1); k++; } sum += k; } return sum / 12; };
  const low = life('recruit', 0.3), high = life('governor', 0.3), watched = life('recruit', 0.8);
  assert.ok(high < low * 0.6, `a governor lasts ${high.toFixed(0)} days, a recruit ${low.toFixed(0)}`); assert.ok(watched < low, `under a good magistrate ${watched.toFixed(0)}`);
  const t = pair(), { w, a, b } = t, x = sent(t); b.archetype = 'builder'; w.rng.chance = () => true; days(w, 1);
  const m = memberOf(a, t.m.id); assert.ok(m, 'home'); assert.equal(m.jail.by, b.id, 'held by them'); assert.ok(w.events.some((e) => e.type === 'spy_caught' && e.a === b.id && e.text.includes('holds them')));
  assert.equal(agentsOf(a).length, 0); assert.ok(!memberOf(b, x.id)); assert.ok(b.grudge[a.id] > 1);
  const h = pair({ seed: 2 }); h.b.archetype = 'warmonger'; sent(h); h.w.rng.chance = () => true; days(h.w, 1); assert.ok(!memberOf(h.a, h.m.id), 'put to death'); assert.ok(h.w.events.some((e) => e.type === 'spy_caught' && e.text.includes('to death')));
});

test('spies: called home, they come back with what they learned', () => {
  const t = pair(), { w, a, b } = t, x = sent(t); x.skill = 0.95;
  assert.ok(send(w, a, { type: 'recall_spy', member: x.id }).ok); const m = memberOf(a, t.m.id); assert.deepEqual([m.skill, m.site, !!memberOf(b, x.id)], [0.95, a.capital, false]);
  assert.match(send(w, a, { type: 'recall_spy', member: x.id }).reason, /no such spy/);
});

test('spies: one posted in a besieged place opens its gate to their masters once, and a fresh report finds the weak works', () => {
  const run = ({ inside = false, report = false, bare = false } = {}) => {
    const t = pair({ seed: 4 }), { w, a, b } = t; if (!bare) Object.assign(t.to.buildings, { wall: 2, fort: 1, gate: 1 }); t.to.garrison = 150; t.from.garrison = 900;
    if (inside) { const x = sent(t); x.site = t.to.id; x.rank = 'member'; } if (report) a.intel.push({ site: t.to.id, day: w.tick, by: 'Ren Ashgrave', owner: b.id, garrison: 150, pop: 0, works: {}, magistrate: null });
    declareWar(w, a.id, b.id); const A = w.armies.get(raiseArmy(w, a.id, { from: t.from.id, troops: 400 }).army); A.supply = 20; marchArmy(w, A.id, t.to.id);
    let k = 0; while (t.to.garrison > 149.9 && k++ < 20) { w.tick++; stepArmies(w); } const first = A.troops; w.tick++; stepArmies(w); return { t, lost: 150 - t.to.garrison, first };
  };
  const plain = run(), known = run({ report: true }), opened = run({ inside: true });
  assert.ok(known.lost > plain.lost, `with a fresh report ${known.lost.toFixed(1)} fell, without ${plain.lost.toFixed(1)}`);
  assert.ok(opened.lost > known.lost, `with the gate opened ${opened.lost.toFixed(1)}`);
  const { t } = opened; assert.ok(t.w.events.some((e) => e.type === 'treachery' && e.site === t.to.id)); assert.ok(memberOf(t.a, t.m.id), 'home, their cover spent'); assert.equal(agentsOf(t.a).length, 0);
  assert.equal(betray(t.w, t.a, t.to), false, 'once');
  const bare = run({ inside: true, bare: true }); assert.equal(opened.first, bare.first, 'through the opened gate the walls cost the besiegers nothing that day');
});

test('spies: one who comes to rule the nation they serve rules it for their masters', () => {
  const t = pair(), { w, a, b } = t, x = sent(t); x.rank = 'ruler'; days(w, 1);
  assert.deepEqual(x.sway, { by: a.id, s: 1, how: 'controlled' }); assert.equal(x.cover, undefined); assert.equal(agentsOf(a).length, 0); assert.equal(a.spies[b.id], 1);
  declareWar(w, a.id, b.id); w.sites[b.capital].garrison = 300; x.rank = 'ruler'; for (const m of b.members) if (m !== x && m.rank === 'ruler') m.rank = 'officer';
  const r = raiseArmy(w, b.id, { from: b.capital, troops: 100 }); assert.ok(r.ok, r.reason); w.armies.get(r.army).general = x.id; w.rng.chance = () => true; // as when the ruler leads in person
  for (let i = 0; i < 5; i++) { w.tick++; stepIntrigue(w); } assert.equal(rulerOf(b), x, 'leading their army against their masters, they do not take it over to them'); assert.equal(w.armies.get(r.army).faction, b.id);
});

test('spies: nations at war send their able people now and then, and a world saved before them loads', () => {
  const w = createWorld({ seed: 7, startFactions: 6, bots: 0 }); for (let i = 0; i < 1200; i++) step(w);
  const abroad = [...w.factions.values()].flatMap((g) => g.members.filter((x) => x.cover)); assert.ok(abroad.length > 0, `${abroad.length} spies abroad`);
  assert.ok([...w.factions.values()].every((f) => f.agents.every((a) => w.factions.get(a.in)?.members.some((x) => x.id === a.id))), 'each one where their nation thinks');
  const old = JSON.parse(serialize(w)); for (const [, f] of old.world.factions.__map) { delete f.agents; delete f.intel; for (const x of f.members) delete x.cover; }
  const back = deserialize(JSON.stringify(old)); assert.ok([...back.factions.values()].every((f) => Array.isArray(f.agents) && Array.isArray(f.intel))); for (let i = 0; i < 30; i++) step(back);
});

test('spies: one unmasked while leading an army leaves it without a general; one who rules cannot be called home; a full court takes nobody back', () => {
  const t = pair({ seed: 3 }), { w, a, b } = t, x = sent(t); x.rank = 'officer'; b.archetype = 'builder';
  w.sites[b.capital].garrison = 200; const r = raiseArmy(w, b.id, { from: b.capital, troops: 60, general: x.id }); assert.ok(r.ok, r.reason); const A = w.armies.get(r.army); assert.equal(A.general, x.id);
  w.rng.chance = () => true; days(w, 1); assert.equal(A.general, null, 'their army has no general'); assert.ok(!memberOf(b, x.id));
  for (let i = 0; i < 30; i++) step(w);
  const u = pair({ seed: 5 }), y = sent(u); y.rank = 'ruler';
  assert.match(send(u.w, u.a, { type: 'recall_spy', member: y.id }).reason, /rule that nation/); assert.ok(memberOf(u.b, y.id), 'still there');
  const v = pair({ seed: 6 }), z = sent(v); while (v.a.members.length < 40) addMember(v.w, v.a, { rank: 'member' });
  assert.match(send(v.w, v.a, { type: 'recall_spy', member: z.id }).reason, /no room/);
  v.b.archetype = 'builder'; v.w.rng.chance = () => true; days(v.w, 1);
  assert.ok(!memberOf(v.b, z.id) && !memberOf(v.a, v.m.id), 'gone from both'); assert.ok(v.w.events.some((e) => e.type === 'spy_caught' && e.text.includes('drove them out')));
});
