import test from 'node:test';
import assert from 'node:assert/strict';
import { createTimeline } from '../public/shared/timeline.js';
import { world, army } from './fixtures.mjs';

const at = (seq, x, y, more = {}) => world({ seq, day: 100 + seq, assets: [army('army-1', 1, x, y, more)] });
const one = (frame) => frame.armies.find((a) => a.id === 'army-1');

test('between two steps of the world an army is drawn part of the way', () => {
  const tl = createTimeline();
  tl.push(at(1, 100, 100), 0);
  tl.push(at(2, 200, 300), 10);
  const a = one(tl.at(5));
  assert.equal(a.x, 150);
  assert.equal(a.y, 200);
  assert.equal(a.moving, true);
});

test('before the first step and after the last, an army stands where that step put it', () => {
  const tl = createTimeline();
  tl.push(at(1, 100, 100), 0);
  tl.push(at(2, 200, 300), 10);
  assert.deepEqual([one(tl.at(-5)).x, one(tl.at(-5)).y], [100, 100]);
  assert.deepEqual([one(tl.at(99)).x, one(tl.at(99)).y], [200, 300]);
  assert.equal(one(tl.at(99)).moving, false);
});

test('asking again without a new step of the world changes nothing', () => {
  const tl = createTimeline();
  tl.push(at(1, 100, 100), 0);
  tl.push(at(1, 100, 100), 3); // the same seq, polled again
  tl.push(at(1, 100, 100), 6);
  tl.push(at(2, 200, 100), 10);
  assert.equal(one(tl.at(5)).x, 150, 'the march spans the 10 seconds between steps, not the 4 since the last poll');
});

test('the picture runs one step behind the news, so there is always somewhere to march to', () => {
  const tl = createTimeline();
  tl.push(at(1, 100, 100), 0);
  tl.push(at(2, 200, 100), 10);
  assert.equal(tl.playhead(10), 0, 'at the moment step 2 arrives, the picture starts leaving step 1');
  assert.equal(one(tl.at(tl.playhead(15))).x, 150);
});

test('a delay asked for by the broadcaster is added on top', () => {
  const tl = createTimeline();
  tl.push(at(1, 100, 100), 0);
  tl.push(at(2, 200, 100), 10);
  assert.equal(tl.playhead(100, 60), 30);
});

test('the document shown is the one of the step being left, with the armies moved', () => {
  const tl = createTimeline();
  tl.push(at(1, 100, 100), 0);
  tl.push(at(2, 200, 100), 10);
  assert.equal(tl.at(5).doc.seq, 1);
  assert.equal(tl.at(10).doc.seq, 2);
  assert.equal(tl.at(50).doc.seq, 2);
});

test('an army that is gone in the next step fades out, and a new one fades in', () => {
  const tl = createTimeline();
  tl.push(world({ seq: 1, assets: [army('army-1', 1, 100, 100)] }), 0);
  tl.push(world({ seq: 2, assets: [army('army-2', 2, 700, 700)] }), 10);
  const mid = tl.at(5);
  assert.equal(mid.armies.find((a) => a.id === 'army-1').alpha, 0.5);
  assert.equal(mid.armies.find((a) => a.id === 'army-2').alpha, 0.5);
  assert.equal(mid.armies.find((a) => a.id === 'army-2').x, 700, 'a new army does not slide in from anywhere');
  assert.deepEqual(tl.at(10).armies.map((a) => [a.id, a.alpha]), [['army-2', 1]]);
});

test('an army leaves a trail of where it has been, oldest first', () => {
  const tl = createTimeline();
  tl.push(at(1, 100, 100), 0);
  tl.push(at(2, 200, 100), 10);
  tl.push(at(3, 300, 100), 20);
  assert.deepEqual(one(tl.at(25)).trail, [[100, 100], [200, 100], [300, 100]]);
  assert.deepEqual(one(tl.at(15)).trail, [[100, 100], [200, 100], [250, 100]], 'the trail ends where the army is drawn');
});

test('with nothing known yet there is no frame', () => {
  assert.equal(createTimeline().at(0), null);
});

test('old steps are forgotten, but never the ones the picture still needs', () => {
  const tl = createTimeline({ keep: 3 });
  for (let i = 1; i <= 10; i++) tl.push(at(i, i * 10, 0), i * 10);
  assert.equal(tl.at(95).doc.seq, 9);
  assert.equal(one(tl.at(95)).x, 95);
  assert.equal(tl.at(0).doc.seq, 8, 'the oldest step kept is the third from the end');
});
