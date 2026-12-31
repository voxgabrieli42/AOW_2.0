'use strict';
// Keeps Meitou installed and up to date: reads the release list, downloads the platform's zip, checks GitHub's sha256 digest,
// unpacks the zip's single top folder into meitou/<version>/ and points meitou/current.json at it. Old versions beyond
// `keep` are removed, never the current one. A Meitou the Art of War installer put there is taken over as it is.
// A server runs one version and refuses every other, so while one is named (getPinned) it is that version that is installed, newer or not.
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const { move } = require('./move');
const { EventEmitter } = require('node:events');
const { pipeline } = require('node:stream/promises');
const { Readable, Transform } = require('node:stream');
const yauzl = require('yauzl');
const releases = require('./releases');
const { writeJson } = require('./settings');

// The game's executable inside a version folder (MeitouClient docs/launcher.md: MeitouClient[.exe] since 0.15, meitou[.exe] before).
const EXECUTABLES = ['MeitouClient.app/Contents/MacOS/MeitouClient', 'MeitouClient.exe', 'MeitouClient', 'meitou.exe', 'meitou'];
function findExecutable(dir, platform = process.platform) {
  for (const rel of EXECUTABLES) {
    if (platform === 'win32' && !rel.endsWith('.exe')) continue;
    if (platform !== 'win32' && rel.endsWith('.exe')) continue;
    if (fs.existsSync(path.join(dir, rel))) return rel;
  }
  return null;
}

const SAFE_VERSION = /^[0-9A-Za-z.+-]{1,64}$/;

class Updater extends EventEmitter {
  constructor({ dirs, getSettings, getPinned = () => null, fetchImpl = fetch, platform = releases.rid(), os = process.platform }) {
    super();
    Object.assign(this, { dirs, getSettings, getPinned, fetchImpl, platform, os });
    this.busy = null; this.latest = null; this.problem = null; this.checked = null;
    this.progress = null;
  }

  current() {
    try {
      const c = JSON.parse(fs.readFileSync(this.dirs.current, 'utf8'));
      if (!SAFE_VERSION.test(c.version ?? '')) return null;
      const dir = path.join(this.dirs.meitou, c.version);
      const exe = c.exe && fs.existsSync(path.join(dir, c.exe)) ? c.exe : findExecutable(dir, this.os);
      return exe ? { ...c, exe, dir } : null;
    } catch { return null; }
  }

  installed() {
    let names = [];
    try { names = fs.readdirSync(this.dirs.meitou, { withFileTypes: true }).filter((d) => d.isDirectory() && !d.name.startsWith('.')).map((d) => d.name); } catch { /* none */ }
    return names.filter((v) => SAFE_VERSION.test(v) && findExecutable(path.join(this.dirs.meitou, v), this.os)).sort((a, b) => releases.compare(b, a));
  }

  state() {
    const cur = this.current(), latest = this.latest, pinned = this.getPinned();
    return {
      platform: this.platform, current: cur ? { version: cur.version, tag: cur.tag ?? null, exe: cur.exe } : null, installed: this.installed(),
      latest: latest ? { version: latest.version, tag: latest.tag, prerelease: latest.prerelease, published: latest.published, notes: latest.notes, page: latest.page, size: latest.asset.size } : null,
      pinned, updateAvailable: pinned ? cur?.version !== pinned && latest?.version === pinned : !!(latest && (!cur || releases.compare(latest.version, cur.version) > 0)),
      busy: this.busy, progress: this.progress, problem: this.problem, checked: this.checked,
      channel: this.getSettings().channel, repository: this.getSettings().repository,
    };
  }

  #emit() { this.emit('state', this.state()); }

  async check() {
    const s = this.getSettings();
    if (!this.platform) { this.problem = `Meitou has no build for ${process.platform}-${process.arch}`; this.#emit(); return this.state(); }
    const { releases: list, problem } = await releases.fetchReleases({ repository: s.repository, cacheFile: path.join(this.dirs.cache, 'releases.json'), fetchImpl: this.fetchImpl });
    const pinned = this.getPinned();
    this.latest = pinned ? releases.exact(list, pinned, this.platform) : releases.newest(list, { channel: s.channel, platform: this.platform });
    this.problem = problem ?? (this.latest ? null : pinned ? `the server runs Meitou ${pinned}, and GitHub has no build of it for ${this.platform}` : `no ${s.channel} Meitou release for ${this.platform} yet`);
    this.checked = new Date().toISOString();
    this.#emit();
    return this.state();
  }

  // Check, and install the newest release when it is newer than the current one.
  async update() {
    await this.check();
    const st = this.state();
    if (st.updateAvailable) await this.install(this.latest);
    return this.state();
  }

  // The version the server runs, installed and in use: what Play needs. One that is being installed already is waited for.
  async ready() {
    const pinned = this.getPinned(); if (!pinned || this.current()?.version === pinned) return this.current();
    if (this.running) await this.running.catch(() => {});
    if (this.current()?.version !== pinned) { await this.update(); if (this.current()?.version !== pinned) throw new Error(this.problem ?? `Meitou ${pinned} is not installed`); }
    return this.current();
  }

  install(release) {
    if (this.running) return Promise.reject(new Error('an update is already running'));
    this.running = this.#install(release).finally(() => { this.running = null; });
    return this.running;
  }

  async #install(release) {
    if (!SAFE_VERSION.test(release.version)) throw new Error('unexpected version name');
    const asset = release.asset ?? releases.assetFor(release, this.platform);
    if (!asset) throw new Error(`release ${release.tag} has no build for ${this.platform}`);
    const target = path.join(this.dirs.meitou, release.version);
    this.busy = release.version; this.problem = null; this.progress = { phase: 'download', done: 0, total: asset.size || 0 }; this.#emit();
    const work = path.join(this.dirs.meitou, '.work');
    fs.rmSync(work, { recursive: true, force: true }); fs.mkdirSync(work, { recursive: true });
    try {
      if (!fs.existsSync(target) || !findExecutable(target, this.os)) {
        const zip = path.join(work, asset.name);
        await download({ asset, file: zip, fetchImpl: this.fetchImpl, onProgress: (done, total) => { this.progress = { phase: 'download', done, total }; this.#emit(); } });
        this.progress = { phase: 'unpack', done: 0, total: 0 }; this.#emit();
        const staged = path.join(work, 'unpacked');
        await unzip(zip, staged, (done, total) => { this.progress = { phase: 'unpack', done, total }; this.#emit(); });
        const top = singleTop(staged);
        if (!findExecutable(top, this.os)) throw new Error('the release has no Meitou executable for this computer');
        fs.rmSync(target, { recursive: true, force: true });
        await move(top, target);
      }
      const previous = this.current();
      if (previous && previous.dir !== target) carryOver(previous.dir, target);
      const exe = findExecutable(target, this.os);
      if (this.os !== 'win32') fs.chmodSync(path.join(target, exe), 0o755);
      writeJson(this.dirs.current, { version: release.version, tag: release.tag, rid: this.platform, exe });
      this.prune();
    } catch (e) {
      this.problem = `Meitou ${release.version} was not installed: ${e.message}`;
      throw e;
    } finally {
      fs.rmSync(work, { recursive: true, force: true });
      this.busy = null; this.progress = null; this.#emit();
    }
  }

  // Leaves the current version and the newest `keep` versions.
  prune() {
    const keep = this.getSettings().keep, cur = this.current()?.version;
    const all = this.installed();
    for (const v of all.slice(keep)) if (v !== cur) fs.rmSync(path.join(this.dirs.meitou, v), { recursive: true, force: true });
  }
}

// One release asset into a file, checked against GitHub's digest when there is one (strict: there must be).
async function download({ asset, file, fetchImpl = fetch, onProgress = () => {}, strict = false }) {
  const want = /^sha256:([0-9a-f]{64})$/i.exec(asset.digest ?? '')?.[1]?.toLowerCase();
  if (strict && !want) throw new Error('GitHub gives no checksum for it');
  const res = await fetchImpl(asset.url, { headers: { 'user-agent': 'art-of-war-client' }, redirect: 'follow' });
  if (!res.ok || !res.body) throw new Error(`download answered ${res.status}`);
  const total = Number(res.headers.get('content-length')) || asset.size || 0;
  const hash = crypto.createHash('sha256'); let done = 0, last = 0;
  const meter = new Transform({
    transform: (chunk, _enc, cb) => {
      hash.update(chunk); done += chunk.length;
      if (done - last > 1 << 20 || done === total) { last = done; onProgress(done, total); }
      cb(null, chunk);
    },
  });
  await pipeline(Readable.fromWeb(res.body), meter, fs.createWriteStream(file));
  if (want && want !== hash.digest('hex')) throw new Error('the download does not match GitHub\'s checksum');
}

// The player's own files beside the old executable come along to the new version: Meitou's path to Kenshi and user settings.
const CARRY = ['meitou.local.json', 'meitou.user.json'];
function carryOver(from, to) {
  for (const f of CARRY) {
    const a = path.join(from, f), b = path.join(to, f);
    if (fs.existsSync(a) && !fs.existsSync(b)) fs.copyFileSync(a, b);
  }
}

// A release zip holds one folder; anything else is unpacked as it is.
function singleTop(dir, fs = require('node:fs')) {
  const items = fs.readdirSync(dir, { withFileTypes: true });
  return items.length === 1 && items[0].isDirectory() ? path.join(dir, items[0].name) : dir;
}

// Unpacks a zip into dir. Refuses any entry that would land outside it. fs: another one when the zip holds an .asar (selfupdate.js).
function unzip(file, dir, onProgress = () => {}, fs = require('node:fs')) {
  fs.mkdirSync(dir, { recursive: true });
  const base = path.resolve(dir) + path.sep;
  return new Promise((resolve, reject) => {
    yauzl.open(file, { lazyEntries: true, decodeStrings: true, validateEntrySizes: true }, (err, zip) => {
      if (err) return reject(err);
      let done = 0; const total = zip.entryCount;
      const fail = (e) => { zip.close(); reject(e); };
      zip.on('error', reject);
      zip.on('end', resolve);
      zip.on('entry', (entry) => {
        const name = entry.fileName.replace(/\\/g, '/');
        const out = path.resolve(dir, name);
        if (!(out + (name.endsWith('/') ? path.sep : '')).startsWith(base) || path.isAbsolute(name) || name.split('/').includes('..')) return fail(new Error(`unsafe path in the zip: ${name}`));
        onProgress(++done, total);
        if (name.endsWith('/')) { fs.mkdirSync(out, { recursive: true }); return zip.readEntry(); }
        const mode = (entry.externalFileAttributes >>> 16) & 0o177777;
        fs.mkdirSync(path.dirname(out), { recursive: true });
        zip.openReadStream(entry, (e, stream) => {
          if (e) return fail(e);
          if ((mode & 0o170000) === 0o120000) { // a symbolic link (macOS app bundles): only to somewhere inside the folder
            const parts = []; stream.on('data', (d) => parts.push(d)); stream.on('error', fail);
            stream.on('end', () => {
              const target = Buffer.concat(parts).toString('utf8');
              if (path.isAbsolute(target) || !path.resolve(path.dirname(out), target).startsWith(base)) return fail(new Error(`unsafe link in the zip: ${name}`));
              try { fs.symlinkSync(target, out); } catch (x) { return fail(x); }
              zip.readEntry();
            });
            return;
          }
          pipeline(stream, fs.createWriteStream(out, { mode: mode & 0o111 ? 0o755 : 0o644 })).then(() => zip.readEntry(), fail);
        });
      });
      zip.readEntry();
    });
  });
}

module.exports = { Updater, download, unzip, findExecutable, singleTop };
