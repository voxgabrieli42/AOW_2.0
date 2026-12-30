// Golden trace of the places a nation holds and of spies who are people (cities.js, spies.js, docs/mechanics/CITIES.md, docs/mechanics/SPIES.md). Small worlds of
// three nations, each from its own save: magistrates sent and dismissed, troops left in a place and taken from it, an army ordered across the
// land of a nation at peace (refused, then sent knowingly), a place lately taken that rises, spies planted at every rank, sent, called home and
// unmasked (held, put to death, or driven out when their own court has no room for them), one who opens a gate to a siege and one who comes to
// rule. Each order's answer, every day, what the rulers and a spy see and a save in the middle must come out the same in C#.
import { gzipSync } from 'node:zlib';
import { writeFileSync } from 'node:fs';
import { load } from './common.mjs';
import { canon, dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step, declareWar, issueOrder, rulerOf, reindex, sitesOf } = await load(spec, 'sim');
const { addMember, refreshLeader, memberOf } = await load(spec, 'hierarchy');
const { realmOf } = await load(spec, 'realm');
const { serialize, deserialize } = await load(spec, 'persist');

const pack = (w) => gzipSync(serialize(w), { level: 9 }).toString('base64');
const seen = {}, count = (k, n = 1) => { seen[k] = (seen[k] ?? 0) + n; };
const plain = (f) => f.members.filter((m) => m.rank !== 'ruler' && m.kind !== 'player' && !m.jail && !m.office && !m.house && !m.colony);

// Three nations; a place `from` of a's that borders a place `to` of b's other than its capital; and a third place of a's, `held`.
function field(n) {
  for (let seed = 40 * n + 1; ; seed++) {
    const w = createWorld({ seed, sites: 30, startFactions: 3, bots: 0 }); w.squads.clear();
    const [a, b, c] = [...w.factions.values()];
    for (const from of w.sites) for (const id of from.neighbors) {
      const to = w.sites[id], held = w.sites.find((s) => s.owner === a.id && s !== from && s.id !== a.capital);
      if (from.owner === a.id && to.owner === b.id && id !== b.capital && held) return { w, a, b, c, from, to, held };
    }
  }
}

const scenarios = [];
for (let n = 0; n < 10; n++) {
  let { w, a, b, c, from, to, held } = field(n);
  for (let t = 0; t < 20; t++) step(w); // the notables take up their places
  for (const f of [a, b, c]) { f.treasury = 9000; f.protectedUntil = 0; }
  a.ai = n % 3 === 0 && n % 4 !== 3; b.ai = n % 2 === 1; c.ai = true; b.archetype = n % 3 === 1 ? 'warmonger' : 'builder';
  const war = n % 2 === 0, full = n % 4 === 3; // at war from the start, or at peace; a court with no room for anybody
  if (war) declareWar(w, a.id, b.id);
  if (n % 5 === 2) c.protectedUntil = w.tick + 400; // c's land is closed to armies
  addMember(w, a, { rank: 'officer', site: from.id, loyalty: 90 });
  from.garrison = 500; to.garrison = 60 + 10 * n; w.sites[b.capital].garrison = 400; // b's capital holds out a while to.buildings.wall = 1 + (n % 2); to.buildings.gate = n % 3 ? 1 : 0; to.buildings.tower = n % 4;
  held.conquered = w.tick - 2; held.from = war ? b.id : c.id; held.garrison = 0; held.pop = 120 + 10 * n; held.unrest = 7 + (n % 3); delete held.magistrate; // taken lately, restless, and nobody holds it
  for (const s of w.sites) if (s.owner === b.id && s.magistrate) Object.assign(s.magistrate, { skill: 0.8, loyalty: 95 }); // watchful notables
  const plant = (rank, site, skill) => { // one of a's people, serving b under cover
    const m = addMember(w, a, { rank: 'member', site: a.capital, loyalty: 80 }); a.members.splice(a.members.indexOf(m), 1);
    const x = addMember(w, b, { rank, name: m.name, site: site.id, loyalty: 75 }); x.skill = skill; x.cover = { for: a.id };
    a.agents.push({ id: x.id, name: m.name, in: b.id, member: m, since: w.tick - (x.id % 7), reports: 0, last: null }); return x;
  };
  const spies = [plant('member', to, 0.6), plant('governor', w.sites[b.capital], 0.25)];
  if (n % 5 !== 4) spies.push(plant('officer', w.sites[b.capital], 0.25), plant('governor', to, 0.2), plant('officer', w.sites[b.capital], 0.1));
  if (n === 5) { const old = rulerOf(b); old.rank = 'officer'; spies[1].rank = 'ruler'; refreshLeader(w, b); } // a spy on the throne
  if (full) while (a.members.length < 40) addMember(w, a, { rank: 'member', site: a.capital, loyalty: 80 }); // as many as any court may have
  reindex(w);

  const start = pack(w); w = deserialize(serialize(w)); [a, b, c] = [a, b, c].map((f) => w.factions.get(f.id)); from = w.sites[from.id]; to = w.sites[to.id];
  const entries = []; let last = w.seq;
  const order = (f, o) => {
    const r = issueOrder(w, f.id, structuredClone(o)); entries.push({ faction: f.id, order: o, result: r });
    count(r.ok ? `order ${o.type}${o.force ? ' force' : ''}` : r.code === 'crossing' ? 'refused crossing' : `refused ${o.type}`); return r;
  };
  const look = (f, m) => { if (f && m && w.factions.get(f.id) === f && f.members.includes(m)) entries.push({ look: f.id, member: m.id, hash: hash(canon(realmOf(w, f, m))) }); }; // only a nation that still is
  const day = () => {
    const since = last; step(w); entries.push({ day: hash(dayText(w, last)) }); last = w.seq;
    for (const e of w.events) if (e.seq > since) { // the day's, and those of the orders given before it
      if (e.type === 'revolt') count(e.text.includes('went back') ? 'revolt back' : 'revolt free');
      if (e.type === 'spy_caught' && e.text.includes('unmasked')) count(e.text.includes('holds them') ? 'spy held' : e.text.includes('to death') ? 'spy put to death' : 'spy driven out');
      if (['trespass', 'treachery', 'magistrate'].includes(e.type)) count(e.type);
    }
    if (w.factions.get(b.id)?.members.some((m) => m.rank === 'ruler' && m.sway?.by === a.id)) count('a spy rules');
    if (w.factions.get(a.id)?.intel.some((x) => x.day === w.tick)) count('report');
  };
  const reload = () => { entries.push({ load: pack(w) }); w = deserialize(serialize(w)); [a, b, c] = [a, b, c].map((f) => w.factions.get(f.id) ?? f); from = w.sites[from.id]; to = w.sites[to.id]; last = w.seq; };

  // ── who keeps a place ──
  const ruler = rulerOf(a), keeper = plain(a).find((m) => m.rank === 'member'), clerk = plain(a).find((m) => m !== keeper && m.rank !== 'officer');
  order(a, { type: 'appoint_magistrate', site: from.id, member: keeper?.id });
  order(a, { type: 'appoint_magistrate', site: a.capital, member: keeper?.id }); // they keep another place
  order(a, { type: 'appoint_magistrate', site: from.id, member: ruler.id }); // not the ruler
  order(a, { type: 'appoint_magistrate', site: to.id, member: clerk?.id }); // not a place of theirs
  order(a, { type: 'appoint_magistrate', site: from.id, member: clerk?.id, actor: clerk?.id }); // nor their decision
  order(a, { type: 'dismiss_magistrate', site: a.capital }); // its notable keeps it
  day(); day();
  if (n % 2) order(a, { type: 'dismiss_magistrate', site: from.id });

  // ── an army at the border, and troops left with the place and taken from it ──
  const raised = order(a, { type: 'raise_army', from: from.id, amount: 260 }), army = raised.army;
  order(a, { type: 'station_troops', army, amount: 40 });
  order(a, { type: 'muster_troops', army, amount: 30 });
  order(a, { type: 'station_troops', army }); // how many?
  order(a, { type: 'muster_troops', army, amount: 99999 }); // four in five of the garrison at most
  order(a, { type: 'station_troops', army, amount: 99999 }); // all but three

  // ── spies sent and called home ──
  const sendable = plain(a).filter((m) => m.rank === 'member' && m !== keeper);
  order(a, { type: 'send_spy', faction: c.id, member: sendable[0]?.id });
  order(a, { type: 'send_spy', faction: b.id, member: sendable[1]?.id }); // at most four abroad, or b takes nobody now
  order(a, { type: 'send_spy', faction: b.id, member: ruler.id }); // somebody of lower station
  order(a, { type: 'send_spy', faction: a.id, member: sendable[1]?.id }); // not one's own nation
  if (n % 3 === 2) order(a, { type: 'recall_spy', member: spies[2]?.id ?? spies[0].id });
  order(a, { type: 'recall_spy', member: 99999 });
  day(); look(a, rulerOf(a)); look(b, rulerOf(b)); look(b, spies[0]);

  // ── the march: across b's land knowingly, or straight at it in war; and at c's, closed in some ──
  if (!full) {
    order(a, { type: 'march_army', army, to: to.id }); // at peace: refused, naming b
    order(a, { type: 'march_army', army, to: to.id, force: true });
    const cs = sitesOf(w, c).find((s) => s.neighbors.some((k) => w.sites[k].owner === a.id));
    if (cs && n % 5 === 2) order(a, { type: 'march_army', army, to: cs.id, force: true }); // protected: no road
  }
  for (let t = 0; t < 70; t++) {
    day();
    if (t % 9 === 4) { look(a, rulerOf(a)); look(b, rulerOf(b)); }
    if (t === 12 && full) order(a, { type: 'recall_spy', member: spies.find((x) => memberOf(b, x.id))?.id }); // no room for them at home
    if (t === 25) reload();
  }
  look(a, rulerOf(a)); look(b, rulerOf(b));
  scenarios.push({ save: start, entries });
}

const WANT = ['order appoint_magistrate', 'order dismiss_magistrate', 'refused appoint_magistrate', 'refused dismiss_magistrate', 'order station_troops', 'order muster_troops',
  'refused station_troops', 'refused crossing', 'order march_army force', 'refused march_army', 'order send_spy', 'refused send_spy', 'order recall_spy', 'refused recall_spy',
  'magistrate', 'trespass', 'revolt back', 'revolt free', 'report', 'spy held', 'spy put to death', 'spy driven out', 'treachery', 'a spy rules'];
const missing = WANT.filter((k) => !seen[k]); if (missing.length) console.error(`cities trace never saw: ${missing.join(', ')}`);
console.error(JSON.stringify(seen));
writeFileSync(out, JSON.stringify({ source: 'strategic-server cities.js and spies.js', node: process.version, seen, scenarios }) + '\n');
