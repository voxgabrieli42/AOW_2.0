import test from 'node:test';
import assert from 'node:assert/strict';
import { DEFAULT_STATE, applyPatch } from '../public/shared/state.js';

test('a change from the controller is taken and numbered', () => {
  const next = applyPatch(DEFAULT_STATE, { mode: 'overview' });
  assert.equal(next.mode, 'overview');
  assert.equal(next.rev, DEFAULT_STATE.rev + 1);
});

test('a patch that changes nothing keeps the number, so nobody is woken for it', () => {
  assert.equal(applyPatch(DEFAULT_STATE, { mode: DEFAULT_STATE.mode }).rev, DEFAULT_STATE.rev);
  assert.equal(applyPatch(DEFAULT_STATE, {}).rev, DEFAULT_STATE.rev);
});

test('an unknown mode is refused and the old one stays', () => {
  assert.equal(applyPatch(DEFAULT_STATE, { mode: 'explode' }).mode, 'auto');
});

test('numbers are kept inside what the stage can show', () => {
  const s = applyPatch(DEFAULT_STATE, { zoom: 99, cutSeconds: 1, delaySeconds: -5 });
  assert.deepEqual([s.zoom, s.cutSeconds, s.delaySeconds], [4, 4, 0]);
  const t = applyPatch(DEFAULT_STATE, { zoom: 0.01, cutSeconds: 9999, delaySeconds: 9999 });
  assert.deepEqual([t.zoom, t.cutSeconds, t.delaySeconds], [0.25, 120, 900]);
});

test('what is not a number does not become one', () => {
  const s = applyPatch(DEFAULT_STATE, { zoom: 'big', cutSeconds: null, delaySeconds: NaN });
  assert.deepEqual([s.zoom, s.cutSeconds, s.delaySeconds], [DEFAULT_STATE.zoom, DEFAULT_STATE.cutSeconds, DEFAULT_STATE.delaySeconds]);
});

test('layers are switched one by one, and only the ones that exist', () => {
  const s = applyPatch(DEFAULT_STATE, { layers: { ticker: false, backdoor: true } });
  assert.equal(s.layers.ticker, false);
  assert.equal(s.layers.territory, true, 'the others stay as they were');
  assert.equal('backdoor' in s.layers, false);
});

test('the free camera stays on the map', () => {
  const s = applyPatch(DEFAULT_STATE, { mode: 'free', free: { x: -50, y: 5000, radius: 3 } });
  assert.deepEqual(s.free, { x: 0, y: 1000, radius: 20 });
});

test('a pinned target is an army id or a battle number, nothing else', () => {
  assert.equal(applyPatch(DEFAULT_STATE, { mode: 'army', target: 'army-146599' }).target, 'army-146599');
  assert.equal(applyPatch(DEFAULT_STATE, { mode: 'battle', target: 102148 }).target, 102148);
  assert.equal(applyPatch(DEFAULT_STATE, { target: { $ne: 1 } }).target, null);
  assert.equal(applyPatch(DEFAULT_STATE, { target: 'x'.repeat(500) }).target, null);
});

test('keys nobody knows are dropped, and a patch that is no object changes nothing', () => {
  assert.equal('admin' in applyPatch(DEFAULT_STATE, { admin: true }), false);
  assert.deepEqual(applyPatch(DEFAULT_STATE, 'mode=free'), DEFAULT_STATE);
  assert.deepEqual(applyPatch(DEFAULT_STATE, null), DEFAULT_STATE);
});

test('"cut" asks for the next shot: every press is a new number even though nothing else changed', () => {
  const a = applyPatch(DEFAULT_STATE, { cut: true });
  const b = applyPatch(a, { cut: true });
  assert.equal(a.cuts, DEFAULT_STATE.cuts + 1);
  assert.equal(b.cuts, DEFAULT_STATE.cuts + 2);
  assert.ok(b.rev > a.rev && a.rev > DEFAULT_STATE.rev);
});
