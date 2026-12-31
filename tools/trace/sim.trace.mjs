// Golden trace of the strategic tick: for several worlds, the hash of the whole world (canon.mjs) after every day, and the events
// each kind of system produced, so the test can tell the run reached wars, sieges, battles, empires, colonies and plots.
import { load, save } from './common.mjs';
import { dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step } = await load(spec, 'sim');

const RUNS = [
  { seed: 1, bots: 0, ticks: 1500 },
  { seed: 7, bots: 3, ticks: 1500 },
  { seed: 42, bots: 2, ticks: 1200 },
  { seed: 2, bots: 2, ticks: 1500 }, // it reaches the rarest things by itself: a dynasty, a plot found, an abduction, a duel broken into
];

const runs = [];
for (const r of RUNS) {
  const w = createWorld({ seed: r.seed, bots: r.bots });
  let last = 0;
  const hashes = [hash(dayText(w, last))];
  last = w.seq;
  for (let t = 1; t <= r.ticks; t++) {
    step(w);
    hashes.push(hash(dayText(w, last)));
    last = w.seq;
  }
  runs.push({ ...r, hashes, events: w.stats.events, factions: w.factions.size, armies: w.armies.size, battles: w.battles?.size ?? 0 });
}

save(out, { source: 'strategic-server sim.js step', node: process.version, runs });
