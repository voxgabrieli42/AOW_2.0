// Golden trace of horses (horses.js, docs/mechanics/HORSES.md). Small worlds of three nations, each from its own save: herds that breed by their land
// (some places with the pasture a game told of them), horse trainers appointed and at work, a ruler who sees to the horses of a band without
// one, stables that fill, armies raised mounted and on foot, remounted, stationed and sent home, a war in which mounted armies march, fight
// and besiege, what the rulers see, and a save in the middle. Each order's answer, every day and every view must come out the same in C#.
import { gzipSync } from 'node:zlib';
import { writeFileSync } from 'node:fs';
import { load } from './common.mjs';
import { canon, dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step, declareWar, issueOrder, rulerOf, reindex, sitesOf } = await load(spec, 'sim');
const { addMember } = await load(spec, 'hierarchy');
const { realmOf } = await load(spec, 'realm');
const { serialize, deserialize } = await load(spec, 'persist');

const pack = (w) => gzipSync(serialize(w), { level: 9 }).toString('base64');
const seen = {}, count = (k, n = 1) => { seen[k] = (seen[k] ?? 0) + n; };

// Three nations; a place `from` of a's that borders a place `to` of b's other than its capital.
function field(n) {
  for (let seed = 70 * n + 3; ; seed++) {
    const w = createWorld({ seed, sites: 30, startFactions: 3, bots: 0 }); w.squads.clear();
    const [a, b, c] = [...w.factions.values()];
    for (const from of w.sites) for (const id of from.neighbors) {
      const to = w.sites[id];
      if (from.owner === a.id && to.owner === b.id && id !== b.capital) return { w, a, b, c, from, to };
    }
  }
}

const scenarios = [];
for (let n = 0; n < 8; n++) {
  let { w, a, b, c, from, to } = field(n);
  for (let t = 0; t < 40; t++) step(w); // the courts settle, and their trainers go to work
  for (const f of [a, b, c]) { f.treasury = 9000; f.protectedUntil = 0; }
  a.ai = n % 4 === 3; b.ai = true; c.ai = n % 2 === 0; b.archetype = n % 3 === 1 ? 'warmonger' : 'builder';
  const war = n % 2 === 0;
  if (war) declareWar(w, a.id, b.id);
  from.garrison = 400; to.garrison = 40 + 10 * n; w.sites[b.capital].garrison = 300;
  a.horses = [0, 36.5, 180, 400, 7.9, 61, 250, 0][n]; b.horses = 90 + 20 * n; c.horses = n % 3 ? 15 : 0;
  // What a game that hosts the world says of the land round some places, in place of their terrain.
  if (n % 2) { from.pasture = 1; to.pasture = 0.27; w.sites[a.capital].pasture = n === 5 ? 0 : 0.65; }
  if (n === 6) for (const s of w.sites) if (s.owner === a.id) s.herd = 2; // herds hunted down to nearly nothing
  if (n === 7) for (const m of a.members) if (m.job === 'horse_trainer') m.job = 'unassigned'; // a court without a trainer: its ruler sees to the horses
  for (let k = 0; k < 3; k++) addMember(w, a, { rank: 'member', site: from.id, loyalty: 85 });
  reindex(w);

  const start = pack(w); w = deserialize(serialize(w)); [a, b, c] = [a, b, c].map((f) => w.factions.get(f.id)); from = w.sites[from.id]; to = w.sites[to.id];
  const entries = []; let last = w.seq;
  const order = (f, o) => {
    const r = issueOrder(w, f.id, structuredClone(o)); entries.push({ faction: f.id, order: o, result: r });
    count(`${r.ok ? 'order' : 'refused'} ${o.type}${o.horses != null ? ' horses' : ''}`); return r;
  };
  const day = () => {
    step(w); entries.push({ day: hash(dayText(w, last)) }); last = w.seq;
    for (const x of w.armies.values()) { count('army days'); if (x.horses > 0) count('mounted army days'); if (x.horses > 0 && x.mission === 'siege') count('mounted at a siege'); }
    for (const f of w.factions.values()) if (f.horses >= 60 * sitesOf(w, f).length) count('stables full');
  };
  const look = (f) => { if (!f || !w.factions.has(f.id)) return; const m = rulerOf(f); entries.push({ look: f.id, member: m.id, hash: hash(canon(realmOf(w, f, m))) }); count('look'); }; // a nation the war has ended sees nothing
  const reload = () => { const text = serialize(w); entries.push({ load: gzipSync(text, { level: 9 }).toString('base64') }); w = deserialize(text); [a, b, c] = [a, b, c].map((f) => f && w.factions.get(f.id)); from = w.sites[from.id]; to = w.sites[to.id]; count('reload'); };
  const free = a.members.filter((m) => m.rank === 'member' && !m.jail && !m.office && !m.house && m.job !== 'horse_trainer');

  // ── the trade: somebody is made a horse trainer, somebody is not ──
  if (n !== 7) order(a, { type: 'assign_job', member: free[0]?.id, job: 'horse_trainer' });
  order(a, { type: 'assign_job', member: free[1]?.id, job: 'horse_breaker' }); // no such trade
  look(a); day(); day(); day();

  // ── armies: on foot, mounted, with as many horses as asked, and with more than it may have ──
  const first = order(a, { type: 'raise_army', from: from.id, amount: 60 });
  order(a, { type: 'raise_army', from: from.id, amount: 20, horses: 4 });
  order(a, { type: 'raise_army', from: from.id, amount: 20, horses: 11 });   // ten at most
  order(a, { type: 'raise_army', from: from.id, amount: 20, horses: -3 });
  order(a, { type: 'raise_army', from: from.id, amount: 24, horses: 0, kit: { bulls: 1, medicine: true } });
  look(a);
  const army = first.army;
  order(a, { type: 'remount', army });                 // all it can use, or refused: it has them, or there are none
  order(a, { type: 'station_troops', army, amount: 20 }); // their horses go to the stables
  order(a, { type: 'remount', army, amount: 3 });
  order(a, { type: 'remount', army, amount: 0 });       // how many?
  order(a, { type: 'remount', army: 99999 });
  order(b, { type: 'remount', army });                  // not theirs
  day(); look(a); look(b);

  // ── the march and the war: mounted armies go faster and charge in the field, not at walls ──
  const here = (f) => f && w.factions.has(f.id); // still a nation
  if (!a.ai) { order(a, { type: 'march_army', army, to: to.id, force: true }); day(); order(a, { type: 'remount', army }); } // abroad: only in a place of one's own
  for (let t = 0; t < 90; t++) {
    day();
    if (t % 11 === 5) { look(a); look(b); look(c); }
    if (t === 30) reload();
    if (t === 50 && here(a) && !a.ai) for (const x of w.armies.values()) if (x.faction === a.id && x.site !== undefined && w.sites[x.site].owner === a.id) { order(a, { type: 'remount', army: x.id }); order(a, { type: 'disband_army', army: x.id }); break; }
  }
  look(a); look(b);
  scenarios.push({ save: start, entries });
}

const WANT = ['order assign_job', 'refused assign_job', 'order raise_army', 'order raise_army horses', 'refused raise_army horses', 'order remount', 'refused remount', 'order station_troops',
  'mounted army days', 'mounted at a siege', 'stables full', 'look', 'reload'];
const missing = WANT.filter((k) => !seen[k]); if (missing.length) console.error(`horses trace never saw: ${missing.join(', ')}`);
console.error(JSON.stringify(seen));
writeFileSync(out, JSON.stringify({ source: 'strategic-server horses.js', node: process.version, seen, scenarios }) + '\n');
