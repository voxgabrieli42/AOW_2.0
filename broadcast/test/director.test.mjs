import test from 'node:test';
import assert from 'node:assert/strict';
import { shotsOf, createDirector, shotByKey } from '../public/shared/director.js';
import { world, army, battle } from './fixtures.mjs';

const AUTO = { mode: 'auto', target: null, cutSeconds: 12 };

test('a battle being fought is shown before a march, and a march before the whole map', () => {
  const doc = world({
    assets: [army('army-1', 1, 150, 150, { mission: 'attack', site: 0, target: 2 })],
    battles: [battle(7, 1, 'fight')],
  });
  const kinds = shotsOf(doc).map((s) => s.kind);
  assert.deepEqual(kinds, ['battle', 'march', 'overview']);
});

test('a battle shot looks at the place it is fought for', () => {
  const [shot] = shotsOf(world({ battles: [battle(7, 1, 'fight')] }));
  assert.equal(shot.key, 'battle:7');
  assert.equal(shot.x, 500);
  assert.equal(shot.y, 500);
});

test('the fight outranks the parley, and the bigger battle outranks the smaller', () => {
  const small = battle(1, 0, 'fight'); small.sides[0].troops = 20; small.sides[1].troops = 10;
  const doc = world({ battles: [battle(3, 2, 'parley'), small, battle(2, 1, 'fight')] });
  assert.deepEqual(shotsOf(doc).filter((s) => s.kind === 'battle').map((s) => s.key), ['battle:2', 'battle:1', 'battle:3']);
});

test('a battle that is over is not a shot', () => {
  const doc = world({ battles: [battle(7, 1, 'over', { result: { winner: 1, day: 100, how: 'took the place' } })] });
  assert.deepEqual(shotsOf(doc).map((s) => s.kind), ['overview']);
});

test('a march shot frames the army and the place it marches on', () => {
  const doc = world({ assets: [army('army-1', 1, 100, 100, { mission: 'attack', site: 0, target: 2 })] }); // target: Place2 at (900, 100)
  const shot = shotsOf(doc).find((s) => s.kind === 'march');
  assert.equal(shot.x, 500);
  assert.equal(shot.y, 100);
  assert.ok(shot.radius >= 400, `radius ${shot.radius} must reach both ends, 400 away from the middle`);
});

test('armies of one nation marching on the same place share one shot', () => {
  const doc = world({ assets: [
    army('army-1', 1, 100, 100, { mission: 'attack', target: 2 }),
    army('army-2', 1, 120, 100, { mission: 'siege', target: 2 }),
    army('army-3', 2, 800, 800, { mission: 'attack', target: 0 }),
  ] });
  const marches = shotsOf(doc).filter((s) => s.kind === 'march');
  assert.equal(marches.length, 2);
  assert.deepEqual(marches.find((s) => s.armies.includes('army-1')).armies, ['army-1', 'army-2']);
});

test('armies standing idle and caravans are not worth a shot', () => {
  const doc = world({ assets: [army('army-1', 1, 100, 100), { kind: 'caravan', id: 'caravan-1-2', faction: 1, partner: 2, x: 300, y: 300, site: 0, guard: true, path: [0, 1] }] });
  assert.deepEqual(shotsOf(doc).map((s) => s.kind), ['overview']);
});

test('the whole map is always there to fall back on, and frames all of it', () => {
  const shot = shotsOf(world()).at(-1);
  assert.deepEqual({ kind: shot.kind, x: shot.x, y: shot.y, radius: shot.radius }, { kind: 'overview', x: 500, y: 500, radius: 500 });
});

test('the director holds a shot for the cut time, then moves to the next battle', () => {
  const doc = world({ battles: [battle(1, 0, 'fight'), battle(2, 1, 'fight')] });
  const d = createDirector();
  const first = d.pick(doc, 0, AUTO).key;
  assert.equal(d.pick(doc, 11, AUTO).key, first, 'still inside the 12 seconds');
  const second = d.pick(doc, 12.5, AUTO).key;
  assert.notEqual(second, first);
  assert.deepEqual([first, second].sort(), ['battle:1', 'battle:2']);
});

test('with one battle and one march, the director comes back to the battle', () => {
  const doc = world({ battles: [battle(1, 1, 'fight')], assets: [army('army-1', 1, 100, 100, { mission: 'attack', target: 2 })] });
  const d = createDirector(), seen = [];
  for (let t = 0; t < 80; t += 13) seen.push(d.pick(doc, t, AUTO).kind);
  assert.equal(seen[0], 'battle');
  assert.ok(seen.includes('march'), `marches get their turn: ${seen}`);
  assert.ok(seen.filter((k) => k === 'battle').length > seen.filter((k) => k === 'overview').length, `battles get more time than the whole map: ${seen}`);
});

test('a fight that breaks out interrupts a march, but never before four seconds', () => {
  const quiet = world({ assets: [army('army-1', 1, 100, 100, { mission: 'attack', target: 2 })] });
  const war = { ...quiet, battles: [battle(9, 1, 'fight')] };
  const d = createDirector();
  assert.equal(d.pick(quiet, 0, AUTO).kind, 'march');
  assert.equal(d.pick(war, 2, AUTO).kind, 'march', 'too soon to cut');
  assert.equal(d.pick(war, 5, AUTO).key, 'battle:9');
});

test('a shot that stops existing is left at once', () => {
  const d = createDirector();
  assert.equal(d.pick(world({ battles: [battle(1, 1, 'fight')] }), 0, AUTO).key, 'battle:1');
  assert.equal(d.pick(world(), 1, AUTO).kind, 'overview');
});

test('pinned to a battle, the director stays on it past the cut time', () => {
  const doc = world({ battles: [battle(1, 0, 'fight'), battle(2, 1, 'parley')] });
  const d = createDirector(), pin = { mode: 'battle', target: 2, cutSeconds: 12 };
  assert.equal(d.pick(doc, 0, pin).key, 'battle:2');
  assert.equal(d.pick(doc, 60, pin).key, 'battle:2');
});

test('pinned to a battle that has ended, the director goes back to choosing by itself', () => {
  const doc = world({ battles: [battle(1, 0, 'fight')] });
  assert.equal(createDirector().pick(doc, 0, { mode: 'battle', target: 2, cutSeconds: 12 }).key, 'battle:1');
});

test('pinned to an army, the shot follows that army, idle or not', () => {
  const doc = world({ battles: [battle(1, 0, 'fight')], assets: [army('army-5', 2, 640, 320)] });
  const shot = createDirector().pick(doc, 0, { mode: 'army', target: 'army-5', cutSeconds: 12 });
  assert.deepEqual({ key: shot.key, x: shot.x, y: shot.y }, { key: 'army:army-5', x: 640, y: 320 });
});

test('overview mode shows the whole map even during a battle', () => {
  const doc = world({ battles: [battle(1, 0, 'fight')] });
  assert.equal(createDirector().pick(doc, 0, { mode: 'overview', target: null, cutSeconds: 12 }).kind, 'overview');
});

test('free mode looks where the controller points', () => {
  const shot = createDirector().pick(world(), 0, { mode: 'free', target: null, cutSeconds: 12, free: { x: 250, y: 750, radius: 120 } });
  assert.deepEqual({ kind: shot.kind, x: shot.x, y: shot.y, radius: shot.radius }, { kind: 'free', x: 250, y: 750, radius: 120 });
});

test('next() cuts to another shot right away, whatever the clock says', () => {
  const doc = world({ battles: [battle(1, 0, 'fight'), battle(2, 1, 'fight')] });
  const d = createDirector();
  const first = d.pick(doc, 0, AUTO).key;
  d.next();
  assert.notEqual(d.pick(doc, 1, AUTO).key, first);
});

test('a shot can be found again by its key, on another copy of the map', () => {
  const doc = world({ battles: [battle(7, 1, 'fight')], assets: [army('army-1', 1, 100, 100, { mission: 'attack', target: 2 }), army('army-5', 2, 640, 320)] });
  assert.equal(shotByKey(doc, 'battle:7', AUTO).x, 500);
  assert.deepEqual(shotByKey(doc, 'march:1:2', AUTO).armies, ['army-1']);
  assert.deepEqual([shotByKey(doc, 'army:army-5', AUTO).x, shotByKey(doc, 'army:army-5', AUTO).y], [640, 320]);
  assert.equal(shotByKey(doc, 'overview', AUTO).radius, 500);
  assert.equal(shotByKey(doc, 'free', { ...AUTO, free: { x: 1, y: 2, radius: 30 } }).radius, 30);
});

test('a key for something this copy of the map does not have gives nothing', () => {
  const doc = world();
  for (const key of ['battle:7', 'march:1:2', 'army:army-5', 'nonsense', '', null, undefined]) assert.equal(shotByKey(doc, key, AUTO), null, String(key));
});
