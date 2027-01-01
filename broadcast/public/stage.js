// The stage in a browser: the same picture the stream sends, drawn at 1920x1080 (or 720x1280 with ?layout=tall)
// and fitted to the window. Open it in OBS as a browser source, or share the tab in a Discord voice channel.
import { createStage } from '/shared/stage.js';
import { drawFrame } from '/shared/render.js';
import { DEFAULT_STATE } from '/shared/state.js';

const tall = new URLSearchParams(location.search).get('layout') === 'tall', W = tall ? 720 : 1920, H = tall ? 1280 : 1080;
const canvas = document.getElementById('stage'), ctx = canvas.getContext('2d', { alpha: false });
canvas.width = W; canvas.height = H; if (tall) canvas.classList.add('tall');
const stage = createStage(), now = () => performance.now() / 1000, sleep = (ms) => new Promise((ok) => setTimeout(ok, ms));
let state = DEFAULT_STATE, season = null;

async function readMap() {
  try { const m = await (await fetch('/api/map')).json(); if (!m.error) stage.push(m, now(), state); } catch { /* the next try is in a moment */ }
  try { const s = await (await fetch('/api/season')).json(); if (!s.error) season = s; } catch { /* the season is only a line of text */ }
}
async function follow() { // what the controller sets and what the director puts on air, the moment either changes
  for (;;) {
    try {
      const r = await fetch(`/api/state?rev=${state.rev}&air=${state.air?.n ?? -1}`);
      if (r.ok) state = await r.json(); else await sleep(2000);
    } catch { await sleep(2000); }
  }
}
function frame() { drawFrame(ctx, W, H, stage.scene(now(), state), { season }); requestAnimationFrame(frame); }

readMap(); setInterval(readMap, 2500); follow(); requestAnimationFrame(frame);
