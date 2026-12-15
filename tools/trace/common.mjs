// Shared helpers for the golden traces: doubles travel as the 16 hex digits of their IEEE-754 bits, so the C# side compares exactly.
import { pathToFileURL } from 'node:url';
import { writeFileSync } from 'node:fs';

const view = new DataView(new ArrayBuffer(8));

export function bits(v) {
  view.setFloat64(0, v);
  return view.getBigUint64(0).toString(16).padStart(16, '0');
}

export async function load(spec, module) {
  return import(pathToFileURL(`${spec}/src/${module}.js`).href);
}

export function save(out, data) {
  writeFileSync(out, JSON.stringify(data, null, 1) + '\n');
}
