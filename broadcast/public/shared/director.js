// The director: looks at the war map and decides what the broadcast shows.
// A shot is a place to look at (x, y, radius in map units) with a score: battles first, the fight above the parley
// and the big battle above the small one; then armies on the march; the whole map when nothing else is going on.
// The director holds a shot for the cut time, then moves on to the best one that has not just been shown.
const STAGE = { fight: 100, orders: 75, parley: 65 };
const MARCH = { siege: 50, attack: 45, return: 25 };
const VERB = { siege: 'marcha a sitiar', attack: 'marcha sobre', return: 'vuelve a' };
const MIN_HOLD = 4;   // seconds a shot is held whatever happens
const BREAKING = 40;  // how much better another shot must be to interrupt this one

export function shotsOf(doc) {
  const sites = new Map((doc.sites ?? []).map((s) => [s.id, s])), names = new Map((doc.factions ?? []).map((f) => [f.id, f.name]));
  const atWar = (a, b) => (doc.wars ?? []).some((w) => (w.a === a && w.b === b) || (w.a === b && w.b === a));
  const shots = [], fought = new Set();

  for (const b of doc.battles ?? []) {
    const site = sites.get(b.site); if (b.result || !site) continue;
    fought.add(b.site);
    const troops = (b.sides ?? []).reduce((n, s) => n + (s.troops || 0), 0);
    shots.push({ key: `battle:${b.id}`, kind: 'battle', score: (STAGE[b.stage] ?? 60) + 10 * Math.log10(1 + troops), x: site.x, y: site.y, radius: 75, battle: b.id, armies: [], title: b.name });
  }

  const marches = new Map(); // nation and place marched on -> the armies going there
  for (const a of doc.assets ?? []) {
    if (a.kind !== 'army' || !a.mission || a.mission === 'idle') continue;
    const to = sites.get(a.target); if (!to) continue;
    const left = Math.hypot(a.x - to.x, a.y - to.y);
    if (left < 5 || (fought.has(a.target) && left < 40)) continue; // arrived, or already inside the battle's shot
    const key = `march:${a.faction}:${a.target}`;
    if (!marches.has(key)) marches.set(key, { to, faction: a.faction, armies: [] });
    marches.get(key).armies.push(a);
  }
  for (const [key, m] of marches) {
    const xs = [m.to.x, ...m.armies.map((a) => a.x)], ys = [m.to.y, ...m.armies.map((a) => a.y)];
    const x0 = Math.min(...xs), x1 = Math.max(...xs), y0 = Math.min(...ys), y1 = Math.max(...ys);
    const troops = m.armies.reduce((n, a) => n + (a.troops || 0), 0), lead = m.armies.reduce((p, a) => ((MARCH[a.mission] ?? 35) > (MARCH[p.mission] ?? 35) ? a : p));
    const war = m.to.owner != null && atWar(m.faction, m.to.owner);
    shots.push({
      key, kind: 'march', score: (MARCH[lead.mission] ?? 35) + 6 * Math.log10(1 + troops) + (war ? 15 : 0),
      x: (x0 + x1) / 2, y: (y0 + y1) / 2, radius: Math.max(80, Math.hypot(x1 - x0, y1 - y0) / 2 + 40),
      armies: m.armies.map((a) => a.id), title: `${names.get(m.faction) ?? '?'} ${VERB[lead.mission] ?? 'marcha a'} ${m.to.name}`,
    });
  }

  shots.sort((a, b) => b.score - a.score || (a.key < b.key ? -1 : 1));
  const size = doc.size || 1000;
  shots.push({ key: 'overview', kind: 'overview', score: 15, x: size / 2, y: size / 2, radius: size / 2, armies: [], title: '' });
  return shots;
}

function pinned(doc, shots, settings) {
  if (settings.mode === 'overview') return shots.at(-1);
  if (settings.mode === 'free') { const f = settings.free ?? { x: 500, y: 500, radius: 250 }; return { key: 'free', kind: 'free', score: 0, x: f.x, y: f.y, radius: f.radius, armies: [], title: '' }; }
  if (settings.mode === 'battle') return shots.find((s) => s.key === `battle:${settings.target}`) ?? null;
  if (settings.mode === 'army') {
    const a = (doc.assets ?? []).find((x) => x.kind === 'army' && x.id === settings.target); if (!a) return null;
    const nation = (doc.factions ?? []).find((f) => f.id === a.faction)?.name ?? '?';
    return { key: `army:${a.id}`, kind: 'army', score: 0, x: a.x, y: a.y, radius: 90, armies: [a.id], title: a.general ? `${a.general} · ${nation}` : nation };
  }
  return null;
}

// The shot with this key as this copy of the map shows it, or null. A stage that is told what is on air (by the
// server's director) uses this to find where to look.
export function shotByKey(doc, key, settings = {}) {
  if (typeof key !== 'string' || !key) return null;
  if (key === 'free') return pinned(doc, [], { ...settings, mode: 'free' });
  if (key.startsWith('army:')) return pinned(doc, [], { mode: 'army', target: key.slice(5) });
  return shotsOf(doc).find((s) => s.key === key) ?? null;
}

export function createDirector() {
  let current = null, since = 0, forced = false, overviewAt = null;
  const shown = new Map(); // key -> when it was last on air

  // A shot just shown is worth less for a while; the whole map is worth more the longer it has not been seen.
  function worth(shot, now) {
    if (shot.kind === 'overview') return shot.score + Math.min(45, 0.5 * (now - overviewAt));
    const t = shown.get(shot.key);
    return t == null ? shot.score : shot.score * (1 - 0.6 * Math.exp(-(now - t) / 40));
  }
  function show(shot, now) {
    if (shot.key !== current) { current = shot.key; since = now; }
    shown.set(shot.key, now); if (shot.kind === 'overview') overviewAt = now;
    return shot;
  }

  function pick(doc, now, settings = {}) {
    if (overviewAt == null) overviewAt = now;
    const shots = shotsOf(doc), pin = pinned(doc, shots, settings);
    if (pin) { forced = false; return show(pin, now); }

    const on = shots.find((s) => s.key === current), others = shots.filter((s) => s.key !== current);
    const best = others.reduce((p, s) => (p && worth(p, now) >= worth(s, now) ? p : s), null);
    if (!on) { forced = false; return show(best ?? shots[0], now); }
    const held = now - since, due = forced || held >= (settings.cutSeconds ?? 12) || (held >= MIN_HOLD && best && worth(best, now) >= on.score + BREAKING);
    if (due && best) { forced = false; return show(best, now); }
    return show(on, now);
  }

  return { pick, next() { forced = true; }, get current() { return current; } };
}
