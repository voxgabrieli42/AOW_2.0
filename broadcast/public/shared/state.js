// What the controller can change about the picture. The server keeps one of these and every stage follows it.
// applyPatch takes whatever arrives from outside and lets through only what the stage can show.
export const MODES = ['auto', 'battle', 'army', 'overview', 'free'];
export const LAYERS = ['territory', 'names', 'trails', 'caravans', 'card', 'nations', 'ticker'];

export const DEFAULT_STATE = Object.freeze({
  rev: 1,            // goes up with every change, so a stage knows there is something new
  cuts: 0,           // goes up each time the controller asks for the next shot
  mode: 'auto',      // auto: the director chooses; battle, army: pinned to target; overview; free: the controller's own camera
  target: null,      // a battle's number or an army's id
  zoom: 1,           // on top of the director's framing
  cutSeconds: 12,    // how long the director holds a shot
  delaySeconds: 0,   // how far behind the war the picture runs, against players watching their enemies on the stream
  free: Object.freeze({ x: 500, y: 500, radius: 250 }),
  layers: Object.freeze(Object.fromEntries(LAYERS.map((k) => [k, true]))),
});

const clamp = (v, lo, hi, old) => (typeof v === 'number' && Number.isFinite(v) ? Math.min(hi, Math.max(lo, v)) : old);
const targetOf = (v) => (Number.isSafeInteger(v) ? v : typeof v === 'string' && /^[\w:-]{1,64}$/.test(v) ? v : null);

export function applyPatch(prev, patch) {
  if (!patch || typeof patch !== 'object' || Array.isArray(patch)) return prev;
  const next = {
    rev: prev.rev, cuts: prev.cuts + (patch.cut === true ? 1 : 0),
    mode: MODES.includes(patch.mode) ? patch.mode : prev.mode,
    target: 'target' in patch ? targetOf(patch.target) : prev.target,
    zoom: clamp(patch.zoom, 0.25, 4, prev.zoom),
    cutSeconds: clamp(patch.cutSeconds, 4, 120, prev.cutSeconds),
    delaySeconds: clamp(patch.delaySeconds, 0, 900, prev.delaySeconds),
    free: { ...prev.free }, layers: { ...prev.layers },
  };
  if (patch.free && typeof patch.free === 'object') {
    next.free = { x: clamp(patch.free.x, 0, 1000, prev.free.x), y: clamp(patch.free.y, 0, 1000, prev.free.y), radius: clamp(patch.free.radius, 20, 700, prev.free.radius) };
  }
  if (patch.layers && typeof patch.layers === 'object') for (const k of LAYERS) if (typeof patch.layers[k] === 'boolean') next.layers[k] = patch.layers[k];
  if (JSON.stringify(next) === JSON.stringify({ ...prev, free: { ...prev.free }, layers: { ...prev.layers } })) return prev;
  next.rev = prev.rev + 1;
  return next;
}
