import test from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { createBroadcastServer } from '../server.mjs';
import { world, army, battle } from './fixtures.mjs';
import { listen } from './net.mjs';
import { tmp } from './tmp.mjs';

const TOKEN = 'test-token-0123456789';

// A map API standing in for the strategic server: the same paths, a document with players in it.
async function fakeMap(t, doc) {
  const seen = [];
  const server = http.createServer((req, res) => {
    seen.push(req.url);
    if (req.url.startsWith('/v1/map')) { res.writeHead(200, { 'content-type': 'application/json' }); return res.end(JSON.stringify(doc)); }
    if (req.url === '/v1/season') { res.writeHead(200, { 'content-type': 'application/json' }); return res.end(JSON.stringify({ n: 3, secondsLeft: 86400 })); }
    res.writeHead(404); res.end('not found');
  });
  const url = await listen(server); t.after(() => server.close());
  return { url, seen };
}
async function start(t, more = {}) {
  const doc = world({ assets: [army('army-1', 1, 100, 100)], players: [{ name: 'Gabriel', online: true, x: 1, y: 2 }, { name: 'Ana', online: false }] });
  delete doc.playersOnline; delete doc.playersTotal;
  const map = more.map ?? (await fakeMap(t, doc)).url, dataDir = more.dataDir ?? tmp();
  const server = createBroadcastServer({ map, token: TOKEN, dataDir });
  const url = await listen(server); t.after(() => { server.closeAllConnections?.(); server.close(); });
  return { url, dataDir };
}
const post = (url, body, token) => fetch(`${url}/api/state`, { method: 'POST', headers: { 'content-type': 'application/json', ...(token ? { authorization: `Bearer ${token}` } : {}) }, body: typeof body === 'string' ? body : JSON.stringify(body) });

test('the map goes out without the players, only how many there are', async (t) => {
  const { url } = await start(t);
  const r = await fetch(`${url}/api/map`), text = await r.text(), m = JSON.parse(text);
  assert.equal(r.status, 200);
  assert.equal(text.includes('Gabriel'), false);
  assert.equal(m.players, undefined);
  assert.deepEqual([m.playersOnline, m.playersTotal], [1, 2]);
  assert.equal(m.assets[0].id, 'army-1');
});

test('when the war server is down the map says so, and the broadcast server stays up', async (t) => {
  const { url } = await start(t, { map: 'http://war-server.invalid' });
  const r = await fetch(`${url}/api/map`);
  assert.equal(r.status, 502);
  assert.equal(typeof (await r.json()).error, 'string');
  assert.equal((await fetch(`${url}/api/state`)).status, 200);
});

test('nobody changes the picture without the token', async (t) => {
  const { url } = await start(t);
  assert.equal((await post(url, { mode: 'overview' })).status, 401);
  assert.equal((await post(url, { mode: 'overview' }, 'wrong-token-0123456789')).status, 401);
  assert.equal((await post(url, { mode: 'overview' }, TOKEN.slice(0, -1))).status, 401);
  assert.equal((await (await fetch(`${url}/api/state`)).json()).mode, 'auto');
});

test('with the token the controller changes the picture, and every stage reads the change', async (t) => {
  const { url } = await start(t);
  const r = await post(url, { mode: 'army', target: 'army-1', zoom: 2 }, TOKEN);
  assert.equal(r.status, 200);
  const s = await (await fetch(`${url}/api/state`)).json();
  assert.deepEqual([s.mode, s.target, s.zoom], ['army', 'army-1', 2]);
});

test('a body that is not JSON is refused, and so is one too long to be a change', async (t) => {
  const { url } = await start(t);
  assert.equal((await post(url, '{mode:', TOKEN)).status, 400);
  assert.equal((await post(url, JSON.stringify({ pad: 'x'.repeat(20000) }), TOKEN)).status, 413);
});

test('a stage waiting for a change is answered the moment the controller makes one', async (t) => {
  const { url } = await start(t);
  const before = await (await fetch(`${url}/api/state`)).json();
  let answered = null;
  const waiting = fetch(`${url}/api/state?rev=${before.rev}`).then((r) => r.json()).then((s) => { answered = s; });
  await new Promise((ok) => setTimeout(ok, 150));
  assert.equal(answered, null, 'nothing has changed, so the stage is still waiting');
  await post(url, { mode: 'overview' }, TOKEN);
  await waiting;
  assert.equal(answered.mode, 'overview');
  assert.equal(answered.rev, before.rev + 1);
});

test('a stage that is behind is answered at once', async (t) => {
  const { url } = await start(t);
  const s = await (await fetch(`${url}/api/state?rev=0`)).json();
  assert.equal(s.mode, 'auto');
});

test('the picture set by the controller survives a restart', async (t) => {
  const dataDir = tmp();
  const first = await start(t, { dataDir });
  await post(first.url, { cutSeconds: 30, layers: { ticker: false } }, TOKEN);
  const second = await start(t, { dataDir });
  const s = await (await fetch(`${second.url}/api/state`)).json();
  assert.deepEqual([s.cutSeconds, s.layers.ticker], [30, false]);
});

test('a state file somebody broke does not stop the server: it starts from the usual picture', async (t) => {
  const dataDir = tmp(); fs.writeFileSync(path.join(dataDir, 'state.json'), '{"mode":"explode","zoom":');
  const { url } = await start(t, { dataDir });
  assert.equal((await (await fetch(`${url}/api/state`)).json()).mode, 'auto');
});

test('the pages and their scripts are served, and nothing else from the disk', async (t) => {
  const { url } = await start(t);
  for (const [p, type] of [['/', 'text/html'], ['/control', 'text/html'], ['/stage.js', 'text/javascript'], ['/shared/director.js', 'text/javascript'], ['/style.css', 'text/css']]) {
    const r = await fetch(url + p);
    assert.equal(r.status, 200, p);
    assert.ok(r.headers.get('content-type').startsWith(type), `${p}: ${r.headers.get('content-type')}`);
  }
  for (const p of ['/server.mjs', '/shared/../../server.mjs', '/shared/%2e%2e/%2e%2e/server.mjs', '/data/control-token', '/shared/nothing.js', '/lib/destinations.mjs']) {
    const r = await fetch(url + p);
    assert.equal(r.status, 404, p);
  }
});

test('the map is only for reading', async (t) => {
  const { url } = await start(t);
  const r = await fetch(`${url}/api/map`, { method: 'POST', body: '{}' });
  assert.equal(r.status, 405);
});

test('how the stream is doing is told to the controller only', async (t) => {
  const { url, dataDir } = await start(t);
  fs.writeFileSync(path.join(dataDir, 'stream-status.json'), JSON.stringify({ wide: { fps: 60, destinations: [{ name: 'twitch', state: 'live' }] } }));
  assert.equal((await fetch(`${url}/api/status`)).status, 401);
  const r = await fetch(`${url}/api/status`, { headers: { authorization: `Bearer ${TOKEN}` } });
  assert.equal(r.status, 200);
  assert.equal((await r.json()).wide.destinations[0].state, 'live');
});

test('with no stream running the status is empty, not an error', async (t) => {
  const { url } = await start(t);
  const r = await fetch(`${url}/api/status`, { headers: { authorization: `Bearer ${TOKEN}` } });
  assert.deepEqual([r.status, await r.json()], [200, {}]);
});

// The server as the one director: it reads the map itself and says which shot is on air.
async function directed(t, doc, more = {}) {
  const map = await fakeMap(t, doc), server = createBroadcastServer({ map: map.url, token: TOKEN, dataDir: tmp(), pollMs: 30, tickMs: 15, ...more });
  const url = await listen(server); t.after(() => { server.closeAllConnections?.(); server.close(); });
  return { url, map };
}
const air = async (url) => (await (await fetch(`${url}/api/state`)).json()).air;
const until = async (what, ms = 2000) => { for (const end = Date.now() + ms; Date.now() < end;) { const v = await what(); if (v) return v; await new Promise((ok) => setTimeout(ok, 20)); } return null; };

test('the server chooses the shot and tells every stage which one is on air', async (t) => {
  const { url } = await directed(t, world({ battles: [battle(7, 1, 'fight')] }));
  assert.ok(await until(async () => (await air(url))?.key === 'battle:7'), `on air: ${JSON.stringify(await air(url))}`);
});

test('a stage that is waiting is told when the shot on air changes', async (t) => {
  const { url } = await directed(t, world({ battles: [battle(1, 0, 'fight'), battle(2, 1, 'fight')] }));
  await until(async () => (await air(url))?.key?.startsWith('battle:'));
  const before = await (await fetch(`${url}/api/state`)).json();
  const waiting = fetch(`${url}/api/state?rev=${before.rev}&air=${before.air.n}`).then((r) => r.json());
  await post(url, { cut: true }, TOKEN); // "next shot"
  const after = await waiting;
  assert.notEqual(after.air.key, before.air.key);
  assert.ok(after.air.n > before.air.n);
});

test('pinning an army from the controller puts that army on air at once', async (t) => {
  const { url } = await directed(t, world({ battles: [battle(7, 1, 'fight')], assets: [army('army-5', 2, 640, 320)] }));
  await until(async () => (await air(url))?.key === 'battle:7');
  const r = await (await post(url, { mode: 'army', target: 'army-5' }, TOKEN)).json();
  assert.equal(r.air.key, 'army:army-5', 'the answer to the controller already says so');
});

test('with the war server down the director shows nothing rather than stopping', async (t) => {
  const server = createBroadcastServer({ map: 'http://war-server.invalid', token: TOKEN, dataDir: tmp(), pollMs: 30, tickMs: 15 });
  const url = await listen(server); t.after(() => { server.closeAllConnections?.(); server.close(); });
  await new Promise((ok) => setTimeout(ok, 120));
  const s = await (await fetch(`${url}/api/state`)).json();
  assert.equal(s.air.key, null);
  assert.equal(s.mode, 'auto');
});

test('after a restart the numbers go on from higher, so a stage never mistakes old for new', async (t) => {
  const dataDir = tmp(), first = await start(t, { dataDir });
  const a = await (await post(first.url, { cutSeconds: 30 }, TOKEN)).json();
  await new Promise((ok) => setTimeout(ok, 5));
  const second = await start(t, { dataDir });
  const b = await (await fetch(`${second.url}/api/state`)).json();
  assert.ok(b.rev > a.rev, `${b.rev} after ${a.rev}`);
});
