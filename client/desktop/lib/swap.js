'use strict';
// Puts the new version of the client in the place of the old one (selfupdate.js). It is run by the new version's executable as plain Node
// (ELECTRON_RUN_AS_NODE) from <home>/client.next, after the client has closed:   swap.js <home> <pid of the client> <new version> [the client's arguments]
// The client ends up running whatever happens: the new version, or the old one again when the swap fails or the new one does not open its window.
const fs = require('node:fs');
const path = require('node:path');
const { spawn } = require('node:child_process');

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const until = async (test, ms, every = 250) => { for (const end = Date.now() + ms; ; await sleep(every)) { if (test()) return true; if (Date.now() >= end) return false; } };
const alive = (pid) => { try { process.kill(pid, 0); return true; } catch (e) { return e.code === 'EPERM'; } };
const remove = (dir) => { try { fs.rmSync(dir, { recursive: true, force: true }); return !fs.existsSync(dir); } catch { return false; } };
const rename = (from, to, ms) => until(() => { try { fs.renameSync(from, to); return true; } catch { return false; } }, ms); // Windows refuses while anything in it is in use

// The same files in another folder: links where the disk can, else copies. For Windows, where the folder this very program runs from cannot be renamed.
function place(from, to) {
  fs.mkdirSync(to, { recursive: true });
  for (const it of fs.readdirSync(from, { withFileTypes: true })) {
    const a = path.join(from, it.name), b = path.join(to, it.name);
    if (it.isDirectory()) place(a, b);
    else if (it.isSymbolicLink()) fs.symlinkSync(fs.readlinkSync(a), b);
    else try { fs.linkSync(a, b); } catch { fs.copyFileSync(a, b); fs.chmodSync(b, fs.statSync(a).mode); }
  }
}

async function swap({ home, pid, version, args = [], platform = process.platform, spawnImpl = spawn, patience = 180000, renameNext = true, log = () => {} }) {
  const client = path.join(home, 'client'), next = `${client}.next`, old = `${client}.old`, cache = path.join(home, 'cache'), exe = platform === 'win32' ? 'ArtOfWarOnline.exe' : 'ArtOfWarOnline';
  const signal = path.join(cache, 'client-started.json'), began = Date.now();
  const start = () => {
    const script = path.join(home, 'artofwar-online'), env = { ...process.env }; delete env.ELECTRON_RUN_AS_NODE; // the Linux setup's script knows what this computer needs
    const child = spawnImpl(platform !== 'win32' && fs.existsSync(script) ? script : path.join(client, exe), args, { cwd: home, detached: true, stdio: 'ignore', env });
    child.on('error', (e) => log(`could not start it: ${e.message}`)); child.unref(); return child;
  };
  const back = async (why) => { log(`${why}: the old version stays`); if (fs.existsSync(old)) { remove(client); await rename(old, client, 30000); } start(); return false; };

  if (!(await until(() => !alive(pid), 60000))) { log('the client did not close'); return false; }
  remove(old);
  if (!(await rename(client, old, 30000))) return back('the folder of the old version is in use');
  try { if (!(renameNext && await rename(next, client, platform === 'win32' ? 0 : 5000))) place(next, client); } catch (e) { return back(`the new version could not be put in place (${e.message})`); }
  log(`${version} is in place`);

  const child = start(); let over = null; child.on('exit', () => { over ??= Date.now(); });
  const opened = () => { try { const s = JSON.parse(fs.readFileSync(signal, 'utf8')); return s.version === version && Date.parse(s.at) >= began; } catch { return false; } };
  await until(() => opened() || (over && Date.now() - over > Math.min(15000, patience)), patience); // one that ended may have found another just started by the player
  if (opened()) { await until(() => remove(old), 30000, 1000); log(`${version} runs`); return true; }
  try { process.kill(child.pid); } catch { /* it has ended */ } await sleep(1000);
  fs.writeFileSync(path.join(cache, 'client-update.json'), JSON.stringify({ version, tries: 99 })); // not again
  return back(`${version} did not open its window`);
}

module.exports = { swap, place };

if (require.main === module) {
  process.noAsar = true; // from here on app.asar is a file like any other
  const [home, pid, version, ...args] = process.argv.slice(2), file = path.join(home, 'cache', 'client-update.log');
  const log = (line) => { try { fs.appendFileSync(file, `${new Date().toISOString()} ${line}\n`); } catch { /* no log then */ } };
  fs.mkdirSync(path.dirname(file), { recursive: true });
  swap({ home, pid: Number(pid), version, args, log, patience: Number(process.env.AOW_SWAP_PATIENCE) || undefined }).then(() => process.exit(0), (e) => { log(`failed: ${e.stack}`); process.exit(1); });
}
