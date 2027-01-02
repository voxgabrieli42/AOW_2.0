// The creators' mods this server runs (docs/platform/MODS.md): beta.json names them, and the same code as the players' launcher (client/desktop/lib/mods.js)
// installs them, from the same catalogue, so both sides have the same files. The copy of Kenshi stays as it is.
import { createRequire } from 'node:module';
import { BETA, FILES } from './config.mjs';
import { fetchChecked, unzip } from './meitou.mjs';

const { Mods, CATALOGUE, plan } = createRequire(import.meta.url)('../client/desktop/lib/mods.js');

// What beta.json asks for, as the players' clients are told: [{ id, version, file }] in load order.
export const modsOf = (beta = BETA, catalogue = CATALOGUE) => plan(beta.mods ?? [], catalogue);

// The folder the game is shown instead of the copy of Kenshi, and the list of mods for it. None: the copy itself, and an empty list.
export async function readyMods({ kenshi, beta = BETA, dir = FILES.view, catalogue = CATALOGUE, log = console.log, tell = () => {}, fetchImpl = fetch }) {
  const list = modsOf(beta, catalogue); if (!list.length) return null;
  const mods = new Mods({ dir, catalogue, unzip, download: ({ url, sha256, file }) => { log(`downloading ${url.split('/').pop()}`); return fetchChecked({ url, sha256, file, fetchImpl }); } });
  mods.on('state', (s) => s.progress && tell(`installing ${s.progress.name} (${s.progress.n} of ${s.progress.of})`));
  const r = await mods.ready(list, { kenshi }); log(`mods: ${list.map((m) => `${m.id} ${m.version}`).join(', ')}`); return r;
}
