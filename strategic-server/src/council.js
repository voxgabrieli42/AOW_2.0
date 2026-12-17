// The war council: a beta's stand-in for the field (COUNCIL=1). Only those in the game may command and stand at a war table, but while no game
// server is connected there is no field to be in; then a player with the client open counts as present. It closes by itself as soon as a game
// server connects, and opens again when none is left.
import crypto from 'node:crypto';
import { Inside } from './inside.js';

const uidOf = (token) => `council:${crypto.createHash('sha256').update(`council ${token}`).digest('hex').slice(0, 32)}`;

export class Council {
  constructor({ bridge, getWorld, now = Date.now, awayAfter = 90000, most = 64 }) { // awayAfter: the client asks every 30 s at most
    Object.assign(this, { bridge, getWorld, now, awayAfter, most }); this.room = new Inside(bridge, 'council'); this.seen = new Map(); // uid → { name, t }
  }

  get isOpen() { return ![...this.bridge.sessions].some((s) => s.authed && s !== this.room.session); }

  // A request with the player's key: they are here. own: the account that is theirs already, if any. Gives the uid they are present under, or null.
  visit(name, token, own) {
    if (!this.isOpen && this.room.open) this.tick(); // a game server has just connected: nobody is in both places
    if (!name || !this.isOpen) return null;
    const uid = own?.uid ?? uidOf(token), known = this.seen.get(uid);
    if (!known && this.seen.size >= this.most) return null;
    this.seen.set(uid, { name, t: this.now() });
    if (known?.name !== name || !this.room.open) this.#tell();
    return uid;
  }

  tick() {
    const t = this.now(); let gone = [];
    if (!this.isOpen) { gone = [...this.seen.keys()]; this.seen.clear(); if (this.room.open) this.room.close(); }
    else {
      for (const [uid, s] of this.seen) if (t - s.t >= this.awayAfter) { this.seen.delete(uid); gone.push(uid); }
      if (this.seen.size || this.room.open) this.#tell();
    }
    const accounts = this.getWorld().accounts; // who only looked in leaves nothing behind
    for (const uid of gone) { const a = accounts?.get(uid); if (a && uid.startsWith('council:') && !a.online && !a.key && a.faction == null && !a.characters?.length) accounts.delete(uid); }
  }

  #tell() { this.room.set([...this.seen].map(([uid, s]) => ({ uid, name: s.name }))); }
}
