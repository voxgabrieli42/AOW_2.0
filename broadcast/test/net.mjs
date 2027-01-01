// Ports for tests. This host gives each developer 4000-4099 and nothing else, so tests listen there, on whichever
// port is free. Test files run side by side, so each process starts at a different place, and the ports that are
// handed to another program (freePort) come from a range of their own: nothing else may take one in between.
import net from 'node:net';

const SERVERS = { first: 4081, count: 13 }, HANDED = { first: 4094, count: 6 };
let next = process.pid;

function listenIn(range, server, host) {
  return new Promise((ok, fail) => {
    let tries = 0;
    const attempt = () => {
      const onError = (e) => { server.removeListener('listening', onListening); if (e.code === 'EADDRINUSE' && ++tries < 4 * range.count) setTimeout(attempt, tries > range.count ? 50 : 0); else fail(e); };
      const onListening = () => { server.removeListener('error', onError); ok(`http://${host}:${server.address().port}`); }; // the port it really got, not the one first tried
      server.once('error', onError); server.once('listening', onListening);
      server.listen(range.first + (next++ % range.count), host);
    };
    attempt();
  });
}
export const listen = (server, host = '127.0.0.1') => listenIn(SERVERS, server, host);

// A port nobody is listening on right now, for a program that will listen on it itself (ffmpeg as an RTMP server).
export async function freePort() {
  const probe = net.createServer(), url = await listenIn(HANDED, probe, '127.0.0.1');
  await new Promise((ok) => probe.close(ok));
  return Number(new URL(url).port);
}
