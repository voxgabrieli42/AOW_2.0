// Golden trace of V8's ** (fdlibm's pow, not correctly rounded): integer powers of 1.1 like the ageing of the imperial house, square
// roots and squares, and random bases and exponents across magnitudes and signs.
import { bits, load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { makeRng } = await load(spec, 'rng');
const r = makeRng(2024);

const pairs = [];
for (let n = -40; n <= 200; n++) pairs.push([1.1, n]);
for (let i = 0; i < 3000; i++) pairs.push([1 + r.next() * 400, 0.5], [(r.next() - 0.5) * 2e3, 2]);
for (let k = -8; k <= 8; k++) for (let i = 0; i < 600; i++) pairs.push([r.next() * 10 ** k, (r.next() - 0.5) * 60]);
for (let i = 0; i < 3000; i++) pairs.push([(r.next() - 0.5) * 50, Math.round((r.next() - 0.5) * 80)]);
for (let i = 0; i < 2000; i++) pairs.push([1 + (r.next() - 0.5) * 1e-6, (r.next() - 0.5) * 1e10]);
const specials = [0, -0, 1, -1, 0.5, -0.5, 2, -2, 5e-324, 2.2250738585072014e-308, 1e300, -1e300, Infinity, -Infinity, NaN, 3, 0.1];
for (const a of specials) for (const b of specials) pairs.push([a, b]);

save(out, { source: 'V8 **', node: process.version, pairs: pairs.map(([x, y]) => ({ x: bits(x), y: bits(y), p: bits(x ** y) })) });
