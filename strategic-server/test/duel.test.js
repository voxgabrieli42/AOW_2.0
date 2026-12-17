import test from 'node:test';
import assert from 'node:assert/strict';
import { createWorld, declareWar, issueOrder, raiseArmy, retreatArmy, rulerOf } from '../src/sim.js';
import { stepArmies } from '../src/armies.js';
import { addMember } from '../src/hierarchy.js';
import { stepCommanders } from '../src/units.js';
import { battleAt, casualties } from '../src/battle.js';
import { awayFrom, chances, DRUM, fervour, fightersOf, MARKS, might, MOST, PER_DAY, stepDuel } from '../src/duel.js';
import { realmOf, mayGive } from '../src/realm.js';
import { mapDocument } from '../src/mapapi.js';
import { Bridge, cleanOrder, PROTOCOL, proofFor } from '../src/bridge.js';
import { serialize, deserialize } from '../src/persist.js';

const day = (w) => { w.tick++; stepArmies(w); };
// Army A of nation a meets army B of nation b at A's border place, each under a general. Nobody plays either nation, and neither looks for a duel by itself.
function field({ seed = 1, sa = 0.6, sb = 0.6, terrain = 'plains', na = 400, nb = 400, kind = {}, fight = true } = {}) {
  for (let s = seed; s < seed + 80; s++) {
    const w = createWorld({ seed: s, startFactions: 2, bots: 0 }); w.squads.clear(); const [a, b] = [...w.factions.values()]; for (const f of [a, b]) { f.ai = false; f.treasury = 9000; f.archetype = 'builder'; }
    for (const from of w.sites) for (const n of from.neighbors) if (from.owner === a.id && w.sites[n].owner === b.id) {
      const target = w.sites[n]; declareWar(w, a.id, b.id); from.terrain = terrain; from.garrison = na * 2; target.garrison = nb * 2;
      const general = (f, skill, k) => Object.assign(addMember(w, f, { rank: 'marshal', site: f.capital, loyalty: 90, kind: k ?? 'npc' }), { skill, temper: 0.5 }), ga = general(a, sa, kind.a), gb = general(b, sb, kind.b);
      const A = w.armies.get(raiseArmy(w, a.id, { from: from.id, troops: na, general: ga.id }).army), B = w.armies.get(raiseArmy(w, b.id, { from: target.id, troops: nb, general: gb.id }).army); B.site = from.id; B.supply = 20;
      ga.skill = gb.skill = 0.6; day(w); const bt = battleAt(w, from.id); bt.duel = null; ga.skill = sa; gb.skill = sb; if (fight) while (bt.stage !== 'fight') day(w);
      return { w, a, b, A, B, ga, gb, bt, from, ia: bt.sides.findIndex((x) => x.faction === a.id), ib: bt.sides.findIndex((x) => x.faction === b.id) };
    }
  }
  throw new Error('no bordering nations found');
}
const order = (t, f, m, type, more = {}) => issueOrder(t.w, f.id, { type, army: (f === t.a ? t.A : t.B).id, actor: m.id, ...more });
const call = (t, more = {}) => order(t, t.a, t.ga, 'duel', more);
const accept = (t) => { t.gb.kind = 'player'; const r = call(t); assert.ok(r.ok, r.reason); assert.ok(order(t, t.b, t.gb, 'answer_duel', { on: true }).ok); t.gb.kind = 'npc'; return t.bt.duel; }; // whatever the odds
// A duel in the fight, both standing to the end unless told otherwise.
function started(o = {}, wills = ['stand', 'stand']) { const t = field(o); t.d = accept(t); assert.equal(t.d.answer, true, 'accepted'); t.d.wills = wills; return t; }
const only = (t) => { t.w.tick++; stepDuel(t.w, t.bt); }; // a day of the duel alone, without the armies' blows
const toEnd = (t) => { for (let i = 0; i < 5 && t.d.over == null; i++) only(t); assert.ok(t.d.over != null, 'it ends'); return t.d; };
// The same duel again and again from one moment, with other luck.
function many(n, o, set, read) { const t = started(o), text = serialize(t.w), out = []; for (let i = 0; i < n; i++) { const w = deserialize(text); w.rng.setState(i * 7919 + 1); const bt = battleAt(w, t.from.id), x = { w, bt, d: bt.duel, t }; set?.(x); for (let k = 0; k < 5 && bt.duel.over == null; k++) { w.tick++; stepDuel(w, bt); } out.push(read(x)); } return out; }
const share = (list, f) => list.filter(f).length / list.length;

test('a duel agreed in the parley: both armies stand and watch, the fight comes after it, and honour decides if the terms are kept', () => {
  const seen = { kept: 0, broken: 0, fought: 0, refused: 0 };
  for (let seed = 1; seed <= 24; seed++) {
    const t = field({ seed, sa: 0.75, sb: 0.7, fight: false }); t.ga.temper = t.gb.temper = 1; // neither of them leaves
    for (const f of [t.a, t.b]) f.archetype = seed % 2 ? 'builder' : 'opportunist';
    assert.equal(t.bt.stage, 'parley'); assert.equal(order(t, t.b, t.gb, 'duel', { army: t.A.id }).ok, false, 'not another nation\'s army'); assert.equal(call(t).ok, true); assert.match(call(t).reason, /already been offered/);
    assert.equal(t.bt.duel.answer, true, 'a general whom nobody plays answers at once'); const troops = [t.A.troops, t.B.troops];
    while (t.bt.stage !== 'duel') day(t.w); for (let i = 0; t.bt.stage === 'duel'; i++) { assert.ok(i <= MOST / PER_DAY, 'two days at most'); assert.deepEqual([t.A.troops, t.B.troops], troops, 'nobody else fights'); day(t.w); }
    const d = t.bt.duel; assert.equal(t.bt.stage, 'fight'); assert.equal(d.answer, 'fought'); assert.ok(d.over != null && d.exchange <= MOST); if (d.winner == null) { assert.equal(d.kept, undefined); continue; }
    seen.fought++; const beaten = d.loser === t.ga.id ? t.A : t.B; if (d.kept) { seen.kept++; assert.equal(beaten.mission, 'return', 'the loser\'s army withdraws'); } else { seen.broken++; assert.ok(t.w.events.some((e) => e.type === 'terms_broken')); }
  }
  assert.ok(seen.fought >= 10 && seen.kept > 0 && seen.broken > 0, JSON.stringify(seen));
});

test('the meter says what really comes of it, and looking at it changes nothing', () => {
  for (const [sa, sb] of [[0.6, 0.6], [0.5, 0.69], [0.8, 0.45]]) {
    const said = chances(sa - sb, [MARKS, MARKS], true), list = many(2500, { sa, sb }, null, ({ d, t }) => { let m = MARKS; d.blows.forEach((x, n) => { if (n < DRUM && x[0] === 1) m -= x[1]; }); return { win: d.winner === t.ga.id, lose: d.winner === t.gb.id, stand: m > 0 }; });
    for (const k of ['win', 'lose', 'stand']) assert.ok(Math.abs(said[k] - share(list, (x) => x[k])) < 0.035, `${sa} against ${sb}: ${k} said ${said[k].toFixed(3)}, came to ${share(list, (x) => x[k]).toFixed(3)}`);
  }
  for (const marks of [[2, 2], [4, 2], [3, 4]]) for (const d of [-0.9, 0, 0.4]) { const c = chances(d, marks, false); assert.ok(c.win >= 0 && c.lose >= 0 && c.win + c.lose <= 1 + 1e-12 && c.stand >= 0 && c.stand <= 1, JSON.stringify(c)); const r = chances(-d, [marks[1], marks[0]], false); assert.ok(Math.abs(r.win - c.lose) < 1e-12, 'the same seen from the other side'); }
  const t = started(), luck = t.w.rng.getState(), look = () => { mapDocument(t.w); realmOf(t.w, t.a, t.ga); realmOf(t.w, t.b, rulerOf(t.b)); }; look(); const before = serialize(t.w); for (let i = 0; i < 3; i++) look(); // the first look makes the armies' units, always the same ones
  assert.equal(serialize(t.w), before); assert.equal(t.w.rng.getState(), luck);
});

test('they charge on open ground until one is thrown, and go on on foot; no horses in a forest', () => {
  const t = started(); assert.equal(t.d.mounted, true); only(t); const [first] = t.d.blows; assert.deepEqual([first.length, first[1]], [2, 1], 'the charge has no choices, and costs one mark'); assert.equal(t.d.thrown, 1 - first[0]); assert.equal(t.d.mounted, false);
  const thrown = many(1500, { sa: 0.9, sb: 0.4 }, null, ({ d }) => d.thrown === 0); assert.ok(share(thrown, Boolean) > 0.2 && share(thrown, Boolean) < 0.5, 'also a much better rider may be thrown');
  assert.equal(started({ terrain: 'forest' }).d.mounted, false);
});

test('who fights a duel is away from the troops, and nobody else strikes at them', () => {
  const t = started({ na: 2000, nb: 2000 }); assert.ok(awayFrom(t.bt, t.A, t.ga.id) && awayFrom(t.bt, t.B, t.gb.id)); t.d.wills = ['stand', 'stand'];
  const wounds = (id) => t.bt.fallen.find((x) => x.id === id)?.wounds.length ?? 0, w0 = [wounds(t.ga.id), wounds(t.gb.id)]; day(t.w); if (t.d.over == null) assert.deepEqual([wounds(t.ga.id), wounds(t.gb.id)], w0);
  // the same day with and without the general among them: his army strikes harder with him
  const blow = (away) => { const x = field({ sa: 0.95, sb: 0.5 }); if (away) x.bt.sides[x.ia].out = [x.ga.id]; const n = x.B.troops; day(x.w); return n - x.B.troops; }; assert.ok(blow(false) > blow(true) * 1.2, `${blow(false)} and ${blow(true)}`);
});

test('refusing: shame before an equal, none before somebody far better, of a lower station, or of a nation without honour; and nobody asks the same one twice', () => {
  const refuse = (o, set) => { const t = field(o); t.gb.kind = 'player'; set?.(t); const m = t.B.morale; assert.ok(call(t).ok); assert.equal(t.bt.duel.answer, null, 'a player answers for themselves'); t.told = realmOf(t.w, t.b, t.gb).battles[0].room; assert.equal(t.told.called, true); assert.equal(t.w.events.filter((e) => e.type === 'challenge').length, 1, 'and hears of it'); assert.ok(order(t, t.b, t.gb, 'answer_duel', { on: false }).ok); assert.equal(t.bt.duel.end, 'refused'); return { t, lost: m - t.B.morale }; };
  const equal = refuse(); assert.equal(equal.lost, 4); assert.equal(equal.t.told.shame, true); assert.equal(refuse({ sa: 0.95, sb: 0.4 }).t.told.shame, false); assert.equal(refuse({ sa: 0.95, sb: 0.4 }).lost, 0); assert.equal(refuse({}, (t) => { t.a.faithless = t.w.tick + 5; }).lost, 0); assert.equal(refuse({}, (t) => { t.gb.rank = 'ruler'; }).lost, 0, 'a ruler may always refuse');
  const { t } = refuse(); assert.match(call(t).reason, /wait a day/); t.w.tick += 2; assert.match(call(t).reason, /refused you already/); assert.match(order(t, t.b, t.gb, 'answer_duel', { on: true }).reason, /nobody has challenged/);
  const soldier = Object.assign(addMember(t.w, t.a, { rank: 'member', site: t.a.capital, kind: 'player' }), { skill: 0.6 }); assert.ok(issueOrder(t.w, t.a.id, { type: 'serve_unit', army: t.A.id, actor: soldier.id }).ok); const m = t.B.morale; assert.ok(order(t, t.a, soldier, 'duel').ok); assert.ok(order(t, t.b, t.gb, 'answer_duel', { on: false }).ok); assert.equal(t.B.morale, m, 'a general may refuse a soldier');
});

test('a general whom nobody plays weighs the odds before accepting, and the bold accept worse ones', () => {
  const took = (sa, sb, temper) => { const t = field({ sa, sb }); t.gb.temper = temper; call(t); return t.bt.duel.answer === true; };
  assert.ok(took(0.6, 0.6, 0.1)); assert.ok(!took(0.8, 0.5, 0.1)); assert.ok(took(0.8, 0.5, 1)); assert.ok(!took(1, 0.2, 1));
});

test('no answer: no shame for a player who is away, as a refusal for one who is there', () => {
  for (const [online, lost] of [[false, 0], [true, 4]]) { const t = field(); t.gb.kind = 'player'; (t.w.accounts ||= new Map()).set('x', { uid: 'x', name: 'x', online, faction: t.b.id, member: t.gb.id }); call(t); const m = t.B.morale; for (let i = 0; i < 2; i++) only(t); assert.equal(t.bt.duel.end, online ? 'refused' : 'unanswered'); assert.equal(m - t.B.morale, lost); }
});

test('who serves in an army needs the leave of its general', () => {
  const t = field({ sa: 0.7, sb: 0.7 }), man = Object.assign(addMember(t.w, t.a, { rank: 'member', site: t.a.capital, kind: 'player' }), { skill: 0.2 }); assert.match(order(t, t.a, man, 'duel').reason, /do not command/);
  assert.ok(issueOrder(t.w, t.a.id, { type: 'serve_unit', army: t.A.id, actor: man.id }).ok); assert.ok(mayGive(t.w, t.a, man).includes('duel')); assert.match(order(t, t.a, man, 'duel').reason, /does not give you leave.*too strong/);
  const told = realmOf(t.w, t.a, man).battles[0].room.theirs[0].odds.find((x) => x.id === man.id); assert.match(told.leave, /too strong/); man.skill = 0.7; assert.equal(realmOf(t.w, t.a, man).battles[0].room.theirs[0].odds.find((x) => x.id === man.id).leave, null);
  t.ga.kind = 'player'; assert.match(order(t, t.a, man, 'duel').reason, /ask them for leave/); assert.ok(order(t, t.a, t.ga, 'duel_leave', { on: false }).ok); assert.match(order(t, t.a, man, 'duel').reason, /forbidden/);
  assert.ok(order(t, t.a, t.ga, 'duel_leave', { on: true }).ok); assert.ok(order(t, t.a, man, 'duel').ok); assert.equal(t.bt.duel.from, man.id); assert.match(order(t, t.a, t.ga, 'duel_plan', { order: 'p' }).reason, t.bt.duel.answer === true ? /one who fights/ : /no duel/);
});

test('leaving before the drum falls silent, or as the stronger, is a disgrace: out of the battle, and both armies saw it', () => {
  const t = started({ sa: 0.5, sb: 0.7 }); assert.equal(t.d.weaker, 0); assert.equal(order(t, t.a, t.ga, 'duel_withdraw').honour, false); const m = [t.A.morale, t.B.morale]; only(t);
  assert.equal(t.d.end, 'fled'); assert.equal(t.d.winner, t.gb.id); assert.deepEqual([t.A.morale - m[0], t.B.morale - m[1]], [-8, 4]); assert.ok(awayFrom(t.bt, t.A, t.ga.id)); assert.equal(fightersOf(t.w, t.bt, t.ia).length, 0); assert.equal(fervour(t.w, t.bt, t.A), 1);
  assert.match(call(t).reason, /wait a day/); t.w.tick += 2; assert.match(call(t).reason, /cannot fight a duel here now/); assert.match(order(t, t.a, t.ga, 'war_cry').reason, /left the field/); assert.ok(t.w.events.some((e) => e.type === 'duel' && /fled from single combat/.test(e.text)));
  for (let seed = 1; seed < 60; seed++) { const x = started({ sa: 0.7, sb: 0.5 }); x.w.rng.setState(seed); only(x); if (x.d.over != null) continue; x.d.exchange = DRUM; assert.equal(order(x, x.a, x.ga, 'duel_withdraw').honour, false, 'the stronger has no excuse'); only(x); assert.equal(x.d.end, 'fled'); return; }
  assert.fail('no duel went on to a second day');
});

test('the weaker who outlasts the drum leaves with honour, and the troops fight better for three days', () => {
  const list = many(600, { sa: 0.5, sb: 0.7 }, ({ d }) => { d.wills = ['honour', 'stand']; d.plans = ['g', null]; }, ({ w, bt, d, t }) => ({ end: d.end, n: d.exchange, out: bt.sides[t.ia].out, heart: bt.sides[t.ia].heart - w.tick, up: w.armies.get(t.A.id).morale - t.A.morale, hot: fervour(w, bt, w.armies.get(t.A.id)), away: awayFrom(bt, w.armies.get(t.A.id), t.ga.id) })), left = list.filter((x) => x.end === 'honour');
  assert.ok(left.length > 200, `${left.length} left with honour`); for (const x of left) { assert.ok(x.n >= DRUM); assert.equal(x.out, undefined); assert.equal(x.heart, 3); assert.equal(x.up, 5); assert.equal(x.hot, 1.1); assert.equal(x.away, false, 'and leads them again'); }
});

test('night ends it: ten exchanges, and neither has yielded', () => {
  const list = many(400, {}, ({ d }) => { d.plans = ['g', 'g']; }, ({ d, bt }) => ({ end: d.end, n: d.exchange, out: bt.sides.flatMap((s) => s.out ?? []) })), night = list.filter((x) => x.end === 'night'); assert.ok(night.length > 100); for (const x of night) { assert.equal(x.n, MOST); assert.deepEqual(x.out, []); } for (const x of list) assert.ok(x.n <= MOST);
});

test('a fall: what both armies feel, and what becomes of the fallen by the winner\'s will; a player or a ruler is never killed', () => {
  const felled = (method, set) => many(500, { sa: 0.95, sb: 0.4 }, (x) => { x.d.mercies[0] = method; set?.(x); }, ({ w, bt, d, t }) => ({ d, win: d.winner === t.ga.id, m: w.factions.get(t.b.id).members.find((x) => x.id === t.gb.id), general: w.armies.get(t.B.id).general, r: bt.fallen.find((x) => x.id === t.gb.id), dm: [w.armies.get(t.A.id).morale - t.A.morale, w.armies.get(t.B.id).morale - t.B.morale], tick: w.tick, by: t.a.id })).filter((x) => x.win);
  const spare = felled('spare'), take = felled('take'), kill = felled('kill'); for (const list of [spare, take, kill]) assert.ok(list.length > 300);
  for (const x of spare) { assert.deepEqual(x.dm, [6, -10]); assert.ok(['killed', 'maimed'].includes(x.d.fate)); if (x.d.fate === 'maimed') { assert.equal(x.m.hurt, x.tick + 120); assert.equal(x.r.state, 'maimed'); } } assert.ok(Math.abs(share(spare, (x) => x.d.fate === 'killed') - 0.35) < 0.07, 'some blows kill whatever the will');
  for (const x of take) if (x.d.fate === 'taken') { assert.equal(x.m.jail.by, x.by); assert.equal(x.general, null); } else assert.equal(x.d.fate, 'killed'); assert.ok(take.some((x) => x.d.fate === 'taken'));
  for (const x of kill) { assert.equal(x.d.fate, 'killed'); assert.equal(x.m, undefined); assert.equal(x.general, null); assert.equal(x.r.state, 'dead'); }
  for (const who of [{ kind: 'player' }, { rank: 'ruler' }]) for (const x of felled('kill', ({ w, t }) => Object.assign(w.factions.get(t.b.id).members.find((m) => m.id === t.gb.id), who))) { assert.equal(x.d.fate, 'maimed'); assert.ok(x.m && !x.m.jail); }
});

test('an old wound: one mark less in the next duel, and one wound less to endure in battle', () => {
  const t = field(); t.gb.hurt = t.w.tick + 50; assert.equal(realmOf(t.w, t.a, t.ga).battles[0].room.theirs[0].marks, MARKS - 1); assert.deepEqual(accept(t).full, [MARKS, MARKS - 1]);
  const wounds = (hurt) => { let n = 0; for (let seed = 1; seed <= 12; seed++) { const x = field({ seed }); if (hurt) x.gb.hurt = x.w.tick + 99; while (x.b.members.includes(x.gb)) casualties(x.w, x.bt, x.B, 200, x.A); n += x.bt.fallen.find((y) => y.id === x.gb.id).wounds.length; } return n / 12; };
  assert.ok(wounds(false) > wounds(true) + 0.7, `${wounds(false)} wounds before falling, and ${wounds(true)} with an old one`);
});

test('breaking into a duel takes a deliberate order, and is the worst disgrace', () => {
  const t = started(); assert.match(order(t, t.b, t.gb, 'duel_strike').reason, /worst disgrace/); const m = [t.A.morale, t.B.morale], c = t.b.cohesion; assert.ok(order(t, t.b, t.gb, 'duel_strike', { force: true }).ok); only(t);
  assert.equal(t.d.end, 'broken in'); assert.equal(t.d.winner, undefined, 'nobody\'s victory'); assert.equal(t.B.morale, m[1] - 25); assert.equal(t.A.morale, m[0] + 10); assert.equal(t.b.cohesion, c - 8); assert.equal(t.b.faithless, t.w.tick + 60); assert.ok(t.w.events.some((e) => e.type === 'duel_foul'));
  assert.equal(realmOf(t.w, t.b, t.gb).nation.faithless, t.b.faithless); t.w.tick += 3; t.ga.temper = 1; assert.ok(order(t, t.b, t.gb, 'duel').ok); assert.equal(t.bt.duel.answer, false, 'nobody takes their word any more'); assert.equal(t.bt.duels.length, 1);
});

test('a plan is for the one who fights and is nobody else\'s to see; a cheer helps once', () => {
  const t = started(); assert.match(order(t, t.a, t.ga, 'duel_plan', { order: 'xyz' }).reason, /p \(press\)/); assert.equal(order(t, t.a, t.ga, 'duel_plan', { as: 'now' }).ok, false); assert.equal(order(t, t.a, t.ga, 'duel_plan', { method: 'eat' }).ok, false);
  assert.ok(issueOrder(t.w, t.a.id, { type: 'duel_plan', order: 'pg', actor: t.ga.id }).ok, 'without naming the army'); assert.equal(t.d.plans[0], 'pg'); assert.ok(order(t, t.a, t.ga, 'duel_plan', { order: 'temper' }).ok); assert.equal(t.d.plans[0], null);
  assert.ok(order(t, t.a, t.ga, 'duel_plan', { order: 'pgfpg', as: 'honour', method: 'spare' }).ok); assert.deepEqual(realmOf(t.w, t.a, t.ga).battles[0].room.plan, { order: 'pgfpg', as: 'honour', method: 'spare', honour: false });
  const others = JSON.stringify([mapDocument(t.w).battles, realmOf(t.w, t.b, t.gb).battles]); assert.ok(!others.includes('pgfpg')); only(t); const own = t.d.by === t.ia ? 2 : 3; t.d.blows.slice(1).forEach((x, n) => assert.equal(x[own], 'pgfpg'[n + 1], 'slot by slot; the first was the charge'));
  const s = started(); t.ga.kind = 'npc'; s.d.marks = [1, 3]; only(s); if (s.d.over == null) assert.equal(s.d.cheers[0], 0, 'where no player commands, the troops cheer by themselves');
  const u = started(); assert.match(order(u, u.a, u.ga, 'duel_cheer').reason, /hands full/); const r = rulerOf(u.a); assert.ok(issueOrder(u.w, u.a.id, { type: 'duel_cheer', army: u.A.id, actor: r.id }).ok); assert.match(issueOrder(u.w, u.a.id, { type: 'duel_cheer', army: u.A.id, actor: r.id }).reason, /already/);
});

test('who does the same three times running is read, by the better fighters sooner', () => {
  const won = (plan, skill) => { const list = many(1200, { sa: 0.6, sb: skill, terrain: 'forest' }, ({ d }) => { d.plans = [plan, null]; }, ({ d, t }) => ({ win: d.winner === t.ga.id, lose: d.winner === t.gb.id, f: d.blows.slice(3).filter((x) => x[3] === 'f').length, n: d.blows.slice(3).length })); return { win: share(list, (x) => x.win), feints: list.reduce((a, x) => a + x.f, 0) / list.reduce((a, x) => a + x.n, 0) }; };
  const dull = won('g', 0.2), sharp = won('g', 0.9); assert.ok(dull.feints > 0.3 && sharp.feints > dull.feints + 0.25, `${dull.feints} and ${sharp.feints}`); assert.ok(won('ggp', 0.9).feints < sharp.feints - 0.25, 'and not who varies');
});

test('the battle ends round them, or an army leaves: the duel is broken off, with no winner', () => {
  const t = started(); retreatArmy(t.w, t.B.id); day(t.w); assert.equal(t.d.end, 'broken off'); assert.equal(t.d.winner, undefined); assert.ok(!awayFrom(t.bt, t.A, t.ga.id));
  const u = started(); u.gb.jail = { until: u.w.tick + 9, offence: 'test' }; only(u); assert.equal(u.d.end, 'broken off');
});

test('a world saved in the middle of a duel goes on the same, and duels of older saves are understood', () => {
  const t = started({}, ['honour', 'stand']); order(t, t.a, t.ga, 'duel_plan', { order: 'gpf' }); day(t.w); const copy = deserialize(serialize(t.w)); for (let i = 0; i < 6; i++) { day(t.w); day(copy); } assert.equal(serialize(copy), serialize(t.w)); assert.ok(t.d.over != null);
  const old = field({ fight: false }); old.bt.duel = { by: old.ia, from: old.ga.id, to: old.gb.id, answer: true, day: old.w.tick }; while (old.bt.stage !== 'fight') day(old.w); assert.equal(old.bt.duel.answer, 'fought'); assert.ok(old.bt.duel.exchange > 0);
  const mute = field(); mute.bt.duel = { by: mute.ia, from: mute.ga.id, to: mute.gb.id, answer: null, day: mute.w.tick - 2 }; day(mute.w); assert.equal(mute.bt.duel.end, 'unanswered', 'a challenge nobody answered does not bar the next one');
  const past = field(); past.bt.duel = { by: past.ib, from: past.gb.id, to: past.ga.id, answer: 'fought', day: past.w.tick - 4, winner: past.ga.id, loser: past.gb.id, fate: 'maimed', kept: false }; past.gb.temper = 1; const shown = mapDocument(past.w).battles[0].duel; assert.deepEqual(shown.names, [past.gb.name, past.ga.name]); assert.equal(shown.end, 'fall'); assert.ok(call(past).ok); assert.equal(past.bt.duels[0].winner, past.ga.id);
});

test('nobody slips out of a duel: to lead the troops away is to leave it, and a fighter gets no other post before it is over', () => {
  // a soldier who leaves the ranks, or is sent elsewhere
  const t = field({ kind: { a: 'player' } }), man = Object.assign(addMember(t.w, t.a, { rank: 'member', site: t.a.capital, kind: 'player' }), { skill: 0.5 }); assert.ok(order(t, t.a, man, 'serve_unit').ok); assert.ok(order(t, t.a, t.ga, 'duel_leave', { on: true }).ok);
  t.gb.temper = 1; assert.ok(order(t, t.a, man, 'duel', { target: t.gb.id }).ok); assert.equal(t.bt.duel.answer, true); const unit = t.A.units.find((u) => u.men?.includes(man.id)), busy = 'not in the middle of a duel';
  for (const [who, type, more] of [[man, 'serve_unit', { on: false }], [man, 'serve_unit', {}], [t.ga, 'lead_unit', { unit: t.A.units[0].id, member: man.id }], [t.ga, 'detach_unit', { unit: unit.id }], [rulerOf(t.a), 'expel', { member: man.id }], [rulerOf(t.a), 'jail', { member: man.id }]]) assert.equal(order(t, t.a, who, type, more).reason, busy, type);
  const other = t.A.units.find((u) => u !== unit && u.leader.member == null), led = Object.assign(addMember(t.w, t.a, { rank: 'officer', site: t.a.capital }), { skill: 0.5 }); other.leader = { ...other.leader, member: led.id }; assert.ok(order(t, t.a, t.ga, 'merge_units', { unit: unit.id, with: other.id }).ok, 'units of people who fight no duel still join');
  // their army led away: a flight before the drum falls silent, and no disgrace for the weaker after it
  for (const [type, more] of [['retreat_army', {}], ['march_army', (x) => ({ to: x.from.neighbors.find((n) => x.w.sites[n].owner === x.a.id) ?? x.from.neighbors[0] })], ['disband_army', {}]]) for (const late of [false, true]) {
    const x = started({ sa: 0.45, sb: 0.7 }, ['stand', 'stand']), was = x.B.morale; assert.equal(x.d.weaker, 0); if (late) x.d.exchange = DRUM; assert.ok(order(x, x.a, x.ga, type, typeof more === 'function' ? more(x) : more).ok, type);
    assert.equal(x.d.end, late ? 'honour' : 'fled', type); assert.equal(!!x.bt.sides[x.ia].out?.includes(x.ga.id), !late); assert.equal(x.B.morale, late ? was : Math.min(100, was + 4)); day(x.w);
  }
  // and to break in, as the client and the console send it
  const z = started({}, ['stand', 'stand']), send = (o) => issueOrder(z.w, z.a.id, { ...cleanOrder(o), actor: z.ga.id }); assert.match(send({ type: 'duel_strike' }).reason, /the worst disgrace/); assert.equal(z.d.strike, undefined); assert.ok(send({ type: 'duel_strike', force: true }).ok); day(z.w); assert.equal(z.d.end, 'broken in');
  const no = started(); assert.equal(order(no, no.a, no.ga, 'march_army', { to: no.from.id }).ok, false); assert.equal(no.d.over, undefined, 'an order that is refused ends nothing');
  // another commander takes over when it is over
  const c = started({}, ['stand', 'stand']), chief = Object.assign(addMember(c.w, c.a, { rank: 'marshal', site: c.a.capital }), { skill: 0.9 }); c.A.incoming = { member: chief.id, at: c.w.tick }; stepCommanders(c.w); assert.equal(c.A.general, c.ga.id); assert.ok(c.A.incoming); while (c.d.over == null) day(c.w); stepCommanders(c.w); assert.equal(c.A.general, chief.id); assert.equal(c.A.incoming, undefined);
  // whoever leaves their nation
  const l = field(), me = Object.assign(addMember(l.w, l.a, { rank: 'member', site: l.a.capital, kind: 'player' }), { skill: 0.5 }), sent = []; l.w.accounts = new Map([['kmp:Ana', { uid: 'kmp:Ana', name: 'Ana', online: true, faction: l.a.id, member: me.id }]]); order(l, l.a, me, 'serve_unit'); l.ga.kind = 'player'; order(l, l.a, l.ga, 'duel_leave', { on: true }); l.gb.temper = 1; assert.ok(order(l, l.a, me, 'duel', { target: l.gb.id }).ok);
  const bridge = new Bridge({ getWorld: () => l.w, key: 'ab'.repeat(32) }), s = bridge.connect({ send: (m) => sent.push(m), close: () => {} }); bridge.receive(s, { t: 'auth', v: PROTOCOL, id: 'g', proof: proofFor('ab'.repeat(32), sent[0].nonce, 'g') }); bridge.receive(s, { t: 'player_join', uid: 'kmp:Ana', name: 'Ana', x: 0, z: 0, id: 1 }); bridge.receive(s, { t: 'leave_faction', uid: 'kmp:Ana', id: 2 });
  assert.ok(!l.a.members.includes(me), JSON.stringify(sent.at(-1))); assert.equal(l.bt.duel.end, 'fled');
});

test('only a bold general meets somebody of a lower station, and nobody blames the others', () => {
  for (const [temper, met] of [[0.4, false], [0.9, true]]) {
    const t = field(), man = Object.assign(addMember(t.w, t.a, { rank: 'member', site: t.a.capital, kind: 'player' }), { skill: 0.6 }), was = t.B.morale; assert.ok(order(t, t.a, man, 'serve_unit').ok); order(t, t.a, t.ga, 'duel_leave', { on: true }); t.gb.temper = temper;
    assert.ok(order(t, t.a, man, 'duel', { target: t.gb.id }).ok); assert.equal(t.bt.duel.answer, met); assert.equal(t.B.morale, was); if (!met) assert.equal(t.bt.duel.end, 'refused');
  }
});

test('whoever leads a detachment is no equal of a general', () => {
  for (const [detached, morale] of [[false, 4], [true, 0]]) { const t = field({ kind: { b: 'player' } }); if (detached) t.A.detached = true; t.ga.rank = 'officer'; assert.ok(call(t).ok); const was = t.B.morale; assert.ok(order(t, t.b, t.gb, 'answer_duel', { on: false }).ok); assert.equal(was - t.B.morale, morale); }
});

test('generals whom nobody plays look for duels by themselves, and break in only now and then', () => {
  const n = { called: 0, fought: 0, foul: 0 }; for (let seed = 1; seed <= 40; seed++) { const t = field({ seed, na: 900, nb: 900, sa: 0.8, sb: 0.75 }); for (const f of [t.a, t.b]) { f.ai = true; f.archetype = 'warmonger'; } for (let i = 0; i < 8 && !t.bt.result; i++) { t.A.morale = t.B.morale = 80; t.A.troops = t.B.troops = 900; day(t.w); } const all = [...(t.bt.duels ?? []), t.bt.duel].filter(Boolean); n.called += all.length; n.fought += all.filter((d) => d.exchange != null || d.answer === 'fought').length; n.foul += all.filter((d) => d.end === 'broken in').length; for (const d of all) assert.ok(d.amid); }
  assert.ok(n.called > 20 && n.fought > 10 && n.foul < n.fought / 4, JSON.stringify(n));
});

test('orders as players send them: every word checked, and nothing made up breaks a battle', () => {
  const t = started(), odd = [undefined, null, 0, -1, 1e9, 1.5, '', 'p', 'constructor', 'toString', true, {}, []]; const { order: o, as, method } = cleanOrder({ type: 'duel_plan', order: 'pgfpg', as: 'stand', method: 'take', army: 1 }); assert.deepEqual([o, as, method], ['pgfpg', 'stand', 'take']);
  for (const type of ['duel', 'answer_duel', 'duel_plan', 'duel_withdraw', 'duel_cheer', 'duel_strike', 'duel_leave']) for (const v of odd) for (const k of ['army', 'member', 'target', 'order', 'as', 'method', 'on', 'force']) { const r = issueOrder(t.w, t.a.id, { ...cleanOrder({ type, army: t.A.id, [k]: v }), actor: t.ga.id }); assert.equal(typeof r.ok, 'boolean'); }
  assert.ok(!serialize(t.w).includes('NaN') && might(t.ga) > 0); for (let i = 0; i < 4; i++) day(t.w);
});
