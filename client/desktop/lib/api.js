'use strict';
// The Art of War map API (strategic-server/src/mapapi.js, docs/BATTLEMAP.md): the public map and the player's own requests.
// Every call that is the player's carries their key as Authorization: Bearer <64 hex>.

class ApiError extends Error {
  constructor(status, code, message) { super(message); this.status = status; this.code = code; }
}

class AowApi {
  constructor({ server, name, key, fetchImpl = fetch, timeout = 10000 }) {
    Object.assign(this, { base: `http://${server}`, name, key, fetchImpl, timeout });
  }

  async #call(method, path, body) {
    const headers = { accept: 'application/json', 'user-agent': 'art-of-war-client' };
    if (this.key) headers.authorization = `Bearer ${this.key}`;
    if (body !== undefined) headers['content-type'] = 'application/json';
    let res;
    try {
      res = await this.fetchImpl(this.base + path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body), signal: AbortSignal.timeout(this.timeout) });
    } catch (e) {
      throw new ApiError(0, 'unreachable', `the Art of War server at ${this.base.slice(7)} does not answer (${e.cause?.code ?? e.name})`);
    }
    let data = null; try { data = await res.json(); } catch { /* not JSON */ }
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
  edit(army, edit) { return this.#call('POST', '/v1/table', { name: this.name, army, edit }); }
}

module.exports = { AowApi, ApiError };
