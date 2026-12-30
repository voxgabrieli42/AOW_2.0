// The places a nation holds, as their own people see them. A magistrate keeps each one: a notable of the place, or somebody of the court sent to
// keep it, and the governor of a place keeps it themselves. A place taken by force has to be held: while it is occupied, a garrison short of what
// holding it takes lets it grow restless, until it rises. And an army that crosses the land of a nation at peace with it makes war on it there.
// Imports from sim.js and hierarchy.js are used only inside functions (the modules import each other).
import { log, SN, clamp, atWar, allied, declareWar, newcomer, shielded, lordOf, reindex } from './sim.js';
import { memberOf, onSiteCaptured } from './hierarchy.js';
import { isSovereign, minor } from './empire.js';
import { personName } from './names.js';
import { BUSY, duelOf } from './duel.js';

export const OCCUPIED = 180; // days after it was taken that a place is occupied
export const RISES = 10; // the unrest at which an occupied place rises
const fail = (reason) => ({ ok: false, reason });

// The troops it takes to hold a place: a few, and more where more people live.
export const holdOf = (s) => Math.round(4 + s.pop * 0.03);
export const occupied = (w, s) => s.owner != null && s.conquered != null && w.tick - s.conquered < OCCUPIED;

// Who keeps a place for its nation, as { name, skill, loyalty, member }: its governor, or the member sent to keep it, or else its notable.
export function magistrateOf(w, s) {
  const f = s.owner != null ? w.factions.get(s.owner) : null; if (!f || !s.magistrate) return null;
  const sent = s.magistrate.member != null ? memberOf(f, s.magistrate.member) : null;
  const m = f.members.find((x) => x.rank === 'governor' && x.site === s.id && !x.jail) ?? (sent && !sent.jail && sent.site === s.id ? sent : null);
  return m ? { name: m.name, skill: m.skill, loyalty: m.loyalty, member: m.id } : { name: s.magistrate.name, skill: s.magistrate.skill, loyalty: s.magistrate.loyalty, member: null };
}

// A notable of the place who serves its new masters. Those of a place just taken serve them less gladly.
function notable(w, s) {
  const taken = occupied(w, s);
  return { name: personName(w.rng), skill: w.rng.range(0.3, 0.8), loyalty: Math.round(w.rng.range(taken ? 25 : 45, taken ? 55 : 75)), since: w.tick };
}

export function stepCities(w) {
  for (const s of w.sites) {
    const f = s.owner != null ? w.factions.get(s.owner) : null;
    if (!f) { delete s.magistrate; delete s.unrest; continue; }
    if (!s.magistrate) s.magistrate = notable(w, s);
    const sent = s.magistrate.member != null ? memberOf(f, s.magistrate.member) : null;
    if (s.magistrate.member != null && (!sent || sent.site !== s.id)) delete s.magistrate.member; // they left, or left the nation
    if ((w.tick + s.id) % 30 === 0) { // a notable serves as gladly as the nation holds together, and less where it came by force
      const want = 40 + 0.4 * f.cohesion - (occupied(w, s) ? 20 : 0);
      s.magistrate.loyalty = clamp(s.magistrate.loyalty + (want - s.magistrate.loyalty) * 0.2, 0, 100);
    }
    if (!occupied(w, s)) { delete s.unrest; continue; }
    const hold = holdOf(s);
    if (s.garrison >= hold) { if (s.unrest) s.unrest = Math.max(0, s.unrest - 0.5); continue; }
    s.unrest = (s.unrest || 0) + (1 - s.garrison / hold) * (1.5 - magistrateOf(w, s).skill);
    if (s.unrest >= RISES) rise(w, s, f);
  }
}

// An occupied place throws off its masters: back to the nation it was taken from if that one is still at war with them, or free.
function rise(w, s, f) {
  const back = s.from != null && w.factions.has(s.from) && atWar(w, s.from, f.id) ? w.factions.get(s.from) : null;
  log(w, 'revolt', `${SN(w, s.id)} rose against ${f.name}${back ? ` and went back to ${back.name}` : ' and threw off its masters'}`, { a: back?.id, b: f.id, site: s.id });
  onSiteCaptured(w, f, s);
  s.owner = back ? back.id : null; s.garrison = Math.round(s.pop * 0.02);
  delete s.unrest; delete s.conquered; delete s.from; delete s.magistrate;
  if (f.capital === s.id) { const rest = w.sites.filter((x) => x.owner === f.id); if (rest.length) f.capital = rest.reduce((m, x) => (x.pop > m.pop ? x : m), rest[0]).id; }
  reindex(w);
}

// ───────────── Garrison duty ─────────────
// Troops of an army that stays in a place of its own nation go into its garrison, or come out of it.
export function station(w, army, n) {
  const s = w.sites[army.site];
  if (s.owner !== army.faction) return fail('only in a place of your own');
  if (!(n >= 1)) return fail('how many?');
  const k = Math.min(n, army.troops - 3); if (k < 1) return fail('the army has nobody to spare');
  if (army.horses) { const f = w.factions.get(army.faction), back = army.horses - Math.floor(army.horses * (army.troops - k) / army.troops + 0.5); army.horses -= back; f.horses = (f.horses || 0) + back; } // their horses go to the stables
  army.troops -= k; s.garrison += k; return { ok: true, troops: Math.round(k) };
}
export function muster(w, army, n) {
  const s = w.sites[army.site];
  if (s.owner !== army.faction) return fail('only in a place of your own');
  if (!(n >= 1)) return fail('how many?');
  const k = Math.min(n, s.garrison * 0.8); if (k < 1) return fail('the garrison cannot spare anybody');
  s.garrison -= k; army.troops += k; return { ok: true, troops: Math.round(k) };
}

// ───────────── Borders ─────────────
// Whether an army may be ordered across the land of nation o, which it is at peace with: never that of a nation that is protected.
export const crossable = (w, army, o) => { const g = w.factions.get(o); return !!g && !newcomer(w, g) && !shielded(g); };
// The army has come into the land of a nation it was at peace with: that nation goes to war with it, and the garrison of the place meets it.
// A nation it serves or rules lets it pass.
export function actOfWar(w, army, here) {
  const f = w.factions.get(army.faction), g = w.factions.get(here.owner);
  if (!g || atWar(w, f.id, g.id) || allied(w, f.id, g.id) || lordOf(w, f.id) === g.id || lordOf(w, g.id) === f.id) return false;
  if (newcomer(w, f)) f.protectedUntil = w.tick; // crossing somebody's land gives up your own protection
  if (!declareWar(w, g.id, f.id, { reason: 'trespass' })) return false;
  log(w, 'trespass', `${f.name}'s army crossed into the land of ${g.name} at ${SN(w, here.id)}: an act of war`, { a: f.id, b: g.id, site: here.id });
  return true;
}

// ───────────── Orders ─────────────
const keeps = (w, f, m, s) => isSovereign(w, f, m) || m.rank === 'steward' || (m.rank === 'governor' && m.site === s.id); // who decides who keeps a place
export const CITY_COMMANDS = {
  // Send one of your people to keep a place as its magistrate. The notable of the place gives way to them, and keeps it again when they go.
  appoint_magistrate: (w, f, m, o) => {
    const s = w.sites[o.site]; if (!s || s.owner !== f.id) return fail('not one of your places');
    if (!keeps(w, f, m, s)) return fail('the ruler, the steward or the governor of the place decides who keeps it');
    const t = memberOf(f, o.member); if (!t) return fail('unknown member');
    if (t.rank === 'ruler' || t.rank === 'governor' || minor(w, t) || t.jail) return fail(t.jail ? 'that person is locked up' : t.rank === 'governor' ? 'a governor keeps their own province' : 'not that person');
    if (duelOf(w, f, (x) => x.m === t)) return fail(BUSY);
    if (w.sites.some((x) => x !== s && x.magistrate?.member === t.id)) return fail('they keep another place');
    s.magistrate ??= notable(w, s); s.magistrate.member = t.id; t.site = s.id; t.order = null;
    log(w, 'magistrate', `${f.leader} sent ${t.name} to keep ${SN(w, s.id)} as its magistrate`, { faction: f.id, site: s.id });
    return { ok: true };
  },
  dismiss_magistrate: (w, f, m, o) => {
    const s = w.sites[o.site]; if (!s || s.owner !== f.id) return fail('not one of your places');
    if (!keeps(w, f, m, s)) return fail('the ruler, the steward or the governor of the place decides who keeps it');
    if (s.magistrate?.member == null) return fail('its notable keeps it');
    delete s.magistrate.member; return { ok: true };
  },
};
