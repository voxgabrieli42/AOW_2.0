import test from 'node:test';
import assert from 'node:assert/strict';
import { createWorld, declareWar, issueOrder, raiseArmy, rulerOf, step, atWar, capture, makePeace, reindex } from '../src/sim.js';
import { stepArmies, marchArmy } from '../src/armies.js';
import { addMember } from '../src/hierarchy.js';
import { stepCities, magistrateOf, holdOf, occupied, OCCUPIED, RISES } from '../src/cities.js';
import { realmOf } from '../src/realm.js';
import { cleanOrder } from '../src/bridge.js';
import { serialize, deserialize } from '../src/persist.js';

// Two nations side by side, at peace, nobody playing either: a's place `from` borders b's place `to`, which is not b's capital.
function neighbours({ seed = 1, n = 2 } = {}) {
  for (let s = seed; s < seed + 80; s++) {
    const w = createWorld({ seed: s, startFactions: n, bots: 0 }); w.squads.clear(); const [a, b] = [...w.factions.values()];
    for (const f of w.factions.values()) { f.ai = false; f.treasury = 9000; f.protectedUntil = 0; }
    for (const from of w.sites) for (const id of from.neighbors) if (from.owner === a.id && w.sites[id].owner === b.id && id !== b.capital) {
      stepCities(w); return { w, a, b, from, to: w.sites[id] };
    }
  }
  throw new Error('no neighbours');
}
const days = (w, k, fn = (x) => { x.tick++; stepArmies(x); stepCities(x); }) => { for (let i = 0; i < k; i++) fn(w); };
const send = (w, f, o, m = rulerOf(f)) => issueOrder(w, f.id, { ...cleanOrder(o), actor: m.id }); // as an order comes over the network

test('cities: every place a nation holds has a magistrate, a notable of the place unless its governor or somebody sent keeps it', () => {
  const t = neighbours(), { w, a } = t;
  assert.ok(w.sites.every((s) => (s.owner == null) === !s.magistrate), 'held places, and only those');
  const k = magistrateOf(w, t.from); assert.equal(k.member, null); assert.ok(k.name && k.skill >= 0.3 && k.skill <= 0.8 && k.loyalty >= 45 && k.loyalty <= 75);
  const gov = addMember(w, a, { rank: 'governor', site: t.from.id, loyalty: 80 }); assert.equal(magistrateOf(w, t.from).member, gov.id, 'the governor keeps their seat'); gov.rank = 'officer';
  const sent = addMember(w, a, { rank: 'member', site: a.capital, loyalty: 70 }), plain = addMember(w, a, { rank: 'member', site: a.capital });
  assert.match(send(w, a, { type: 'appoint_magistrate', site: t.from.id, member: sent.id }, plain).reason, /decides who keeps it/);
  assert.ok(send(w, a, { type: 'appoint_magistrate', site: t.from.id, member: sent.id }).ok); assert.equal(magistrateOf(w, t.from).name, sent.name); assert.equal(sent.site, t.from.id, 'they go there');
  const other = w.sites.find((s) => s.owner === a.id && s !== t.from); assert.match(send(w, a, { type: 'appoint_magistrate', site: other.id, member: sent.id }).reason, /keep another place/);
  assert.match(send(w, a, { type: 'appoint_magistrate', site: t.to.id, member: sent.id }).reason, /not one of your places/);
  sent.site = a.capital; stepCities(w); assert.equal(magistrateOf(w, t.from).member, null, 'gone: the notable keeps it again'); assert.equal(t.from.magistrate.member, undefined);
  assert.ok(send(w, a, { type: 'appoint_magistrate', site: t.from.id, member: sent.id }).ok); assert.ok(send(w, a, { type: 'dismiss_magistrate', site: t.from.id }).ok); assert.equal(magistrateOf(w, t.from).member, null);
  assert.match(send(w, a, { type: 'dismiss_magistrate', site: t.from.id }).reason, /notable keeps it/);
  const place = realmOf(w, a, rulerOf(a)).places.find((p) => p.id === t.from.id);
  assert.equal(place.magistrate.name, t.from.magistrate.name); assert.deepEqual(Object.keys(place.works), ['wall', 'fort', 'tower', 'turret', 'gate']); assert.equal(place.occupied, null);
  assert.ok(realmOf(w, a, rulerOf(a)).you.may.includes('appoint_magistrate'));
});

test('cities: a skilled magistrate holds a besieged place better', () => {
  const run = (skill) => {
    const t = neighbours({ seed: 5 }), { w, a, b } = t; declareWar(w, a.id, b.id); t.from.garrison = 900; t.to.garrison = 200; t.to.magistrate.skill = skill;
    const A = w.armies.get(raiseArmy(w, a.id, { from: t.from.id, troops: 400 }).army); A.supply = 20; marchArmy(w, A.id, t.to.id); days(w, 3); assert.equal(t.to.owner, b.id, 'still standing'); return t.to.garrison;
  };
  const poor = run(0.3), good = run(0.8); assert.ok(good > poor, `${good.toFixed(1)} of the garrison stood under a good one, ${poor.toFixed(1)} under a poor one`);
});

test('cities: a place taken by force must be held: short of troops it grows restless and rises, back to its nation while the war goes on', () => {
  const t = neighbours({ seed: 9 }), { w, a, b } = t; declareWar(w, a.id, b.id);
  capture(w, { garrison: 0 }, t.to, a, b, 0); t.to.pop = 400; reindex(w); // as the end of each day does assert.equal(t.to.owner, a.id); assert.equal(t.to.from, b.id); assert.ok(occupied(w, t.to)); assert.equal(t.to.magistrate, undefined, 'its magistrate is gone');
  stepCities(w); assert.ok(t.to.magistrate.loyalty <= 55, 'the new one serves less gladly'); assert.equal(holdOf(t.to), 16);
  const r = realmOf(w, a, rulerOf(a)).places.find((p) => p.id === t.to.id).occupied; assert.deepEqual([r.hold, r.from], [16, b.id]);
  t.to.garrison = 16; days(w, 30, stepCities); assert.equal(t.to.owner, a.id, 'held'); assert.ok(!t.to.unrest);
  t.to.garrison = 4; let k = 0; while (t.to.owner === a.id && k++ < 60) { w.tick++; stepCities(w); }
  assert.equal(t.to.owner, b.id, `it rose after ${k} days`); assert.ok(k >= RISES / 1.5, 'not at once'); assert.equal(t.to.conquered, undefined); assert.equal(t.to.unrest, undefined);
  assert.ok(w.events.some((e) => e.type === 'revolt' && e.site === t.to.id));
  capture(w, { garrison: 0 }, t.to, a, b, 0); t.to.garrison = 0; makePeace(w, a.id, b.id); while (t.to.owner === a.id) { w.tick++; stepCities(w); }
  assert.equal(t.to.owner, null, 'in peace it frees itself');
  capture(w, { garrison: 0 }, t.from, b, a, 0); t.from.garrison = 0; w.tick += OCCUPIED; stepCities(w); assert.equal(t.from.owner, b.id, 'held long enough, it is no longer occupied');
});

test('cities: troops of an army go into the garrison of a place of its own, or come out of it', () => {
  const t = neighbours(), { w, a } = t; t.from.garrison = 100; const A = w.armies.get(raiseArmy(w, a.id, { from: t.from.id, troops: 60 }).army);
  assert.deepEqual(send(w, a, { type: 'station_troops', army: A.id, amount: 30 }), { ok: true, troops: 30 }); assert.equal(A.troops, 30);
  assert.ok(send(w, a, { type: 'muster_troops', army: A.id, amount: 20 }).ok); assert.equal(A.troops, 50);
  assert.match(send(w, a, { type: 'station_troops', army: A.id, amount: 0 }).reason, /how many/); A.site = t.to.id; assert.match(send(w, a, { type: 'station_troops', army: A.id, amount: 5 }).reason, /place of your own/);
});

test('cities: marching into the land of a nation at peace is refused unless meant, and then it is war there, and its garrison fights', () => {
  const t = neighbours({ seed: 3 }), { w, a, b } = t; t.from.garrison = 600; t.to.garrison = 40;
  const A = w.armies.get(raiseArmy(w, a.id, { from: t.from.id, troops: 300 }).army), march = (force) => send(w, a, { type: 'march_army', army: A.id, to: t.to.id, ...(force ? { force: true } : {}) });
  const no = march(false); assert.equal(no.ok, false); assert.equal(no.code, 'crossing'); assert.deepEqual(no.lands, [b.id]); assert.match(no.reason, new RegExp(`land of ${b.name}: marching there is an act of war`)); assert.equal(A.cross, undefined);
  assert.ok(march(true).ok); assert.equal(A.cross, true); assert.ok(!atWar(w, a.id, b.id), 'not yet');
  let k = 0; while (A.site !== t.to.id && k++ < 20) days(w, 1);
  assert.ok(atWar(w, a.id, b.id), 'war'); assert.equal(w.wars.get([a.id, b.id].sort((x, y) => x - y).join('-'))?.reason ?? [...w.wars.values()][0].reason, 'trespass');
  assert.ok(w.events.some((e) => e.type === 'trespass' && e.a === a.id && e.b === b.id)); assert.equal(A.mission, 'siege'); assert.equal(A.cross, undefined);
  const g0 = t.to.garrison; days(w, 8); assert.ok(A.troops < 300 && (t.to.garrison < g0 || t.to.owner === a.id), 'they fight');
});

test('cities: allies pass freely, and the land of a protected nation is closed', () => {
  const t = neighbours({ seed: 3 }), { w, a, b } = t; t.from.garrison = 600; const A = w.armies.get(raiseArmy(w, a.id, { from: t.from.id, troops: 100 }).army);
  w.alliances.add([a.id, b.id].sort((x, y) => x - y).join('-')); assert.ok(marchArmy(w, A.id, t.to.id).ok, 'no question'); assert.equal(A.cross, undefined); days(w, 6); assert.ok(!atWar(w, a.id, b.id));
  w.alliances.clear(); A.site = t.from.id; A.path = []; b.protectedUntil = w.tick + 50; assert.equal(marchArmy(w, A.id, t.to.id, { cross: true }).reason, 'no passable route there');
});

test('cities: a world saved before them loads, and its places get magistrates on the first day', () => {
  const t = neighbours(); const old = JSON.parse(serialize(t.w)); for (const s of old.world.sites) { delete s.magistrate; delete s.from; }
  const w = deserialize(JSON.stringify(old)); step(w); assert.ok(w.sites.every((s) => (s.owner == null) === !s.magistrate));
});
