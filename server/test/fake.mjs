// Shared by the tests: a Meitou that has only a console.
// It notes how it was started, and saves when it is told to stop.
export const FAKE = `#!/usr/bin/env node
import fs from 'node:fs'; import net from 'node:net'; import path from 'node:path';
import { packet, packets } from ${JSON.stringify(new URL('../../strategic-server/src/rcon.js', import.meta.url).href)};
const dir = process.env.MEITOU_DATA_DIR, arg = (n) => process.argv[process.argv.indexOf(n) + 1], note = (o) => fs.appendFileSync(path.join(dir, 'lives.jsonl'), JSON.stringify(o) + '\\n');
if (process.argv.includes('--load') && fs.readFileSync(path.join(arg('--load'), 'quick.save'), 'utf8') === 'torn') { note({ torn: path.basename(arg('--load')) }); process.exit(1); }
note({ args: process.argv.slice(2), kenshi: process.env.KENSHI_PATH, map: process.env.AOW_MAP_URL, heap: process.env.DOTNET_GCHeapHardLimit, mods: fs.readFileSync(arg('--mods-cfg'), 'utf8') });
net.createServer((s) => { const feed = packets(); s.on('error', () => {}); s.on('data', (d) => { for (const p of feed(d)) {
  if (p.type === 3) { s.write(packet(p.text === process.env.MEITOU_RCON_PASSWORD ? p.id : -1, 2, '')); continue; }
  if (p.type === 0) { s.write(packet(p.id, 0, '')); continue; }
  if (p.text === 'status --json') s.write(packet(p.id, 0, JSON.stringify({ players: ['Cao'] })));
  else if (p.text.startsWith('save')) { note({ saved: p.text }); s.write(packet(p.id, 0, 'saved')); }
  else if (p.text === 'stop') { fs.mkdirSync(path.join(dir, 'save', 'beta'), { recursive: true }); fs.writeFileSync(path.join(dir, 'save', 'beta', 'quick.save'), 'whole'); note({ stopped: true }); s.write(packet(p.id, 0, 'saved, stopping')); setTimeout(() => process.exit(0), 50); }
} }); }).listen(Number(arg('--rcon-port')), '127.0.0.1');
process.on('SIGTERM', () => { note({ killed: true }); process.exit(143); });
`;
