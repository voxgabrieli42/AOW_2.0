// Ports for the tests' own servers: the shared development host allows 4000 to 4099 only, so they come from its upper half. The test files run
// side by side, so a port is taken by listening on it, not by looking first.
import { once } from 'node:events';

export async function listenSomewhere(listen) { // listen(port) → a net or http server that starts to listen on 127.0.0.1
  const ports = Array.from({ length: 40 }, (_, i) => 4060 + i).sort(() => Math.random() - 0.5);
  for (const port of ports) {
    const server = listen(port);
    try { await once(server, 'listening'); return server; } catch (e) { if (e.code !== 'EADDRINUSE') throw e; }
  }
  throw new Error('no free port from 4060 to 4099');
}
