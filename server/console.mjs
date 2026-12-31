#!/usr/bin/env node
// One command for the game server's console (Meitou's remote console, docs/dedicated-server.md there):
//   node server/console.mjs players            node server/console.mjs say Ten minutes to the restart            node server/console.mjs kick "Liu Bei"
import fs from 'node:fs';
import { Rcon } from '../strategic-server/src/rcon.js';
import { FILES, PORTS } from './config.mjs';

const [command = 'help', ...args] = process.argv.slice(2), line = [command, ...args.map((a) => (command !== 'say' && /\s/.test(a) ? `"${a}"` : a))].join(' '); // a name of two words is one argument
const rcon = new Rcon({ port: PORTS.rcon, password: () => { try { return fs.readFileSync(FILES.rcon, 'utf8').trim(); } catch { return null; } } }); // made when the game server first starts
rcon.command(line, { timeout: 120000 }).then((text) => { console.log(text); rcon.close(); }, (e) => { console.error(`the game server's console does not answer: ${e.message}`); process.exit(1); });
