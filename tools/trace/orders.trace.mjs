// Golden trace of the orders a player gives (hierarchy.js issueOrder and the command tables of empire.js, intrigue.js, colonies.js,
// units.js and battle.js). In a grown world it gives a battery of orders, records each one as given (with the ids it chose), its
// answer, and the hash of every day after each batch; C# gives the same orders and must get the same answers and the same days.
import { load, save } from './common.mjs';
import { dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step, issueOrder, sitesOf, borderFactions } = await load(spec, 'sim');

const w = createWorld({ seed: 7, bots: 3 });
const WARMUP = 400;
for (let t = 0; t < WARMUP; t++) step(w);

const entries = [];
const order = (faction, o) => { const result = issueOrder(w, faction.id, o); entries.push({ faction: faction.id, order: o, result }); return result; };
const days = (n) => { const hashes = []; let last = w.seq; for (let i = 0; i < n; i++) { step(w); hashes.push(hash(dayText(w, last))); last = w.seq; } entries.push({ days: n, hashes }); };
const bySize = () => [...w.factions.values()].sort((a, b) => sitesOf(w, b).length - sitesOf(w, a).length);
const ruler = (f) => f.members.find((m) => m.rank === 'ruler');
const free = (f, skip = []) => f.members.find((m) => m.rank !== 'ruler' && !m.jail && !skip.includes(m.id) && !m.office && !m.house);
const other = (f) => sitesOf(w, f).find((s) => s.id !== f.capital);

// ── a big nation, a scripted player and a neighbour ──
let f = bySize()[0];
const bot = [...w.factions.values()].find((x) => x.bot) ?? bySize()[1];
const g = w.factions.get(borderFactions(w, f)[0]) ?? bySize()[1];

// ── the court and the law ──
for (const x of [f, bot]) {
  const a = free(x), b = free(x, [a?.id]), c = free(x, [a?.id, b?.id]);
  order(x, { type: 'assign_job', member: a?.id, job: 'merchant' });
  order(x, { type: 'assign_job', member: a?.id, job: 'astronaut' });
  order(x, { type: 'fire', member: b?.id });
  order(x, { type: 'jail', member: b?.id, days: 15, offence: 'theft' });
  order(x, { type: 'release', member: b?.id });
  order(x, { type: 'promote', member: c?.id, rank: 'officer' });
  order(x, { type: 'promote', member: c?.id, rank: 'governor', site: other(x)?.id });
  order(x, { type: 'demote', member: c?.id, rank: 'member' });
  order(x, { type: 'promote', member: a?.id, rank: 'marshal' });
  order(x, { type: 'set_law', offence: 'trespass', punishment: 'jail' });
  order(x, { type: 'set_law', offence: 'trespass', punishment: 'jail' });
  order(x, { type: 'set_law', actor: c?.id, offence: 'theft', punishment: 'none' });
  order(x, { type: 'recruit', name: 'Trace Recruit of the Long Road Who Has A Name Too Long', kind: 'player' });
  order(x, { type: 'build', site: x.capital, building: 'farm' });
  order(x, { type: 'build', site: x.capital, building: 'spaceport' });
  const to = other(x); if (to) order(x, { type: 'reinforce', from: x.capital, to: to.id, amount: 3 });
  order(x, { type: 'expel', member: b?.id });
  order(x, { type: 'summon_dragons' });
  order(x, { type: 'set_panic_law', punishment: 'execute' });
}
days(6);

// ── armies and their units ──
f = w.factions.get(f.id) ?? bySize()[0];
const raised = order(f, { type: 'raise_army', from: f.capital, amount: 24, kit: { ladders: 2, medicine: true, dogs: 1 }, levy: true });
order(f, { type: 'raise_army', from: f.capital, amount: 10, kit: { rockets: 3 } });
order(f, { type: 'raise_army', from: f.capital, amount: 1 });
const army = raised.ok ? raised.army : [...w.armies.values()].find((a) => a.faction === f.id)?.id;
const near = army != null ? w.sites[w.armies.get(army).site].neighbors[0] : null;
order(f, { type: 'unit_order', army, order: 'hold' });
order(f, { type: 'unit_order', army, order: 'dance' });
const units = army != null ? (w.armies.get(army).units ?? []) : [];
const u0 = units[0]?.id;
order(f, { type: 'name_unit', army, unit: u0, name: 'The Trace Guard' });
order(f, { type: 'split_unit', army, unit: u0, amount: 4 });
const u1 = army != null ? w.armies.get(army).units?.at(-1)?.id : null;
order(f, { type: 'special_unit', army, unit: u1 });
order(f, { type: 'merge_units', army, unit: u0, with: u1 });
const soldier = free(f);
order(f, { type: 'serve_unit', army, member: soldier?.id });
order(f, { type: 'lead_unit', army, unit: u0, member: free(f, [soldier?.id])?.id });
order(f, { type: 'detach_unit', army, unit: u0 });
order(f, { type: 'march_army', army, to: near });
days(5);
order(f, { type: 'retreat_army', army });
const det = [...w.armies.values()].find((a) => a.faction === f.id && a.detached)?.id;
order(f, { type: 'join_armies', army, with: det });
order(f, { type: 'war_cry', army });
order(f, { type: 'duel', army });
order(f, { type: 'answer_duel', army, on: true });
days(8);
order(f, { type: 'disband_army', army });
// a battle in progress, if there is one: its general's war cry
const fight = [...(w.battles?.values() ?? [])].find((b) => b.stage === 'fight' && !b.result);
if (fight) {
  const side = fight.sides[0], a = side.armies.map((id) => w.armies.get(id)).find((x) => x && x.general != null), fx = w.factions.get(side.faction);
  if (a && fx) order(fx, { type: 'war_cry', army: a.id, actor: a.general });
}
days(5);

// ── an empire ──
f = bySize().find((x) => x.empire) ?? bySize()[0];
if (!f.empire) order(f, { type: 'proclaim_empire' });
const ch = free(f), tr = free(f, [ch?.id]);
order(f, { type: 'appoint_office', member: ch?.id, office: 'chancellor' });
order(f, { type: 'appoint_office', member: tr?.id, office: 'treasurer' });
order(f, { type: 'appoint_office', member: tr?.id, office: 'grand_vizier' });
order(f, { type: 'set_budget', war: 40, cities: 30, politics: 20 });
order(f, { type: 'set_budget', war: 90, cities: 30, politics: 20 });
order(f, { type: 'set_pay', amount: 120 });
order(f, { type: 'set_recruitment', method: 'examination' });
order(f, { type: 'recruit_official' });
order(f, { type: 'delegate', on: false });
order(f, { type: 'issue_edict', edict: 'proclamation', text: 'Let the roads be repaired, and the caravans be guarded.' });
order(f, { type: 'issue_edict', edict: 'public_works' });
order(f, { type: 'issue_edict', edict: 'condemn', target: g.id });
order(f, { type: 'sponsor_movement', movement: 'reform', amount: 30 });
order(f, { type: 'expand_city', site: f.capital });
const kin = f.members.find((m) => m.house === 'prince' || m.house === 'kin');
order(f, { type: 'name_heir', member: kin?.id });
const outsider = free(f, [ch?.id, tr?.id]);
order(f, { type: 'adopt', member: outsider?.id });
const estate = sitesOf(w, f).find((s) => s.id !== f.capital && !s.colony);
order(f, { type: 'enfeoff', member: outsider?.id, site: estate?.id });
order(f, { type: 'assign_warden', member: free(f, [ch?.id, tr?.id, outsider?.id])?.id, site: estate?.id });
order(f, { type: 'call_banners' });
days(12);
const edict = f.empire?.edicts.find((e) => e.sent);
order(f, { type: 'send_edict', id: edict?.id, faction: g.id });
order(f, { type: 'send_envoy', member: kin?.id, faction: g.id, proposal: 'trade' });
order(f, { type: 'revoke_fief', member: outsider?.id });
order(f, { type: 'dismiss_office', member: tr?.id });
order(f, { type: 'declare_war', faction: g.id });
order(f, { type: 'answer_proposal', id: 1, on: false });
days(10);

// ── secrets ──
const target = g.members.find((m) => m.rank !== 'ruler' && !m.jail && m.kind !== 'player');
order(f, { type: 'send_spies', faction: g.id });
order(f, { type: 'bribe', faction: g.id, member: target?.id, amount: 120 });
order(f, { type: 'threaten', faction: g.id, member: target?.id });
order(f, { type: 'abduct', faction: g.id, member: target?.id });
order(f, { type: 'agitate', faction: g.id, amount: 60 });
order(f, { type: 'gift', faction: g.id, amount: 40 });
const band = [...w.squads.values()][0];
if (band) order(f, { type: 'gift', band: band.id, amount: 25 });
if (band) order(f, { type: 'enlist', band: band.id, means: 'gold' });
order(f, { type: 'enlist', faction: g.id, means: 'goodwill' });
const plotter = free(f, [ch?.id, tr?.id]);
order(f, { type: 'conspire', actor: plotter?.id });
const plot = [...w.plots.values()].find((p) => p.faction === f.id);
order(f, { type: 'join_plot', actor: free(f, [plotter?.id, ch?.id, tr?.id])?.id, id: plot?.id });
order(f, { type: 'fund_plot', actor: plotter?.id });
order(f, { type: 'rise', actor: plotter?.id });
order(f, { type: 'leave_plot', actor: plotter?.id });
days(8);
const captive = g.members.find((m) => m.jail?.by === f.id);
if (captive) order(f, { type: 'release_captive', faction: g.id, member: captive.id, as: 'puppet' });
const mine = f.members.find((m) => m.jail?.by != null);
if (mine) order(f, { type: 'ransom', member: mine.id });

// ── colonies ──
const farm = sitesOf(w, f).find((s) => s.id !== f.capital && !s.colony && !f.members.some((m) => m.fief === s.id));
order(f, { type: 'found_colony', site: farm?.id, kind: 'farm', amount: 12 });
order(f, { type: 'found_colony', site: farm?.id, kind: 'orchard' });
order(f, { type: 'appoint_colony', site: farm?.id, member: free(f, [ch?.id, tr?.id])?.id, role: 'magistrate' });
order(f, { type: 'quarter_troops', site: farm?.id, amount: 2 });
order(f, { type: 'set_remittance', site: farm?.id, on: false });
order(f, { type: 'give_livestock', site: farm?.id, amount: 5 });
days(20);

save(out, { source: 'strategic-server hierarchy.js issueOrder', node: process.version, seed: 7, bots: 3, warmup: WARMUP, entries });
