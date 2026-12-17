#!/usr/bin/env node
// The Battle page, end to end: the client in its window, pressed as a player would press it, over the strategic server's own world, map API and rules, with
// two armies before a town and the player general of one. The other side is moved by this script, and so are the days. Screenshots go to the folder given.
//   node scripts/e2e-battle.mjs [outDir]      (Linux, with Xvfb; npm install done here and in strategic-server; AOW_E2E_PORT: the first of its 2 ports)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath, pathToFileURL } from 'node:url';

const require = createRequire(import.meta.url), { WebSocket } = require('ws'), CLIENT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..'), SERVER = path.resolve(CLIENT, '../../strategic-server/src');
const src = (m) => import(pathToFileURL(path.join(SERVER, `${m}.js`)).href), OUT = path.resolve(process.argv[2] || path.join(os.tmpdir(), 'aow-e2e-battle')), HOME = fs.mkdtempSync(path.join(os.tmpdir(), 'aow-battle-')), PORT = Number(process.env.AOW_E2E_PORT || 4080);
const sleep = (ms) => new Promise((r) => setTimeout(r, ms)), until = async (what, test, ms = 20000) => { for (const t = Date.now(); Date.now() - t < ms; await sleep(150)) { const v = await test(); if (v) return v; } throw new Error(`never: ${what}`); };
const cleanup = [], done = (code) => { for (const f of cleanup.reverse()) try { f(); } catch { /* gone already */ } process.exit(code); }, checks = [], check = (what, ok) => { checks.push(!!ok); console.log(ok ? 'PASS' : 'FAIL', what); };
for (const e of ['uncaughtException', 'unhandledRejection']) process.on(e, async (x) => { console.error(x); try { console.error((await text('#battlePage')).slice(0, 1500)); await shot('failure'); } catch { /* no window */ } done(1); });
for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => done(130)); fs.mkdirSync(OUT, { recursive: true });

// ── the world: the player joins a nation as anybody does, and is made its general before an enemy army ──
const { createWorld, declareWar, raiseArmy } = await src('sim'), { stepArmies } = await src('armies'), { addMember } = await src('hierarchy'), { battleAt } = await src('battle'), { unitsOf } = await src('units'), duel = await src('duel'), { Bridge, PROTOCOL, proofFor } = await src('bridge'), { Players, ensureSeason } = await src('players'), { startMapServer } = await src('mapapi');
const w = createWorld({ seed: 5, sites: 60, startFactions: 2, bots: 0 }), [a, b] = [...w.factions.values()]; let from, target; w.squads.clear(); ensureSeason(w, {});
for (const s of w.sites) for (const n of s.neighbors) if (!from && s.owner === a.id && w.sites[n].owner == null) { from = s; target = w.sites[n]; target.owner = b.id; } // they stand next to each other
const bridge = new Bridge({ getWorld: () => w, key: 'ab'.repeat(32) }), sent = [], link = bridge.connect({ send: (m) => sent.push(m), close: () => {} }); bridge.receive(link, { t: 'auth', v: PROTOCOL, id: 'g', proof: proofFor('ab'.repeat(32), sent[0].nonce, 'g') });
setInterval(() => bridge.receive(link, { t: 'ping' }), 10000).unref(); bridge.receive(link, { t: 'player_join', uid: 'kmp:Ana', name: 'Ana', x: 0, z: 0, id: 1 });
const server = startMapServer({ getWorld: () => w, players: new Players({ getWorld: () => w, bridge, founding: null }), port: PORT }); cleanup.push(() => server.close?.());
const key = '1'.repeat(64); fs.mkdirSync(path.join(HOME, 'keys'), { recursive: true }); fs.writeFileSync(path.join(HOME, 'keys', `aow-127.0.0.1_${PORT}.key`), key);
fs.writeFileSync(path.join(HOME, 'client-settings.json'), JSON.stringify({ v: 2, name: 'Ana', server: `127.0.0.1:${PORT}`, game: '127.0.0.1:27015' }));
const joined = await (await fetch(`http://127.0.0.1:${PORT}/v1/play`, { method: 'POST', headers: { authorization: `Bearer ${key}`, 'content-type': 'application/json' }, body: JSON.stringify({ name: 'Ana', newName: 'Guan Yu', faction: { choice: 'join', id: a.id } }) })).json(); if (!joined.created) throw new Error(JSON.stringify(joined));
for (const f of [a, b]) { f.ai = false; f.treasury = 9000; f.archetype = 'builder'; } declareWar(w, a.id, b.id); from.terrain = 'plains'; from.garrison = target.garrison = 900;
const me = a.members.find((m) => m.name === 'Guan Yu'), them = Object.assign(addMember(w, b, { rank: 'marshal', site: b.capital, loyalty: 90, name: 'Hua Xiong' }), { skill: 0.75, temper: 1 }), second = Object.assign(addMember(w, b, { rank: 'officer', site: b.capital, loyalty: 90, name: 'Li Ru' }), { skill: 0.4, temper: 0.3 }); Object.assign(me, { rank: 'marshal', skill: 0.68 });
const day = (n = 1) => { for (let i = 0; i < n; i++) { w.tick++; stepArmies(w); for (const x of [A, B]) if (x) Object.assign(x, { troops: 400 + x.id * 7, morale: 80, supply: 20 }); } }; let A = null, B = null;

// ── the client, through Chromium's debugging port ──
const screen = `:${90 + (PORT % 10)}`, xvfb = spawn('Xvfb', [screen, '-screen', '0', '1400x900x24'], { stdio: 'ignore' }); cleanup.push(() => xvfb.kill()); await sleep(1000);
const client = spawn(require('electron'), ['--no-sandbox', '--disable-gpu', `--remote-debugging-port=${PORT + 1}`, CLIENT], { env: { ...process.env, DISPLAY: screen, AOW_HOME: HOME, AOW_NO_UPDATE: '1', AOW_SHOT: '' }, stdio: 'ignore' }); cleanup.push(() => client.kill());
const at = await until('the window', async () => (await fetch(`http://127.0.0.1:${PORT + 1}/json/list`).then((r) => r.json()).catch(() => [])).find((t) => t.type === 'page')?.webSocketDebuggerUrl, 30000), ws = new WebSocket(at), waiting = new Map(); let n = 0; await new Promise((res, rej) => { ws.on('open', res); ws.on('error', rej); });
ws.on('message', (d) => { const m = JSON.parse(d); waiting.get(m.id)?.(m); waiting.delete(m.id); }); const ask = (method, params) => new Promise((res, rej) => { const id = ++n; waiting.set(id, (m) => (m.error ? rej(new Error(m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id, method, params })); });
const js = async (expression) => { const r = await ask('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text); return r.result.value; };
const text = async (sel) => (await js(`document.querySelector(${JSON.stringify(sel)})?.innerText ?? ''`)).replace(/\s+/g, ' '), see = (what, sel = '#battlePage', ms) => until(`${sel} to say ${what}`, async () => (what.test(await text(sel)) ? text(sel) : null), ms);
const press = (sel) => until(sel, () => js(`(() => { const b = document.querySelector(${JSON.stringify(sel)}); b?.click(); return !!b; })()`)), shot = async (name) => fs.writeFileSync(path.join(OUT, `${name}.png`), Buffer.from((await ask('Page.captureScreenshot', { format: 'png' })).data, 'base64'));
await until('the page', () => js("typeof aowShow === 'function' && !!document.querySelector('#statusClient')?.innerText")); await see(/Guan Yu/, '#meCard');

await press('[data-page="battle"]'); check(`in peace the page says so (${(await see(/is in no battle now/)).slice(0, 60)}…)`, true); await shot('1-peace');
const raise = (f, place, general) => { const r = raiseArmy(w, f.id, { from: place.id, troops: 400, general: general.id }); if (!r.ok) throw new Error(r.reason); return w.armies.get(r.army); }; A = raise(a, from, me); B = raise(b, target, them); B.site = from.id; B.supply = 20; day(); const bt = battleAt(w, from.id); bt.duel = null;
await see(/Call somebody out/); await see(/Challenge with terms/); await shot('2-parley'); await press('[data-do="call"]'); await see(/Hua Xiong accepted/); check('before the fight the leader offered terms, and they were accepted', bt.duel?.answer === true && !bt.duel.amid);
await press('[data-do="slot"][data-i="0"]'); await js("document.querySelector('input[name=\"as\"][value=\"stand\"]').click()"); await press('[data-do="plan"]'); await until('the plan', () => bt.duel.plans?.some(Boolean)); const k = bt.sides.findIndex((s) => s.faction === a.id) === bt.duel.by ? 0 : 1; check(`the plan arrived (${bt.duel.plans[k]}, ${bt.duel.wills[k]})`, bt.duel.plans[k] === 'ggfpg' && bt.duel.wills[k] === 'stand'); await shot('3-plan');

bt.duel.plans[1 - k] = 'g'; bt.duel.wills[1 - k] = 'stand'; while (bt.stage !== 'duel') day(); await see(/Both armies stand and watch/); day(); const blows = bt.duel.blows.length; await see(/They charged/); await sleep(1500); await shot('4-blow-by-blow');
await until(`${blows} blows told`, async () => (await js("document.querySelectorAll('.blows li').length")) === blows, 25000); check(`a day of the duel was told blow by blow (${blows})`, true); await shot('5-a-day-of-it');
while (bt.duel.end == null) day(); const end = bt.duel.end; await see(/felled|parted with honour|Night fell/, '.d-end', 40000); check(`and how it ended (${end}: ${await text('.d-end')})`, true); await shot('6-the-end'); bt.duel = null; delete bt.duels; for (const s of bt.sides) delete s.out; bt.fallen.length = 0; delete me.hurt; delete them.hurt; them.jail = null; B.general = them.id; if (!b.members.includes(them)) b.members.push(them);
for (const x of [A, B]) Object.assign(x, { site: from.id, path: [], mission: 'idle', target: null }); while (bt.stage !== 'fight') day();

const [u] = unitsOf(B); u.leader = { ...u.leader, member: second.id }; await see(/Li Ru/); await see(/Challenge/); await shot('7-whom-to-call'); check(`in the fight, each of them with the odds (${(await text('.foes')).slice(0, 90)}…)`, /Hua Xiong.*Li Ru/.test(await text('.foes')));
await press('[data-page="hall"]'); const mine = bt.sides.findIndex((s) => s.faction === a.id); duel.offer(w, bt, 1 - mine, duel.fightersOf(w, bt, 1 - mine)[0], duel.fightersOf(w, bt, mine)[0], true); await until('the dot', () => js("!document.getElementById('callDot').hidden"), 30000); check('called out while looking at another page, the Battle page is marked', true);
await press('[data-page="battle"]'); await see(/Hua Xiong calls you out/); await shot('8-called-out'); await press('[data-do="accept"]'); await until('the duel', () => duel.running(bt.duel)); check('the player accepted', true);
await press('[data-do="strike"]'); await see(/the worst disgrace/); await js("document.querySelector('.others').scrollIntoView({ block: 'center' })"); await shot('9-the-worst-disgrace'); check('to break in, the page says what it costs first, and nothing is sent', bt.duel.strike == null);
await press('[data-do="withdraw"]'); await see(/it is a disgrace/); await press('[data-do="withdraw"]'); await until('the order', () => bt.duel.wills.includes('now')); day(); check(`and to flee as well (${await see(/Guan Yu turned and fled/, '.d-end', 30000)})`, true); await press('[data-do="rules"]'); await see(/Nobody fights alone without leave/); await js("document.querySelector('.code').scrollIntoView()"); await shot('10-the-code');
console.log(`screenshots in ${OUT}`); done(checks.every(Boolean) ? 0 : 1);
