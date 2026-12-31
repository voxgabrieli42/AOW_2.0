#!/usr/bin/env node
// The restore, proved on a real Meitou server (README "Backups and restore"). Run it against a THROWAWAY server only: it changes the world and restores over it.
// The server runs under a keeper (node server/game.mjs) with its own AOW_SERVER_HOME, ports and AOW_BACKUP_DIR; this script reads the same environment.
//   1. the game's day and clock and the mod world (read with StrategicHost.Read, tools/meitou/ReadWorld) are noted, and a backup is made;
//   2. the world is run on (speed 5, the clock moved forward) and saved, so that the saves are no longer the backup's;
//   3. restore.mjs puts the backup back, the keeper starts the game server again, and the same things are read: they must equal step 1's;
//   4. the mod world is read from the backup itself, from the save the restored server writes next, and 30 days are stepped from both.
// AOW_READWORLD: the built ReadWorld (dotnet build tools/meitou/ReadWorld -o <dir>), the dll in it.
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { Rcon } from '../strategic-server/src/rcon.js';
import { BACKUP, FILES, PORTS, readJson, sleep } from './config.mjs';
import { Backups } from './backup.mjs';

const here = path.dirname(new URL(import.meta.url).pathname), dll = process.env.AOW_READWORLD;
if (!dll) { console.error('AOW_READWORLD: the ReadWorld dll (dotnet build tools/meitou/ReadWorld -o <dir>)'); process.exit(2); }
const rcon = new Rcon({ port: PORTS.rcon, password: () => fs.readFileSync(FILES.rcon, 'utf8').trim() });
const status = async () => JSON.parse(await rcon.command('status --json')), say = (k, v) => console.log(`${k.padEnd(34)} ${typeof v === 'string' ? v : JSON.stringify(v)}`);
const world = (folder, step = 0) => { const r = spawnSync('dotnet', [dll, folder, ...(step ? ['--step', String(step)] : [])], { encoding: 'utf8' }); try { return JSON.parse(r.stdout); } catch { throw new Error(`ReadWorld: ${r.stderr || r.stdout}`); } };
const run = (script, ...args) => { const r = spawnSync('node', [path.join(here, script), ...args], { encoding: 'utf8', env: process.env }); if (r.status !== 0) throw new Error(`${script}: ${r.stdout}${r.stderr}`); return r.stdout.trim(); };
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b), checks = [];
const check = (what, ok) => { checks.push(ok); say(ok ? 'ok' : 'FAIL', what); };

const beta = path.join(FILES.saves, 'save', 'beta');
say('1. before', ''); const s0 = await status(); say('game', { day: s0.day, clock: s0.clock, paused: s0.paused });
say('backup', run('backup.mjs')); const backup = new Backups({ saves: path.join(FILES.saves, 'save'), dir: BACKUP.dir }).list()[0];
const w0 = world(path.join(backup.dir, 'save', 'beta'), 30); say('mod world in the backup', w0);

say('2. the world runs on', ''); await rcon.command('speed 5'); await rcon.command('time +48'); await sleep(15000); await rcon.command('save beta', { timeout: 120000 }); await rcon.command('speed pause');
const s1 = await status(), w1 = world(beta); say('game', { day: s1.day, clock: s1.clock }); say('mod world in the save', w1);
check('the game moved on', s1.day > s0.day); check('the mod world moved on', w1.tick > w0.tick);

say('3. restore', ''); const before = readJson(FILES.game)?.pid; rcon.close();
say('restore.mjs', run('restore.mjs', `${backup.kind}/${backup.name}`, '--wait'));
const up = readJson(FILES.game); check('a new game server process is up', up?.state === 'up' && up.pid !== before);
const s2 = await status(); say('game', { day: s2.day, clock: s2.clock, paused: s2.paused });
check('the game day and clock are the backup\'s', s2.day === s0.day && s2.clock === s0.clock);
await rcon.command('save beta', { timeout: 120000 }); const w2 = world(beta, 30); say('mod world in the restored save', w2);
check('the mod world read back is the backup\'s (tick, nations, places, state hash)', same({ ...w2, bytes: 0, tickAfter: 0, hashAfter: 0, stepped: 0 }, { ...w0, bytes: 0, tickAfter: 0, hashAfter: 0, stepped: 0 }));
check('and 30 days on it goes the same', w2.hashAfter === w0.hashAfter && w2.tickAfter === w0.tickAfter);
const aside = fs.readdirSync(path.join(FILES.saves)).filter((n) => n.startsWith('save-aside-')); say('saves set aside', aside); check('the saves it replaced were kept', aside.length > 0 && w1.tick === world(path.join(FILES.saves, aside.at(-1), 'beta')).tick);
rcon.close(); process.exit(checks.every(Boolean) ? 0 : 1);
