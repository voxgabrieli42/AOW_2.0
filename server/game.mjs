#!/usr/bin/env node
// The keeper of the beta's game server. It waits until the machine has a copy of Kenshi, installs the Meitou version beta.json names, and runs its
// dedicated server: without mods, over TCP, for the door (gate.mjs) to lead the players to. It saves every few minutes, starts the server again
// when it falls, and on SIGTERM or SIGINT stops it through its console, which saves first (Meitou itself leaves without saving on a signal).
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { pathToFileURL } from 'node:url';
import { Rcon } from '../strategic-server/src/rcon.js';
import { BETA, FILES, PORTS, sleep, writeJson } from './config.mjs';
import { whenReady } from './kenshi.mjs';
import { installMeitou } from './meitou.mjs';

export function secret(file) { // made once, for this user only
  try { const s = fs.readFileSync(file, 'utf8').trim(); if (s) return s; } catch { /* the first start */ }
  const s = crypto.randomBytes(24).toString('base64url'); fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, `${s}\n`, { mode: 0o600 }); return s;
}

export function gameArgs({ beta = BETA, ports = PORTS, saves = FILES.saves, modsCfg }) {
  const old = fs.existsSync(path.join(saves, 'save')) && fs.readdirSync(path.join(saves, 'save'), { withFileTypes: true }).some((d) => d.isDirectory());
  return ['--server', '--no-gpu', '--transport', 'tcp', '--listen', String(ports.game), '--rcon-port', String(ports.rcon), '--player-mode', 'clans', '--max-players', String(beta.maxPlayers),
    '--mods-cfg', modsCfg,           // an empty list: the server has no mods, whatever this copy of Kenshi has enabled
    '--nav-prebake', 'none',         // 1.9 GB of memory instead of 4.6 (MeitouClient docs/simulation.md); zones are read when somebody gets there
    '--pause-when-empty', '--freeze-offline', '--no-offline-raids', ...(beta.motd ? ['--motd', beta.motd] : []), old ? '--continue' : '--new-game'];
}

export class Keeper {
  constructor({ beta = BETA, ports = PORTS, files = FILES, ready = whenReady, install = installMeitou, env = process.env, saveEvery = 5 * 60000, stopWithin = 60000, mostMemory = 9 * 2 ** 30, log = console.log } = {}) {
    Object.assign(this, { beta, ports, files, ready, install, env, saveEvery, stopWithin, mostMemory, log }); this.child = null; this.leaving = false; this.last = '';
    this.rcon = new Rcon({ port: ports.rcon, password: () => secret(files.rcon) });
  }

  tell(s) { const t = JSON.stringify(s); if (t === this.last) return; this.last = t; writeJson(this.files.game, { ...s, meitou: this.beta.meitou, at: new Date().toISOString() }); this.log(Object.entries(s).filter(([, v]) => v != null && v.length !== 0).map(([k, v]) => (k === 'state' ? v : `${k} ${v}`)).join(', ')); }

  async run() {
    let wait = 5000;
    while (!this.leaving) {
      try {
        const kenshi = await this.ready({ tell: (s) => this.tell(s), stop: () => this.leaving }); if (!kenshi) break;
        this.tell({ state: 'installing Meitou' }); const exe = await this.install({ version: this.beta.meitou, dir: this.files.meitou, log: this.log });
        const ran = await this.#play(exe, kenshi); if (this.leaving) break;
        wait = ran > 10 * 60000 ? 5000 : Math.min(wait * 2, 5 * 60000); this.tell({ state: 'down', again: `in ${wait / 1000} s` });
      } catch (e) { wait = Math.min(wait * 2, 5 * 60000); this.tell({ state: 'down', why: e.message, again: `in ${wait / 1000} s` }); }
      for (let t = 0; t < wait && !this.leaving; t += 500) await sleep(500);
    }
    this.tell({ state: 'down' }); this.rcon.close();
  }

  // One life of the server. Resolves with how long it lasted.
  async #play(exe, kenshi) {
    const modsCfg = path.join(this.files.saves, 'no-mods.cfg'); fs.mkdirSync(this.files.saves, { recursive: true }); fs.writeFileSync(modsCfg, '');
    const args = gameArgs({ beta: this.beta, ports: this.ports, saves: this.files.saves, modsCfg }), started = Date.now();
    this.tell({ state: 'starting', kenshi });
    const child = this.child = spawn(exe, args, { cwd: this.files.saves, stdio: ['ignore', 'inherit', 'inherit'], env: { ...this.env, KENSHI_PATH: kenshi, MEITOU_DATA_DIR: this.files.saves,
      MEITOU_RCON_PASSWORD: secret(this.files.rcon), MEITOU_ADMIN_PASSWORD: secret(this.files.admin), DOTNET_GCHeapHardLimit: (6 * 2 ** 30).toString(16) } }); // .NET reads it in hexadecimal
    const over = new Promise((resolve) => { child.once('error', (e) => resolve(e.message)); child.once('exit', (code, signal) => resolve(signal ?? `code ${code}`)); });
    let saved = Date.now(), done = false; over.then(() => { done = true; });
    while (!done && !this.leaving) {
      await Promise.race([over, sleep(5000)]); if (done || this.leaving) break;
      try {
        const s = JSON.parse(await this.rcon.command('status --json')); this.tell({ state: 'up', players: s.players?.length ?? 0 });
        if (Date.now() - saved >= this.saveEvery) { saved = Date.now(); const a = await this.rcon.command('save beta', { timeout: 120000 }); if (/error/i.test(a)) this.log(`save: ${a}`); }
        if (memoryOf(child.pid) > this.mostMemory) { this.log('it uses too much memory: it is saved and started again'); await this.#stop(child, over); }
      } catch (e) { if (Date.now() - started > 15 * 60000 && !done) this.tell({ state: 'starting', why: e.message }); } // still loading, or busy saving
    }
    if (!done) await this.#stop(child, over);
    this.log(`the game server ended: ${await over}`); this.rcon.close(); this.child = null; return Date.now() - started;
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

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const keeper = new Keeper();
  for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => { keeper.leaving = true; });
  keeper.run().then(() => process.exit(0));
}
