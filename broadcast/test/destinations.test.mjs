import test from 'node:test';
import assert from 'node:assert/strict';
import { destinationsFrom, redact, parseEnvFile, presetText } from '../lib/destinations.mjs';

test('with no keys there is nowhere to send to', () => {
  assert.deepEqual(destinationsFrom({}), []);
});

test('a YouTube key goes to YouTube\'s ingest, in the wide picture, and the key is kept apart from the address', () => {
  assert.deepEqual(destinationsFrom({ BROADCAST_YOUTUBE_KEY: 'abcd-1234' }), [{ name: 'youtube', rendition: 'wide', url: 'rtmp://a.rtmp.youtube.com/live2', app: 'live2', secret: 'abcd-1234' }]);
});

test('a Twitch key goes to Twitch\'s ingest, in the wide picture', () => {
  const [d] = destinationsFrom({ BROADCAST_TWITCH_KEY: 'live_99_xyz' });
  assert.deepEqual([d.name, d.rendition, d.url, d.app], ['twitch', 'wide', 'rtmp://live.twitch.tv/app', 'app']);
});

test('an ingest address of your own replaces the usual one, with or without the last slash', () => {
  const [a] = destinationsFrom({ BROADCAST_TWITCH_KEY: 'k', BROADCAST_TWITCH_URL: 'rtmp://mad.contribute.live-video.net/app/' });
  const [b] = destinationsFrom({ BROADCAST_TWITCH_KEY: 'k', BROADCAST_TWITCH_URL: 'rtmp://mad.contribute.live-video.net/app' });
  assert.equal(a.url, 'rtmp://mad.contribute.live-video.net/app');
  assert.deepEqual(b, a);
});

test('Instagram and TikTok give an address and a key each session, and get the tall picture', () => {
  const ds = destinationsFrom({
    BROADCAST_INSTAGRAM_URL: 'rtmps://live-upload.instagram.com:443/rtmp/', BROADCAST_INSTAGRAM_KEY: 'IGKEY?s_bl=1&s_sw=0',
    BROADCAST_TIKTOK_URL: 'rtmp://push.example.test/live', BROADCAST_TIKTOK_KEY: 'TTKEY',
  });
  assert.deepEqual(ds.map((d) => [d.name, d.rendition, d.url, d.app, d.secret]), [
    ['instagram', 'tall', 'rtmps://live-upload.instagram.com:443/rtmp', 'rtmp', 'IGKEY?s_bl=1&s_sw=0'],
    ['tiktok', 'tall', 'rtmp://push.example.test/live', 'live', 'TTKEY'],
  ]);
});

test('Instagram and TikTok without their address are left out, since nobody can guess it', () => {
  assert.deepEqual(destinationsFrom({ BROADCAST_INSTAGRAM_KEY: 'IGKEY', BROADCAST_TIKTOK_KEY: 'TTKEY' }), []);
});

test('spaces and line ends pasted around a key are not part of it, and an empty key is no key', () => {
  assert.equal(destinationsFrom({ BROADCAST_YOUTUBE_KEY: '  abcd \n' })[0].secret, 'abcd');
  assert.deepEqual(destinationsFrom({ BROADCAST_YOUTUBE_KEY: '   ' }), []);
});

test('a key with a line break inside is refused: it would write options of its own into the key file', () => {
  assert.deepEqual(destinationsFrom({ BROADCAST_YOUTUBE_KEY: 'abcd\nrtmp_app=evil' }), []);
  assert.deepEqual(destinationsFrom({ BROADCAST_YOUTUBE_KEY: 'abcd\r\nx=y' }), []);
  assert.deepEqual(destinationsFrom({ BROADCAST_YOUTUBE_KEY: 'k'.repeat(901) }), [], 'longer than a line of the key file can be');
});

test('only rtmp and rtmps addresses are sent to, and an address must name where on the server', () => {
  assert.deepEqual(destinationsFrom({ BROADCAST_TWITCH_KEY: 'k', BROADCAST_TWITCH_URL: 'file:///etc/passwd' }), []);
  assert.deepEqual(destinationsFrom({ BROADCAST_TIKTOK_KEY: 'k', BROADCAST_TIKTOK_URL: 'http://example.test/live' }), []);
  assert.deepEqual(destinationsFrom({ BROADCAST_TIKTOK_KEY: 'k', BROADCAST_TIKTOK_URL: 'rtmp://example.test' }), []);
  assert.deepEqual(destinationsFrom({ BROADCAST_TIKTOK_KEY: 'k', BROADCAST_TIKTOK_URL: 'rtmp://example.test/live app' }), []);
});

test('TikTok can be sent the wide picture instead when asked', () => {
  const [d] = destinationsFrom({ BROADCAST_TIKTOK_URL: 'rtmp://push.example.test/live', BROADCAST_TIKTOK_KEY: 'k', BROADCAST_TIKTOK_RENDITION: 'wide' });
  assert.equal(d.rendition, 'wide');
});

test('the key file tells ffmpeg the place on the server and the key, one to a line', () => {
  const [d] = destinationsFrom({ BROADCAST_INSTAGRAM_URL: 'rtmps://live-upload.instagram.com:443/rtmp/', BROADCAST_INSTAGRAM_KEY: 'IGKEY?s_bl=1&s_sw=0' });
  assert.equal(presetText(d), 'rtmp_app=rtmp\nrtmp_playpath=IGKEY?s_bl=1&s_sw=0\n');
});

test('a key never reaches the log', () => {
  const ds = destinationsFrom({ BROADCAST_YOUTUBE_KEY: 'abcd-1234', BROADCAST_TWITCH_KEY: 'live_99_xyz' });
  const line = 'Failed to open rtmp://a.rtmp.youtube.com/live2/abcd-1234 and rtmp://live.twitch.tv/app/live_99_xyz (key live_99_xyz)';
  const out = redact(line, ds);
  assert.equal(out.includes('abcd-1234'), false);
  assert.equal(out.includes('live_99_xyz'), false);
  assert.ok(out.includes('rtmp://a.rtmp.youtube.com/live2/'), 'the address without the key is still there to read');
});

test('the env file gives only the BROADCAST_ lines, quotes and comments handled', () => {
  const text = ['# services', 'DATABASE_URL=postgres://u:p@h/db', 'BROADCAST_YOUTUBE_KEY="abcd"', "export BROADCAST_TWITCH_KEY='xyz'", 'BROADCAST_EMPTY=', '  BROADCAST_WATCH_URL = https://example.test/live?a=b ', 'not a line'].join('\n');
  assert.deepEqual(parseEnvFile(text), { BROADCAST_YOUTUBE_KEY: 'abcd', BROADCAST_TWITCH_KEY: 'xyz', BROADCAST_EMPTY: '', BROADCAST_WATCH_URL: 'https://example.test/live?a=b' });
});
