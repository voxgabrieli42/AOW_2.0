import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import http from 'node:http';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { spawn, spawnSync } from 'node:child_process';
import { once } from 'node:events';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';
import WebSocket from 'ws';
import { listenSomewhere } from '../../strategic-server/test/ports.js';
import { startGate } from '../gate.mjs';
import { findKenshi, survey, whenReady } from '../kenshi.mjs';
import { Keeper, gameArgs, nationsEnv, ownSaves, secret } from '../game.mjs';
import { modsOf, readyMods } from '../mods.mjs';
import { Tunnel, addressOf, publish } from '../tunnel.mjs';

const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'aow-server-')), quiet = () => {}, portOf = (s) => s.address().port;
const beta = { id: 'beta', name: 'Test', meitou: '1.2.3', maxPlayers: 8, motd: 'hello there' };
const until = async (what, test, ms = 8000) => { for (const t = Date.now(); Date.now() - t < ms; ) { const v = await test(); if (v) return v; await new Promise((r) => setTimeout(r, 25)); } throw new Error(`never: ${what}`); };

async function door(more = {}) {
  const asked = [], api = await listenSomewhere((p) => http.createServer((req, res) => { let body = ''; req.on('data', (d) => { body += d; }); req.on('end', () => { asked.push({ method: req.method, url: req.url, headers: req.headers, body }); res.writeHead(req.url.includes('tag') ? 304 : 200, { etag: '"x"', 'content-type': 'application/json' }); res.end(req.url.includes('tag') ? undefined : '{"day":7}'); }); }).listen(p, '127.0.0.1'));
  const players = new Set(), game = await listenSomewhere((p) => net.createServer((s) => { players.add(s); s.on('close', () => players.delete(s)); s.on('error', quiet); s.on('data', (d) => s.write(d)); }).listen(p, '127.0.0.1'));
  const gate = await listenSomewhere((port) => startGate({ port, map: portOf(api), game: portOf(game), beta, log: quiet, state: () => ({ state: 'up' }), ...more }));
  return { asked, players, api, game, gate, at: `127.0.0.1:${portOf(gate)}`, close: () => { for (const s of players) s.destroy(); for (const s of [api, game, gate]) { s.close(); s.closeAllConnections?.(); } } };
}

test('door: the map API passes, with the player\'s address and key, and nothing else of the machine does', async () => {
  const d = await door();
  try {
    const r = await fetch(`http://${d.at}/v1/table?name=Cao`, { headers: { authorization: 'Bearer k', 'cf-connecting-ip': '203.0.113.7', 'x-forwarded-for': '1.1.1.1', cookie: 'no' } });
    assert.deepEqual(await r.json(), { day: 7 }); assert.equal(d.asked[0].url, '/v1/table?name=Cao');
    assert.equal(d.asked[0].headers.authorization, 'Bearer k'); assert.equal(d.asked[0].headers['x-forwarded-for'], '203.0.113.7'); assert.equal(d.asked[0].headers.cookie, undefined);
    await fetch(`http://${d.at}/v1/play`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: '{"name":"Cao"}' }); assert.equal(d.asked[1].body, '{"name":"Cao"}');
    assert.equal((await fetch(`http://${d.at}/v1/map?tag`, { headers: { 'if-none-match': '"x"' } })).status, 304);
    for (const p of ['/', '/api/state', '/api/wipe', '/v1', '/../v1/map']) assert.equal((await fetch(`http://${d.at}${p}`)).status, p === '/../v1/map' ? 200 : 404, p);
    assert.equal((await fetch(`http://${d.at}/v1/map`, { method: 'DELETE' })).status, 404);
    const s = await (await fetch(`http://${d.at}/server.json`)).json(); assert.equal(s.id, 'beta'); assert.equal(s.meitou, '1.2.3'); assert.deepEqual(s.game, { up: true, state: 'up', players: 0, most: 8 });
    d.api.close(); d.api.closeAllConnections?.(); const gone = await fetch(`http://${d.at}/v1/map`); assert.equal(gone.status, 502); assert.equal((await gone.json()).code, 'restarting');
  } finally { d.close(); }
});

test('door: the game goes through both ways, whole and in order, and ends on both sides', async () => {
  const d = await door();
  try {
    const ws = new WebSocket(`ws://${d.at}/play`, { perMessageDeflate: false }); await once(ws, 'open');
    const sent = Buffer.alloc(3 << 20, 0).map((_, i) => (i * 31 + (i >> 8)) & 255), back = []; let got = 0; ws.on('message', (m, binary) => { assert.ok(binary); back.push(m); got += m.length; });
    for (let i = 0; i < sent.length; i += 50000) ws.send(sent.subarray(i, i + 50000));
    await until('all of it back', () => got === sent.length); assert.ok(Buffer.concat(back).equals(sent));
    assert.equal((await (await fetch(`http://${d.at}/server.json`)).json()).game.players, 1);
    ws.close(); await until('the game saw them leave', () => d.players.size === 0); assert.equal((await (await fetch(`http://${d.at}/server.json`)).json()).game.players, 0);
    const other = new WebSocket(`ws://${d.at}/play`); await once(other, 'open'); await until('joined', () => d.players.size === 1); for (const s of d.players) s.destroy();
    await once(other, 'close');
  } finally { d.close(); }
});

test('door: refuses the game when there is none, too many at once, and any other path', async () => {
  const d = await door({ mostEach: 2 }), open = [];
  const answer = (p, who) => new Promise((resolve) => { const ws = new WebSocket(`ws://${d.at}${p}`, { headers: who ? { 'cf-connecting-ip': who } : {} }); ws.on('open', () => { open.push(ws); resolve(101); }); ws.on('unexpected-response', (_q, r) => resolve(r.statusCode)); ws.on('error', quiet); });
  try {
    assert.equal(await answer('/play', 'a'), 101); assert.equal(await answer('/play', 'a'), 101); assert.equal(await answer('/play', 'a'), 503); assert.equal(await answer('/play', 'b'), 101);
    assert.equal(await answer('/v1/map'), 404); assert.equal(await answer('/console'), 404);
    for (const s of d.players) s.destroy(); d.game.close(); await until('closed', () => !d.game.listening); assert.equal(await answer('/play', 'c'), 502);
  } finally { for (const w of open) w.terminate(); d.close(); }
});

test('kenshi: found where it is copied to, and not used before it is all there', async () => {
  const home = tmp(), put = (f, size = 1) => { fs.mkdirSync(path.dirname(path.join(home, f)), { recursive: true }); fs.writeFileSync(path.join(home, f), Buffer.alloc(size)); };
  assert.equal(findKenshi({}, home), null); put('kenshi/Kenshi/data/gamedata.base'); assert.equal(findKenshi({}, home), path.join(home, 'kenshi', 'Kenshi'), 'scp -r into a folder that was there');
  const dir = path.join(home, 'kenshi', 'Kenshi'); assert.deepEqual(survey(dir).missing, ['newwworld.mod', 'dialogue.mod', 'rebirth.mod']);
  for (const f of ['Newwworld.mod', 'Dialogue.mod', 'rebirth.mod', '.big.dds.A1b2C3']) put(`kenshi/Kenshi/data/${f}`);
  assert.equal(survey(dir).partial, true, 'rsync is in the middle of a file');
  const told = []; let n = 0; const steps = [() => fs.rmSync(path.join(dir, 'data', '.big.dds.A1b2C3')), () => put('kenshi/Kenshi/data/more', 10)];
  const ready = await whenReady({ find: () => findKenshi({}, home), still: 60, every: 25, tell: (s) => told.push(s.state), sleep: async (ms) => { steps[n++]?.(); await new Promise((r) => setTimeout(r, ms)); } });
  assert.equal(ready, dir); assert.ok(told.length >= 3 && told.every((s) => s === 'receiving Kenshi'));
  assert.equal(await whenReady({ find: () => null, every: 1, stop: (() => { let i = 0; return () => i++ > 2; })() }), null, 'told to stop while it waits');
});

// A Meitou that has only a console: it notes how it was started, and saves when it is told to stop.
const FAKE = `#!/usr/bin/env node
import fs from 'node:fs'; import net from 'node:net'; import path from 'node:path';
import { packet, packets } from ${JSON.stringify(new URL('../../strategic-server/src/rcon.js', import.meta.url).href)};
const dir = process.env.MEITOU_DATA_DIR, arg = (n) => process.argv[process.argv.indexOf(n) + 1], note = (o) => fs.appendFileSync(path.join(dir, 'lives.jsonl'), JSON.stringify(o) + '\\n');
if (process.argv.includes('--load') && fs.readFileSync(path.join(arg('--load'), 'quick.save'), 'utf8') === 'torn') { note({ torn: path.basename(arg('--load')) }); process.exit(1); }
note({ args: process.argv.slice(2), kenshi: process.env.KENSHI_PATH, map: process.env.AOW_MAP_URL, heap: process.env.DOTNET_GCHeapHardLimit, mods: fs.readFileSync(arg('--mods-cfg'), 'utf8') });
net.createServer((s) => { const feed = packets(); s.on('error', () => {}); s.on('data', (d) => { for (const p of feed(d)) {
  if (p.type === 3) { s.write(packet(p.text === process.env.MEITOU_RCON_PASSWORD ? p.id : -1, 2, '')); continue; }
  if (p.type === 0) { s.write(packet(p.id, 0, '')); continue; }
  if (p.text === 'status --json') s.write(packet(p.id, 0, JSON.stringify({ players: ['Cao'] })));
  else if (p.text.startsWith('save')) { note({ saved: p.text }); s.write(packet(p.id, 0, 'saved')); }
  else if (p.text === 'stop') { fs.mkdirSync(path.join(dir, 'save', 'beta'), { recursive: true }); fs.writeFileSync(path.join(dir, 'save', 'beta', 'quick.save'), 'whole'); note({ stopped: true }); s.write(packet(p.id, 0, 'saved, stopping')); setTimeout(() => process.exit(0), 50); }
} }); }).listen(Number(arg('--rcon-port')), '127.0.0.1');
process.on('SIGTERM', () => { note({ killed: true }); process.exit(143); });
`;

test('keeper: starts without mods, saves now and then, stops by saving, goes on from the save, and starts again after a fall', async (t) => {
  t.after(() => { keeper.leaving = true; keeper.child?.kill('SIGKILL'); });
  const dir = tmp(), exe = path.join(dir, 'MeitouClient.mjs'); fs.writeFileSync(exe, FAKE, { mode: 0o755 });
  const probe = await listenSomewhere((p) => net.createServer().listen(p, '127.0.0.1')), rcon = portOf(probe); probe.close(); await once(probe, 'close');
  const files = { rcon: path.join(dir, 'data', 'rcon.password'), admin: path.join(dir, 'data', 'admin.password'), game: path.join(dir, 'data', 'game.json'), saves: path.join(dir, 'game'), meitou: dir };
  const make = () => new Keeper({ beta, files, ports: { game: 4055, rcon }, ready: async () => '/the/kenshi', install: async () => exe, saveEvery: 1, stopWithin: 5000, log: quiet });
  const lives = () => fs.readFileSync(path.join(files.saves, 'lives.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l)), state = () => JSON.parse(fs.readFileSync(files.game, 'utf8'));
  assert.equal(secret(files.rcon), secret(files.rcon)); assert.equal(fs.statSync(files.rcon).mode & 0o777, 0o600);

  let keeper = make(), over = keeper.run();
  await until('up', () => fs.existsSync(files.game) && state().state === 'up', 15000); assert.equal(state().players, 1); assert.equal(state().meitou, '1.2.3');
  const first = lives()[0]; assert.equal(first.kenshi, '/the/kenshi'); assert.equal(first.mods, '', 'no mods, whatever that copy of Kenshi has enabled'); assert.equal(first.heap, '140000000');
  for (const [a, b] of [['--transport', 'tcp'], ['--listen', '4055'], ['--max-players', '8'], ['--motd', 'hello there'], ['--nav-prebake', 'none']]) assert.equal(first.args[first.args.indexOf(a) + 1], b);
  assert.ok(first.args.includes('--new-game')); await until('a save', () => lives().some((l) => l.saved === 'save beta'), 15000);
  keeper.leaving = true; await over; assert.ok(lives().some((l) => l.stopped) && !lives().some((l) => l.killed), 'told to stop through its console, not killed'); assert.equal(state().state, 'down');

  const save = (name, text, ago) => { const d = path.join(files.saves, 'save', name); fs.mkdirSync(d, { recursive: true }); fs.writeFileSync(path.join(d, 'quick.save'), text); const t = Date.now() / 1000 - ago; fs.utimesSync(path.join(d, 'quick.save'), t, t); };
  save('beta', 'whole', 60); save('autosave1', 'whole', 600); save('autosave2', 'torn', 10); fs.mkdirSync(path.join(files.saves, 'save', 'not-a-save')); assert.deepEqual(ownSaves(files.saves).map((p) => path.basename(p)), ['autosave2', 'beta', 'autosave1']);
  keeper = make(); over = keeper.run(); await until('up again', () => state().state === 'up', 30000); const from = lives().filter((l) => l.args).at(-1).args;
  assert.ok(lives().some((l) => l.torn === 'autosave2'), 'the newest one first'); assert.equal(from[from.indexOf('--load') + 1], path.join(files.saves, 'save', 'beta'), 'and the one before it when that does not load'); assert.ok(!from.includes('--new-game'));
  keeper.child.kill('SIGKILL'); await until('it noticed', () => state().state === 'down' && /in 10 s/.test(state().again), 15000); await until('and started it again', () => lives().filter((l) => l.args).length === 3, 20000);
  keeper.leaving = true; await over;
  for (const n of ['autosave1', 'autosave2', 'beta']) save(n, 'torn', 5); const n = lives().length; keeper = make(); over = keeper.run(); await until('it tells that none loads', () => state().why === 'none of its saves loads', 60000);
  assert.ok(lives().slice(n).every((l) => l.torn), 'a new world is never begun over an old one'); keeper.leaving = true; await over;
});

test('keeper: when the copy of Kenshi changes under it, the server is saved, stopped, and started again from the whole copy', async (t) => {
  const dir = tmp(), exe = path.join(dir, 'MeitouClient.mjs'), kenshi = path.join(dir, 'kenshi'); fs.writeFileSync(exe, FAKE, { mode: 0o755 }); fs.mkdirSync(path.join(kenshi, 'data'), { recursive: true }); fs.writeFileSync(path.join(kenshi, 'data', 'a'), '1');
  const probe = await listenSomewhere((p) => net.createServer().listen(p, '127.0.0.1')), rcon = portOf(probe); probe.close(); await once(probe, 'close');
  const files = { rcon: path.join(dir, 'r'), admin: path.join(dir, 'a'), game: path.join(dir, 'game.json'), saves: path.join(dir, 'game'), meitou: dir }, log = [];
  const keeper = new Keeper({ beta, files, ports: { game: 4055, rcon }, ready: async () => kenshi, install: async () => exe, checkEvery: 1, stopWithin: 5000, log: (l) => log.push(l) }), over = keeper.run(); t.after(() => { keeper.leaving = true; keeper.child?.kill('SIGKILL'); });
  const lives = () => fs.readFileSync(path.join(files.saves, 'lives.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l)), state = () => JSON.parse(fs.readFileSync(files.game, 'utf8')).state;
  await until('up', () => fs.existsSync(files.game) && state() === 'up', 15000); fs.writeFileSync(path.join(kenshi, 'data', 'b'), '22');
  await until('started again', () => lives().filter((l) => l.args).length === 2, 40000); assert.ok(log.some((l) => /copy of Kenshi has changed/.test(l))); assert.ok(lives().some((l) => l.stopped) && !lives().some((l) => l.killed)); assert.ok(lives().filter((l) => l.args)[1].args.includes('--load'));
  keeper.leaving = true; await over;
});

// Two packages as their creators make them, and a catalogue that pins them.
function creators(dir) {
  const pack = (id, folder, files, needs) => {
    const at = path.join(dir, 'made', folder); for (const [f, text] of Object.entries(files)) { fs.mkdirSync(path.dirname(path.join(at, f)), { recursive: true }); fs.writeFileSync(path.join(at, f), text); }
    const zip = path.join(dir, `${id}.zip`), r = spawnSync('python3', ['-I', '-c', 'import os,sys,zipfile\nz=zipfile.ZipFile(sys.argv[1],"w")\nfor d,_,fs in os.walk(sys.argv[2]):\n  for f in fs: p=os.path.join(d,f); z.write(p, os.path.relpath(p, os.path.dirname(sys.argv[2])))\nz.close()', zip, at], { encoding: 'utf8' }); assert.equal(r.status, 0, r.stderr);
    const body = fs.readFileSync(zip); return { id, version: '1.0.0', folder, url: `https://example.org/${id}.zip`, size: body.length, sha256: crypto.createHash('sha256').update(body).digest('hex'), ...(needs && { needs }) };
  };
  const catalogue = { order: ['frame', 'herd'], mods: [{ id: 'beasts', name: 'Beasts', packages: [pack('herd', 'Herd', { 'Herd.mod': 'herd', 'art/a.dds': 'picture' }, ['frame']), pack('frame', 'Frame', { 'Frame.mod': 'frame' })] }] };
  return { catalogue, fetchImpl: async (url) => new Response(fs.readFileSync(path.join(dir, url.split('/').pop()))) };
}

test('keeper: the mods beta.json names are installed beside the copy of Kenshi, which stays as it is, and the game runs with those', async (t) => {
  const dir = tmp(), exe = path.join(dir, 'MeitouClient.mjs'), kenshi = path.join(dir, 'kenshi'), { catalogue, fetchImpl } = creators(dir), modded = { ...beta, mods: ['beasts'] }, states = [];
  fs.writeFileSync(exe, FAKE, { mode: 0o755 }); fs.mkdirSync(path.join(kenshi, 'data'), { recursive: true }); fs.writeFileSync(path.join(kenshi, 'data', 'gamedata.base'), 'base');
  const probe = await listenSomewhere((p) => net.createServer().listen(p, '127.0.0.1')), rcon = portOf(probe); probe.close(); await once(probe, 'close');
  const files = { rcon: path.join(dir, 'r'), admin: path.join(dir, 'a'), game: path.join(dir, 'game.json'), saves: path.join(dir, 'game'), view: path.join(dir, 'view'), meitou: dir };
  const keeper = new Keeper({ beta: modded, files, ports: { game: 4055, rcon, map: 4053 }, ready: async () => kenshi, install: async () => exe, mods: (o) => readyMods({ ...o, catalogue, fetchImpl }), stopWithin: 5000, log: (l) => states.push(l) }), over = keeper.run();
  t.after(() => { keeper.leaving = true; keeper.child?.kill('SIGKILL'); });
  await until('up', () => fs.existsSync(files.game) && JSON.parse(fs.readFileSync(files.game, 'utf8')).state === 'up', 15000); keeper.leaving = true; await over;
  const life = JSON.parse(fs.readFileSync(path.join(files.saves, 'lives.jsonl'), 'utf8').split('\n')[0]); assert.equal(life.kenshi, files.view); assert.equal(life.map, 'http://127.0.0.1:4053', 'where our mod reads the nations'); assert.equal(life.mods, 'Frame.mod\r\nHerd.mod\r\n');
  assert.equal(fs.readFileSync(path.join(files.view, 'data', 'gamedata.base'), 'utf8'), 'base'); assert.equal(fs.readFileSync(path.join(files.view, 'mods', 'Herd', 'art', 'a.dds'), 'utf8'), 'picture');
  assert.deepEqual(fs.readdirSync(kenshi), ['data']); assert.ok(states.some((s) => /installing Beasts \(1 of 2\)/.test(s)), 'the door tells the players what it is doing');
  assert.deepEqual(modsOf(modded, catalogue), ['frame', 'herd'].map((id) => ({ id, version: '1.0.0', file: catalogue.mods[0].packages.find((p) => p.id === id).sha256.slice(0, 12) })));
});

test('the mods in beta.json are in the catalogue, and the door and the published address tell them', async () => {
  const own = JSON.parse(fs.readFileSync(new URL('../beta.json', import.meta.url), 'utf8')); assert.ok(Array.isArray(own.mods)); assert.ok(modsOf(own).length >= own.mods.length);
  assert.deepEqual(addressOf('https://a.trycloudflare.com', own).mods, modsOf(own)); assert.deepEqual(addressOf('https://a.trycloudflare.com', beta).mods, []);
  const d = await door(); try { assert.deepEqual((await (await fetch(`http://${d.at}/server.json`)).json()).mods, []); } finally { d.close(); }
});

test('the nations live in the game when beta.json says so, and begin as the strategic server left them', () => {
  const dir = tmp(), files = { data: dir }, ports = { map: 4053 }, mod = { ...beta, world: 'mod' };
  assert.deepEqual(nationsEnv({ beta, ports, files }), { AOW_MAP_URL: 'http://127.0.0.1:4053' });
  assert.deepEqual(nationsEnv({ beta: mod, ports, files }), { AOW_MAP_LISTEN: '4053' }, 'a server that never had another world');
  fs.writeFileSync(path.join(dir, 'world.json'), '{}'); assert.deepEqual(nationsEnv({ beta: mod, ports, files }), { AOW_MAP_LISTEN: '4053', AOW_WORLD_FROM: path.join(dir, 'world.json') });
  const programs = (b) => { const f = path.join(dir, 'beta.json'); fs.writeFileSync(f, JSON.stringify(b)); const r = spawnSync(process.execPath, ['-p', `require(${JSON.stringify(new URL('../ecosystem.config.cjs', import.meta.url).pathname)}).apps.map((a) => a.name).join()`], { env: { ...process.env, AOW_BETA_FILE: f }, encoding: 'utf8' }); return r.stdout.trim(); };
  assert.equal(programs(beta), 'aow-strategic,aow-gate,aow-game,aow-tunnel'); assert.equal(programs(mod), 'aow-gate,aow-game,aow-tunnel', 'no second world beside it');
});

test('keeper: what cannot start is told, and tried again later', async () => {
  const dir = tmp(), files = { rcon: path.join(dir, 'r'), admin: path.join(dir, 'a'), game: path.join(dir, 'game.json'), saves: path.join(dir, 'game'), meitou: dir };
  const keeper = new Keeper({ beta, files, ports: { game: 1, rcon: 1 }, ready: async () => '/k', install: async () => { throw new Error('GitHub answered 404'); }, log: quiet }), over = keeper.run();
  const s = await until('told', () => fs.existsSync(files.game) && JSON.parse(fs.readFileSync(files.game, 'utf8')).why && JSON.parse(fs.readFileSync(files.game, 'utf8'))); assert.equal(s.state, 'down'); assert.equal(s.why, 'GitHub answered 404');
  keeper.leaving = true; await over; assert.deepEqual(gameArgs({ beta: { ...beta, motd: '' }, ports: { game: 1, rcon: 2 }, modsCfg: 'm' }).includes('--motd'), false);
});

test('tunnel: the address is told once it works from outside, published, and made again when it dies', async () => {
  const dir = tmp(), bin = path.join(dir, 'cloudflared'), file = path.join(dir, 'server.json'), sent = [], log = []; let alive = true, refuse = 1;
  fs.writeFileSync(bin, `#!/bin/sh\necho "$@" >> "${dir}/args"; n=$(wc -l < "${dir}/args"); echo "INF |  https://api.trycloudflare.com is asked" >&2; echo "INF |  https://first-second-$n.trycloudflare.com  |" >&2; exec sleep 60\n`, { mode: 0o755 });
  const t = new Tunnel({ bin, gate: 4054, metrics: 4057, repository: 'o/r', file, log: (l) => log.push(l), every: 50, patience: 2, checks: { resolves: async () => true, answers: async () => alive }, send: (repo, f) => { if (refuse-- > 0) throw new Error('gh: no network'); sent.push([repo, JSON.parse(fs.readFileSync(f, 'utf8')).map]); } });
  const over = t.run();
  await until('published', () => sent.length === 1); assert.deepEqual(sent[0], ['o/r', 'https://first-second-1.trycloudflare.com']); assert.ok(log.some((l) => /not published yet: gh: no network/.test(l)));
  const a = JSON.parse(fs.readFileSync(file, 'utf8')); assert.equal(a.game, 'wss://first-second-1.trycloudflare.com/play'); assert.equal(a.id, 'beta');
  assert.match(fs.readFileSync(path.join(dir, 'args'), 'utf8'), /--metrics 127\.0\.0\.1:4057 --url http:\/\/127\.0\.0\.1:4054/);
  alive = false; await until('it noticed', () => log.some((l) => /a new one is made/.test(l))); alive = true;
  await until('a new address', () => sent.length === 2, 20000); assert.equal(sent[1][1], 'https://first-second-2.trycloudflare.com');
  t.stop(); await over;
});

test('the programs run when they are started, also by pm2, which does it through a module of its own', async () => {
  const dir = tmp(), gate = fs.realpathSync(new URL('../gate.mjs', import.meta.url)), env = { ...process.env, AOW_SERVER_HOME: dir, AOW_MAP_PORT: '1', AOW_GAME_PORT: '1' }; delete env.pm_exec_path;
  fs.writeFileSync(path.join(dir, 'container.cjs'), `import(${JSON.stringify(pathToFileURL(gate).href)});`);
  for (const [args, more] of [[[gate], {}], [[path.join(dir, 'container.cjs')], { pm_exec_path: gate }]]) {
    const probe = await listenSomewhere((p) => net.createServer().listen(p, '127.0.0.1')), port = portOf(probe); probe.close(); await once(probe, 'close');
    const c = spawn(process.execPath, args, { env: { ...env, ...more, AOW_GATE_PORT: String(port) }, stdio: 'ignore' });
    try { await until('its door', async () => (await fetch(`http://127.0.0.1:${port}/server.json`).catch(() => null))?.ok); } finally { c.kill(); }
  }
  const c = spawn(process.execPath, [path.join(dir, 'container.cjs')], { env, stdio: 'ignore' }); assert.deepEqual(await once(c, 'exit'), [0, null], 'only read by another, it starts nothing');
});

test('pm2 tells only the keeper to stop, not the game server under it, which would leave without saving', () => {
  const { apps } = createRequire(import.meta.url)('../ecosystem.config.cjs'), game = apps.find((a) => a.name === 'aow-game');
  assert.equal(game.treekill, false); assert.ok(game.kill_timeout >= 120000); // time for a save
});

test('publishing: a release of its own, a pre-release, made the first time and changed afterwards', () => {
  for (const there of [false, true]) {
    const calls = []; publish('o/r', '/x/server.json', { run: (args) => { calls.push(args); return { status: args[1] === 'view' && !there ? 1 : 0 }; } });
    assert.deepEqual(calls[1].slice(0, 4), ['release', there ? 'upload' : 'create', 'beta-server', '/x/server.json']); assert.equal(calls[1].includes('--prerelease'), !there); assert.equal(calls[1].includes('--clobber'), there);
  }
  assert.throws(() => publish('o/r', '/x', { run: (a) => ({ status: 1, stderr: 'HTTP 403: no\nmore' }) }), /^Error: gh: HTTP 403: no$/);
  assert.equal(addressOf('https://a-b.trycloudflare.com', beta).game, 'wss://a-b.trycloudflare.com/play');
});
