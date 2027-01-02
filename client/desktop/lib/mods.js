'use strict';
// The creators' mods of a server (docs/platform/MODS.md), on this machine. The launcher and the server both use this file, so that both have the same mods byte
// for byte, which is what Meitou asks of a server and its players. What may be installed is in mods/catalogue.json and nothing else: each package is its
// creator's own download, with its size and its SHA-256. A server only says which of them it runs, and in which order. It names the file and not just the
// version, because creators publish other files under the same one.
//
// Meitou finds mods in the mods folder of a Kenshi install. The player's own is left alone: the game is shown a folder of ours that looks like an
// install, with links to Kenshi's own data and a mods folder that holds these and no others. Nothing in it is the only copy of anything.
// Whatever deletes that folder must take the links away as links (client/setup does, and so does fs.rmSync).
const fs = require('node:fs');
const path = require('node:path');
const { EventEmitter } = require('node:events');
const { move } = require('./move');

const CATALOGUE = require('../mods/catalogue.json');

const remove = (at) => fs.rmSync(at, { recursive: true, force: true, maxRetries: 20, retryDelay: 100 }); // Windows holds files for a moment (move.js)
const refuse = (message, code) => { throw Object.assign(new Error(message), { code }); };
const packages = (catalogue = CATALOGUE) => catalogue.mods.flatMap((mod) => (mod.packages ?? []).map((p) => ({ ...p, mod: mod.id })));
const fileOf = (p) => p.sha256.slice(0, 12);

// What a server may say of its mods: [{ id, version, file }] in load order. Anything else counts as nothing said (null), so a newer server's list that this
// launcher cannot read is not taken for "no mods".
function accept(list) {
  if (list === undefined) return [];
  if (!Array.isArray(list) || list.length > 100) return null;
  const ok = list.every((m) => /^[A-Za-z0-9._-]{1,64}$/.test(m?.id ?? '') && /^\d+\.\d+\.\d+(-[0-9A-Za-z.-]{1,40})?$/.test(m?.version ?? '') && /^[0-9a-f]{12}$/.test(m?.file ?? ''));
  return ok ? list.map(({ id, version, file }) => ({ id, version, file })) : null;
}

// Its packages, in its order.
function choose(list, catalogue = CATALOGUE) {
  const all = packages(catalogue);
  return list.map(({ id, version, file }) => all.find((p) => p.id === id && fileOf(p) === file) ?? refuse(`the server plays with ${id} ${version}, which this launcher does not know yet`, 'unknown_mod'));
}

// What a server's keeper asks for, by the names in the catalogue (a mod, or one package of it) → the whole list in load order, with what each needs.
function plan(names, catalogue = CATALOGUE) {
  const all = packages(catalogue), wanted = new Set();
  const add = (p) => { if (!wanted.has(p.id)) { wanted.add(p.id); for (const n of p.needs ?? []) add(all.find((x) => x.id === n) ?? refuse(`${p.id} needs ${n}, which is not in the catalogue`)); } };
  for (const name of names) {
    const some = all.filter((p) => p.mod === name || p.id === name);
    if (!some.length) refuse(catalogue.mods.some((m) => m.id === name) ? `${name} has nothing to install (mods/catalogue.json says why)` : `there is no mod ${name} in the catalogue`);
    some.forEach(add);
  }
  const rank = (p) => { const i = catalogue.order.indexOf(p.id); return i < 0 ? refuse(`${p.id} has no place in the catalogue's load order`) : i; };
  return all.filter((p) => wanted.has(p.id)).sort((a, b) => rank(a) - rank(b)).map((p) => ({ id: p.id, version: p.version, file: fileOf(p) }));
}

// What Meitou reads of an install outside its mods (MeitouClient: data and locale are folders; the others, files beside them).
const LINKED = ['data', 'locale'], COPIED = ['resources.cfg', 'settings.cfg', 'steam_api64.dll'];
const NOTE = `The Art Of War client made this folder to show the game a Kenshi with the mods of the server you play on. "mods" holds them, as their creators\r
published them (who they are: the client's Mods page). "data" and "locale" are links to your own Kenshi: what is changed or deleted inside\r
them is changed or deleted in your Kenshi, so leave them alone. The client's uninstaller takes all of this away, and of the links only the links.\r
`;

function link(target, at, os) {
  let there = null; try { there = fs.lstatSync(at); } catch { /* not yet */ }
  if (there) {
    if (!there.isSymbolicLink()) refuse(`${at} is not the link the client made: move it away`);
    if (path.resolve(path.dirname(at), fs.readlinkSync(at)).replace(/[\\/]+$/, '') === path.resolve(target)) return;
    fs.unlinkSync(at); // the link, never what it leads to
  }
  try { fs.symlinkSync(path.resolve(target), at, os === 'win32' ? 'junction' : 'dir'); } catch (e) { refuse(`${at} could not be made a link to ${target}: ${e.message}`); } // a junction needs no administrator
}

// A folder Meitou takes for a Kenshi install.
function view(dir, kenshi, os = process.platform) {
  if (!fs.existsSync(path.join(kenshi, 'data', 'gamedata.base'))) refuse(`${kenshi} is not a Kenshi folder`, 'no_kenshi');
  fs.mkdirSync(path.join(dir, 'mods'), { recursive: true });
  for (const name of LINKED) if (fs.existsSync(path.join(kenshi, name))) link(path.join(kenshi, name), path.join(dir, name), os);
  for (const name of COPIED) {
    const from = path.join(kenshi, name), to = path.join(dir, name);
    if (!fs.existsSync(from)) { fs.rmSync(to, { force: true }); continue; }
    if (!fs.existsSync(to) || !fs.readFileSync(from).equals(fs.readFileSync(to))) fs.copyFileSync(from, to);
  }
  fs.writeFileSync(path.join(dir, 'READ ME.txt'), NOTE);
  return dir;
}

// How many files a folder has and how long they are together: enough to see that one is missing, cut short or added, without reading them.
function measure(dir) {
  let files = 0, bytes = 0;
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const at = path.join(dir, e.name);
    if (e.isDirectory()) { const m = measure(at); files += m.files; bytes += m.bytes; } else if (e.isFile()) { files++; bytes += fs.statSync(at).size; } else refuse(`${at} is neither a file nor a folder`);
  }
  return { files, bytes };
}

// The mod's own folder inside an unpacked download: <folder>/<folder>.mod, a level or two down.
function find(dir, folder, depth = 3) {
  if (path.basename(dir) === folder && fs.existsSync(path.join(dir, `${folder}.mod`))) return dir;
  if (depth === 0) return null;
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) { const at = e.isDirectory() ? find(path.join(dir, e.name), folder, depth - 1) : null; if (at) return at; }
  return null;
}

class Mods extends EventEmitter {
  // dir: the folder the game is shown. download({ url, size, sha256, file, onProgress }) refuses anything but that file; unzip(file, dir) anything that
  // would land outside dir.
  constructor({ dir, download, unzip, catalogue = CATALOGUE, os = process.platform }) {
    super(); Object.assign(this, { dir, download, unzip, catalogue, os }); this.progress = null; this.problem = null; this.running = null;
  }

  get #file() { return path.join(this.dir, 'mods.json'); }
  #read() { try { return JSON.parse(fs.readFileSync(this.#file, 'utf8')); } catch { return {}; } }
  #write(there) { fs.writeFileSync(`${this.#file}.tmp`, JSON.stringify(there, null, 2)); fs.renameSync(`${this.#file}.tmp`, this.#file); }
  #emit() { this.emit('state', this.state()); }

  has(p, there = this.#read()) {
    const r = there[p.folder]; if (r?.sha256 !== p.sha256) return false;
    try { const m = measure(path.join(this.dir, 'mods', p.folder)); return m.files === r.files && m.bytes === r.bytes; } catch { return false; }
  }
  missing(list) { const there = this.#read(); return choose(list, this.catalogue).filter((p) => !this.has(p, there)); }
  state() { return { progress: this.progress, problem: this.problem, installed: Object.values(this.#read()).map(({ id, version }) => ({ id, version })) }; }

  // The folder to show the game and its load order, with every mod of the list in place: { kenshi, modsCfg }.
  ready(list, { kenshi }) {
    this.running = (this.running ?? Promise.resolve()).catch(() => {}).then(() => this.#ready(list, kenshi));
    return this.running;
  }
  async #ready(list, kenshi) {
    this.problem = null;
    try {
      const wanted = choose(list, this.catalogue); view(this.dir, kenshi, this.os);
      const gone = this.missing(list), total = gone.reduce((n, p) => n + p.size, 0); let before = 0;
      for (const [i, p] of gone.entries()) {
        this.progress = { name: this.catalogue.mods.find((m) => m.id === p.mod).name, n: i + 1, of: gone.length, done: before, total }; this.#emit();
        await this.#install(p, (done) => { this.progress = { ...this.progress, done: before + done }; this.#emit(); }); before += p.size;
      }
      const there = this.#read(), keep = new Set(wanted.map((p) => p.folder)); // what no server's list asks for any more is taken away
      for (const name of fs.readdirSync(path.join(this.dir, 'mods'))) if (!keep.has(name)) { remove(path.join(this.dir, 'mods', name)); delete there[name]; }
      this.#write(there);
      const modsCfg = path.join(this.dir, 'mods.cfg'); fs.writeFileSync(modsCfg, wanted.map((p) => `${p.folder}.mod\r\n`).join(''));
      return { kenshi: this.dir, modsCfg };
    } catch (e) { this.problem = e.message; throw e; } finally { this.progress = null; this.#emit(); }
  }

  async #install(p, onProgress) {
    const work = path.join(this.dir, '.work'), zip = path.join(work, 'package.zip'), out = path.join(work, 'out');
    remove(work); fs.mkdirSync(out, { recursive: true });
    try {
      await this.download({ url: p.url, size: p.size, sha256: p.sha256, file: zip, onProgress });
      await this.unzip(zip, out);
      const from = find(out, p.folder) ?? refuse(`${p.url.split('/').pop()} has no ${p.folder}/${p.folder}.mod`), size = measure(from), to = path.join(this.dir, 'mods', p.folder);
      const there = this.#read(); delete there[p.folder]; this.#write(there); // until it is whole again, it is not there
      remove(to); await move(from, to);
      there[p.folder] = { id: p.id, version: p.version, sha256: p.sha256, ...size }; this.#write(there);
    } catch (e) { refuse(`${p.id} ${p.version} could not be installed: ${e.message}`, 'mod'); } finally { remove(work); }
  }
}

module.exports = { Mods, CATALOGUE, accept, choose, plan, packages, view };
