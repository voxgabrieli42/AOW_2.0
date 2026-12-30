// What one player may know of their own government: the court, the money, the edicts, the colonies, the armies and their units,
// and what is going on in secret as far as their office lets them see. Nobody is told which of their own people are bought.
import { sitesOf, borderFactions, atWar, allied, rankOf } from './sim.js';
import { memberOf, titleOf, memberCap, RANK_LEVEL } from './hierarchy.js';
import { armiesOf, maxArmies, hopCost } from './armies.js';
import { HORSES, herdCap, stablesOf } from './horses.js';
import { OFFICES, EDICTS, RECRUITMENT, MOVEMENTS, PROPOSALS, IMPERIAL, PROCLAIM_AT, ageOf, styleOf, isSovereign, regentOf, heirOf, priceLevel, edictCost, expandCost, wording, likes, minor } from './empire.js';
import { SECRETS, plotOf, bandsNear, bandPrice, tribePrice } from './intrigue.js';
import { COLONIAL, coloniesOf, officer, leak, newlyTaken, peopleOf } from './colonies.js';
import { KIT, PANIC_LAWS, panicLawOf, battlesShown } from './battle.js';
import { DUEL_COMMANDS, duelRoom } from './duel.js';
import { magistrateOf, holdOf, occupied } from './cities.js';
import { AGENT_ORDERS, agentsOf } from './spies.js';
import { postOf, UNIT_COMMANDS, UNIT_ORDERS, SIZES, sizeOf, showUnits, unitsOf, settleUnits, commands, inPerson } from './units.js';

const R = Math.round, pct = (v) => R(100 * v), PLOTTING = ['conspire', 'join_plot', 'fund_plot', 'rise', 'leave_plot'];
export const CHOICES = { kit: Object.entries(KIT).map(([id, k]) => ({ id, price: k.price, perMan: !!k.perMan })), panicLaws: PANIC_LAWS, orders: Object.keys(UNIT_ORDERS), methods: Object.keys(RECRUITMENT), movements: MOVEMENTS, proposals: PROPOSALS, sizes: SIZES.map((s) => ({ type: s.type, from: s.from, leader: s.lead, second: s.second ?? null })) };

// The kinds of order this person could give now. The order itself is checked again when it comes.
// Who keeps a place and how: its magistrate, its works, and while it is occupied what holding it takes and how restless it is.
function keeping(w, s) {
  const k = magistrateOf(w, s), b = s.buildings;
  return {
    magistrate: k ? { name: k.name, member: k.member, skill: Math.round(k.skill * 100), loyalty: Math.round(k.loyalty) } : null,
    works: { wall: b.wall, fort: b.fort, tower: b.tower, turret: b.turret, gate: b.gate },
    occupied: occupied(w, s) ? { hold: holdOf(s), unrest: Math.round((s.unrest || 0) * 10) / 10, from: s.from ?? null } : null,
  };
}

export function mayGive(w, f, m) {
  if (m.jail) return [];
  const top = isSovereign(w, f, m), out = Object.entries({ ...IMPERIAL, ...SECRETS, ...COLONIAL, ...AGENT_ORDERS }).filter(([k, d]) => {
    if (k === 'proclaim_empire') return !f.empire && m.rank === 'ruler' && sitesOf(w, f).length >= PROCLAIM_AT;
    if (PLOTTING.includes(k)) return m.rank !== 'ruler';
    return (f.empire || d.any) && (top || (f.empire && d.who?.includes(m.office)));
  }).map(([k]) => k);
  if (['ruler', 'marshal'].includes(m.rank) || m.office === 'field_commander') out.push('raise_army');
  if (m.rank === 'ruler') out.push('set_panic_law');
  if (top || m.rank === 'steward' || m.rank === 'governor') out.push('appoint_magistrate', 'dismiss_magistrate');
  if (armiesOf(w, f.id).some((a) => commands(f, m, a))) out.push('march_army', 'retreat_army', 'disband_army', 'station_troops', 'muster_troops', 'remount', ...Object.keys(UNIT_COMMANDS), ...Object.keys(DUEL_COMMANDS), 'war_cry');
  else if (m.rank !== 'ruler' && armiesOf(w, f.id).length) out.push('serve_unit', ...(postOf(w, f, m) ? ['duel', 'answer_duel', 'duel_plan', 'duel_withdraw'] : [])); // not a commander, but may join a unit, and fight for it with the general's leave
  return out;
}

function showArmy(w, f, m, a) {
  unitsOf(a); settleUnits(a); const g = a.general != null ? memberOf(f, a.general) : null, z = sizeOf(a.troops), next = a.path[0];
  return {
    id: a.id, name: a.name ?? null, type: z.type, troops: R(a.troops), elite: R(a.elite || 0), morale: R(a.morale), supply: R(a.supply), site: a.site, next: next ?? null, days: next != null ? Math.max(0, hopCost(w, a.site, next) - a.progress) : 0, target: a.target, mission: a.mission, detached: !!a.detached,
    general: g ? { id: g.id, name: g.name, title: g.rank === 'ruler' ? titleOf(f, sitesOf(w, f).length) : g.office === 'field_commander' || g.office === 'cavalry_general' ? OFFICES[g.office].name : z.lead } : null,
    coming: a.incoming ? { name: memberOf(f, a.incoming.member)?.name ?? null, days: a.incoming.at - w.tick } : null, yours: commands(f, m, a), units: showUnits(f, a), kit: a.kit ?? null, levy: !!a.levy, wounded: R(a.wounded || 0), horses: a.horses || 0,
  };
}
const each = (o, fn) => Object.fromEntries(Object.entries(o).map(([k, v]) => [k, fn(v)]));
function showEmpire(w, f) {
  const e = f.empire, who = (m) => (m ? { id: m.id, name: m.name } : null);
  return {
    dynasty: e.dynasty, since: e.since, heir: who(heirOf(f)), regent: who(regentOf(w, f)), revenue: R(e.revenue), price: Number(priceLevel(f).toFixed(2)), grain: R(e.grain), guard: R(e.guard), pay: pct(e.pay), method: e.method, delegate: e.delegate,
    budget: each(e.budget, pct), funds: each(e.funds, R), movements: each(e.movements, pct), reach: pct(e.reach), ledger: each(e.ledger.last, R),
    offices: Object.entries(OFFICES).map(([id, o]) => ({ id, name: o.name, grade: o.grade, does: o.does, holder: who(f.members.find((m) => m.office === id)) })),
    edicts: e.edicts.slice(-12).reverse().map((x) => ({ id: x.id, type: x.type, text: wording(w, x), stage: x.stage, by: x.by, until: x.until ?? null, sendable: !!x.sent })),
    prices: Object.fromEntries(Object.keys(EDICTS).map((k) => [k, edictCost(f, k)])),
  };
}
function showColony(w, f, s) {
  const c = s.colony, who = (role) => officer(f, s, role)?.name ?? null;
  return { site: s.id, name: s.name, kind: c.kind, men: R(c.men), women: R(c.women), children: R(c.children), people: R(peopleOf(c)), houses: Math.floor(c.houses), livestock: R(c.livestock), granary: R(c.granary), weapons: R(c.weapons), quartered: R(c.quartered), feedsItself: c.selfSufficient, harvest: c.harvest, sent: c.sent, remit: c.remit, governor: who('governor'), magistrate: who('magistrate'), lost: pct(leak(w, f, s)) };
}
function showAbroad(w, f, g, secret) {
  const spies = f.spies[g.id] || 0, small = g.ai && sitesOf(w, g).length <= 3;
  const known = (x) => x.rank === 'ruler' || x.jail?.by === f.id || x.sway?.by === f.id || (spies >= 0.15 && (x.office || x.house || RANK_LEVEL[x.rank] >= 3)); // without spies you only know who rules there
  return {
    id: g.id, name: g.name, empire: !!g.empire, places: sitesOf(w, g).length, war: atWar(w, f.id, g.id), ally: allied(w, f.id, g.id), favour: pct(likes(g, f.id)), tribePrice: small ? tribePrice(w, f, g) : null,
    ...(secret ? { spies: pct(spies), people: g.members.filter((x) => known(x) && !minor(w, x)).map((x) => ({ id: x.id, name: x.name, style: styleOf(w, g, x), player: x.kind === 'player', hold: x.sway?.by === f.id ? pct(Math.max(0, x.sway.s)) : 0, captive: x.jail?.by === f.id })) } : {}),
  };
}

export function realmOf(w, f, m) {
  const own = sitesOf(w, f), may = mayGive(w, f, m), secret = may.includes('bribe'), p = plotOf(w, f, m), near = new Set(borderFactions(w, f));
  for (const x of w.wars.values()) { if (x.a === f.id) near.add(x.b); if (x.b === f.id) near.add(x.a); }
  if (secret) for (const g of w.factions.values()) if (g.members.some((x) => x.jail?.by === f.id || x.sway?.by === f.id)) near.add(g.id);
  const order = (x) => RANK_LEVEL[x.rank] * 100 + (x.office ? 50 - OFFICES[x.office].grade : 0) + (x.house ? 20 : 0);
  return {
    day: w.tick,
    you: { member: m.id, name: m.name, rank: m.rank, office: m.office ?? null, style: styleOf(w, f, m), sovereign: isSovereign(w, f, m), jailed: m.jail ? { until: m.jail.until, offence: m.jail.offence } : null, post: postOf(w, f, m), may },
    battles: battlesShown(w, f.id).map((b) => ({ ...b, room: duelRoom(w, w.battles.get(b.id), f, m) })), // room: what single combat offers this person there
    nation: { panicLaw: panicLawOf(f), faithless: f.faithless > w.tick ? f.faithless : null, id: f.id, name: f.name, rank: rankOf(own.length), leader: f.leader, treasury: R(f.treasury), cohesion: R(f.cohesion), justice: R(f.justice), places: own.length, capital: f.capital, laws: f.laws, memberCap: memberCap(w, f), maxArmies: maxArmies(w, f), inPerson: inPerson(w, f), proclaimAt: PROCLAIM_AT },
    empire: f.empire ? showEmpire(w, f) : null,
    horses: { stock: Math.floor(f.horses || 0), stables: stablesOf(w, f), trainers: f.members.filter((x) => x.job === 'horse_trainer' && !x.jail).length, most: HORSES.most }, // horses.js
    people: [...f.members].sort((a, b) => order(b) - order(a) || a.id - b.id).map((x) => ({
      id: x.id, name: x.name, player: x.kind === 'player', rank: x.rank, style: styleOf(w, f, x), office: x.office ?? null, house: x.house ?? null, age: x.born != null ? ageOf(w, x) : null, child: minor(w, x), skill: pct(x.skill), loyalty: R(x.loyalty), site: x.site,
      fief: x.fief ?? null, guard: R(x.guard || 0), warden: x.warden ?? null, colony: x.colony ?? null, away: x.mission != null, captive: x.jail?.by != null, jailed: !!x.jail,
    })),
    places: own.map((s) => ({ id: s.id, name: s.name, garrison: R(s.garrison), pop: R(s.pop), capital: s.id === f.capital, taken: newlyTaken(w, s), expanded: s.expanded || 0, expandCost: f.empire ? expandCost(f, s) : null, ...keeping(w, s), herd: Math.round(s.herd || 0), pasture: herdCap(s) })),
    colonies: coloniesOf(w, f).map((s) => showColony(w, f, s)),
    // What the nation's spies have told of other nations' places, and, to whoever may send them, who they are and how they stand there.
    intel: f.intel.map((e) => ({ ...e, name: w.sites[e.site].name, ownerName: w.factions.get(e.owner)?.name ?? null, age: w.tick - e.day })),
    agents: may.includes('send_spy') ? agentsOf(f).map((a) => { const g = w.factions.get(a.in), x = g ? memberOf(g, a.id) : null; return { id: a.id, name: a.name, in: a.in, inName: g?.name ?? null, rank: x?.rank ?? null, job: x?.job ?? null, site: x?.site ?? null, siteName: x ? w.sites[x.site]?.name ?? null : null, since: a.since, reports: a.reports, last: a.last, jailed: !!x?.jail }; }) : [],
    armies: armiesOf(w, f.id).map((a) => showArmy(w, f, m, a)),
    proposals: (f.proposals ?? []).map((x) => ({ id: x.id, from: x.from, name: w.factions.get(x.from)?.name ?? null, what: x.what, until: x.until })),
    messengers: [...w.messengers.values()].filter((x) => x.faction === f.id).map((x) => ({ id: x.id, kind: x.kind, site: x.site, to: x.to, hops: x.path.length })),
    abroad: [...near].map((id) => w.factions.get(id)).filter(Boolean).sort((a, b) => a.id - b.id).map((g) => showAbroad(w, f, g, secret)),
    bands: bandsNear(w, f).map((q) => ({ id: q.id, size: q.size, site: q.site, favour: pct(q.favour?.[f.id] || 0), price: bandPrice(w, f, q) })),
    plot: p ? { id: p.id, leads: p.leader === m.id, people: p.people.map((id) => memberOf(f, id)?.name).filter(Boolean), support: pct(p.support), backed: Object.keys(p.backers).length > 0 } : null,
    news: w.events.filter((e) => e.category === 'edict' && e.faction === f.id).slice(-8).reverse().map((e) => ({ day: e.tick, text: e.text })),
    choices: CHOICES,
  };
}
