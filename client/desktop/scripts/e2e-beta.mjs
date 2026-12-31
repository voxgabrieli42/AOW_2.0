#!/usr/bin/env node
// The beta, end to end, as a new player has it: the packaged client where the setup puts it, with no settings at all. On one machine, with
// stand-ins only for GitHub, Kenshi's game and its server: the Art of War server is the real one, and so is the door in front of it (server/gate.mjs).
// The client is driven through Chromium's debugging port, with clicks on what a player sees. It has to find the server, take the Meitou that server
// runs, let the player in at the council, carry the game, stay on while the game runs, and replace itself by a newer version (and not by a broken one).
// Then the server begins to play with a mod that only the newer version knows: the old one says so, and the new one fetches it and plays with it. It
// takes up another while that client is open, which fetches it with no button pressed.
//   node scripts/e2e-beta.mjs [outDir]      (Linux, with Xvfb; npm install done in strategic-server and server; AOW_E2E_PORT: the first of its 14 ports)
import { spawn, spawnSync } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import http from 'node:http';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';

const require = createRequire(import.meta.url), { WebSocket } = require('ws'), { makeZip } = require('../test/zipwriter.js'), asar = await import('@electron/asar');
const CLIENT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..'), REPO = path.resolve(CLIENT, '../..'), { version: V1 } = require('../package.json'), V2 = '9.9.0', BAD = '9.9.1', OURS = '0.31.1';
const OUT = path.resolve(process.argv[2] || path.join(os.tmpdir(), 'aow-e2e-beta')), WORK = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-beta-')), HOME = path.join(WORK, 'Jugadora Ñ', 'ArtOfWarOnline'); // not only ASCII in the path
const PORT = Number(process.env.AOW_E2E_PORT || 4080), P = Object.fromEntries(['web', 'map', 'bridge', 'gh', 'gate', 'game', 'relay', 'debug'].map((k, i) => [k, PORT + i]));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms)), read = (f) => { try { return fs.readFileSync(f, 'utf8'); } catch { return null; } }, json = (f) => { try { return JSON.parse(read(f)); } catch { return null; } };
const until = async (what, test, ms = 30000) => { for (const t = Date.now(); Date.now() - t < ms; await sleep(150)) { const v = await test(); if (v) return v; } throw new Error(`never: ${what}`); };
const cleanup = [], done = (code) => { for (const f of cleanup.reverse()) try { f(); } catch { /* gone already */ } process.exit(code); };
for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => done(130)); for (const e of ['uncaughtException', 'unhandledRejection']) process.on(e, async (x) => { console.error(x);
  try { for (const s of ['#statusServer', '#statusClient', '#statusMeitou', '#meCard', '#realmCard', '#playNote']) console.error(`${s}: ${(await page.text(s)).replace(/\s+/g, ' ')}`); await page.shot('failure'); } catch { /* no window */ }
  console.error(read(path.join(WORK, 'client.log'))?.split('\n').slice(-25).join('\n')); done(1); });
const checks = [], check = (what, ok) => { checks.push(!!ok); console.log(ok ? 'PASS' : 'FAIL', what); };
for (const d of [OUT, HOME]) fs.mkdirSync(d, { recursive: true });

// ── the client's packages: this version installed, and two newer ones on GitHub, one of which does not work ──
const made = spawnSync(process.execPath, ['scripts/pack.js', 'linux', 'x64', '--no-zip'], { cwd: CLIENT, encoding: 'utf8' }); if (made.status !== 0) throw new Error(made.stderr);
const packed = made.stdout.trim().split('\n').pop(), installed = path.join(HOME, 'client'), zips = new Map();
fs.cpSync(packed, installed, { recursive: true, verbatimSymlinks: true }); fs.writeFileSync(path.join(installed, '.aow-version'), `${V1}\n`);
const files = (dir, at) => fs.readdirSync(dir, { withFileTypes: true }).flatMap((it) => { const p = path.join(dir, it.name), name = `${at}/${it.name}`; return it.isDirectory() ? [{ name: `${name}/` }, ...files(p, name)] : [{ name, data: fs.readFileSync(p), mode: 0o100000 | (fs.statSync(p).mode & 0o777) }]; });
const publish = (kind, v, entries) => { const name = `${kind}-${v}-linux-x64.zip`, zip = makeZip(entries); zips.set(name, zip);
  return { tag_name: `${kind === 'Meitou' ? 'v' : 'client-v'}${v}`, name: v, draft: false, prerelease: false, published_at: new Date().toISOString(), body: `notes of ${v}`, html_url: `https://github.com/o/r/releases/tag/${v}`,
    assets: [{ name, browser_download_url: `http://127.0.0.1:${P.gh}/dl/${name}`, size: zip.length, digest: `sha256:${crypto.createHash('sha256').update(zip).digest('hex')}` }] }; };
async function clientRelease(v, change = () => {}) { // the same client under another version
  const src = path.join(WORK, `src-${v}`), app = path.join(WORK, `app-${v}.asar`), pkg = path.join(src, 'package.json'), top = `ArtOfWarOnline-${v}-linux-x64`;
  asar.extractAll(path.join(packed, 'resources', 'app.asar'), src); fs.writeFileSync(pkg, JSON.stringify({ ...json(pkg), version: v })); change(src); await asar.createPackage(src, app);
  return publish('ArtOfWarOnline', v, [{ name: `${top}/` }, ...files(packed, top).map((e) => (e.name === `${top}/resources/app.asar` ? { ...e, data: fs.readFileSync(app) } : e))]);
}
// a mod as its creator publishes it, which only the newer client has in its catalogue
const served = [], modOf = (folder, files) => { const zip = makeZip(Object.entries(files).map(([name, data]) => ({ name: `${folder}/${name}`, data }))); zips.set(`${folder}.zip`, zip);
  return { id: `test.${folder.toLowerCase()}`, version: '1.0.0', folder, url: `http://127.0.0.1:${P.gh}/dl/${folder}.zip`, size: zip.length, sha256: crypto.createHash('sha256').update(zip).digest('hex') }; };
const herdFile = modOf('Herd', { 'Herd.mod': 'herd', 'art/a.dds': 'a picture' }), flockFile = modOf('Flock', { 'Flock.mod': 'flock' }), serve = (p) => served.push({ id: p.id, version: p.version, file: p.sha256.slice(0, 12) });
const knowing = (src) => { const at = path.join(src, 'mods', 'catalogue.json'), c = json(at); for (const p of [herdFile, flockFile]) { c.order.push(p.id);
  c.mods.unshift({ id: p.folder.toLowerCase(), name: `A ${p.folder}`, creator: 'Somebody', link: 'https://github.com/somebody', page: 'https://github.com/somebody/herd', licence: 'MIT', use: 'yes', what: 'Animals.', meets: 'Nothing.', packages: [p] }); } fs.writeFileSync(at, JSON.stringify(c)); };
const kenshi = path.join(WORK, 'Kenshi de Ana'); fs.mkdirSync(path.join(kenshi, 'data'), { recursive: true }); fs.mkdirSync(path.join(kenshi, 'mods', 'Hers'), { recursive: true }); for (const f of ['data/gamedata.base', 'data/mods.cfg', 'mods/Hers/Hers.mod', 'settings.cfg']) fs.writeFileSync(path.join(kenshi, f), f);
const asItWas = () => fs.readdirSync(kenshi, { recursive: true }).sort().filter((f) => fs.statSync(path.join(kenshi, f)).isFile()).map((f) => `${f}=${read(path.join(kenshi, f))}`).join('\n'), before = asItWas();

const clients = [await clientRelease(V2, knowing)], broken = await clientRelease(BAD, (src) => fs.writeFileSync(path.join(src, 'renderer', 'app.js'), 'this does not parse')); // it starts, and its window is dead

// ── a game that only talks: it says who it is, and gives back what it hears until the link ends ──
const game = `#!${process.execPath}
const net = require('node:net'), fs = require('node:fs'), a = process.argv.slice(2), arg = (n) => a[a.indexOf(n) + 1], [host, port] = arg('--connect').split(':');
fs.appendFileSync(${JSON.stringify(path.join(WORK, 'games.jsonl'))}, JSON.stringify({ args: a, mods: fs.readFileSync(arg('--mods-cfg'), 'utf8'), kenshi: process.env.KENSHI_PATH ?? null }) + '\\n');
let why = 'the connection closed: closed by the peer'; const s = net.connect(Number(port), host, () => s.write('hello ' + arg('--player-id') + '\\n'));
s.on('data', (d) => s.write(d)); s.on('error', (e) => { why = 'the connection closed: ' + e.message; }); s.on('close', () => { console.log('replica   ' + why); process.exit(3); });
`;
const meitou = ['0.32.0', OURS].map((v) => publish('Meitou', v, [{ name: `Meitou-${v}/` }, { name: `Meitou-${v}/MeitouClient`, data: game, mode: 0o100755 }]));

// ── GitHub, the Art of War server, the door, and a game server behind it ──
const gh = http.createServer((req, res) => {
  const say = (v) => { res.writeHead(200, { 'content-type': 'application/json' }); res.end(JSON.stringify(v)); };
  if (req.url === '/beta-server/server.json') return say({ v: 1, id: 'beta', name: 'Art Of War Online, beta', meitou: OURS, map: `http://127.0.0.1:${P.gate}`, game: `ws://127.0.0.1:${P.gate}/play`, mods: served });
  if (req.url.startsWith('/repos/VlcekM/MeitouClient/releases')) return say(meitou); if (req.url.startsWith('/repos/voxgabrieli42/AOW_2.0/releases')) return say(clients);
  const zip = zips.get(req.url.replace('/dl/', '')); if (!zip) { res.writeHead(404); return res.end(); } res.writeHead(200, { 'content-length': zip.length }); res.end(zip);
}).listen(P.gh, '127.0.0.1'); cleanup.push(() => gh.close());
fs.mkdirSync(path.join(WORK, 'server')); const server = spawn(process.execPath, ['src/server.js'], { cwd: path.join(REPO, 'strategic-server'), stdio: 'ignore',
  env: { ...process.env, PORT: String(P.web), MAP_PORT: String(P.map), BRIDGE_PORT: String(P.bridge), DATA_DIR: path.join(WORK, 'server'), FRESH: '1', SPEED: '5', BOTS: '12', COUNCIL: '1', BEHIND_PROXY: '1' } }); cleanup.push(() => server.kill());
let field = { state: 'receiving Kenshi' }; const { startGate } = await import(path.join(REPO, 'server', 'gate.mjs')), beta = { id: 'beta', name: 'Art Of War Online, beta', meitou: OURS, maxPlayers: 16 };
const gate = startGate({ port: P.gate, map: P.map, game: P.game, beta, mods: served, state: () => field, log: () => {} }); cleanup.push(() => gate.close());
const players = new Map(); let heard = ''; // a player → their link
const field_ = net.createServer((s) => { let who = null; s.on('error', () => {}); s.on('data', (d) => { heard += d; who ??= /^hello (.+)\n/.exec(String(d))?.[1] ?? null; if (who) players.set(who, s); }); s.on('close', () => players.delete(who)); });
await until('the Art of War server', async () => (await fetch(`http://127.0.0.1:${P.gate}/v1/map`).catch(() => null))?.ok, 60000);

// ── the client, started as the setup's script does ──
const screen = `:${90 + (PORT % 10)}`, xvfb = spawn('Xvfb', [screen, '-screen', '0', '1400x900x24'], { stdio: 'ignore' }); cleanup.push(() => xvfb.kill()); await sleep(1000);
const script = path.join(HOME, 'artofwar-online'), env = { ...process.env, DISPLAY: screen, AOW_HOME: HOME, AOW_GITHUB_API: `http://127.0.0.1:${P.gh}`, AOW_SERVER_URL: `http://127.0.0.1:${P.gh}/beta-server/server.json`, AOW_RELAY_PORT: String(P.relay), KENSHI_PATH: kenshi, AOW_SWAP_PATIENCE: '20000', XDG_CONFIG_HOME: path.join(WORK, 'config'), XDG_DATA_HOME: path.join(WORK, 'data'), HOME: WORK };
const count = path.join(WORK, 'starts'); // each start has a debugging port of its own: what the client started before may still hold the last one
fs.writeFileSync(script, `#!/bin/sh\ncd "${installed}" || exit 1\nn=$(cat "${count}" 2>/dev/null || echo 0); echo $((n + 1)) > "${count}"\nexec "${installed}/ArtOfWarOnline" "$@" --no-sandbox --disable-gpu --remote-debugging-port=$((${P.debug} + n)) >> "${path.join(WORK, 'client.log')}" 2>&1\n`, { mode: 0o755 });
const start = () => spawn(script, [], { env, stdio: 'ignore', detached: true }).unref();
const running = () => spawnSync('pgrep', ['-af', 'ArtOfWarOnline'], { encoding: 'utf8' }).stdout.split('\n').filter((l) => l.includes(`${installed}/ArtOfWarOnline `) && !l.includes('--type=')).map((l) => parseInt(l, 10)); // without Chromium's helpers
 cleanup.push(() => { for (const p of running()) process.kill(p); });
const windows = async () => (await Promise.all(Array.from({ length: Number(read(count) ?? 0) }, (_, i) => fetch(`http://127.0.0.1:${P.debug + i}/json/list`, { signal: AbortSignal.timeout(2000) }).then((r) => r.json()).catch(() => [])))).flat().filter((t) => t.type === 'page' && /index\.html/.test(t.url));
let page = null; // the window, through the debugging port
async function attach(ms = 40000) {
  const at = await until('the window', async () => (await windows())[0]?.webSocketDebuggerUrl, ms);
  const ws = new WebSocket(at), waiting = new Map(); let n = 0; ws.setMaxListeners(0); await new Promise((res, rej) => { ws.on('open', res); ws.on('error', rej); }); ws.on('message', (d) => { const m = JSON.parse(d); waiting.get(m.id)?.(m); waiting.delete(m.id); });
  const ask = (method, params) => new Promise((res, rej) => { if (ws.readyState !== WebSocket.OPEN) return rej(new Error('the window is gone')); const id = ++n; waiting.set(id, (m) => (m.error ? rej(new Error(m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id, method, params })); ws.once('close', () => rej(new Error('the window is gone'))); });
  const js = async (expression) => { const r = await ask('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text); return r.result.value; };
  page = { js, text: (sel) => js(`document.querySelector(${JSON.stringify(sel)})?.innerText ?? ''`), click: (sel) => js(`document.querySelector(${JSON.stringify(sel)}).click()`), shown: (sel) => js(`!!document.querySelector(${JSON.stringify(sel)})?.offsetParent`),
    shot: async (name) => fs.writeFileSync(path.join(OUT, `${name}.png`), Buffer.from((await ask('Page.captureScreenshot', { format: 'png' })).data, 'base64')), close: () => ws.close() };
  await until('the page to be ready', () => js("typeof aow !== 'undefined' && !!document.querySelector('#statusClient')?.innerText"), ms); return page;
}
const see = (sel, what, ms) => until(`${sel} to say ${what}`, async () => (what.test(await page.text(sel)) ? page.text(sel) : null), ms);

start(); await attach();
check(`it found the server by itself (${(await see('#statusServer', /beta · day/)).trim()})`, true);
const name = json(path.join(HOME, 'client-settings.json')).name; check(`it made a name for the player (${name})`, /^\w+ \w+ \d+$/.test(name)); check('the player\'s key goes by the server, not by its address', /^[0-9a-f]{64}$/.test(read(path.join(HOME, 'keys', 'aow-beta.key')) ?? ''));
await until('Meitou', () => json(path.join(HOME, 'meitou', 'current.json'))); check(`it installed the Meitou the server runs (${json(path.join(HOME, 'meitou', 'current.json')).version}), not the newest`, json(path.join(HOME, 'meitou', 'current.json')).version === OURS);
await see('#meCard', /at the council/); await until('the choice', () => page.shown('#whoForm')); await page.shot('1-first-start');

await page.click('#playBtn'); check(`before the game server is up, Play says so (${await see('#playNote', /not up yet/)})`, true);
const nation = await page.js("(() => { const f = document.getElementById('whoForm').elements; f.newName.value = 'Liu Bei'; f.nation.value = [...f.nation.options].find((o) => o.value).value; f.newName.form.requestSubmit(); return f.nation.selectedOptions[0].text.split(' · ')[0]; })()");
await until('the nation', async () => (await page.text('#meCard')).includes(nation)); check(`the player joined ${nation} at the council, with no game server`, /Liu Bei/.test(await page.text('#meCard')));
await page.click('[data-rename]'); await page.js("(() => { const f = document.getElementById('nameForm').elements; f.name.value = 'Ana Ñ'; f.name.form.requestSubmit(); })()");
await until('the new name', async () => /Ana Ñ/.test(await page.text('#meCard')) && (await page.text('#meCard')).includes(nation)); check('they took another name and kept their character', true); await page.shot('2-at-the-council');

await new Promise((r) => field_.listen(P.game, '127.0.0.1', r)); cleanup.push(() => field_.close()); field = { state: 'up' };
await page.click('#playBtn'); await until('the player in the game', () => players.has('Ana Ñ')); const g = json(path.join(WORK, 'games.jsonl'));
check(`Play started the game through the relay, without mods (${g.args.join(' ').replace(HOME, '…')})`, g.mods === '' && g.kenshi === kenshi && g.args.join(' ').startsWith(`--transport tcp --connect 127.0.0.1:${P.relay} --player-id Ana Ñ --mods-cfg `)); await sleep(500); await page.shot('3-playing');
const big = crypto.randomBytes(1 << 20).toString('hex'), echo = async () => { heard = ''; players.get('Ana Ñ').write(big); await until('the echo', () => heard.length >= big.length); return heard === big; };
check('two megabytes went to the game and back, whole', await echo());
page.close(); await page.js('aow.win("close")').catch(() => {}); await sleep(1500); check('with the window closed the client stays on and the game goes on', running().length === 1 && await echo());
start(); await attach(); check('started again, it shows its window, with the game still running', await page.js("document.getElementById('playBtn').disabled"));
players.get('Ana Ñ').resetAndDestroy(); check(`a lost link is told (${await see('#playNote', /lost/)})`, true); await page.shot('4-link-lost');

serve(herdFile); // the server's keeper has just given it a mod
await page.click('#playBtn'); check(`a client that does not know the server's mods says so (${await see('#playNote', /does not know yet/)})`, players.size === 0);

clients.unshift(broken); // what the new version will find when it starts
await until('the new version to be ready', () => page.shown('#clientRestart'), 60000); await page.shot('5-new-version-ready'); await page.click('#clientRestart'); page.close(); await until('the old version to close', async () => !(await windows()).length);
await attach(); check(`one click, and version ${V2} runs (was ${V1})`, (await page.js('aow.info()')).value.version === V2); await until('the old one to go', () => !fs.existsSync(`${installed}.old`)); check('it is where the shortcuts look, and the old one is gone', read(path.join(installed, '.aow-version')).trim() === V2);
await see('#statusServer', /beta · day/); await see('#meCard', /Liu Bei/); await page.shot('6-updated'); check('the player, their character and the Meitou are as they were', json(path.join(HOME, 'meitou', 'current.json')).version === OURS);
await until('the mod', () => read(path.join(`${HOME}-Game`, 'mods', 'Herd', 'art', 'a.dds'))); check('the new version knows the mod and fetched it by itself', json(path.join(`${HOME}-Game`, 'mods.json')).Herd.sha256 === herdFile.sha256);
await page.click('[data-page="mods"]'); await see('#modsPage', /plays with 1 mod by Somebody/); await see('#modsPage', /All of them are in place/); await page.shot('6-mods');
serve(flockFile); await until('the second mod', () => read(path.join(`${HOME}-Game`, 'mods', 'Flock', 'Flock.mod')), 50000); check('the server took up another mod, and the open client fetched it with nothing pressed', /plays with 2 mods/.test(await see('#modsPage', /plays with 2 mods by Somebody/)));
check(`its foot says so on that page too (${(await see('#statusServer', /2 mods/)).trim()})`, true); await page.click('[data-page="hall"]');
await page.click('#playBtn'); await until('the player in the game again', () => players.has('Ana Ñ')); const g2 = json(path.join(WORK, 'games.jsonl')) ?? JSON.parse(read(path.join(WORK, 'games.jsonl')).trim().split('\n').at(-1));
check('Play started the game with both, in a folder that stands for her Kenshi', g2.mods === 'Herd.mod\r\nFlock.mod\r\n' && g2.kenshi === `${HOME}-Game` && read(path.join(g2.kenshi, 'data', 'gamedata.base')) === 'data/gamedata.base'); check('her own Kenshi and her own mods are as they were', asItWas() === before);
players.get('Ana Ñ').resetAndDestroy(); await see('#playNote', /lost/);

await until('the broken version to be ready', () => page.shown('#clientRestart'), 60000); await page.js('aow.win("close")').catch(() => {}); page.close(); await until('closed', () => running().length === 0);
start(); await until('the swap to give up', () => /the old version stays/.test(read(path.join(HOME, 'cache', 'client-update.log')) ?? ''), 90000); await attach();
check(`a version that does not work is taken back: ${V2} runs`, (await page.js('aow.info()')).value.version === V2 && json(path.join(HOME, 'cache', 'client-update.json')).broken === true); await sleep(4000); check('and it is not offered again', !(await page.shown('#clientRestart'))); await page.shot('7-after-a-broken-one');
console.log(`\nscreenshots in ${OUT}\n${read(path.join(HOME, 'cache', 'client-update.log'))}`); await page.js('aow.win("close")').catch(() => {}); await sleep(1000);
done(checks.every(Boolean) ? 0 : 1);
