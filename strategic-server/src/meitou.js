// Who plays on a Meitou server that does not run our mod: its remote console says (players --json), every few seconds. A beta server runs without
// mods, because Meitou refuses every player whose mods are not the server's. Each player is known by the identity their game's key proves.
import { Inside } from './inside.js';

const isUid = (v) => typeof v === 'string' && /^[A-Za-z0-9_.:-]{1,64}$/.test(v);

export class MeitouWatch {
  // leaveAfter: a player who drops out for a moment has not left; lostAfter: a server silent that long is gone, and nobody is on it
  constructor({ bridge, rcon, id = 'meitou-rcon', every = 3000, leaveAfter = 10000, lostAfter = 15000, now = Date.now, log = console.log }) {
    Object.assign(this, { rcon, every, leaveAfter, lostAfter, now, log }); this.game = new Inside(bridge, id); this.seen = new Map(); this.heard = null; this.timer = null; this.trouble = null;
  }

  get up() { return this.game.open; }

  async look() {
    let list;
    try {
      const text = await this.rcon.command('players --json'); list = JSON.parse(text);
      if (!Array.isArray(list)) throw new Error('an unexpected answer');
    } catch (e) {
      if (this.trouble !== e.message) { this.trouble = e.message; if (this.up) this.log(`Meitou's console: ${e.message}`); }
      if (this.up && this.now() - this.heard >= this.lostAfter) { this.game.close(); this.seen.clear(); this.log('the game server is gone: nobody is in the field'); }
      return;
    }
    const t = this.heard = this.now(), was = this.up; this.trouble = null;
    for (const p of list) if (p?.connected && !p.host && isUid(p.identity) && typeof p.name === 'string') this.seen.set(p.identity, { name: p.name, t });
    for (const [uid, s] of this.seen) if (t - s.t >= this.leaveAfter) this.seen.delete(uid);
    const ok = this.game.set([...this.seen].map(([uid, s]) => ({ uid, name: s.name })));
    if (ok && !was) this.log('the game server is up: its players are in the field');
  }

  start() {
    const turn = async () => { await this.look(); if (this.timer) { this.timer = setTimeout(turn, this.every); this.timer.unref(); } };
    this.timer ??= setTimeout(turn, 0); return this;
  }
  stop() { clearTimeout(this.timer); this.timer = null; this.rcon.close(); this.game.close(); }
}
