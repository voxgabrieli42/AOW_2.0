'use strict';
// Starts the installed Meitou as a client of the Art of War game server (MeitouClient docs/launch-options.md):
//   MeitouClient --connect <host:port> --player-id <name>                     a server of the player's choice
//   MeitouClient --transport tcp --connect 127.0.0.1:<relay> --player-id <name> --mods-cfg <its list>        the beta server (relay.js)
// from its own folder, so it finds meitou.local.json and keeps its logs there. A server refuses a game with other mods than its own, so the player's
// own list (Kenshi's data/mods.cfg) is left out for that run; the file itself is never changed. kenshiDir is the player's Kenshi, or with mods the
// folder that stands for it (mods.js).
const { spawn } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const { isHostPort } = require('./settings');

function gameArgs({ game, name, relay = null, modsCfg = null }) {
  const args = [];
  if (relay) args.push('--transport', 'tcp', '--connect', `127.0.0.1:${relay}`);
  else if (game) { if (!isHostPort(game)) throw new Error('the game server must be host:port'); args.push('--connect', game); }
  if (name) args.push('--player-id', name);
  if (modsCfg) args.push('--mods-cfg', modsCfg);
  return args;
}

// ingame: the variable that tells the game's own window where the player's things are (ingame.js).
// log: a file for what the game says, because a game that could not join, or whose link ended, only says why there (lastWords).
function launch({ current, game, name, relay, modsCfg, kenshiDir, ingame = {}, log = null, spawnImpl = spawn, env = process.env }) {
  if (!current) throw new Error('Meitou is not installed yet');
  const exe = path.join(current.dir, current.exe), args = gameArgs({ game, name, relay, modsCfg });
  let out = 'ignore'; if (log) { fs.mkdirSync(path.dirname(log), { recursive: true }); out = fs.openSync(log, 'w'); }
  try {
    const child = spawnImpl(exe, args, {
      cwd: current.dir, detached: true, stdio: ['ignore', out, out], windowsHide: false,
      env: { ...env, ...ingame, ...(kenshiDir ? { KENSHI_PATH: kenshiDir } : {}) },
    });
    child.unref?.();
    return { child, pid: child.pid, exe, args };
  } finally { if (out !== 'ignore') fs.closeSync(out); }
}

// Why the game ended by itself: "replica   the server refused: …", "replica   the connection closed: …", or what it printed last (cannot connect to …).
function lastWords(log) {
  let text; try { text = fs.readFileSync(log, 'utf8'); } catch { return null; }
  const lines = text.slice(-20000).split(/\r?\n/).map((l) => l.trim()).filter(Boolean);
  const link = lines.map((l) => /^replica\s+(the (?:server refused|connection closed).*)$/.exec(l)?.[1]).filter(Boolean).at(-1);
  return (link ?? lines.at(-1) ?? '').slice(0, 300) || null;
}

module.exports = { launch, gameArgs, lastWords };
