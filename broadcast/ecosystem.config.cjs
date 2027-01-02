// pm2: the broadcast server, and the stream when it is time to go live.
//   pm2 start ecosystem.config.cjs --only aow-broadcast          the stage and the controller, always on
//   pm2 start ecosystem.config.cjs --only aow-broadcast-stream   sends to every platform that has a key (see README.md)
//   pm2 stop aow-broadcast-stream                                goes off air
module.exports = {
  apps: [
    { name: 'aow-broadcast', script: 'server.mjs', cwd: __dirname, env: { PORT: 4046, HOST: '127.0.0.1', MAP: 'http://127.0.0.1:4043' } },
    // autorestart is off on purpose: going on air again is for a person to decide. kill_timeout lets the destinations be closed properly.
    { name: 'aow-broadcast-stream', script: 'stream.mjs', cwd: __dirname, autorestart: false, kill_timeout: 8000, env: { BROADCAST_SERVER: 'http://127.0.0.1:4046' } },
  ],
};
