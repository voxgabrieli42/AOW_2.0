// The server's copy of Kenshi: finds it, and tells whether it is all there, so that a copy still on its way is not started from.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const CORE = ['gamedata.base', 'newwworld.mod', 'dialogue.mod', 'rebirth.mod']; // what Meitou calls the core files: the same on every player's computer, or it refuses them

export function findKenshi(env = process.env, home = os.homedir()) {
  for (const dir of [env.KENSHI_PATH, path.join(home, 'kenshi'), path.join(home, 'Kenshi')].filter(Boolean)) {
    for (const d of [dir, path.join(dir, 'Kenshi')]) if (fs.existsSync(path.join(d, 'data'))) return d; // scp -r into an existing folder puts it one deeper
  }
  return null;
}

// { files, bytes, missing: [core files not there], partial: a file rsync has not finished }
export function survey(dir) {
  const out = { files: 0, bytes: 0, missing: [], partial: false }, data = path.join(dir, 'data');
  let names = []; try { names = fs.readdirSync(data).map((n) => n.toLowerCase()); } catch { /* not there yet */ }
  out.missing = CORE.filter((n) => !names.includes(n));
  const walk = (d) => {
    let items; try { items = fs.readdirSync(d, { withFileTypes: true }); } catch { return; }
    for (const it of items) {
      const p = path.join(d, it.name);
      if (it.isDirectory()) { walk(p); continue; }
      if (/^\..+\.[A-Za-z0-9]{6}$/.test(it.name)) out.partial = true;
      out.files++; try { out.bytes += fs.statSync(p).size; } catch { /* just renamed */ }
    }
  };
  walk(dir); return out;
}

// Resolves with the folder once it holds the core files and has stopped growing for `still` ms.
export async function whenReady({ find = findKenshi, still = 60000, every = 15000, tell = () => {}, sleep = (ms) => new Promise((r) => setTimeout(r, ms)), stop = () => false }) {
  let last = null, since = 0;
  while (!stop()) {
    const dir = find(), now = Date.now();
    if (!dir) { last = null; tell({ state: 'waiting for Kenshi' }); await sleep(every); continue; }
    const s = survey(dir), key = `${dir}|${s.files}|${s.bytes}`;
    if (key !== last) { last = key; since = now; }
    if (!s.missing.length && !s.partial && now - since >= still) return dir;
    tell({ state: 'receiving Kenshi', gigabytes: +(s.bytes / 2 ** 30).toFixed(1), missing: s.missing });
    await sleep(every);
  }
  return null;
}
