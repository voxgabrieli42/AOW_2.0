// Golden trace of what the desktop client asks: the public map (mapapi.js mapDocument), the players' characters and nations (players.js season, me,
// play, realm, order) and the war tables (wartable.js), over the same world C# grows. Most requests are made up at random, as a client could send
// them: wrong keys, other people's names, characters that are not theirs, pieces off the table. After each, what the server keeps of the players and
// the tables is compared too, and the days between.
import { writeFileSync } from 'node:fs';
import { load } from './common.mjs';
import { canon, dayText, hash } from './canon.mjs';

const [spec, out] = process.argv.slice(2);
const { createWorld, step } = await load(spec, 'sim');
const { Players } = await load(spec, 'players');
const { Bridge, BridgeError } = await load(spec, 'bridge');
const { TableError } = await load(spec, 'wartable');
const { mapDocument } = await load(spec, 'mapapi');
const seed = 11, bots = 3, w = createWorld({ seed, bots }), map = { minX: -112066.56, maxX: 112066.56, minZ: -112066.56, maxZ: 112066.56 };
let clock = 1797388617439;
const bridge = new Bridge({ getWorld: () => w, key: '00'.repeat(32), map, now: () => clock }), players = new Players({ getWorld: () => w, bridge, now: () => clock });
w.era = { n: 1, id: '6f9335', start: clock, end: clock + 63 * 86400000, told: [] }; w.accounts ||= new Map();

const maps = [];
for (let i = 0; i < 40; i++) { for (let d = 0; d < (i < 8 ? 50 : 4); d++) step(w); maps.push({ day: w.tick, hash: hash(canon(mapDocument(w, { map, speed: 0.5 }))) }); }

let state = 20261217; const rnd = () => { state = (state + 0x6d2b79f5) | 0; let t = Math.imul(state ^ (state >>> 15), 1 | state); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
const of = (list) => list[Math.floor(rnd() * list.length)];
const entries = [], kept = () => hash(canon({ accounts: w.accounts, tables: w.warTables ?? null, next: w.nextCharacterId ?? null })), seen = {};
const saw = (k) => { seen[k] = (seen[k] ?? 0) + 1; };
const ask = (call, args) => {
  clock += 1000; let r, error = null; const given = structuredClone(args);
  try { r = players[call](...args); } catch (e) { if (!(e instanceof BridgeError || e instanceof TableError)) throw e; error = { code: e.code, message: e.message, status: e.status ?? null }; }
  saw(`${call} ${error ? error.code : 'ok'}`); entries.push({ call, args: given.map((x) => x ?? null), clock, ...(error ? { error } : { hash: hash(canon(r)) }), kept: kept() }); return r;
};
const run = (n) => { const hashes = []; for (let i = 0; i < n; i++) { const last = w.seq; step(w); hashes.push(hash(dayText(w, last))); } entries.push({ days: n, hashes, kept: kept() }); };
// The game says who is there and where: an identity, a name, a place.
const here = (uid, name, x, z) => { let a = w.accounts.get(uid); if (!a) w.accounts.set(uid, a = { uid, name, faction: null, member: null, site: null, pos: null }); a.name = name; a.online = true; a.pos = x == null ? a.pos : { x, z }; entries.push({ here: uid, name, x: x ?? null, z: z ?? null }); };
const away = (uid) => { const a = w.accounts.get(uid); if (a) { a.online = false; entries.push({ away: uid }); } };

const KEYS = ['a', 'b', 'c', 'd'].map((c) => c.repeat(64)), NAMES = ['Zhuge Liang', 'Guan Yu', 'José Ñandú', '関羽'];
const field = (id) => [...w.armies.values()].filter((a) => a.faction === id).length;
const nations = () => [...w.factions.values()].filter((f) => f.ai).map((f) => f.id).sort((a, b) => field(b) - field(a) || a - b);
ask('me', [NAMES[0], KEYS[0]]); ask('me', [NAMES[0], 'short']); ask('me', ['', KEYS[0]]); ask('play', [KEYS[0], { name: NAMES[0], character: null, newName: 'Kongming' }]);
NAMES.forEach((n, i) => here(`key_${i}`, n, [0, -51200, 90000.5, 400000][i], [0, 2700, -70000.25, 5][i]));
for (let i = 0; i < 4; i++) { ask('me', [NAMES[i], KEYS[i]]); for (const id of nations()) if (ask('play', [KEYS[i], { name: NAMES[i], character: null, newName: ['Kongming', 'Yunchang', 'Josè', '雲長'][i], faction: { choice: 'join', id } }])) break; ask('me', [NAMES[i], KEYS[i]]); }
// A reinstalled game: the same player under an identity nobody has met.
away('key_1'); here('steam_9', NAMES[1], 100, 100); ask('me', [NAMES[1], KEYS[1]]); ask('play', [KEYS[1], { name: NAMES[1], character: 2 }]); ask('me', [NAMES[1], KEYS[1]]);
run(3);
const tent = () => of([...w.armies.keys(), ...w.armies.keys(), 999999, -1, 1.5, '3', null]);
const allied = (f) => [...w.armies.values()].filter((a) => a.faction === f).map((a) => a.id);
const place = () => of([[rnd() * w.size, rnd() * w.size], [rnd() * w.size, rnd() * w.size], [0, w.size], [-1, 5], [5], 'x', null, [1, '2']]);
for (let i = 0; i < 1600; i++) {
  const p = Math.floor(rnd() * 4), name = rnd() < 0.95 ? NAMES[p] : of([...NAMES, null, 'Nobody', 'x'.repeat(70)]), key = rnd() < 0.95 ? KEYS[p] : of([...KEYS, null, 'A'.repeat(64)]), a = [...w.accounts.values()].find((x) => x.name === name);
  const r = rnd(), mine = (a?.characters ?? []).map((c) => c.id), army = () => (rnd() < 0.92 && allied(a?.faction).length ? of(allied(a?.faction)) : tent());
  if (r < 0.1) ask('me', [name, key]);
  else if (r < 0.2) ask('play', [key, of([{ name, character: null, newName: of(['Lü Bu', 'Lu Bu', 'x', '  <b>Diao Chan', 'Cao Cao ' + i, null, 7]), faction: of([undefined, { choice: 'none' }, { choice: 'join', id: of([...nations(), 99999, null, 'x']) }, { choice: 'found', name: 'Wu', banner: of([null, 'dawn']) }, { choice: 'dance' }, 'join']) }, { name, character: of([...mine, 99, '1', 1.5]), faction: of([undefined, { choice: 'keep' }, { choice: 'join', id: of(nations()) }]) }, null, [], 'x'])]);
  else if (r < 0.3) ask('realm', [name, key]);
  else if (r < 0.4) ask('order', [key, of([{ name, order: { type: 'conspire' } }, { name, order: { type: 'serve_unit', army: army(), unit: 1 } }, { name }, { name, order: { type: 'recruit', name: 'Zhao Yun' } }, null])]);
  else if (r < 0.5) ask('table', [name, key, of([null, '', String(army()), 'x', '1e0'])]);
  else {
    const pieces = [...(w.warTables?.values() ?? [])].filter((t) => rnd() < 0.15 || w.armies.get(t.army)?.faction === a?.faction).flatMap((t) => t.markers.map((m) => [t.army, m.id])), [at, id] = pieces.length && rnd() < 0.8 ? of(pieces) : [army(), of([1, 2, 99, '1', null])];
    const op = of(['add', 'add', 'add', 'add', 'move', 'label', 'remove', 'clear', 'dance', undefined]);
    const edit = { op, kind: of(['squad', 'camp', 'road', 'march', 'occupation', 'tank', 'toString', 5]), side: of([undefined, 'own', 'enemy', 'both', null]), id, label: of([undefined, ' The \u0001 ford ', 'y'.repeat(60), 5]), at: rnd() < 0.7 ? [rnd() * w.size, rnd() * w.size] : place(), path: of([[place(), place()], [[10, 20], [30, 40.44]], [[1, 2], [3, 4], [5, 6]], [], 'x', Array.from({ length: 49 }, () => [1, 1])]) };
    if (rnd() < 0.5) delete edit[of(['at', 'path', 'kind', 'side', 'label'])];
    ask('editTable', [key, rnd() < 0.97 ? { name, army: op === 'add' ? army() : at, edit: rnd() < 0.97 ? edit : of([null, [], 'x']) } : of([null, { name }, []])]);
  }
  if (i % 40 === 39) run(2);
  if (i % 100 === 50) { away('key_2'); } if (i % 100 === 60) here('key_2', NAMES[2], rnd() * 2e5 - 1e5, rnd() * 2e5 - 1e5);
  if (i % 25 === 0 && a?.faction == null) { const c = a?.characters?.find((x) => x.id === a.character); if (c && c.faction == null && a.online) ask('play', [KEYS[p], { name, character: c.id, faction: { choice: 'join', id: of(nations()) } }]); }
}
maps.push({ day: w.tick, last: true, hash: hash(canon(mapDocument(w, { map, speed: 0.5 }))) });
clock += 64 * 86400000; ask('season', []);
console.error(JSON.stringify(seen));
writeFileSync(out, JSON.stringify({ source: 'strategic-server players.js, wartable.js, mapapi.js mapDocument', node: process.version, seed, bots, map, seen, maps, entries }) + '\n');
