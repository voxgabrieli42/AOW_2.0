'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawn } = require('node:child_process');
const { SelfUpdater } = require('../lib/selfupdate');
const { swap, place } = require('../lib/swap');
const { makeZip } = require('./zipwriter');

const EXE = process.platform === 'win32' ? 'ArtOfWarOnline.exe' : 'ArtOfWarOnline';
const read = (f) => { try { return fs.readFileSync(f, 'utf8'); } catch { return null; } };
// A client that notes its start, and opens its window unless it is a broken one
const app = (v, broken) => `#!/bin/sh\necho "${v} $*" >> "$(dirname "$0")/../starts.txt"\n${broken ? 'exit 1' : `sleep 0.2; echo '{"version":"${v}","at":"'$(date -u +%Y-%m-%dT%H:%M:%S.999Z)'"}' > "$(dirname "$0")/../cache/client-started.json"; sleep 1`}\n`;

function home(v = '0.2.0') {
  const h = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-self-')); fs.mkdirSync(path.join(h, 'client', 'resources'), { recursive: true }); fs.mkdirSync(path.join(h, 'cache'));
  fs.writeFileSync(path.join(h, 'client', EXE), app(v), { mode: 0o755 }); fs.writeFileSync(path.join(h, 'client', 'resources', 'app.asar'), `asar ${v}`); fs.writeFileSync(path.join(h, 'client', '.aow-version'), `${v}\n`);
  return h;
}
function github(list) { // [{ v, pre, broken, digest, missing }]
  const zips = new Map(), state = { downloads: 0 };
  const releases = list.map(({ v, pre = false, broken = false, digest = true, missing = false }) => {
    const name = `ArtOfWarOnline-${v}-linux-x64.zip`, top = `ArtOfWarOnline-${v}-linux-x64`;
    const zip = makeZip([{ name: `${top}/` }, { name: `${top}/${EXE}`, data: app(v, broken), mode: 0o100755 }, ...(missing ? [] : [{ name: `${top}/resources/app.asar`, data: `asar ${v}` }])]); zips.set(name, zip);
    return { tag_name: `client-v${v}`, name: v, prerelease: pre, draft: false, published_at: '2026-12-16T00:00:00Z', body: '', html_url: `https://github.com/o/r/releases/tag/client-v${v}`, assets: [{ name, browser_download_url: `https://dl.invalid/${name}`, size: zip.length, digest: digest ? `sha256:${crypto.createHash('sha256').update(digest === 'wrong' ? 'x' : zip).digest('hex')}` : null }] };
  });
  state.fetchImpl = async (url) => {
    if (url.startsWith('https://api.github.com/')) return new Response(JSON.stringify([{ tag_name: 'beta-server', prerelease: true, assets: [{ name: 'server.json' }] }, { tag_name: 'v9.9.9', assets: [] }, ...releases]), { status: 200 });
    state.downloads++; const zip = zips.get(url.split('/').pop()); return zip ? new Response(zip, { status: 200 }) : new Response('', { status: 404 });
  };
  return state;
}
const updater = (h, gh, more = {}) => new SelfUpdater({ home: h, cache: path.join(h, 'cache'), exe: path.join(h, 'client', EXE), version: '0.2.0', fetchImpl: gh.fetchImpl, platform: 'linux-x64', ...more });

test('self-update: the newest release of this client is fetched, checked and made ready, and nothing else changes', async () => {
  const h = home(), gh = github([{ v: '0.4.0-beta.1', pre: true }, { v: '0.3.0' }, { v: '0.2.1' }]), u = updater(h, gh), seen = []; u.on('state', (s) => seen.push(s.progress?.phase));
  await u.update(); assert.equal(u.problem, null); assert.equal(u.pending(), '0.3.0'); assert.deepEqual([u.state().ready, u.state().newer, u.state().installed], ['0.3.0', '0.3.0', true]);
  assert.equal(read(path.join(h, 'client.next', 'resources', 'app.asar')), 'asar 0.3.0'); assert.equal(read(path.join(h, 'client', 'resources', 'app.asar')), 'asar 0.2.0'); assert.ok(seen.includes('download') && seen.includes('unpack')); assert.ok(!fs.existsSync(path.join(h, 'client.download')));
  await u.update(); assert.equal(gh.downloads, 1, 'it is ready already'); assert.equal(updater(h, github([]), { version: '0.3.0' }).pending(), null, 'the new version itself has nothing to do');
});

test('self-update: an older release, one with a wrong or no checksum, or one without the client in it, is left alone', async () => {
  for (const [list, why] of [[[{ v: '0.1.1' }], null], [[{ v: '0.2.0' }], null], [[], null], [[{ v: '0.3.0', digest: 'wrong' }], /checksum/], [[{ v: '0.3.0', digest: false }], /no checksum/], [[{ v: '0.3.0', missing: true }], /app\.asar/]]) {
    const h = home(), u = updater(h, github(list)); await u.update(); assert.equal(u.pending(), null);
    if (why) assert.match(u.problem, why); else assert.equal(u.problem, null);
    assert.ok(!fs.existsSync(path.join(h, 'client.next')) && !fs.existsSync(path.join(h, 'client.download')));
  }
});

test('self-update: what an earlier update left is cleared away, but not a version that came in meanwhile', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const left = home(), a = updater(left, github([])); fs.mkdirSync(path.join(left, 'client.next')); fs.writeFileSync(path.join(left, 'client.next', '.aow-version'), '0.2.0\n'); a.started(); t.mock.timers.tick(31000); assert.ok(!fs.existsSync(path.join(left, 'client.next')));
  const h = home(), b = updater(h, github([{ v: '0.3.0' }])); b.started(); await b.update(); t.mock.timers.tick(31000); assert.equal(b.pending(), '0.3.0'); assert.equal(JSON.parse(read(path.join(h, 'cache', 'client-started.json'))).version, '0.2.0');
});

test('self-update: a copy that the setup did not install is only told', async () => {
  const h = home(), other = path.join(h, 'Desktop'); fs.mkdirSync(other); fs.writeFileSync(path.join(other, EXE), ''); const gh = github([{ v: '0.3.0' }]), u = updater(h, gh, { exe: path.join(other, EXE) });
  await u.update(); assert.equal(gh.downloads, 0); assert.deepEqual([u.state().installed, u.state().ready, u.state().newer], [false, null, '0.3.0']); assert.match(u.state().page, /client-v0\.3\.0/); assert.equal(u.apply(), false);
});

test('self-update: the swap is started with the new version\'s own program, and not tried for ever', async () => {
  const h = home(), runs = []; let t = 1e9; const u = updater(h, github([{ v: '0.3.0' }]), { now: () => t, spawnImpl: (exe, args, o) => { runs.push({ exe, args, o }); return { pid: 9, on() {}, unref() {} }; } }); await u.update();
  assert.equal(u.apply(['artofwar://table/5']), true); assert.equal(runs[0].exe, path.join(h, 'client.next', EXE)); assert.deepEqual(runs[0].args, [path.join(h, 'client.next', 'resources', 'app.asar', 'lib', 'swap.js'), h, String(process.pid), '0.3.0', 'artofwar://table/5']);
  assert.equal(runs[0].o.env.ELECTRON_RUN_AS_NODE, '1'); assert.equal(runs[0].o.cwd, h); assert.equal(u.apply(), true); assert.equal(u.apply(), false, 'twice is enough'); assert.equal(u.state().ready, null); await u.update(); assert.equal(u.pending(), null);
  t += 13 * 3600e3; assert.equal(u.pending(), '0.3.0', 'and again half a day later'); assert.equal(u.apply(), true); assert.equal(u.apply(), true); assert.equal(u.apply(), false);
});

// The swap itself, with clients that are shell scripts
const EPERM = () => { throw Object.assign(new Error('in use'), { code: 'EPERM' }); };
const windows = (from, to) => (/client\.next$/.test(from) || /client\.bad$/.test(to) ? EPERM() : fs.renameSync(from, to)); // there the folder the swap runs from cannot be renamed, nor one where something still runs
const posix = process.platform !== 'win32', gone = () => { const c = spawn(process.execPath, ['-e', '0']); return new Promise((r) => c.on('exit', () => r(c.pid))); };
async function swapped(h, { broken = false, ...more } = {}) {
  const u = updater(h, github([{ v: '0.3.0', broken }])); await u.update(); assert.equal(u.pending(), '0.3.0'); const log = [];
  const ok = await swap({ home: h, pid: await gone(), version: '0.3.0', args: ['--flag'], log: (l) => log.push(l), patience: 4000, ...more }); return { ok, log, u };
}
test('swap: the new version takes the old one\'s place and starts; the old one goes once its window is open', { skip: !posix }, async () => {
  for (const move of [fs.renameSync, windows]) {
    const h = home(), { ok, log } = await swapped(h, { move }); assert.equal(ok, true, log.join('; '));
    assert.equal(read(path.join(h, 'client', 'resources', 'app.asar')), 'asar 0.3.0'); assert.equal(read(path.join(h, 'client', '.aow-version')).trim(), '0.3.0'); assert.ok(!fs.existsSync(path.join(h, 'client.old')));
    assert.equal(read(path.join(h, 'starts.txt')), '0.3.0 --flag\n'); assert.equal(fs.existsSync(path.join(h, 'client.next')), move === windows); assert.ok(fs.statSync(path.join(h, 'client', EXE)).mode & 0o100);
  }
});

test('swap: a version that does not open its window is taken back, and not tried again', { skip: !posix }, async () => {
  for (const move of [fs.renameSync, windows]) {
    const h = home(), { ok, u } = await swapped(h, { broken: true, move }); assert.equal(ok, false); await new Promise((r) => setTimeout(r, 500));
    assert.equal(read(path.join(h, 'client', 'resources', 'app.asar')), 'asar 0.2.0'); assert.equal(read(path.join(h, 'client', '.aow-version')).trim(), '0.2.0'); assert.equal(read(path.join(h, 'starts.txt')), '0.3.0 --flag\n0.2.0 --flag\n');
    assert.deepEqual(fs.readdirSync(h).filter((n) => /^client\.(old|bad)/.test(n)), []); assert.equal(u.pending(), null); await u.update(); assert.equal(u.pending(), null);
  }
});

test('swap: a client that does not close is left as it is; a new version that cannot be put in place leaves the old one', { skip: !posix }, async () => {
  const h = home(); await updater(h, github([{ v: '0.3.0' }])).update(); const real = setTimeout; let t = 0;
  globalThis.setTimeout = (f) => real(f, 0); const now = Date.now; Date.now = () => now() + (t += 1000); try { assert.equal(await swap({ home: h, pid: process.pid, version: '0.3.0' }), false); } finally { globalThis.setTimeout = real; Date.now = now; }
  assert.equal(read(path.join(h, 'client', 'resources', 'app.asar')), 'asar 0.2.0'); assert.equal(read(path.join(h, 'starts.txt')), null);
  fs.rmSync(path.join(h, 'client.next'), { recursive: true }); assert.equal(await swap({ home: h, pid: await gone(), version: '0.3.0' }), false); await new Promise((r) => setTimeout(r, 400));
  assert.equal(read(path.join(h, 'client', 'resources', 'app.asar')), 'asar 0.2.0'); assert.equal(read(path.join(h, 'starts.txt')), '0.2.0 \n');
});

test('place: copies of the files in another folder, links and all', { skip: !posix }, () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-place-')), a = path.join(d, 'a'), b = path.join(d, 'b'); fs.mkdirSync(path.join(a, 'x', 'y'), { recursive: true }); fs.writeFileSync(path.join(a, 'x', 'run'), '1', { mode: 0o755 }); fs.symlinkSync('run', path.join(a, 'x', 'link'));
  place(a, b); assert.equal(fs.statSync(path.join(b, 'x', 'run')).nlink, 1); fs.rmSync(a, { recursive: true }); assert.equal(read(path.join(b, 'x', 'link')), '1'); assert.ok(fs.statSync(path.join(b, 'x', 'run')).mode & 0o100); assert.ok(fs.existsSync(path.join(b, 'x', 'y')));
});
