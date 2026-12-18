// Spies who are people. One of a nation's own goes over to another as a recruit, under the name they always had, and serves it as anybody does: they
// rise only as its own promotions raise them, and every so often they tell the nation that sent them what they have seen of its places. The higher
// they rise the more they see, and the closer they are watched; a good magistrate watches closest. Unmasked, they are held captive (their nation may
// ransom them) or, by a hard nation, put to death. A report still fresh shows the besiegers where the works are weak, and one of them posted in the
// place their masters besiege opens its gate, once. One who comes to rule the nation they serve rules it for their masters.
// Imports from sim.js and hierarchy.js are used only inside functions (the modules import each other).
import { log, SN, atWar, newcomer, shielded, sitesOf } from './sim.js';
import { memberOf, addMember, memberCap, RANK_LEVEL } from './hierarchy.js';
import { available, spend, priceLevel, minor, automatic } from './empire.js';
import { hold, watch } from './intrigue.js';
import { magistrateOf } from './cities.js';
import { BUSY, duelOf } from './duel.js';
import { removeMember } from './battle.js';

export const REPORT = 10; // days between two reports
export const FRESH = 30; // days a report helps a siege
export const MOST_AGENTS = 4; // of a nation's people abroad at a time
const KEEP = 60; // reports a nation keeps, the latest of each place
const COURT = 40; // no court is larger: one that is this large takes nobody back
const fail = (reason) => ({ ok: false, reason });

export const agentsOf = (f) => f.agents ?? [];
export const intelOf = (f, site) => f.intel?.find((x) => x.site === site) ?? null;
export const freshIntel = (w, f, site) => { const x = intelOf(f, site); return x && w.tick - x.day <= FRESH ? x : null; };

// Why somebody cannot be sent, or null: only one of the nation's own who is not a player (a person decides for themselves), of no rank above
// officer, free, grown, and with nothing else to do.
function unfit(w, f, m) {
  if (!m) return 'unknown member';
  if (m.kind === 'player') return 'a player decides for themselves';
  if (RANK_LEVEL[m.rank] > 2) return 'somebody of lower station';
  if (m.jail) return 'that person is locked up';
  if (minor(w, m)) return 'that is a child';
  if (m.office || m.house || m.colony || m.warden != null || m.mission != null || m.fief != null) return 'they have other duties';
  if ([...w.armies.values()].some((a) => a.faction === f.id && (a.general === m.id || (a.units ?? []).some((u) => u.leader?.member === m.id)))) return 'they serve in an army';
  if (w.sites.some((s) => s.owner === f.id && s.magistrate?.member === m.id)) return 'they keep a place';
  if (duelOf(w, f, (x) => x.m === m)) return BUSY;
  return null;
}

export function sendSpy(w, f, g, m) {
  if (!g || g === f) return fail('unknown nation');
  if (newcomer(w, g) || shielded(g)) return fail('that nation is under protection');
  const no = unfit(w, f, m); if (no) return fail(no);
  if (agentsOf(f).length >= MOST_AGENTS) return fail(`at most ${MOST_AGENTS} of your people abroad at a time`);
  if (g.members.length >= memberCap(w, g)) return fail('they take on nobody now');
  const cost = Math.round(40 * priceLevel(f)); if (available(f, 'politics') < cost) return fail(`it costs ${cost} gold`);
  spend(f, 'politics', cost);
  f.members.splice(f.members.indexOf(m), 1);
  const x = addMember(w, g, { rank: 'recruit', name: m.name, loyalty: 75 }); x.skill = m.skill; x.cover = { for: f.id };
  f.agents.push({ id: x.id, name: m.name, in: g.id, member: m, since: w.tick, reports: 0, last: null });
  return { ok: true, agent: x.id };
}

// Back home: the person they always were, with what they learned; their court takes them back above the number it recruits to, but not above forty.
function home(w, f, a, x) {
  const m = a.member; f.agents.splice(f.agents.indexOf(a), 1);
  if (f.members.length >= COURT) return null;
  if (x) m.skill = Math.max(m.skill, x.skill);
  m.site = f.capital; m.order = null; m.job = 'unassigned'; f.members.push(m); return m;
}
const fighting = (w, g, x) => !!duelOf(w, g, (y) => y.m === x);

export function stepSpies(w) {
  for (const f of w.factions.values()) for (const a of [...agentsOf(f)]) { // somebody who is no longer there: their nation fell, and they come home; or nothing more was heard of them
    const g = w.factions.get(a.in);
    if (!g) home(w, f, a, null); else if (!memberOf(g, a.id)) f.agents.splice(f.agents.indexOf(a), 1);
  }
  for (const g of [...w.factions.values()]) for (const x of [...g.members]) {
    if (!x.cover) continue;
    const f = w.factions.get(x.cover.for), a = f ? agentsOf(f).find((y) => y.id === x.id) : null;
    if (!a) { delete x.cover; continue; } // nobody they answer to any more: one of this nation's people now
    if (x.rank === 'ruler') { x.sway = { by: f.id, s: 1, how: 'controlled' }; delete x.cover; f.agents.splice(f.agents.indexOf(a), 1); f.spies[g.id] = 1; continue; } // they rule it for their masters
    if (x.jail || fighting(w, g, x)) continue;
    x.loyalty = Math.max(x.loyalty, 75); // they act the part
    const s = w.sites[x.site], keeper = s?.owner === g.id ? magistrateOf(w, s) : null;
    const risk = 0.0012 * (1 + RANK_LEVEL[x.rank]) * (1 + 2 * watch(w, g)) * (keeper ? 0.6 + 0.8 * keeper.skill * keeper.loyalty / 100 : 1) * (1.3 - x.skill);
    if (w.rng.chance(risk)) { unmask(w, f, g, x, a); continue; }
    if ((w.tick - a.since) % REPORT === 0) report(w, f, g, x, a);
  }
  for (const f of w.factions.values()) if (automatic(f) && (w.tick + f.id) % 15 === 0) aiSpies(w, f);
}

function unmask(w, f, g, x, a) {
  removeMember(w, g, x); const m = home(w, f, a, x); // whatever they led or held there is left without them
  g.grudge[f.id] = (g.grudge[f.id] || 0) + 1.5; f.spies[g.id] = Math.max(0, (f.spies[g.id] || 0) - 0.25);
  if (!m) { log(w, 'spy_caught', `${g.name} unmasked ${x.name}, a ${x.rank} of its own, as a spy of ${f.name}, and drove them out`, { a: g.id, b: f.id, site: x.site }); return; }
  if (g.archetype === 'warmonger' && w.rng.chance(0.6)) {
    f.members.splice(f.members.indexOf(m), 1);
    log(w, 'spy_caught', `${g.name} unmasked ${x.name}, a ${x.rank} of its own, as a spy of ${f.name}, and put them to death`, { a: g.id, b: f.id, site: x.site });
    return;
  }
  hold(w, g, f, m); // captive: their nation may ransom them
  log(w, 'spy_caught', `${g.name} unmasked ${x.name}, a ${x.rank} of its own, as a spy of ${f.name}, and holds them`, { a: g.id, b: f.id, site: x.site });
}

// What they have seen: the place where they serve; an officer also the land of this nation round it; the great all its places.
function report(w, f, g, x, a) {
  const at = w.sites[x.site], seen = [];
  if (at?.owner === g.id) seen.push(at);
  if (RANK_LEVEL[x.rank] >= 2 && at) for (const n of at.neighbors) if (w.sites[n].owner === g.id) seen.push(w.sites[n]);
  if (RANK_LEVEL[x.rank] >= 3) for (const s of sitesOf(w, g)) if (!seen.includes(s)) seen.push(s);
  for (const s of seen) note(w, f, s, a.name);
  a.reports++; a.last = w.tick;
  f.spies[g.id] = Math.min(1, (f.spies[g.id] || 0) + 0.05);
}
function note(w, f, s, by) {
  const k = magistrateOf(w, s), b = s.buildings;
  const i = f.intel.findIndex((y) => y.site === s.id); if (i >= 0) f.intel.splice(i, 1);
  f.intel.push({ site: s.id, day: w.tick, by, owner: s.owner, garrison: Math.round(s.garrison), pop: Math.round(s.pop), works: { wall: b.wall, fort: b.fort, tower: b.tower, turret: b.turret, gate: b.gate }, magistrate: k ? { name: k.name, skill: Math.round(k.skill * 100), loyalty: Math.round(k.loyalty) } : null });
  if (f.intel.length > KEEP) f.intel.shift();
}

// One of nation f's people inside place s, which f's army is besieging, opens its gate: their cover is spent, and they go home.
export function betray(w, f, s) {
  const g = s.owner != null ? w.factions.get(s.owner) : null;
  const x = g?.members.find((y) => y.cover?.for === f.id && y.site === s.id && !y.jail && y.rank !== 'ruler' && RANK_LEVEL[y.rank] >= 1 && !fighting(w, g, y)), a = x && agentsOf(f).find((y) => y.id === x.id);
  if (!a) return false;
  removeMember(w, g, x); home(w, f, a, x);
  log(w, 'treachery', `${x.name} opened the gate of ${SN(w, s.id)} to the army of ${f.name}: a spy of theirs among the people of ${g.name}`, { a: f.id, b: g.id, site: s.id });
  return true;
}

// The AI sends one of its able people to a nation it is at war with or bears a grudge against, now and then.
function aiSpies(w, f) {
  if (agentsOf(f).length >= 2 || !w.rng.chance(0.25)) return;
  const g = [...w.factions.values()].find((x) => x !== f && !agentsOf(f).some((a) => a.in === x.id) && (atWar(w, f.id, x.id) || (f.grudge[x.id] || 0) > 0.5) && !newcomer(w, x) && !shielded(x));
  const m = g && f.members.filter((x) => x.skill > 0.5 && !unfit(w, f, x)).sort((p, q) => q.skill - p.skill)[0];
  if (m) sendSpy(w, f, g, m);
}

// ───────────── Orders ─────────────
const SECRET = ['chancellor', 'envoy_chamberlain', 'censor'];
export const AGENT_ORDERS = { // any: also for nations that are no empire
  send_spy: { any: true, who: SECRET, run: (w, f, m, o) => sendSpy(w, f, w.factions.get(o.faction), memberOf(f, o.member)) },
  recall_spy: { any: true, who: SECRET, run: (w, f, m, o) => {
    const a = agentsOf(f).find((y) => y.id === o.member), g = a && w.factions.get(a.in), x = g && memberOf(g, a.id); if (!x) return fail('no such spy of yours');
    if (x.jail) return fail('they are locked up there');
    if (x.rank === 'ruler') return fail('they rule that nation now'); // and from tomorrow they rule it for you
    if (fighting(w, g, x)) return fail(BUSY);
    if (f.members.length >= COURT) return fail('your court has no room for them now');
    removeMember(w, g, x); home(w, f, a, x); log(w, 'court', `${x.name} left the service of ${g.name}`, { faction: g.id });
    return { ok: true };
  } },
};
