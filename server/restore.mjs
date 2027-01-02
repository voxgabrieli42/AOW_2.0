#!/usr/bin/env node
// Puts a backup (backup.mjs) in place of the game's saves:
//   node server/restore.mjs latest | hourly/<name> | daily/<name> | <path to a backup folder>   [--wait]
// 1. The backup is read against its checksums, and copied beside the saves and read again: nothing is touched before it is known to be whole.
// 2. The keeper is asked to hold (a file, config.mjs FILES.hold), and the game server is stopped through its console, which saves first.
// 3. The saves are set aside as save-aside-<time> next to them, never deleted, and the copy takes their place.
// 4. The keeper is let go, and starts the game server from the newest save, which is now the backup's.
// Without a keeper nothing starts it again: this says so, and the way is server/start.sh.
import crypto from 'node:crypto';
import fs from 'node:fs';
import fsp from 'node:fs/promises';
import path from 'node:path';
import { Rcon } from '../strategic-server/src/rcon.js';
import { Backups, hourlyName, verify } from './backup.mjs';
import { BACKUP, FILES, PORTS, holdActive, isMain, readJson, sleep } from './config.mjs';

const alive = (pid) => { try { process.kill(pid, 0); return true; } catch (e) { return e.code === 'EPERM'; } };

// Stops the game server by asking it, which saves first. Resolves once it is gone; rejects if it will not go.
export async function stopGame({ files = FILES, ports = PORTS, within = 120000, log = console.log } = {}) {
  const rcon = new Rcon({ port: ports.rcon, password: () => { try { return fs.readFileSync(files.rcon, 'utf8').trim(); } catch { return null; } } });
  try {
    const asked = await rcon.command('stop', { timeout: within }).then((a) => { log(`console: ${a.trim()}`); return true; }, () => false);
    if (!asked) log('the game server\'s console does not answer: it is taken as not running');
    const pid = readJson(files.game)?.pid, t = Date.now();
    for (;;) {
      const up = (pid && alive(pid)) || await rcon.command('status --json', { timeout: 2000 }).then(() => true, () => false);
      if (!up) return asked;
      if (Date.now() - t > within) throw new Error('the game server did not stop in time');
      await sleep(500);
    }
  } finally { rcon.close(); }
}

export async function restore({ backup, files = FILES, stop = () => stopGame({ files }), release = (hold) => fs.rmSync(hold, { force: true }), now = Date.now, log = console.log }) {
  const checked = await verify(backup); if (!checked.ok) throw new Error(`the backup does not match its checksums, nothing was changed:\n${checked.problems.join('\n')}`);
  if (!checked.manifest.files.some((f) => f.path.startsWith('save/'))) throw new Error('the backup holds no save, nothing was changed');
  if (holdActive(files.hold)) throw new Error(`the keeper is already held (${files.hold}: another restore, or a hold made by hand); nothing was changed`);
  const saves = path.join(files.saves, 'save'), stamp = hourlyName(now()), staged = path.join(files.saves, `.restoring-${stamp}`), aside = path.join(files.saves, `save-aside-${stamp}`);
  await fsp.rm(staged, { recursive: true, force: true }); await fsp.mkdir(files.saves, { recursive: true });
  await fsp.cp(path.join(backup, 'save'), staged, { recursive: true, preserveTimestamps: true });
  for (const f of checked.manifest.files) { // the copy is read against the manifest too
    const p = path.join(staged, f.path.replace(/^save\//, ''));
    if (crypto.createHash('sha256').update(await fsp.readFile(p)).digest('hex') !== f.sha256) { await fsp.rm(staged, { recursive: true, force: true }); throw new Error(`${f.path} was damaged in copying, nothing was changed`); }
  }
  fs.mkdirSync(path.dirname(files.hold), { recursive: true }); fs.writeFileSync(files.hold, `${process.pid} restoring ${backup}\n`, { flag: 'wx' }); log('the keeper is held');
  try {
    await stop(); log('the game server is stopped, its saves are written');
    const had = fs.existsSync(saves); if (had) fs.renameSync(saves, aside);
    try { fs.renameSync(staged, saves); } catch (e) { if (had) fs.renameSync(aside, saves); throw e; }
    log(`the saves were set aside as ${had ? aside : '(there were none)'}; the backup is in ${saves}`);
    return { aside: had ? aside : null, saves, files: checked.files };
  } finally { await fsp.rm(staged, { recursive: true, force: true }); release(files.hold); }
}

if (isMain(import.meta.url)) {
  const args = process.argv.slice(2), spec = args.find((a) => !a.startsWith('--')), wait = args.includes('--wait');
  if (!spec) { console.error('usage: node server/restore.mjs latest | hourly/<name> | daily/<name> | <backup folder>  [--wait]'); process.exit(2); }
  const backups = new Backups({ saves: path.join(FILES.saves, 'save'), dir: BACKUP.dir }), all = backups.list();
  const found = fs.existsSync(path.join(spec, 'manifest.json')) ? path.resolve(spec) : (spec === 'latest' ? all[0] : all.find((b) => `${b.kind}/${b.name}` === spec || b.name === spec))?.dir;
  if (!found) { console.error(`no such backup: ${spec} (node server/backup.mjs list)`); process.exit(2); }
  try {
    const r = await restore({ backup: found }); console.log(`restored ${r.files} files from ${found}`);
    const pid = readJson(FILES.game)?.pid;
    if (wait) { for (let t = 0; t < 600; t++) { if (readJson(FILES.game)?.state === 'up' && readJson(FILES.game)?.pid !== pid) { console.log('the game server is up again'); break; } await sleep(1000); } }
    else console.log('the keeper starts the game server from it (pm2 logs aow-game); if no keeper runs, start it with server/start.sh');
  } catch (e) { console.error(e.message); process.exit(1); }
}
