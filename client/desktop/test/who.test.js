'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { offer, choice, about } = require('../renderer/who');
const { AowApi } = require('../lib/api');

const map = { factions: [
  { id: 1, name: 'Qi', open: true, places: 4, armies: 0 }, { id: 2, name: 'Chu', open: true, places: 2, armies: 1 },
  { id: 3, name: 'Qin', open: false, places: 9, armies: 3 }, { id: 4, name: 'Yan', open: true, places: 1, armies: 0 }] };
const me = (more) => ({ player: { online: true }, character: null, characters: [], most: 3, you: null, ...more });

test('who: nothing to choose while away', () => {
  assert.equal(offer({ ...me(), player: { online: false } }, map), null); assert.equal(offer(null, map), null);
});

test('who: a newcomer makes a character and may join a nation that takes people, one with a war table first', () => {
  const o = offer(me(), map);
  assert.deepEqual(o.nations.map((n) => n.name), ['Chu', 'Qi', 'Yan']); assert.equal(o.canCreate, true); assert.equal(o.settled, false);
  assert.equal(about(o.nations[0]), 'Chu · 2 places, 1 army in the field'); assert.equal(about(o.nations[2]), 'Yan · 1 place');
  assert.deepEqual(offer(me(), null).nations, [], 'the map has not come yet');
});

test('who: one who plays in a nation is settled; one with no nation, or not yet back in the field, is not', () => {
  const cao = { id: 7, name: 'Cao Cao', faction: { id: 1, name: 'Qi' }, save: 'x' }, lu = { id: 8, name: 'Lu Bu', faction: null };
  const playing = offer(me({ character: 7, characters: [cao, lu], you: { name: 'Cao Cao' } }), map); assert.equal(playing.settled, true); assert.equal(playing.now.id, 7);
  assert.equal(offer(me({ character: 8, characters: [cao, lu], you: { name: 'Lu Bu' } }), map).settled, false);
  const back = offer(me({ character: 7, characters: [cao, lu] }), map); // in the game under a new identity: they say who they are again
  assert.equal(back.settled, false); assert.equal(back.last, 7);
  assert.equal(offer(me({ characters: [cao, lu, { id: 9, name: 'Xu Chu' }] }), map).canCreate, false);
});

test('who: what each choice asks of the server', async () => {
  assert.deepEqual(choice({ newName: ' Liu Bei ' }), { character: null, newName: 'Liu Bei', faction: { choice: 'none' } });
  assert.deepEqual(choice({ newName: 'Liu Bei', nation: 2 }), { character: null, newName: 'Liu Bei', faction: { choice: 'join', id: 2 } });
  assert.deepEqual(choice({ character: 8, nation: 2 }), { character: 8, faction: { choice: 'join', id: 2 } });
  assert.deepEqual(choice({ character: 7 }), { character: 7, faction: { choice: 'keep' } });
  const sent = []; const api = new AowApi({ server: 'h:4043', name: 'Sun Wu', key: 'b'.repeat(64), fetchImpl: async (url, o) => { sent.push([url, o.method, JSON.parse(o.body)]); return new Response('{"created":true}'); } });
  await api.play(choice({ newName: 'Liu Bei', nation: 2 }));
  assert.deepEqual(sent, [['http://h:4043/v1/play', 'POST', { name: 'Sun Wu', character: null, newName: 'Liu Bei', faction: { choice: 'join', id: 2 } }]]);
});
