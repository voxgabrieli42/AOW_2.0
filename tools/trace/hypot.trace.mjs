// Golden trace of V8's Math.hypot across magnitudes, signs and special values (the simulation sorts and compares by it).
import { bits, load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { makeRng } = await load(spec, 'rng');
const r = makeRng(99);

const values = [];
for (let k = -6; k <= 9; k++) for (let i = 0; i < 160; i++) values.push((r.next() - 0.5) * 2 * 10 ** k);
const specials = [0, -0, 5e-324, 1e-300, 1e300, 1.7976931348623157e308, Infinity, -Infinity, NaN, 3, 4, -12, 1000];

const pairs = [];
for (let i = 0; i + 1 < values.length; i += 2) pairs.push([values[i], values[i + 1]]);
for (const a of specials) for (const b of specials) pairs.push([a, b]);
for (let i = 0; i < 200; i++) pairs.push([values[i], values[values.length - 1 - i]]);

const two = pairs.map(([x, y]) => ({ x: bits(x), y: bits(y), h: bits(Math.hypot(x, y)) }));
const three = [];
for (let i = 0; i + 2 < 300; i += 3) {
  const [a, b, c] = [values[i * 7 % values.length], values[(i * 11 + 1) % values.length], values[(i * 13 + 2) % values.length]];
  three.push({ v: [a, b, c].map(bits), h: bits(Math.hypot(a, b, c)) });
}

save(out, { source: 'V8 Math.hypot', node: process.version, two, three });
