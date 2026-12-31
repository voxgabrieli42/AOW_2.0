// The broadcast server: the stage (the picture that is filmed), the controller's page, and what both need.
// It reads the war map from the map API on this machine and passes on only what the public may see: no players, no orders.
// The one thing that can be changed from outside is how the picture looks (the state), and only with the control token.
// Usage: PORT=4046 MAP=http://127.0.0.1:4043 node server.mjs     (the controller: http://127.0.0.1:4046/control)
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { DEFAULT_STATE, applyPatch } from './public/shared/state.js';
import { createTimeline } from './public/shared/timeline.js';
import { createDirector } from './public/shared/director.js';

const here = path.dirname(fileURLToPath(import.meta.url)), pub = path.join(here, 'public');
const SAFE = { 'x-content-type-options': 'nosniff', 'referrer-policy': 'no-referrer', 'x-frame-options': 'DENY', 'content-security-policy': "default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'" };
const FILES = new Map([['/', ['stage.html', 'text/html; charset=utf-8']], ['/control', ['control.html', 'text/html; charset=utf-8']], ['/stage.js', ['stage.js', 'text/javascript; charset=utf-8']], ['/control.js', ['control.js', 'text/javascript; charset=utf-8']], ['/style.css', ['style.css', 'text/css; charset=utf-8']]]);
for (const f of fs.readdirSync(path.join(pub, 'shared'))) if (f.endsWith('.js')) FILES.set(`/shared/${f}`, [path.join('shared', f), 'text/javascript; charset=utf-8']);
const MAX_BODY = 16 * 1024, WAIT_MS = 25000;

// What the public sees of the map: what the API shows to anyone, with players only as numbers (as the public map does).
const publicMap = (m) => ({ ...m, events: (m.events ?? []).slice(0, 40), players: undefined, playersOnline: (m.players ?? []).filter((p) => p.online).length, playersTotal: (m.players ?? []).length });
const same = (a, b) => crypto.timingSafeEqual(crypto.createHash('sha256').update(String(a)).digest(), crypto.createHash('sha256').update(String(b)).digest());

// The control token: from the environment, or made once and kept in the data folder for the owner to read.
export function controlToken(dataDir, env = process.env) {
  if (env.BROADCAST_CONTROL_TOKEN?.trim()) return env.BROADCAST_CONTROL_TOKEN.trim();
  const file = path.join(dataDir, 'control-token');
  try { const t = fs.readFileSync(file, 'utf8').trim(); if (t.length >= 16) return t; } catch { /* not made yet */ }
  const t = crypto.randomBytes(24).toString('hex');
  fs.mkdirSync(dataDir, { recursive: true }); fs.writeFileSync(file, t + '\n', { mode: 0o600 });
  return t;
}

export function createBroadcastServer({ map, token, dataDir, pollMs = 2500, tickMs = 250 }) {
  fs.mkdirSync(dataDir, { recursive: true });
  const stateFile = path.join(dataDir, 'state.json'), statusFile = path.join(dataDir, 'stream-status.json');
  let state = DEFAULT_STATE;
  try { state = applyPatch(DEFAULT_STATE, JSON.parse(fs.readFileSync(stateFile, 'utf8'))); } catch { /* none yet, or broken: the usual picture */ }
  state = { ...state, rev: Date.now() }; // numbers never used by an earlier run, so a stage cannot take old for new
  const waiting = new Set(); // stages waiting to hear of a change
  const cache = new Map();   // path -> { at, status, body }

  async function upstream(p, shape) {
    const hit = cache.get(p); if (hit && Date.now() - hit.at < 2000) return hit;
    try {
      const r = await fetch(map + p, { signal: AbortSignal.timeout(8000) }), text = await r.text();
      const out = { at: Date.now(), status: r.ok ? 200 : 502, body: r.ok ? JSON.stringify(shape(JSON.parse(text))) : JSON.stringify({ error: 'the war server answered ' + r.status }) };
      cache.set(p, out); return out;
    } catch { return { at: Date.now(), status: 502, body: JSON.stringify({ error: 'the war server is not answering' }) }; }
  }
  function body(req) {
    return new Promise((ok) => { let size = 0; const parts = []; req.on('data', (c) => { size += c.length; if (size <= MAX_BODY) parts.push(c); else if (size > 64 * MAX_BODY) req.destroy(); }); req.on('end', () => ok(size > MAX_BODY ? null : Buffer.concat(parts).toString('utf8'))); req.on('error', () => ok(null)); });
  }
  // The one director. The server reads the map itself and decides which shot is on air; every stage (the page, the
  // controller's preview, each stream) is told its key and shows the same thing.
  const timeline = createTimeline(), director = createDirector(), clock = () => Number(process.hrtime.bigint()) / 1e9;
  let air = { key: null, n: 0 };
  const wake = () => { for (const w of [...waiting]) w(); };
  function direct() {
    const frame = timeline.at(timeline.playhead(clock(), state.delaySeconds));
    const key = frame ? director.pick({ ...frame.doc, assets: [...frame.armies, ...frame.others] }, clock(), state).key : null;
    if (key !== air.key) { air = { key, n: air.n + 1 }; wake(); }
  }
  async function read() {
    const r = await upstream('/v1/map?events=40', publicMap);
    if (r.status === 200) { timeline.push(JSON.parse(r.body), clock(), timeline.step() + state.delaySeconds + 5); direct(); }
  }
  function change(patch) {
    const next = applyPatch(state, patch); if (next === state) return;
    if (next.cuts !== state.cuts) director.next();
    state = next;
    try { fs.writeFileSync(stateFile + '.tmp', JSON.stringify(state)); fs.renameSync(stateFile + '.tmp', stateFile); } catch (e) { console.error('broadcast: the state was not saved:', e.message); }
    direct(); wake();
  }

  async function answer(req, res) {
    const send = (code, type, text, more = {}) => { res.writeHead(code, { 'content-type': type, 'cache-control': 'no-store', ...SAFE, ...more }); res.end(req.method === 'HEAD' ? undefined : text); };
    const json = (code, value) => send(code, 'application/json', JSON.stringify(value));
    let url; try { url = new URL(req.url, 'http://x'); } catch { return send(400, 'text/plain', 'bad address'); }
    const reading = req.method === 'GET' || req.method === 'HEAD', p = url.pathname;
    const allowed = () => { const m = /^Bearer (.+)$/.exec(req.headers.authorization ?? ''); return Boolean(m) && same(m[1], token); };

    if (p === '/api/state' && req.method === 'POST') {
      if (!allowed()) return json(401, { error: 'the control token is missing or wrong' });
      const text = await body(req); if (text == null) return json(413, { error: 'too long' });
      let patch; try { patch = JSON.parse(text); } catch { return json(400, { error: 'not JSON' }); }
      change(patch); return json(200, { ...state, air });
    }
    if (!reading) return send(405, 'text/plain', 'only reading', { allow: p === '/api/state' ? 'GET, HEAD, POST' : 'GET, HEAD' });

    const f = FILES.get(p); if (f) return send(200, f[1], fs.readFileSync(path.join(pub, f[0])));
    if (p === '/api/map') { const r = await upstream('/v1/map?events=40', publicMap); return send(r.status, 'application/json', r.body); }
    if (p === '/api/season') { const r = await upstream('/v1/season', (s) => s); return send(r.status, 'application/json', r.body); }
    if (p === '/api/state') {
      const q = url.searchParams, fresh = () => Number(q.get('rev')) === state.rev && (!q.has('air') || Number(q.get('air')) === air.n);
      if (!fresh()) return json(200, { ...state, air });
      return new Promise((done) => { // the stage has the latest: answer when the picture or the shot on air changes, or after a while
        const tell = () => { clearTimeout(timer); waiting.delete(tell); if (!res.writableEnded) json(200, { ...state, air }); done(); };
        const timer = setTimeout(tell, WAIT_MS); waiting.add(tell); res.on('close', () => { clearTimeout(timer); waiting.delete(tell); done(); });
      });
    }
    if (p === '/api/status') {
      if (!allowed()) return json(401, { error: 'the control token is missing or wrong' });
      try { if (Date.now() - fs.statSync(statusFile).mtimeMs < 20000) return send(200, 'application/json', fs.readFileSync(statusFile)); } catch { /* no stream has run */ }
      return json(200, {});
    }
    send(404, 'text/plain', 'not here');
  }

  // A rejected promise here would end the process, and with it the broadcast: every failure becomes a 500.
  const timers = [setInterval(() => read().catch(() => {}), pollMs), setInterval(direct, tickMs)];
  for (const t of timers) t.unref();
  read().catch(() => {});
  const server = http.createServer((req, res) => answer(req, res).catch((e) => {
    console.error('broadcast:', e?.message ?? e);
    if (!res.headersSent) { res.writeHead(500, { 'content-type': 'text/plain', ...SAFE }); res.end('something broke'); } else res.destroy();
  }));
  server.on('close', () => { for (const t of timers) clearInterval(t); });
  return server;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const PORT = Number(process.env.PORT || 4046), HOST = process.env.HOST || '127.0.0.1', MAP = process.env.MAP || 'http://127.0.0.1:4043';
  const dataDir = process.env.BROADCAST_DATA || path.join(here, 'data');
  createBroadcastServer({ map: MAP, token: controlToken(dataDir), dataDir }).listen(PORT, HOST, () => {
    console.log(`broadcast stage on http://${HOST}:${PORT}/ (reads ${MAP}); controller on /control, its token is in ${path.join(dataDir, 'control-token')} or BROADCAST_CONTROL_TOKEN`);
  });
}
