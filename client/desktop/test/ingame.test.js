'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const ingame = require('../lib/ingame');
const { keyFor, keyFile } = require('../lib/key');
const { launch } = require('../lib/launch');

const dir = () => fs.mkdtempSync(path.join(os.tmpdir(), 'aow-in-'));

test('the game is told where the player\'s things are, and never the key itself', () => {
  const d = dir(), opts = { fallback: path.join(d, 'keys'), platform: 'linux' }, key = keyFor('beta', opts), file = path.join(d, 'cache', 'ingame.json');
  assert.equal(fs.readFileSync(keyFile('beta', opts), 'utf8'), key);
  const env = ingame.write(file, { map: 'https://a.example.org', name: 'Ana', keyFile: keyFile('beta', opts), picture: '/x/map.png' });
  assert.deepEqual(env, { AOW_CLIENT: file });
  const said = fs.readFileSync(file, 'utf8');
  assert.deepEqual(JSON.parse(said), { v: 1, map: 'https://a.example.org', name: 'Ana', keyFile: keyFile('beta', opts), picture: '/x/map.png' });
  assert.ok(!said.includes(key));
});

test('the game starts with it, and with the player\'s own surroundings', () => {
  let got; const spawnImpl = (exe, args, o) => { got = { args, env: o.env }; return { pid: 1, unref() {} }; };
  launch({ current: { dir: '/m', exe: 'MeitouClient' }, name: 'Ana', kenshiDir: '/k', ingame: { AOW_CLIENT: '/c/ingame.json' }, env: { HOME: '/h' }, spawnImpl });
  assert.deepEqual(got.env, { HOME: '/h', AOW_CLIENT: '/c/ingame.json', KENSHI_PATH: '/k' });
  launch({ current: { dir: '/m', exe: 'MeitouClient' }, name: 'Ana', env: { HOME: '/h' }, spawnImpl });
  assert.deepEqual(got.env, { HOME: '/h' });
});
