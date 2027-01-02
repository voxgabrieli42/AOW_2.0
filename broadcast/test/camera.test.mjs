import test from 'node:test';
import assert from 'node:assert/strict';
import { stepCamera, project, fit, needsCut } from '../public/shared/camera.js';

const near = (a, b, eps, msg) => assert.ok(Math.abs(a - b) <= eps, `${msg ?? ''} ${a} is not within ${eps} of ${b}`);

test('the camera moves towards the shot and gets there', () => {
  let cam = { x: 0, y: 0, radius: 500 };
  const first = stepCamera(cam, { x: 100, y: 0, radius: 100 }, 1 / 60);
  assert.ok(first.x > 0 && first.x < 100, `one frame moves part of the way: ${first.x}`);
  for (let i = 0; i < 600; i++) cam = stepCamera(cam, { x: 100, y: 0, radius: 100 }, 1 / 60);
  near(cam.x, 100, 0.01); near(cam.radius, 100, 0.01);
});

test('the camera moves the same at 30 and at 60 frames a second', () => {
  const to = { x: 400, y: 200, radius: 80 };
  let a = { x: 0, y: 0, radius: 500 }, b = { ...a };
  for (let i = 0; i < 60; i++) a = stepCamera(a, to, 1 / 60);
  for (let i = 0; i < 30; i++) b = stepCamera(b, to, 1 / 30);
  near(a.x, b.x, 0.001, 'x'); near(a.y, b.y, 0.001, 'y'); near(a.radius, b.radius, 0.001, 'radius');
});

test('zooming is even: halfway through, the radius is the geometric middle, not the arithmetic one', () => {
  // from 400 to 100: when x has covered half its way, the radius is 200 (halved once), not 250
  let cam = { x: 0, y: 0, radius: 400 };
  const to = { x: 100, y: 0, radius: 100 };
  while (cam.x < 50) cam = stepCamera(cam, to, 1 / 240);
  near(cam.radius, 200, 2);
});

test('a camera that has no place yet starts on the shot', () => {
  const cam = stepCamera(null, { x: 5, y: 6, radius: 7 }, 1 / 60);
  assert.deepEqual([cam.x, cam.y, cam.radius], [5, 6, 7]);
});

test('the camera starts gently: the first frame covers less ground than the tenth', () => {
  const to = { x: 300, y: 0, radius: 100 }, xs = [];
  let cam = { x: 0, y: 0, radius: 100 };
  for (let i = 0; i < 10; i++) { cam = stepCamera(cam, to, 1 / 60); xs.push(cam.x); }
  assert.ok(xs[0] < xs[9] - xs[8], `first step ${xs[0]}, tenth step ${xs[9] - xs[8]}`);
});

test('a shot far across the map is cut to, a shot nearby is glided to', () => {
  const cam = { x: 100, y: 100, radius: 75 };
  assert.equal(needsCut(cam, { x: 900, y: 900, radius: 75 }), true);
  assert.equal(needsCut(cam, { x: 180, y: 120, radius: 75 }), false);
  assert.equal(needsCut(cam, { x: 500, y: 500, radius: 500 }), false, 'pulling back to the whole map keeps the place in view');
  assert.equal(needsCut(null, { x: 1, y: 1, radius: 75 }), false);
});

test('the middle of the shot lands in the middle of the box, and its radius reaches the short edge', () => {
  const box = { x: 100, y: 50, w: 1000, h: 600 }, cam = { x: 500, y: 500, radius: 100 };
  assert.deepEqual(project(cam, box, 500, 500), [600, 350]);
  assert.deepEqual(project(cam, box, 500, 400), [600, 50], 'one radius up is the top edge of a box 600 high');
  assert.deepEqual(project(cam, box, 600, 500), [900, 350]);
});

test('zoom from the controller narrows the shot, within limits', () => {
  assert.equal(fit({ x: 1, y: 2, radius: 200 }, 2).radius, 100);
  assert.equal(fit({ x: 1, y: 2, radius: 200 }, 0.5).radius, 400);
  assert.equal(fit({ x: 1, y: 2, radius: 30 }, 4).radius, 20, 'never closer than 20');
  assert.equal(fit({ x: 1, y: 2, radius: 500 }, 0.25).radius, 700, 'never further than 700');
});
