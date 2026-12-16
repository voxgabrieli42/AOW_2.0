'use strict';
// Kenshi: Art Of War Online, the desktop client (powered by Meitou). One window: the Hall (play), the War Table (沙盘), Meitou (updates) and Settings.
// Everything that touches the disk or the network runs here; the window gets a narrow bridge (preload.js).
const { app, BrowserWindow, ipcMain, dialog, shell } = require('electron');
const fs = require('node:fs');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const { paths } = require('./lib/paths');
const settingsFile = require('./lib/settings');
const { Updater } = require('./lib/updater');
const { AowApi } = require('./lib/api');
const { keyFor } = require('./lib/key');
const { findKenshi, findMapImage } = require('./lib/kenshi');
const { decodeDDS, encodePNG, shrink } = require('./lib/image');
const { launch } = require('./lib/launch');

const dirs = paths();
let settings = settingsFile.load(dirs.settings);
let win = null;
const UPDATE_EVERY = 6 * 60 * 60 * 1000;

const updater = new Updater({ dirs, getSettings: () => settings });
updater.on('state', (s) => win?.webContents.send('meitou:state', s));

const api = () => new AowApi({ server: settings.server, name: settings.name, key: keyFor(settings.server, { fallback: dirs.keys }) });
const kenshi = () => findKenshi({ setting: settings.kenshiPath, meitouDir: updater.current()?.dir });

async function autoUpdate() {
  if (!settings.autoUpdate) return updater.check().catch(() => {});
  try { await updater.update(); } catch (e) { console.error('meitou update:', e.message); }
}

function createWindow() {
  win = new BrowserWindow({
    width: 1280, height: 820, minWidth: 1024, minHeight: 680, frame: false, backgroundColor: '#15100c', title: 'Kenshi: Art Of War Online',
    icon: path.join(__dirname, 'icons', 'icon.png'), // the 名刀 seal in the taskbar and window list (Linux; Windows takes the .exe icon)
    webPreferences: { preload: path.join(__dirname, 'preload.js'), contextIsolation: true, sandbox: true, nodeIntegration: false },
  });
  win.webContents.setWindowOpenHandler(({ url }) => { if (/^https:\/\//.test(url)) shell.openExternal(url); return { action: 'deny' }; });
  win.webContents.on('will-navigate', (e) => e.preventDefault());
  win.loadFile(path.join(__dirname, 'renderer', 'index.html'));
  win.on('closed', () => { win = null; });
  if (process.env.AOW_SHOT) win.webContents.once('did-finish-load', () => screenshots(process.env.AOW_SHOT));
}

// AOW_SHOT=<folder>: open each page, save <page>.png there, quit. Used by scripts/shot.js.
async function screenshots(out) {
  fs.mkdirSync(out, { recursive: true });
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  await wait(2500);
  for (const page of (process.env.AOW_SHOT_PAGES || 'hall,table,meitou,settings').split(',')) {
    if (page !== 'linked') await win.webContents.executeJavaScript(`window.aowShow && window.aowShow(${JSON.stringify(page)})`); // linked: as an artofwar:// link left it
    await wait(Number(process.env.AOW_SHOT_WAIT || 2000));
    const img = await win.webContents.capturePage();
    fs.writeFileSync(path.join(out, `${page}.png`), img.toPNG());
    if (page === 'hall' && process.env.AOW_SHOT_WHO) { // "<name>|<nation's id>": choose who to be, as a player would
      const [name, nation] = process.env.AOW_SHOT_WHO.split('|').map((x) => JSON.stringify(x));
      await win.webContents.executeJavaScript(`{ const f = document.getElementById('whoForm').elements; f.newName.value = ${name}; f.nation.value = ${nation}; f.newName.form.requestSubmit(); }`);
      await wait(1500);
      fs.writeFileSync(path.join(out, 'hall-chosen.png'), (await win.webContents.capturePage()).toPNG());
    }
    if (page === 'hall' && process.env.AOW_SHOT_PLAY) { // and press Play, as a player would
      await win.webContents.executeJavaScript("document.getElementById('playBtn').click()");
      await wait(1500);
      fs.writeFileSync(path.join(out, 'hall-played.png'), (await win.webContents.capturePage()).toPNG());
    }
  }
  app.quit();
}

// ── the bridge ──
const handle = (name, fn) => ipcMain.handle(name, async (_e, ...args) => {
  try { return { ok: true, value: await fn(...args) }; } catch (e) { return { ok: false, error: e.message, code: e.code ?? null, status: e.status ?? null }; }
});

handle('app:info', () => ({ version: app.getVersion(), electron: process.versions.electron, platform: process.platform, home: dirs.root }));
handle('settings:get', () => settings);
handle('settings:set', (changes) => { const r = settingsFile.save(dirs.settings, settings, changes); settings = r.settings; return r; });

handle('meitou:state', () => updater.state());
handle('meitou:check', () => updater.check());
handle('meitou:update', async () => { await updater.update(); return updater.state(); });

handle('api', (op, ...args) => {
  const a = api();
  if (!['map', 'season', 'me', 'play', 'tables', 'table', 'edit'].includes(op)) throw new Error('unknown request');
  if (op !== 'map' && op !== 'season' && !settings.name) throw Object.assign(new Error('choose your player name in Settings first'), { code: 'no_name' });
  return a[op](...args);
});

handle('game:launch', () => {
  const k = kenshi();
  return launch({ current: updater.current(), game: settings.game, name: settings.name, kenshiDir: k.dir });
});

handle('kenshi:find', () => kenshi());

// The table's map picture: the chosen one, else GUI_Map.dds from the Kenshi install. A DDS is decoded once into cache/.
handle('map:image', () => {
  const src = settings.mapImage || findMapImage(kenshi().dir);
  if (!src || !fs.existsSync(src)) return null;
  if (!/\.dds$/i.test(src)) return { url: pathToFileURL(src).href, source: src };
  const st = fs.statSync(src), out = path.join(dirs.cache, 'table-map.png'), stamp = path.join(dirs.cache, 'table-map.json');
  const id = `${src}|${st.size}|${st.mtimeMs}`;
  let ok = false; try { ok = JSON.parse(fs.readFileSync(stamp, 'utf8')).id === id && fs.existsSync(out); } catch { /* not yet */ }
  if (!ok) {
    const img = shrink(decodeDDS(fs.readFileSync(src)));
    fs.mkdirSync(dirs.cache, { recursive: true });
    fs.writeFileSync(out, encodePNG(img));
    fs.writeFileSync(stamp, JSON.stringify({ id, width: img.width, height: img.height }));
  }
  return { url: `${pathToFileURL(out).href}?v=${encodeURIComponent(st.mtimeMs)}`, source: src };
});

handle('pick', async (what) => {
  const r = what === 'folder'
    ? await dialog.showOpenDialog(win, { properties: ['openDirectory'], title: 'Kenshi folder' })
    : await dialog.showOpenDialog(win, { properties: ['openFile'], title: 'Map picture', filters: [{ name: 'Map', extensions: ['dds', 'png', 'jpg', 'jpeg', 'webp'] }] });
  return r.canceled ? null : r.filePaths[0];
});

handle('open', (what) => {
  if (what === 'home') return shell.openPath(dirs.root);
  if (/^https:\/\/github\.com\//.test(what)) return shell.openExternal(what);
  throw new Error('not allowed');
});

ipcMain.on('win', (_e, op) => {
  if (!win) return;
  if (op === 'min') win.minimize();
  else if (op === 'max') win.isMaximized() ? win.unmaximize() : win.maximize();
  else if (op === 'close') win.close();
});

// artofwar://table[/<army>]: the in-game war table (the Meitou mod's button on the headquarters tent, src/ArtOfWar.Meitou/WarTable.cs) opens it here.
const LINK = /^artofwar:\/\/table(?:\/(\d{1,9}))?\/?$/i;
let pendingLink = null;
function openLink(argv) {
  const m = argv.map((a) => LINK.exec(a)).find(Boolean); if (!m) return;
  const army = m[1] ? Number(m[1]) : null;
  if (win && !win.webContents.isLoading()) win.webContents.send('open-table', army); else pendingLink = army ?? -1;
  if (win) { if (win.isMinimized()) win.restore(); win.focus(); }
}
handle('link:pending', () => { const a = pendingLink; pendingLink = null; return a === -1 ? { army: null } : a == null ? null : { army: a }; });

if (!app.requestSingleInstanceLock()) app.quit();
else {
  if (process.env.AOW_SHOT) { /* tests: leave the computer's link handlers alone */ } else if (process.defaultApp) app.setAsDefaultProtocolClient('artofwar', process.execPath, [path.resolve(process.argv[1])]);
  else app.setAsDefaultProtocolClient('artofwar');
  app.on('second-instance', (_e, argv) => { if (win) { if (win.isMinimized()) win.restore(); win.focus(); } openLink(argv); });
  app.on('open-url', (e, url) => { e.preventDefault(); openLink([url]); });
  openLink(process.argv);
  app.whenReady().then(() => {
    fs.mkdirSync(dirs.root, { recursive: true });
    createWindow();
    if (!process.env.AOW_NO_UPDATE) { autoUpdate(); setInterval(autoUpdate, UPDATE_EVERY).unref(); }
  });
  app.on('window-all-closed', () => app.quit());
}
