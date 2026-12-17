'use strict';
// Where the client keeps its things. One folder per user, shared with the installer:
//   Windows  %LOCALAPPDATA%\ArtOfWarOnline
//   macOS    ~/Library/Application Support/ArtOfWarOnline
//   Linux    $XDG_DATA_HOME/ArtOfWarOnline (~/.local/share/ArtOfWarOnline)
// AOW_HOME overrides it (tests, portable installs).
//   meitou/<version>/      one unpacked Meitou game release each
//   meitou/current.json    { version, tag, rid, exe }: the one the client starts
//   client-settings.json   the client's settings
//   cache/                 the release list, the decoded table map
// And beside it, ArtOfWarOnline-Game: what the game is shown on a server with mods (mods.js). It holds links to the player's Kenshi, so it is not in the
// folder above, which an uninstaller of before deletes whole.
const os = require('node:os');
const path = require('node:path');

function root(env = process.env, platform = process.platform) {
  if (env.AOW_HOME) return env.AOW_HOME;
  const home = os.homedir();
  if (platform === 'win32') return path.join(env.LOCALAPPDATA || path.join(home, 'AppData', 'Local'), 'ArtOfWarOnline');
  if (platform === 'darwin') return path.join(home, 'Library', 'Application Support', 'ArtOfWarOnline');
  return path.join(env.XDG_DATA_HOME || path.join(home, '.local', 'share'), 'ArtOfWarOnline');
}

const paths = (base = root()) => ({
  root: base,
  meitou: path.join(base, 'meitou'),
  current: path.join(base, 'meitou', 'current.json'),
  settings: path.join(base, 'client-settings.json'),
  cache: path.join(base, 'cache'),
  keys: path.join(base, 'keys'),
  view: `${base.replace(/[\\/]+$/, '')}-Game`,
});

module.exports = { root, paths };
