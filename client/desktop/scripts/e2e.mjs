#!/usr/bin/env node
// End to end, on one machine, with nothing real but the client: a throwaway Art of War server (strategic-server), a fake game
// server holding two officers online over the bridge, a stand-in GitHub serving a "Meitou" release, a fake Kenshi with a
// GUI_Map.dds. Then the client runs under Xvfb, first to choose the officer's character and nation in the Hall, then for the rest:
// it installs Meitou by itself, shows every page (screenshots), and presses Play.
//   node scripts/e2e.mjs [outDir]      (needs xvfb-run on Linux; strategic-server's npm install done; AOW_E2E_PORT: the first of its 4 ports)
import { spawn } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import http from 'node:http';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';

const require = createRequire(import.meta.url);
const HERE = path.dirname(fileURLToPath(import.meta.url)), CLIENT = path.resolve(HERE, '..'), SERVER = path.resolve(CLIENT, '../../strategic-server');
const OUT = path.resolve(process.argv[2] || path.join(os.tmpdir(), 'aow-e2e'));
const WORK = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-e2e-')), HOME = path.join(WORK, 'home'), DATA = path.join(WORK, 'server');
const PORT = Number(process.env.AOW_E2E_PORT || 4080), PORTS = { web: PORT, map: PORT + 1, bridge: PORT + 2, gh: PORT + 3 };
const MAP = `http://127.0.0.1:${PORTS.map}`;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const { makeZip } = require('../test/zipwriter.js');
const say = (...a) => console.log('·', ...a);
fs.mkdirSync(OUT, { recursive: true }); fs.mkdirSync(HOME, { recursive: true }); fs.mkdirSync(DATA, { recursive: true });

// ── 1. the Art of War server ──
const server = spawn(process.execPath, ['src/server.js'], { cwd: SERVER, stdio: ['ignore', 'pipe', 'pipe'],
  env: { ...process.env, PORT: String(PORTS.web), MAP_PORT: String(PORTS.map), BRIDGE_PORT: String(PORTS.bridge), DATA_DIR: DATA, FRESH: '1', SPEED: '5', BOTS: '12' } });
let serverLog = ''; server.stdout.on('data', (d) => { serverLog += d; }); server.stderr.on('data', (d) => { serverLog += d; });
const cleanup = []; const done = (code) => { for (const f of cleanup) try { f(); } catch { /* */ } server.kill(); process.exit(code); };
process.on('SIGINT', () => done(130)); process.on('uncaughtException', (e) => { console.error(e); done(1); }); // never leave the server behind
const getJSON = async (p, key) => { const r = await fetch(MAP + p, { headers: key ? { authorization: `Bearer ${key}` } : {} }); return { status: r.status, body: await r.json().catch(() => null) }; };
const post = async (p, key, body) => { const r = await fetch(MAP + p, { method: 'POST', headers: { authorization: `Bearer ${key}`, 'content-type': 'application/json' }, body: JSON.stringify(body) }); return { status: r.status, body: await r.json() }; };
for (let i = 0; ; i++) { try { if ((await getJSON('/v1/map')).status === 200) break; } catch { /* not yet */ } if (i > 60) { console.error(serverLog); done(1); } await sleep(500); }
say('server up');

// ── 3. a stand-in GitHub with one Meitou release (and a nightly) ──
const rid = { linux: 'linux', win32: 'win', darwin: 'osx' }[process.platform] + '-' + process.arch;
const fakeGame = `#!/bin/sh\necho "$@" > "${path.join(WORK, 'launched.txt')}"\n`;
const zips = new Map();
const release = (v, pre) => { const name = `Meitou-${v}-${rid}.zip`, zip = makeZip([{ name: `Meitou-${v}/` }, { name: `Meitou-${v}/MeitouClient`, data: fakeGame, mode: 0o100755 }, { name: `Meitou-${v}/README.txt`, data: 'stand-in' }]); zips.set(name, zip);
  return { tag_name: `v${v}`, name: `Meitou v${v}`, draft: false, prerelease: pre, published_at: new Date().toISOString(), html_url: `https://github.com/VlcekM/MeitouClient/releases/tag/v${v}`,
    body: pre ? 'Nightly build.' : `## Meitou ${v}\n\n- Learn in place: map items are read where they lie\n- Multiplayer: clans keep their own vendor purses\n- Faster terrain streaming`,
    assets: [{ name, browser_download_url: `http://127.0.0.1:${PORTS.gh}/dl/${name}`, size: zip.length, digest: 'sha256:' + crypto.createHash('sha256').update(zip).digest('hex') }] }; };
const list = [release('0.28.3-nightly.20261214', true), release('0.28.2', false), { tag_name: 'launcher-v1.4.0', draft: false, prerelease: false, assets: [] }];
let downloads = 0;
const gh = http.createServer((req, res) => {
  if (req.url.startsWith('/repos/VlcekM/MeitouClient/releases')) { res.writeHead(200, { 'content-type': 'application/json', etag: '"e2e"' }); return res.end(JSON.stringify(list)); }
  const zip = zips.get(req.url.replace('/dl/', '')); if (!zip) { res.writeHead(404); return res.end(); }
  downloads++; res.writeHead(200, { 'content-length': zip.length }); res.end(zip);
}).listen(PORTS.gh, '127.0.0.1'); cleanup.push(() => gh.close());

// ── 4. a fake Kenshi with a map picture: 1024² BGRA DDS of rolling desert, rock and a few green valleys ──
const kenshi = path.join(WORK, 'Kenshi'); fs.mkdirSync(path.join(kenshi, 'data', 'gui', 'textures'), { recursive: true }); fs.writeFileSync(path.join(kenshi, 'kenshi_x64.exe'), '');
fs.writeFileSync(path.join(kenshi, 'data', 'gui', 'textures', 'GUI_Map.dds'), fakeMap(1024));

// ── 2. a fake game server with two officers online ──
// First let the world raise armies in the field (a bridge left quiet that long would be dropped as idle)
let armyNations = []; // nations that take recruits (open) and have an army in the field, whose tent carries a table
for (let i = 0; i < 120 && armyNations.length < 2; i++) {
  const m = (await getJSON('/v1/map')).body, open = new Set(m.factions.filter((f) => f.open).map((f) => f.id));
  armyNations = [...new Set(m.assets.filter((a) => a.kind === 'army' && open.has(a.faction)).map((a) => a.faction))];
  if (armyNations.length < 2) await sleep(i < 40 ? 500 : 1000);
}
const { proofFor, PROTOCOL } = await import(path.join(SERVER, 'src/bridge.js'));
const bridgeKey = fs.readFileSync(path.join(DATA, 'bridge.key'), 'utf8').trim();
const sock = net.connect(PORTS.bridge, '127.0.0.1'); sock.setEncoding('utf8'); cleanup.push(() => sock.destroy());
let buf = '', nextId = 1, ready; const pending = new Map(), readyP = new Promise((r) => { ready = r; });
const send = (o) => sock.write(JSON.stringify(o) + '\n'), ask = (o) => Promise.race([new Promise((res) => { const id = nextId++; pending.set(id, res); send({ ...o, id }); }), sleep(10000).then(() => { throw new Error(`no answer to ${o.t} over the bridge`); })]);
sock.on('data', (d) => { buf += d; let i; while ((i = buf.indexOf('\n')) >= 0) { const line = buf.slice(0, i); buf = buf.slice(i + 1); if (!line.trim()) continue; const m = JSON.parse(line);
  if (m.t === 'hello') send({ t: 'auth', v: PROTOCOL, id: 'e2e-game', proof: proofFor(bridgeKey, m.nonce, 'e2e-game') });
  else if (m.t === 'ready') ready(m); else if (m.id != null && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); } } });
await Promise.race([readyP, sleep(10000).then(() => { throw new Error('the bridge never said ready'); })]);
say('bridge ready'); const pings = setInterval(() => send({ t: 'ping' }), 20000); cleanup.push(() => clearInterval(pings)); // a quiet connection is dropped after a minute

// The client's own key, where it will look for it (lib/key.js on Linux: <home>/keys/aow-<host_port>.key)
const keyOf = (name) => { const k = crypto.randomBytes(32).toString('hex'); return { name, key: k }; };
const officer = keyOf('Zhuge Liang'), ally = keyOf('Guan Yu');
fs.mkdirSync(path.join(HOME, 'keys'), { recursive: true });
fs.writeFileSync(path.join(HOME, 'keys', `aow-127.0.0.1_${PORTS.map}.key`), officer.key);

const mapDoc = (await getJSON('/v1/map')).body;
// The game server reports them as a Meitou server does (src/ArtOfWar.Meitou/PresenceSystem.cs): by the identity of their game's key, with the name they play under
const join = async (o) => { const j = await ask({ t: 'player_join', uid: `key_${crypto.randomBytes(16).toString('hex')}`, name: o.name, x: 0, z: 0 }); if (j.error || !j.player) throw new Error(`player_join: ${JSON.stringify(j)}`); };
async function seat(o, nations) {
  await join(o);
  for (const id of nations) { const r = await post('/v1/play', o.key, { name: o.name, newName: o.name, faction: { choice: 'join', id } }); if (r.status === 200) return id; say(`nation ${id} refused ${o.name}: ${r.body.code} ${r.body.error}`); }
  return null;
}
// The officer chooses who to be in the client itself
fs.writeFileSync(path.join(HOME, 'client-settings.json'), JSON.stringify({ v: 2, name: officer.name, server: `127.0.0.1:${PORTS.map}`, game: '127.0.0.1:27015', kenshiPath: kenshi }));
await join(officer);
let ours = null;
const ourTable = () => getJSON(`/v1/table?name=${encodeURIComponent(officer.name)}`, officer.key), before = (await ourTable()).body.code;
for (const id of armyNations) {
  const log = await client([], { AOW_NO_UPDATE: '1', AOW_SHOT_PAGES: 'hall', AOW_SHOT_WHO: `${officer.name}|${id}` }); if (log) console.log(log);
  fs.renameSync(path.join(OUT, 'hall.png'), path.join(OUT, 'hall-choosing.png')); // the Hall of somebody who has just arrived
  const me = (await getJSON(`/v1/me?name=${encodeURIComponent(officer.name)}`, officer.key)).body;
  ours = me.you?.faction?.id ?? null; if (ours != null) { say(`chose ${me.you.name} of ${me.you.faction.name} in the Hall`); break; }
  say(`nation ${id} did not take the officer`);
}
if (ours == null) { console.error('no nation with an army took the officer'); done(1); }
let after = await ourTable();
for (let i = 0; i < 240 && after.status === 200 && !after.body.tables.length; i++) { await sleep(500); after = await ourTable(); } // the army went home meanwhile: wait for the next one
const allies = mapDoc.alliances.filter(([a, b]) => a === ours || b === ours).map(([a, b]) => (a === ours ? b : a));
const theirs = allies.length ? await seat(ally, allies) : null;
say(`officer in nation ${ours}${theirs != null ? `, ally officer in nation ${theirs}` : ' (no ally)'}`);

// Pieces on our army's table, as officers would set them
const tables = after.body.tables ?? [], t = tables.find((x) => x.own) ?? tables[0];
if (!t) { console.error('no army of the officer\'s nation took the field'); done(1); }
const site = mapDoc.sites.find((s) => s.id === t.site) ?? { x: 500, y: 500 };
const P = (dx, dy) => [Math.max(0, Math.min(mapDoc.size, +(site.x + dx).toFixed(1))), Math.max(0, Math.min(mapDoc.size, +(site.y + dy).toFixed(1)))];
const edits = [
  [officer, { op: 'add', kind: 'camp', at: P(0, 0), label: 'Headquarters' }],
  [officer, { op: 'add', kind: 'squad', at: P(-14, -8), label: 'Vanguard' }],
  [officer, { op: 'add', kind: 'squad', at: P(-10, 6) }],
  [officer, { op: 'add', kind: 'squad', at: P(-4, -14) }],
  [officer, { op: 'add', kind: 'vehicle', at: P(8, 10), label: 'Supply carts' }],
  [officer, { op: 'add', kind: 'march', path: [P(-14, -8), P(-30, -18), P(-46, -16)], label: 'Dawn march' }],
  [officer, { op: 'add', kind: 'road', path: [P(0, 0), P(16, 14), P(34, 18), P(50, 30)] }],
  [officer, { op: 'add', kind: 'bridge', at: P(34, 18) }],
  [officer, { op: 'add', kind: 'front', side: 'enemy', path: [P(-60, -40), P(-58, -20), P(-62, 2), P(-56, 20)], label: 'Their line' }],
  [officer, { op: 'add', kind: 'squad', side: 'enemy', at: P(-70, -12) }],
  [officer, { op: 'add', kind: 'fort', side: 'enemy', at: P(-78, 8), label: 'Enemy fort?' }],
  [officer, { op: 'add', kind: 'occupation', path: [P(10, -30), P(40, -34), P(46, -10), P(18, -6)], label: 'Held ground' }],
  [officer, { op: 'add', kind: 'city', at: P(28, -20) }],
];
if (theirs != null) edits.push([ally, { op: 'add', kind: 'squad', at: P(6, -10), label: 'Allied spears' }], [ally, { op: 'add', kind: 'squad', at: P(12, -4) }], [ally, { op: 'add', kind: 'march', path: [P(12, -4), P(-6, -30), P(-30, -40)] }]);
for (const [o, edit] of edits) { const r = await post('/v1/table', o.key, { name: o.name, army: t.army, edit }); if (r.status !== 200) say('edit refused', r.status, r.body.code, JSON.stringify(edit)); }
say(`${edits.length} pieces on the table of army ${t.army}`);

// ── 5. the client ──
const log = await client([`artofwar://table/${t.army}`], { AOW_SHOT_PAGES: 'linked,hall,table,meitou,settings', AOW_SHOT_PLAY: '1', AOW_SHOT_WAIT: '2500' });
if (log) console.log(log);
// Runs the client until it has taken its screenshots; what it printed, without Chromium's noise.
async function client(args, env) {
  const run = await new Promise((resolve) => { // not spawnSync: the stand-in GitHub lives in this process and must keep answering
    const c = spawn('xvfb-run', ['-a', '-s', '-screen 0 1400x900x24', require('electron'), '--no-sandbox', '--disable-gpu', CLIENT, ...args], {
      env: { ...process.env, AOW_HOME: HOME, AOW_GITHUB_API: `http://127.0.0.1:${PORTS.gh}`, AOW_SHOT: OUT, ...env } });
    let stdout = '', stderr = ''; c.stdout.on('data', (d) => { stdout += d; }); c.stderr.on('data', (d) => { stderr += d; });
    const timer = setTimeout(() => c.kill(), 120000); c.on('close', () => { clearTimeout(timer); resolve({ stdout, stderr }); });
  });
  const noise = /dbus|bluez|Floss|use-openssl-ca|object_proxy/;
  return `${run.stdout}\n${run.stderr}`.split('\n').filter((l) => l.trim() && !noise.test(l)).join('\n');
}

// ── 6. what happened ──
const checks = [];
const check = (what, ok) => { checks.push(ok); console.log(ok ? 'PASS' : 'FAIL', what); };
check(`a player the game server reported chose a character and a nation in the Hall (the war table said ${before}, now ${after.status})`, before === 'no_character' && after.status === 200);
const cur = (() => { try { return JSON.parse(fs.readFileSync(path.join(HOME, 'meitou', 'current.json'), 'utf8')); } catch { return null; } })();
check('Meitou 0.28.2 installed by itself (stable channel, not the nightly)', cur?.version === '0.28.2' && downloads === 1);
check('its executable is in place', fs.existsSync(path.join(HOME, 'meitou', '0.28.2', 'MeitouClient')));
const launched = fs.existsSync(path.join(WORK, 'launched.txt')) ? fs.readFileSync(path.join(WORK, 'launched.txt'), 'utf8').trim() : null;
check(`Play started Meitou with --connect and the player's name (${launched})`, launched === `--connect 127.0.0.1:27015 --player-id ${officer.name}`);
for (const p of ['hall-choosing', 'hall-chosen', 'linked', 'hall', 'hall-played', 'table', 'meitou', 'settings']) check(`screenshot ${p}.png`, fs.existsSync(path.join(OUT, `${p}.png`)));
check('the GUI_Map.dds was decoded into the cache', fs.existsSync(path.join(HOME, 'cache', 'table-map.png')));
console.log(`screenshots in ${OUT}`);
done(checks.every(Boolean) ? 0 : 1);

function fakeMap(n) {
  const head = Buffer.alloc(128); head.write('DDS ', 0, 'ascii'); head.writeUInt32LE(124, 4); head.writeUInt32LE(n, 12); head.writeUInt32LE(n, 16); head.writeUInt32LE(32, 76);
  head.writeUInt32LE(0x41, 80); head.writeUInt32LE(32, 88); head.writeUInt32LE(0xff0000, 92); head.writeUInt32LE(0xff00, 96); head.writeUInt32LE(0xff, 100); head.writeUInt32LE(0xff000000, 104);
  const px = Buffer.alloc(n * n * 4), G = 64, grid = Array.from({ length: (G + 1) * (G + 1) }, (_, i) => { const x = Math.sin(i * 12.9898) * 43758.5453; return x - Math.floor(x); });
  const val = (x, y, f) => { const gx = (x * f) % G, gy = (y * f) % G, x0 = Math.floor(gx), y0 = Math.floor(gy), tx = gx - x0, ty = gy - y0, s = (t) => t * t * (3 - 2 * t), g = (a, b) => grid[(b % G) * (G + 1) + (a % G)];
    return (g(x0, y0) * (1 - s(tx)) + g(x0 + 1, y0) * s(tx)) * (1 - s(ty)) + (g(x0, y0 + 1) * (1 - s(tx)) + g(x0 + 1, y0 + 1) * s(tx)) * s(ty); };
  for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) {
    const u = x / n * 8, v = y / n * 8, h = val(u, v, 1) * 0.55 + val(u, v, 2.3) * 0.28 + val(u, v, 5.1) * 0.12 + val(u, v, 11) * 0.05, wet = val(u + 3, v + 7, 1.7);
    let c = h < 0.38 ? [158, 128, 92] : h < 0.55 ? [196, 168, 124] : h < 0.68 ? [176, 156, 128] : [128, 120, 112];
    if (wet > 0.72 && h < 0.6) c = [118, 132, 92];
    if (Math.abs(h - 0.5) < 0.006 || Math.abs(h - 0.62) < 0.005) c = c.map((k) => k - 30); // contour lines
    const shade = 0.85 + (val(u + 0.05, v, 2.3) - val(u, v + 0.05, 2.3)) * 1.5, o = (y * n + x) * 4;
    px[o] = Math.min(255, c[2] * shade); px[o + 1] = Math.min(255, c[1] * shade); px[o + 2] = Math.min(255, c[0] * shade); px[o + 3] = 255;
  }
  return Buffer.concat([head, px]);
}
