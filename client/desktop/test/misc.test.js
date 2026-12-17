'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const settings = require('../lib/settings');
const { keyFor, fileName } = require('../lib/key');
const { gameArgs, launch, lastWords } = require('../lib/launch');
const { firstName } = require('../lib/names');
const { AowApi } = require('../lib/api');
const { findKenshi, findMapImage } = require('../lib/kenshi');
const { root } = require('../lib/paths');
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'aow-'));

test('settings: defaults, only valid values are kept', () => {
  const f = path.join(tmp(), 's.json');
  const s = settings.load(f); assert.equal(s.repository, 'VlcekM/MeitouClient'); assert.equal(s.channel, 'stable');
  const r = settings.save(f, s, { name: 'Sun Wu', server: 'aow.example.org:4043', channel: 'weekly', game: 'x y:1', keep: 3, mapBounds: { minX: 0, maxX: 10, minZ: 0, maxZ: 10 } });
  assert.deepEqual(r.refused, ['channel', 'game']);
  const again = settings.load(f); assert.equal(again.name, 'Sun Wu'); assert.equal(again.keep, 3); assert.equal(again.channel, 'stable'); assert.equal(again.mapBounds.maxX, 10);
});

test('settings: nothing is needed to play on the beta server, and the old defaults nobody chose are dropped once', () => {
  const f = path.join(tmp(), 's.json'), old = { name: 'Sun Wu', server: '127.0.0.1:4043', game: '127.0.0.1:27015' };
  assert.equal(settings.load(f).server, ''); assert.equal(settings.load(f).selfUpdate, true);
  fs.writeFileSync(f, JSON.stringify(old)); let s = settings.load(f); assert.deepEqual([s.name, s.server, s.game], ['Sun Wu', '', '']);
  s = settings.save(f, s, { server: '127.0.0.1:4043' }).settings; assert.equal(settings.load(f).server, '127.0.0.1:4043', 'written by the player now: it stays');
  assert.deepEqual(settings.save(f, s, { server: 'https://aow.example.org', game: '' }).refused, []); assert.deepEqual(settings.save(f, s, { server: 'http://aow.example.org' }).refused, ['server']);
  for (let i = 0; i < 50; i++) { const n = firstName(); assert.ok(n.length <= 24 && /^[A-Z][a-z]+ [A-Z][a-z]+ \d{2,3}$/.test(n), n); assert.deepEqual(settings.save(f, s, { name: n }).refused, []); }
});

test('paths: one folder per platform, AOW_HOME wins', () => {
  assert.equal(root({ LOCALAPPDATA: 'C:\\Users\\a\\AppData\\Local' }, 'win32'), path.join('C:\\Users\\a\\AppData\\Local', 'ArtOfWarOnline'));
  assert.equal(root({ XDG_DATA_HOME: '/x' }, 'linux'), '/x/ArtOfWarOnline');
  assert.equal(root({ AOW_HOME: '/y' }, 'linux'), '/y');
});

test('the player\'s key: made once, the same file name as the game plugin\'s', () => {
  const d = tmp();
  assert.equal(fileName('aow.example.org:4043'), 'aow-aow.example.org_4043.key');
  const k = keyFor('h:4043', { platform: 'linux', fallback: d }); assert.match(k, /^[0-9a-f]{64}$/);
  assert.equal(keyFor('h:4043', { platform: 'linux', fallback: d }), k);
  const win = tmp(); fs.mkdirSync(path.join(win, 'KenshiMP')); fs.writeFileSync(path.join(win, 'KenshiMP', 'aow-h_4043.key'), 'a'.repeat(64));
  assert.equal(keyFor('h:4043', { platform: 'win32', env: { APPDATA: win }, fallback: d }), 'a'.repeat(64), 'shares the plugin\'s key on Windows');
});

test('Meitou starts as a client of the game server, from its own folder', () => {
  assert.deepEqual(gameArgs({ game: 'war.example.org:27015', name: 'Sun Wu' }), ['--connect', 'war.example.org:27015', '--player-id', 'Sun Wu']);
  assert.throws(() => gameArgs({ game: '--evil' }), /host:port/);
  let seen; const r = launch({ current: { dir: '/m/0.15.2', exe: 'MeitouClient' }, game: 'h:1', name: 'n', kenshiDir: '/k', spawnImpl: (exe, args, o) => { seen = { exe, args, o }; return { pid: 7, unref() {} }; } });
  assert.equal(r.pid, 7); assert.equal(seen.exe, path.join('/m/0.15.2', 'MeitouClient')); assert.equal(seen.o.cwd, '/m/0.15.2'); assert.equal(seen.o.env.KENSHI_PATH, '/k');
  assert.throws(() => launch({ current: null }), /not installed/);
});

test('for the beta server Meitou goes through the relay, without the player\'s mods, and what it said last is kept', async () => {
  assert.deepEqual(gameArgs({ game: 'ignored:1', name: 'Sun Wu', relay: 5001, modsCfg: '/c/no-mods.cfg' }), ['--transport', 'tcp', '--connect', '127.0.0.1:5001', '--player-id', 'Sun Wu', '--mods-cfg', '/c/no-mods.cfg']);
  const d = tmp(), log = path.join(d, 'cache', 'game.log'), say = async (script) => {
    fs.writeFileSync(path.join(d, 'game'), `#!/bin/sh\n${script}\n`, { mode: 0o755 }); const r = launch({ current: { dir: d, exe: 'game' }, name: 'n', relay: 1, log }); r.child.ref(); return new Promise((resolve) => r.child.on('exit', resolve));
  };
  if (process.platform === 'win32') return;
  assert.equal(await say('echo "replica   seat 3 as n on tcp, tick 9"; echo "replica   the connection closed: timed out" >&2; echo "bye"; exit 3'), 3); assert.equal(lastWords(log), 'the connection closed: timed out');
  await say('echo loading; echo "cannot connect to 127.0.0.1:1: refused" >&2; exit 3'); assert.equal(lastWords(log), 'cannot connect to 127.0.0.1:1: refused');
  assert.equal(lastWords(path.join(d, 'none')), null);
});

test('the map API client sends the key and turns refusals into codes', async () => {
  const calls = [];
  const fetchImpl = async (url, o) => { calls.push({ url, o }); return url.includes('army=9') ? new Response(JSON.stringify({ error: 'gone', code: 'table_lost' }), { status: 404 }) : new Response('{"tables":[]}', { status: 200 }); };
  const api = new AowApi({ server: 'h:4043', name: 'Sun Wu', key: 'b'.repeat(64), fetchImpl });
  assert.deepEqual(await api.tables(), { tables: [] });
  assert.equal(calls[0].url, 'http://h:4043/v1/table?name=Sun+Wu'); assert.equal(calls[0].o.headers.authorization, `Bearer ${'b'.repeat(64)}`);
  await assert.rejects(api.table(9), (e) => e.code === 'table_lost' && e.status === 404);
  await api.edit(3, { op: 'clear' }); assert.deepEqual(JSON.parse(calls[2].o.body), { name: 'Sun Wu', army: 3, edit: { op: 'clear' } });
  const down = new AowApi({ server: 'h:1', name: 'x', fetchImpl: async () => { throw new TypeError('fetch failed'); } });
  await assert.rejects(down.map(), (e) => e.code === 'unreachable');
  const beta = new AowApi({ server: 'https://a-b.example.org/', called: 'the beta server', name: 'x', fetchImpl: async (url) => { assert.equal(url, 'https://a-b.example.org/v1/map'); return new Response('<html>no tunnel</html>', { status: 530 }); } });
  await assert.rejects(beta.map(), (e) => e.code === 'unreachable' && /the beta server does not answer/.test(e.message));
});

test('Kenshi and its GUI_Map.dds are found', () => {
  const d = tmp(), k = path.join(d, 'Kenshi');
  fs.mkdirSync(path.join(k, 'data', 'gui', 'textures'), { recursive: true }); fs.writeFileSync(path.join(k, 'kenshi_x64.exe'), '');
  fs.writeFileSync(path.join(k, 'data', 'gui', 'textures', 'GUI_Map.dds'), 'x');
  const meitou = path.join(d, 'm'); fs.mkdirSync(meitou); fs.writeFileSync(path.join(meitou, 'meitou.local.json'), JSON.stringify({ kenshiPath: k }));
  assert.deepEqual(findKenshi({ meitouDir: meitou, env: {}, platform: 'linux' }), { dir: k, how: 'meitou.local.json' });
  assert.deepEqual(findKenshi({ setting: k, env: {} }), { dir: k, how: 'settings' });
  assert.equal(findKenshi({ env: { KENSHI_PATH: path.join(d, 'nope') }, platform: 'linux' }).dir, null);
  assert.equal(findMapImage(k), path.join(k, 'data', 'gui', 'textures', 'GUI_Map.dds'));
});
