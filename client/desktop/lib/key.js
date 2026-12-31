'use strict';
// The player's key for one Art of War server. The first key that plays under a name owns it.
// On Windows the client shares the in-game plugin's file (%APPDATA%\KenshiMP\aow-<host_port>.key, see
// client/rekenshi/battlemap/src/plugin.cpp keyFor), so the client and the game act as the same player.
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');

const fileName = (server) => `aow-${server.replace(/[^A-Za-z0-9.-]/g, '_')}.key`;

function keyDir({ platform = process.platform, env = process.env, fallback }) {
  if (platform === 'win32' && env.APPDATA) return path.join(env.APPDATA, 'KenshiMP');
  return fallback;
}

const keyFile = (server, opts) => path.join(keyDir(opts), fileName(server));

function keyFor(server, opts) {
  const file = keyFile(server, opts);
  try {
    const k = fs.readFileSync(file, 'utf8').slice(0, 64);
    if (/^[0-9a-f]{64}$/.test(k)) return k;
  } catch { /* none yet */ }
  const k = crypto.randomBytes(32).toString('hex');
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, k, { mode: 0o600 });
  return k;
}

module.exports = { keyFor, keyFile, fileName };
