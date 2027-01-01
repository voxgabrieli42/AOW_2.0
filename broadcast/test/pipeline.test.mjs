// The whole way, with the real ffmpeg: frames drawn by the workers, encoded, and received over RTMP by a server
// on this machine (ffmpeg listening), small and short so that it takes seconds. Nothing leaves the machine.
import test from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { spawn, execFileSync } from 'node:child_process';
import { createBroadcastServer } from '../server.mjs';
import { startPipeline } from '../lib/pipeline.mjs';
import { world, army, battle } from './fixtures.mjs';
import { listen, freePort } from './net.mjs';
import { tmp } from './tmp.mjs';

const until = async (what, ms) => { for (const end = Date.now() + ms; Date.now() < end;) { const v = await what(); if (v) return v; await new Promise((ok) => setTimeout(ok, 100)); } return null; };

async function stageServer(t) {
  const doc = world({ battles: [battle(1, 1, 'fight')], assets: [army('army-1', 1, 480, 500, { mission: 'attack', target: 1 })] });
  const map = http.createServer((req, res) => { res.writeHead(200, { 'content-type': 'application/json' }); res.end(JSON.stringify(req.url.startsWith('/v1/season') ? { n: 1, secondsLeft: 1 } : doc)); });
  const mapUrl = await listen(map), server = createBroadcastServer({ map: mapUrl, token: 'test-token-0123456789', dataDir: tmp(), pollMs: 200, tickMs: 50 });
  const url = await listen(server);
  t.after(() => { for (const s of [map, server]) { s.closeAllConnections?.(); s.close(); } });
  return url;
}
// An RTMP server for one stream: ffmpeg listening, writing what it gets to a file. It says so if the key is not the one expected.
function receiver(t, dir, port, key) {
  const file = path.join(dir, `rx-${port}.flv`); let log = '';
  const child = spawn('ffmpeg', ['-hide_banner', '-loglevel', 'verbose', '-listen', '1', '-f', 'flv', '-i', `rtmp://127.0.0.1:${port}/live/${key}`, '-c', 'copy', '-y', file], { stdio: ['ignore', 'ignore', 'pipe'] });
  child.stderr.on('data', (c) => { log += c; });
  const done = new Promise((ok) => child.on('exit', ok));
  t.after(() => child.kill('SIGKILL'));
  return { file, done, log: () => log };
}
const probe = (file) => JSON.parse(execFileSync('ffprobe', ['-v', 'error', '-count_frames', '-show_entries', 'stream=codec_name,width,height,r_frame_rate,nb_read_frames', '-of', 'json', file], { encoding: 'utf8' })).streams;

test('the picture reaches a destination as H.264 with sound, at the size and rate asked for, and its key is never shown', { timeout: 90000 }, async (t) => {
  const server = await stageServer(t), dir = tmp(), port = await freePort(), KEY = 'SECRETKEY-q1w2e3?s=1', lines = [];
  const rx = receiver(t, dir, port, KEY);
  await new Promise((ok) => setTimeout(ok, 800));
  const p = startPipeline({ name: 'wide', width: 320, height: 180, fps: 30, bitrate: 600, preset: 'ultrafast', server, workers: 2, runDir: dir, retryMs: 500, log: (l) => lines.push(l),
    outputs: [{ name: 'local', rendition: 'wide', url: `rtmp://127.0.0.1:${port}/live`, app: 'live', secret: KEY }] });
  t.after(() => p.stop());

  assert.ok(await until(() => p.status().destinations[0].state === 'live', 30000), `never went live: ${JSON.stringify(p.status())}\n${lines.join('\n')}`);
  const args = execFileSync('ps', ['-eo', 'args'], { encoding: 'utf8' }).split('\n').filter((l) => !l.includes('-listen')).join('\n'); // every command line but the test's own receiver, which is told the key to expect
  assert.ok(args.includes(`rtmp://127.0.0.1:${port}/live`), 'the pusher is running');
  assert.equal(args.includes('SECRETKEY'), false, 'the key is on no command line');

  const w0 = p.status().written, t0 = Date.now();
  await new Promise((ok) => setTimeout(ok, 3000));
  const rate = (p.status().written - w0) / ((Date.now() - t0) / 1000);
  assert.ok(rate > 26 && rate < 34, `frames keep to the clock: ${rate.toFixed(1)} a second, 30 asked for`);
  assert.ok(p.status().fps > 20, `most frames are drawn anew, not repeated: ${JSON.stringify(p.status())}`);

  await p.stop(); await Promise.race([rx.done, new Promise((ok) => setTimeout(ok, 8000))]);
  const streams = probe(rx.file), v = streams.find((s) => s.codec_name === 'h264');
  assert.deepEqual([v?.width, v?.height, v?.r_frame_rate], [320, 180, '30/1']);
  assert.ok(Number(v.nb_read_frames) >= 60, `${v.nb_read_frames} frames arrived`);
  assert.ok(streams.some((s) => s.codec_name === 'aac'), 'with sound');
  assert.equal(rx.log().includes('Unexpected stream'), false, 'the server got the key it expected');
  assert.equal((lines.join('\n') + JSON.stringify(p.status())).includes('SECRETKEY'), false, 'the key is in no log line and no status');
  assert.deepEqual(fs.readdirSync(dir).filter((f) => f.endsWith('.ffpreset') || f.endsWith('.fifo')), [], 'the key file and the pipe are cleaned up');
});

test('a destination that does not answer does not hold back the others, and is picked up when it comes', { timeout: 90000 }, async (t) => {
  const server = await stageServer(t), dir = tmp(), good = await freePort(), late = await freePort();
  assert.notEqual(good, late);
  const rx = receiver(t, dir, good, 'GOODKEY');
  await new Promise((ok) => setTimeout(ok, 800));
  const p = startPipeline({ name: 'wide', width: 320, height: 180, fps: 30, bitrate: 600, preset: 'ultrafast', server, workers: 1, runDir: dir, retryMs: 500, log: () => {},
    outputs: [{ name: 'late', rendition: 'wide', url: `rtmp://127.0.0.1:${late}/live`, app: 'live', secret: 'LATEKEY' }, { name: 'good', rendition: 'wide', url: `rtmp://127.0.0.1:${good}/live`, app: 'live', secret: 'GOODKEY' }] });
  t.after(() => p.stop());
  const state = (name) => p.status().destinations.find((d) => d.name === name).state;

  assert.ok(await until(() => state('good') === 'live', 30000), `the good one never went live: ${JSON.stringify(p.status())}`);
  assert.equal(state('late'), 'retrying');
  const rx2 = receiver(t, dir, late, 'LATEKEY'); // the other platform comes back
  assert.ok(await until(() => state('late') === 'live', 30000), `the late one was not picked up: ${JSON.stringify(p.status())}`);
  assert.equal(state('good'), 'live', 'and the first one never stopped');
  await p.stop(); await Promise.race([Promise.all([rx.done, rx2.done]), new Promise((ok) => setTimeout(ok, 8000))]);
  assert.ok(probe(rx2.file).some((s) => s.codec_name === 'h264'), 'the late one received picture');
});

test('the stream can be recorded to a file instead, to try it with no platform at all', { timeout: 60000 }, async (t) => {
  const server = await stageServer(t), dir = tmp(), file = path.join(dir, 'sample.mkv');
  const p = startPipeline({ name: 'wide', width: 320, height: 180, fps: 30, bitrate: 600, preset: 'ultrafast', server, workers: 1, runDir: dir, log: () => {}, outputs: [{ name: 'file', rendition: 'wide', file }] });
  t.after(() => p.stop());
  assert.ok(await until(() => p.status().destinations[0].state === 'live', 30000), JSON.stringify(p.status()));
  await new Promise((ok) => setTimeout(ok, 2500));
  await p.stop();
  const v = probe(file).find((s) => s.codec_name === 'h264');
  assert.deepEqual([v?.width, v?.height], [320, 180]);
  assert.ok(Number(v.nb_read_frames) >= 45, `${v.nb_read_frames} frames recorded`);
});
