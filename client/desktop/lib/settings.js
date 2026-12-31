'use strict';
// The client's settings, one JSON file. Unknown keys are dropped, missing ones take their defaults.
const fs = require('node:fs');
const path = require('node:path');

const DEFAULTS = Object.freeze({
  name: '',                          // the player's name on the Art of War server
  server: '',                        // empty: the beta server, found by itself (server.js); else a map API of the player's choice (host:port or https://…)
  game: '',                          // with a server of their own: its Meitou game server (host:port)
  repository: 'VlcekM/MeitouClient', // whose releases are Meitou
  channel: 'stable',                 // stable | nightly
  autoUpdate: true,                  // install a newer Meitou at start and every few hours
  selfUpdate: true,                  // and a newer version of this client (selfupdate.js)
  keep: 2,                           // how many Meitou versions stay installed
  kenshiPath: '',                    // empty: find it
  mapImage: '',                      // empty: GUI_Map.dds in the Kenshi install
  mapBounds: { minX: -147456, maxX: 147456, minZ: -147456, maxZ: 147456 }, // what GUI_Map.dds covers in world units (Meitou's WorldMap.MapExtent); null: the table's own area
});

const VERSION = 2; // of the file. The first one held the defaults of then as if they had been chosen: no server answers there, so they are dropped once
const ONCE = { server: '127.0.0.1:4043', game: '127.0.0.1:27015' };
const isHostPort = (s) => typeof s === 'string' && /^[A-Za-z0-9.-]{1,253}:\d{1,5}$/.test(s) && Number(s.split(':').pop()) > 0 && Number(s.split(':').pop()) < 65536;
const CHECK = {
  name: (v) => typeof v === 'string' && v.length <= 32 && !/[\u0000-\u001f]/.test(v),
  server: (v) => v === '' || isHostPort(v) || (typeof v === 'string' && /^https:\/\/[A-Za-z0-9.-]{1,253}(:\d{1,5})?\/?$/.test(v)),
  game: (v) => v === '' || isHostPort(v),
  repository: (v) => typeof v === 'string' && /^[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+$/.test(v),
  channel: (v) => v === 'stable' || v === 'nightly',
  autoUpdate: (v) => typeof v === 'boolean',
  selfUpdate: (v) => typeof v === 'boolean',
  keep: (v) => Number.isInteger(v) && v >= 1 && v <= 10,
  kenshiPath: (v) => typeof v === 'string',
  mapImage: (v) => typeof v === 'string',
  mapBounds: (v) => v === null || (v && ['minX', 'maxX', 'minZ', 'maxZ'].every((k) => Number.isFinite(v[k])) && v.maxX > v.minX && v.maxZ > v.minZ),
};

function clean(raw) {
  const out = { ...DEFAULTS }, old = !(raw?.v >= VERSION);
  if (raw && typeof raw === 'object') for (const k of Object.keys(DEFAULTS)) if (k in raw && CHECK[k](raw[k]) && !(old && raw[k] === ONCE[k])) out[k] = raw[k];
  return out;
}

function load(file) {
  try { return clean(JSON.parse(fs.readFileSync(file, 'utf8'))); } catch { return { ...DEFAULTS }; }
}

// Writes only valid values; returns the settings as saved and the names of the values refused.
function save(file, current, changes) {
  const next = { ...current }, refused = [];
  for (const [k, v] of Object.entries(changes ?? {})) {
    if (!(k in DEFAULTS)) continue;
    if (CHECK[k](v)) next[k] = v; else refused.push(k);
  }
  writeJson(file, { v: VERSION, ...next });
  return { settings: next, refused };
}

function writeJson(file, value) { // write then rename, so a crash never leaves half a file
  fs.mkdirSync(path.dirname(file), { recursive: true });
  const tmp = `${file}.${process.pid}.tmp`;
  fs.writeFileSync(tmp, JSON.stringify(value, null, 2));
  fs.renameSync(tmp, file);
}

function readJson(file) { try { return JSON.parse(fs.readFileSync(file, 'utf8')); } catch { return null; } }

module.exports = { DEFAULTS, load, save, clean, readJson, writeJson, isHostPort };
