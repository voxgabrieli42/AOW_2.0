// What the beta server's programs share: where they keep their things and which ports they use. Everything has a default, so a
// machine needs no configuration; the environment overrides it (tests, a second server on one machine).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const here = path.dirname(new URL(import.meta.url).pathname);
export const BETA = JSON.parse(fs.readFileSync(process.env.AOW_BETA_FILE || path.join(here, 'beta.json'), 'utf8')); // which server this is, and the Meitou version it runs: every player's client installs that one

export const HOME = process.env.AOW_SERVER_HOME || path.join(os.homedir(), 'aow-server');
const port = (name, n) => Number(process.env[name] || n);
export const PORTS = {
  dashboard: port('AOW_DASHBOARD_PORT', 4050), bridge: port('AOW_BRIDGE_PORT', 4052), map: port('AOW_MAP_PORT', 4053), // the strategic server
  gate: port('AOW_GATE_PORT', 4054),                                  // the one door; only the tunnel leads to it
  game: port('AOW_GAME_PORT', 4055), rcon: port('AOW_RCON_PORT', 4056), // Meitou
  metrics: port('AOW_METRICS_PORT', 4057),                            // cloudflared's own
};
export const FILES = {
  data: path.join(HOME, 'data'),
  rcon: path.join(HOME, 'data', 'rcon.password'), admin: path.join(HOME, 'data', 'admin.password'), // made on the first start, readable by this user only
  game: path.join(HOME, 'data', 'game.json'),       // what the game server is doing, for the door to tell the players
  address: path.join(HOME, 'data', 'server.json'),  // where the players find this server now
  saves: path.join(HOME, 'game'), meitou: path.join(HOME, 'meitou'),
  view: path.join(HOME, 'kenshi-with-mods'),        // links to the copy of Kenshi, and the mods (mods.mjs)
  hold: path.join(HOME, 'data', 'hold'),            // while this file exists the keeper does not start the game server (restore.mjs makes it)
};
// Backups (backup.mjs): where they go, which may be a mounted remote disk, and an optional rsync target the folder is mirrored to after each one.
export const BACKUP = {
  dir: process.env.AOW_BACKUP_DIR || path.join(os.homedir(), 'aow-server-backups'),
  rsync: process.env.AOW_BACKUP_RSYNC || null,
  everyMinutes: process.env.AOW_BACKUP_EVERY == null ? 60 : Number(process.env.AOW_BACKUP_EVERY), // 0: none
};

// Whether a module is the program being run. pm2 starts programs through a module of its own, and says which one it is in pm_exec_path.
export const isMain = (url) => [process.argv[1], process.env.pm_exec_path].some((p) => { try { return pathToFileURL(fs.realpathSync(p)).href === url; } catch { return false; } });

export function writeJson(file, value) { // write then rename, so a reader never sees half a file
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(`${file}.${process.pid}.tmp`, JSON.stringify(value, null, 2)); fs.renameSync(`${file}.${process.pid}.tmp`, file);
}
export function readJson(file) { try { return JSON.parse(fs.readFileSync(file, 'utf8')); } catch { return null; } }
export const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// Whether the keeper is held (restore.mjs writes its own pid first in the hold file). A hold whose writer is gone, as when restore.mjs was killed, is stale and is removed,
// so that the keeper is never held for ever by a dead program; a hold without a pid (made by hand) stays until somebody removes it.
export function holdActive(file) {
  let text; try { text = fs.readFileSync(file, 'utf8'); } catch { return false; }
  const pid = Number(/^\s*(\d+)\b/.exec(text)?.[1] ?? 0);
  if (pid) { try { process.kill(pid, 0); } catch (e) { if (e.code === 'ESRCH') { fs.rmSync(file, { force: true }); return false; } } }
  return true;
}
