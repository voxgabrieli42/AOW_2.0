import test from 'node:test';
import assert from 'node:assert/strict';
import { createCanvas } from '@napi-rs/canvas';
import { drawFrame, layoutOf } from '../public/shared/render.js';
import { createStage } from '../public/shared/stage.js';
import { DEFAULT_STATE, applyPatch } from '../public/shared/state.js';
import { world, army, battle } from './fixtures.mjs';

// Draws the scene at `now` and gives the canvas's pixels back.
function picture(W, H, doc, now = 8, state = DEFAULT_STATE, tweak = (s) => s) {
  const stage = createStage(), canvas = createCanvas(W, H), ctx = canvas.getContext('2d');
  if (doc) stage.push(doc, 0, state);
  let scene = null; for (let t = 0; t <= now; t += 1 / 30) scene = stage.scene(t, state);
  drawFrame(ctx, W, H, scene && tweak(scene), null);
  const data = canvas.data();
  return { pixel: (x, y) => [...data.subarray((Math.round(y) * W + Math.round(x)) * 4, (Math.round(y) * W + Math.round(x)) * 4 + 3)], data, L: layoutOf(W, H) };
}
// How many pixels inside a box differ between two pictures of the same size.
function changed(a, b, W, box) {
  let n = 0;
  for (let y = Math.round(box.y); y < box.y + box.h; y += 2) for (let x = Math.round(box.x); x < box.x + box.w; x += 2) { const i = (y * W + x) * 4; if (a.data[i] !== b.data[i] || a.data[i + 1] !== b.data[i + 1] || a.data[i + 2] !== b.data[i + 2]) n++; }
  return n;
}
const war = () => world({
  battles: [battle(1, 1, 'fight', { notes: [{ day: 100, text: 'The fight for Place1 began at once' }] })],
  assets: [army('army-1', 1, 480, 500, { mission: 'attack', target: 1, general: 'Draven Ironwell' }), army('army-2', 2, 500, 500), { kind: 'caravan', id: 'caravan-1-2', faction: 1, partner: 2, x: 520, y: 480, site: 0, guard: true, path: [0, 1] }],
  events: [{ id: 1, day: 100, type: 'captured', category: 'conquest', title: 'Reds took Place2 from Blues', region: 'heartland', site: 2, x: 900, y: 100, factions: [1, 2] }],
});

test('both shapes of picture are drawn from a full war without breaking', () => {
  for (const [W, H] of [[1920, 1080], [720, 1280]]) assert.doesNotThrow(() => picture(W, H, war()), `${W}x${H}`);
});

test('before the map has been read, and with a map that has nothing in it, there is still a picture', () => {
  assert.doesNotThrow(() => picture(1920, 1080, null));
  assert.doesNotThrow(() => picture(720, 1280, world({ sites: [], factions: [], wars: [] })));
  assert.doesNotThrow(() => picture(1920, 1080, { v: 1, day: 1, seq: 1, size: 1000 }));
});

test('the battle on air has its card in the lower third; with the card switched off that corner is map', () => {
  const on = picture(1920, 1080, war()), off = picture(1920, 1080, war(), 8, applyPatch(DEFAULT_STATE, { layers: { card: false } }));
  assert.ok(changed(on, off, 1920, on.L.card) > 20000, 'the card fills its box');
  assert.equal(changed(on, off, 1920, { x: 1000, y: 300, w: 400, h: 300 }), 0, 'and nothing else changes');
});

test('the army the picture follows is drawn where the map puts it, in its nation\'s colour', () => {
  const pin = applyPatch(DEFAULT_STATE, { mode: 'army', target: 'army-1', layers: { card: false, nations: false } });
  const doc = world({ assets: [army('army-1', 1, 480, 500)] }), p = picture(1920, 1080, doc, 8, pin);
  // followed, the army is in the middle of the map box; its banner hangs just above the spot, in the Reds' #c0392b
  const { focus: map } = p.L, around = [];
  for (let dy = 20; dy < 60; dy += 2) around.push(p.pixel(map.x + map.w / 2 - 24, map.y + map.h / 2 - dy).join());
  assert.ok(around.includes('192,57,43'), `no red banner above the spot: ${[...new Set(around)].join(' | ')}`);
});

test('a cut darkens the map and leaves the header and the news to be read', () => {
  const lit = picture(1920, 1080, war()), cut = picture(1920, 1080, war(), 8, DEFAULT_STATE, (s) => ({ ...s, fade: 1 }));
  const { L } = lit;
  assert.deepEqual(cut.pixel(L.focus.x + L.focus.w / 2, L.focus.y + 40), [10, 6, 6], 'the map is dark');
  assert.equal(changed(lit, cut, 1920, { x: 0, y: L.ticker.y + 2, w: 1920, h: L.ticker.h - 4 }), 0, 'the news is as it was');
  assert.deepEqual(cut.pixel(L.head.x + 4, L.head.y + 30), lit.pixel(L.head.x + 4, L.head.y + 30));
});

test('the tall picture keeps the map, the card and the news apart', () => {
  const { L } = picture(720, 1280, war());
  assert.ok(L.map.y + L.map.h <= L.card.y, 'the card starts under the map');
  assert.ok(L.card.y + L.card.h <= L.ticker.y, 'and ends above the news');
  assert.ok(L.ticker.y + L.ticker.h <= 1280);
});

test('a nation with a long name does not run into the numbers of its side on the battle card', () => {
  const long = war(); long.battles[0].sides[1] = { ...long.battles[0].sides[1], name: 'Southern Eastern Northern Torak Heirs of the Great Desert', dead: { ...long.battles[0].sides[1].dead, cut: 208 }, wounded: 133 };
  const short = war(); short.battles[0].sides[1] = { ...long.battles[0].sides[1], name: 'Blues' };
  const a = picture(1920, 1080, long), b = picture(1920, 1080, short), { card } = a.L, u = a.L.u;
  // the second side's row; its right half holds the losses and the troops, which must read the same whatever the name
  const numbers = { x: card.x + card.w * 0.56, y: card.y + (112 + 52 - 6) * u, w: card.w * 0.44 - 26 * u, h: 30 * u };
  assert.equal(changed(a, b, 1920, numbers), 0);
  assert.ok(changed(a, b, 1920, { x: card.x + 60 * u, y: numbers.y, w: card.w * 0.3, h: numbers.h }) > 50, 'the names themselves do differ');
});
