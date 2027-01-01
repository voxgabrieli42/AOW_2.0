// The world moves in steps (a day every few seconds) and the map API is asked more often than that.
// The timeline keeps the last steps and gives the picture in between: armies part of the way along their march.
// The picture runs one step behind the news, so an army always has somewhere to be going.
const TRAIL = 8;

export function createTimeline({ keep = 6, fallbackStep = 10 } = {}) {
  const steps = []; // { t, doc, armies: Map id -> army }, oldest first

  // span: how many seconds back the picture may still be asked for (the broadcaster's delay); older steps are forgotten.
  function push(doc, t, span = 0) {
    const last = steps.at(-1);
    if (last && last.doc.seq === doc.seq && last.doc.day === doc.day) return; // asked again, same step of the world
    steps.push({ t, doc, armies: new Map((doc.assets ?? []).filter((a) => a.kind === 'army').map((a) => [a.id, a])) });
    while (steps.length > keep && steps[1].t <= t - span) steps.shift();
  }

  const step = () => (steps.length >= 2 ? Math.min(60, Math.max(2, steps.at(-1).t - steps.at(-2).t)) : fallbackStep);
  const playhead = (now, delay = 0) => now - step() - delay;

  function trail(id, upTo, x, y) {
    const out = [];
    for (let i = Math.max(0, upTo - TRAIL + 1); i <= upTo; i++) {
      const a = steps[i].armies.get(id); if (!a) continue;
      const p = out.at(-1); if (!p || p[0] !== a.x || p[1] !== a.y) out.push([a.x, a.y]);
    }
    const p = out.at(-1); if (!p || p[0] !== x || p[1] !== y) out.push([x, y]);
    return out;
  }

  function at(t) {
    if (!steps.length) return null;
    let i = steps.length - 1; while (i > 0 && steps[i].t > t) i--;
    const from = steps[i], to = steps[i + 1], f = to && t > from.t ? (t - from.t) / (to.t - from.t) : 0;
    const armies = [];
    for (const [id, a] of from.armies) {
      const b = f > 0 ? to.armies.get(id) : null;
      if (f === 0) armies.push({ ...a, alpha: 1, moving: false, heading: null, trail: trail(id, i, a.x, a.y) });
      else if (!b) armies.push({ ...a, alpha: 1 - f, moving: false, heading: null, trail: trail(id, i, a.x, a.y) });
      else {
        const x = a.x + (b.x - a.x) * f, y = a.y + (b.y - a.y) * f, moving = b.x !== a.x || b.y !== a.y;
        armies.push({ ...a, x, y, alpha: 1, moving, heading: moving ? Math.atan2(b.y - a.y, b.x - a.x) : null, trail: trail(id, i, x, y) });
      }
    }
    if (f > 0) for (const [id, b] of to.armies) if (!from.armies.has(id)) armies.push({ ...b, alpha: f, moving: false, heading: null, trail: [[b.x, b.y]] });
    return { doc: from.doc, armies, others: (from.doc.assets ?? []).filter((a) => a.kind !== 'army'), f };
  }

  return { push, at, playhead, step, get length() { return steps.length; } };
}
