'use strict';
// The only things the window may ask of the client.
const { contextBridge, ipcRenderer } = require('electron');

const call = async (name, ...args) => {
  const r = await ipcRenderer.invoke(name, ...args);
  if (r.ok) return r.value;
  const e = new Error(r.error); e.code = r.code; e.status = r.status; throw e;
};

contextBridge.exposeInMainWorld('aow', {
  info: () => call('app:info'),
  settings: () => call('settings:get'),
  saveSettings: (changes) => call('settings:set', changes),
  meitou: { state: () => call('meitou:state'), check: () => call('meitou:check'), update: () => call('meitou:update'),
    onState: (fn) => ipcRenderer.on('meitou:state', (_e, s) => fn(s)) },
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
  onOpenTable: (fn) => { ipcRenderer.on('open-table', (_e, army) => fn(army)); call('link:pending').then((l) => l && fn(l.army)); },
});
