#!/usr/bin/env node
// A load test of the beta server's game server with Meitou's own bot swarm, on one machine (bots, not players):
//   node loadtest/meitou/setup.mjs                                            once: ~/aow-lt from the beta's folder
//   node loadtest/meitou/run.mjs --bots 50 --layout spread --seconds 100     one run; writes <to>/out/<bots>-<layout>/result.json and prints a table row
// Each run starts the real keeper (server/game.mjs: the same mods, arguments and ArtOfWar mod as the beta, plus --low-end --texture-quality 4) on its own
// ports from a fresh copy of the seed save, joins the bots (MeitouClient --connect tcp://… --bots n, in another process), moves them for the layout, waits for
// them to settle, then measures for --seconds from Meitou's own log lines: the server's "hub" line (every 10 s) and the bots' line.
//   --layout crowded   every bot's clan starts in The Hub, where Meitou puts new clans: they stay in one town
//   --layout spread    each bot's clan is moved to a town of its own with the console's `tp` (the 262 towns of the map, evenly through the list)
// The run stops, with what it had, if the memory available falls under 2.5 GB or the server and bots hold more than 4 GB between them. Everything it starts
// is stopped at the end; nothing else is touched. Ports 4030 (game), 4031 (console), 4032 (the mod's map API).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn, spawnSync } from 'node:child_process';
import { Rcon } from '../../strategic-server/src/rcon.js';

const arg = (n, d) => { const i = process.argv.indexOf(n); return i > 0 ? process.argv[i + 1] : d; };
const to = path.resolve(arg('--to', path.join(os.homedir(), 'aow-lt'))), N = Number(arg('--bots', 50)), layout = arg('--layout', 'crowded'), seconds = Number(arg('--seconds', 100)), settle = Number(arg('--settle', 30));
const base = Number(arg('--port', 4030)), repo = path.resolve(path.dirname(new URL(import.meta.url).pathname), '../..'), meitouVersion = JSON.parse(fs.readFileSync(path.join(to, 'beta.json'), 'utf8')).meitou;
const home = path.join(to, 'home'), out = path.join(to, 'out', `${N}-${layout}`), sleep = (ms) => new Promise((r) => setTimeout(r, ms)), HZ = 100;
fs.rmSync(out, { recursive: true, force: true }); fs.mkdirSync(out, { recursive: true });

const meminfo = () => { const t = fs.readFileSync('/proc/meminfo', 'utf8'); return Number(/MemAvailable:\s+(\d+)/.exec(t)[1]) / 1024; };
const status = (pid) => { try { const t = fs.readFileSync(`/proc/${pid}/status`, 'utf8'); return { rss: Number(/VmRSS:\s+(\d+)/.exec(t)[1]) / 1024, hwm: Number(/VmHWM:\s+(\d+)/.exec(t)[1]) / 1024 }; } catch { return null; } };
const cpu = (pid) => { try { const f = fs.readFileSync(`/proc/${pid}/stat`, 'utf8').replace(/^.*\) /, '').split(' '); return (Number(f[11]) + Number(f[12])) / HZ; } catch { return null; } }; // utime + stime, seconds
const alive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };
const num = (s) => Number(s);

// Fresh world, as the beta's newest save was.
fs.rmSync(path.join(home, 'game', 'save'), { recursive: true, force: true }); fs.rmSync(path.join(home, 'data', 'hold'), { force: true });
fs.mkdirSync(path.join(home, 'game', 'save'), { recursive: true }); spawnSync('cp', ['-a', path.join(to, 'seed', 'beta'), path.join(home, 'game', 'save', 'beta')]);

const env = { ...process.env, AOW_SERVER_HOME: home, AOW_BETA_FILE: path.join(to, 'beta.json'), AOW_GAME_PORT: String(base), AOW_RCON_PORT: String(base + 1), AOW_MAP_PORT: String(base + 2), AOW_GAME_ARGS: '--low-end --texture-quality 4', AOW_BACKUP_EVERY: '0' };
const serverLog = fs.openSync(path.join(out, 'server.log'), 'w'), botLog = path.join(out, 'bots.log');
const keeper = spawn('node', [path.join(repo, 'server', 'game.mjs')], { env, stdio: ['ignore', serverLog, serverLog] }), started = [keeper];
const rcon = new Rcon({ port: base + 1, password: () => { try { return fs.readFileSync(path.join(home, 'data', 'rcon.password'), 'utf8').trim(); } catch { return null; } } });
let bots = null, gamePid = null, result = { bots: N, layout, seconds, meitou: meitouVersion, machine: `${os.cpus().length} cores, ${Math.round(os.totalmem() / 2 ** 30)} GB, shared` }, aborted = null;

async function stopAll() {
  for (const p of started) if (p.pid && alive(p.pid) && p !== keeper) p.kill('SIGTERM');
  keeper.kill('SIGTERM'); // the keeper stops the game server through its console, which saves, and then ends
  for (let t = 0; t < 120 && (alive(keeper.pid) || (gamePid && alive(gamePid))); t++) await sleep(1000);
  for (const pid of [bots?.pid, gamePid, keeper.pid]) if (pid && alive(pid)) { console.error(`still alive after 120 s, killed: ${pid}`); process.kill(pid, 'SIGKILL'); }
  rcon.close();
}

for (const sig of ['SIGINT', 'SIGTERM']) process.on(sig, async () => { console.error(`${sig}: stopping what this run started`); await stopAll(); process.exit(1); });

try {
  for (let t = 0; ; t++) { // the server is up when the keeper says so
    const g = (() => { try { return JSON.parse(fs.readFileSync(path.join(home, 'data', 'game.json'), 'utf8')); } catch { return null; } })();
    if (g?.state === 'up' && g.pid) { gamePid = g.pid; break; }
    if (t > 600 || !alive(keeper.pid)) throw new Error('the game server did not come up');
    await sleep(1000);
  }
  console.log(`server up, pid ${gamePid}, ${Math.round(status(gamePid).rss)} MB`);
  const view = path.join(home, 'kenshi-with-mods'), botData = path.join(to, 'botdata'); fs.mkdirSync(botData, { recursive: true });
  const botsOut = fs.openSync(botLog, 'w');
  bots = spawn(path.join(to, 'botexe', 'MeitouClient'), ['--connect', `tcp://127.0.0.1:${base}`, '--bots', String(N), '--mods-cfg', path.join(view, 'mods.cfg'), '--low-end', '--texture-quality', '4'],
    { cwd: botData, env: { ...process.env, KENSHI_PATH: view, MEITOU_DATA_DIR: botData }, stdio: ['ignore', botsOut, botsOut] }); started.push(bots);
  const botLines = () => fs.readFileSync(botLog, 'utf8').split('\n').filter((l) => /^bots \d+ seated/.test(l));
  for (let t = 0; ; t++) { const l = botLines().at(-1); if (l && Number(/^bots (\d+) seated/.exec(l)[1]) >= N) break; if (t > 300 || !alive(bots.pid)) throw new Error(`the bots did not all sit: ${l ?? 'no line'}`); await sleep(1000); }
  console.log(`${N} bots seated`);

  if (layout === 'spread') {
    const towns = (await rcon.command('towns', { timeout: 30000 })).split('\n').map((l) => /^\d+\s+(.+?)\s+placed town\s+(-?\d+), (-?\d+)/.exec(l)).filter(Boolean).map((m) => ({ name: m[1], x: m[2], z: m[3] }));
    const names = JSON.parse(await rcon.command('players --json')).filter((p) => p.connected).map((p) => p.name), step = towns.length / N; result.towns = towns.length;
    if (towns.length < N) throw new Error(`only ${towns.length} towns for ${N} bots`);
    for (let i = 0; i < names.length; i++) { const t = towns[Math.floor(i * step)]; const a = await rcon.command(`tp ${names[i]} --all ${t.x} ${t.z}`, { timeout: 30000 }); if (/error|no player/i.test(a) && i < 3) console.log(a.trim()); }
    console.log(`${names.length} clans moved, each to a town of its own`);
  }
  await sleep(settle * 1000); // zones load, the first keyframes go out

  // The window.
  const mark = fs.statSync(path.join(out, 'server.log')).size, botMark = botLines().length, t0 = Date.now(), c0 = [cpu(gamePid), cpu(bots.pid)]; let low = Infinity, peak = 0, peakBots = 0;
  while (Date.now() - t0 < seconds * 1000) {
    await sleep(2000); const a = meminfo(), s = status(gamePid), b = status(bots.pid); low = Math.min(low, a);
    peak = Math.max(peak, s?.rss ?? 0); peakBots = Math.max(peakBots, b?.rss ?? 0);
    if (a < 2500) { aborted = `available memory fell to ${Math.round(a)} MB`; break; }
    if ((s?.rss ?? 0) + (b?.rss ?? 0) > 4096) { aborted = `server and bots hold ${Math.round(s.rss + b.rss)} MB`; break; }
    if (!s || !b) { aborted = 'the server or the bots ended'; break; }
  }
  const wall = (Date.now() - t0) / 1000, c1 = [cpu(gamePid), cpu(bots.pid)], fin = status(gamePid), finBots = status(bots.pid);
  const log = fs.readFileSync(path.join(out, 'server.log'), 'utf8').slice(mark);
  const hubs = log.split('\n').map((l) => /hub\s+(\d+) clients, ([\d.]+) KB\/s total, ([\d.]+) KB\/s a client \(worst ([\d.]+)\); capture ([\d.]+) ms \(max ([\d.]+)\), encode ([\d.]+) ms \(max ([\d.]+)\), fan-out wall ([\d.]+) \(max ([\d.]+)\) work ([\d.]+) ms, pump ([\d.]+) \(max ([\d.]+)\); (\d+) sends, (\d+) skipped, (\d+) abandoned, (\d+) frames, (\d+) held, (\d+) dropped.*largest frame ([\d.]+) KB.*world tick ([\d.]+) ms/.exec(l)).filter(Boolean).map((m) => m.slice(1).map(num));
  const col = (i) => hubs.map((h) => h[i]), mean = (a) => (a.length ? a.reduce((x, y) => x + y, 0) / a.length : null), max = (a) => (a.length ? Math.max(...a) : null), r = (v, d = 2) => (v == null ? null : +v.toFixed(d));
  const grew = (i) => (hubs.length ? hubs.at(-1)[i] - hubs[0][i] : null), end = (i) => hubs.at(-1)?.[i] ?? null;
  const bl = botLines().slice(botMark), last = bl.at(-1) ?? '', bm = /(\d+) seated, (\d+) refused, (\d+) closed of (\d+); (\d+) frames \(([\d.]+)\/s\), ([\d.]+) KB\/s a bot, ([\d.]+) ms a frame to apply, (\d+) failed, (\d+) orders, (\d+) events, worst frame gap (\d+) ms/.exec(last);
  Object.assign(result, {
    aborted, windowSeconds: r(wall, 0), hubLines: hubs.length, clientsMin: r(Math.min(...col(0)), 0),
    worldTickMs: { mean: r(mean(col(20))), max: r(max(col(20))) },
    captureMs: { mean: r(mean(col(4))), max: r(max(col(5)), 1) }, encodeMs: { mean: r(mean(col(6))), max: r(max(col(7)), 1) },
    kbPerClient: { mean: r(mean(col(2)), 1), worst: r(max(col(3)), 1) }, kbTotal: r(mean(col(1)), 0), largestFrameKB: r(max(col(19)), 1),
    // Meitou's counters (sends, skipped, abandoned, held, dropped) run on from line to line: the figures are their growth over the window, and where they stood at its end
    sends: grew(13), skipped: grew(14), abandoned: grew(15), held: grew(17), dropped: grew(18), atEnd: { sends: end(13), skipped: end(14), abandoned: end(15), held: end(17), dropped: end(18) },
    botLine: last, bots: bm && { seated: +bm[1], refused: +bm[2], closed: +bm[3], framesPerSecond: +bm[6], kbPerBot: +bm[7], applyMs: +bm[8], framesFailed: +bm[9], worstGapMs: +bm[11] },
    serverRssPeakMB: r(Math.max(peak, fin?.hwm ?? 0), 0), serverRssHwmMB: r(fin?.hwm, 0), botsRssPeakMB: r(Math.max(peakBots, finBots?.hwm ?? 0), 0), minAvailableMB: r(low, 0),
    serverCpuPercentOfOneCore: r(100 * (c1[0] - c0[0]) / wall, 0), botsCpuPercentOfOneCore: r(100 * (c1[1] - c0[1]) / wall, 0),
  });
} catch (e) { result.error = e.message; console.error(e.message); }
finally { await stopAll(); fs.writeFileSync(path.join(out, 'result.json'), JSON.stringify(result, null, 1)); }
console.log(JSON.stringify(result, null, 1));
process.exit(result.error ? 1 : 0);
