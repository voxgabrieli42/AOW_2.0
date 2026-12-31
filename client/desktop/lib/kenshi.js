'use strict';
// Finds the Kenshi install (for Meitou and for the map picture) the way Meitou does: the client's setting, meitou.local.json beside
// the installed Meitou, KENSHI_PATH, then the Steam libraries. Then GUI_Map.dds inside its data folder.
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const isKenshi = (dir) => !!dir && fs.existsSync(path.join(dir, 'data')) && ['kenshi_x64.exe', 'kenshi_GOG_x64.exe', 'kenshi.exe', 'data/gamedata.base'].some((f) => fs.existsSync(path.join(dir, f)));

function steamLibraries({ platform = process.platform, env = process.env } = {}) {
  const home = os.homedir(), roots = [];
  if (platform === 'win32') roots.push(path.join(env['ProgramFiles(x86)'] || 'C:\\Program Files (x86)', 'Steam'), path.join(env.ProgramFiles || 'C:\\Program Files', 'Steam'));
  else if (platform === 'darwin') roots.push(path.join(home, 'Library', 'Application Support', 'Steam'));
  else roots.push(path.join(home, '.steam', 'steam'), path.join(home, '.local', 'share', 'Steam'), path.join(home, '.var', 'app', 'com.valvesoftware.Steam', 'data', 'Steam'));
  const libs = new Set();
  for (const r of roots) {
    if (!fs.existsSync(r)) continue;
    libs.add(r);
    try {
      const vdf = fs.readFileSync(path.join(r, 'steamapps', 'libraryfolders.vdf'), 'utf8');
      for (const m of vdf.matchAll(/"path"\s+"((?:[^"\\]|\\.)*)"/g)) libs.add(m[1].replace(/\\\\/g, '\\'));
    } catch { /* no list */ }
  }
  return [...libs];
}

function findKenshi({ setting = '', meitouDir = null, env = process.env, platform = process.platform } = {}) {
  const tried = [];
  const ok = (dir, how) => { tried.push(dir); return isKenshi(dir) ? { dir, how } : null; };
  if (setting) { const r = ok(setting, 'settings'); if (r) return r; }
  if (meitouDir) {
    try { const d = JSON.parse(fs.readFileSync(path.join(meitouDir, 'meitou.local.json'), 'utf8')).kenshiPath; const r = d && ok(d, 'meitou.local.json'); if (r) return r; } catch { /* none */ }
  }
  if (env.KENSHI_PATH) { const r = ok(env.KENSHI_PATH, 'KENSHI_PATH'); if (r) return r; }
  for (const lib of steamLibraries({ platform, env })) { const r = ok(path.join(lib, 'steamapps', 'common', 'Kenshi'), 'Steam'); if (r) return r; }
  if (platform === 'win32') for (const d of ['C:\\GOG Games\\Kenshi', 'C:\\Program Files (x86)\\GOG Galaxy\\Games\\Kenshi']) { const r = ok(d, 'GOG'); if (r) return r; }
  return { dir: null, how: null, tried };
}

// GUI_Map.dds, wherever under data/ this Kenshi keeps it (case differs between installs). Breadth first, a few levels deep.
function findMapImage(kenshiDir, { name = /^gui_map\.dds$/i, depth = 4 } = {}) {
  if (!kenshiDir) return null;
  let level = [path.join(kenshiDir, 'data')];
  for (let d = 0; d <= depth && level.length; d++) {
    const next = [];
    for (const dir of level) {
      let items; try { items = fs.readdirSync(dir, { withFileTypes: true }); } catch { continue; }
      for (const it of items) {
        if (it.isFile() && name.test(it.name)) return path.join(dir, it.name);
        if (it.isDirectory() && !/^(mods|saves?|terrain|newland)$/i.test(it.name)) next.push(path.join(dir, it.name));
      }
    }
    level = next;
  }
  return null;
}

module.exports = { findKenshi, findMapImage, steamLibraries, isKenshi };
