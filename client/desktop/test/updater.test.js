'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { paths } = require('../lib/paths');
const { Updater, unzip } = require('../lib/updater');
const { makeZip } = require('./zipwriter');

const sha = (b) => 'sha256:' + crypto.createHash('sha256').update(b).digest('hex');
const gameZip = (v) => makeZip([
  { name: `Meitou-${v}/` },
  { name: `Meitou-${v}/MeitouClient`, data: '#!/bin/sh\necho meitou\n', mode: 0o100755 },
  { name: `Meitou-${v}/MeitouClient.exe`, data: 'MZ' },
  { name: `Meitou-${v}/data/settings-schema.json`, data: '{}' },
]);

// A pretend GitHub: the release list and the zips.
function github(releases) {
  const files = new Map(); let corrupt = false;
  const list = releases.map(({ v, pre = false }) => {
    const name = `Meitou-${v}-linux-x64.zip`, zip = gameZip(v); files.set(name, zip);
    return { tag_name: `v${v}`, name: `v${v}`, prerelease: pre, draft: false, published_at: '2026-12-01T00:00:00Z', body: `notes ${v}`, html_url: '', assets: [{ name, browser_download_url: `https://dl.invalid/${name}`, size: zip.length, digest: sha(zip) }] };
  });
  const fetchImpl = async (url) => {
    if (url.startsWith('https://api.github.com/')) return new Response(JSON.stringify(list), { status: 200, headers: { etag: '"1"' } });
    const zip = files.get(url.split('/').pop());
    if (!zip) return new Response('no', { status: 404 });
    const body = corrupt ? Buffer.concat([zip.subarray(0, 10), Buffer.from('x'), zip.subarray(11)]) : zip;
    return new Response(body, { status: 200, headers: { 'content-length': String(body.length) } });
  };
  return { fetchImpl, corrupt: (v) => { corrupt = v; } };
}

function setup(releases, settings = {}) {
  const dirs = paths(fs.mkdtempSync(path.join(os.tmpdir(), 'aow-up-')));
  const gh = github(releases), s = { repository: 'VlcekM/MeitouClient', channel: 'stable', keep: 2, ...settings };
  const up = new Updater({ dirs, getSettings: () => s, fetchImpl: gh.fetchImpl, platform: 'linux-x64', os: 'linux' });
  return { dirs, gh, up, s };
}

test('installs the newest stable release, checks its digest and points current.json at it', async () => {
  const { dirs, up } = setup([{ v: '0.16.0-nightly.20261214', pre: true }, { v: '0.15.2' }, { v: '0.15.1' }]);
  const states = []; up.on('state', (s) => states.push(s));
  const st = await up.update();
  assert.equal(st.current.version, '0.15.2');
  assert.equal(st.updateAvailable, false);
  const cur = JSON.parse(fs.readFileSync(dirs.current, 'utf8'));
  assert.deepEqual(cur, { version: '0.15.2', tag: 'v0.15.2', rid: 'linux-x64', exe: 'MeitouClient' });
  assert.ok(fs.existsSync(path.join(dirs.meitou, '0.15.2', 'data', 'settings-schema.json')), 'the zip\'s top folder becomes the version folder');
  assert.ok(fs.statSync(path.join(dirs.meitou, '0.15.2', 'MeitouClient')).mode & 0o100, 'the game can run');
  assert.ok(states.some((s) => s.progress?.phase === 'download'));
  assert.ok(!fs.existsSync(path.join(dirs.meitou, '.work')));
});

test('a newer release replaces the current one, the player\'s meitou.local.json comes along, old versions beyond keep go', async () => {
  const { dirs, up, s } = setup([{ v: '0.15.1' }]);
  await up.update();
  fs.writeFileSync(path.join(dirs.meitou, '0.15.1', 'meitou.local.json'), '{"kenshiPath":"/games/Kenshi"}');
  for (const [i, v] of ['0.15.2', '0.15.3'].entries()) {
    const gh = setup([{ v }]).gh; up.fetchImpl = gh.fetchImpl;
    const st = await up.update();
    assert.equal(st.current.version, v, `step ${i}`);
  }
  assert.deepEqual(up.installed(), ['0.15.3', '0.15.2']);
  assert.equal(fs.readFileSync(path.join(dirs.meitou, '0.15.3', 'meitou.local.json'), 'utf8'), '{"kenshiPath":"/games/Kenshi"}');
  s.channel = 'nightly'; up.fetchImpl = setup([{ v: '0.15.3' }]).gh.fetchImpl; // nothing newer: nothing happens
  assert.equal((await up.update()).current.version, '0.15.3');
});

test('a download that does not match GitHub\'s digest is not installed', async () => {
  const { dirs, up, gh } = setup([{ v: '0.15.2' }]);
  gh.corrupt(true);
  await assert.rejects(up.update(), /checksum/);
  assert.equal(up.current(), null);
  assert.ok(!fs.existsSync(path.join(dirs.meitou, '0.15.2')));
  assert.match(up.state().problem, /not installed/);
});

test('a Meitou the installer put there is taken over', async () => {
  const { dirs, up } = setup([{ v: '0.15.2' }]);
  fs.mkdirSync(path.join(dirs.meitou, '0.15.2'), { recursive: true });
  fs.writeFileSync(path.join(dirs.meitou, '0.15.2', 'MeitouClient'), 'x');
  fs.writeFileSync(dirs.current, JSON.stringify({ version: '0.15.2', tag: 'v0.15.2', rid: 'linux-x64', exe: 'MeitouClient' }));
  const st = await up.check();
  assert.equal(st.current.version, '0.15.2'); assert.equal(st.updateAvailable, false);
});

test('unzip refuses entries that would land outside the folder', async () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-zip-'));
  for (const [name, entries] of [['dotdot', [{ name: 'a/../../evil.txt', data: 'x' }]], ['link', [{ name: 'a/' }, { name: 'a/l', link: '../../../etc/passwd' }]]]) {
    const zip = path.join(dir, `${name}.zip`); fs.writeFileSync(zip, makeZip(entries));
    await assert.rejects(unzip(zip, path.join(dir, name, 'out')), /unsafe|invalid relative path/); // yauzl refuses some itself
  }
  assert.ok(!fs.existsSync(path.join(dir, 'evil.txt')));
});

test('while a server names the Meitou it runs, that version is installed, newer ones or not', async () => {
  const { dirs, gh } = setup([]), all = github([{ v: '0.32.0' }, { v: '0.31.1' }, { v: '0.31.0' }]); let pinned = '0.31.1';
  const up = new Updater({ dirs, getSettings: () => ({ repository: 'VlcekM/MeitouClient', channel: 'stable', keep: 2 }), getPinned: () => pinned, fetchImpl: all.fetchImpl, platform: 'linux-x64', os: 'linux' });
  assert.ok(gh); const st = await up.update(); assert.equal(st.current.version, '0.31.1'); assert.equal(st.updateAvailable, false); assert.equal(st.pinned, '0.31.1');
  assert.equal((await up.ready()).version, '0.31.1'); pinned = '0.32.0'; assert.equal(up.state().updateAvailable, false, 'not known to exist before it asks'); await up.check(); assert.equal(up.state().updateAvailable, true);
  const [a, b] = await Promise.all([up.ready(), up.ready().catch((e) => e)]); assert.equal(a.version, '0.32.0'); assert.ok(b.version === '0.32.0' || /already running/.test(b.message)); // Play is pressed once at a time (main.js)
  pinned = '0.31.1'; assert.equal((await up.ready()).version, '0.31.1', 'back to the older one, when the server goes back'); assert.ok(fs.existsSync(path.join(dirs.meitou, '0.31.1', 'MeitouClient')));
  pinned = '0.33.0'; await assert.rejects(up.ready(), /the server runs Meitou 0\.33\.0, and GitHub has no build of it/); assert.equal(up.current().version, '0.31.1');
});
