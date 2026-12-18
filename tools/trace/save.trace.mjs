// Golden trace of persist.js: a Node save of a grown world (gzipped beside this trace's JSON), and the hash of the world Node loads from
// it, on the day it is loaded and for the 150 days after, so the C# side can show it reads every field and goes on the same way.
import { gzipSync } from 'node:zlib';
import { writeFileSync } from 'node:fs';
import { load, save } from './common.mjs';
import { dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step, issueOrder, sitesOf, atWar, allied, marchArmy } = await load(spec, 'sim');
const { serialize, deserialize } = await load(spec, 'persist');

const w = createWorld({ seed: 7, bots: 3 });
for (let t = 0; t < 500; t++) step(w);
// So that the save holds them too: somebody of the court sent to keep a place, and an army on its way across the land of a nation at peace with it.
const big = [...w.factions.values()].sort((a, b) => sitesOf(w, b).length - sitesOf(w, a).length || a.id - b.id)[0];
const keeper = big.members.find((m) => m.rank === 'member' && !m.jail && !m.office && !m.house), place = sitesOf(w, big).find((s) => s.id !== big.capital);
if (keeper && place) issueOrder(w, big.id, { type: 'appoint_magistrate', site: place.id, member: keeper.id });
crossing: for (const army of w.armies.values()) {
  if (army.path.length) continue;
  for (const n of w.sites[army.site].neighbors) {
    const o = w.sites[n].owner;
    if (o != null && o !== army.faction && !atWar(w, army.faction, o) && !allied(w, army.faction, o) && marchArmy(w, army.id, n, { cross: true }).ok) break crossing;
  }
}
const text = serialize(w);
writeFileSync(out.replace(/\.json$/, '.json.gz'), gzipSync(text, { level: 9 }));

const r = deserialize(text);
const hashes = [hash(dayText(r, r.seq))];
let last = r.seq;
for (let t = 1; t <= 150; t++) { step(r); hashes.push(hash(dayText(r, last))); last = r.seq; }
save(out, { source: 'strategic-server persist.js', node: process.version, tick: 500, bytes: text.length, hashes });
