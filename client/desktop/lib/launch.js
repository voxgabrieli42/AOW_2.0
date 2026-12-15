'use strict';
// Starts the installed Meitou as a client of the Art of War game server (MeitouClient docs/launch-options.md):
//   MeitouClient --connect <host:port> --player-id <name>
// from its own folder, so it finds meitou.local.json and keeps its logs there.
const { spawn } = require('node:child_process');
const path = require('node:path');
const { isHostPort } = require('./settings');

function gameArgs({ game, name }) {
  const args = [];
  if (game) { if (!isHostPort(game)) throw new Error('the game server must be host:port'); args.push('--connect', game); }
  if (name) args.push('--player-id', name);
  return args;
}

function launch({ current, game, name, kenshiDir, spawnImpl = spawn, env = process.env }) {
  if (!current) throw new Error('Meitou is not installed yet');
  const exe = path.join(current.dir, current.exe);
  const child = spawnImpl(exe, gameArgs({ game, name }), {
    cwd: current.dir, detached: true, stdio: 'ignore', windowsHide: false,
    env: kenshiDir ? { ...env, KENSHI_PATH: kenshiDir } : env,
  });
  child.unref?.();
  return { pid: child.pid, exe, args: gameArgs({ game, name }) };
}

module.exports = { launch, gameArgs };
