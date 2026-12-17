'use strict';
// The Battle page over the real rules: battles of the strategic server's own world (strategic-server/src), seen and led through the page's clicks.
const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const Battle = require('../renderer/battle');
const { AowApi } = require('../lib/api');

const src = (m) => import(pathToFileURL(path.join(__dirname, '../../../strategic-server/src', `${m}.js`)).href);
const text = (html) => html.replace(/<[^>]+>/g, ' ').replace(/&#39;/g, '\'').replace(/&quot;/g, '"').replace(/\s+/g, ' ');

// Army A under a player, facing army B under a general whom nobody plays, at A's border place.
async function field({ fight = true, name = 'Guan Yu' } = {}) {
  const { createWorld, declareWar, raiseArmy, issueOrder } = await src('sim'), { stepArmies } = await src('armies'), { addMember } = await src('hierarchy'), { battleAt } = await src('battle'), { realmOf } = await src('realm'), { cleanOrder } = await src('bridge'), duel = await src('duel'); // cleanOrder: what is left of an order that comes over the network
  for (let seed = 1; ; seed++) {
    const w = createWorld({ seed, startFactions: 2, bots: 0 }); w.squads.clear(); const [a, b] = [...w.factions.values()]; for (const f of [a, b]) { f.ai = false; f.treasury = 9000; f.archetype = 'builder'; }
    const from = w.sites.find((s) => s.owner === a.id && s.neighbors.some((n) => w.sites[n].owner === b.id)); if (!from) continue;
    const target = w.sites[from.neighbors.find((n) => w.sites[n].owner === b.id)]; declareWar(w, a.id, b.id); from.terrain = 'plains'; from.garrison = target.garrison = 900;
    const general = (f, more) => Object.assign(addMember(w, f, { rank: 'marshal', site: f.capital, loyalty: 90 }), { skill: 0.6, temper: 1 }, more), me = general(a, { kind: 'player', name }), them = general(b, { name: 'Hua Xiong' });
    const A = w.armies.get(raiseArmy(w, a.id, { from: from.id, troops: 400, general: me.id }).army), B = w.armies.get(raiseArmy(w, b.id, { from: target.id, troops: 400, general: them.id }).army); B.site = from.id; B.supply = 20;
    const day = () => { w.tick++; stepArmies(w); }; day(); const bt = battleAt(w, from.id); bt.duel = null; while (fight && bt.stage !== 'fight') day();
    const ui = Battle.fresh(), view = (f = a, m = me) => JSON.parse(JSON.stringify(realmOf(w, f, m)));
    const look = () => { const r = view(); Battle.tell(r, ui); return Battle.page(r, ui); }, click = (what, data = {}) => { const o = Battle.act(what, data, view(), ui); return o && send(o, me); }, send = (o, m) => issueOrder(w, a.id, { ...cleanOrder(JSON.parse(JSON.stringify(o))), actor: m.id });
    return { w, a, b, A, B, me, them, bt, day, ui, view, look, click, duel, send };
  }
}
const rest = (t) => { t.A.troops = t.B.troops = 400; t.A.morale = t.B.morale = 80; };

test('battle: before the fight the leader may offer terms, with the odds of it', async () => {
  const t = await field({ fight: false }), page = t.look(); assert.match(text(page), /Challenge with terms/); assert.match(text(page), /you fell them \d+% · they fell you \d+% · you outlast the drum \d+%/);
  assert.deepEqual(t.click('call', { target: String(t.them.id), member: String(t.me.id) }), { ok: true }); assert.equal(t.bt.duel.amid, undefined); assert.match(text(t.look()), /Hua Xiong accepted\. They fight when the orders are given/);
  assert.equal(t.click('slot', { i: '1' }), null); assert.equal(t.ui.plan, 'pffpg', 'the second one changed, from guard to feint'); t.click('as', { value: 'stand' }); t.click('method', { value: 'take' }); assert.deepEqual(t.click('plan'), { ok: true });
  assert.deepEqual([t.bt.duel.plans, t.bt.duel.wills, t.bt.duel.mercies].map((x) => x.find(Boolean)), ['pffpg', 'stand', 'take']); assert.equal(t.ui.touched, false);
  while (t.bt.stage !== 'duel') t.day(); assert.match(text(t.look()), /Both armies stand and watch/);
});

test('battle: a day of a duel is told blow by blow, and the marks go with it', async () => {
  const t = await field(); t.click('call', { target: String(t.them.id), member: String(t.me.id) }); const d = t.bt.duel; assert.equal(d.answer, true); d.wills = ['stand', 'stand']; d.plans = ['g', 'g']; t.look(); t.w.tick++; t.duel.stepDuel(t.w, t.bt);
  const n = d.blows.length, first = text(t.look()); assert.ok(n >= 1); assert.match(first, /They charged, and .+ threw .+ from the saddle/); assert.equal((t.look().match(/<li><b>\d+<\/b>/g) ?? []).length, Math.min(2, n), 'one more each time');
  const end = t.bt.duel.end && /felled|Night fell/; if (end && n > 2) assert.doesNotMatch(first, new RegExp(`${end.source}|Call somebody out`), 'the end is not given away'); for (let i = 0; i < 10; i++) t.look(); if (end) assert.match(text(t.look()), end); const r = t.view(), told = Battle.told(r.battles[0], t.ui); assert.equal(told.n, n); assert.equal(told.more, false); assert.deepEqual(told.marks, r.battles[0].duel.fight.marks); assert.equal(told.drum, Math.max(0, t.duel.DRUM - n));
});

test('battle: the drum is counted as the blows are told, and a duel fought before this page existed still says how it ended', async () => {
  const blows = Array.from({ length: 10 }, () => [null, 0, 'g', 'g']), b = { id: 1, duel: { day: 1, from: 1, fight: { exchange: 10, most: 10, drum: 7, full: [4, 4], marks: [4, 4], blows } } }, ui = Battle.fresh();
  for (const [n, left] of [[0, 7], [6, 1], [7, 0], [10, 0]]) { ui.shown.set(Battle.key(b), n); assert.equal(Battle.told(b, ui).drum, left, `after ${n}`); }
  const t = await field(), by = t.bt.sides.findIndex((s) => s.faction === t.a.id); t.bt.duel = { by, from: t.me.id, to: t.them.id, answer: 'fought', day: t.w.tick - 5, winner: t.me.id, loser: t.them.id, fate: 'maimed', kept: false };
  assert.match(text(t.look()), /Guan Yu felled Hua Xiong, who was carried off the field\. Their side broke the terms and fought on\./); t.bt.duel = { by, from: t.me.id, to: t.them.id, answer: false, day: t.w.tick - 5 }; assert.match(text(t.look()), /Hua Xiong refused\./);
});

test('battle: called out, the player sees the odds and what refusing costs, and answers', async () => {
  for (const [what, end] of [['accept', null], ['refuse', 'refused']]) {
    const t = await field(); const [x] = t.duel.fightersOf(t.w, t.bt, t.bt.sides.findIndex((s) => s.faction === t.b.id)), me = t.duel.fightersOf(t.w, t.bt, t.bt.sides.findIndex((s) => s.faction === t.a.id))[0];
    t.duel.offer(t.w, t.bt, t.bt.sides.findIndex((s) => s.faction === t.b.id), x, me, true); const p = text(t.look()); assert.match(p, /Hua Xiong calls you out/); assert.doesNotMatch(p, /waits for Guan Yu/); assert.match(p, /to refuse costs your army some heart/); assert.deepEqual(t.click(what), { ok: true }); assert.equal(t.bt.duel.end ?? null, end);
  }
});

test('battle: what is a disgrace takes two presses, and says what it costs first', async () => {
  const t = await field(); t.click('call', { target: String(t.them.id), member: String(t.me.id) }); assert.equal(t.bt.duel.answer, true);
  assert.equal(t.click('strike'), null); assert.match(text(t.look()), /the worst disgrace: your armies here lose heart \(25\).*sixty days/); t.click('rules'); assert.doesNotMatch(text(t.look()), /worst disgrace: your armies/, 'another press takes it back');
  assert.equal(t.click('withdraw'), null); assert.match(text(t.look()), /it is a disgrace\. You leave this battle/); assert.deepEqual(t.click('withdraw'), { ok: true, honour: false }); t.day(); assert.match(text((t.look(), t.look())), /Guan Yu turned and fled from Hua Xiong.*You are out of this battle and can fight nobody in it/);
});

test('battle: the troops cheer, and break in at the second press', async () => {
  const t = await field(); t.them.temper = 0.5; const led = Object.assign((await src('hierarchy')).addMember(t.w, t.a, { rank: 'officer', site: t.a.capital, name: 'Zhou Cang' }), { skill: 0.6 }), unit = (await src('units')).unitsOf(t.A)[0]; unit.leader = { ...unit.leader, member: led.id }; t.them.temper = 1;
  assert.equal(t.click('call', { target: String(t.them.id), member: String(led.id) }).ok, true, 'somebody they command fights'); assert.equal(t.bt.duel.from, led.id); t.bt.duel.wills = ['stand', 'stand']; assert.match(text(t.look()), /How Zhou Cang fights.*Have the troops cheer.*Break in/);
  assert.deepEqual(t.click('cheer'), { ok: true }); assert.doesNotMatch(text(t.look()), /Have the troops cheer/, 'once'); const was = t.A.morale; assert.equal(t.click('strike'), null); assert.equal(t.bt.duel.strike, undefined); assert.match(text(t.look()), /Yes, break the duel/);
  assert.deepEqual(t.click('strike'), { ok: true }); t.duel.stepDuel(t.w, t.bt); assert.equal(t.bt.duel.end, 'broken in'); assert.equal(t.A.morale, was - 25); for (let i = 0; i < 3; i++) t.look(); assert.match(text(t.look()), /Nobody takes .+'s word until day \d+.*Troops broke into the duel of Zhou Cang and Hua Xiong.*Call somebody out.*The lines have only just closed after the last duel: wait a day/);
});

test('battle: a soldier joins the ranks and fights with the general\'s leave', async () => {
  const t = await field(), { addMember } = await src('hierarchy'), man = Object.assign(addMember(t.w, t.a, { rank: 'member', site: t.a.capital, kind: 'player', name: 'Zhou Cang' }), { skill: 0.2 }), ui = Battle.fresh();
  const see = () => { const r = t.view(t.a, man); Battle.tell(r, ui); return [r, text(Battle.page(r, ui))]; }, press = (what, data) => t.send(Battle.act(what, data, t.view(t.a, man), ui), man);
  assert.match(see()[1], /You serve in no army.*Join its ranks/); assert.equal(press('serve', { army: String(t.A.id) }).ok, true); assert.match(see()[1], /Guan Yu leads this army: ask them for leave/);
  assert.match(text(t.look()), /call somebody out without asking me/); assert.deepEqual(t.click('leave', { on: true }), { ok: true }); rest(t); const [r, p] = see(); assert.doesNotMatch(p, /ask them for leave/); assert.equal(r.battles[0].room.ours.find((x) => x.you).name, 'Zhou Cang');
  assert.equal(press('call', { member: String(man.id), target: String(t.them.id) }).ok, true); assert.equal(t.bt.duel.from, man.id);
});

test('battle: nothing a name may hold gets into the page, and the page stands without a nation or a battle', async () => {
  const t = await field({ name: '<img src=x onerror=alert(1)>"\'&' }); t.them.name = '<script>x</script>'; t.click('call', { target: String(t.them.id), member: String(t.me.id) }); t.day(); for (let i = 0; i < 12; i++) t.look();
  assert.doesNotMatch(t.look(), /<img|<script/); assert.match(Battle.page(null, Battle.fresh(), 'Take the <field> first'), /Take the &lt;field&gt; first/);
  const r = t.view(); r.battles = []; assert.match(text(Battle.page(r, Battle.fresh())), /is in no battle now/); const rules = text(Battle.page(null, { ...Battle.fresh(), rules: true })); assert.match(rules, /Nobody fights alone without leave\./); assert.match(rules, /Zuozhuan/);
});

test('battle: what the page asks of the server', async () => {
  const sent = [], api = new AowApi({ server: 'h:4043', name: 'Sun Wu', key: 'b'.repeat(64), fetchImpl: async (url, o) => { sent.push([url, o.method, o.body && JSON.parse(o.body)]); return new Response('{"order":{"ok":true}}'); } });
  await api.realm(); await api.order({ type: 'answer_duel', on: true }); assert.deepEqual(sent, [['http://h:4043/v1/realm?name=Sun+Wu', 'GET', undefined], ['http://h:4043/v1/order', 'POST', { name: 'Sun Wu', order: { type: 'answer_duel', on: true } }]]);
});
