'use strict';
// Carries the game to the beta server, which can only be reached as a web site: Meitou connects to this computer (127.0.0.1, TCP), and each of its
// connections goes on as a WebSocket to the server's door (server/gate.mjs), byte for byte. It works wherever a web page does, without opening a port.
// Meitou tells a link that was closed on purpose (the end of the stream) from one that was lost (an error), so the relay passes on which it was.
const net = require('node:net');
const { WebSocket, createWebSocketStream } = require('ws');

const LOST = 1006; // the WebSocket ended without a goodbye
const CHECK = 10000; // a link that has been silent for two of these is dead (a laptop that slept, a network that changed)

// address(): the door's present address, wss://…/play, asked for every connection: it changes when the server's tunnel starts again.
// Resolves with { port, links, problem, close() } once Meitou can connect; problem: why the last link failed, or null.
function startRelay({ address, port = 0, log = () => {} }) {
  const relay = { port: 0, links: new Set(), problem: null };
  const server = net.createServer(async (tcp) => {
    let ws = null, beat = null, over = false; const link = { end: () => end('the client was closed') }; relay.links.add(link);
    const end = (why) => {
      if (over) return; over = true; clearInterval(beat); relay.links.delete(link);
      if (why) { relay.problem = why; log(why); tcp.resetAndDestroy(); ws?.terminate(); } else { tcp.end(); ws?.close(); setTimeout(() => { tcp.destroy(); ws?.terminate(); }, 2000).unref(); }
    };
    tcp.setNoDelay(true); tcp.pause(); tcp.on('error', () => end()); tcp.on('close', () => end()); // the game left, or fell
    let url; try { url = await address(); } catch (e) { return end(e.message); }
    if (over) return;
    ws = new WebSocket(url, { perMessageDeflate: false, handshakeTimeout: 15000, maxPayload: 1 << 20, headers: { 'user-agent': 'art-of-war-client' } });
    let alive = true, open = false;
    ws.on('unexpected-response', (_q, r) => end(r.statusCode === 503 ? 'the game server is full' : r.statusCode === 502 ? 'the game server is not up' : `the server answered ${r.statusCode}`));
    ws.on('error', (e) => end(open ? 'the link to the game server was lost' : `the game server cannot be reached (${e.code ?? e.message})`));
    ws.on('close', (code) => end(code === LOST ? 'the link to the game server was lost' : null));
    ws.on('pong', () => { alive = true; }); ws.on('message', () => { alive = true; });
    ws.on('open', () => {
      open = true; relay.problem = null; ws._socket?.setNoDelay(true);
      beat = setInterval(() => { if (!alive) return end('the link to the game server was lost'); alive = false; ws.ping(); }, CHECK);
      const stream = createWebSocketStream(ws); stream.on('error', () => {}); // told by the WebSocket itself
      stream.pipe(tcp); tcp.pipe(stream);
    });
  });
  relay.close = () => { server.close(); for (const l of [...relay.links]) l.end(); };
  return new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(port, '127.0.0.1', () => { relay.port = server.address().port; resolve(relay); });
  });
}

module.exports = { startRelay };
