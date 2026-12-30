#!/usr/bin/env node
// The one door of the beta server. Players reach this machine through a tunnel that carries web traffic only, so everything goes through here:
//   /v1/…          the map API of the strategic server (docs/platform/BATTLEMAP.md)
//   /play          the game: a WebSocket whose bytes are a player's TCP connection to the Meitou server (client/desktop/lib/relay.js is the other end)
//   /server.json   which server this is, the Meitou version and the mods it runs, and whether the game server is up
// Nothing else of this machine can be reached: not the dashboard, nor the bridge, nor the game's console. It is a program of its own so that a
// restart of the strategic server does not throw anybody out of the game.
import http from 'node:http';
import net from 'node:net';
import { WebSocketServer, createWebSocketStream } from 'ws';
import { BETA, FILES, PORTS, isMain, readJson } from './config.mjs';
import { modsOf } from './mods.mjs';

const PASS = ['authorization', 'content-type', 'content-length', 'accept', 'if-none-match', 'user-agent']; // the headers the map API reads

export function startGate({ port = PORTS.gate, map = PORTS.map, game = PORTS.game, beta = BETA, state = () => readJson(FILES.game), most = 48, mostEach = beta.maxPlayers, mods = modsOf(beta), log = console.log } = {}) {
  const agent = new http.Agent({ keepAlive: true, maxSockets: 64 }), links = new Map(); // links: visitor → how many games they play
  const visitor = (req) => req.headers['cf-connecting-ip'] || req.socket.remoteAddress; // the tunnel writes it, and only the tunnel reaches this port
  const say = (res, code, body) => { if (!res.headersSent) res.writeHead(code, { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store' }); res.end(JSON.stringify(body)); };
  const about = () => { const s = state(); return { v: 1, id: beta.id, name: beta.name, meitou: beta.meitou, mods, game: { up: s?.state === 'up', state: s?.state ?? 'down', players: [...links.values()].reduce((a, b) => a + b, 0), most: beta.maxPlayers } }; };

  const server = http.createServer((req, res) => {
    const path = req.url.split('?')[0];
    if (path === '/server.json' && req.method === 'GET') return say(res, 200, about());
    if (!path.startsWith('/v1/') || !['GET', 'POST'].includes(req.method)) return say(res, 404, { error: 'not found' });
    const headers = { 'x-forwarded-for': visitor(req) }; for (const h of PASS) if (req.headers[h]) headers[h] = req.headers[h];
    const up = http.request({ host: '127.0.0.1', port: map, method: req.method, path: req.url, headers, agent }, (answer) => { res.writeHead(answer.statusCode, answer.headers); answer.pipe(res); });
    up.on('error', () => (res.headersSent ? res.destroy() : say(res, 502, { error: 'the nations do not answer: the server is starting again. Try again in a few minutes', code: 'restarting' })));
    res.on('close', () => { if (!res.writableFinished) up.destroy(); }); req.pipe(up); // the player went away halfway
  });

  const sockets = new WebSocketServer({ noServer: true, perMessageDeflate: false, maxPayload: 1 << 20 });
  server.on('upgrade', (req, socket, head) => {
    const who = visitor(req), refuse = (line) => { socket.end(`HTTP/1.1 ${line}\r\nconnection: close\r\ncontent-length: 0\r\n\r\n`); };
    socket.on('error', () => {});
    if (req.url.split('?')[0] !== '/play') return refuse('404 Not Found');
    const all = [...links.values()].reduce((a, b) => a + b, 0);
    if (all >= most || (links.get(who) ?? 0) >= mostEach) return refuse('503 Service Unavailable');
    const tcp = net.connect(game, '127.0.0.1'); tcp.setNoDelay(true); let joined = false;
    tcp.once('error', () => { if (!joined) refuse('502 Bad Gateway'); }); // no game server now
    tcp.once('connect', () => sockets.handleUpgrade(req, socket, head, (ws) => {
      joined = true; links.set(who, (links.get(who) ?? 0) + 1); socket.setNoDelay(true);
      let alive = true, over = false; const beat = setInterval(() => { if (!alive) return end(true); alive = false; ws.ping(); }, 15000);
      const end = (lost) => { // lost: without a goodbye, which Meitou tells from a link closed on purpose; so do both ends of this one
        if (over) return; over = true; clearInterval(beat); const n = links.get(who) - 1; if (n > 0) links.set(who, n); else links.delete(who);
        if (lost) { tcp.resetAndDestroy(); ws.terminate(); } else { tcp.end(); setTimeout(() => { tcp.destroy(); ws.terminate(); }, 2000).unref(); }
      };
      ws.on('pong', () => { alive = true; }); ws.on('message', () => { alive = true; }); ws.on('error', () => end(true)); ws.on('close', (code) => end(code === 1006));
      tcp.on('error', () => end(true)); // the game server fell
      tcp.on('close', () => setTimeout(() => end(false), 5000).unref()); // it closed the link: what it said last is still on its way, and then the stream closes the WebSocket
      const stream = createWebSocketStream(ws); stream.on('error', () => {}); // told by the WebSocket itself
      stream.pipe(tcp); tcp.pipe(stream);
    }));
  });
  server.on('close', () => { agent.destroy(); sockets.close(); });
  server.listen(port, '127.0.0.1', () => log(`the door is open on 127.0.0.1:${port}: map API at ${map}, game at ${game}`));
  return server;
}

if (isMain(import.meta.url)) startGate();
