import test from 'node:test';
import assert from 'node:assert/strict';
import net from 'node:net';
import { createWorld } from '../src/sim.js';
import { Bridge, PROTOCOL, proofFor } from '../src/bridge.js';
import { Players, ensureSeason } from '../src/players.js';
import { startMapServer } from '../src/mapapi.js';
import { Rcon, packet, packets } from '../src/rcon.js';
import { Inside } from '../src/inside.js';
import { MeitouWatch } from '../src/meitou.js';
import { Council } from '../src/council.js';
import { listenSomewhere } from './ports.js';

const KEY = 'ab'.repeat(32), T1 = '1'.repeat(64), T2 = '2'.repeat(64), A = `key_${'a'.repeat(32)}`, B = `key_${'b'.repeat(32)}`;
const code = (c) => (e) => e.code === c;

function setup({ council = false } = {}) {
  const ref = { w: createWorld({ seed: 3, startFactions: 3, bots: 0 }) }, clock = { t: 1_700_000_000_000 }, now = () => clock.t, getWorld = () => ref.w;
  ensureSeason(ref.w, { now: now() });
  const bridge = new Bridge({ getWorld, key: KEY, now }), room = council ? new Council({ bridge, getWorld, now }) : null;
  const pass = (ms) => { for (let left = ms; left > 0; left -= 5000) { clock.t += Math.min(left, 5000); room?.tick(); bridge.tick(); } };
  return { ref, clock, pass, bridge, council: room, players: new Players({ getWorld, bridge, now, founding: null, council: room }) };
}

// Meitou's console as far as the watch uses it: the password first, then commands; a long answer is cut into packets of 3900 bytes,
// and the empty packet after a command comes back when all of it is written.
async function console_(answers, { password = 'secret' } = {}) {
  const seen = [], sockets = new Set();
  const server = await listenSomewhere((port) => net.createServer((s) => {
    sockets.add(s); s.on('close', () => sockets.delete(s)); s.on('error', () => {});
    const feed = packets(); let ok = false;
    s.on('data', (d) => { for (const p of feed(d)) {
      if (p.type === 3) { ok = p.text === password; s.write(packet(p.id, 0, '')); s.write(packet(ok ? p.id : -1, 2, '')); if (!ok) s.end(); continue; }
      if (!ok) return s.end();
      if (p.type === 0) { s.write(packet(p.id, 0, '')); continue; }
      seen.push(p.text); const text = answers(p.text); if (text == null) continue; // no answer at all
      for (let i = 0; i === 0 || i < text.length; i += 3900) s.write(packet(p.id, 0, text.slice(i, i + 3900)));
    } });
  }).listen(port, '127.0.0.1'));
  return { port: server.address().port, seen, stop: () => { for (const s of sockets) s.destroy(); server.close(); } };
}
const seat = (identity, name, more = {}) => ({ seat: 1, identity, name, faction: 'clan_1', ping: 20, host: false, connected: true, muted: false, ...more });

test('rcon: commands one at a time, long answers whole, and a refused password or a silent server say so', async () => {
  const long = 'x'.repeat(10000), c = await console_((q) => (q === 'long' ? long : q === 'silence' ? null : `you said ${q}`));
  try {
    const r = new Rcon({ port: c.port, password: () => 'secret', timeout: 300 });
    assert.deepEqual(await Promise.all([r.command('one'), r.command('long'), r.command('two')]), ['you said one', long, 'you said two']);
    await assert.rejects(new Rcon({ port: c.port, password: 'no' }).command('help'), /wrong RCON password/);
    await assert.rejects(new Rcon({ port: c.port, password: () => null }).command('help'), /no RCON password yet/);
    await assert.rejects(new Rcon({ port: 1, password: 'secret' }).command('help'), /ECONNREFUSED/);
    assert.equal(await r.command('again'), 'you said again', 'the connection is kept'); r.close();
    assert.equal(await r.command('after'), 'you said after', 'and opened again when it has gone'); r.close();
  } finally { c.stop(); }
});

test('meitou: the console tells who plays; a short cut is not leaving, and a server that is gone has nobody', async () => {
  const { players, bridge, clock, ref } = setup(); let here = [seat('', 'server', { host: true })], broken = false, c = await console_((q) => (q === 'players --json' ? (broken ? null : JSON.stringify(here)) : ''));
  const rcon = new Rcon({ port: c.port, password: 'secret', timeout: 200 }), watch = new MeitouWatch({ bridge, rcon, now: () => clock.t, log: () => {} });
  const look = async (ms = 3000) => { clock.t += ms; await watch.look(); }, online = () => [...(ref.w.accounts?.values() ?? [])].filter((a) => a.online).map((a) => `${a.name}=${a.uid.slice(0, 5)}`);
  try {
    await look(); assert.equal(watch.up, true); assert.deepEqual(online(), [], 'the server itself is not a player');
    here.push(seat(A, 'Cao'), seat(B, 'Cao'), seat('not an id!', 'Nobody'), seat(`key_${'c'.repeat(32)}`, 'Away', { connected: false }));
    await look(); assert.deepEqual(online(), ['Cao=key_a', 'Cao=key_b']); assert.equal(players.me('Cao', T1).player.online, true);
    here[1].connected = false; await look(); await look(); assert.equal(online().length, 2, 'six seconds away is not gone');
    here[1] = seat(A, 'Cao Cao'); await look(); assert.deepEqual(online(), ['Cao Cao=key_a', 'Cao=key_b'], 'back under another name');
    here.splice(1, 1); for (let i = 0; i < 4; i++) await look(); assert.deepEqual(online(), ['Cao=key_b']);
    broken = true; await look(); assert.equal(online().length, 1, 'one missed answer is nothing'); await look(12000); assert.deepEqual(online(), []); assert.equal(watch.up, false);
    broken = false; await look(); assert.deepEqual(online(), ['Cao=key_b'], 'and all of them again when it is back');
  } finally { watch.stop(); c.stop(); }
});

test('council: without a game server, a player with the client open may choose who they are and command', () => {
  const { players, ref, pass } = setup({ council: true });
  const me = players.me('Cao', T1); assert.equal(me.player.online, true); assert.equal(me.player.council, true); assert.throws(() => players.realm('Cao', T1), code('no_character'));
  const c = players.play(T1, { name: 'Cao', newName: 'Liu Bei', faction: { choice: 'found', name: 'Shu' } }).character, f = ref.w.factions.get(c.faction.id);
  assert.ok(players.realm('Cao', T1)); assert.equal(f.online, true);
  assert.throws(() => players.me('Cao', T2), code('name_owned')); assert.equal(players.me('Meng', T2).player.online, true);
  pass(60000); players.me('Cao', T1); pass(60000); // Cao keeps asking, Meng closed the client
  const left = [...ref.w.accounts.values()]; assert.deepEqual(left.map((a) => [a.name, a.online]), [['Cao', true]], 'who only looked in leaves nothing behind');
  pass(90000); assert.equal(f.online, false, 'the nation of a ruler who left sleeps'); assert.equal(ref.w.accounts.size, 1);
  assert.equal(players.me('Cao', T1).characters[0].name, 'Liu Bei'); assert.equal(f.online, true);
});

test('council: two newcomers under one name are two, and the name goes to the first who plays', () => {
  const { players, ref } = setup({ council: true });
  players.me('Cao', T1); players.me('Cao', T2); assert.equal(ref.w.accounts.size, 2);
  players.play(T2, { name: 'Cao', newName: 'Cao Cao' });
  assert.throws(() => players.me('Cao', T1), code('name_owned'));
  assert.equal(players.me('Meng De', T1).player.online, true, 'the other takes another name, with the same account'); assert.equal(ref.w.accounts.size, 2);
});

test('council: it closes when a game server connects, and the player goes on there with the same character', () => {
  const { players, bridge, ref, pass } = setup({ council: true });
  const { character } = players.play(T1, { name: 'Cao', newName: 'Liu Bei', faction: { choice: 'found', name: 'Shu' } }), f = ref.w.factions.get(character.faction.id); players.me('Meng', T2);
  const game = new Inside(bridge, 'meitou-rcon'); game.set([]); pass(5000);
  const away = players.me('Cao', T1); assert.deepEqual([away.player.online, away.player.council], [false, false]); assert.equal(f.online, false);
  assert.throws(() => players.realm('Cao', T1), code('offline')); assert.deepEqual([...ref.w.accounts.values()].map((a) => a.name), ['Cao']);
  game.set([{ uid: A, name: 'Cao' }]); assert.equal(players.me('Cao', T1).player.online, true);
  players.play(T1, { name: 'Cao', character: character.id }); assert.ok(players.realm('Cao', T1)); assert.deepEqual([...ref.w.accounts.keys()], [A]); assert.equal(f.online, true);
  game.close(); pass(5000); // the game server goes down: back to the council, as the same player
  assert.equal(players.me('Cao', T1).player.council, true); assert.ok(players.realm('Cao', T1)); assert.deepEqual([...ref.w.accounts.keys()], [A]);
});

test('council: a player who takes another name keeps their character, also one who first played in the game', () => {
  const { players, bridge, ref, pass } = setup({ council: true });
  const { character } = players.play(T1, { name: 'Cao', newName: 'Liu Bei', faction: { choice: 'found', name: 'Shu' } });
  const me = players.me('Cao Cao', T1); assert.equal(me.characters[0].id, character.id); assert.equal(me.player.online, true); assert.ok(players.realm('Cao Cao', T1)); assert.equal(ref.w.accounts.size, 1);
  assert.equal(players.me('Cao', T2).player.online, true, 'the name they left is free'); assert.throws(() => players.me('Cao Cao', T2), code('name_owned'));
  const game = new Inside(bridge, 'meitou-rcon'); game.set([{ uid: A, name: 'Cao Cao' }]); players.play(T1, { name: 'Cao Cao', character: character.id }); game.close(); pass(5000);
  assert.equal(players.me('Meng De', T1).characters[0].id, character.id); assert.equal(ref.w.accounts.get(A).name, 'Meng De');
});

test('council: a full one takes nobody else', () => {
  const { bridge, ref, clock } = setup(), room = new Council({ bridge, getWorld: () => ref.w, now: () => clock.t, most: 2 }), players = new Players({ getWorld: () => ref.w, bridge, now: () => clock.t, council: room });
  players.me('A1', T1); players.me('A2', T2);
  assert.equal(players.me('A3', '3'.repeat(64)).player.online, false); assert.equal(ref.w.accounts.size, 2); assert.equal(players.me('A1', T1).player.online, true);
});

test('council: a real game server over the bridge closes it too, and an unproven connection does not', () => {
  const { bridge, council } = setup({ council: true }), sent = []; assert.equal(council.isOpen, true);
  const s = bridge.connect({ send: (m) => sent.push(m), close: () => {} }); assert.equal(council.isOpen, true);
  bridge.receive(s, { t: 'auth', v: PROTOCOL, id: 'g', proof: proofFor(KEY, sent[0].nonce, 'g') }); assert.equal(council.isOpen, false);
});

test('behind our own door the request limit is per player, and nobody else can claim another address', async () => {
  const { ref } = setup(), ask = async (server, n, from) => { let last; for (let i = 0; i < n; i++) last = await fetch(`http://127.0.0.1:${server.address().port}/v1/regions`, { headers: from ? { 'x-forwarded-for': from } : {} }); return last; };
  for (const behindProxy of [true, false]) {
    const server = await listenSomewhere((port) => startMapServer({ getWorld: () => ref.w, port, behindProxy }));
    try {
      assert.equal((await ask(server, 1, '203.0.113.5')).headers.get('x-ratelimit-remaining'), '599'); await ask(server, 4, '203.0.113.5');
      assert.equal((await ask(server, 1, '10.9.9.9, 203.0.113.6')).headers.get('x-ratelimit-remaining'), behindProxy ? '599' : '594', 'only the last address, the one the door wrote, counts');
    } finally { server.close(); server.closeAllConnections?.(); }
  }
});
