// Sends the broadcast: the wide picture to YouTube and Twitch, the tall one to Instagram and TikTok, all at once,
// and tells Discord it is on. It needs the broadcast server running (server.mjs) and the keys in the environment
// or in ~/.env.services (only its BROADCAST_ lines are read):
//
//   BROADCAST_YOUTUBE_KEY, BROADCAST_TWITCH_KEY                       the stream keys (their usual ingest addresses are known)
//   BROADCAST_INSTAGRAM_URL + _KEY, BROADCAST_TIKTOK_URL + _KEY       what Live Producer and TikTok give for the session
//   BROADCAST_DISCORD_WEBHOOK, BROADCAST_WATCH_URLS                   the announcement, and the links it carries
//   BROADCAST_WIDE_SIZE=1280x720, BROADCAST_WIDE_FPS=30, ...          see lib/renditions.mjs
//
// Usage: node stream.mjs                                    to every platform that has a key
//        node stream.mjs --record sample.mkv --seconds 30   to a file instead, to try it (add --tall for the tall picture)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { destinationsFrom, parseEnvFile } from './lib/destinations.mjs';
import { renditionsFrom } from './lib/renditions.mjs';
import { startPipeline } from './lib/pipeline.mjs';
import { announce } from './lib/announce.mjs';

const here = path.dirname(fileURLToPath(import.meta.url)), argv = process.argv.slice(2);
const arg = (name) => { const i = argv.indexOf(name); return i >= 0 ? argv[i + 1] : null; };
let fileEnv = {};
try { fileEnv = parseEnvFile(fs.readFileSync(process.env.BROADCAST_ENV_FILE ?? path.join(os.homedir(), '.env.services'), 'utf8')); } catch { /* no such file: the environment alone */ }
const env = { ...fileEnv, ...process.env }, dataDir = env.BROADCAST_DATA || path.join(here, 'data'), server = (env.BROADCAST_SERVER || 'http://127.0.0.1:4046').replace(/\/+$/, '');
const say = (text) => console.log(`${new Date().toISOString().slice(11, 19)} ${text}`);

const record = arg('--record'), seconds = Number(arg('--seconds')) || 0, renditions = renditionsFrom(env);
const outputs = record ? [{ name: 'file', rendition: argv.includes('--tall') ? 'tall' : 'wide', file: path.resolve(record) }] : destinationsFrom(env);
if (!outputs.length) {
  console.error('Nowhere to send to: set BROADCAST_YOUTUBE_KEY, BROADCAST_TWITCH_KEY, BROADCAST_INSTAGRAM_URL and _KEY or BROADCAST_TIKTOK_URL and _KEY\n(in the environment or in ~/.env.services), or try it with: node stream.mjs --record sample.mkv --seconds 30');
  process.exit(1);
}

const pipelines = {};
for (const name of ['wide', 'tall']) {
  const mine = outputs.filter((o) => o.rendition === name); if (!mine.length) continue;
  const r = renditions[name];
  say(`${name}: ${r.width}x${r.height} at ${r.fps} frames a second, ${r.bitrate} kbit/s, to ${mine.map((o) => o.name).join(', ')}`);
  pipelines[name] = startPipeline({ name, ...r, audio: env.BROADCAST_AUDIO || null, server, outputs: mine, runDir: path.join(dataDir, 'run'), log: say });
}

// The controller reads this through the server, to show what is live.
const statusFile = path.join(dataDir, 'stream-status.json');
let announced = false, slow = 0;
const timer = setInterval(() => {
  const status = Object.fromEntries(Object.entries(pipelines).map(([k, p]) => [k, p.status()]));
  try { fs.writeFileSync(statusFile + '.tmp', JSON.stringify(status)); fs.renameSync(statusFile + '.tmp', statusFile); } catch { /* the next one will do */ }
  if (!announced && !record && Object.values(status).some((s) => s.destinations.some((d) => d.state === 'live'))) { announced = true; announce(env, say); }
  // Drawing well under the rate for ten seconds running: the stream still has every frame, but many are repeats.
  slow = Object.values(status).some((s) => s.written > s.target * 5 && s.fps < 0.85 * s.target) ? slow + 1 : 0;
  if (slow === 5) say('this machine is drawing fewer frames than the stream carries (the rest are repeated): BROADCAST_WIDE_SIZE=1280x720 or BROADCAST_WIDE_FPS=30 are drawn in full on fewer cores; BROADCAST_WIDE_WORKERS=3 helps only where cores are idle');
}, 2000);

let stopping = false;
async function stop() {
  if (stopping) return; stopping = true; clearInterval(timer);
  for (const [k, p] of Object.entries(pipelines)) { const s = p.status(); say(`${k}: stopping after ${s.written} frames drawn, ${s.skipped} skipped, ${s.filled} filled in by the encoder`); }
  await Promise.all(Object.values(pipelines).map((p) => p.stop()));
  fs.rmSync(statusFile, { force: true });
  process.exit(0);
}
process.on('SIGINT', stop); process.on('SIGTERM', stop);
if (seconds > 0) setTimeout(stop, seconds * 1000);
