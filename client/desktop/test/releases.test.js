'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { rid, compare, parse, newest, fetchReleases } = require('../lib/releases');

const asset = (v, r) => ({ name: `Meitou-${v}-${r}.zip`, browser_download_url: `https://example.invalid/${v}/${r}.zip`, size: 10, digest: 'sha256:' + '0'.repeat(64) });
const rel = (tag, { pre = false, draft = false, rids = ['win-x64', 'linux-x64'] } = {}) => ({ tag_name: tag, name: tag, prerelease: pre, draft, published_at: '2026-12-01T00:00:00Z', body: `notes ${tag}`, html_url: `https://github.com/x/y/releases/tag/${tag}`, assets: rids.map((r) => asset(tag.replace(/^v/, ''), r)) });

test('platform names match Meitou\'s asset names', () => {
  assert.equal(rid('win32', 'x64'), 'win-x64');
  assert.equal(rid('linux', 'x64'), 'linux-x64');
  assert.equal(rid('darwin', 'arm64'), 'osx-arm64');
  assert.equal(rid('freebsd', 'x64'), null);
});

test('versions order like Meitou\'s tags', () => {
  const sorted = ['0.15.3', '0.15.2', '0.15.3-nightly.20261214', '0.15.3-nightly.20261214.2', '0.9.9', '0.15.3-nightly.20261213', '1.0.0'].sort(compare);
  assert.deepEqual(sorted, ['0.9.9', '0.15.2', '0.15.3-nightly.20261213', '0.15.3-nightly.20261214', '0.15.3-nightly.20261214.2', '0.15.3', '1.0.0']);
  assert.equal(compare('0.16.0', '0.16.0'), 0);
});

test('only game releases, newest first; drafts and launcher releases left out', () => {
  const list = parse([rel('launcher-v1.2.0'), rel('v0.15.1'), rel('v0.15.2'), rel('v0.16.0', { draft: true }), rel('v0.15.3-nightly.20261214', { pre: true })]);
  assert.deepEqual(list.map((r) => r.version), ['0.15.3-nightly.20261214', '0.15.2', '0.15.1']);
  assert.equal(list[1].assets[0].digest, 'sha256:' + '0'.repeat(64));
});

test('the newest installable release for the channel and platform', () => {
  const list = parse([rel('v0.15.3-nightly.20261214', { pre: true }), rel('v0.15.2', { rids: ['linux-x64'] }), rel('v0.15.1')]);
  assert.equal(newest(list, { channel: 'stable', platform: 'win-x64' }).version, '0.15.1');
  assert.equal(newest(list, { channel: 'stable', platform: 'linux-x64' }).version, '0.15.2');
  assert.equal(newest(list, { channel: 'nightly', platform: 'win-x64' }).version, '0.15.3-nightly.20261214');
  assert.equal(newest(list, { channel: 'stable', platform: 'win-x64' }).asset.name, 'Meitou-0.15.1-win-x64.zip');
  assert.equal(newest(list, { platform: 'osx-arm64' }), null);
});

test('the list is cached with its ETag; an unchanged list (304) costs nothing and keeps the cache', async () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-rel-')), cacheFile = path.join(dir, 'releases.json');
  const seen = [];
  const answer = (status, body, etag) => ({ status, ok: status >= 200 && status < 300, headers: new Headers(etag ? { etag } : {}), json: async () => body });
  let mode = 'fresh';
  const fetchImpl = async (url, { headers }) => {
    seen.push({ url, inm: headers['if-none-match'] ?? null });
    if (mode === 'fresh') return answer(200, [rel('v0.15.2'), rel('v0.15.1')], '"abc"');
    if (mode === 'same') return answer(304, null);
    if (mode === 'limited') return answer(403, { message: 'rate limit' });
    throw new TypeError('fetch failed');
  };
  let r = await fetchReleases({ repository: 'VlcekM/MeitouClient', cacheFile, fetchImpl });
  assert.equal(r.problem, null); assert.equal(r.releases[0].version, '0.15.2');
  assert.match(seen[0].url, /^https:\/\/api\.github\.com\/repos\/VlcekM\/MeitouClient\/releases\?per_page=100&page=1$/);
  mode = 'same'; r = await fetchReleases({ repository: 'VlcekM/MeitouClient', cacheFile, fetchImpl });
  assert.equal(seen[1].inm, '"abc"'); assert.equal(r.releases.length, 2); assert.equal(r.problem, null);
  mode = 'limited'; r = await fetchReleases({ repository: 'VlcekM/MeitouClient', cacheFile, fetchImpl });
  assert.match(r.problem, /403; showing the last list/); assert.equal(r.releases.length, 2);
  mode = 'down'; r = await fetchReleases({ repository: 'VlcekM/MeitouClient', cacheFile, fetchImpl });
  assert.match(r.problem, /not reachable/); assert.equal(r.releases.length, 2);
  r = await fetchReleases({ repository: 'someone/else', cacheFile, fetchImpl }); // another repository's cache is not used
  assert.equal(r.releases.length, 0);
});
