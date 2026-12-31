// Golden trace of what a player sees and does in a nation: realm.js realmOf for every kind of member, and the parts of bridge.js behind it
// (found, enlist, order, with its cleanOrder). A grown world is looked at every few days through the eyes of rulers, officers, recruits and
// prisoners; looking settles the armies' units, so the days after a look are compared too. Then players enter nations and give orders, most of
// them made up at random: wrong kinds, half ids, places that do not exist. Whatever a client may send, C# must answer as Node does.
import { writeFileSync } from 'node:fs';
import { load } from './common.mjs';
import { canon, dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step, sitesOf, issueOrder } = await load(spec, 'sim');
const { canServe } = await load(spec, 'empire');
const { realmOf, mayGive } = await load(spec, 'realm');
const { Bridge } = await load(spec, 'bridge');
const seed = 11, bots = 3, w = createWorld({ seed, bots });
const bridge = new Bridge({ getWorld: () => w, key: '00'.repeat(32) });

// ── looking ──
const seen = {}, count = (k, n) => { if (n) seen[k] = (seen[k] ?? 0) + 1; };
const look = (f, m) => {
  const r = realmOf(w, f, m);
  for (const k of ['battles', 'colonies', 'armies', 'proposals', 'messengers', 'abroad', 'bands', 'news']) count(k, r[k].length);
  for (const k of ['empire', 'plot']) count(k, r[k]);
  count('post', r.you.post); count('jailed', r.you.jailed); count('duel', r.battles.some((b) => b.duel)); count('fallen', r.battles.some((b) => b.fallen.length));
  count('result', r.battles.some((b) => b.result)); count('kit', r.armies.some((a) => a.kit)); count('coming', r.armies.some((a) => a.coming)); count('spied', r.abroad.some((g) => g.people?.length > 1));
  return { faction: f.id, member: m.id, hash: hash(canon(r)) };
};
const eyes = (f) => { // one of each: the ruler, offices, ranks, a prisoner, a plotter, a soldier
  const pick = new Map();
  for (const m of f.members) { const k = m.jail ? 'jailed' : m.office ?? m.rank; if (!pick.has(k)) pick.set(k, m); }
  for (const p of w.plots.values()) if (p.faction === f.id) { const m = f.members.find((x) => p.people.includes(x.id)); if (m) pick.set('plot', m); }
  return [...pick.values()];
};
const looks = [];
for (let i = 0; i < 110; i++) {
  const days = i < 12 ? 25 : 7; let last = w.seq;
  for (let d = 0; d < days; d++) { last = w.seq; step(w); }
  const day = hash(dayText(w, last)), realms = [];
  for (const f of w.factions.values()) if ((f.id + i) % 4 === 0) for (const m of eyes(f)) realms.push(look(f, m));
  looks.push({ days, day, realms });
}

// ── players ──
let state = 20261216; const rnd = () => { state = (state + 0x6d2b79f5) | 0; let t = Math.imul(state ^ (state >>> 15), 1 | state); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
const of = (list) => list[Math.floor(rnd() * list.length)];
const entries = [], answers = Object.create(null); // a type may be "__proto__"
const attempt = (entry, fn) => {
  entry = structuredClone(entry); let r;
  try { r = fn(); } catch (e) { if (!e.code) throw e; r = { error: e.code, message: e.message }; }
  entries.push({ ...entry, result: r ?? null }); return r;
};
const players = [];
const account = (uid, name) => { const a = { uid, name, faction: null, member: null, site: null, pos: null, online: true }; w.accounts ||= new Map(); w.accounts.set(uid, a); entries.push({ join: uid, name }); players.push(a); return a; };
const on = (v, lo, hi) => ((v - lo) / (hi - lo)) * w.size, m = bridge.map;
const found = (a, name, at) => attempt({ found: a.uid, name, ruler: a.name, x: on(at.x, m.minX, m.maxX), y: on(at.z, m.minZ, m.maxZ) }, () => { bridge.found(w, a, { name, ruler: a.name, at }); return { faction: a.faction, member: a.member }; });
const enlist = (a, faction) => attempt({ enlist: a.uid, faction, name: a.name }, () => { bridge.enlist(w, a, faction, a.name); return { faction: a.faction, member: a.member }; });
const order = (a, o) => { const r = attempt({ player: a.uid, order: o }, () => bridge.order(w, a, o)); const k = String(o?.type); answers[k] ??= [0, 0]; answers[k][r?.ok ? 0 : 1]++; return r; };
const run = (n) => { const hashes = []; for (let i = 0; i < n; i++) { const last = w.seq; step(w); hashes.push(hash(dayText(w, last))); } entries.push({ days: n, hashes }); };

const nations = () => [...w.factions.values()].filter((f) => f.ai).sort((a, b) => sitesOf(w, b).length - sitesOf(w, a).length || a.id - b.id);
const ana = account('key_0123456789abcdef0123456789abcdef', 'Zhuge Liang'), bo = account('steam_76561198000000001', 'Guan Yu'), cy = account('key_c', 'Cao Cao'), di = account('key_d', 'Diao Chan');
order(ana, { type: 'raise_army' });
found(ana, '  <b>Shu</b>\u0007 Han ', { x: 1000, z: -2000 }); found(ana, 'Twice', { x: 0, z: 0 }); found(bo, 'bShu/b Han', { x: 0, z: 0 }); found(bo, '', { x: -90000, z: 60000 });
enlist(cy, 999999); enlist(cy, ana.faction); for (const f of nations()) if (!enlist(cy, f.id).error) break; // some are full
for (const f of nations().reverse()) if (!enlist(di, f.id).error) break;
enlist(di, nations()[0].id);
// Somebody high enough to be heard, so more than refusals is compared.
w.factions.get(cy.faction).members.find((x) => x.id === cy.member).rank = 'marshal'; entries.push({ rank: 'marshal', faction: cy.faction, member: cy.member });
w.factions.get(ana.faction).treasury += 5000; entries.push({ gold: 5000, faction: ana.faction });
// An envoy of an empire to a nation of players, who decide for themselves: the proposal waits for them in their realm.
const emp = [...w.factions.values()].filter((f) => f.empire && f.ai).sort((a, b) => b.treasury - a.treasury || a.id - b.id)[0];
const envoy = emp && [emp.members.find((x) => x.office === 'envoy_chamberlain'), ...emp.members].find((x) => x && canServe(w, emp, x));
if (envoy && ana.faction != null) { const o = { type: 'send_envoy', member: envoy.id, faction: ana.faction, proposal: 'trade' }; entries.push({ nation: emp.id, order: o, result: issueOrder(w, emp.id, structuredClone(o)) }); }
run(3);
const TYPES = ['assign_job', 'jail', 'release', 'promote', 'demote', 'expel', 'execute', 'recruit', 'set_law', 'build', 'reinforce', 'transfer', 'raise_army', 'march_army', 'retreat_army', 'disband_army', 'duel', 'answer_duel', 'war_cry', 'set_panic_law', 'nonsense', '__proto__', 'constructor', 'toString',
  ...new Set(nations().flatMap((f) => f.members.flatMap((x) => mayGive(w, f, x))))];
const WORDS = { job: ['soldier', 'builder', 'x'], rank: ['officer', 'marshal', 'ruler', 'governor', 'member', 'god'], offence: ['theft', 'treason', 'toString'], punishment: ['jail', 'fine', 'none', 'boil'], building: ['farm', 'walls', 'barracks', 'mine', 'constructor'], kind: ['farm', 'military', 'player', 'npc', 'x'],
  office: ['chancellor', 'field_commander', 'censor', 'x', 'valueOf'], edict: ['amnesty', 'tax_relief', 'condemn', 'proclamation', 'x', 'toString'], proposal: ['peace', 'alliance', 'trade', 'x'], means: ['gold', 'force', 'goodwill', 'x'], movement: ['loyalist', 'reform', 'x'], method: ['examination', 'patronage', 'x', 'hasOwnProperty'],
  order: ['line', 'assault', 'hold', 'flank', 'x', 'toString'], role: ['governor', 'magistrate', 'x'], as: ['free', 'puppet', 'x'], name: ['The  Red <i>Guard', '', 'x'.repeat(90)], text: ['Hear \u0001 me', 'y'.repeat(300)] };
const ids = (a) => { const f = w.factions.get(a.faction), g = of(nations()); return { member: [...(f?.members ?? []), ...g.members].map((x) => x.id), site: w.sites.map((x) => x.id), army: [...w.armies.keys()], faction: [...w.factions.keys()], band: [...w.squads.keys()], id: [1, 2, 3, ...w.plots.keys()], unit: [1, 2, 3, 4] }; };
const number = (list) => (rnd() < 0.8 && list.length ? of(list) : of([-1, 0, 1.5, 1e6, 99999999, '3', null, true, 2 ** 31, -5]));
for (let i = 0; i < 1500; i++) {
  const a = of([ana, ana, cy, cy, bo, di]), known = ids(a), o = { type: of(TYPES) };
  for (const [k, list] of Object.entries(WORDS)) if (rnd() < 0.75) o[k] = rnd() < 0.95 ? of(list) : of([7, null, {}, ['x']]);
  for (const [k, from] of Object.entries({ member: 'member', general: 'member', with: 'unit', site: 'site', from: 'site', to: 'site', army: 'army', faction: 'faction', unit: 'unit', band: 'band', id: 'id', target: 'faction' })) if (rnd() < 0.75) o[k] = number(known[from]);
  for (const k of ['amount', 'days', 'war', 'cities', 'politics']) if (rnd() < 0.7) o[k] = of([0, 1, 5, 12, 40, 100, 33.5, -3, 1e6, 1e9, '5', null]);
  for (const k of ['on', 'force', 'levy']) if (rnd() < 0.5) o[k] = of([true, false, true, false, 1, 'yes']);
  if (rnd() < 0.3) o.kit = of([{ ladders: 2, dogs: 1 }, { medicine: true, nonsense: 4 }, { elephants: -1 }, { trebuchets: 1.5 }, [], 'x', null, { toString: 1 }]);
  if (rnd() < 0.1) o.actor = 1;
  order(a, o);
  if (i % 60 === 59) { run(4); for (const p of players) { const f = w.factions.get(p.faction), m = f?.members.find((x) => x.id === p.member); if (m) entries.push({ look: look(f, m) }); } }
}
order(ana, null); order(ana, []); order(ana, {});
run(30);
// Their own view at the end, and who they are now.
entries.push({ end: players.map((a) => ({ uid: a.uid, faction: a.faction, member: a.member })) });

const missing = ['battles', 'colonies', 'armies', 'proposals', 'messengers', 'abroad', 'bands', 'news', 'empire', 'plot', 'post', 'jailed', 'fallen', 'coming', 'spied'].filter((k) => !seen[k]);
if (missing.length) console.error(`realm trace never saw: ${missing.join(', ')}`);
const accepted = Object.keys(answers).filter((k) => answers[k][0]).sort();
console.error(JSON.stringify(seen), `${accepted.length} kinds of order accepted: ${accepted.join(' ')}`);
writeFileSync(out, JSON.stringify({ source: 'strategic-server realm.js realmOf, bridge.js found, enlist, order', node: process.version, seed, bots, seen, accepted, looks, entries }) + '\n');
