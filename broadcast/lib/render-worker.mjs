// One of the threads that draw the stream's frames. It is told the scene of frame n, draws it, and writes its
// pixels into the pipe ffmpeg reads, but only when it is frame n's turn: several of these draw at once and the
// frames must still arrive in order. `turn` is the number of the next frame to be written, shared by all of them;
// -1 means the stream is being taken down.
import { parentPort, workerData } from 'node:worker_threads';
import fs from 'node:fs';
import { createCanvas } from '@napi-rs/canvas';
import { drawFrame } from '../public/shared/render.js';

const { width, height, fifo } = workerData, turn = new Int32Array(workerData.turn);
const canvas = createCanvas(width, height), ctx = canvas.getContext('2d');
let fd = null, doc = null;

parentPort.on('message', (m) => {
  try {
    if (m.type === 'open') { fd = fs.openSync(fifo, 'w'); return parentPort.postMessage({ type: 'open' }); }
    if (m.doc) doc = m.doc; // the map is sent only when the world has taken a step, not with every frame
    drawFrame(ctx, width, height, m.scene ? { ...m.scene, doc } : null, m.extra);
    const pixels = canvas.data();
    for (let t = Atomics.load(turn, 0); t !== m.n; t = Atomics.load(turn, 0)) { if (t < 0 || t > m.n) return; Atomics.wait(turn, 0, t, 200); }
    for (let off = 0; off < pixels.length;) off += fs.writeSync(fd, pixels, off, pixels.length - off);
    Atomics.store(turn, 0, m.n + 1); Atomics.notify(turn, 0);
  } catch (e) {
    Atomics.store(turn, 0, -1); Atomics.notify(turn, 0);
    parentPort.postMessage({ type: 'error', message: e.message });
  }
});
