// The canonical text of a world for the parity harness, the same that WorldJson.Canonical writes in C#: the save format of
// persist.js (Maps as {"__map": [...]}, Sets as {"__set": [...]}, no bySite, no _mods), keys sorted except in the dictionaries whose
// insertion order the simulation depends on, null and undefined left out, NaN and the infinities as words.
import { createHash } from 'node:crypto';

const ORDERED = new Set(['laws', 'unpunished', 'byOffence', 'budget', 'funds', 'movements', 'now', 'last', 'dead', 'kit', 'buildings']);
const num = (v) => (Number.isFinite(v) ? String(v) : Number.isNaN(v) ? 'NaN' : v > 0 ? 'Infinity' : '-Infinity');

export function canon(v, key = '') {
  if (v === null || v === undefined || typeof v === 'function') return undefined;
  if (typeof v === 'number') return num(v);
  if (typeof v === 'string') return JSON.stringify(v);
  if (typeof v === 'boolean') return v ? 'true' : 'false';
  if (v instanceof Map) return `{"__map":[${[...v.entries()].map(([k, x]) => `[${canon(k) ?? 'null'},${canon(x) ?? 'null'}]`).join(',')}]}`;
  if (v instanceof Set) return `{"__set":[${[...v].map((x) => canon(x) ?? 'null').join(',')}]}`;
  if (Array.isArray(v)) return `[${v.map((x) => canon(x) ?? 'null').join(',')}]`;
  let keys = Object.keys(v).filter((k) => k !== '_mods' && k !== 'session');
  if (!(ORDERED.has(key) || key === 'events')) keys = keys.sort();
  const parts = [];
  for (const k of keys) { const c = canon(v[k], k); if (c !== undefined) parts.push(`${JSON.stringify(k)}:${c}`); }
  return `{${parts.join(',')}}`;
}

// The world as the harness compares it each day: the save without the event log (whose new entries are compared apart) and with
// each chronicle naming its events by number.
export function parityState(w) {
  const { rng, bySite, events, chronicle, ...rest } = w;
  const chron = new Map([...chronicle.entries()].map(([id, c]) => [id, { ...c, events: c.events.map((e) => e.seq) }]));
  return `{"rngState":${num(rng.getState())},"world":${canon({ ...rest, chronicle: chron })}}`;
}

// One day of a run: the state, the events logged since the last day, and how many the log holds.
export function dayText(w, lastSeq) {
  const fresh = w.events.filter((e) => e.seq > lastSeq);
  return `${parityState(w)}\n${canon(fresh)}\n${w.events.length}`;
}

export const hash = (text) => createHash('sha256').update(text, 'utf8').digest('hex').slice(0, 16);
