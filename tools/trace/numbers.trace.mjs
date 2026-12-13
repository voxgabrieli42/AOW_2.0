// Golden trace of the number conversions the strategic server leans on: Number#toString, Number#toFixed and Math.round.
import { bits, load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { makeRng } = await load(spec, 'rng');
const r = makeRng(7);

const values = [0, -0, 1, -1, 0.5, -0.5, 1.5, 2.5, -2.5, 0.49999999999999994, 0.1, 0.2, 0.30000000000000004, 1 / 3, 2 / 3, 123.456,
  1e-7, 1.5e-7, 1e-6, 123e-20, 1e20, 1e21, 1.5e21, 2 ** 53, 2 ** 53 + 2, 1.7976931348623157e308, 5e-324, 100, 1000000, 0.000001234,
  1.005, 2.675, 1.45, 8.345, 10.235, -1.005, 4.35, 0.045, 1e-10, 999999999999999900000, 12345678.9, NaN, Infinity, -Infinity];
for (let k = -8; k <= 22; k++) for (let i = 0; i < 12; i++) values.push((r.next() - 0.3) * 10 ** k);
for (let i = 0; i < 200; i++) values.push(Math.round(r.next() * 2000 - 1000) / 8);

const rows = values.map((v) => ({
  v: bits(v),
  s: String(v),
  f: [0, 1, 2, 3].map((d) => v.toFixed(d)),
  round: bits(Math.round(v)),
}));

save(out, { source: 'V8 Number#toString, Number#toFixed, Math.round', node: process.version, rows });
