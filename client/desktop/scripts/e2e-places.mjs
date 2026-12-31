#!/usr/bin/env node
// The Places page, end to end: the client in its window, pressed as a player would press it, over the strategic server's own world, map API and rules. The
// player rules a nation beside another at peace with it: they send somebody to keep a place, leave troops with it, are asked twice before marching into the
// other nation's land, and send a spy who reports. The days are moved by this script. Screenshots go to the folder given.
//   node scripts/e2e-places.mjs [outDir]      (Linux, with Xvfb; npm install done here and in strategic-server; AOW_E2E_PORT: the first of its 2 ports)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath, pathToFileURL } from 'node:url';

const require = createRequire(import.meta.url), { WebSocket } = require('ws'), CLIENT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..'), SERVER = path.resolve(CLIENT, '../../strategic-server/src');
const src = (m) => import(pathToFileURL(path.join(SERVER, `${m}.js`)).href), OUT = path.resolve(process.argv[2] || path.join(os.tmpdir(), 'aow-e2e-places')), HOME = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-places-')), PORT = Number(process.env.AOW_E2E_PORT || 4086);
const sleep = (ms) => new Promise((r) => setTimeout(r, ms)), until = async (what, test, ms = 20000) => { for (const t = Date.now(); Date.now() - t < ms; await sleep(150)) { const v = await test(); if (v) return v; } throw new Error(`never: ${what}`); };
const cleanup = [() => fs.rmSync(HOME, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 })], done = (code) => { for (const f of cleanup.reverse()) try { f(); } catch { /* gone already */ } process.exit(code); }, checks = [], check = (what, ok) => { checks.push(!!ok); console.log(ok ? 'PASS' : 'FAIL', what); };
for (const e of ['uncaughtException', 'unhandledRejection']) process.on(e, async (x) => { console.error(x); try { console.error((await text('#placesPage')).slice(0, 1500)); await shot('failure'); } catch { /* no window */ } done(1); });
for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => done(130)); fs.mkdirSync(OUT, { recursive: true });

// ── the world: the player joins a nation as anybody does, and is made its ruler; another nation, at peace, beside it ──
const { createWorld, rulerOf, step, atWar } = await src('sim'), { refreshLeader, addMember } = await src('hierarchy'), { stepCities } = await src('cities'), { Bridge, PROTOCOL, proofFor } = await src('bridge'), { Players, ensureSeason } = await src('players'), { startMapServer } = await src('mapapi');
const w = createWorld({ seed: 3, sites: 60, startFactions: 2, bots: 0 }), [a, b] = [...w.factions.values()]; w.squads.clear(); ensureSeason(w, {});
const from = w.sites.find((s) => s.owner === a.id && s.neighbors.some((n) => w.sites[n].owner === b.id && n !== b.capital)) ?? (() => { throw new Error('no border'); })(), to = w.sites[from.neighbors.find((n) => w.sites[n].owner === b.id && n !== b.capital)];
const bridge = new Bridge({ getWorld: () => w, key: 'ab'.repeat(32) }), sent = [], link = bridge.connect({ send: (m) => sent.push(m), close: () => {} }); bridge.receive(link, { t: 'auth', v: PROTOCOL, id: 'g', proof: proofFor('ab'.repeat(32), sent[0].nonce, 'g') });
setInterval(() => bridge.receive(link, { t: 'ping' }), 10000).unref(); bridge.receive(link, { t: 'player_join', uid: 'kmp:Ana', name: 'Ana', x: 0, z: 0, id: 1 });
const server = startMapServer({ getWorld: () => w, players: new Players({ getWorld: () => w, bridge, founding: null }), port: PORT }); cleanup.push(() => server.close?.());
const key = '1'.repeat(64); fs.mkdirSync(path.join(HOME, 'keys'), { recursive: true }); fs.writeFileSync(path.join(HOME, 'keys', `aow-127.0.0.1_${PORT}.key`), key);
fs.writeFileSync(path.join(HOME, 'client-settings.json'), JSON.stringify({ v: 2, name: 'Ana', server: `127.0.0.1:${PORT}`, game: '127.0.0.1:27015' }));
const joined = await (await fetch(`http://127.0.0.1:${PORT}/v1/play`, { method: 'POST', headers: { authorization: `Bearer ${key}`, 'content-type': 'application/json' }, body: JSON.stringify({ name: 'Ana', newName: 'Sun Ce', faction: { choice: 'join', id: a.id } }) })).json(); if (!joined.created) throw new Error(JSON.stringify(joined));
for (const f of [a, b]) { f.ai = false; f.treasury = 9000; f.protectedUntil = 0; f.archetype = 'builder'; }
const me = a.members.find((m) => m.name === 'Sun Ce'); rulerOf(a).rank = 'officer'; me.rank = 'ruler'; refreshLeader(w, a); from.garrison = 400; stepCities(w);
const keeper = addMember(w, a, { rank: 'member', site: a.capital, loyalty: 90, name: 'Lu Su' }), spy = addMember(w, a, { rank: 'member', site: a.capital, loyalty: 90, name: 'Gan Ning' });

// ── the client, through Chromium's debugging port ──
const screen = `:${90 + (PORT % 10)}`, xvfb = spawn('Xvfb', [screen, '-screen', '0', '1400x900x24'], { stdio: 'ignore' }); cleanup.push(() => xvfb.kill()); await sleep(1000);
const client = spawn(require('electron'), ['--no-sandbox', '--disable-gpu', `--remote-debugging-port=${PORT + 1}`, CLIENT], { env: { ...process.env, DISPLAY: screen, AOW_HOME: HOME, AOW_NO_UPDATE: '1', AOW_SHOT: '' }, stdio: 'ignore' }); cleanup.push(() => client.kill());
const at = await until('the window', async () => (await fetch(`http://127.0.0.1:${PORT + 1}/json/list`).then((r) => r.json()).catch(() => [])).find((t) => t.type === 'page')?.webSocketDebuggerUrl, 30000), ws = new WebSocket(at), waiting = new Map(); let n = 0;
ws.on('message', (d) => { const m = JSON.parse(d); waiting.get(m.id)?.(m); waiting.delete(m.id); }); const ask = (method, params) => new Promise((res, rej) => { const id = ++n; waiting.set(id, (m) => (m.error ? rej(new Error(m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id, method, params })); });
await new Promise((r) => ws.on('open', r));
const js = async (expression) => { const r = await ask('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text); return r.result.value; };
const text = async (sel) => (await js(`document.querySelector(${JSON.stringify(sel)})?.innerText ?? ''`)).replace(/\s+/g, ' '), see = (what, sel = '#placesPage', ms) => until(`${sel} to say ${what}`, async () => (what.test(await text(sel)) ? text(sel) : null), ms);
const press = (sel) => until(sel, () => js(`(() => { const b = document.querySelector(${JSON.stringify(sel)}); b?.click(); return !!b; })()`)), shot = async (name) => fs.writeFileSync(path.join(OUT, `${name}.png`), Buffer.from((await ask('Page.captureScreenshot', { format: 'png' })).data, 'base64'));
const choose = (key, value) => until(`the choice ${key}`, () => js(`(() => { const s = document.querySelector('[data-do="pick"][data-key=${JSON.stringify(key)}]'); if (!s) return false; s.value = ${JSON.stringify(String(value))}; s.dispatchEvent(new Event('change', { bubbles: true })); return true; })()`));
await until('the page', () => js("typeof aowShow === 'function' && !!document.querySelector('#statusClient')?.innerText")); await see(/Sun Ce/, '#meCard');

await press('[data-page="places"]'); const first = await see(/Our places/); check(`the places and who keeps them (${first.match(/Kept by .+? loyalty \d+/)?.[0]})`, /a notable of the place/.test(first)); await shot('1-places');
await choose(`keeper:${from.id}`, keeper.id); await press(`[data-do="appoint"][data-site="${from.id}"]`); await see(/Kept by Lu Su sent by the court/); check('somebody of the court was sent to keep a place', from.magistrate?.member === keeper.id); await shot('2-sent-to-keep-it');

// an army at the border: troops left with the place, and a march into the land of a nation at peace
const { raiseArmy } = await src('sim'), raised = raiseArmy(w, a.id, { from: from.id, troops: 200 }); if (!raised.ok) throw new Error(raised.reason); const army = w.armies.get(raised.army), was = from.garrison;
await see(/Our armies/); await choose(`n:${army.id}`, 25); await press(`[data-do="station"][data-army="${army.id}"]`); await until('the troops', () => from.garrison === was + 25); check('troops were left with the garrison', true);
await choose(`to:${army.id}`, to.id); await press(`[data-do="march"][data-army="${army.id}"]`); const asked = await see(/An act of war/); await shot('3-an-act-of-war');
check(`marching into the land of a nation at peace takes a second press (${asked.match(/That road crosses the land of .+?: marching there is an act of war/)?.[0]})`, !army.path.length && !army.cross);
await press('[data-do="cross"]'); await until('the march', () => army.cross === true && army.path.length > 0); check('at the second press the army marched', true);

// a spy who reports
await choose('spy', spy.id); await choose('nation', b.id); await press('[data-do="send"]'); await see(/Gan Ning in .+ a recruit/); check('a spy was sent', a.agents.some((x) => x.name === 'Gan Ning')); await shot('4-a-spy-abroad');
w.rng.chance = () => false; for (let i = 0; i < 10; i++) step(w); await see(/What our spies have told/, '#placesPage', 30000); await js("document.querySelector('#placesPage .panel:last-child')?.scrollIntoView()"); await shot('5-what-they-told');
check(`and reported (${(await text('#placesPage')).match(/told by Gan Ning/)?.[0]})`, a.intel.length > 0);
const crossed = w.events.find((e) => e.type === 'trespass'); check(`as the army came into their land, they went to war (${crossed?.text})`, crossed && atWar(w, a.id, b.id));
console.log(`screenshots in ${OUT}`); done(checks.every(Boolean) ? 0 : 1);
