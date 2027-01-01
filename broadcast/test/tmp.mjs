// A folder of its own for a test, gone when the test process ends.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const made = [];
process.on('exit', () => { for (const dir of made) fs.rmSync(dir, { recursive: true, force: true }); });

export function tmp(prefix = 'aow-broadcast-') {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), prefix)); made.push(dir);
  return dir;
}
