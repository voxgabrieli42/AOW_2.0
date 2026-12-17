// Worlds as a version before saved them, each at a moment when a battle held something, and what this version makes of them: how its days go on, and
// what the people of the nations in battle see on the first. Called by upgrade.sh; UpgradeTests.cs does the same in C#.
//   node upgrade.mjs <the older strategic-server/src> <this one's> <out.json>
import { writeFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import { dayText, hash } from '../trace/canon.mjs';

const [before, now, out] = process.argv.slice(2), from = (dir, m) => import(`file://${dir}/${m}.js`);
const old = { ...await from(before, 'sim'), ...await from(before, 'persist') }, { step } = await from(now, 'sim'), { deserialize } = await from(now, 'persist'), { realmOf } = await from(now, 'realm');
const DAYS = 60, worlds = [], count = {};
for (let seed = 1; seed <= 16; seed++) {
  const w = old.createWorld({ seed, bots: seed % 4 }), got = new Set(['']);
  for (let t = 0; t < 700 && got.size < 8; t++) {
    old.step(w); const held = [...(w.battles?.values() ?? [])].map((b) => `${b.result ? 'over' : b.stage}, ${b.duel ? `duel ${b.duel.over == null ? b.duel.answer : b.duel.end}` : b.fallen.length ? 'people fallen' : 'no more'}`).find((x) => !got.has(x)); if (held == null) continue;
    got.add(held); count[held] = (count[held] ?? 0) + 1; const text = old.serialize(w), views = [], seen = deserialize(text), r = deserialize(text), hashes = [hash(dayText(r, r.seq))];
    for (const f of seen.factions.values()) for (const m of f.members.slice(0, 3)) { const realm = realmOf(seen, f, m); if (realm.battles.length) views.push([f.id, m.id, JSON.stringify(realm)]); } // looked at in a world of its own: the first look makes an army's units
    for (let d = 0; d < DAYS; d++) { const last = r.seq; step(r); hashes.push(hash(dayText(r, last))); }
    worlds.push({ seed, tick: w.tick, held, save: gzipSync(text).toString('base64'), views, hashes });
  }
}
writeFileSync(out, JSON.stringify(worlds)); console.log(`${worlds.length} worlds, ${DAYS} days each, saved with:`); for (const [k, n] of Object.entries(count).sort()) console.log(`  ${String(n).padStart(3)}  ${k}`);
