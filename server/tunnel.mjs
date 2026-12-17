#!/usr/bin/env node
// Makes the door (gate.mjs) reachable from anywhere without opening a port: cloudflared dials out and gives an https address. The address is a new
// one each time cloudflared starts, so once it answers from outside it is written down (data/server.json) and, when AOW_PUBLISH names a GitHub
// repository, published on its `beta-server` release, where every player's client looks (client/desktop/lib/server.js).
import dns from 'node:dns/promises';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn, spawnSync } from 'node:child_process';
import { BETA, FILES, PORTS, isMain, sleep, writeJson } from './config.mjs';
import { modsOf } from './mods.mjs';

const URL_LINE = /https:\/\/[a-z0-9]+(?:-[a-z0-9]+)+\.trycloudflare\.com/;

export const addressOf = (url, beta = BETA) => ({ v: 1, id: beta.id, name: beta.name, meitou: beta.meitou, mods: modsOf(beta), map: url, game: `${url.replace(/^http/, 'ws')}/play`, at: new Date().toISOString() });

// Whether the name exists yet, asked of the domain's own name servers: any other that is asked too early remembers for a minute that there is no such
// name (measured: ready after 110 s, and after 53 s this way). Where they cannot be asked, Cloudflare's resolver.
let nameServers = null;
async function resolves(url, fetchImpl = fetch) {
  try {
    if (!nameServers) { const at = (await Promise.all((await dns.resolveNs('trycloudflare.com')).map((n) => dns.resolve4(n)))).flat(), r = new dns.Resolver({ timeout: 3000, tries: 1 }); r.setServers(at.slice(0, 3)); nameServers = r; }
    return (await nameServers.resolve4(new URL(url).hostname)).length > 0;
  } catch (e) { if (nameServers && ['ENOTFOUND', 'ENODATA'].includes(e.code)) return false; }
  try { const r = await fetchImpl(`https://1.1.1.1/dns-query?name=${new URL(url).hostname}&type=A`, { headers: { accept: 'application/dns-json' }, signal: AbortSignal.timeout(5000) }); return ((await r.json()).Answer ?? []).length > 0; } catch { return false; }
}
async function answers(url, fetchImpl = fetch) {
  try { const r = await fetchImpl(`${url}/server.json`, { signal: AbortSignal.timeout(10000) }); return r.ok && (await r.json()).id === BETA.id; } catch { return false; }
}

// The address goes to a release of its own, marked as a pre-release so that it is never "the latest": gh is this user's, signed in.
export function publish(repository, file, { tag = 'beta-server', run = (args) => spawnSync('gh', args, { encoding: 'utf8', timeout: 60000 }) } = {}) {
  const there = run(['release', 'view', tag, '--repo', repository, '--json', 'tagName']).status === 0;
  const r = there ? run(['release', 'upload', tag, file, '--clobber', '--repo', repository])
    : run(['release', 'create', tag, file, '--repo', repository, '--prerelease', '--title', 'Beta server', '--notes', 'Where the Art Of War client finds the beta server. The server writes `server.json` by itself whenever its address changes; there is nothing to download here.']);
  if (r.status !== 0) throw new Error(`gh: ${r.error?.message ?? (r.stderr || r.stdout || `code ${r.status}`).trim().split('\n')[0]}`);
}

export class Tunnel {
  constructor({ bin = cloudflared(), gate = PORTS.gate, metrics = PORTS.metrics, repository = process.env.AOW_PUBLISH || null, file = FILES.address, log = console.log, checks = { resolves, answers }, send = publish, every = 60000, patience = 5 } = {}) {
    Object.assign(this, { bin, gate, metrics, repository, file, log, checks, send, every, patience }); this.child = null; this.leaving = false; this.unpublished = null;
  }

  async run() {
    let wait = 5000;
    while (!this.leaving) {
      const lasted = await this.#once().catch((e) => { this.log(`tunnel: ${e.message}`); return 0; }); if (this.leaving) break;
      wait = lasted > 10 * 60000 ? 5000 : Math.min(wait * 2, 2 * 60000); this.log(`tunnel: again in ${wait / 1000} s`); await this.#nap(wait);
    }
  }
  stop() { this.leaving = true; this.child?.kill('SIGTERM'); }

  async #once() {
    const started = Date.now(), child = this.child = spawn(this.bin, ['tunnel', '--no-autoupdate', '--metrics', `127.0.0.1:${this.metrics}`, '--url', `http://127.0.0.1:${this.gate}`], { stdio: ['ignore', 'pipe', 'pipe'] });
    let url = null, over = false, last = ''; const ended = new Promise((r) => { child.once('error', (e) => { last = e.message; over = true; r(); }); child.once('exit', () => { over = true; r(); }); });
    const read = (d) => { last = String(d).trim().split('\n').pop().slice(0, 200) || last; url ??= URL_LINE.exec(String(d))?.[0] ?? null; }; child.stdout.on('data', read); child.stderr.on('data', read);
    const until = async (what, test, seconds) => { for (let i = 0; i < seconds && !over && !this.leaving; i++) { if (await test()) return true; await Promise.race([ended, sleep(1000)]); } if (!over && !this.leaving) this.log(`tunnel: ${what} in ${seconds} s`); return false; };
    try {
      if (!(await until('no address', () => url, 60)) || !(await until(`${url} has no name yet`, () => this.checks.resolves(url), 120)) || !(await until(`${url} does not answer`, () => this.checks.answers(url), 120))) throw new Error(last || 'cloudflared ended');
      writeJson(this.file, addressOf(url)); this.log(`the beta server is at ${url}`); this.unpublished = this.repository; this.#publish();
      for (let missed = 0; !over && !this.leaving;) {
        await Promise.race([ended, this.#nap(this.every)]); if (over || this.leaving) break;
        this.#publish();
        missed = (await this.checks.answers(url)) ? 0 : missed + 1;
        if (missed >= this.patience) { this.log(`tunnel: ${url} has not answered ${missed} times: a new one is made`); break; }
      }
    } finally { child.kill('SIGTERM'); await ended; this.child = null; }
    return Date.now() - started;
  }

  #publish() { // tried again every minute until it works: the players keep the last address meanwhile
    if (!this.unpublished) return;
    try { this.send(this.repository, this.file); this.unpublished = null; this.log(`published on ${this.repository}`); } catch (e) { this.log(`not published yet: ${e.message}`); }
  }
  async #nap(ms) { for (let t = 0; t < ms && !this.leaving; t += 250) await sleep(Math.min(250, ms)); }
}

export function cloudflared(env = process.env) {
  if (env.CLOUDFLARED) return env.CLOUDFLARED;
  const own = path.join(os.homedir(), '.local', 'bin', 'cloudflared'); return fs.existsSync(own) ? own : 'cloudflared';
}

if (isMain(import.meta.url)) {
  const t = new Tunnel(); for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => t.stop());
  t.run().then(() => process.exit(0));
}
