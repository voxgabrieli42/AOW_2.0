'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { makeZip: zip } = require('./zipwriter');
const { Mods, CATALOGUE, accept, choose, plan, packages, view } = require('../lib/mods');
const { download, unzip } = require('../lib/updater');

const tmp = (t) => { const d = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-mods-')); t.after(() => fs.rmSync(d, { recursive: true, force: true })); return d; };
const put = (file, text) => { fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, text); };
const sha = (b) => crypto.createHash('sha256').update(b).digest('hex');

// A Kenshi, three packages as their creators pack them, and an installer that fetches them from here.
function world(t, change = () => {}) {
  const dir = tmp(t), kenshi = path.join(dir, 'Kenshi'), home = path.join(dir, 'Game');
  put(path.join(kenshi, 'data', 'gamedata.base'), 'base'); put(path.join(kenshi, 'data', 'mods.cfg'), 'Mine.mod\r\n'); put(path.join(kenshi, 'locale', 'en', 'x.txt'), 'x');
  put(path.join(kenshi, 'settings.cfg'), 'a=1'); put(path.join(kenshi, 'steam_api64.dll'), 'dll'); put(path.join(kenshi, 'mods', 'Mine', 'Mine.mod'), 'mine'); put(path.join(kenshi, 'save', 's', 'quick.save'), 's');
  const files = { frame: { 'Frame/Frame.mod': 'frame', 'Frame/Frame.dll': 'code' }, herd: { 'mods/Herd/Herd.mod': 'herd', 'mods/Herd/art/a.dds': 'picture', 'mods/Herd/art/b.dds': 'another' }, walls: { 'Walls/Walls.mod': 'walls' } };
  const zips = Object.fromEntries(Object.entries(files).map(([k, f]) => [k, zip(Object.entries(f).map(([name, data]) => ({ name, data })))]));
  const pack = (id, folder, version, needs) => ({ id, version, folder, url: `https://example.org/${id}.zip`, size: zips[id].length, sha256: sha(zips[id]), ...(needs && { needs }) });
  const catalogue = { order: ['frame', 'herd', 'walls'], mods: [{ id: 'beasts', name: 'Beasts', packages: [pack('herd', 'Herd', '1.2.0', ['frame']), pack('frame', 'Frame', '1.0.0')] }, { id: 'stone', name: 'Stone', packages: [pack('walls', 'Walls', '0.3.0')] }, { id: 'asked', name: 'Asked', packages: [] }] };
  change({ catalogue, zips });
  const asked = [];
  const mods = new Mods({ dir: home, catalogue, unzip, download: ({ url, size, sha256, file, onProgress }) => {
    asked.push(url.split('/').pop()); const body = zips[path.basename(url, '.zip')];
    return download({ asset: { url, size, digest: `sha256:${sha256}` }, file, onProgress, strict: true, fetchImpl: async () => new Response(body, { headers: { 'content-length': String(body.length) } }) });
  } });
  return { dir, kenshi, home, catalogue, zips, mods, asked };
}
const tree = (dir) => fs.readdirSync(dir, { recursive: true }).map((f) => path.join(dir, f)).filter((f) => fs.lstatSync(f).isFile()).map((f) => [path.relative(dir, f), fs.statSync(f).mtimeMs, fs.readFileSync(f, 'utf8')]);

test('a keeper names mods and gets the whole list in load order, with what each needs', (t) => {
  const { catalogue } = world(t), list = plan(['stone', 'herd'], catalogue), all = packages(catalogue);
  assert.deepEqual(list.map((m) => [m.id, m.version]), [['frame', '1.0.0'], ['herd', '1.2.0'], ['walls', '0.3.0']]); assert.ok(list.every((m) => all.find((p) => p.id === m.id).sha256.startsWith(m.file)));
  assert.deepEqual(plan([], catalogue), []);
  assert.throws(() => plan(['asked'], catalogue), /nothing to install/); assert.throws(() => plan(['other'], catalogue), /no mod other/);
});

test('a server that says something else than a list of mods is not taken to have none', () => {
  assert.deepEqual(accept(undefined), []); // the servers of before mods
  const file = '0123456789ab', one = { id: 'kenshi.races', version: '0.24.19', file }; assert.deepEqual(accept([{ ...one, more: 1 }]), [one]);
  for (const bad of [null, 'x', {}, [{ ...one, id: '../up' }], [{ id: 'a' }], [{ ...one, version: 'new' }], [{ ...one, file: undefined }], [{ ...one, file: 'xyz' }], Array(101).fill(one)]) assert.equal(accept(bad), null);
  const known = packages().find((p) => p.id === 'kenshi.races'); assert.equal(choose([{ ...one, file: known.sha256.slice(0, 12) }])[0].url, known.url);
  assert.throws(() => choose([{ id: 'kenshi.races', version: known.version, file }]), (e) => e.code === 'unknown_mod', 'another file under the same version is another mod');
});

test('the game is shown a Kenshi with the server\'s mods and no others, and the player\'s own is not touched', async (t) => {
  const { kenshi, home, mods, asked, catalogue } = world(t), before = tree(kenshi), seen = [];
  mods.on('state', (s) => s.progress && seen.push(s.progress));
  const list = plan(['beasts'], catalogue), r = await mods.ready(list, { kenshi });
  assert.equal(r.kenshi, home); assert.equal(fs.readFileSync(r.modsCfg, 'utf8'), 'Frame.mod\r\nHerd.mod\r\n');
  assert.equal(fs.readFileSync(path.join(home, 'data', 'gamedata.base'), 'utf8'), 'base'); assert.equal(fs.readFileSync(path.join(home, 'steam_api64.dll'), 'utf8'), 'dll');
  assert.ok(fs.lstatSync(path.join(home, 'data')).isSymbolicLink()); assert.ok(!fs.lstatSync(path.join(home, 'mods', 'Herd')).isSymbolicLink()); // Meitou skips links inside mods
  assert.deepEqual(fs.readdirSync(path.join(home, 'mods')).sort(), ['Frame', 'Herd']); assert.equal(fs.readFileSync(path.join(home, 'mods', 'Herd', 'art', 'b.dds'), 'utf8'), 'another');
  assert.deepEqual([seen[0].name, seen[0].n, seen[0].of, seen[0].done], ['Beasts', 1, 2, 0]); assert.equal(seen.at(-1).done, seen.at(-1).total);
  assert.equal(mods.state().progress, null); assert.deepEqual(mods.missing(list), []);

  await mods.ready(list, { kenshi }); assert.equal(asked.length, 2, 'what is there is not fetched again');
  fs.truncateSync(path.join(home, 'mods', 'Herd', 'art', 'a.dds'), 2); await mods.ready(list, { kenshi });
  assert.deepEqual(asked.slice(2), ['herd.zip'], 'and what was damaged is'); assert.equal(fs.readFileSync(path.join(home, 'mods', 'Herd', 'art', 'a.dds'), 'utf8'), 'picture');
  put(path.join(home, 'mods', 'Herd', 'extra.lua'), 'x'); await mods.ready(list, { kenshi }); assert.ok(!fs.existsSync(path.join(home, 'mods', 'Herd', 'extra.lua')));

  await mods.ready(plan(['stone'], catalogue), { kenshi }); // another server, or the same one later
  assert.deepEqual(fs.readdirSync(path.join(home, 'mods')), ['Walls']); assert.deepEqual(mods.state().installed, [{ id: 'walls', version: '0.3.0' }]);
  fs.rmSync(home, { recursive: true, force: true }); // what an uninstaller does
  assert.deepEqual(tree(kenshi), before);
});

test('a package that is not the one in the catalogue is refused, and says so', async (t) => {
  const { kenshi, home, mods, zips, catalogue } = world(t); zips.walls = zip([{ name: 'Walls/Walls.mod', data: 'WALLS' }]);
  await assert.rejects(mods.ready(plan(['stone'], catalogue), { kenshi }), /walls 0\.3\.0 could not be installed: the download does not match/);
  assert.deepEqual(fs.readdirSync(path.join(home, 'mods')), []); assert.ok(!fs.existsSync(path.join(home, '.work'))); assert.match(mods.state().problem, /does not match/);
  zips.walls = zip([{ name: 'Walls/Walls.mod', data: 'walls' }]); await mods.ready(plan(['stone'], catalogue), { kenshi }); // and it is tried again
  assert.equal(mods.state().problem, null);
});

test('a package without its mod, or with a way out of its folder, is refused', async (t) => {
  for (const [entry, why] of [[{ name: 'Other/Other.mod', data: 'x' }, /has no Walls\/Walls\.mod/], [{ name: '../../up.txt', data: 'x' }, /unsafe path|invalid relative path/]]) {
    const { kenshi, dir, mods, catalogue } = world(t, ({ catalogue: c, zips }) => { zips.walls = zip([entry]); Object.assign(c.mods[1].packages[0], { size: zips.walls.length, sha256: sha(zips.walls) }); });
    await assert.rejects(mods.ready(plan(['stone'], catalogue), { kenshi }), why); assert.ok(!fs.existsSync(path.join(dir, 'up.txt')));
  }
});

test('the folder follows the player to another Kenshi, and never replaces a real one', async (t) => {
  const { dir, kenshi, home, mods } = world(t), other = path.join(dir, 'Kenshi 2'); put(path.join(other, 'data', 'gamedata.base'), 'two'); await mods.ready([], { kenshi });
  await mods.ready([], { kenshi: other }); assert.equal(fs.readFileSync(path.join(home, 'data', 'gamedata.base'), 'utf8'), 'two');
  assert.ok(!fs.existsSync(path.join(home, 'steam_api64.dll')), 'nothing is left of the first'); assert.equal(fs.readFileSync(path.join(kenshi, 'data', 'gamedata.base'), 'utf8'), 'base');
  await assert.rejects(mods.ready([], { kenshi: path.join(dir, 'nowhere') }), (e) => e.code === 'no_kenshi');
  const odd = path.join(dir, 'Odd'); put(path.join(odd, 'data', 'gamedata.base'), 'a player\'s real one'); assert.throws(() => view(odd, kenshi), /not the link the client made/);
  assert.equal(fs.readFileSync(path.join(odd, 'data', 'gamedata.base'), 'utf8'), 'a player\'s real one');
});

test('the catalogue credits everybody, and installs only what its creators published', () => {
  const all = packages(), ids = new Set(all.map((p) => p.id)); assert.equal(ids.size, all.length); assert.equal(new Set(all.map((p) => p.folder)).size, all.length);
  for (const m of CATALOGUE.mods) {
    for (const k of ['id', 'name', 'creator', 'link', 'page', 'what', 'meets']) assert.ok(typeof m[k] === 'string' && m[k], `${m.id}: ${k}`);
    for (const k of ['link', 'page', 'workshop']) if (m[k]) assert.match(m[k], /^https:\/\/(github\.com|steamcommunity\.com)\//, m.id);
    assert.ok(['yes', 'player', 'permission', 'engine', 'later', 'tool'].includes(m.use), m.id);
    if (!m.licence) assert.deepEqual([m.use, m.packages], ['permission', []], `${m.id} has no licence: only its creator may let others have it`);
    if (!['yes', 'permission'].includes(m.use)) assert.ok(m.why, `${m.id}: why not`);
  }
  for (const p of all) {
    const m = CATALOGUE.mods.find((x) => x.id === p.mod); assert.match(p.sha256, /^[0-9a-f]{64}$/); assert.ok(p.size > 0);
    assert.ok(p.url.startsWith(`https://github.com/${m.page.split('/')[3]}/`) || p.built?.startsWith(`${m.page}/tree/`), `${p.id} comes from its creator, or is built from their source`); assert.ok(CATALOGUE.order.includes(p.id), p.id); for (const n of p.needs ?? []) assert.ok(ids.has(n));
  }
  const order = plan(CATALOGUE.mods.filter((m) => m.packages.length).map((m) => m.id)).map((x) => x.id); // whatever needs another comes after it
  for (const p of all) for (const n of p.needs ?? []) assert.ok(order.indexOf(n) < order.indexOf(p.id), `${n} before ${p.id}`);
});

test('the beta plays with our Combat Mode, after Art of War, and every package it needs can still be fetched from where the catalogue says', () => {
  const beta = require('../../../server/beta.json'), list = plan(beta.mods).map((m) => m.id);
  assert.ok(beta.mods.includes('combat-mode')); assert.deepEqual(list.slice(-2), ['art-of-war', 'artofwar.combatmode']);
  const combat = packages().find((p) => p.id === 'artofwar.combatmode'); assert.equal(combat.folder, 'ArtOfWar.CombatMode'); assert.match(combat.url, /\/ArtOfWar\.CombatMode-\d+\.\d+\.\d+\.zip$/);
  // Storage and KenZzz: their creators took the pinned files down, so they come from this project's copies of the same bytes, each with where its source is.
  for (const id of ['storage', 'kenzzz']) { const p = packages().find((x) => x.id === id); assert.match(p.url, /^https:\/\/github\.com\/voxgabrieli42\/AOW_2\.0\/releases\/download\//); assert.match(p.built, /^https:\/\/github\.com\/Meitou-Modding-Ecosystem\/[A-Za-z]+\/tree\/[0-9a-f]{40}$/); }
});

test('the beta measures its own paths, with the version of the tool that can on its Meitou', () => {
  const beta = require('../../../server/beta.json'), m = CATALOGUE.mods.find((x) => x.id === 'path-telemetry'); assert.ok(m, 'it is in the catalogue'); assert.ok(beta.mods.includes(m.id), 'and on the beta');
  assert.deepEqual([m.creator, m.licence, m.use], ['kayser195', 'MIT', 'tool']);
  // 0.5.0 is made for Meitou 0.61 and measures no path request on 0.31.1; 0.4.2 does, once its manifest lets it start there.
  const [p] = m.packages; assert.deepEqual([p.id, p.version, p.folder, p.built], ['MeitouPathTelemetry', '0.4.2', 'MeitouPathTelemetry', `${m.page}/tree/3de69fa4f99cab831460780f334f45bbed1c43eb`]); assert.ok(p.changed.includes(beta.meitou), p.changed);
  const list = plan(beta.mods).map((x) => x.id); assert.ok(list.indexOf(p.id) < list.indexOf('artofwar.together'), 'the creators\' before ours');
});

test('a file that is not as its creator published it says so, on its card and wherever the page speaks of all of them', () => {
  const AowMods = require('../renderer/mods'), one = { id: 'a', name: 'A', creator: 'c', link: 'https://github.com/c', page: 'https://github.com/c/a', what: 'w', meets: 'm', use: 'yes' };
  const page = (p) => AowMods.page({ catalogue: [{ ...one, packages: [{ id: 'a', version: '1.0.0', sha256: 'f'.repeat(64), ...p }] }], server: [], toFetch: 0, progress: null, problem: null, unread: false });
  assert.match(page({}), /changes nothing in it\./); assert.doesNotMatch(page({}), /changed here/i);
  const changed = page({ changed: 'one <line> of it' }); assert.match(changed, /Changed here: one &lt;line&gt; of it/); assert.match(changed, /changes nothing in it, except where a card says so\./);
  for (const p of packages()) if (p.changed) assert.ok(p.built, `${p.id}: what we changed, we built, and the card links to the source`);
});

test('the page says whose work the server plays with, and lists everybody once', () => {
  const AowMods = require('../renderer/mods'), s = { catalogue: CATALOGUE.mods, server: [], toFetch: 0, progress: null, problem: null, unread: false };
  assert.match(AowMods.state(s)[1], /without mods/); assert.equal(AowMods.groups(s).some((g) => g.key === 'on'), false);
  const on = { ...s, server: plan(['building-variety', 'storage', 'kenzzz']), toFetch: 5 << 20 }; assert.deepEqual(AowMods.credits(on), { mods: 3, names: 'teppuM and TheIvoryDisaster' });
  assert.deepEqual(AowMods.groups(on)[0].mods.map((m) => m.id), ['building-variety', 'storage', 'kenzzz']); assert.deepEqual(AowMods.groups(on)[1].mods.map((m) => m.id), ['together', 'art-of-war', 'combat-mode']); assert.equal(AowMods.groups(on).flatMap((g) => g.mods).length, CATALOGUE.mods.length);
  const html = AowMods.page(on); for (const m of CATALOGUE.mods) assert.ok(html.includes(`data-open="${m.link}"`) && html.includes(`data-open="${m.page}"`), `${m.id} is credited`);
  assert.match(AowMods.state(on)[1], /5 MB are still to come/); assert.match(AowMods.state({ ...on, unread: true })[1], /updates itself/);
  const bad = AowMods.page({ ...s, catalogue: [{ id: 'x', name: '<img src=x onerror=1>', creator: 'a"b', link: 'https://github.com/a', page: 'https://github.com/a/b', what: '<b>', meets: '&', use: 'yes', packages: [] }], problem: '<script>' });
  assert.ok(!/<img|<script|<b>&|a"b/.test(bad.replace(/<b><a/g, '')));
});

test('a folder that Windows holds for a moment is moved once it lets go', async (t) => {
  const { move } = require('../lib/move'), dir = tmp(t); put(path.join(dir, 'a', 'x'), 'x'); let n = 0;
  const held = (code, times) => (from, to) => { if (n++ < times) throw Object.assign(new Error(code), { code }); fs.renameSync(from, to); };
  await move(path.join(dir, 'a'), path.join(dir, 'b'), { pause: 5, rename: held('EPERM', 3) }); assert.equal(n, 4); assert.ok(fs.existsSync(path.join(dir, 'b', 'x')));
  n = 0; await assert.rejects(move(path.join(dir, 'b'), path.join(dir, 'c'), { pause: 5, patience: 30, rename: held('EBUSY', 1e9) }), /EBUSY/); assert.ok(n > 2);
  n = 0; await assert.rejects(move(path.join(dir, 'b'), path.join(dir, 'c'), { pause: 5, rename: held('ENOENT', 1) }), /ENOENT/); assert.equal(n, 1, 'what will not mend is not waited for');
});
