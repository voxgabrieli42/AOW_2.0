'use strict';
// Meitou's GitHub releases, read the way Meitou's own launcher reads them (MeitouClient docs/launcher.md, "Releases"):
// - game releases are tagged v<version>, launcher releases launcher-v<version> (ignored here);
// - nightlies are pre-releases, v<X.Y.Z>-nightly.<yyyymmdd>[.n];
// - the game for a platform is the asset Meitou-<version>-<rid>.zip, with GitHub's digest sha256:<hex> when listed;
// - the list comes from the REST API without a token (60 an hour per address), so page 1 is asked with the last ETag
//   and an unchanged list (304) costs nothing.
// This client's own releases are read the same way (kind 'client'): client-v<version>, ArtOfWarOnline-<version>-<rid>.zip.
const fs = require('node:fs');
const path = require('node:path');
const { writeJson } = require('./settings');

const PAGE = 100, MAX_PAGES = 20;

function rid(platform = process.platform, arch = process.arch) {
  const os = { win32: 'win', linux: 'linux', darwin: 'osx' }[platform];
  const cpu = { x64: 'x64', arm64: 'arm64' }[arch];
  return os && cpu ? `${os}-${cpu}` : null;
}

// Semantic-version order, enough for Meitou's tags: 0.15.2 < 0.15.3-nightly.20261214 < 0.15.3-nightly.20261214.2 < 0.15.3
function compare(a, b) {
  const split = (v) => { const i = v.indexOf('-'); return i < 0 ? [v, null] : [v.slice(0, i), v.slice(i + 1)]; };
  const [ca, pa] = split(a), [cb, pb] = split(b);
  const na = ca.split('.').map(Number), nb = cb.split('.').map(Number);
  for (let i = 0; i < Math.max(na.length, nb.length); i++) { const d = (na[i] || 0) - (nb[i] || 0); if (d) return Math.sign(d); }
  if (pa === pb) return 0;
  if (pa === null) return 1;
  if (pb === null) return -1;
  const xa = pa.split('.'), xb = pb.split('.');
  for (let i = 0; i < Math.max(xa.length, xb.length); i++) {
    if (xa[i] === undefined) return -1;
    if (xb[i] === undefined) return 1;
    const da = /^\d+$/.test(xa[i]), db = /^\d+$/.test(xb[i]);
    if (da && db) { const d = Number(xa[i]) - Number(xb[i]); if (d) return Math.sign(d); continue; }
    if (da !== db) return da ? -1 : 1;
    if (xa[i] !== xb[i]) return xa[i] < xb[i] ? -1 : 1;
  }
  return 0;
}

const KINDS = {
  meitou: { tag: /^v(\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)$/, file: (version, platform) => `Meitou-${version}-${platform}.zip` },
  client: { tag: /^client-v(\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)$/, file: (version, platform) => `ArtOfWarOnline-${version}-${platform}.zip` },
};

// GitHub's JSON array → the releases of one kind, newest first.
function parse(list, kind = 'meitou') {
  const out = [];
  for (const r of Array.isArray(list) ? list : []) {
    if (!r || r.draft) continue;
    const m = KINDS[kind].tag.exec(r.tag_name ?? '');
    if (!m) continue; // launcher-v…, or anything else
    out.push({
      kind, tag: r.tag_name, version: m[1], title: r.name || r.tag_name, prerelease: !!r.prerelease,
      published: r.published_at ?? null, notes: typeof r.body === 'string' ? r.body : '', page: r.html_url ?? null,
      assets: (r.assets ?? []).map((a) => ({ name: a.name, url: a.browser_download_url, size: a.size ?? 0, digest: a.digest ?? null })),
    });
  }
  return out.sort((a, b) => compare(b.version, a.version));
}

const assetFor = (release, platform) => release.assets.find((a) => a.name === KINDS[release.kind ?? 'meitou'].file(release.version, platform)) ?? null;

// The newest release this platform can install on this channel.
function newest(releases, { channel = 'stable', platform = rid() } = {}) {
  for (const r of releases) {
    if (r.prerelease && channel !== 'nightly') continue;
    const asset = assetFor(r, platform);
    if (asset) return { ...r, asset };
  }
  return null;
}

// One version, whatever channel it came out on: a server's players all need its own.
function exact(releases, version, platform = rid()) {
  const r = releases.find((x) => x.version === version), asset = r && assetFor(r, platform);
  return asset ? { ...r, asset } : null;
}

// Every page of the release list, with the ETag cache. fetchImpl is fetch (Node 18+ and Electron have it).
async function fetchReleases({ repository, kind = 'meitou', cacheFile, fetchImpl = fetch, userAgent = 'art-of-war-client', signal, api = process.env.AOW_GITHUB_API || 'https://api.github.com' }) { // AOW_GITHUB_API: a stand-in GitHub for tests
  let cached = null;
  try { cached = JSON.parse(fs.readFileSync(cacheFile, 'utf8')); } catch { /* first time */ }
  if (cached?.repository !== repository) cached = null;
  let problem = null, body = cached?.body ?? null;
  try {
    const pages = []; let etag = null;
    for (let page = 1; page <= MAX_PAGES; page++) {
      const headers = { accept: 'application/vnd.github+json', 'user-agent': userAgent };
      if (page === 1 && cached?.etag) headers['if-none-match'] = cached.etag;
      const res = await fetchImpl(`${api}/repos/${repository}/releases?per_page=${PAGE}&page=${page}`, { headers, signal });
      if (page === 1 && res.status === 304) break;
      if (!res.ok) { problem = `GitHub answered ${res.status}${body ? '; showing the last list' : ''}`; pages.length = 0; break; }
      if (page === 1) etag = res.headers.get('etag');
      const list = await res.json();
      pages.push(...list);
      if (list.length < PAGE) break;
    }
    if (pages.length) {
      body = pages;
      fs.mkdirSync(path.dirname(cacheFile), { recursive: true });
      writeJson(cacheFile, { repository, etag, body });
    }
  } catch (e) {
    problem = `GitHub not reachable (${e.message})${body ? '; showing the last list' : ''}`;
  }
  return { releases: parse(body ?? [], kind), problem };
}

module.exports = { rid, compare, parse, newest, exact, assetFor, fetchReleases };
