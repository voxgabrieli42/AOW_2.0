#!/usr/bin/env node
// The keeper of the beta's game server. It waits until the machine has a copy of Kenshi, installs the Meitou version and the mods beta.json names, and
// runs its dedicated server with those mods and no others, over TCP, for the door (gate.mjs) to lead the players to. It saves every few minutes, starts the server again
// when it falls, and on SIGTERM or SIGINT stops it through its console, which saves first (Meitou itself leaves without saving on a signal).
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { Rcon } from '../strategic-server/src/rcon.js';
import { BACKUP, BETA, FILES, PORTS, holdActive, isMain, sleep, writeJson } from './config.mjs';
import { Backups } from './backup.mjs';
import { survey, whenReady } from './kenshi.mjs';
import { installMeitou } from './meitou.mjs';
import { readyMods } from './mods.mjs';

export function secret(file) { // made once, for this user only
  try { const s = fs.readFileSync(file, 'utf8').trim(); if (s) return s; } catch { /* the first start */ }
  const s = crypto.randomBytes(24).toString('base64url'); fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, `${s}\n`, { mode: 0o600 }); return s;
}

// The server's own saves, newest first. Not Meitou's --continue: that takes the newest one anywhere, also one that came along in the copy of Kenshi.
export function ownSaves(dir = FILES.saves) {
  let names = []; try { names = fs.readdirSync(path.join(dir, 'save')); } catch { /* none yet */ }
  return names.map((n) => path.join(dir, 'save', n)).map((p) => { try { return { p, t: fs.statSync(path.join(p, 'quick.save')).mtimeMs }; } catch { return null; } }).filter(Boolean).sort((a, b) => b.t - a.t).map((x) => x.p);
}

// save: the one to go on from; none only for a server that has never saved
export function gameArgs({ beta = BETA, ports = PORTS, save = null, modsCfg, extra = [] }) {
  return ['--server', '--no-gpu', '--transport', 'tcp', '--listen', String(ports.game), '--rcon-port', String(ports.rcon), '--player-mode', 'clans', '--max-players', String(beta.maxPlayers),
    '--mods-cfg', modsCfg,           // beta.json's mods, or an empty list, whatever this copy of Kenshi has enabled
    '--nav-prebake', 'none',         // 1.9 GB of memory instead of 4.6 (MeitouClient docs/simulation.md); zones are read when somebody gets there
    '--pause-when-empty', '--freeze-offline', '--no-offline-raids', ...(beta.motd ? ['--motd', beta.motd] : []), ...(save ? ['--load', save] : ['--new-game']), ...extra];
}

// Whose the nations are. "mod": they live in the game, beside the Kenshi world and in its save, and the mod answers the players' clients where the
// strategic server would. Its first world is the one that server kept, so nobody loses their nation. Otherwise they are the strategic server's, and the
// mod shows them.
export function nationsEnv({ beta = BETA, ports = PORTS, files = FILES }) {
  if (beta.world !== 'mod') return { AOW_MAP_URL: `http://127.0.0.1:${ports.map}` };
  const kept = path.join(files.data, 'world.json'); return { AOW_MAP_LISTEN: String(ports.map), ...(fs.existsSync(kept) ? { AOW_WORLD_FROM: kept } : {}) };
}

export class Keeper {
  constructor({ beta = BETA, ports = PORTS, files = FILES, ready = whenReady, install = installMeitou, mods = readyMods, env = process.env, backups = null, saveEvery = 5 * 60000, checkEvery = 2 * 60000, stopWithin = 60000, mostMemory = 7 * 2 ** 30, log = console.log } = {}) {
    Object.assign(this, { beta, ports, files, ready, install, mods, env, backups, saveEvery, checkEvery, stopWithin, mostMemory, log }); this.child = null; this.leaving = false; this.backedUp = Math.min(backups?.newest() ?? 0, Date.now()); // a copy named in the future (a clock that was wrong) does not stop the next ones
    this.last = ''; this.bad = new Set(); // bad: saves that did not load
    this.rcon = new Rcon({ port: ports.rcon, password: () => secret(files.rcon) });
  }

  tell(s) { const t = JSON.stringify(s); if (t === this.last) return; this.last = t; writeJson(this.files.game, { ...s, meitou: this.beta.meitou, at: new Date().toISOString() }); this.log(Object.entries(s).filter(([, v]) => v != null && v.length !== 0).map(([k, v]) => (k === 'state' ? v : `${k} ${v}`)).join(', ')); }

  async run() {
    let wait = 5000;
    while (!this.leaving) {
      if (await this.#held()) continue;
      try {
        const kenshi = await this.ready({ tell: (s) => this.tell(s), stop: () => this.leaving }); if (!kenshi) break;
        this.tell({ state: 'installing Meitou' }); const exe = await this.install({ version: this.beta.meitou, dir: this.files.meitou, log: this.log });
        const modded = await this.mods({ kenshi, beta: this.beta, dir: this.files.view, log: this.log, tell: (state) => this.tell({ state }) });
        if (await this.#held()) continue; // a restore began while this was getting ready: the saves are not read before it is done
        const ran = await this.#play(exe, kenshi, modded); if (this.leaving) break; if (ran === 'another save') continue;
        wait = ran > 10 * 60000 ? 5000 : Math.min(wait * 2, 5 * 60000); this.tell({ state: 'down', again: `in ${wait / 1000} s` });
      } catch (e) { wait = Math.min(wait * 2, 5 * 60000); this.tell({ state: 'down', why: e.message, again: `in ${wait / 1000} s` }); }
      for (let t = 0; t < wait && !this.leaving; t += 500) await sleep(500);
    }
    this.tell({ state: 'down' }); this.rcon.close();
  }

  // restore.mjs asks the keeper not to start the game server while it changes the saves: true after waiting, so that the caller looks again
  async #held() {
    if (!this.files.hold || !holdActive(this.files.hold)) return false;
    this.tell({ state: 'held' }); for (let t = 0; t < 1000 && !this.leaving && holdActive(this.files.hold); t += 250) await sleep(250); return true;
  }

  // One life of the server. Resolves with how long it lasted, or with 'another save' when the one it was to go on from does not load.
  async #play(exe, kenshi, modded) {
    const none = path.join(this.files.saves, 'no-mods.cfg'); fs.mkdirSync(this.files.saves, { recursive: true }); fs.writeFileSync(none, '');
    const modsCfg = modded?.modsCfg ?? none, shown = modded?.kenshi ?? kenshi;
    const saves = ownSaves(this.files.saves), save = saves.find((s) => !this.bad.has(s)) ?? null;
    if (saves.length && !save) { this.bad.clear(); throw new Error('none of its saves loads'); } // never a new world over an old one by itself
    const extra = (this.env.AOW_GAME_ARGS ?? '').split(/\s+/).filter(Boolean), args = gameArgs({ beta: this.beta, ports: this.ports, save, modsCfg, extra }), started = Date.now();
    let up = false;
    const copy = () => { const s = survey(kenshi); return `${s.files} ${s.bytes} ${s.partial}`; }, whole = copy(); let checked = Date.now();
    const child = this.child = spawn(exe, args, { cwd: this.files.saves, stdio: ['ignore', 'inherit', 'inherit'], env: { ...this.env, KENSHI_PATH: shown, ...nationsEnv(this), MEITOU_DATA_DIR: this.files.saves,
      MEITOU_RCON_PASSWORD: secret(this.files.rcon), MEITOU_ADMIN_PASSWORD: secret(this.files.admin), DOTNET_GCHeapHardLimit: (5 * 2 ** 30).toString(16) } }); // .NET reads it in hexadecimal
    this.tell({ state: 'starting', kenshi, from: save ? path.basename(save) : 'a new world', pid: child.pid });
    const over = new Promise((resolve) => { child.once('error', (e) => resolve(e.message)); child.once('exit', (code, signal) => resolve(signal ?? `code ${code}`)); });
    let saved = Date.now(), done = false; over.then(() => { done = true; });
    while (!done && !this.leaving) {
      await Promise.race([over, sleep(5000)]); if (done || this.leaving) break;
      if (Date.now() - checked >= this.checkEvery) { // a copy that broke off and goes on, or a newer Kenshi
        checked = Date.now(); if (copy() !== whole) { this.log('the copy of Kenshi has changed: the server starts again once it is whole'); await this.#stop(child, over); break; }
      }
      try {
        const s = JSON.parse(await this.rcon.command('status --json')); up = true; this.tell({ state: 'up', players: s.players?.length ?? 0, pid: child.pid });
        if (Date.now() - saved >= this.saveEvery) { saved = Date.now(); const a = await this.rcon.command('save beta', { timeout: 120000 }); if (/error/i.test(a)) this.log(`save: ${a}`); else await this.#backup(); }
        if (memoryOf(child.pid) > this.mostMemory) { this.log('it uses too much memory: it is saved and started again'); await this.#stop(child, over); }
      } catch (e) { if (Date.now() - started > 15 * 60000 && !done) this.tell({ state: 'starting', why: e.message }); } // still loading, or busy saving
    }
    if (!done) await this.#stop(child, over);
    const how = await over; this.log(`the game server ended: ${how}`); this.rcon.close(); this.child = null;
    if (save && !up && how === 'code 1') { this.bad.add(save); this.log(`${path.basename(save)} does not load: the one before it is tried`); return 'another save'; }
    return Date.now() - started;
  }

  // After a save of its own, so that the game server is not writing the save being copied; backups.run also checks that nothing changed under it.
  async #backup() {
    if (!this.backups || Date.now() - this.backedUp < this.backups.every) return;
    try { const r = await this.backups.run({ log: this.log }); this.backedUp = Date.now(); this.log(`backup ${r.name}: ${r.files} files`); } catch (e) { this.log(`backup failed: ${e.message}`); this.backedUp = Date.now() - this.backups.every + 5 * 60000; } // again in five minutes
  }

  async #stop(child, over) {
    this.tell({ state: 'saving and stopping' });
    const asked = await this.rcon.command('stop', { timeout: this.stopWithin }).then(() => true, () => false);
    if (!asked) child.kill('SIGTERM'); // it never got as far as a world to save
    if ((await Promise.race([over, sleep(this.stopWithin)])) === undefined) child.kill('SIGKILL');
    await over;
  }
}
const memoryOf = (pid) => { try { return Number(/^VmRSS:\s+(\d+) kB/m.exec(fs.readFileSync(`/proc/${pid}/status`, 'utf8'))?.[1] ?? 0) * 1024; } catch { return 0; } };

if (isMain(import.meta.url)) {
  const keeper = new Keeper({ backups: BACKUP.everyMinutes > 0 ? new Backups({ saves: path.join(FILES.saves, 'save'), dir: BACKUP.dir, rsync: BACKUP.rsync, every: BACKUP.everyMinutes * 60000 }) : null });
  for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => { keeper.leaving = true; });
  keeper.run().then(() => process.exit(0));
}
