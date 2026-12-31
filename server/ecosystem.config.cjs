// The beta server's programs, for pm2 (server/README.md). Nothing here needs editing: places and ports have defaults (config.mjs).
const os = require('node:os');
const path = require('node:path');

const HOME = process.env.AOW_SERVER_HOME || path.join(os.homedir(), 'aow-server'), data = path.join(HOME, 'data'), here = __dirname;
const port = (name, n) => String(process.env[name] || n);
const given = (...names) => Object.fromEntries(names.filter((n) => process.env[n]).map((n) => [n, process.env[n]]));
const inGame = require(process.env.AOW_BETA_FILE || './beta.json').world === 'mod'; // the nations live in the game: no strategic server
const common = { autorestart: true, restart_delay: 3000, time: true, env: { AOW_SERVER_HOME: HOME } };
const app = (name, more) => ({ ...common, name, ...more, env: { ...common.env, ...more.env } });

module.exports = {
  apps: [
    ...(inGame ? [] : [app('aow-strategic', { // the nations, their wars and the map API
      cwd: path.join(here, '..', 'strategic-server'), script: 'src/server.js', kill_timeout: 10000, max_memory_restart: '800M',
      env: {
        MAP_HOST: process.env.AOW_MAP_HOST || '127.0.0.1', MAP_PORT: port('AOW_MAP_PORT', 4053), HOST: '127.0.0.1', PORT: port('AOW_DASHBOARD_PORT', 4050), BRIDGE_HOST: '127.0.0.1', BRIDGE_PORT: port('AOW_BRIDGE_PORT', 4052),
        DATA_DIR: data, SPEED: process.env.AOW_SPEED || '0.1',
        BEHIND_PROXY: '1',                                                                                   // the players come through the door
        COUNCIL: '1',                                                                                        // and may play the nations while there is no game server
        RCON_PORT: port('AOW_RCON_PORT', 4056), RCON_PASSWORD_FILE: path.join(data, 'rcon.password'),        // who plays, from the game server's console
      },
    })]),
    app('aow-gate', { cwd: here, script: 'gate.mjs', max_memory_restart: '400M' }),                           // the one door
    // The Meitou server. Only its keeper is told to stop (treekill: false), and it saves first: Meitou itself leaves at once on a signal, without saving.
    app('aow-game', { cwd: here, script: 'game.mjs', kill_timeout: 150000, treekill: false, env: given('KENSHI_PATH') }),
    app('aow-tunnel', { cwd: here, script: 'tunnel.mjs', kill_timeout: 5000, env: given('AOW_PUBLISH') }),
  ],
};
