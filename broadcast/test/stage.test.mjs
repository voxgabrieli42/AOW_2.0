import test from 'node:test';
import assert from 'node:assert/strict';
import { createStage } from '../public/shared/stage.js';
import { DEFAULT_STATE, applyPatch } from '../public/shared/state.js';
import { world, army, battle } from './fixtures.mjs';

// Runs the stage like the broadcast does, frame by frame, and gives back every scene.
function run(stage, from, to, state = DEFAULT_STATE, fps = 60) {
  const scenes = [];
  for (let i = 0; from + i / fps <= to; i++) scenes.push(stage.scene(from + i / fps, state));
  return scenes;
}
const far = (cam, x, y) => Math.hypot(cam.x - x, cam.y - y);

test('before the map has been read there is no scene', () => {
  assert.equal(createStage().scene(0, DEFAULT_STATE), null);
});

test('the camera settles on the battle being fought', () => {
  const stage = createStage();
  stage.push(world({ battles: [battle(1, 1, 'fight')] }), 0, DEFAULT_STATE); // Place1 at (500, 500)
  const last = run(stage, 0, 6).at(-1);
  assert.equal(last.shot.key, 'battle:1');
  assert.ok(far(last.cam, 500, 500) < 1, `camera at ${last.cam.x}, ${last.cam.y}`);
  assert.ok(Math.abs(last.cam.radius - 75) < 1, `radius ${last.cam.radius}`);
});

test('the controller\'s zoom brings the picture closer', () => {
  const stage = createStage();
  stage.push(world({ battles: [battle(1, 1, 'fight')] }), 0, DEFAULT_STATE);
  const last = run(stage, 0, 6, applyPatch(DEFAULT_STATE, { zoom: 2 })).at(-1);
  assert.ok(Math.abs(last.cam.radius - 37.5) < 1, `radius ${last.cam.radius}`);
});

test('when the next battle is across the map the picture dips to dark and comes back there', () => {
  const stage = createStage();
  stage.push(world({ seq: 1, battles: [battle(1, 0, 'fight')] }), 0, DEFAULT_STATE);  // Place0 at (100, 100)
  stage.push(world({ seq: 2, battles: [battle(2, 3, 'fight')] }), 10, DEFAULT_STATE); // Place3 at (900, 900); shown from t = 20
  run(stage, 0, 19.9);
  const cut = run(stage, 20, 20.8);
  assert.ok(Math.max(...cut.map((s) => s.fade)) > 0.9, 'the picture went dark on the way');
  assert.equal(cut.at(-1).fade, 0, 'and is back');
  assert.ok(far(cut.at(-1).cam, 900, 900) < 5, `a glide would still be hundreds away: ${far(cut.at(-1).cam, 900, 900)}`);
  const dark = cut.find((s) => s.fade > 0.9);
  assert.ok(cut.filter((s) => s.fade < 0.5).every((s) => far(s.cam, 100, 100) < 60 || far(s.cam, 900, 900) < 60), 'while the picture can be seen, the camera is at one battle or the other');
  assert.ok(dark);
});

test('a shot nearby is glided to, without going dark', () => {
  const stage = createStage();
  const sites = world().sites.map((s) => (s.id === 1 ? { ...s, x: 180, y: 120 } : s)); // Place1 moved next to Place0
  stage.push(world({ seq: 1, sites, battles: [battle(1, 0, 'fight')] }), 0, DEFAULT_STATE);
  stage.push(world({ seq: 2, sites, battles: [battle(2, 1, 'fight')] }), 10, DEFAULT_STATE);
  run(stage, 0, 19.9);
  const glide = run(stage, 20, 23);
  assert.equal(Math.max(...glide.map((s) => s.fade)), 0);
  assert.ok(far(glide.at(-1).cam, 180, 120) < 2);
});

test('pressing "next shot" on the controller changes the shot', () => {
  const stage = createStage(), doc = world({ battles: [battle(1, 0, 'fight'), battle(2, 1, 'fight')] });
  stage.push(doc, 0, DEFAULT_STATE);
  const before = run(stage, 0, 1).at(-1).shot.key;
  const after = stage.scene(1.1, applyPatch(DEFAULT_STATE, { cut: true })).shot.key;
  assert.notEqual(after, before);
});

test('with a delay the stage shows the war as it was that long ago', () => {
  const stage = createStage(), slow = applyPatch(DEFAULT_STATE, { delaySeconds: 60 });
  for (let i = 0; i <= 12; i++) stage.push(world({ seq: i + 1, day: 100 + i, assets: [army('army-1', 1, i * 10, 0)] }), i * 10, slow);
  // now = 120: without delay the picture is leaving day 111 (one step behind); a minute more is six steps: day 105
  assert.equal(stage.scene(120, DEFAULT_STATE).doc.day, 111);
  assert.equal(stage.scene(120, slow).doc.day, 105);
});

test('an army the controller pinned is followed along its march, between the steps of the world', () => {
  const stage = createStage(), pin = applyPatch(DEFAULT_STATE, { mode: 'army', target: 'army-1' });
  stage.push(world({ seq: 1, assets: [army('army-1', 1, 100, 100, { mission: 'attack', target: 2 })] }), 0, pin);
  stage.push(world({ seq: 2, assets: [army('army-1', 1, 200, 100, { mission: 'attack', target: 2 })] }), 10, pin);
  const s = stage.scene(15, pin);
  assert.equal(s.shot.x, 150);
  assert.equal(s.armies.find((a) => a.id === 'army-1').x, 150);
});

test('a scene says since when its shot has been on air, so the card can come in after the camera', () => {
  const stage = createStage(), doc = world({ battles: [battle(1, 0, 'fight'), battle(2, 1, 'fight')] });
  stage.push(doc, 0, DEFAULT_STATE);
  const scenes = run(stage, 3, 20); // the first shot goes on air at 3, the cut time is 12 seconds
  assert.equal(scenes[0].since, 3);
  assert.equal(scenes.find((s) => s.now >= 10).since, 3);
  const second = scenes.find((s) => s.shot.key !== scenes[0].shot.key);
  assert.ok(Math.abs(second.since - 15) < 0.05, `the second shot went on air at ${second.since}`);
  assert.equal(scenes.at(-1).since, second.since);
});

test('a stage told what is on air shows that, not what it would have chosen', () => {
  const stage = createStage(), doc = world({ battles: [battle(1, 0, 'fight')], assets: [army('army-1', 2, 880, 880, { mission: 'attack', target: 0 })] });
  stage.push(doc, 0, DEFAULT_STATE);
  assert.equal(stage.scene(0, DEFAULT_STATE).shot.kind, 'battle', 'left alone, it chooses the battle');
  const told = { ...DEFAULT_STATE, air: { key: 'march:2:0', n: 4 } };
  assert.equal(stage.scene(0.1, told).shot.key, 'march:2:0');
  assert.equal(stage.scene(30, told).shot.key, 'march:2:0', 'and it does not move on by itself');
});

test('told of a shot its map does not show yet, the stage holds the shot it has', () => {
  const stage = createStage();
  stage.push(world({ battles: [battle(1, 0, 'fight')] }), 0, DEFAULT_STATE);
  const first = stage.scene(0, { ...DEFAULT_STATE, air: { key: 'battle:1', n: 1 } });
  const held = stage.scene(1, { ...DEFAULT_STATE, air: { key: 'battle:99', n: 2 } });
  assert.deepEqual([held.shot.key, held.shot.x, held.shot.y], [first.shot.key, first.shot.x, first.shot.y]);
});

test('told of a shot it cannot show and having none, the stage shows the whole map', () => {
  const stage = createStage();
  stage.push(world(), 0, DEFAULT_STATE);
  assert.equal(stage.scene(0, { ...DEFAULT_STATE, air: { key: 'battle:99', n: 1 } }).shot.kind, 'overview');
});
