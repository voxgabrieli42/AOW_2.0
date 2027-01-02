// Single combat in a battle (docs/mechanics/DUELS.md): who may call whom out and with whose leave, the odds, the exchanges day by day, and what it does to both
// armies. battle.js says when: a duel agreed in the parley is fought before the lines while both armies stand and watch, one in the fight goes on amid it.
// What players are shown (chances, showDuel, duelRoom) only reads the world: it draws no random number and writes nothing.
// Imports from the other modules are used only inside functions (the modules import each other).
import { log, SN, clamp, key, allied } from './sim.js';
import { memberOf, RANK_LEVEL } from './hierarchy.js';
import { retreatArmy } from './armies.js';
import { commands, postOf } from './units.js';
import { groundOf } from './ground.js';
import { hold } from './intrigue.js';
import { armiesIn, battleAt, leaderOf, legendOf, note, record, removeMember, sideOf, HONOUR } from './battle.js';

const fail = (reason) => ({ ok: false, reason });

// ── the numbers ──
export const MARKS = 4, PER_DAY = 5, MOST = 10, DRUM = 7; // what a fighter can take; exchanges in a day, and until night falls on the duel; when the drum falls silent
const LAND = 0.7, HEAVY = 0.25, STEEP = 1.3, READ = 0.2, CHEER = 0.1; // a blow lands, and is a heavy one; what skill, a choice well read and a cheer are worth
const REST = 2, WAIT = 2, HURT_DAYS = 120, FAITHLESS_DAYS = 60, HEART_DAYS = 3;
const BEATS = { p: 'f', f: 'g', g: 'p' }, ANSWER = { p: 'g', f: 'p', g: 'f' }; // press beats feint, feint beats guard, guard beats press
export const WILLS = ['stand', 'hurt', 'honour'], MERCIES = ['spare', 'take', 'kill']; // when a fighter leaves by himself; what he does with one who has fallen
const MERCY = { builder: 'spare', warmonger: 'kill', opportunist: 'take' }, SEEK = { builder: 0.07, warmonger: 0.2, opportunist: 0.1 };

export const might = (m) => m.skill + 0.15 * legendOf(m);
// The chance that the blow that lands is the first one's, by how much better he is. Only + - * / : exp differs in the last bit between V8 and .NET (docs/genesis/PORT.md).
const edge = (d) => { const x = STEEP * d; return 0.5 + (0.5 * x) / (1 + Math.abs(x)); };

const landing = (a, b) => LAND + (a === 'p' ? 0.1 : a === 'g' ? -0.2 : 0) + (b === 'p' ? 0.1 : b === 'g' ? -0.2 : 0); // who presses opens himself, who guards gives nothing away
const reading = (a, b) => (BEATS[a] === b ? READ : BEATS[b] === a ? -READ : 0);
const heavy = (c) => (c === 'p' ? 0.4 : c === 'g' ? 0.1 : HEAVY);
// How a fighter without a plan chooses: by temper, and more carefully when behind. The chance of each of press, guard and feint.
const mood = (temper, behind) => { const p = 0.2 + 0.4 * temper, g = 0.45 - 0.3 * temper + (behind ? 0.15 : 0); return [['p', p], ['g', g], ['f', 1 - p - g]]; };
// What one exchange does between two of even temper: nobody is hurt, or the second loses one or two marks, or the first does.
function exchangeLaw(d, behind0, behind1) {
  const out = [0, 0, 0, 0, 0];
  for (const [a, x] of mood(0.5, behind0)) for (const [b, y] of mood(0.5, behind1)) {
    const c = x * y, land = landing(a, b), first = edge(d + reading(a, b)), ha = heavy(a), hb = heavy(b);
    out[0] += c * (1 - land); out[1] += c * land * first * (1 - ha); out[2] += c * land * first * ha; out[3] += c * land * (1 - first) * (1 - hb); out[4] += c * land * (1 - first) * hb;
  }
  return out;
}
// What becomes of a duel between two of even temper, exactly: the first fells the second (win), falls himself (lose), or still stands when the drum falls
// silent (stand). d: how much better the first is; marks: what each can still take; from: the exchanges fought. This is the meter the players see.
export function chances(d, marks, mounted = false, from = 0) {
  const thrown = edge(d / 2), laws = [exchangeLaw(d, true, false), exchangeLaw(d, false, false), exchangeLaw(d, false, true)], out = { win: 0, lose: 0, stand: from < DRUM ? 0 : 1 };
  const table = () => Array.from({ length: marks[0] + 1 }, () => new Array(marks[1] + 1).fill(0)); let now = table(); now[marks[0]][marks[1]] = 1;
  for (let n = from; n < MOST; n++) {
    const next = table(), put = (a, b, v) => { if (b <= 0) out.win += v; else if (a <= 0) out.lose += v; else next[a][b] += v; };
    for (let a = 1; a <= marks[0]; a++) for (let b = 1; b <= marks[1]; b++) {
      const c = now[a][b]; if (c === 0) continue;
      if (mounted && n === 0) { put(a, b - 1, c * thrown); put(a - 1, b, c * (1 - thrown)); continue; } // the charge
      const l = laws[a < b ? 0 : a > b ? 2 : 1]; put(a, b, c * l[0]); put(a, b - 1, c * l[1]); put(a, b - 2, c * l[2]); put(a - 1, b, c * l[3]); put(a - 2, b, c * l[4]);
    }
    now = next; if (n + 1 === DRUM) out.stand = 1 - out.lose;
  }
  return out;
}
const fair = (c) => c.win / (c.win + c.lose);

// ── who ──
const fallenAs = (b, i, m) => b.fallen.find((x) => x.id === m.id && x.faction === b.sides[i].faction);
const GONE = ['down', 'maimed', 'taken', 'dead'];
// Who of a side can fight: the generals of its armies there and the people of the court who serve in them. Not who is locked up, has left this battle or lies wounded.
export function fightersOf(w, b, i) {
  const f = w.factions.get(b.sides[i].faction), out = []; if (!f) return out;
  for (const army of armiesIn(w, b, i)) for (const [id, as] of [[army.general, 'general'], ...(army.units ?? []).flatMap((u) => [[u.leader?.member, 'leader'], ...(u.men ?? []).map((x) => [x, 'soldier'])])]) {
    const m = id != null ? memberOf(f, id) : null;
    if (m && !m.jail && !b.sides[i].out?.includes(m.id) && !GONE.includes(fallenAs(b, i, m)?.state) && !out.some((x) => x.m === m)) out.push({ m, army, as });
  }
  return out;
}
const stationOf = (x) => (x.m.rank === 'ruler' ? 3 : (x.as === 'general' && !x.army.detached) || RANK_LEVEL[x.m.rank] >= 3 ? 2 : x.as === 'soldier' ? 0 : 1); // whoever leads a detachment leads a unit
const marksOf = (w, b, i, m) => Math.max(2, MARKS - (fallenAs(b, i, m)?.wounds.length ?? 0) - (m.hurt > w.tick ? 1 : 0)); // wounds of this battle, and an old one not healed
const ridden = (w, b, x, y) => groundOf(w.sites[b.site]).beasts >= 0.8 && x.as !== 'soldier' && y.as !== 'soldier'; // both have horses, and the ground lets them charge
const odds = (w, b, i, x, y) => chances(might(x.m) - might(y.m), [marksOf(w, b, i, x.m), marksOf(w, b, 1 - i, y.m)], ridden(w, b, x, y)); // x of side i against y of the other

// The two of a duel: 0 the one who called, 1 the one who was called.
const sideAt = (d, k) => (k === 0 ? d.by : 1 - d.by), idAt = (d, k) => (k === 0 ? d.from : d.to);
export const running = (d) => !!d && d.answer === true && d.exchange != null && d.over == null; // being fought
export const agreed = (d) => !!d && d.answer === true && d.exchange == null && d.over == null; // in the parley, for when the orders are given
const open = (d) => !!d && d.over == null && (d.answer == null || d.answer === true);
const both = (w, b, d) => [0, 1].map((k) => fightersOf(w, b, sideAt(d, k)).find((x) => x.m.id === idAt(d, k))); // undefined: not there any more
const nationAt = (w, b, d, k) => w.factions.get(b.sides[sideAt(d, k)].faction);
const nameAt = (w, b, d, k) => { const f = nationAt(w, b, d, k); return d.names?.[k] ?? (f && memberOf(f, idAt(d, k))?.name) ?? b.fallen.find((x) => x.id === idAt(d, k) && x.faction === b.sides[sideAt(d, k)].faction)?.name ?? null; };

// Whether somebody is away from their troops: in single combat now, or gone from this battle. Their army then fights without them.
export function awayFrom(b, army, id) {
  const i = b ? sideOf(b, army.faction) : -1; if (i < 0 || id == null) return false;
  return !!b.sides[i].out?.includes(id) || (running(b.duel) && idAt(b.duel, b.duel.by === i ? 0 : 1) === id);
}
export const fervour = (w, b, army) => { const i = b ? sideOf(b, army.faction) : -1; return i >= 0 && b.sides[i].heart > w.tick ? 1.1 : 1; }; // troops whose weaker champion outlasted the drum

// ── what the two armies feel ──
const stir = (armies, by) => { for (const a of armies) a.morale = clamp(a.morale + by, 0, 100); };
const alongside = (w, b, i) => [...w.armies.values()].filter((a) => a.site === b.site && a.faction !== b.sides[i].faction && a.mission !== 'return' && allied(w, a.faction, b.sides[i].faction)); // allies who stand there too
const weight = (w, b, i) => armiesIn(w, b, i).reduce((s, a) => s + a.troops * (0.5 + a.morale / 200), 0);
const losing = (w, b, i) => weight(w, b, i) < 0.75 * weight(w, b, 1 - i);

// ── the challenge ──
const brief = ({ by, from, to, names, answer, day, winner, loser, fate, kept, amid, over, end }) => JSON.parse(JSON.stringify({ by, from, to, names, answer, day, winner, loser, fate, kept, amid, over, end }));
// One calls another out. In the fight (amid) for the two alone; before it, between the two who lead: the army of whoever falls withdraws.
export function offer(w, b, i, me, them, amid) {
  if (b.duel) { (b.duels ||= []).push(brief(b.duel)); if (b.duels.length > 8) b.duels.shift(); }
  b.duel = { by: i, from: me.m.id, to: them.m.id, names: [me.m.name, them.m.name], answer: null, day: w.tick, ...(amid ? { amid: true, until: w.tick + WAIT } : {}) };
  note(w, b, amid ? `${me.m.name} rode out between the lines and called ${them.m.name} to single combat` : `${me.m.name} challenged ${them.m.name} to single combat: the army of whoever falls withdraws`);
  if (them.m.kind !== 'player') answer(w, b, accepts(w, b, i, me, them)); // whoever nobody plays answers at once
  else log(w, 'challenge', `${me.m.name} challenged ${them.m.name} to single combat at ${SN(w, b.site)}`, { a: b.sides[i].faction, b: b.sides[1 - i].faction, site: b.site }); // a player has to hear of it
  return { ok: true };
}
const faithless = (w, b, i) => w.factions.get(b.sides[i].faction)?.faithless > w.tick;
function accepts(w, b, i, me, them) { // the bolder, the worse the odds they take, and only the bold meet somebody of a lower station; a general who is losing has less to lose
  return !faithless(w, b, i) && (stationOf(me) >= stationOf(them) || them.m.temper > 0.5) && fair(odds(w, b, 1 - i, them, me)) >= 0.5 - 0.3 * them.m.temper - (losing(w, b, 1 - i) ? 0.1 : 0);
}
// Whether it is a shame for them (of side i) to refuse me. Not for a ruler, whose life is not theirs to stake, nor somebody far better, of a lower station, or of
// a nation that does not keep its word.
const shameful = (w, b, i, me, them) => them.m.rank !== 'ruler' && !faithless(w, b, 1 - i) && stationOf(me) >= stationOf(them) && fair(odds(w, b, i, them, me)) >= 0.35;
export function answer(w, b, yes) {
  const d = b.duel, i = 1 - d.by, me = fightersOf(w, b, d.by).find((x) => x.m.id === d.from), them = fightersOf(w, b, i).find((x) => x.m.id === d.to), name = them?.m.name ?? d.names?.[1] ?? 'The other side';
  if (yes && (!me || !them)) yes = false;
  d.answer = yes;
  if (yes) { note(w, b, `${name} accepted`); if (d.amid) begin(w, b); return; }
  d.over = w.tick; d.end = 'refused'; const shame = me && them && shameful(w, b, i, me, them);
  note(w, b, shame ? `${name} refused; their own troops saw it` : `${name} refused, and nobody thought less of them for it`);
  if (shame) stir([them.army], -4);
}
export function unanswered(w, b) {
  const d = b.duel, f = nationAt(w, b, d, 1), here = [...(w.accounts?.values() ?? [])].some((a) => a.online && a.faction === f?.id && a.member === d.to);
  if (here) return answer(w, b, false); // they were there and kept silent
  d.over = w.tick; d.end = 'unanswered'; note(w, b, `Nobody answered for ${nameAt(w, b, d, 1) ?? 'the other side'}`);
}

// ── the fight ──
export function begin(w, b) {
  const d = b.duel, two = both(w, b, d); if (!two[0] || !two[1]) return part(w, b, 'broken off');
  const full = two.map((x, k) => marksOf(w, b, sideAt(d, k), x.m)), mounted = ridden(w, b, two[0], two[1]), q = fair(chances(might(two[0].m) - might(two[1].m), full, mounted));
  d.exchange = 0; d.began = w.tick; d.full = full; d.marks = [...full]; d.mounted = mounted; d.weaker = q < 0.4 ? 0 : q > 0.6 ? 1 : null; d.blows = [];
  d.plans ||= [null, null]; d.wills ||= [null, null]; d.mercies ||= [null, null]; d.cheers = [null, null];
  // Nobody's own choice goes by temper: the bold stand to the end, the timid run when badly hurt, the others leave when honour lets them.
  for (const k of [0, 1]) { const m = two[k].m; d.wills[k] ??= m.kind === 'player' ? 'honour' : m.temper > 0.6 ? 'stand' : m.temper < 0.2 ? 'hurt' : 'honour'; d.mercies[k] ??= MERCY[nationAt(w, b, d, k).archetype] ?? 'take'; }
  note(w, b, d.amid ? `The lines opened round ${two[0].m.name} and ${two[1].m.name}` : `Both armies stood back to watch ${two[0].m.name} and ${two[1].m.name}`);
}
const habit = (d, k) => { const l = d.blows.slice(-3), c = l[0]?.[2 + k]; return l.length === 3 && c && l.every((x) => x[2 + k] === c) ? c : null; }; // what somebody has done three times running
function choose(w, d, k, m) { // the plan of whoever made one; the others fight by their temper, and the better they are the sooner they read who repeats himself
  const plan = d.plans[k]; if (plan) return plan[(d.exchange % PER_DAY) % plan.length];
  const seen = habit(d, 1 - k); if (seen && w.rng.chance(m.skill)) return ANSWER[seen];
  const [press, guard] = mood(m.temper, d.marks[k] < d.marks[1 - k]), r = w.rng.next(); return r < press[1] ? 'p' : r < press[1] + guard[1] ? 'g' : 'f';
}
function exchange(w, d, two) {
  const better = might(two[0].m) - might(two[1].m);
  if (d.mounted) { // they charge until one is thrown: skill counts for half. Then the other gets down too
    const k = w.rng.chance(edge(better / 2)) ? 1 : 0; d.mounted = false; d.thrown = k; d.marks[k] -= 1; d.blows.push([1 - k, 1]); d.exchange++; return;
  }
  const c = [choose(w, d, 0, two[0].m), choose(w, d, 1, two[1].m)], loud = [0, 1].map((k) => (d.cheers[k] != null && d.exchange < d.cheers[k] + PER_DAY ? CHEER : 0));
  d.exchange++;
  if (!w.rng.chance(landing(c[0], c[1]))) { d.blows.push([null, 0, c[0], c[1]]); return; }
  const k = w.rng.chance(edge(better + reading(c[0], c[1]) + loud[0] - loud[1])) ? 0 : 1, marks = w.rng.chance(heavy(c[k])) ? 2 : 1;
  d.marks[1 - k] -= marks; d.blows.push([k, marks, c[0], c[1]]);
}
const free = (d, k) => d.exchange >= DRUM && d.weaker !== 1 - k; // may leave with honour: the drum is silent, and they are not the stronger
const leaves = (d, k) => d.wills[k] === 'now' || (d.wills[k] === 'hurt' && d.marks[k] <= 1 && d.marks[k] < d.marks[1 - k]) || (d.wills[k] === 'honour' && free(d, k) && d.marks[k] <= d.marks[1 - k]);

// A day of it.
export function stepDuel(w, b) {
  const d = b.duel; if (!open(d)) return;
  if (d.answer == null) { if (d.until == null ? b.stage === 'fight' : w.tick >= d.until) unanswered(w, b); return; } // terms nobody answered lapse when the fight begins
  if (d.exchange == null) return;
  const two = both(w, b, d); if (!two[0] || !two[1]) return part(w, b, 'broken off'); // an army was routed, or somebody was taken away
  for (const k of [0, 1]) {
    const f = nationAt(w, b, d, k), desperate = f.ai && two[k].m.kind !== 'player' && d.marks[k] <= 1 && d.marks[k] < d.marks[1 - k];
    if (d.strike === k || (desperate && w.rng.chance((1 - (HONOUR[f.archetype] ?? 0.8)) * 0.35))) return breakIn(w, b, k, two);
    const chief = memberOf(f, two[k].army.general) ?? two[k].m; if (d.cheers[k] == null && chief.kind !== 'player' && d.marks[k] < d.marks[1 - k]) d.cheers[k] = d.exchange; // where no player commands, the troops cheer whoever is behind
  }
  for (let n = 0; n < PER_DAY; n++) {
    for (const k of [0, 1]) if (leaves(d, k)) return withdraw(w, b, k, two);
    exchange(w, d, two);
    for (const k of [0, 1]) if (d.marks[k] <= 0) return fall(w, b, k, two);
    if (d.exchange >= MOST) return nightfall(w, b, two);
  }
}

// ── how it ends ──
function close(w, d, end) { d.over = w.tick; d.end = end; d.answer = 'fought'; }
function part(w, b, end) { const d = b.duel; close(w, d, end); note(w, b, `The duel of ${nameAt(w, b, d, 0) ?? 'one'} and ${nameAt(w, b, d, 1) ?? 'the other'} was broken off`); }
export const breakOff = (w, b) => { if (open(b.duel)) part(w, b, 'broken off'); }; // the battle ended round them
// What the marks of a duel leave behind: a wound for every two, less what is bound up after a quick victory.
function bindUp(w, b, i, m, lost, bound) {
  const n = Math.floor(Math.max(0, lost - bound) / 2);
  if (n) { const r = record(w, b, i, m); for (let j = 0; j < n; j++) r.wounds.push({ day: w.tick, type: j % 2 ? 'blunt' : 'cut' }); } else if (bound > lost) fallenAs(b, i, m)?.wounds.pop();
}
const leaveField = (b, i, id) => { (b.sides[i].out ||= []).push(id); };

function withdraw(w, b, k, two) {
  const d = b.duel, i = sideAt(d, k), j = 1 - i, honour = free(d, k), [me, them] = [two[k], two[1 - k]];
  for (const q of [0, 1]) bindUp(w, b, sideAt(d, q), two[q].m, d.full[q] - d.marks[q], 0);
  close(w, d, honour ? 'honour' : 'fled');
  if (honour) {
    if (d.weaker === k) { b.sides[i].heart = w.tick + HEART_DAYS; stir([me.army], 5); note(w, b, `${me.m.name} had outlasted the drum against ${them.m.name} and rode back with honour; the troops roared`); }
    else note(w, b, `The drum had fallen silent: ${me.m.name} and ${them.m.name} parted with honour`);
    return;
  }
  d.winner = them.m.id; d.loser = me.m.id; leaveField(b, i, me.m.id); stir(armiesIn(w, b, i), -8); stir(alongside(w, b, i), -4); stir(armiesIn(w, b, j), 4);
  note(w, b, `${me.m.name} turned and fled from ${them.m.name}; both armies saw it`);
  settle(w, b, 1 - k, `${me.m.name} fled from single combat with ${them.m.name}`);
}
// The duel in which somebody of a nation who passes the test is now: the battle, which of the two they are, and the two.
export function duelOf(w, f, test) {
  for (const b of w.battles?.values() ?? []) if (running(b.duel)) for (const k of [0, 1]) {
    if (b.sides[sideAt(b.duel, k)].faction !== f.id) continue; const two = both(w, b, b.duel); if (two[0] && two[1] && test(two[k])) return { b, k, two };
  }
  return null;
}
export const BUSY = 'not in the middle of a duel'; // nobody gives a fighter another post before it is over
// Whoever is told to lead the troops away, or leaves them, in the middle of a duel leaves the duel: at: what duelOf found.
export const forsake = (w, at) => { if (at) withdraw(w, at.b, at.k, at.two); };
function nightfall(w, b, two) {
  const d = b.duel; for (const q of [0, 1]) bindUp(w, b, sideAt(d, q), two[q].m, d.full[q] - d.marks[q], 0);
  close(w, d, 'night'); note(w, b, `Night fell and the gongs called both back: neither ${two[0].m.name} nor ${two[1].m.name} had yielded`);
  if (d.weaker != null) { const i = sideAt(d, d.weaker); b.sides[i].heart = w.tick + HEART_DAYS; stir([two[d.weaker].army], 5); }
}

function fall(w, b, k, two) {
  const d = b.duel, i = sideAt(d, k), j = 1 - i, loser = two[k], winner = two[1 - k], f = nationAt(w, b, d, k), g = nationAt(w, b, d, 1 - k), mercy = d.mercies[1 - k];
  close(w, d, 'fall'); d.winner = winner.m.id; d.loser = loser.m.id;
  const carried = loser.m.kind === 'player' || loser.m.rank === 'ruler'; // their guard carries them off, always
  const slain = !carried && w.rng.chance(0.35 + (loser.m.hurt > w.tick ? 0.2 : 0)); // the last blow itself; else they lie at the winner's mercy
  d.fate = carried ? 'maimed' : slain || mercy === 'kill' ? 'killed' : mercy === 'take' ? 'taken' : 'maimed';
  const r = record(w, b, i, loser.m); for (const type of ['cut', 'cut', 'blunt']) r.wounds.push({ day: w.tick, type }); r.state = d.fate === 'killed' ? 'dead' : d.fate;
  if (d.fate === 'killed') { r.died = w.tick; r.cause = 'cut'; }
  bindUp(w, b, j, winner.m, d.full[1 - k] - d.marks[1 - k], d.exchange <= PER_DAY ? 2 : 1); // the faster the victory, the more wounds are seen to
  leaveField(b, i, loser.m.id); stir([loser.army], -6); stir(armiesIn(w, b, i), -4); stir(armiesIn(w, b, j), 6); stir(alongside(w, b, i), -2); stir(alongside(w, b, j), 3);
  if (d.fate === 'killed') { if (!slain) f.grudge[g.id] = (f.grudge[g.id] || 0) + 1; removeMember(w, f, loser.m); } // killing one who lay beaten is not forgotten
  else { loser.m.hurt = w.tick + HURT_DAYS; if (d.fate === 'taken') { if (loser.army.general === loser.m.id) loser.army.general = null; hold(w, g, f, loser.m); } }
  const how = { killed: 'was killed', maimed: carried ? 'was carried off by their guard' : 'was spared', taken: 'was taken prisoner' }[d.fate];
  note(w, b, `${winner.m.name} felled ${loser.m.name}, who ${how}`);
  settle(w, b, 1 - k, `${winner.m.name} felled ${loser.m.name} in single combat, and ${loser.m.name} ${how}`);
}
// The news of a victory; and before the fight, whether the beaten side keeps the terms and withdraws. k: the winner.
function settle(w, b, k, text) {
  const d = b.duel, i = sideAt(d, 1 - k), f = nationAt(w, b, d, 1 - k), g = nationAt(w, b, d, k), war = w.wars.get(key(f.id, g.id)), keeps = !d.amid && w.rng.chance(HONOUR[f.archetype] ?? 0.8);
  log(w, 'duel', `At ${SN(w, b.site)}, ${text}${d.amid ? '' : keeps ? `; ${f.name} withdrew as agreed` : `; ${f.name} broke the terms and fought on`}`, { a: g.id, b: f.id, site: b.site });
  if (war?.score) war.score[g.id] += 2;
  if (d.amid) return; d.kept = keeps; if (keeps) { for (const a of armiesIn(w, b, i)) retreatArmy(w, a.id); return; }
  f.cohesion = clamp(f.cohesion - 8, 0, 100); stir(armiesIn(w, b, 1 - i), 5); if (war?.score) war.score[g.id] += 3;
  log(w, 'terms_broken', `${f.name} broke the terms of the duel at ${SN(w, b.site)}`, { faction: f.id, site: b.site });
}
// The worst disgrace: troops fall on the other side's fighter in the middle of a duel. k: whose troops.
function breakIn(w, b, k, two) {
  const d = b.duel, i = sideAt(d, k), j = 1 - i, f = nationAt(w, b, d, k), g = nationAt(w, b, d, 1 - k), prey = two[1 - k], war = w.wars.get(key(f.id, g.id));
  close(w, d, 'broken in'); d.foul = k; note(w, b, `Troops of ${f.name} fell on ${prey.m.name} in the middle of the duel`);
  bindUp(w, b, i, two[k].m, d.full[k] - d.marks[k], 0); const left = d.marks[1 - k] - 3;
  if (left <= 0) { // cut down by many: nobody's victory
    const dies = prey.m.kind !== 'player' && prey.m.rank !== 'ruler' && w.rng.chance(0.5), r = record(w, b, j, prey.m);
    for (const type of ['cut', 'cut', 'blunt']) r.wounds.push({ day: w.tick, type }); r.state = dies ? 'dead' : 'maimed'; d.loser = prey.m.id; d.fate = dies ? 'killed' : 'maimed'; leaveField(b, j, prey.m.id);
    if (dies) { r.died = w.tick; r.cause = 'cut'; removeMember(w, g, prey.m); } else prey.m.hurt = w.tick + HURT_DAYS;
  } else bindUp(w, b, j, prey.m, d.full[1 - k] - left, 0);
  stir(armiesIn(w, b, i), -25); stir(alongside(w, b, i), -12); stir(armiesIn(w, b, j), 10); // their own troops are ashamed, the others furious
  f.cohesion = clamp(f.cohesion - 8, 0, 100); f.faithless = w.tick + FAITHLESS_DAYS; g.grudge[f.id] = (g.grudge[f.id] || 0) + 1; if (war?.score) war.score[g.id] += 3;
  log(w, 'duel_foul', `${f.name} broke into the duel of ${two[k].m.name} and ${prey.m.name} at ${SN(w, b.site)}`, { a: f.id, b: g.id, site: b.site });
}

// ── generals whom nobody plays ──
const spent = (w, b) => b.duel && w.tick - (b.duel.over ?? b.duel.day) < REST; // the lines have only just closed after the last one
const refusedBefore = (b, i, from, to) => [...(b.duels ?? []), b.duel].some((x) => x && x.by === i && x.from === from && x.to === to && x.answer === false);
export const daring = (w, b, i, me, them) => !faithless(w, b, 0) && !faithless(w, b, 1) && fair(odds(w, b, i, me, them)) >= 0.4; // who would offer terms before the fight
// Now and then one looks for a duel in the fight: the fiercer the nation and the man, and the worse the battle goes.
export function seekDuel(w, b) {
  if (open(b.duel) || spent(w, b) || faithless(w, b, 0) || faithless(w, b, 1)) return;
  for (const i of [0, 1]) {
    const f = w.factions.get(b.sides[i].faction); if (!f?.ai) continue;
    const mine = fightersOf(w, b, i).filter((x) => x.as === 'general' && x.m.kind !== 'player'), theirs = fightersOf(w, b, 1 - i).filter((x) => x.as === 'general'), bad = losing(w, b, i); let best = null;
    for (const me of mine) for (const them of theirs) { if (refusedBefore(b, i, me.m.id, them.m.id)) continue; const q = fair(odds(w, b, i, me, them)); if (!best || q > best.q) best = { me, them, q }; }
    if (!best || !w.rng.chance((SEEK[f.archetype] ?? 0.1) * (0.5 + best.me.m.temper) * (bad ? 1.5 : 1)) || best.q < (bad ? 0.4 : 0.5)) continue;
    offer(w, b, i, best.me, best.them, true); return;
  }
}

// ── orders ──
const armyOf = (w, f, m, o) => { const a = w.armies.get(o.army ?? postOf(w, f, m)?.army); return a && a.faction === f.id ? a : null; }; // the army named, or the one they serve in
// Nobody fights alone without the leave of whoever leads their army. A general whom nobody plays gives it when the odds are fair. Returns why not, or null.
function noLeave(w, b, i, me, them) {
  const f = w.factions.get(b.sides[i].faction), g = me.army.general != null ? memberOf(f, me.army.general) : null, said = b.sides[i].leave; if (!g || g === me.m) return null;
  if (said != null) return said ? null : `${g.name} has forbidden single combat`;
  if (g.kind === 'player') return `${g.name} leads this army: ask them for leave`;
  return fair(odds(w, b, i, me, them)) >= 0.35 ? null : `${g.name} does not give you leave: ${them.m.name} is too strong for you`;
}
const mayLead = (w, b, i, f, m, man) => !!man && (man === m || (man.kind !== 'player' && commands(f, m, fightersOf(w, b, i).find((x) => x.m === man)?.army)));
// The duel this person has a say in: their own, or one fought by a general they command whom nobody plays.
function ownDuel(w, f, m, o) {
  const a = armyOf(w, f, m, o), b = a && battleAt(w, a.site), d = b?.duel; if (!d || !open(d) || d.answer !== true) return { err: 'there is no duel here' };
  const i = sideOf(b, f.id), k = d.by === i ? 0 : 1, man = memberOf(f, idAt(d, k)); if (i < 0) return { err: 'there is no duel here' };
  if (!mayLead(w, b, i, f, m, man)) return { err: 'that is for the one who fights to say' };
  return { b, d, k, i };
}
export const DUEL_COMMANDS = {
  // Before the fight: whoever leads calls out whoever leads the others, with terms. In it: member (default: oneself, or the army's general) calls out target (default: a general of theirs).
  duel: (w, f, m, o) => {
    const a = armyOf(w, f, m, o); if (!a) return fail('not one of your armies'); const b = battleAt(w, a.site); if (!b) return fail('that army is in no battle');
    const i = sideOf(b, f.id); if (i < 0) return fail('that army is in no battle'); const mine = fightersOf(w, b, i), theirs = fightersOf(w, b, 1 - i);
    if (b.stage !== 'fight') {
      if (b.duel) return fail('a duel has already been offered'); if (leaderOf(w, b, i)?.id !== m.id) return fail('only the one who leads the army may challenge');
      const them = theirs.find((x) => x.m.id === leaderOf(w, b, 1 - i)?.id), me = mine.find((x) => x.m === m); return me && them ? offer(w, b, i, me, them, false) : fail('there is nobody to duel');
    }
    if (open(b.duel)) return fail('one duel at a time'); if (spent(w, b)) return fail('the lines have only just closed after the last duel: wait a day');
    const self = mine.find((x) => x.m === m), me = o.member != null ? mine.find((x) => x.m.id === o.member) : self ?? mine.find((x) => x.m.id === a.general); if (!me) return fail('that person cannot fight a duel here now');
    const them = o.target != null ? theirs.find((x) => x.m.id === o.target) : theirs.find((x) => x.as === 'general'); if (!them) return fail('there is nobody to duel');
    if (me.m !== m && me.m.kind === 'player') return fail('that is for the one who fights to say'); if (me.m !== m && !commands(f, m, me.army)) return fail('you do not command that army');
    if (refusedBefore(b, i, me.m.id, them.m.id)) return fail('they have refused you already'); const no = commands(f, m, me.army) ? null : noLeave(w, b, i, me, them); if (no) return fail(no);
    return offer(w, b, i, me, them, true);
  },
  answer_duel: (w, f, m, o) => {
    const a = armyOf(w, f, m, o), b = a && battleAt(w, a.site); if (!b?.duel || b.duel.answer != null || b.duel.over != null) return fail('nobody has challenged you');
    if (b.duel.to !== m.id || sideOf(b, f.id) !== 1 - b.duel.by) return fail('the challenge is not for you'); answer(w, b, o.on === true); return { ok: true };
  },
  // order: up to five of p (press), g (guard) and f (feint), an exchange each, again every day, or 'temper' for no plan; as: when to leave; method: what to do with
  // the other if they fall.
  duel_plan: (w, f, m, o) => {
    const at = ownDuel(w, f, m, o); if (at.err) return fail(at.err); const { d, k } = at;
    if (o.order != null && o.order !== 'temper' && !/^[pgf]{1,5}$/.test(o.order)) return fail('a plan is one to five of p (press), g (guard) and f (feint)');
    if (o.as != null && !WILLS.includes(o.as)) return fail(`as: ${WILLS.join(', ')}`); if (o.method != null && !MERCIES.includes(o.method)) return fail(`method: ${MERCIES.join(', ')}`);
    if (o.order != null) (d.plans ||= [null, null])[k] = o.order === 'temper' ? null : o.order; if (o.as != null) (d.wills ||= [null, null])[k] = o.as; if (o.method != null) (d.mercies ||= [null, null])[k] = o.method; return { ok: true };
  },
  duel_withdraw: (w, f, m, o) => { const at = ownDuel(w, f, m, o); if (at.err) return fail(at.err); if (at.d.exchange == null) return fail('it has not begun'); at.d.wills[at.k] = 'now'; return { ok: true, honour: free(at.d, at.k) }; },
  // Help without a blow: another commander, or whoever leads the troops, has them cheer. Once.
  duel_cheer: (w, f, m, o) => {
    const a = armyOf(w, f, m, o), b = a && battleAt(w, a.site), d = b?.duel; if (!running(d) || sideOf(b, f.id) < 0) return fail('there is no duel here'); const k = d.by === sideOf(b, f.id) ? 0 : 1;
    if (!commands(f, m, a)) return fail('you do not command that army'); if (idAt(d, k) === m.id) return fail('you have your hands full'); if (d.cheers[k] != null) return fail('the troops have cheered already');
    d.cheers[k] = d.exchange; note(w, b, `The troops of ${f.name} beat their weapons for ${nameAt(w, b, d, k)}`); return { ok: true };
  },
  duel_strike: (w, f, m, o) => {
    const a = armyOf(w, f, m, o), b = a && battleAt(w, a.site), d = b?.duel; if (!running(d) || sideOf(b, f.id) < 0) return fail('there is no duel here'); if (!commands(f, m, a)) return fail('you do not command that army');
    if (o.force !== true) return fail('to fall on a duellist is the worst disgrace: say force if you mean it'); d.strike = d.by === sideOf(b, f.id) ? 0 : 1; return { ok: true };
  },
  duel_leave: (w, f, m, o) => {
    const a = armyOf(w, f, m, o), b = a && battleAt(w, a.site), i = b ? sideOf(b, f.id) : -1; if (i < 0) return fail('that army is in no battle'); if (!commands(f, m, a)) return fail('you do not command that army');
    b.sides[i].leave = o.on === true; return { ok: true };
  },
};

// ── what is shown ──
export function showDuel(w, b, d = b.duel) { // what everybody on the field sees: not the plans
  if (!d) return null; const fought = d.exchange != null;
  return {
    by: b.sides[d.by].faction, from: d.from, to: d.to, answer: d.answer, winner: d.winner ?? null, fate: d.fate ?? null, kept: d.kept ?? null,
    names: [nameAt(w, b, d, 0), nameAt(w, b, d, 1)], amid: !!d.amid, day: d.day, until: d.answer == null && d.over == null ? d.until ?? null : null, end: d.end ?? (d.answer === 'fought' ? 'fall' : d.answer === false ? 'refused' : null), // a duel of a save made before this file has no end written down
    fight: fought ? { exchange: d.exchange, most: MOST, drum: DRUM, marks: d.marks.map((x) => Math.max(0, x)), full: d.full, mounted: d.mounted, thrown: d.thrown ?? null, weaker: d.weaker, blows: d.blows } : null,
  };
}
const pct = (v) => Math.round(100 * v);
// What the officers of one side need to call somebody out, answer or lead a duel, as person m may see it.
export function duelRoom(w, b, f, m) {
  const i = sideOf(b, f.id); if (i < 0 || b.result) return null; const mine = fightersOf(w, b, i), theirs = fightersOf(w, b, 1 - i), d = b.duel, k = d ? (d.by === i ? 0 : 1) : null;
  const say = (running(d) || agreed(d)) && mayLead(w, b, i, f, m, memberOf(f, idAt(d, k))), called = !!d && d.answer == null && d.over == null && d.by !== i && d.to === m.id, caller = called && theirs.find((x) => x.m.id === d.from), me = called && mine.find((x) => x.m === m);
  return {
    ours: mine.map((x) => ({ id: x.m.id, name: x.m.name, as: x.as, army: x.army.id, might: pct(might(x.m)), marks: marksOf(w, b, i, x.m), you: x.m === m, may: x.m === m || (x.m.kind !== 'player' && commands(f, m, x.army)) })),
    theirs: theirs.map((y) => ({ id: y.m.id, name: y.m.name, as: y.as, rank: y.m.rank, troops: Math.round(y.army.troops), marks: marksOf(w, b, 1 - i, y.m),
      odds: mine.map((x) => { const c = odds(w, b, i, x, y); return { id: x.m.id, win: pct(c.win), lose: pct(c.lose), stand: pct(c.stand), refused: refusedBefore(b, i, x.m.id, y.m.id), leave: x.m === m && !commands(f, m, x.army) ? noLeave(w, b, i, x, y) : null }; }) })),
    ready: b.stage === 'fight' && !open(d) && !spent(w, b), called, shame: caller && me ? shameful(w, b, i, caller, me) : null, // shame: whether refusing costs something
    plan: say ? { order: d.plans?.[k] ?? null, as: d.wills?.[k] ?? null, method: d.mercies?.[k] ?? null, honour: d.exchange != null && free(d, k) } : null,
    cheer: running(d) && d.cheers[k] == null, leave: b.sides[i].leave ?? null,
  };
}
