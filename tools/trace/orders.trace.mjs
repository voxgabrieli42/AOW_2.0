// Golden trace of the orders a player gives (hierarchy.js issueOrder and the command tables of empire.js, intrigue.js, colonies.js,
// units.js and battle.js). In a grown world it gives a battery of orders, each section to a nation that can carry it out at that moment, so
// the orders that should be accepted are, beside some meant to be refused. It records each order as given (with the ids it chose), its
// answer, the hash of every day after each batch and the event types the orders and the days after them produced; C# gives the same orders
// and must get the same answers and the same days.
import { load, save } from './common.mjs';
import { dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step, issueOrder, sitesOf, borderFactions, atWar, powerOf, RANK_LEVEL } = await load(spec, 'sim');
const { canServe } = await load(spec, 'empire');
const { armiesOf, maxArmies } = await load(spec, 'armies');
const { memberCap } = await load(spec, 'hierarchy');
const { bandsNear } = await load(spec, 'intrigue');
const { coloniesOf } = await load(spec, 'colonies');

const SEED = 17, w = createWorld({ seed: SEED, bots: 3 }); // a world in which every order of OrdersTests.cs can be carried out
const WARMUP = 400;
for (let t = 0; t < WARMUP; t++) step(w);
const counted = { ...w.stats.events };

const entries = [];
const order = (faction, o) => {
  const given = structuredClone(o);
  const result = issueOrder(w, faction.id, o);
  entries.push({ faction: faction.id, order: given, result });
  return result;
};
const days = (n) => { const hashes = []; let last = w.seq; for (let i = 0; i < n; i++) { step(w); hashes.push(hash(dayText(w, last))); last = w.seq; } entries.push({ days: n, hashes }); };
const bySize = () => [...w.factions.values()].sort((a, b) => sitesOf(w, b).length - sitesOf(w, a).length || a.id - b.id);
const plain = (f, skip = []) => f.members.filter((m) => m.rank !== 'ruler' && !m.jail && !m.order && !m.office && !m.house && !m.colony && !skip.includes(m.id));
const lowly = (f, skip = []) => plain(f, skip).find((m) => RANK_LEVEL[m.rank] <= 1);
const able = (f, skip = []) => f.members.filter((m) => m.rank !== 'ruler' && !m.jail && m.mission == null && !m.house && !skip.includes(m.id) && !leads(f, m.id));
const leads = (f, id) => armiesOf(w, f.id).some((a) => a.general === id || (a.units ?? []).some((u) => u.leader?.member === id));
const neighbour = (f) => borderFactions(w, f).map((id) => w.factions.get(id)).find(Boolean) ?? bySize().find((x) => x.id !== f.id);
const other = (f) => sitesOf(w, f).find((s) => s.id !== f.capital);

// ── the court and the law, in the largest nation and in a scripted player's ──
const big = bySize().find((x) => plain(x).filter((m) => RANK_LEVEL[m.rank] <= 1).length >= 4) ?? bySize()[0];
const bot = [...w.factions.values()].find((x) => x.bot && x.id !== big.id) ?? bySize()[1];
for (const x of [big, bot]) {
  const a = lowly(x), b = lowly(x, [a?.id]), c = lowly(x, [a?.id, b?.id]);
  order(x, { type: 'assign_job', member: a?.id, job: 'builder' });
  order(x, { type: 'assign_job', member: a?.id, job: 'astronaut' });
  order(x, { type: 'fire', member: b?.id });
  order(x, { type: 'jail', member: b?.id, days: 15, offence: 'theft' });
  order(x, { type: 'release', member: b?.id });
  order(x, { type: 'promote', member: c?.id, rank: 'officer' });
  order(x, { type: 'promote', member: c?.id, rank: 'governor', site: other(x)?.id });
  order(x, { type: 'demote', member: c?.id, rank: 'member' });
  if (!x.members.some((m) => m.rank === 'marshal')) order(x, { type: 'promote', member: lowly(x, [a?.id, b?.id, c?.id])?.id, rank: 'marshal' });
  const law = x.laws?.trespass === 'jail' ? 'fine' : 'jail';
  order(x, { type: 'set_law', offence: 'trespass', punishment: law });
  order(x, { type: 'set_law', offence: 'trespass', punishment: law });
  order(x, { type: 'set_law', actor: c?.id, offence: 'theft', punishment: 'none' });
  order(x, { type: 'recruit', name: 'Trace Recruit of the Long Road Who Has A Name Too Long', kind: 'player', ...(x.members.length >= memberCap(w, x) && { actor: x.members.find((m) => m.rank === 'ruler').id }) });
  order(x, { type: 'build', site: x.capital, building: 'farm' });
  order(x, { type: 'build', site: x.capital, building: 'spaceport' });
  const to = other(x); if (to) order(x, { type: 'reinforce', from: x.capital, to: to.id, amount: 3 });
  order(x, { type: 'expel', member: b?.id });
  order(x, { type: 'summon_dragons' });
  order(x, { type: 'set_panic_law', punishment: 'execute' });
}
days(6);

// ── an army raised with kit and a levy, and its units ──
let fa = bySize().find((x) => armiesOf(w, x.id).length < maxArmies(w, x));
if (!fa) { fa = bySize()[0]; order(fa, { type: 'disband_army', army: armiesOf(w, fa.id)[0].id }); }
const raised = order(fa, { type: 'raise_army', from: fa.capital, amount: 24, kit: { ladders: 2, medicine: true, dogs: 1 }, levy: true });
order(fa, { type: 'raise_army', from: fa.capital, amount: 10, kit: { rockets: 3 } });
order(fa, { type: 'raise_army', from: fa.capital, amount: 1 });
const army = raised.ok ? raised.army : armiesOf(w, fa.id)[0]?.id;
const unitsOf = () => (army != null ? (w.armies.get(army)?.units ?? []) : []);
const near = army != null ? w.sites[w.armies.get(army).site].neighbors[0] : null;
order(fa, { type: 'unit_order', army, order: 'hold' }); // the army's units are made by the first order that needs them
order(fa, { type: 'unit_order', army, order: 'dance' });
const u0 = unitsOf()[0]?.id;
order(fa, { type: 'unit_order', army, unit: u0, order: 'assault' });
order(fa, { type: 'split_unit', army, unit: u0, amount: 4 });
const u1 = unitsOf().at(-1)?.id;
order(fa, { type: 'split_unit', army, unit: u0, amount: 3 });
const u2 = unitsOf().at(-1)?.id;
order(fa, { type: 'special_unit', army, unit: u1 });
order(fa, { type: 'name_unit', army, unit: u0, name: 'The Trace Guard' });
const soldier = able(fa)[0];
order(fa, { type: 'serve_unit', army, member: soldier?.id });
order(fa, { type: 'lead_unit', army, unit: u1, member: able(fa, [soldier?.id])[0]?.id });
order(fa, { type: 'detach_unit', army, unit: u2 });
const det = armiesOf(w, fa.id).find((a) => a.detached && a.id !== army)?.id;
order(fa, { type: 'join_armies', army, with: det });
order(fa, { type: 'merge_units', army, unit: u0, with: u1 });
order(fa, { type: 'march_army', army, to: near });
days(5);
order(fa, { type: 'retreat_army', army });
order(fa, { type: 'war_cry', army });
days(8);
order(fa, { type: 'disband_army', army });

// ── a battle being fought: its war cry, a challenge and its answer ──
// a challenge is offered while the leaders parley or give their orders, before the fight; a war cry once it has begun
const battle = (stages, fresh = false) => [...(w.battles?.values() ?? [])].find((b) => stages.includes(b.stage) && (!fresh || !b.duel) && b.sides.length >= 2 && b.sides[0].armies.some((id) => w.armies.get(id)?.general != null));
const sides = (b) => {
  const [sa, sb] = b.sides;
  return { fx: w.factions.get(sa.faction), fy: w.factions.get(sb.faction), ax: sa.armies.map((id) => w.armies.get(id)).find((x) => x && x.general != null), ay: sb.armies.map((id) => w.armies.get(id)).find(Boolean) };
};
for (let waited = 0; waited < 60 && !battle(['parley', 'orders'], true); waited++) days(1); // one in which nobody has called anybody out yet
const talks = battle(['parley', 'orders'], true);
if (talks) {
  const { fx, fy, ax, ay } = sides(talks);
  if (fx && ax) order(fx, { type: 'duel', army: ax.id, actor: ax.general });
  if (fy && ay) order(fy, { type: 'answer_duel', army: ay.id, on: true });
}
days(2);
for (let waited = 0; waited < 30 && !battle(['fight']); waited++) days(1);
const fight = battle(['fight']);
if (fight) {
  const { fx, ax } = sides(fight);
  if (fx && ax) order(fx, { type: 'war_cry', army: ax.id, actor: ax.general });
}
days(5);

// ── an empire ──
const fe = [...w.factions.values()].filter((x) => x.empire).sort((a, b) => b.treasury - a.treasury || a.id - b.id)[0] ?? bySize()[0];
if (!fe.empire) order(fe, { type: 'proclaim_empire' });
const ch = plain(fe)[0], tr = plain(fe, [ch?.id])[0];
order(fe, { type: 'appoint_office', member: ch?.id, office: 'chancellor' });
order(fe, { type: 'appoint_office', member: tr?.id, office: 'treasurer' });
order(fe, { type: 'appoint_office', member: tr?.id, office: 'grand_vizier' });
order(fe, { type: 'set_budget', war: 40, cities: 30, politics: 20 });
order(fe, { type: 'set_budget', war: 90, cities: 30, politics: 20 });
order(fe, { type: 'set_pay', amount: 120 });
order(fe, { type: 'set_recruitment', method: 'examination' });
order(fe, { type: 'recruit_official' });
order(fe, { type: 'delegate', on: false });
order(fe, { type: 'issue_edict', edict: 'proclamation', text: 'Let the roads be repaired, and the caravans be guarded.' });
order(fe, { type: 'issue_edict', edict: 'public_works' });
order(fe, { type: 'issue_edict', edict: 'condemn', target: neighbour(fe).id });
order(fe, { type: 'sponsor_movement', movement: 'reform', amount: 30 });
order(fe, { type: 'expand_city', site: fe.capital });
const kin = fe.members.find((m) => m.house === 'prince' || m.house === 'kin');
order(fe, { type: 'name_heir', member: kin?.id });
const outsider = plain(fe, [ch?.id, tr?.id])[0];
order(fe, { type: 'adopt', member: outsider?.id });
const estate = sitesOf(w, fe).find((s) => s.id !== fe.capital && !s.colony && !fe.members.some((m) => m.fief === s.id));
order(fe, { type: 'enfeoff', member: outsider?.id, site: estate?.id });
order(fe, { type: 'assign_warden', member: plain(fe, [ch?.id, tr?.id, outsider?.id])[0]?.id, site: estate?.id });
order(fe, { type: 'call_banners' });
days(12);
const ge = neighbour(fe);
const sent = fe.empire?.edicts.find((e) => e.sent != null);
order(fe, { type: 'send_edict', id: sent?.id ?? fe.empire?.edicts[0]?.id, faction: ge.id });
const envoy = [fe.members.find((m) => m.office === 'envoy_chamberlain'), kin, ...plain(fe)].find((m) => m && canServe(w, fe, m)); // somebody free to go
order(fe, { type: 'send_envoy', member: envoy?.id, faction: ge.id, proposal: 'trade' });
order(fe, { type: 'revoke_fief', member: outsider?.id });
order(fe, { type: 'dismiss_office', member: tr?.id });
if (!atWar(w, fe.id, ge.id)) order(fe, { type: 'declare_war', faction: ge.id });
const proposal = fe.proposals?.[0];
order(fe, { type: 'answer_proposal', id: proposal?.id ?? 1, on: true });
days(10);

// ── secrets ──
const fs = [...w.factions.values()].filter((x) => !x.empire).sort((a, b) => b.treasury - a.treasury || a.id - b.id)[0] ?? bySize()[0];
const gs = borderFactions(w, fs).map((id) => w.factions.get(id)).filter(Boolean).sort((x, y) => powerOf(w, x) - powerOf(w, y) || x.id - y.id)[0] ?? neighbour(fs); // the weakest, who may fear a threat
const target = gs.members.find((m) => m.rank !== 'ruler' && !m.jail && m.kind !== 'player');
order(fs, { type: 'send_spies', faction: gs.id });
order(fs, { type: 'bribe', faction: gs.id, member: target?.id, amount: 120 });
order(fs, { type: 'gift', faction: gs.id, amount: 40 });
order(fs, { type: 'agitate', faction: gs.id, amount: 60 });
days(15); // the spy network grows
order(fs, { type: 'threaten', faction: gs.id, member: target?.id });
order(fs, { type: 'abduct', faction: gs.id, member: target?.id });
const fb = bySize().find((x) => bandsNear(w, x).length > 0 && x.treasury > 100);
const band = fb ? bandsNear(w, fb)[0] : null;
if (band) order(fb, { type: 'gift', band: band.id, amount: 25 });
if (band) order(fb, { type: 'enlist', band: band.id, means: 'gold' });
const tribe = borderFactions(w, fs).map((id) => w.factions.get(id)).find((x) => x && !atWar(w, fs.id, x.id));
if (tribe) order(fs, { type: 'enlist', faction: tribe.id, means: 'goodwill' });
const fp = bySize().find((x) => sitesOf(w, x).length >= 3 && plain(x).length >= 2 && ![...w.plots.values()].some((p) => p.faction === x.id)) ?? fs; // large enough to split
const plotter = plain(fp)[0];
order(fp, { type: 'conspire', actor: plotter?.id });
const plot = [...w.plots.values()].find((p) => p.faction === fp.id);
order(fp, { type: 'join_plot', actor: plain(fp, [plotter?.id])[0]?.id, id: plot?.id });
order(fp, { type: 'fund_plot', actor: plotter?.id });
order(fp, { type: 'rise', actor: plotter?.id });
order(fp, { type: 'leave_plot', actor: plotter?.id });
days(8);
const captive = gs.members.find((m) => m.jail?.by === fs.id);
if (captive) order(fs, { type: 'release_captive', faction: gs.id, member: captive.id, as: 'puppet' });
const mine = fs.members.find((m) => m.jail?.by != null);
if (mine) order(fs, { type: 'ransom', member: mine.id });

// ── colonies ──
const inland = (f) => sitesOf(w, f).find((s) => s.id !== f.capital && !s.colony && !f.members.some((m) => m.fief === s.id) && s.neighbors.every((n) => w.sites[n].owner === f.id));
const room = (x) => x.empire && coloniesOf(w, x).length < Math.max(1, Math.floor(sitesOf(w, x).length / 4)); // only an empire founds colonies, one for every four places
const fc = bySize().find((x) => room(x) && x.treasury > 200 && inland(x)) ?? bySize().find(room) ?? bySize()[0];
const farm = inland(fc) ?? sitesOf(w, fc).find((s) => s.id !== fc.capital && !s.colony);
const donor = [...w.factions.values()].filter((x) => x !== fc).sort((x, y) => y.treasury - x.treasury || x.id - y.id)[0];
if (fc.treasury < 300 && donor) order(donor, { type: 'gift', faction: fc.id, amount: 300 }); // a friend pays for the settlers
order(fc, { type: 'found_colony', site: farm?.id, kind: 'farm', amount: 12 });
order(fc, { type: 'found_colony', site: farm?.id, kind: 'orchard' });
order(fc, { type: 'appoint_colony', site: farm?.id, member: plain(fc)[0]?.id, role: 'magistrate' });
order(fc, { type: 'quarter_troops', site: farm?.id, amount: 2 });
order(fc, { type: 'set_remittance', site: farm?.id, on: false });
order(fc, { type: 'give_livestock', site: farm?.id, amount: 5 });
days(20);

const produced = Object.keys(w.stats.events).filter((t) => w.stats.events[t] > (counted[t] ?? 0)).sort();
const accepted = [...new Set(entries.filter((e) => e.order && e.result.ok).map((e) => e.order.type))].sort();
save(out, { source: 'strategic-server hierarchy.js issueOrder', node: process.version, seed: SEED, bots: 3, warmup: WARMUP, accepted, produced, entries });
