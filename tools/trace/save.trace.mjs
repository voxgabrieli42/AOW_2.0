// Golden trace of persist.js: a Node save of a grown world (gzipped beside this trace's JSON), and the hash of the world Node loads from
// it, on the day it is loaded and for the 150 days after, so the C# side can show it reads every field and goes on the same way.
import { gzipSync } from 'node:zlib';
import { writeFileSync } from 'node:fs';
import { load, save } from './common.mjs';
import { dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step } = await load(spec, 'sim');
const { serialize, deserialize } = await load(spec, 'persist');

const w = createWorld({ seed: 7, bots: 3 });
for (let t = 0; t < 500; t++) step(w);
const text = serialize(w);
writeFileSync(out.replace(/\.json$/, '.json.gz'), gzipSync(text, { level: 9 }));

const r = deserialize(text);
const hashes = [hash(dayText(r, r.seq))];
let last = r.seq;
for (let t = 1; t <= 150; t++) { step(r); hashes.push(hash(dayText(r, last))); last = r.seq; }
save(out, { source: 'strategic-server persist.js', node: process.version, tick: 500, bytes: text.length, hashes });
