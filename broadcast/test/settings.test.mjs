import test from 'node:test';
import assert from 'node:assert/strict';
import { renditionsFrom } from '../lib/renditions.mjs';
import { announcement } from '../lib/announce.mjs';

test('left alone, the wide picture is 1080p at 60 frames a second and the tall one 720x1280 at 30', () => {
  const r = renditionsFrom({});
  assert.deepEqual([r.wide.width, r.wide.height, r.wide.fps, r.wide.bitrate], [1920, 1080, 60, 6000]);
  assert.deepEqual([r.tall.width, r.tall.height, r.tall.fps, r.tall.bitrate], [720, 1280, 30, 3500]);
  assert.equal(r.wide.preset, 'veryfast');
});

test('the wide picture can be asked for in 720p, at another rate and bitrate', () => {
  const { wide } = renditionsFrom({ BROADCAST_WIDE_SIZE: '1280x720', BROADCAST_WIDE_FPS: '30', BROADCAST_WIDE_KBPS: '4500', BROADCAST_WIDE_WORKERS: '3', BROADCAST_X264_PRESET: 'superfast' });
  assert.deepEqual([wide.width, wide.height, wide.fps, wide.bitrate, wide.workers, wide.preset], [1280, 720, 30, 4500, 3, 'superfast']);
});

test('sizes and rates that make no sense leave the usual ones', () => {
  for (const env of [{ BROADCAST_WIDE_SIZE: '4k' }, { BROADCAST_WIDE_SIZE: '99999x9' }, { BROADCAST_WIDE_SIZE: '1281x721' }, { BROADCAST_WIDE_SIZE: '720x1280' }, { BROADCAST_WIDE_FPS: '500' }, { BROADCAST_WIDE_FPS: 'fast' }, { BROADCAST_WIDE_KBPS: '-1' }, { BROADCAST_WIDE_WORKERS: '64' }, { BROADCAST_X264_PRESET: 'veryfast -f null; rm' }]) {
    const { wide } = renditionsFrom(env);
    assert.deepEqual([wide.width, wide.height, wide.fps, wide.bitrate, wide.workers, wide.preset], [1920, 1080, 60, 6000, 2, 'veryfast'], JSON.stringify(env));
  }
});

test('without a Discord webhook there is nothing to announce', () => {
  assert.equal(announcement({ BROADCAST_WATCH_URLS: 'https://twitch.tv/x' }), null);
});

test('the announcement goes only to a Discord webhook address', () => {
  for (const url of ['https://example.test/api/webhooks/1/abc', 'http://discord.com/api/webhooks/1/abc', 'https://discord.com.evil.test/api/webhooks/1/abc', 'https://discord.com/api/users/1']) assert.equal(announcement({ BROADCAST_DISCORD_WEBHOOK: url }), null, url);
  assert.equal(announcement({ BROADCAST_DISCORD_WEBHOOK: 'https://discord.com/api/webhooks/123/abc-DEF_1' }).url, 'https://discord.com/api/webhooks/123/abc-DEF_1');
});

test('the announcement says where to watch and pings nobody', () => {
  const a = announcement({ BROADCAST_DISCORD_WEBHOOK: 'https://discord.com/api/webhooks/123/abc', BROADCAST_WATCH_URLS: 'https://youtube.com/@aow/live, https://twitch.tv/aow javascript:alert(1)' });
  assert.ok(a.body.content.includes('https://youtube.com/@aow/live'));
  assert.ok(a.body.content.includes('https://twitch.tv/aow'));
  assert.equal(a.body.content.includes('javascript:'), false, 'only web addresses are passed on');
  assert.deepEqual(a.body.allowed_mentions, { parse: [] });
});

test('words of your own replace the usual ones, cut to what Discord takes', () => {
  const a = announcement({ BROADCAST_DISCORD_WEBHOOK: 'https://discord.com/api/webhooks/123/abc', BROADCAST_DISCORD_TEXT: 'La guerra empieza @everyone ' + 'x'.repeat(3000) });
  assert.ok(a.body.content.startsWith('La guerra empieza'));
  assert.ok(a.body.content.length <= 2000);
});
