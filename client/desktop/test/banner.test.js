'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { parts, html, GLYPHS } = require('../renderer/banner');

test('banner: every emblem of the server has its character', async () => {
  const { EMBLEMS } = await import('../../../strategic-server/src/banners.js');
  assert.deepEqual(Object.keys(GLYPHS).sort(), [...EMBLEMS].sort());
  assert.equal(new Set(Object.values(GLYPHS)).size, EMBLEMS.length);
});

test('banner: the one a nation chose', () => {
  const nation = { id: 9, colour: '#112233', banner: { id: 'white-tiger', field: '#DCD5C4', emblem: 'tiger', color: '#1F1510', stripe: '#8A6A3A' } };
  assert.deepEqual(parts(nation), { field: '#DCD5C4', glyph: '虎', ink: '#1F1510', stripe: '#8A6A3A' });
  assert.match(html(nation), /border-top:2px solid #8A6A3A/);
});

test('banner: without one, its colour and an emblem of its own', () => {
  assert.deepEqual(parts({ id: 1, colour: '#c9402c', banner: null }), { field: '#c9402c', glyph: '龍', ink: '#ecdfc2', stripe: null });
  assert.equal(parts({ id: 5, colour: '#d6cebc' }).ink, '#1f1510'); // dark on a light cloth
  assert.equal(parts({ id: 17, colour: '#c9402c' }).glyph, '龍'); // after the last emblem, the first again
  assert.deepEqual(parts(undefined), { field: '#8a6a3a', glyph: '', ink: '#ecdfc2', stripe: null });
});

test('banner: nothing but colours and known emblems from the server', () => {
  const bad = '"><img src=x onerror=alert(1)>';
  for (const n of [{ id: bad, colour: bad }, { id: 1, colour: '#fff', banner: { emblem: 'constructor', field: bad } }, { id: 1, banner: { emblem: 'sun', field: bad, color: bad, stripe: bad } }]) {
    assert.doesNotMatch(html(n), /img|onerror|\[/);
  }
});
