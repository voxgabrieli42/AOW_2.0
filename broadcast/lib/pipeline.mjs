// One picture, sent to every destination that takes its shape.
//
//   the stage (what to show, 60 times a second)
//     -> render workers (threads; each draws frames and writes them, in order, into a named pipe)
//     -> ffmpeg, the encoder (H.264 and AAC, as MPEG-TS on its standard output)
//     -> one small ffmpeg per destination, which only copies what it is fed to its RTMP address
//
// A destination that fails or falls behind is restarted by itself and the others never notice. If the encoder
// stops, everything before the destinations is started again. Frames are drawn at the clock's rate when the
// workers can, fewer when they cannot: ffmpeg stamps each with the time it arrives and fills in the rest, so
// the stream always has its full rate and never runs slow.
import { spawn, execFileSync } from 'node:child_process';
import { Worker } from 'node:worker_threads';
import fs from 'node:fs';
import path from 'node:path';
import { createStage } from '../public/shared/stage.js';
import { DEFAULT_STATE } from '../public/shared/state.js';
import { presetText, redact } from './destinations.mjs';

const clock = () => Number(process.hrtime.bigint()) / 1e9, sleep = (ms) => new Promise((ok) => setTimeout(ok, ms));
const lines = (stream, each) => { let rest = ''; stream.on('data', (c) => { const parts = (rest + c).split(/\r?\n/); rest = parts.pop(); for (const l of parts) if (l.trim()) each(l); }); };
const MAX_BEHIND = 4 * 1024 * 1024; // bytes a destination may have waiting before it is reconnected (about five seconds of picture)

export function encoderArgs({ width, height, fps, bitrate, preset, fifo, audio }) {
  return ['-hide_banner', '-loglevel', 'warning', '-nostats',
    '-use_wallclock_as_timestamps', '1', '-f', 'rawvideo', '-pix_fmt', 'rgba', '-video_size', `${width}x${height}`, '-framerate', String(fps), '-i', fifo, // a frame's time is when it arrives
    ...(audio ? ['-stream_loop', '-1', '-i', audio] : ['-f', 'lavfi', '-i', 'anullsrc=channel_layout=stereo:sample_rate=44100']), // platforms want a sound track, even a silent one
    '-map', '0:v', '-map', '1:a', '-vf', 'scale=out_color_matrix=bt709:out_range=tv,format=yuv420p', '-fps_mode', 'cfr', '-r', String(fps), // always the full rate: a frame that did not come is the one before, again
    '-c:v', 'libx264', '-preset', preset, '-profile:v', 'high', '-b:v', `${bitrate}k`, '-maxrate', `${bitrate}k`, '-bufsize', `${2 * bitrate}k`,
    '-g', String(fps * 2), '-keyint_min', String(fps * 2), '-sc_threshold', '0', // a keyframe every two seconds, as YouTube and Twitch ask
    '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709', '-color_range', 'tv',
    '-c:a', 'aac', '-b:a', '128k', '-ar', '44100', '-ac', '2',
    '-progress', 'pipe:3', '-f', 'mpegts', '-mpegts_flags', '+resend_headers', '-flush_packets', '1', 'pipe:1'];
}

// outputs: destinations as destinationsFrom() gives them. server: the broadcast server's address. runDir: a folder of
// our own for the pipe and the key files. Returns { status(), stop() }.
export function startPipeline({ name, width, height, fps, bitrate = 6000, preset = 'veryfast', audio = null, server, outputs, workers: N = 2, runDir, retryMs = 3000, log = console.log }) {
  fs.mkdirSync(runDir, { recursive: true, mode: 0o700 });
  const say = (text) => log(`[${name}] ${redact(text, outputs)}`);
  const stage = createStage(), stats = { skipped: 0, fps: 0, speed: 0, filled: 0, writtenBefore: 0 }, abort = new AbortController();
  let state = DEFAULT_STATE, season = null, stopped = false, session = null, sessions = 0;

  // What to show: the map and what the controller and the director say, from the broadcast server.
  async function readMap() {
    try { const m = await (await fetch(`${server}/api/map`, { signal: AbortSignal.timeout(8000) })).json(); if (!m.error) stage.push(m, clock(), state); } catch { /* the picture holds what it has */ }
    try { const s = await (await fetch(`${server}/api/season`, { signal: AbortSignal.timeout(8000) })).json(); if (!s.error) season = s; } catch { /* only a line of text */ }
  }
  (async () => {
    while (!stopped) {
      try { const r = await fetch(`${server}/api/state?rev=${state.rev}&air=${state.air?.n ?? -1}`, { signal: abort.signal }); if (r.ok) state = await r.json(); else await sleep(2000); } catch { if (!stopped) await sleep(2000); }
    }
  })();
  const mapTimer = setInterval(readMap, 2500); readMap();

  // The destinations. Each has a file with its key that only we can read, so the key is on no command line.
  const pushers = outputs.map((out) => {
    const preset = path.join(runDir, `${name}-${out.name}-${process.pid}.ffpreset`), p = { name: out.name, state: 'connecting', child: null, failures: 0, timer: null };
    if (!out.file) fs.writeFileSync(preset, presetText(out), { mode: 0o600 });
    // out.file: a recording on this machine instead of a platform, to try the stream without any key.
    const to = out.file ? ['-y', out.file] : ['-bsf:a', 'aac_adtstoasc', '-f', 'flv', '-flvflags', 'no_duration_filesize', '-fpre', preset, out.url];
    p.start = () => {
      const child = p.child = spawn('ffmpeg', ['-hide_banner', '-loglevel', 'error', '-progress', 'pipe:1', '-f', 'mpegts', '-i', 'pipe:0', '-c', 'copy', ...to], { stdio: ['pipe', 'pipe', 'pipe'] });
      child.stdin.on('error', () => {}); // it closed its end: the exit below deals with it
      lines(child.stdout, (l) => { const m = /^total_size=(\d+)/.exec(l); if (m && Number(m[1]) > 0 && p.state !== 'live') { p.state = 'live'; p.failures = 0; say(`${out.name}: live`); } });
      lines(child.stderr, (l) => say(`${out.name}: ${l}`));
      child.on('exit', () => {
        if (p.child === child) p.child = null; if (stopped) return;
        p.state = 'retrying'; p.failures++; p.timer = setTimeout(p.start, Math.min(30000, retryMs * 2 ** Math.min(p.failures - 1, 4)));
      });
    };
    p.feed = (chunk) => {
      if (!p.child || p.child.stdin.destroyed) return;
      if (p.child.stdin.writableLength > MAX_BEHIND) { say(`${out.name}: not keeping up, reconnecting`); p.child.kill('SIGKILL'); p.child = null; return; }
      p.child.stdin.write(chunk);
    };
    p.stop = async () => {
      clearTimeout(p.timer); const child = p.child;
      if (child) { const gone = new Promise((ok) => child.on('exit', ok)); child.stdin.end(); await Promise.race([gone, sleep(3000)]); child.kill('SIGKILL'); }
      fs.rmSync(preset, { force: true });
    };
    p.start();
    return p;
  });

  function startSession() {
    const fifo = path.join(runDir, `${name}-${process.pid}-${++sessions}.fifo`);
    execFileSync('mkfifo', ['-m', '600', fifo]);
    // Our own end of the pipe: with it open, the workers' opening never waits for ffmpeg, and closing it lets go a worker stuck writing to an ffmpeg that died.
    const me = { fifo, holder: fs.openSync(fifo, fs.constants.O_RDWR | fs.constants.O_NONBLOCK), turn: new Int32Array(new SharedArrayBuffer(4)), opened: 0, start: null, n: 0, last: -1, sent: new Array(N).fill(null), dead: false };
    const fail = (why) => { if (me.dead) return; say(why); endSession(me); if (!stopped) setTimeout(() => { if (!stopped) startSession(); }, 2000); };
    me.enc = spawn('ffmpeg', encoderArgs({ width, height, fps, bitrate, preset, fifo, audio }), { stdio: ['ignore', 'pipe', 'pipe', 'pipe'] });
    me.enc.stdout.on('data', (chunk) => { for (const p of pushers) p.feed(chunk); });
    lines(me.enc.stderr, (l) => { if (!l.includes('Thread message queue blocking')) say(`encoder: ${l}`); }); // that one only says the frames come as fast as it encodes them
    lines(me.enc.stdio[3], (l) => { const m = /^(speed|dup_frames)=\s*([\d.]+)/.exec(l); if (m) stats[m[1] === 'speed' ? 'speed' : 'filled'] = Number(m[2]); });
    me.enc.on('exit', (code) => fail(`the encoder stopped (${code}); starting it again`));
    me.pool = Array.from({ length: N }, () => new Worker(new URL('./render-worker.mjs', import.meta.url), { workerData: { width, height, fifo, turn: me.turn.buffer } }));
    me.allOpen = new Promise((ok) => { for (const w of me.pool) { w.on('message', (m) => { if (m.type === 'open' && ++me.opened === N) ok(); if (m.type === 'error') fail(`a render worker failed: ${m.message}`); }); w.on('error', (e) => fail(`a render worker failed: ${e.message}`)); w.postMessage({ type: 'open' }); } });
    me.timer = setInterval(() => tick(me), 2);
    session = me;
  }
  function endSession(me) {
    if (me.dead) return; me.dead = true;
    clearInterval(me.timer); stats.writtenBefore += Math.max(0, Atomics.load(me.turn, 0));
    Atomics.store(me.turn, 0, -1); Atomics.notify(me.turn, 0);
    me.enc.kill('SIGKILL');
    me.allOpen.then(() => { fs.closeSync(me.holder); for (const w of me.pool) w.terminate(); fs.rmSync(me.fifo, { force: true }); }); // not before every worker has the pipe open, or one would wait for ever to open it
  }

  // Called many times a frame. When the clock reaches a new frame's time and a worker can take it, that frame is
  // drawn as the war is at that very time; when the workers are all busy the frame is skipped and ffmpeg fills it in.
  function tick(me) {
    if (me.dead || me.opened < N) return;
    if (me.start == null) me.start = clock();
    const due = Math.floor((clock() - me.start) * fps); if (due === me.last) return;
    me.last = due;
    if (me.n - Atomics.load(me.turn, 0) > N) { stats.skipped++; return; } // every worker is drawing and one more frame is waiting
    const w = me.n % N, scene = stage.scene(me.start + due / fps, state), msg = { n: me.n++, scene: null, extra: { season } };
    if (scene) { const { doc, ...rest } = scene; msg.scene = rest; if (me.sent[w] !== doc) { me.sent[w] = doc; msg.doc = doc; } }
    me.pool[w].postMessage(msg);
  }

  const written = () => stats.writtenBefore + (session && !session.dead ? Math.max(0, Atomics.load(session.turn, 0)) : 0);
  let mark = { at: clock(), written: 0 };
  const statTimer = setInterval(() => { const now = clock(), w = written(); stats.fps = (w - mark.written) / (now - mark.at); mark = { at: now, written: w }; }, 1000);

  startSession();
  return {
    // fps: frames drawn a second (target is the stream's rate). skipped: frames not drawn because the workers were busy.
    // filled: frames ffmpeg has repeated to keep the rate. speed: the encoder against the clock, 1 when it keeps up.
    status: () => ({ width, height, target: fps, fps: Math.round(stats.fps * 10) / 10, written: written(), skipped: stats.skipped, filled: stats.filled, speed: stats.speed, destinations: pushers.map((p) => ({ name: p.name, state: p.state })) }),
    async stop() {
      if (stopped) return; stopped = true;
      abort.abort(); clearInterval(mapTimer); clearInterval(statTimer);
      if (session) endSession(session);
      await Promise.all(pushers.map((p) => p.stop()));
      if (session) await Promise.race([session.allOpen, sleep(2000)]);
    },
  };
}
