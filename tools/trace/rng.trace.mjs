// Golden trace of strategic-server/src/rng.js: draws, helpers and saved state for awkward seeds.
import { bits, load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { makeRng } = await load(spec, 'rng');

const seeds = [0, 1, 2, 42, 123456789, 2147483647, 2147483648, 4294967295, 4294967303, -1, -123456, 7.9];
const cases = seeds.map((seed) => {
  const r = makeRng(seed);
  const state0 = r.getState();
  const next = Array.from({ length: 64 }, () => bits(r.next()));
  const stateAfter = r.getState();
  const ints = Array.from({ length: 32 }, (_, i) => r.int(i + 1));
  const ranges = Array.from({ length: 16 }, (_, i) => bits(r.range(-i * 3.5, i * 7.25 + 1)));
  const chances = Array.from({ length: 16 }, (_, i) => r.chance(i / 16));
  const items = Array.from({ length: 10 }, (_, i) => i);
  const picks = Array.from({ length: 16 }, () => r.pick(items));
  const emptyPick = r.pick([]) === undefined;
  const shuffled = r.shuffle([...items]);
  const mid = r.getState();
  const resumedFrom = makeRng(1);
  resumedFrom.setState(mid);
  const resumed = Array.from({ length: 8 }, () => bits(resumedFrom.next()));
  const continued = Array.from({ length: 8 }, () => bits(r.next()));
  return { seed, state0, stateAfter, next, ints, ranges, chances, picks, emptyPick, shuffled, mid, resumed, continued };
});

const setStates = [3.9, -2.5, 4294967301, -4294967301, 2147483648, NaN, Infinity].map((v) => {
  const r = makeRng(5);
  r.setState(v);
  return { value: Number.isFinite(v) ? v : String(v), state: r.getState(), next: bits(r.next()) };
});

save(out, { source: 'strategic-server/src/rng.js', cases, setStates });
