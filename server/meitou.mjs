// Installs one release of Meitou for this server: the Linux build from its GitHub release, checked against GitHub's digest.
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { Readable } from 'node:stream';
import { pipeline } from 'node:stream/promises';

const has = (tool) => spawnSync(tool, ['--version'], { stdio: 'ignore' }).error == null;
const PY = 'import os, sys, zipfile\nz = zipfile.ZipFile(sys.argv[1]); out = os.path.realpath(sys.argv[2])\nfor i in z.infolist():\n    to = os.path.realpath(os.path.join(out, i.filename))\n    if to != out and not to.startswith(out + os.sep): sys.exit("unsafe path in the zip")\n    z.extract(i, out); mode = (i.external_attr >> 16) & 0o777\n    if mode and not i.is_dir(): os.chmod(to, mode)\n';
export function unzip(zip, dir) { // with whatever the machine has, as client/setup/linux does
  const [cmd, args] = has('unzip') ? ['unzip', ['-q', '-o', zip, '-d', dir]] : has('bsdtar') ? ['bsdtar', ['-xf', zip, '-C', dir]] : ['python3', ['-I', '-c', PY, zip, dir]];
  fs.mkdirSync(dir, { recursive: true });
  const r = spawnSync(cmd, args, { encoding: 'utf8' });
  if (r.error || r.status !== 0) throw new Error(`could not unpack ${path.basename(zip)} with ${cmd}: ${r.error?.message ?? r.stderr?.trim()}`);
}

// One file from the internet into another, refused unless it is the one whose SHA-256 is given.
export async function fetchChecked({ url, sha256, file, fetchImpl = fetch }) {
  const name = url.split('/').pop(), got = await fetchImpl(url, { headers: { 'user-agent': 'art-of-war-server' } }); if (!got.ok) throw new Error(`the download of ${name} answered ${got.status}`);
  const hash = crypto.createHash('sha256'); await pipeline(Readable.fromWeb(got.body), async function* (src) { for await (const c of src) { hash.update(c); yield c; } }, fs.createWriteStream(file));
  if (hash.digest('hex') !== sha256) throw new Error(`${name} does not match its checksum`);
}

export async function installMeitou({ version, dir, repository = 'VlcekM/MeitouClient', api = process.env.AOW_GITHUB_API || 'https://api.github.com', fetchImpl = fetch, log = console.log }) {
  const target = path.join(dir, version), exe = path.join(target, 'MeitouClient');
  if (fs.existsSync(exe)) return exe;
  if (!/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/.test(version)) throw new Error(`not a Meitou version: ${version}`);
  const headers = { accept: 'application/vnd.github+json', 'user-agent': 'art-of-war-server' };
  const res = await fetchImpl(`${api}/repos/${repository}/releases/tags/v${version}`, { headers }); if (!res.ok) throw new Error(`GitHub answered ${res.status} for Meitou v${version}`);
  const name = `Meitou-${version}-linux-x64.zip`, asset = (await res.json()).assets?.find((a) => a.name === name); if (!asset) throw new Error(`Meitou v${version} has no ${name}`);
  const want = /^sha256:([0-9a-f]{64})$/.exec(asset.digest ?? '')?.[1]; if (!want) throw new Error(`GitHub gives no checksum for ${name}`);
  const work = path.join(dir, `.${version}.${process.pid}`), zip = path.join(work, name); fs.rmSync(work, { recursive: true, force: true }); fs.mkdirSync(work, { recursive: true });
  try {
    log(`downloading ${name} (${Math.round(asset.size / 2 ** 20)} MB)`);
    await fetchChecked({ url: asset.browser_download_url, sha256: want, file: zip, fetchImpl });
    const out = path.join(work, 'out'); unzip(zip, out); const items = fs.readdirSync(out), top = items.length === 1 ? path.join(out, items[0]) : out;
    if (!fs.existsSync(path.join(top, 'MeitouClient'))) throw new Error(`${name} has no MeitouClient`);
    fs.chmodSync(path.join(top, 'MeitouClient'), 0o755); fs.rmSync(target, { recursive: true, force: true }); fs.renameSync(top, target);
    log(`Meitou ${version} is installed`); return exe;
  } finally { fs.rmSync(work, { recursive: true, force: true }); }
}
