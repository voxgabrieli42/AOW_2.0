'use strict';
// The only things the window may ask of the client. Each answer is { ok, value } or { ok: false, error, code }: an error thrown here would lose its
// code on the way to the window (the context bridge copies only its message), so the window makes it one (renderer/app.js).
const { contextBridge, ipcRenderer } = require('electron');

const call = (name, ...args) => ipcRenderer.invoke(name, ...args);

contextBridge.exposeInMainWorld('aow', {
  info: () => call('app:info'),
  settings: () => call('settings:get'),
  saveSettings: (changes) => call('settings:set', changes),
  meitou: { state: () => call('meitou:state'), check: () => call('meitou:check'), update: () => call('meitou:update'),
    onState: (fn) => ipcRenderer.on('meitou:state', (_e, s) => fn(s)) },
  mods: { state: () => call('mods:state'), onState: (fn) => ipcRenderer.on('mods:state', (_e, s) => fn(s)) },
  api: (op, ...args) => call('api', op, ...args),
  play: () => call('game:launch'),
  onGameOver: (fn) => ipcRenderer.on('game:over', (_e, r) => fn(r)),
  server: () => call('server:state'),
  client: { state: () => call('client:state'), restart: () => call('client:restart'), onState: (fn) => ipcRenderer.on('client:state', (_e, s) => fn(s)) },
  ready: () => call('ready'),
  kenshi: () => call('kenshi:find'),
  mapImage: () => call('map:image'),
  pick: (what) => call('pick', what),
  open: (what) => call('open', what),
  win: (op) => ipcRenderer.send('win', op),
  onOpenTable: (fn) => { ipcRenderer.on('open-table', (_e, army) => fn(army)); call('link:pending').then((l) => l.value && fn(l.value.army)); },
});
