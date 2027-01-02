'use strict';
// The Art of War map API (strategic-server/src/mapapi.js, docs/platform/BATTLEMAP.md): the public map and the player's own requests.
// Every call that is the player's carries their key as Authorization: Bearer <64 hex>.

class ApiError extends Error {
  constructor(status, code, message) { super(message); this.status = status; this.code = code; }
}

class AowApi {
  // server: host:port, or a whole address (https://…). called: what to call it when it does not answer
  constructor({ server, called, name, key, fetchImpl = fetch, timeout = 10000 }) {
    const base = /^https?:\/\//.test(server) ? server.replace(/\/+$/, '') : `http://${server}`;
    Object.assign(this, { base, called: called ?? `the Art of War server at ${base.replace(/^https?:\/\//, '')}`, name, key, fetchImpl, timeout });
  }

  async #call(method, path, body) {
    const headers = { accept: 'application/json', 'user-agent': 'art-of-war-client' };
    if (this.key) headers.authorization = `Bearer ${this.key}`;
    if (body !== undefined) headers['content-type'] = 'application/json';
    let res;
    try {
      res = await this.fetchImpl(this.base + path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body), signal: AbortSignal.timeout(this.timeout) });
    } catch (e) {
      throw new ApiError(0, 'unreachable', `${this.called} does not answer (${e.cause?.code ?? e.name})`);
    }
    let data = null; try { data = await res.json(); } catch { /* not JSON */ }
    if (!res.ok && !data && res.status >= 500) throw new ApiError(res.status, 'unreachable', `${this.called} does not answer (${res.status})`); // a tunnel without its server behind it
    if (!res.ok) throw new ApiError(res.status, data?.code ?? null, data?.error ?? `the server answered ${res.status}`);
    return data;
  }

  #who(extra = {}) { return new URLSearchParams({ name: this.name, ...extra }).toString(); }

  map() { return this.#call('GET', '/v1/map'); }
  season() { return this.#call('GET', '/v1/season'); }
  me() { return this.#call('GET', `/v1/me?${this.#who()}`); }
  play({ character = null, newName, faction }) { return this.#call('POST', '/v1/play', { name: this.name, character, newName, faction }); } // who they are in the war
  tables() { return this.#call('GET', `/v1/table?${this.#who()}`); }
  table(army) { return this.#call('GET', `/v1/table?${this.#who({ army: String(army) })}`); }
  realm() { return this.#call('GET', `/v1/realm?${this.#who()}`); } // their nation as their rank may see it, its battles too
  order(order) { return this.#call('POST', '/v1/order', { name: this.name, order }); } // { order: { ok, reason } }
  edit(army, edit) { return this.#call('POST', '/v1/table', { name: this.name, army, edit }); }
}

module.exports = { AowApi, ApiError };
