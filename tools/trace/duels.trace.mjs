// Golden trace of single combat (duel.js, docs/mechanics/DUELS.md). First the players' meter, bit by bit. Then battles between two small nations, each from its own
// save: generals, unit leaders and soldiers of the court, some of them players, with an ally of one side looking on, who call each other out, answer, plan, cheer,
// withdraw and break in, most of it made up at random. Each order's answer, every day, what the officers see and a save in the middle of it all must come out
// the same in C#. Between days the armies are rested, so the battles last, and an army whose general fell gets the next one.
import { gzipSync } from 'node:zlib';
import { writeFileSync } from 'node:fs';
import { bits, load } from './common.mjs';
import { canon, dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step, declareWar, raiseArmy, issueOrder, key } = await load(spec, 'sim');
const { stepArmies } = await load(spec, 'armies');
const { addMember } = await load(spec, 'hierarchy');
const { unitsOf, stepCommanders } = await load(spec, 'units');
const { battleAt } = await load(spec, 'battle');
const { BUSY, chances, DUEL_COMMANDS } = await load(spec, 'duel');
const { realmOf } = await load(spec, 'realm');
const { serialize, deserialize } = await load(spec, 'persist');

let state = 4; const rnd = () => { state = (state + 0x6d2b79f5) | 0; let t = Math.imul(state ^ (state >>> 15), 1 | state); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
const of = (list) => list[Math.floor(rnd() * list.length)];

const odds = [];
for (const d of [-1.15, -0.71, -0.44, -0.19, -0.013, 0, 0.1, 0.27, 0.5, 0.93]) for (const a of [1, 2, 3, 4]) for (const b of [2, 4]) for (const [mounted, from] of [[true, 0], [false, 0], [false, 3], [false, 7]]) {
  const c = chances(d, [a, b], mounted, from); odds.push([bits(d), a, b, mounted, from, bits(c.win), bits(c.lose), bits(c.stand)]);
}

const pack = (w) => gzipSync(serialize(w), { level: 9 }).toString('base64');
const seen = {}, count = (k, n = 1) => { seen[k] = (seen[k] ?? 0) + n; };
const battles = [], refusals = {};
for (let n = 0; n < 18; n++) {
  // ── the field: army A of nation a, and army B of nation b before it at a's border place; an army of c, a's ally, stands by in some ──
  let w, a, b, c, from, target;
  for (let seed = 100 * n + 1; !from; seed++) {
    w = createWorld({ seed, sites: 14, startFactions: 3, bots: 0 }); w.squads.clear(); [a, b, c] = [...w.factions.values()];
    for (const s of w.sites) for (const k of s.neighbors) if (!from && s.owner === a.id && w.sites[k].owner === b.id) { from = s; target = w.sites[k]; }
  }
  declareWar(w, a.id, b.id); from.terrain = ['plains', 'hills', 'forest', 'desert', 'swamp', 'mountain'][n % 6]; const TROOPS = 600;
  for (const [i, f] of [a, b, c].entries()) { f.treasury = 9000; f.archetype = ['builder', 'warmonger', 'opportunist'][(n + i) % 3]; f.ai = n % 3 !== 0 && i < 2 ? true : n % 3 === 0 && i === 1; }
  from.garrison = target.garrison = TROOPS * 2; const people = new Map();
  const call = (f, rank, kind = 'npc') => { const m = addMember(w, f, { rank, site: f.capital, loyalty: 90, kind }); m.skill = Math.round(1000 * (0.25 + 0.75 * rnd())) / 1000; m.temper = Math.round(1000 * rnd()) / 1000; return m; };
  for (const f of [a, b]) people.set(f, { generals: Array.from({ length: 10 }, (_, i) => call(f, 'marshal', i === (n % 4) ? 'player' : 'npc').id), men: Array.from({ length: 9 }, (_, i) => call(f, i % 3 ? 'member' : 'officer', i % 2 ? 'player' : 'npc').id) });
  const A = raiseArmy(w, a.id, { from: from.id, troops: TROOPS, general: people.get(a).generals[0] }).army, B = raiseArmy(w, b.id, { from: target.id, troops: TROOPS, general: people.get(b).generals[0] }).army;
  w.armies.get(B).site = from.id; w.armies.get(B).supply = 20;
  for (const [f, id] of [[a, A], [b, B]]) { const u = unitsOf(w.armies.get(id)), p = people.get(f); u[0].leader = { ...u[0].leader, member: p.men[0] }; u[0].men = [p.men[1], p.men[2]]; u.at(-1).men = [...(u.at(-1).men ?? []), ...p.men.slice(3)]; }
  if (n % 2) { w.sites[c.capital].garrison = 400; const r = raiseArmy(w, c.id, { from: c.capital, troops: 120 }); w.armies.get(r.army).site = from.id; w.armies.get(r.army).supply = 90; w.alliances.add(key(a.id, c.id)); }
  w.accounts = new Map(); for (const f of [a, b]) for (const id of [...people.get(f).generals, ...people.get(f).men]) if (f.members.find((m) => m.id === id).kind === 'player') w.accounts.set(`key_${f.id}_${id}`, { uid: `key_${f.id}_${id}`, name: `P${id}`, online: rnd() < 0.5, faction: f.id, member: id });

  const reload = () => { w = deserialize(serialize(w)); [a, b, c] = [a, b, c].map((f) => w.factions.get(f.id) ?? f); for (const [f, p] of [...people]) { people.delete(f); people.set(w.factions.get(f.id) ?? f, p); } from = w.sites[from.id]; last = w.seq; };
  const entries = [], start = pack(w), calm = n % 3 === 1; let last; reload(); // calm: both guard and stand, until night falls
  const day = (full = false) => { if (full) step(w); else { w.tick++; stepCommanders(w); stepArmies(w); } entries.push({ day: full ? 'step' : 'armies', hash: hash(dayText(w, last)) }); last = w.seq; };
  const look = () => { for (const [f, id] of [[a, A], [b, B]]) { const list = w.factions.get(f.id)?.members ?? [], m = of(list.filter((x) => x.kind === 'player' || x.rank === 'marshal')); if (m) { const r = realmOf(w, w.factions.get(f.id), m); entries.push({ look: f.id, member: m.id, hash: hash(canon({ battles: r.battles, may: r.you.may, faithless: r.nation.faithless })) }); } } };
  const order = (f, o) => { const r = issueOrder(w, f.id, structuredClone(o)); if (r.reason === BUSY) count(`busy ${o.type}`); if (r.ok) count(`order ${o.type}`); else { const why = `${o.type}: ${r.reason}`; refusals[why] = (refusals[why] ?? 0) + 1; if (refusals[why] > 25 && !/_unit/.test(o.type)) return r; } entries.push({ faction: f.id, order: o, result: r }); return r; }; // a refusal changes nothing (but an order to a unit counts its troops again): a few of each are enough
  const at = () => battleAt(w, from.id), dead = new Set();
  for (let t = 0; t < 64; t++) {
    const bt = at();
    if (bt) for (let k = 0; k < 8; k++) { // orders of people of both sides, half of them to the point
      const f = of([a, b]), g = f === a ? b : a, army = f === a ? A : B, mine = w.factions.get(f.id)?.members ?? [], theirs = w.factions.get(g.id)?.members ?? [], d = bt.duel, i = bt.sides.findIndex((s) => s.faction === f.id), own = d && (d.by === i ? d.from : d.to), chief = w.armies.get(army)?.general; if (!mine.length) continue;
      const ids = [...people.get(f).generals, ...people.get(f).men], foes = [...people.get(g).generals, ...people.get(g).men], actor = rnd() < 0.5 && own != null && mine.some((m) => m.id === own) ? own : rnd() < 0.5 && chief != null ? chief : of(mine).id;
      const type = d && d.answer == null && d.over == null && d.day % 4 && rnd() < 0.6 ? 'answer_duel' : d?.exchange != null && d.over == null ? rnd() < 0.75 ? of(['duel_plan', 'duel_plan', 'duel_cheer', 'duel_cheer', 'duel_withdraw', 'duel_strike', 'duel_strike', 'duel_leave', 'war_cry', 'duel', 'retreat_army']) : of(['march_army', 'serve_unit', 'lead_unit', 'lead_unit', 'detach_unit', 'merge_units', 'merge_units', 'join_armies', 'join_armies', 'expel', 'jail']) : rnd() < 0.04 ? of(['detach_unit', 'join_armies', 'serve_unit', 'lead_unit']) : of(['duel', 'duel', 'duel', 'duel', 'duel', 'duel', ...(rnd() < 0.3 ? ['duel_leave'] : []), 'war_cry', 'duel_plan', ...(d?.day % 4 ? ['answer_duel'] : [])]);
      const o = { type, ...(rnd() < 0.9 ? { army: rnd() < 0.97 ? army : of([999, f === a ? B : A]) } : {}), actor: type === 'answer_duel' && own != null && rnd() < 0.9 ? own : actor };
      if (type === 'duel') { if (rnd() < 0.6) o.member = n % 3 === 2 && rnd() < 0.6 ? people.get(f).men[rnd() < 0.5 ? 0 : 3] : rnd() < 0.9 ? of(ids) : of(foes); if (rnd() < 0.7) o.target = rnd() < 0.9 ? of(foes) : 12345; }
      if (type === 'answer_duel') o.on = rnd() < 0.75; if (type === 'duel_leave') o.on = rnd() < 0.6; if (type === 'duel_strike') { if (rnd() < 0.75) continue; o.force = rnd() < 0.8; }
      if (type === 'duel_withdraw' && rnd() < 0.7) continue; if (['retreat_army', 'march_army'].includes(type) && rnd() < 0.7) continue; if (type === 'march_army') o.to = of([...from.neighbors, from.id]);
      if (['serve_unit', 'lead_unit', 'detach_unit', 'merge_units'].includes(type)) { // half of them about the one who fights
        const units = w.armies.get(army)?.units ?? [], his = units.find((u) => u.leader.member === own || u.men?.includes(own)), named = own != null && rnd() < 0.85; if (!units.length) continue; o.unit = (named && his && type !== 'lead_unit' ? (type === 'merge_units' ? of(units) : his) : of(units)).id;
        if (rnd() < 0.8) o.actor = of(mine.filter((m) => m.rank === 'marshal'))?.id ?? o.actor; if (type === 'merge_units') o.with = (named && his ? his : of(units)).id; if (type === 'lead_unit' || rnd() < 0.5) o.member = named ? own : of(ids); if (type === 'serve_unit' && rnd() < 0.5) { o.on = false; delete o.unit; }
      }
      if (type === 'expel' || type === 'jail') { if (own == null) continue; o.member = own; o.actor = mine.find((m) => m.rank === 'ruler')?.id ?? o.actor; } // the ruler, about their own fighter
      if (type === 'join_armies') { if (rnd() < 0.8) o.actor = of(mine.filter((m) => m.rank === 'marshal'))?.id ?? o.actor; const more = [...w.armies.values()].filter((x) => x.faction === f.id && x.id !== army); if (!more.length) continue; o.with = of(more).id; }
      if (type === 'duel_plan') { if (rnd() < 0.7) o.order = of(['p', 'g', 'g', 'g', 'f', 'pgf', 'ggp', 'pgfpg', 'ffffg', '', 'xyz', 'pppppp', 'temper']); if (rnd() < 0.5) o.as = of(['stand', 'stand', 'hurt', 'honour', 'now']); if (rnd() < 0.5) o.method = of(['spare', 'take', 'kill', 'eat']); }
      if (calm) { if (type === 'duel_plan') Object.assign(o, { order: 'g', as: 'stand' }); if (type === 'duel_strike' || type === 'duel_withdraw') continue; }
      order(f, o);
    }
    if (t % 4 === 1) look();
    if (bt?.duel?.exchange != null && bt.duel.over == null && rnd() < 0.15) { // another general is on the way
      const f = of([a, b]), x = w.armies.get(f === a ? A : B), who = x && people.get(f).generals.find((id) => id !== x.general && id !== bt.duel.from && id !== bt.duel.to && w.factions.get(f.id).members.some((m) => m.id === id && !m.jail)); if (who != null) { entries.push({ incoming: who, army: x.id }); x.incoming = { member: who, at: w.tick + 1 }; }
    }
    if (bt?.duel?.exchange != null && bt.duel.over == null && rnd() < 0.08) { const x = w.armies.get(of([A, B])); if (x) { entries.push({ shaken: x.id }); x.morale = 1; } } // and is routed
    const waits = [A, B].filter((id) => w.armies.get(id)?.incoming?.at <= w.tick + 1);
    const before = at(), duel = before?.duel, heart = before?.sides.map((s) => s.heart);
    day();
    if (waits.some((id) => w.armies.get(id)?.incoming)) count('a general waited'); const now = w.battles.get(before?.id); for (const d of now ? [...(now.duels ?? []), now.duel] : []) if (d?.end && !dead.has(`${now.id} ${d.day} ${d.from} ${d.to}`)) { dead.add(`${now.id} ${d.day} ${d.from} ${d.to}`); count(`end ${d.end}`); if (d.fate) count(`fate ${d.fate}`); if (d.kept != null) count(`kept ${d.kept}`); count(d.amid ? 'amid' : 'terms'); }
    if (now?.sides.some((s, i) => s.heart && s.heart !== heart?.[i])) count('heart'); if (duel?.cheers?.some((x) => x != null)) count('cheered'); if (now?.notes.some((x) => /nobody thought less/.test(x.text))) count('refused without shame'); if (now?.notes.some((x) => /their own troops saw it/.test(x.text))) count('refused with shame');
    const both = [w.armies.get(A), w.armies.get(B)]; if (!at() && both[0] && both[1]) { entries.push({ field: from.id }); for (const x of both) Object.assign(x, { site: from.id, path: [], progress: 0, mission: 'idle', target: null, idleSince: w.tick }); } // and they meet again
    for (const [f, id] of [[a, A], [b, B]]) { // rested by the same rule in C#; a new general is written down
      const army = w.armies.get(id); if (!army || army.mission === 'return') continue; Object.assign(army, { troops: TROOPS, morale: 80, supply: 20 });
      const side = at()?.sides.find((s) => s.faction === f.id), led = army.general ?? null; if (led != null && !side?.out?.includes(led)) continue;
      const fresh = people.get(f).generals.find((x) => x !== led && w.factions.get(f.id).members.some((m) => m.id === x && !m.jail) && !side?.out?.includes(x)); if (fresh != null) { entries.push({ general: fresh, army: id }); army.general = fresh; }
    }
    if (duel?.exchange > 0 && duel.over == null && !entries.some((e) => e.load)) { entries.push({ load: pack(w) }); reload(); count('loaded in the middle'); }
  }
  for (let t = 0; t < 12; t++) day(true); look();
  battles.push({ save: start, armies: [A, B], troops: TROOPS, entries });
}
const WANT = ['end fall', 'end fled', 'end honour', 'end night', 'end broken off', 'end broken in', 'end refused', 'end unanswered', 'fate killed', 'fate maimed', 'fate taken', 'kept true', 'kept false', 'amid', 'terms', 'heart', 'cheered', 'refused without shame', 'refused with shame', 'loaded in the middle', 'a general waited', 'order retreat_army', 'order march_army', ...['serve_unit', 'lead_unit', 'detach_unit', 'merge_units', 'join_armies', 'expel', 'jail'].map((k) => `busy ${k}`), ...Object.keys(DUEL_COMMANDS).map((k) => `order ${k}`)];
const missing = WANT.filter((k) => !seen[k]); if (missing.length) console.error(`duels trace never saw: ${missing.join(', ')}`);
console.error(JSON.stringify(seen), Object.keys(refusals).length, 'reasons to refuse');
writeFileSync(out, JSON.stringify({ source: 'strategic-server duel.js', node: process.version, seen, odds, battles }) + '\n');
