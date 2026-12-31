#!/usr/bin/env node
// Makes the folder a Meitou load test runs in, from a beta server's folder (default ~/aow-server), without writing anything there:
//   node loadtest/meitou/setup.mjs [--from ~/aow-server] [--to ~/aow-lt] [--max-players 120]
// <to>/home      what server/game.mjs runs in (AOW_SERVER_HOME): Meitou, the copy of Kenshi with the beta's mods, the game's caches
// <to>/seed      the beta's newest save, copied; every run starts from a fresh copy of it, so the runs begin alike
// <to>/botexe    a second copy of Meitou for the bots (Meitou writes log.txt beside its program: the beta's own is never shared)
// <to>/beta.json beta.json with maxPlayers raised (it is 16 as shipped, and the bots would be refused)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const arg = (n, d) => { const i = process.argv.indexOf(n); return i > 0 ? process.argv[i + 1] : d; };
const from = path.resolve(arg('--from', path.join(os.homedir(), 'aow-server'))), to = path.resolve(arg('--to', path.join(os.homedir(), 'aow-lt'))), here = path.dirname(new URL(import.meta.url).pathname);
const beta = JSON.parse(fs.readFileSync(path.join(here, '../../server/beta.json'), 'utf8')); beta.id = 'loadtest'; beta.maxPlayers = Number(arg('--max-players', 120));
const cp = (a, b) => { fs.mkdirSync(path.dirname(b), { recursive: true }); const r = spawnSync('cp', ['-a', a, b]); if (r.status) throw new Error(`cp ${a}: ${r.stderr}`); };
const meitou = path.join(from, 'meitou', beta.meitou), skip = (n) => /^log.*\.txt$|^meitou\.local\.json$/.test(n);
for (const dest of [path.join(to, 'home', 'meitou', beta.meitou), path.join(to, 'botexe')]) for (const n of fs.readdirSync(meitou).filter((n) => !skip(n))) cp(path.join(meitou, n), path.join(dest, n));
const saves = path.join(from, 'game', 'save'), newest = fs.readdirSync(saves).map((n) => ({ n, t: (() => { try { return fs.statSync(path.join(saves, n, 'quick.save')).mtimeMs; } catch { return 0; } })() })).sort((a, b) => b.t - a.t)[0].n;
cp(path.join(saves, newest), path.join(to, 'seed', 'beta')); // a save that is being written is copied twice and compared
const twice = spawnSync('diff', ['-rq', path.join(saves, newest), path.join(to, 'seed', 'beta')]); if (twice.status) throw new Error('the beta saved while it was copied: run setup again');
for (const n of ['navmesh', 'terrain', 'foliage']) if (fs.existsSync(path.join(from, 'game', n))) cp(path.join(from, 'game', n), path.join(to, 'home', 'game', n));
cp(path.join(from, 'kenshi-with-mods'), path.join(to, 'home', 'kenshi-with-mods')); // the mods as the beta runs them; without it the keeper downloads them from their creators
fs.writeFileSync(path.join(to, 'beta.json'), JSON.stringify(beta, null, 1));
console.log(`ready in ${to}: Meitou ${beta.meitou}, the save ${newest}, ${beta.mods.length} mods, ${beta.maxPlayers} players`);
