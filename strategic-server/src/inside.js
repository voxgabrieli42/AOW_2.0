// A game server that lives in this process: it says to the bridge what one at the other end of a socket would (docs/platform/BRIDGE.md), so its
// players go through the same rules. Whoever uses it tells the whole list of those present, and it works out who came and who left.
import { PROTOCOL, proofFor } from './bridge.js';

export class Inside {
  constructor(bridge, id) { this.bridge = bridge; this.id = id; this.session = null; this.here = new Map(); } // here: uid → name

  get open() { return !!this.session && this.bridge.sessions.has(this.session); }

  // players: [{ uid, name, x?, z? }]
  set(players) {
    if (!this.open && !this.#connect()) return false;
    const now = new Map(players.map((p) => [p.uid, p]));
    for (const uid of [...this.here.keys()]) if (!now.has(uid)) { this.#say({ t: 'player_leave', uid }); this.here.delete(uid); }
    for (const p of now.values()) if (this.here.get(p.uid) !== p.name) { this.#say({ t: 'player_join', ...p }); this.here.set(p.uid, p.name); }
    const placed = players.filter((p) => Number.isFinite(p.x) && Number.isFinite(p.z)).map(({ uid, x, z }) => ({ uid, x, z }));
    if (placed.length) this.#say({ t: 'positions', list: placed.slice(0, 200) }); else this.#say({ t: 'ping' }); // either keeps the session alive
    return true;
  }

  close() { if (this.open) this.bridge.disconnect(this.session); this.session = null; this.here.clear(); }

  #connect() {
    this.here.clear(); this.refused = null;
    const s = this.bridge.connect({ send: (m) => { if (m.t === 'error') this.refused = m; }, close: () => {} }, `inside:${this.id}`);
    if (!s) return false;
    this.bridge.receive(s, { t: 'auth', v: PROTOCOL, id: this.id, proof: proofFor(this.bridge.key, s.nonce, this.id) });
    this.session = s.authed ? s : null; return !!this.session;
  }
  #say(m) { this.bridge.receive(this.session, m); }
}
