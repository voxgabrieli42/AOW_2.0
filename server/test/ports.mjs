// Ports for the tests' own servers. The shared development host allows 4000 to 4099 only, and each session has a range of its own: AOW_TEST_PORTS=4033-4039
// says which (default 4060-4099, as strategic-server/test/ports.js). Test files run side by side, so a port is taken by listening on it, not by looking first.
import { once } from 'node:events';

const [from, to] = (process.env.AOW_TEST_PORTS ?? '4060-4099').split('-').map(Number);

export async function listenSomewhere(listen) { // listen(port) → a net or http server that starts to listen on 127.0.0.1
  const ports = Array.from({ length: to - from + 1 }, (_, i) => from + i).sort(() => Math.random() - 0.5);
  for (let round = 0; round < 40; round++) {
    for (const port of ports) {
      const server = listen(port);
      try { await once(server, 'listening'); return server; } catch (e) { if (e.code !== 'EADDRINUSE') throw e; }
    }
    await new Promise((r) => setTimeout(r, 50));
  }
  throw new Error(`no free port from ${from} to ${to}`);
}
