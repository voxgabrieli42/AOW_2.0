#!/usr/bin/env node
// Backups of the game's saves, the mod world included (it is a file in each save, meitou-mods/art-of-war.dat), to a second place: a folder that may be a
// mounted remote disk, and an rsync target the folder is mirrored to. The keeper makes one every hour right after a save of its own; by hand:
//   node server/backup.mjs                 save through the console if the game server is up, then copy
//   node server/backup.mjs list            node server/backup.mjs verify [backup]
// Layout: <dir>/hourly/<YYYYMMDDTHHMMSSZ>/ (kept 2 days) and <dir>/daily/<YYYYMMDD>/ (the day's first one, kept 14 days). Each holds save/<folders>, manifest.json
// and SHA256SUMS (`sha256sum -c` in the folder checks it). A copy is made as .partial-… and renamed when whole, so a broken one is never taken for a backup.
import crypto from 'node:crypto';
import fs from 'node:fs';
import fsp from 'node:fs/promises';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { Rcon } from '../strategic-server/src/rcon.js';
import { BACKUP, FILES, PORTS, isMain, sleep } from './config.mjs';

const HOURLY = /^(\d{4})(\d\d)(\d\d)T(\d\d)(\d\d)(\d\d)Z$/, DAILY = /^(\d{4})(\d\d)(\d\d)$/;
export const hourlyName = (ms) => new Date(ms).toISOString().replace(/[-:]|\.\d+/g, ''), dailyName = (ms) => hourlyName(ms).slice(0, 8);
const hourlyTime = (n) => { const m = HOURLY.exec(n); return m ? Date.UTC(+m[1], m[2] - 1, +m[3], +m[4], +m[5], +m[6]) : null; };
const dailyTime = (n) => { const m = DAILY.exec(n); return m ? Date.UTC(+m[1], m[2] - 1, +m[3]) : null; };
const HOUR = 3600000, DAY = 24 * HOUR;

// Every file under a folder with its size and time: two looks at it, before and after a copy, tell whether anything wrote to it meanwhile.
async function look(dir, base = dir, out = new Map()) {
  for (const e of await fsp.readdir(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) await look(p, base, out); else if (e.isSymbolicLink()) out.set(path.relative(base, p), 'link'); else if (e.isFile()) { const s = await fsp.stat(p); out.set(path.relative(base, p), `${s.size}:${s.mtimeMs}`); }
  }
  return out;
}
const same = (a, b) => a.size === b.size && [...a].every(([k, v]) => b.get(k) === v);

const sha256 = async (file) => crypto.createHash('sha256').update(await fsp.readFile(file)).digest('hex');
// Copies the files `names` of one folder to another, with their times (the keeper picks a save by its time), and tells size and checksum of what was written.
async function copyFiles(from, to, names) {
  const out = [];
  for (const n of names) {
    const src = path.join(from, n), dst = path.join(to, n), s = await fsp.stat(src);
    await fsp.mkdir(path.dirname(dst), { recursive: true }); await fsp.copyFile(src, dst); await fsp.utimes(dst, s.atime, s.mtime);
    out.push({ path: n, size: s.size, sha256: await sha256(dst), mtimeMs: s.mtimeMs });
  }
  return out;
}

// Reads a backup folder against its manifest: { ok, files, problems }. Nothing is changed.
export async function verify(dir) {
  const problems = []; let manifest;
  try { manifest = JSON.parse(await fsp.readFile(path.join(dir, 'manifest.json'), 'utf8')); } catch (e) { return { ok: false, files: 0, problems: [`no readable manifest.json: ${e.message}`] }; }
  if (manifest.format !== 1 || !Array.isArray(manifest.files)) return { ok: false, files: 0, problems: ['not a manifest of this format'] };
  for (const f of manifest.files) {
    if (path.isAbsolute(f.path) || f.path.split('/').includes('..')) { problems.push(`unsafe path ${f.path}`); continue; }
    try {
      const p = path.join(dir, f.path), s = await fsp.stat(p);
      if (s.size !== f.size) problems.push(`${f.path}: ${s.size} bytes, not ${f.size}`); else if (await sha256(p) !== f.sha256) problems.push(`${f.path}: checksum differs`);
    } catch { problems.push(`${f.path}: missing`); }
  }
  const known = new Set(manifest.files.map((f) => f.path)); for (const p of (await look(dir)).keys()) if (!known.has(p) && p !== 'manifest.json' && p !== 'SHA256SUMS') problems.push(`${p}: not in the manifest`);
  return { ok: problems.length === 0, files: manifest.files.length, problems, manifest };
}

export class Backups {
  // saves: Meitou's save folder, the one with a folder for each save; dir: where the backups go; expect: the save the keeper has just made, which must be in it
  constructor({ saves, dir = BACKUP.dir, rsync = null, every = HOUR, now = Date.now, keepHourly = 2 * DAY, keepDaily = 14 * DAY, expect = ['beta'], tries = 3, wait = 2000 }) {
    Object.assign(this, { saves, dir, rsync, every, now, keepHourly, keepDaily, expect, tries, wait });
  }

  list() { // newest first
    const out = [];
    for (const kind of ['hourly', 'daily']) {
      let names = []; try { names = fs.readdirSync(path.join(this.dir, kind)); } catch { /* none yet */ }
      for (const name of names) { const t = (kind === 'hourly' ? hourlyTime : dailyTime)(name); if (t != null && fs.existsSync(path.join(this.dir, kind, name, 'manifest.json'))) out.push({ kind, name, t, dir: path.join(this.dir, kind, name) }); }
    }
    return out.sort((a, b) => b.t - a.t || (a.kind === 'hourly' ? -1 : 1));
  }
  newest() { return this.list().find((b) => b.kind === 'hourly')?.t ?? 0; }

  async #lock() { // made exclusively; one whose program is gone is taken over
    await fsp.mkdir(this.dir, { recursive: true }); const lock = path.join(this.dir, '.lock');
    for (let i = 0; i < 2; i++) {
      try { fs.writeFileSync(lock, String(process.pid), { flag: 'wx' }); return () => fs.rmSync(lock, { force: true }); } catch (e) { if (e.code !== 'EEXIST') throw e; }
      const pid = Number(fs.readFileSync(lock, 'utf8').trim() || 0); let alive = false; if (pid) { try { process.kill(pid, 0); alive = true; } catch (e) { alive = e.code === 'EPERM'; } }
      if (alive) throw new Error('another backup is running'); fs.rmSync(lock, { force: true });
    }
    throw new Error('another backup is running');
  }

  // One backup of every finished save folder. A folder that is being written (it changes while it is copied) is looked at again, and left out if it keeps changing;
  // a backup without the save in `expect` is no backup.
  async run({ log = () => {} } = {}) {
    const unlock = await this.#lock(), t = this.now(), name = hourlyName(t), tmp = path.join(this.dir, 'hourly', `.partial-${name}-${process.pid}`);
    try {
      await fsp.rm(tmp, { recursive: true, force: true }); await fsp.mkdir(path.join(tmp, 'save'), { recursive: true });
      const folders = (await fsp.readdir(this.saves, { withFileTypes: true }).catch(() => [])).filter((e) => e.isDirectory()).map((e) => e.name), files = [], skipped = [], done = [];
      for (const f of folders) {
        const from = path.join(this.saves, f), to = path.join(tmp, 'save', f); let ok = false;
        for (let i = 0; i < this.tries && !ok; i++) {
          if (i) { await sleep(this.wait); await fsp.rm(to, { recursive: true, force: true }); }
          const before = await look(from), copied = await copyFiles(from, to, [...before.keys()]).catch(() => null), after = await look(from).catch(() => null);
          if (copied && after && same(before, after)) { files.push(...copied.map((c) => ({ ...c, path: `save/${f}/${c.path.split(path.sep).join('/')}` }))); done.push(f); ok = true; }
        }
        if (!ok) { skipped.push(f); await fsp.rm(to, { recursive: true, force: true }); log(`backup: ${f} kept changing and is left out`); }
      }
      for (const e of this.expect) if (!done.includes(e)) throw new Error(`the save ${e} is not there or was being written`);
      if (!files.length) throw new Error('nothing to copy');
      files.sort((a, b) => (a.path < b.path ? -1 : 1));
      await fsp.writeFile(path.join(tmp, 'manifest.json'), JSON.stringify({ format: 1, createdAt: new Date(t).toISOString(), folders: done, skipped, files }, null, 2));
      await fsp.writeFile(path.join(tmp, 'SHA256SUMS'), files.map((f) => `${f.sha256}  ${f.path}\n`).join(''));
      const home = path.join(this.dir, 'hourly', name); await fsp.rm(home, { recursive: true, force: true }); await fsp.rename(tmp, home);
      const today = path.join(this.dir, 'daily', dailyName(t)); let daily = false;
      if (!fs.existsSync(path.join(today, 'manifest.json'))) { daily = true; await this.#copyTree(home, today); }
      await this.prune(); const mirrored = this.rsync ? await this.#mirror(log) : null;
      return { name, dir: home, files: files.length, bytes: files.reduce((n, f) => n + f.size, 0), folders: done, skipped, daily, mirrored };
    } catch (e) { await fsp.rm(tmp, { recursive: true, force: true }); throw e; } finally { unlock(); }
  }

  async #copyTree(from, to) {
    const tmp = `${to}.partial-${process.pid}`; await fsp.rm(tmp, { recursive: true, force: true }); await fsp.mkdir(path.dirname(to), { recursive: true });
    await fsp.cp(from, tmp, { recursive: true, preserveTimestamps: true }); await fsp.rm(to, { recursive: true, force: true }); await fsp.rename(tmp, to);
  }

  // Hourly ones older than two days and daily ones older than fourteen go; nothing else in the folder is touched. The newest three of each kind always stay, and nothing goes
  // while the clock is behind the newest copy: a clock that jumped must not take the real backups with it.
  async prune() {
    const t = this.now(), gone = [], all = this.list();
    if (all.some((b) => b.t > t + HOUR)) return gone;
    for (const kind of ['hourly', 'daily']) {
      for (const b of all.filter((x) => x.kind === kind).slice(3)) if (t - b.t > (kind === 'hourly' ? this.keepHourly : this.keepDaily)) { await fsp.rm(b.dir, { recursive: true, force: true }); gone.push(b.name); }
    }
    for (const kind of ['hourly', 'daily']) { // a copy that broke off in an earlier life
      let names = []; try { names = fs.readdirSync(path.join(this.dir, kind)); } catch { continue; }
      for (const n of names) { const p = path.join(this.dir, kind, n); if (/^\.partial-|\.partial-\d+$/.test(n) && t - fs.statSync(p).mtimeMs > HOUR) await fsp.rm(p, { recursive: true, force: true }); }
    }
    return gone;
  }

  // The off-machine copy: the hourly and daily folders mirrored, so what pruning removed here goes there too. Only those two folders over there are ever pruned by rsync,
  // not what else is at the target, and nothing is mirrored from a folder with no backup in it. The target is one argument, after `--`, never a shell's. Its failure
  // is told, and is not the backup's.
  async #mirror(log) {
    const target = this.rsync.replace(/\/+$/, '');
    if (!target || target.startsWith('-')) { log(`rsync: not a target: ${this.rsync}`); return 'failed: bad target'; }
    if (!this.list().length) return 'failed: nothing to mirror';
    if (!/^[^/]*:/.test(target)) { try { if (!fs.existsSync(target) && fs.existsSync(path.dirname(target))) fs.mkdirSync(target); } catch { /* rsync tells */ } } // a folder here is made if its parent is there; a host:path must be there already
    const one = (kind) => new Promise((resolve) => {
      fs.mkdirSync(path.join(this.dir, kind), { recursive: true });
      const p = spawn('rsync', ['-a', '--delete', '--timeout=120', '--exclude', '.partial-*', '--exclude', '*.partial-*', '--', `${path.join(this.dir, kind)}/`, `${target}/${kind}/`], { stdio: ['ignore', 'ignore', 'pipe'] }); let err = '';
      const kill = setTimeout(() => p.kill('SIGKILL'), 30 * 60000); p.stderr.on('data', (d) => { err += d; });
      p.on('error', (e) => { clearTimeout(kill); log(`rsync: ${e.message}`); resolve(`failed: ${e.message}`); });
      p.on('exit', (code) => { clearTimeout(kill); if (code === 0) resolve('ok'); else { log(`rsync to ${this.rsync} failed (${code}): ${err.trim()}`); resolve(`failed: ${code}`); } });
    });
    const a = await one('hourly'); return a === 'ok' ? one('daily') : a;
  }
}

if (isMain(import.meta.url)) {
  const [what, arg] = process.argv.slice(2), backups = new Backups({ saves: path.join(FILES.saves, 'save'), dir: BACKUP.dir, rsync: BACKUP.rsync });
  if (what === 'list') {
    for (const b of backups.list()) console.log(`${b.kind}/${b.name}`);
  } else if (what === 'verify') {
    const b = arg ? (fs.existsSync(arg) ? { dir: arg } : backups.list().find((x) => `${x.kind}/${x.name}` === arg)) : backups.list()[0];
    if (!b) { console.error('no such backup'); process.exit(2); }
    const r = await verify(b.dir); console.log(r.ok ? `ok: ${r.files} files match their checksums` : r.problems.join('\n')); process.exit(r.ok ? 0 : 1);
  } else {
    const rcon = new Rcon({ port: PORTS.rcon, password: () => { try { return fs.readFileSync(FILES.rcon, 'utf8').trim(); } catch { return null; } } });
    await rcon.command(`save ${backups.expect[0]}`, { timeout: 120000 }).then((a) => console.log(`console: ${a.trim()}`), (e) => console.log(`the game server's console does not answer (${e.message}): copying the saves as they are, if they hold still`));
    rcon.close(); const r = await backups.run({ log: console.log });
    console.log(`${r.dir}: ${r.files} files, ${r.bytes} bytes${r.daily ? ', also the day\'s' : ''}${r.mirrored ? `, rsync ${r.mirrored}` : ''}${r.skipped.length ? `; left out: ${r.skipped.join(', ')}` : ''}`);
  }
}
