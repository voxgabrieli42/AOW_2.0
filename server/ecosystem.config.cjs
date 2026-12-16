// The beta server's four programs, for pm2 (server/README.md). Nothing here needs editing: places and ports have defaults (config.mjs).
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const HOME = process.env.AOW_SERVER_HOME || path.join(os.homedir(), 'aow-server'), data = path.join(HOME, 'data'), here = __dirname;
const port = (name, n) => String(process.env[name] || n);
const remembered = () => { try { return fs.readFileSync(path.join(data, 'publish.repository'), 'utf8').trim(); } catch { return ''; } }; // start.sh writes it
const repository = process.env.AOW_PUBLISH || remembered();
const common = { autorestart: true, restart_delay: 3000, time: true, env: { AOW_SERVER_HOME: HOME } };
const app = (name, more) => ({ ...common, name, ...more, env: { ...common.env, ...more.env } });

module.exports = {
  apps: [
    app('aow-strategic', { // the nations, their wars and the map API
      cwd: path.join(here, '..', 'strategic-server'), script: 'src/server.js', kill_timeout: 10000, max_memory_restart: '800M',
      env: {
        MAP_HOST: '127.0.0.1', MAP_PORT: port('AOW_MAP_PORT', 4053), HOST: '127.0.0.1', PORT: port('AOW_DASHBOARD_PORT', 4050), BRIDGE_HOST: '127.0.0.1', BRIDGE_PORT: port('AOW_BRIDGE_PORT', 4052),
        DATA_DIR: data, SPEED: process.env.AOW_SPEED || '0.1',
        BEHIND_PROXY: '1',                                                                                   // the players come through the door
        COUNCIL: '1',                                                                                        // and may play the nations while there is no game server
        RCON_PORT: port('AOW_RCON_PORT', 4056), RCON_PASSWORD_FILE: path.join(data, 'rcon.password'),        // who plays, from the game server's console
      },
    }),
    app('aow-gate', { cwd: here, script: 'gate.mjs', max_memory_restart: '400M' }),                           // the one door
    app('aow-game', { cwd: here, script: 'game.mjs', kill_timeout: 150000 }),                                 // the Meitou server; it saves before it stops
    app('aow-tunnel', { cwd: here, script: 'tunnel.mjs', kill_timeout: 5000, env: repository ? { AOW_PUBLISH: repository } : {} }),
  ],
};
