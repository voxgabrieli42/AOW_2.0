#!/usr/bin/env node
'use strict';
// Packs the client for one platform into dist/ArtOfWarOnline-<version>-<rid>/ and zips it as
// dist/ArtOfWarOnline-<version>-<rid>.zip: one top folder holding ArtOfWarOnline(.exe). This is the release asset the
// Art Of War Online setup downloads (client-v<version> releases of this repository; docs/genesis/NAMING.md).
//   node scripts/pack.js win32 x64      (needs `zip` on PATH, or PowerShell on Windows; --no-zip: only the folder)
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const [platform = process.platform, arch = process.arch] = process.argv.slice(2).filter((a) => !a.startsWith('--'));
const ROOT = path.resolve(__dirname, '..'), DIST = path.join(ROOT, 'dist');
const { version } = require('../package.json');
const rid = `${{ win32: 'win', linux: 'linux', darwin: 'osx' }[platform]}-${arch}`;
const name = `ArtOfWarOnline-${version}-${rid}`;

(async () => {
  const { packager } = await import('@electron/packager');
  fs.mkdirSync(DIST, { recursive: true });
  const [out] = await packager({
    dir: ROOT, out: DIST, platform, arch, overwrite: true, prune: true, asar: true,
    name: 'ArtOfWarOnline', executableName: 'ArtOfWarOnline', appCopyright: 'Kenshi: Art Of War Online',
    icon: path.join(ROOT, 'icons', platform === 'win32' ? 'icon.ico' : 'icon.png'), // 名刀 seal (icons/make-icons.sh)
    ignore: [/^\/dist($|\/)/, /^\/test($|\/)/, /^\/scripts($|\/)/, /^\/\.cache($|\/)/, /^\/icons\/.*\.(svg|sh|ico)$/],
  });
  const folder = path.join(DIST, name);
  fs.rmSync(folder, { recursive: true, force: true });
  fs.renameSync(out, folder);
  if (process.argv.includes('--no-zip')) return console.log(folder);
  const zip = `${folder}.zip`; fs.rmSync(zip, { force: true });
  const r = process.platform === 'win32'
    ? spawnSync('powershell', ['-NoProfile', '-Command', `Compress-Archive -Path '${folder}' -DestinationPath '${zip}'`], { stdio: 'inherit' })
    : spawnSync('zip', ['-qry', zip, name], { cwd: DIST, stdio: 'inherit' });
  if (r.status !== 0) throw new Error('zip failed');
  console.log(`${zip} (${(fs.statSync(zip).size / 1048576).toFixed(0)} MB)`);
})().catch((e) => { console.error(e); process.exit(1); });
