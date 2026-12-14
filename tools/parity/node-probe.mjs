// The Node side of the parity probe: `node node-probe.mjs <server> hashes <seed> <bots> <ticks>` prints one hash a day (tick 0 is the
// new world); `... dump <seed> <bots> <tick>` prints the canonical text of that day (state, new events, log length).
import { pathToFileURL } from 'node:url';
import { dayText, hash } from '../trace/canon.mjs';

const [server, mode, seed, bots, ticks] = process.argv.slice(2);
const { createWorld, step } = await import(pathToFileURL(`${server}/src/sim.js`).href);
const w = createWorld({ seed: Number(seed), bots: Number(bots) });
let last = 0;
if (mode === 'hashes') {
  const out = [hash(dayText(w, last))]; last = w.seq;
  for (let t = 1; t <= Number(ticks); t++) { step(w); out.push(hash(dayText(w, last))); last = w.seq; }
  process.stdout.write(out.join('\n') + '\n');
} else {
  for (let t = 1; t <= Number(ticks); t++) { last = w.seq; step(w); }
  process.stdout.write(dayText(w, Number(ticks) === 0 ? 0 : last) + '\n');
}
