'use strict';
// Which Art of War server the client plays on. Settings may name one; otherwise it is the beta server, whose address the server itself publishes on
// this repository's `beta-server` release (server/tunnel.mjs): it changes whenever its tunnel starts again, so it is asked for at start, now and then,
// and whenever the last one stops answering. The last known address is kept for when GitHub cannot be reached.
const fs = require('node:fs');
const { accept: acceptMods } = require('./mods');
const { writeJson } = require('./settings');

const WHERE = 'https://github.com/voxgabrieli42/AOW_2.0/releases/download/beta-server/server.json';
const NOT_YET = 'the beta server has not been announced yet';

// Only what a server may say of itself, over an encrypted link; a plain one only to this computer (tests). mods: null when it says something this
// client cannot read.
function accept(j) {
  const link = (v, secure, plain) => { try { const u = new URL(v); return u.protocol === secure || (u.protocol === plain && ['127.0.0.1', 'localhost'].includes(u.hostname)) ? v.replace(/\/+$/, '') : null; } catch { return null; } };
  const map = link(j?.map, 'https:', 'http:'), game = link(j?.game, 'wss:', 'ws:');
  if (!map || !game || !/^[a-z0-9-]{1,32}$/.test(j.id ?? '')) return null;
  return { id: j.id, name: typeof j.name === 'string' ? j.name.slice(0, 60) : j.id, map, game, meitou: /^\d+\.\d+\.\d+(-[0-9A-Za-z.-]{1,40})?$/.test(j.meitou ?? '') ? j.meitou : null, mods: acceptMods(j.mods), own: false };
}

class Finder {
  constructor({ file, getSettings, fetchImpl = fetch, where = process.env.AOW_SERVER_URL || WHERE, now = Date.now, pause = 15000 }) {
    Object.assign(this, { file, getSettings, fetchImpl, where, now, pause }); this.problem = null; this.asked = -Infinity; this.looking = null;
    this.known = null; try { this.known = accept(JSON.parse(fs.readFileSync(file, 'utf8'))); } catch { /* the first start */ }
  }

  // { id, name, map, game, meitou, mods, own } or null while no server is known. id: what the player's key is kept under, the same whatever the address.
  current() {
    const { server, game } = this.getSettings(); if (!server) return this.known;
    return { id: null, name: server, map: /^https?:\/\//.test(server) ? server.replace(/\/+$/, '') : `http://${server}`, game: game || null, meitou: null, mods: [], own: true };
  }
  get keyName() { const s = this.current(); return s?.own ? this.getSettings().server.replace(/^https?:\/\//, '').replace(/\/$/, '') : s?.id ?? null; }

  // Asks where the beta server is now; not more often than every 15 seconds unless told to.
  async look({ now = false } = {}) {
    if (this.getSettings().server) return this.current();
    if (!this.looking && !now && this.now() - this.asked < this.pause) return this.current();
    if (!this.looking) { this.asked = this.now(); this.looking = this.#ask().finally(() => { this.looking = null; }); } // whoever asks meanwhile waits for the same answer
    await this.looking; return this.current();
  }
  async #ask() {
    try {
      const r = await this.fetchImpl(this.where, { headers: { 'user-agent': 'art-of-war-client' }, redirect: 'follow', signal: AbortSignal.timeout(10000) });
      if (r.status === 404) { this.problem = NOT_YET; return; }
      if (!r.ok) throw new Error(`GitHub answered ${r.status}`);
      const s = accept(await r.json()); if (!s) throw new Error('GitHub gave no usable address');
      this.problem = null; if (JSON.stringify(s) !== JSON.stringify(this.known)) { this.known = s; writeJson(this.file, s); }
    } catch (e) { this.problem = `could not ask where the beta server is (${e.cause?.code ?? e.message})`; }
  }

  // What the server says of its game server now: { up, state, players, most }, or null when it does not answer (or is the player's own, which says nothing).
  async field() {
    const s = this.current(); if (!s || s.own) return null;
    try {
      const r = await this.fetchImpl(`${s.map}/server.json`, { headers: { 'user-agent': 'art-of-war-client' }, signal: AbortSignal.timeout(8000) }); if (!r.ok) return null;
      const j = await r.json(); if (j.id !== s.id) return null;
      const now = accept({ ...s, meitou: j.meitou, mods: j.mods }); if (now?.meitou) this.known = { ...this.known, meitou: now.meitou, mods: now.mods }; // it may have just moved to another Meitou or other mods
      return { up: !!j.game?.up, state: String(j.game?.state ?? 'down').slice(0, 60), players: Number(j.game?.players) || 0, most: Number(j.game?.most) || 0 };
    } catch { return null; }
  }
}

module.exports = { Finder, accept, WHERE, NOT_YET };
