'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const net = require('node:net');
const os = require('node:os');
const path = require('node:path');
const { once } = require('node:events');
const { WebSocketServer, createWebSocketStream } = require('ws');
const { Finder, accept } = require('../lib/server');
const { startRelay } = require('../lib/relay');

const SAID = { v: 1, id: 'beta', name: 'Test', meitou: '1.2.3', map: 'https://a-b.example.org', game: 'wss://a-b.example.org/play' };
const json = (v, status = 200) => new Response(typeof v === 'string' ? v : JSON.stringify(v), { status });

test('what a server may say of itself: encrypted links, a plain id and a version', () => {
  assert.deepEqual(accept(SAID), { id: 'beta', name: 'Test', map: SAID.map, game: SAID.game, meitou: '1.2.3', mods: [], own: false });
  for (const bad of [null, {}, { ...SAID, map: 'http://a.example.org' }, { ...SAID, game: 'ws://a.example.org/play' }, { ...SAID, id: '../key' }, { ...SAID, map: 'file:///etc/passwd' }]) assert.equal(accept(bad), null);
  assert.deepEqual(accept({ ...SAID, mods: [{ id: 'kenzzz', version: '0.12.0', file: '0123456789ab' }] }).mods, [{ id: 'kenzzz', version: '0.12.0', file: '0123456789ab' }]); assert.equal(accept({ ...SAID, mods: 'all' }).mods, null);
  assert.equal(accept({ ...SAID, meitou: '../../x' }).meitou, null); assert.ok(accept({ ...SAID, map: 'http://127.0.0.1:4054', game: 'ws://127.0.0.1:4054/play' }), 'a plain link only to this computer');
});

test('the beta server is found by itself, kept for when GitHub does not answer, and looked for again when it moves', async () => {
  const file = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'aow-f-')), 'cache', 'server.json'), clock = { t: 1e6 }, settings = { server: '', game: '' }; let answer = () => json('', 404), asked = 0;
  const make = () => new Finder({ file, getSettings: () => settings, where: 'https://gh.example.org/server.json', now: () => clock.t, fetchImpl: async (url) => { if (/gh\.example/.test(url)) asked++; return answer(url); } });
  let f = make(); assert.equal(await f.look(), null); assert.match(f.problem, /not been announced/); assert.equal(f.keyName, null);
  answer = () => new Promise((r) => setTimeout(() => r(json(SAID)), 50)); assert.deepEqual((await Promise.all([make(), make()].flatMap((x) => [x.look(), x.look(), x.look()]))).map((s) => s?.id), Array(6).fill('beta'), 'all who ask at once get the answer'); assert.equal(asked, 3); asked = 1; fs.rmSync(file);
  answer = () => json(SAID); await f.look(); assert.equal(asked, 1, 'not more often than every 15 seconds'); clock.t += 15000; assert.equal((await f.look()).map, SAID.map); assert.equal(f.problem, null); assert.equal(f.keyName, 'beta', 'the player\'s key goes by the server, not by its address');
  answer = () => { throw new TypeError('fetch failed'); }; f = make(); assert.equal(f.current().game, SAID.game, 'the last one known'); await f.look(); assert.equal(f.current().map, SAID.map); assert.match(f.problem, /could not ask/);
  answer = () => json('<html>'); await f.look({ now: true }); assert.equal(f.current().map, SAID.map);
  answer = () => json({ ...SAID, map: 'https://c-d.example.org', game: 'wss://c-d.example.org/play' }); await f.look({ now: true }); assert.equal(f.current().map, 'https://c-d.example.org'); assert.equal(f.keyName, 'beta');
  settings.server = 'aow.example.org:4043'; settings.game = 'aow.example.org:27015'; const n = asked; // a server of the player's choice
  assert.deepEqual(await f.look({ now: true }), { id: null, name: 'aow.example.org:4043', map: 'http://aow.example.org:4043', game: 'aow.example.org:27015', meitou: null, mods: [], own: true }); assert.equal(asked, n); assert.equal(f.keyName, 'aow.example.org:4043'); assert.equal(await f.field(), null);
  settings.server = 'https://aow.example.org/'; assert.equal(f.current().map, 'https://aow.example.org'); assert.equal(f.keyName, 'aow.example.org');
});

test('the server tells whether its field is open, and which Meitou it runs now', async () => {
  const file = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'aow-f-')), 'server.json'); let field = { ...SAID, meitou: '1.3.0', mods: [{ id: 'storage', version: '0.1.42', file: '0123456789ab' }], game: { up: true, state: 'up', players: 2, most: 16 } };
  const f = new Finder({ file, getSettings: () => ({ server: '' }), where: 'https://gh.example.org/server.json', fetchImpl: async (url) => (/gh\.example/.test(url) ? json(SAID) : field ? json(field) : json('<html>', 530)) });
  await f.look(); assert.deepEqual(await f.field(), { up: true, state: 'up', players: 2, most: 16 }); assert.equal(f.current().meitou, '1.3.0'); assert.deepEqual(f.current().mods, field.mods);
  field = { ...SAID, id: 'other' }; assert.equal(await f.field(), null); field = null; assert.equal(await f.field(), null);
});

// A door as server/gate.mjs keeps it, with a game behind it that gives back what it gets
async function door(refuse = null) {
  const http = require('node:http').createServer(), wss = new WebSocketServer({ noServer: true, perMessageDeflate: false }), joined = [];
  http.on('upgrade', (req, socket, head) => { if (refuse) return socket.end(`HTTP/1.1 ${refuse} No\r\nconnection: close\r\ncontent-length: 0\r\n\r\n`); wss.handleUpgrade(req, socket, head, (ws) => { joined.push(ws); const s = createWebSocketStream(ws); s.on('error', () => {}); s.pipe(s); }); });
  for (let port = 4060 + Math.floor(Math.random() * 30); ; port++) { http.listen(port, '127.0.0.1'); try { await once(http, 'listening'); break; } catch (e) { if (e.code !== 'EADDRINUSE' || port > 4098) throw e; } }
  return { url: `ws://127.0.0.1:${http.address().port}/play`, joined, close: () => { for (const w of joined) w.terminate(); http.close(); http.closeAllConnections(); } };
}
const relayTo = async (address) => { for (let port = 4060 + Math.floor(Math.random() * 30); ; port++) try { return await startRelay({ address, port }); } catch (e) { if (e.code !== 'EADDRINUSE' || port > 4098) throw e; } };
const until = async (what, test) => { for (const t = Date.now(); Date.now() - t < 8000; await new Promise((r) => setTimeout(r, 10))) if (test()) return; throw new Error(`never: ${what}`); };
const game = (port) => { const s = net.connect(port, '127.0.0.1'); s.got = []; s.over = null; s.on('data', (d) => s.got.push(d)); s.on('end', () => { s.over ??= 'closed'; }); s.on('error', (e) => { s.over ??= e.code; }); return s; };

test('relay: the game goes to the server and back, whole, also what it says before the link is up', async () => {
  const d = await door(), r = await relayTo(async () => { await new Promise((x) => setTimeout(x, 100)); return d.url; });
  try {
    const s = game(r.port), sent = Buffer.alloc(2 << 20).map((_, i) => (i * 7 + (i >> 9)) & 255); s.write(sent.subarray(0, 100)); await once(s, 'connect'); s.write(sent.subarray(100));
    await until('all back', () => s.got.reduce((a, b) => a + b.length, 0) === sent.length); assert.ok(Buffer.concat(s.got).equals(sent)); assert.equal(r.links.size, 1); assert.equal(r.problem, null);
    s.end(); await until('the server saw the game leave', () => d.joined[0].readyState === 3); await until('forgotten', () => r.links.size === 0);
  } finally { r.close(); d.close(); }
});

test('relay: a link closed on purpose ends, a lost one breaks, and one refused says why', async () => {
  const d = await door(), r = await relayTo(async () => d.url);
  try {
    let s = game(r.port); await until('joined', () => d.joined.length === 1); d.joined[0].close(1000); await until('ended', () => s.over); assert.equal(s.over, 'closed'); assert.equal(r.problem, null);
    s = game(r.port); await until('joined', () => d.joined.length === 2); d.joined[1].terminate(); await until('broken', () => s.over); assert.equal(s.over, 'ECONNRESET'); assert.match(r.problem, /was lost/);
  } finally { r.close(); d.close(); }
  for (const [status, why] of [[503, /full/], [502, /not up/], [404, /answered 404/]]) {
    const no = await door(status), q = await relayTo(async () => no.url);
    try { const s = game(q.port); await until('refused', () => s.over); assert.match(q.problem, why); } finally { q.close(); no.close(); }
  }
  const none = await relayTo(async () => 'ws://127.0.0.1:1/play'); try { const s = game(none.port); await until('refused', () => s.over); assert.match(none.problem, /cannot be reached/); } finally { none.close(); }
});
