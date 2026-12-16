'use strict';
// Keeps this client itself up to date, from its own releases (client-v<version> on this repository, .github/workflows/client-release.yml).
// A new version is downloaded while the client runs, checked against GitHub's digest and unpacked beside the installed one:
//   <home>/client/        what the shortcuts start (client/setup puts it there)
//   <home>/client.next/   the new version, whole once its .aow-version is written
//   <home>/client.old/    the one before, kept until the new one has opened its window
// A program cannot change itself while it runs, so swap.js does it, run by the new version's own executable once this one has closed. A version that
// does not open its window is taken back and not tried again. Only the copy that the setup installed updates itself: another may sit in a folder
// with other things in it, so its player is only told.
const { EventEmitter } = require('node:events');
const { spawn } = require('node:child_process');
const path = require('node:path');
const { move } = require('./move');
const releases = require('./releases');
const { download, singleTop, unzip } = require('./updater');
const { readJson, writeJson } = require('./settings');

const REPOSITORY = 'voxgabrieli42/AOW_2.0';
const TRIES = 2, REST = 12 * 60 * 60 * 1000; // a swap that did not come about (something held the folder) is tried twice, and again half a day later
const diskFs = () => { try { return require('original-fs'); } catch { return require('node:fs'); } }; // Electron's own fs takes app.asar for a folder

class SelfUpdater extends EventEmitter {
  // exe: the running executable; home: the client's folder (paths.js); version: the running one
  constructor({ home, cache, exe, version, repository = REPOSITORY, fetchImpl = fetch, platform = releases.rid(), spawnImpl = spawn, fs = diskFs(), now = Date.now }) {
    super(); Object.assign(this, { cache, exe, version, repository, fetchImpl, platform, spawnImpl, fs, home, now });
    this.client = path.join(home, 'client'); this.next = `${this.client}.next`; this.record = path.join(cache, 'client-update.json');
    this.latest = null; this.progress = null; this.problem = null; this.running = null;
    const real = (p) => { try { const r = (fs.realpathSync.native ?? fs.realpathSync)(p); return process.platform === 'win32' ? r.toLowerCase() : r; } catch { return null; } }; // Windows gives one folder in either case
    this.installed = real(path.dirname(exe)) !== null && real(path.dirname(exe)) === real(this.client);
  }

  state() {
    const ready = this.pending(), newer = this.latest && releases.compare(this.latest.version, this.version) > 0 ? this.latest : null;
    return { version: this.version, installed: this.installed, ready, newer: newer?.version ?? null, page: newer?.page ?? null, progress: this.progress, problem: this.problem };
  }
  #emit() { this.emit('state', this.state()); }

  async check() {
    const { releases: list, problem } = await releases.fetchReleases({ repository: this.repository, kind: 'client', cacheFile: path.join(this.cache, 'client-releases.json'), fetchImpl: this.fetchImpl });
    this.latest = releases.newest(list, { platform: this.platform }); this.problem = problem; this.#emit(); return this.state();
  }

  // The version that is unpacked and whole, newer than this one, and has not failed before.
  pending() {
    let v = null; try { v = this.fs.readFileSync(path.join(this.next, '.aow-version'), 'utf8').trim(); } catch { return null; }
    return this.installed && releases.compare(v, this.version) > 0 && !this.#failed(v) ? v : null;
  }
  #failed(v) { const r = readJson(this.record); return r?.version === v && (!!r.broken || (r.tries >= TRIES && this.now() - r.at < REST)); }

  // Looks for a newer version and gets it ready. Nothing changes for the player until apply().
  update() { this.running ??= this.#update().catch((e) => { this.problem = `the new version could not be fetched: ${e.message}`; }).finally(() => { this.running = null; this.progress = null; this.#emit(); }); return this.running; }
  async #update() {
    await this.check();
    const r = this.latest; if (!r || !this.installed || releases.compare(r.version, this.version) <= 0 || this.pending() === r.version || this.#failed(r.version)) return;
    const fs = this.fs, work = `${this.client}.download`, zip = path.join(work, r.asset.name), tell = (phase) => (done, total) => { this.progress = { phase, version: r.version, done, total }; this.#emit(); };
    fs.rmSync(work, { recursive: true, force: true }); fs.mkdirSync(work, { recursive: true });
    try {
      tell('download')(0, r.asset.size); await download({ asset: r.asset, file: zip, fetchImpl: this.fetchImpl, strict: true, onProgress: tell('download') });
      const out = path.join(work, 'unpacked'); await unzip(zip, out, tell('unpack'), fs); const top = singleTop(out, fs);
      for (const f of [path.basename(this.exe), path.join('resources', 'app.asar')]) if (!fs.existsSync(path.join(top, f))) throw new Error(`it has no ${f}`);
      fs.rmSync(this.next, { recursive: true, force: true }); await move(top, this.next, { rename: (a, b) => fs.renameSync(a, b) });
      fs.writeFileSync(path.join(this.next, '.aow-version'), `${r.version}\n`); // the last thing written: now it is whole
    } finally { fs.rmSync(work, { recursive: true, force: true }); }
  }

  // Starts the swap; the caller closes the client right after. args: what to start the new version with.
  apply(args = []) {
    const version = this.pending(); if (!version) return false;
    const r = readJson(this.record); writeJson(this.record, { version, tries: (r?.version === version ? r.tries ?? 0 : 0) % TRIES + 1, at: this.now() });
    const child = this.spawnImpl(path.join(this.next, path.basename(this.exe)), [path.join(this.next, 'resources', 'app.asar', 'lib', 'swap.js'), this.home, String(process.pid), version, ...args],
      { cwd: this.home, detached: true, stdio: 'ignore', windowsHide: true, env: { ...process.env, ELECTRON_RUN_AS_NODE: '1' } });
    child.on?.('error', () => {}); child.unref?.(); return child.pid !== undefined;
  }

  // The window is open: this version works. swap.js waits for it, and what it ran from is removed once it has ended, unless a newer version has come meanwhile.
  started() {
    writeJson(path.join(this.cache, 'client-started.json'), { version: this.version, at: new Date().toISOString() });
    if (this.installed) setTimeout(() => { for (const dir of [`${this.client}.bad`, ...(this.pending() ? [] : [this.next])]) try { this.fs.rmSync(dir, { recursive: true, force: true }); } catch { /* still in use: the next time */ } }, 30000).unref();
  }
}

module.exports = { SelfUpdater };
