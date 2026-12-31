'use strict';
// Kenshi: Art Of War Online, the desktop client (powered by Meitou). One window: the Hall (play), the War Table (沙盘), Meitou (updates) and Settings.
// Everything that touches the disk or the network runs here; the window gets a narrow bridge (preload.js).
// It needs no setting up: it finds the beta server by itself (lib/server.js), installs the Meitou (lib/updater.js) and the mods (lib/mods.js) that server
// runs, carries the game to it (lib/relay.js) and keeps itself up to date (lib/selfupdate.js).
const { app, BrowserWindow, ipcMain, dialog, shell } = require('electron');
const fs = require('node:fs');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const { paths } = require('./lib/paths');
const settingsFile = require('./lib/settings');
const { Updater, download, unzip } = require('./lib/updater');
const { Mods, CATALOGUE } = require('./lib/mods');
const { AowApi } = require('./lib/api');
const { keyFor, keyFile } = require('./lib/key');
const ingame = require('./lib/ingame');
const { findKenshi, findMapImage } = require('./lib/kenshi');
const { decodeDDS, encodePNG, shrink } = require('./lib/image');
const { launch, lastWords } = require('./lib/launch');
const { Finder } = require('./lib/server');
const { startRelay } = require('./lib/relay');
const { SelfUpdater } = require('./lib/selfupdate');
const { firstName } = require('./lib/names');

app.setName('ArtOfWarOnline'); // Electron names its own folder after the app, and the product's name has a colon, which no Windows folder may have
app.setPath('userData', path.join(app.getPath('appData'), 'ArtOfWarOnline'));

const dirs = paths();
let settings = settingsFile.load(dirs.settings);
let win = null;
const UPDATE_EVERY = 6 * 60 * 60 * 1000;

const finder = new Finder({ file: path.join(dirs.cache, 'server.json'), getSettings: () => settings });
const updater = new Updater({ dirs, getSettings: () => settings, getPinned: () => finder.current()?.meitou ?? null });
updater.on('state', (s) => win?.webContents.send('meitou:state', s));
const mods = new Mods({ dir: dirs.view, unzip, download: ({ url, size, sha256, file, onProgress }) => download({ asset: { url, size, digest: `sha256:${sha256}` }, file, onProgress, strict: true }) });
mods.on('state', () => win?.webContents.send('mods:state', modsState()));
const self = new SelfUpdater({ home: dirs.root, cache: dirs.cache, exe: process.execPath, version: app.getVersion() });
self.on('state', (s) => win?.webContents.send('client:state', s));

const refuse = (message, code) => { throw Object.assign(new Error(message), { code }); };
function api() {
  const s = finder.current() ?? refuse(finder.problem ?? 'looking for the beta server…', 'no_server');
  return new AowApi({ server: s.map, called: s.own ? undefined : 'the beta server', name: settings.name, key: keyFor(finder.keyName, { fallback: dirs.keys }) });
}
const kenshi = () => findKenshi({ setting: settings.kenshiPath, meitouDir: updater.current()?.dir });

// What the server plays with, for the window: its mods, what is still to come, and everybody's credits.
function modsState() {
  const list = finder.current()?.mods ?? [], s = mods.state(); let missing = [], unknown = null;
  try { missing = mods.missing(list); } catch (e) { unknown = e.message; }
  return { catalogue: CATALOGUE.mods, server: list, toFetch: missing.reduce((n, p) => n + p.size, 0), progress: s.progress, problem: unknown ?? s.problem, unread: finder.current()?.mods === null };
}
// Fetched as soon as the client knows of them, so that Play does not have to wait. Never under a running game.
async function fetchMods() {
  const list = finder.current()?.mods, dir = kenshi().dir; if (game || !list?.length || !dir) return;
  try { await mods.ready(list, { kenshi: dir }); } catch (e) { console.error('mods:', e.message); }
}

// At start and every few hours: this client first, then the server's whereabouts, then the Meitou and the mods it runs.
async function autoUpdate() {
  if (settings.selfUpdate) await self.update(); else await self.check().catch(() => {});
  await finder.look({ now: true });
  if (!settings.autoUpdate) return updater.check().catch(() => {});
  try { await updater.update(); } catch (e) { console.error('meitou update:', e.message); }
  await fetchMods();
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

handle('mods:state', () => modsState());

handle('client:state', () => self.state());
handle('client:restart', () => {
  if (game) throw new Error('Leave the game first: its link to the server goes through this client.');
  if (!self.apply(process.argv.slice(1).filter((a) => !LINK.test(a)))) throw new Error('There is nothing to install.');
  app.quit();
});
handle('ready', () => self.started()); // the window works: this version is not taken back

const READS = ['map', 'season', 'me', 'tables', 'table', 'realm'];
handle('api', async (op, ...args) => {
  if (![...READS, 'play', 'edit', 'order'].includes(op)) throw new Error('unknown request');
  if (op !== 'map' && op !== 'season' && !settings.name) refuse('choose your player name in Settings first', 'no_name');
  if (!finder.current()) await finder.look();
  try { return await api()[op](...args); } catch (e) {
    if (e.code !== 'unreachable' || settings.server) throw e;
    const was = finder.current()?.map; await finder.look(); // the beta server may have moved
    if (!READS.includes(op) || finder.current()?.map === was) throw e;
    return api()[op](...args);
  }
});
let ran = null; // the Meitou and the mods the server had when the window last asked
handle('server:state', async () => {
  const s = await finder.look(), field = await finder.field(), now = finder.current(), runs = field && JSON.stringify([now.meitou, now.mods]);
  if (ran && runs && runs !== ran && !process.env.AOW_NO_UPDATE) autoUpdate(); // it changed while this client was open: what it takes now is here before Play asks for it
  ran = runs ?? ran;
  return { name: s?.name ?? null, own: !!s?.own, problem: finder.problem, field, playing: !!game };
});

// Play. Meitou is started as a client of the game server; for the beta server that is the version it runs, with its mods and no others, through the relay,
// so this client stays on (without a window, if the player closes it) until the game ends.
let game = null, relay = null, starting = null;
handle('game:launch', () => { starting ??= play().finally(() => { starting = null; }); return starting; });
async function play() {
  if (game) refuse('The game is running already.', 'playing');
  const s = await finder.look({ now: true }) ?? refuse(finder.problem, 'no_server'), log = path.join(dirs.cache, 'game.log');
  const how = { game: settings.game, name: settings.name, kenshiDir: kenshi().dir, log };
  if (!s.own) {
    const field = await finder.field() ?? refuse('the beta server does not answer', 'unreachable');
    if (!field.up) refuse(field.state, 'no_field');
    await updater.ready();
    relay ??= await startRelay({ address: async () => (await finder.look()).game, port: Number(process.env.AOW_RELAY_PORT) || 0, log: (l) => console.log(`relay: ${l}`) });
    let modsCfg = path.join(dirs.cache, 'no-mods.cfg'); fs.mkdirSync(dirs.cache, { recursive: true }); fs.writeFileSync(modsCfg, '');
    const list = finder.current().mods ?? refuse('the server says of its mods what this client cannot read', 'unknown_mod');
    if (list.length) {
      const there = await mods.ready(list, { kenshi: how.kenshiDir ?? refuse('Kenshi was not found', 'no_kenshi') }).catch((e) => { if (e.code === 'unknown_mod') self.update().catch(() => {}); throw e; });
      how.kenshiDir = there.kenshi; modsCfg = there.modsCfg;
    }
    relay.problem = null; Object.assign(how, { relay: relay.port, modsCfg });
  }
  const as = { server: finder.keyName, name: settings.name }; // who plays where, whatever is chosen in the client meanwhile
  try { how.ingame = handOff(as); } catch (e) { console.error('the window in the game:', e.message); } // the game runs without it
  const run = launch({ current: updater.current(), ...how }); game = { relayed: !s.own };
  const follow = setInterval(() => finder.look().then(() => { if (game) handOff(as); }).catch(() => {}), 60 * 1000); // the server's address may change while they play
  const over = (code, why) => {
    if (!game) return; game = null; clearInterval(follow);
    win?.webContents.send('game:over', { code, why: why ?? (code ? (!s.own && relay.problem) || lastWords(log) : null) });
    if (!win) app.quit();
  };
  run.child.once('error', (e) => over(-1, e.message)); run.child.once('exit', (code) => over(code ?? -1));
  return { pid: run.pid, server: s.name };
}

// The player's side of the war for the window inside the game: their own requests go from there to the map API, as they do from here.
let handed = null;
function handOff({ server, name }) {
  const s = finder.current(), opts = { fallback: dirs.keys }; if (!s || finder.keyName !== server) return {};
  keyFor(server, opts); // made now if there is none yet
  let picture = null; try { picture = settings.mapImage ? null : mapPicture()?.file ?? null; } // the game's own picture covers its whole map; one of the player's choice may not
  catch (e) { console.error('map picture:', e.message); }
  const now = { map: s.map, name, keyFile: path.resolve(keyFile(server, opts)), picture }, file = path.join(dirs.cache, 'ingame.json');
  if (JSON.stringify(now) !== JSON.stringify(handed) || !fs.existsSync(file)) { ingame.write(file, now); handed = now; }
  return { [ingame.ENV]: file };
}

handle('kenshi:find', () => kenshi());

// The table's map picture: the chosen one, else GUI_Map.dds from the Kenshi install. A DDS is decoded once into cache/.
function mapPicture() {
  const src = settings.mapImage || findMapImage(kenshi().dir);
  if (!src || !fs.existsSync(src)) return null;
  if (!/\.dds$/i.test(src)) return { file: path.resolve(src), source: src, stamp: null };
  const st = fs.statSync(src), out = path.join(dirs.cache, 'table-map.png'), stamp = path.join(dirs.cache, 'table-map.json');
  const id = `${src}|${st.size}|${st.mtimeMs}`;
  let ok = false; try { ok = JSON.parse(fs.readFileSync(stamp, 'utf8')).id === id && fs.existsSync(out); } catch { /* not yet */ }
  if (!ok) {
    const img = shrink(decodeDDS(fs.readFileSync(src)));
    fs.mkdirSync(dirs.cache, { recursive: true });
    fs.writeFileSync(out, encodePNG(img));
    fs.writeFileSync(stamp, JSON.stringify({ id, width: img.width, height: img.height }));
  }
  return { file: path.resolve(out), source: src, stamp: st.mtimeMs };
}
handle('map:image', () => {
  const m = mapPicture(); if (!m) return null;
  return { url: pathToFileURL(m.file).href + (m.stamp === null ? '' : `?v=${encodeURIComponent(m.stamp)}`), source: m.source };
});

handle('pick', async (what) => {
  const r = what === 'folder'
    ? await dialog.showOpenDialog(win, { properties: ['openDirectory'], title: 'Kenshi folder' })
    : await dialog.showOpenDialog(win, { properties: ['openFile'], title: 'Map picture', filters: [{ name: 'Map', extensions: ['dds', 'png', 'jpg', 'jpeg', 'webp'] }] });
  return r.canceled ? null : r.filePaths[0];
});

handle('open', (what) => {
  if (what === 'home') return shell.openPath(dirs.root);
  if (/^https:\/\/(github\.com|steamcommunity\.com)\//.test(what)) return shell.openExternal(what);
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
else if (!process.env.AOW_NO_UPDATE && self.pending() && self.apply(process.argv.slice(1))) app.exit(0); // the new version is ready: it starts instead of this one
else {
  if (process.env.AOW_SHOT) { /* tests: leave the computer's link handlers alone */ } else if (process.defaultApp) app.setAsDefaultProtocolClient('artofwar', process.execPath, [path.resolve(process.argv[1])]);
  else app.setAsDefaultProtocolClient('artofwar');
  app.on('second-instance', (_e, argv) => { if (win) { if (win.isMinimized()) win.restore(); win.focus(); } else if (app.isReady()) createWindow(); openLink(argv); });
  app.on('open-url', (e, url) => { e.preventDefault(); openLink([url]); });
  openLink(process.argv);
  app.whenReady().then(() => {
    fs.mkdirSync(dirs.root, { recursive: true });
    if (!settings.name) settings = settingsFile.save(dirs.settings, settings, { name: firstName() }).settings; // to play at once; the Hall changes it
    createWindow();
    if (!process.env.AOW_NO_UPDATE) { autoUpdate(); setInterval(autoUpdate, UPDATE_EVERY).unref(); }
  });
  app.on('window-all-closed', () => { if (!game?.relayed) app.quit(); });
}
