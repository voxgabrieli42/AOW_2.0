'use strict';
// Renames a folder that has just been written. On Windows an antivirus may hold new files for a moment, and a folder with a file in use cannot be
// renamed: it is tried again for a while.
const fs = require('node:fs');

async function move(from, to, { patience = 15000, pause = 250, rename = fs.renameSync } = {}) {
  for (const end = Date.now() + patience; ;) {
    try { return rename(from, to); } catch (e) { if (!['EPERM', 'EACCES', 'EBUSY'].includes(e.code) || Date.now() >= end) throw e; }
    await new Promise((r) => setTimeout(r, pause));
  }
}
module.exports = { move };
