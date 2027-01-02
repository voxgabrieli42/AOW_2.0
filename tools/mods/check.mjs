#!/usr/bin/env node
// Compares client/desktop/mods/catalogue.json with what the creators publish on GitHub.
//   node tools/mods/check.mjs                 each package: still the same file, and whether there is a newer one
//   node tools/mods/check.mjs --take storage  puts the newest of that package in the catalogue. Try it before you give it to players (docs/platform/MODS.md)
// GITHUB_TOKEN is used when it is set: without one GitHub answers 60 questions an hour.
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { unzip } from '../../server/meitou.mjs';

const FILE = new URL('../../client/desktop/mods/catalogue.json', import.meta.url), catalogue = JSON.parse(fs.readFileSync(FILE, 'utf8'));
const headers = { 'user-agent': 'art-of-war-mods', accept: 'application/vnd.github+json', ...(process.env.GITHUB_TOKEN && { authorization: `Bearer ${process.env.GITHUB_TOKEN}` }) };
const ask = async (at) => { const r = await fetch(`https://api.github.com/repos/${at}`, { headers }); if (r.status === 404) return null; if (!r.ok) throw new Error(`GitHub answered ${r.status} for ${at}`); return r.json(); };
const parts = (url) => { const [, repo, tag, name] = /^https:\/\/github\.com\/([^/]+\/[^/]+)\/releases\/download\/([^/]+)\/([^/]+)$/.exec(url); return { repo, tag: decodeURIComponent(tag), name: decodeURIComponent(name) }; };
const stem = (name) => name.replace(/[-_.]?v?\d.*$/, '').toLowerCase(); // Storage-0.1.42-beta.zip → storage
const releases = new Map(), of = async (repo) => releases.get(repo) ?? (releases.set(repo, await ask(`${repo}/releases?per_page=50`) ?? []), releases.get(repo));

const take = process.argv[2] === '--take' ? process.argv.slice(3) : []; let wrong = 0;
for (const p of catalogue.mods.flatMap((m) => m.packages)) {
  if (take.length && !take.includes(p.id)) continue;
  const { repo, tag, name } = parts(p.url), same = (await ask(`${repo}/releases/tags/${encodeURIComponent(tag)}`))?.assets.find((a) => a.name === name);
  const all = (await of(repo)).filter((r) => !r.draft).flatMap((r) => r.assets.map((a) => ({ ...a, at: r.published_at }))).filter((a) => a.name.endsWith('.zip') && stem(a.name) === stem(name)).sort((a, b) => b.at.localeCompare(a.at));
  const newest = all[0], state = !same ? 'is not published there' : same.size !== p.size || (same.digest && same.digest !== `sha256:${p.sha256}`) ? 'is not the same file any more' : 'is the same file';
  if (state !== 'is the same file') wrong++;
  console.log(`${p.id} ${p.version} ${state}${newest && newest.name !== name ? `; newer: ${newest.name}, ${newest.at.slice(0, 10)}` : ''}`);
  if (!take.length || !newest || (newest.name === name && state === 'is the same file')) continue;

  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-mod-'));
  try {
    const got = await fetch(newest.browser_download_url, { headers: { 'user-agent': headers['user-agent'] } }), body = Buffer.from(await got.arrayBuffer()), zip = path.join(dir, 'package.zip'), sha256 = crypto.createHash('sha256').update(body).digest('hex');
    if (!got.ok || body.length !== newest.size || (newest.digest && newest.digest !== `sha256:${sha256}`)) throw new Error(`${newest.name} did not arrive as it was published`);
    fs.writeFileSync(zip, body); const out = path.join(dir, 'out'); fs.mkdirSync(out); await unzip(zip, out);
    const files = fs.readdirSync(out, { recursive: true }).map(String), mod = files.find((f) => f.split(/[\\/]/).slice(-2).join('/') === `${p.folder}/${p.folder}.mod`); if (!mod) throw new Error(`${newest.name} has no ${p.folder}/${p.folder}.mod`);
    const manifest = path.join(out, path.dirname(mod), 'meitou.json'), said = fs.existsSync(manifest) ? JSON.parse(fs.readFileSync(manifest, 'utf8').replace(/^﻿/, '')) : null;
    Object.assign(p, { version: said?.version ?? /\d+\.\d+\.\d+/.exec(newest.name)?.[0] ?? p.version, url: newest.browser_download_url, size: body.length, sha256 });
    console.log(`  taken: ${p.id} ${p.version}${said?.gameVersion ? `, for Meitou ${said.gameVersion}` : ''}`);
  } finally { fs.rmSync(dir, { recursive: true, force: true }); }
}
if (take.length) fs.writeFileSync(FILE, `${JSON.stringify(catalogue, null, 1)}\n`);
process.exit(wrong && !take.length ? 1 : 0);
