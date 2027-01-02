import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { spawn, spawnSync } from 'node:child_process';
import { once } from 'node:events';
import { Backups, dailyName, hourlyName, verify } from '../backup.mjs';
import { holdActive } from '../config.mjs';
import { restore, stopGame } from '../restore.mjs';
import { Keeper } from '../game.mjs';
import { FAKE } from './fake.mjs';
import { listenSomewhere } from './ports.mjs';

const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'aow-backup-')), quiet = () => {}, HOUR = 3600000, DAY = 24 * HOUR;
const until = async (what, test, ms = 15000) => { for (const t = Date.now(); Date.now() - t < ms; ) { const v = await test(); if (v) return v; await new Promise((r) => setTimeout(r, 25)); } throw new Error(`never: ${what}`); };
const write = (file, text, when) => { fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, text); if (when) fs.utimesSync(file, when / 1000, when / 1000); };
// Meitou's save folder with two saves, the way Meitou lays one out (a quick.save, the mod's data beside it, zone files).
function saves(dir, text = 'world v1') {
  const t = Date.parse('2026-12-30T08:00:00Z');
  for (const [name, age] of [['beta', 60000], ['autosave0', 3 * HOUR]]) {
    write(path.join(dir, name, 'quick.save'), `${text} ${name}`, t - age); write(path.join(dir, name, 'meitou-mods', 'art-of-war.dat'), `MTMD AoW1 ${text} ${name}`, t - age); write(path.join(dir, name, 'zone', 'z 1.zone'), `zone ${name}`, t - age);
  }
  return dir;
}
const read = (...p) => fs.readFileSync(path.join(...p), 'utf8');

test('backup: every save with a checksum manifest, its times kept, the day\'s first one also kept as a daily', async () => {
  const dir = tmp(), src = saves(path.join(dir, 'save')), now = Date.parse('2026-12-30T09:15:30Z'), b = new Backups({ saves: src, dir: path.join(dir, 'backups'), now: () => now });
  const r = await b.run(); assert.equal(r.name, '20261230T091530Z'); assert.equal(r.files, 6); assert.deepEqual(r.folders, ['autosave0', 'beta']); assert.ok(r.daily);
  const sums = path.join(dir, 'backups', 'hourly', r.name);
  assert.equal(read(sums, 'save', 'beta', 'meitou-mods', 'art-of-war.dat'), 'MTMD AoW1 world v1 beta', 'the mod world is in it');
  assert.equal(fs.statSync(path.join(sums, 'save', 'beta', 'quick.save')).mtimeMs, fs.statSync(path.join(src, 'beta', 'quick.save')).mtimeMs, 'the keeper picks a save by its time');
  const check = spawnSync('sha256sum', ['-c', 'SHA256SUMS'], { cwd: sums, encoding: 'utf8' }); assert.equal(check.status, 0, check.stdout + check.stderr);
  const manifest = JSON.parse(read(sums, 'manifest.json')); assert.equal(manifest.format, 1); assert.ok(manifest.files.every((f) => /^[0-9a-f]{64}$/.test(f.sha256) && f.size > 0));
  assert.equal((await verify(sums)).ok, true); assert.ok(fs.existsSync(path.join(dir, 'backups', 'daily', '20261230', 'manifest.json')), 'the day\'s first');
  const later = new Backups({ saves: src, dir: path.join(dir, 'backups'), now: () => now + HOUR }); const r2 = await later.run(); assert.ok(!r2.daily, 'not a second one the same day'); assert.deepEqual(later.list().map((x) => `${x.kind}/${x.name}`), ['hourly/20261230T101530Z', 'hourly/20261230T091530Z', 'daily/20261230']);
  fs.appendFileSync(path.join(sums, 'save', 'beta', 'quick.save'), 'x'); const bad = await verify(sums); assert.equal(bad.ok, false); assert.match(bad.problems[0], /quick\.save/);
  write(path.join(sums, 'save', 'beta', 'extra'), 'new'); assert.ok((await verify(sums)).problems.some((p) => /extra: not in the manifest/.test(p)));
});

test('backup: hourly ones are kept for two days and daily ones for fourteen, by an injected clock; nothing foreign is touched', async () => {
  const dir = tmp(), src = saves(path.join(dir, 'save')), root = path.join(dir, 'backups'); let now = Date.parse('2026-12-01T00:30:00Z'); const b = new Backups({ saves: src, dir: root, now: () => now });
  write(path.join(root, 'hourly', 'notes.txt'), 'mine'); write(path.join(root, 'hourly', '2020'), 'not a backup');
  for (let h = 0; h < 24 * 20; h++, now += HOUR) await b.run(); now -= HOUR; // twenty days of hourly backups, the last at 2026-12-20 23:30
  const hourly = fs.readdirSync(path.join(root, 'hourly')).filter((n) => /^\d{8}T/.test(n)).sort(), daily = fs.readdirSync(path.join(root, 'daily')).sort();
  assert.equal(hourly.length, 49, 'two days of hourly ones (48 hours back, the edge included)'); assert.equal(hourly.at(-1), hourlyName(now)); assert.equal(hourly[0], '20261218T233000Z');
  assert.equal(daily.length, 14, 'fourteen daily ones'); assert.equal(daily.at(-1), '20261220'); assert.equal(daily[0], '20261207');
  assert.equal(read(root, 'hourly', 'notes.txt'), 'mine'); assert.equal(read(root, 'hourly', '2020'), 'not a backup');
  assert.equal(b.newest(), now); assert.equal(dailyName(now), '20261220');
}, { timeout: 120000 });

// A writer that never stops: one process rewriting a file, so that a copy of its folder cannot be a whole save.
function writer(file) { const p = spawn(process.execPath, ['-e', `const fs=require('fs');let i=0;for(;;){fs.writeFileSync(${JSON.stringify(file)},'x'.repeat(100+(i++%7)));}`], { stdio: 'ignore' }); return p; }

test('backup: a save that is being written is never copied; the others are, and a missing save is no backup', async () => {
  const dir = tmp(), src = saves(path.join(dir, 'save')), root = path.join(dir, 'backups'), w = writer(path.join(src, 'autosave0', 'quick.save'));
  try {
    await until('the writer runs', () => fs.statSync(path.join(src, 'autosave0', 'quick.save')).size >= 100);
    const b = new Backups({ saves: src, dir: root, tries: 3, wait: 20 }), logged = [], r = await b.run({ log: (l) => logged.push(l) });
    assert.deepEqual(r.skipped, ['autosave0'], 'the one that kept changing'); assert.deepEqual(r.folders, ['beta']); assert.ok(logged.some((l) => /autosave0 kept changing/.test(l)));
    assert.ok(!fs.existsSync(path.join(root, 'hourly', r.name, 'save', 'autosave0')), 'not even half of it');
    const m = JSON.parse(read(root, 'hourly', r.name, 'manifest.json')); assert.deepEqual(m.skipped, ['autosave0']); assert.ok(m.files.every((f) => f.path.startsWith('save/beta/')));
    await assert.rejects(new Backups({ saves: src, dir: root, expect: ['autosave0'], tries: 2, wait: 20, now: () => Date.now() + 5000 }).run(), /autosave0 is not there or was being written/);
    assert.deepEqual(fs.readdirSync(path.join(root, 'hourly')).filter((n) => n.startsWith('.partial')), [], 'no half-made backup is left to be taken for one');
    await assert.rejects(new Backups({ saves: path.join(dir, 'nothing'), dir: root, expect: [] }).run(), /nothing to copy/);
  } finally { w.kill('SIGKILL'); await once(w, 'exit'); }
});

test('backup: mirrored with rsync to a second place when one is given', { skip: spawnSync('rsync', ['--version']).error != null && 'no rsync here' }, async () => {
  const dir = tmp(), src = saves(path.join(dir, 'save')), root = path.join(dir, 'backups'), far = path.join(dir, 'far'), now = Date.parse('2026-12-30T09:00:00Z');
  const r = await new Backups({ saves: src, dir: root, rsync: far, now: () => now }).run(); assert.equal(r.mirrored, 'ok');
  assert.equal((await verify(path.join(far, 'hourly', r.name))).ok, true, 'the copy over there checks out too');
  const bad = await new Backups({ saves: src, dir: root, rsync: '/proc/nowhere/x', now: () => now + HOUR }).run(); assert.match(bad.mirrored, /^failed/, 'a failed mirror is told, and does not undo the backup'); assert.ok(fs.existsSync(path.join(root, 'hourly', bad.name)));
});

test('restore: the backup is put in place, the saves set aside and kept, the game stopped first, the keeper held meanwhile', async () => {
  const dir = tmp(), files = { saves: path.join(dir, 'game'), hold: path.join(dir, 'data', 'hold') }, now = Date.parse('2026-12-30T09:00:00Z');
  saves(path.join(files.saves, 'save'), 'world v1'); const b = new Backups({ saves: path.join(files.saves, 'save'), dir: path.join(dir, 'backups'), now: () => now }), r = await b.run();
  saves(path.join(files.saves, 'save'), 'world v2'); write(path.join(files.saves, 'save', 'beta', 'later'), 'made after'); const order = [];
  const done = await restore({ backup: r.dir, files, now: () => now + 5 * HOUR, log: quiet, stop: async () => { order.push(`stop, held: ${fs.existsSync(files.hold)}`); write(path.join(files.saves, 'save', 'shutdown', 'quick.save'), 'saved at stop'); }, release: (h) => { order.push('release'); fs.rmSync(h); } });
  assert.deepEqual(order, ['stop, held: true', 'release']); assert.ok(!fs.existsSync(files.hold));
  assert.equal(read(files.saves, 'save', 'beta', 'quick.save'), 'world v1 beta'); assert.equal(read(files.saves, 'save', 'beta', 'meitou-mods', 'art-of-war.dat'), 'MTMD AoW1 world v1 beta'); assert.ok(!fs.existsSync(path.join(files.saves, 'save', 'beta', 'later')));
  assert.equal(fs.statSync(path.join(files.saves, 'save', 'beta', 'quick.save')).mtimeMs, Date.parse('2026-12-30T08:00:00Z') - 60000, 'its times, so that the newest is still the newest');
  assert.equal(done.aside, path.join(files.saves, 'save-aside-20261230T140000Z')); assert.equal(read(done.aside, 'beta', 'quick.save'), 'world v2 beta', 'the saves it replaced are all there'); assert.equal(read(done.aside, 'beta', 'later'), 'made after'); assert.equal(read(done.aside, 'shutdown', 'quick.save'), 'saved at stop', 'what the game wrote as it stopped too');
  assert.deepEqual(fs.readdirSync(files.saves).sort(), ['save', 'save-aside-20261230T140000Z'], 'no staging left over');
});

test('restore: a damaged backup, or a game that will not stop, changes nothing', async () => {
  const dir = tmp(), files = { saves: path.join(dir, 'game'), hold: path.join(dir, 'hold') }, src = path.join(files.saves, 'save'); saves(src, 'world v1');
  const r = await new Backups({ saves: src, dir: path.join(dir, 'backups') }).run(); saves(src, 'world v2'); const before = fs.readFileSync(path.join(src, 'beta', 'quick.save'));
  fs.appendFileSync(path.join(r.dir, 'save', 'beta', 'quick.save'), '!'); let stopped = false;
  await assert.rejects(restore({ backup: r.dir, files, log: quiet, stop: async () => { stopped = true; } }), /does not match its checksums/); assert.ok(!stopped, 'not even stopped'); assert.ok(!fs.existsSync(files.hold));
  fs.writeFileSync(path.join(r.dir, 'save', 'beta', 'quick.save'), 'world v1 beta'); fs.utimesSync(path.join(r.dir, 'save', 'beta', 'quick.save'), 1, 1); assert.equal((await verify(r.dir)).ok, true, 'put right again');
  await assert.rejects(restore({ backup: r.dir, files, log: quiet, stop: async () => { throw new Error('the game server did not stop in time'); } }), /did not stop/);
  assert.ok(!fs.existsSync(files.hold), 'the keeper is let go'); assert.ok(Buffer.compare(fs.readFileSync(path.join(src, 'beta', 'quick.save')), before) === 0, 'the saves are as they were'); assert.deepEqual(fs.readdirSync(files.saves), ['save']);
});

test('restore with a keeper and a game server: scheduled backup, stop through the console, hold, and the game goes on from the backup\'s save', async (t) => {
  const dir = tmp(), exe = path.join(dir, 'MeitouClient.mjs'); fs.writeFileSync(exe, FAKE, { mode: 0o755 });
  const probe = await listenSomewhere((p) => net.createServer().listen(p, '127.0.0.1')), rcon = probe.address().port; probe.close(); await once(probe, 'close');
  const files = { rcon: path.join(dir, 'data', 'rcon.password'), admin: path.join(dir, 'data', 'admin.password'), game: path.join(dir, 'data', 'game.json'), hold: path.join(dir, 'data', 'hold'), saves: path.join(dir, 'game'), meitou: dir };
  const ports = { game: 4055, rcon }, saveDir = path.join(files.saves, 'save'), backups = new Backups({ saves: saveDir, dir: path.join(dir, 'backups'), every: 60000 });
  write(path.join(saveDir, 'beta', 'quick.save'), 'whole', Date.now() - 600000); write(path.join(saveDir, 'beta', 'meitou-mods', 'art-of-war.dat'), 'AoW1 world one', Date.now() - 600000);
  const keeper = new Keeper({ beta: { id: 'b', meitou: '1.2.3', maxPlayers: 8 }, files, ports, backups, ready: async () => '/the/kenshi', install: async () => exe, saveEvery: 1, stopWithin: 5000, log: quiet, env: { ...process.env, AOW_GAME_ARGS: '--low-end --texture-quality 4' } }), over = keeper.run();
  t.after(() => { keeper.leaving = true; keeper.child?.kill('SIGKILL'); });
  const lives = () => fs.readFileSync(path.join(files.saves, 'lives.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l)), state = () => JSON.parse(fs.readFileSync(files.game, 'utf8'));
  await until('up', () => fs.existsSync(files.game) && state().state === 'up'); const first = state().pid; assert.ok(first > 1);
  assert.deepEqual(lives()[0].args.slice(-3), ['--low-end', '--texture-quality', '4'], 'the extra arguments go to the game server, last');
  const made = await until('the keeper made a backup after its save', () => backups.list()[0]); assert.equal(read(made.dir, 'save', 'beta', 'meitou-mods', 'art-of-war.dat'), 'AoW1 world one'); assert.equal(backups.list().length >= 1, true);
  write(path.join(saveDir, 'beta', 'meitou-mods', 'art-of-war.dat'), 'AoW1 world two', Date.now() + 1000); const lived = lives().filter((l) => l.args).length;
  const out = await restore({ backup: made.dir, files, log: quiet, stop: () => stopGame({ files, ports: { rcon }, within: 8000, log: quiet }) });
  assert.ok(lives().some((l) => l.stopped) && !lives().some((l) => l.killed), 'asked through the console, which saves, not killed');
  await until('the keeper started it again from the restored save', () => lives().filter((l) => l.args).length === lived + 1 && state().state === 'up' && state().pid !== first, 30000);
  const again = lives().filter((l) => l.args).at(-1).args; assert.equal(again[again.indexOf('--load') + 1], path.join(saveDir, 'beta')); assert.equal(read(saveDir, 'beta', 'meitou-mods', 'art-of-war.dat'), 'AoW1 world one', 'the backup\'s world is the one it loads');
  assert.equal(read(out.aside, 'beta', 'meitou-mods', 'art-of-war.dat'), 'AoW1 world two', 'and the one it replaced is beside it'); assert.ok(!fs.existsSync(files.hold));
  keeper.leaving = true; await over;
}, { timeout: 90000 });

test('the keeper does not start the game server while the hold file is there, and starts it when it goes', async (t) => {
  const dir = tmp(), exe = path.join(dir, 'MeitouClient.mjs'); fs.writeFileSync(exe, FAKE, { mode: 0o755 });
  const files = { rcon: path.join(dir, 'r'), admin: path.join(dir, 'a'), game: path.join(dir, 'game.json'), hold: path.join(dir, 'hold'), saves: path.join(dir, 'game'), meitou: dir }; write(files.hold, 'restoring');
  const probe = await listenSomewhere((p) => net.createServer().listen(p, '127.0.0.1')), rcon = probe.address().port; probe.close(); await once(probe, 'close');
  const keeper = new Keeper({ beta: { id: 'b', meitou: '1.2.3', maxPlayers: 8 }, files, ports: { game: 4055, rcon }, ready: async () => '/k', install: async () => exe, stopWithin: 5000, log: quiet }), over = keeper.run();
  t.after(() => { keeper.leaving = true; keeper.child?.kill('SIGKILL'); });
  await until('held', () => fs.existsSync(files.game) && JSON.parse(fs.readFileSync(files.game, 'utf8')).state === 'held'); await new Promise((r) => setTimeout(r, 1500)); assert.ok(!fs.existsSync(path.join(files.saves, 'lives.jsonl')), 'nothing started');
  fs.rmSync(files.hold); await until('up', () => JSON.parse(fs.readFileSync(files.game, 'utf8')).state === 'up', 20000); keeper.leaving = true; await over;
}, { timeout: 60000 });

test('review: a hold left by a dead restore does not hold the keeper for ever; a live one, or one made by hand, does; restore refuses a second', async () => {
  const dir = tmp(), hold = path.join(dir, 'hold'), dead = spawnSync(process.execPath, ['-e', '']).pid;
  assert.equal(holdActive(hold), false); write(hold, `${dead} restoring x\n`); assert.equal(holdActive(hold), false, 'its writer is gone'); assert.ok(!fs.existsSync(hold), 'and the file with it');
  write(hold, `${process.pid} restoring x\n`); assert.equal(holdActive(hold), true); write(hold, 'by hand\n'); assert.equal(holdActive(hold), true);
  const files = { saves: path.join(dir, 'game'), hold }, src = path.join(files.saves, 'save'); saves(src); const r = await new Backups({ saves: src, dir: path.join(dir, 'backups') }).run();
  await assert.rejects(restore({ backup: r.dir, files, log: quiet, stop: async () => { throw new Error('must not be reached'); } }), /already held/); assert.equal(read(hold), 'by hand\n', 'the other hold is not removed');
});

test('review: a restore of a backup with no save in it changes nothing', async () => {
  const dir = tmp(), files = { saves: path.join(dir, 'game'), hold: path.join(dir, 'hold') }, src = path.join(files.saves, 'save'), empty = path.join(dir, 'empty'); saves(src); fs.mkdirSync(path.join(empty, 'save'), { recursive: true });
  write(path.join(empty, 'manifest.json'), JSON.stringify({ format: 1, files: [] }));
  await assert.rejects(restore({ backup: empty, files, log: quiet, stop: async () => { throw new Error('must not be reached'); } }), /holds no save/); assert.deepEqual(fs.readdirSync(files.saves), ['save']);
});

test('review: pruning keeps the newest three of each kind, and does nothing when the clock is behind a copy', async () => {
  const dir = tmp(), src = saves(path.join(dir, 'save')), root = path.join(dir, 'backups'), t0 = Date.parse('2026-12-01T00:00:00Z'); let now = t0;
  const b = new Backups({ saves: src, dir: root, now: () => now }); for (let i = 0; i < 5; i++, now += HOUR) await b.run();
  now = t0 + 400 * DAY; await b.prune(); assert.equal(b.list().filter((x) => x.kind === 'hourly').length, 3, 'a clock that jumped years ahead leaves the three newest'); assert.equal(b.list().filter((x) => x.kind === 'daily').length, 1);
  now = t0 - 10 * DAY; const before = b.list().length; assert.deepEqual(await b.prune(), []); assert.equal(b.list().length, before, 'a clock behind the copies prunes nothing');
});

test('review: a stale lock is taken over, a live one is respected', async () => {
  const dir = tmp(), src = saves(path.join(dir, 'save')), root = path.join(dir, 'backups'), b = new Backups({ saves: src, dir: root });
  write(path.join(root, '.lock'), String(spawnSync(process.execPath, ['-e', '']).pid)); await b.run(); assert.ok(!fs.existsSync(path.join(root, '.lock')));
  write(path.join(root, '.lock'), String(process.pid)); await assert.rejects(b.run(), /another backup is running/); assert.ok(fs.existsSync(path.join(root, '.lock')), 'not removed by the one refused');
});

test('review: the mirror prunes only hourly and daily over there, and a target that looks like an option is refused', { skip: spawnSync('rsync', ['--version']).error != null && 'no rsync here' }, async () => {
  const dir = tmp(), src = saves(path.join(dir, 'save')), root = path.join(dir, 'backups'), far = path.join(dir, 'far'), now = Date.parse('2026-12-30T09:00:00Z');
  write(path.join(far, 'precious', 'file'), 'not a backup'); write(path.join(far, 'notes.txt'), 'mine'); write(path.join(far, 'hourly', '20200101T000000Z', 'old'), 'gone with pruning');
  const r = await new Backups({ saves: src, dir: root, rsync: `${far}/`, now: () => now }).run(); assert.equal(r.mirrored, 'ok');
  assert.equal(read(far, 'precious', 'file'), 'not a backup'); assert.equal(read(far, 'notes.txt'), 'mine'); assert.ok(!fs.existsSync(path.join(far, 'hourly', '20200101T000000Z')), 'a copy pruned here is pruned there');
  const bad = await new Backups({ saves: src, dir: root, rsync: '--remove-source-files', now: () => now + HOUR }).run(); assert.equal(bad.mirrored, 'failed: bad target'); assert.ok(fs.existsSync(path.join(root, 'hourly', bad.name)));
});
