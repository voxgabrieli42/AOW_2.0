'use strict';
// The Places page over the real rules: a nation of the strategic server's own world (strategic-server/src), its places kept, its armies marched and its
// spies sent through the page's clicks.
const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const Places = require('../renderer/places');

const src = (m) => import(pathToFileURL(path.join(__dirname, '../../../strategic-server/src', `${m}.js`)).href);
const text = (html) => html.replace(/<[^>]+>/g, ' ').replace(/&#39;/g, '\'').replace(/&quot;/g, '"').replace(/\s+/g, ' ');

// Nation a, ruled by a player, beside nation b at peace with it; a's place `from` borders b's place `to`.
async function realm({ name = 'Sun Ce' } = {}) {
  const { createWorld, issueOrder, rulerOf, step } = await src('sim'), { addMember } = await src('hierarchy'), { realmOf } = await src('realm'), { cleanOrder } = await src('bridge'), { mapDocument } = await src('mapapi'), { stepCities } = await src('cities');
  for (let seed = 1; ; seed++) {
    const w = createWorld({ seed, startFactions: 2, bots: 0 }); w.squads.clear(); const [a, b] = [...w.factions.values()]; for (const f of [a, b]) { f.ai = false; f.treasury = 9000; f.protectedUntil = 0; }
    const from = w.sites.find((s) => s.owner === a.id && s.neighbors.some((n) => w.sites[n].owner === b.id && n !== b.capital)); if (!from) continue;
    const to = w.sites[from.neighbors.find((n) => w.sites[n].owner === b.id && n !== b.capital)], me = rulerOf(a); me.kind = 'player'; me.name = name; from.garrison = 400; stepCities(w);
    const keeper = addMember(w, a, { rank: 'member', site: a.capital, loyalty: 90, name: 'Lu Su' }), spy = addMember(w, a, { rank: 'member', site: a.capital, loyalty: 90, name: 'Gan Ning' });
    const ui = Places.fresh(), view = () => JSON.parse(JSON.stringify(realmOf(w, a, me))), map = () => JSON.parse(JSON.stringify(mapDocument(w)));
    const look = () => Places.page(view(), map(), ui), send = (o) => issueOrder(w, a.id, { ...cleanOrder(JSON.parse(JSON.stringify(o))), actor: me.id });
    const click = (what, data = {}) => { const o = Places.act(what, data, view(), ui); if (!o) return null; const r = JSON.parse(JSON.stringify(send(o))); Places.answered(o, r, ui); return r; };
    return { w, a, b, from, to, me, keeper, spy, ui, view, look, click, step };
  }
}

test('places: who keeps each place, its works, and somebody of the court sent to keep one', async () => {
  const t = await realm(), page = text(t.look());
  assert.match(page, /Our places/); assert.match(page, new RegExp(`${t.from.name}.*Kept by .+ a notable of the place · skill \\d+% · loyalty \\d+`));
  t.click('pick', { key: `keeper:${t.from.id}`, value: String(t.keeper.id) }); assert.deepEqual(t.click('appoint', { site: String(t.from.id) }), { ok: true });
  assert.match(text(t.look()), /Kept by Lu Su sent by the court/); assert.match(text(t.look()), /Let the notable keep it/);
  assert.deepEqual(t.click('dismiss', { site: String(t.from.id) }), { ok: true }); assert.doesNotMatch(text(t.look()), /Kept by Lu Su/);
  t.click('pick', { key: `keeper:${t.from.id}`, value: String(t.me.id) }); t.click('appoint', { site: String(t.from.id) }); assert.equal(t.ui.message, 'Not done: not that person.', 'the ruler keeps no place, and the page says why');
});

test('places: towers need a wall, turrets a tower; the page says so before the server does', async () => {
  assert.equal(Places.unbuildable({ wall: 0, tower: 0, turret: 0, gate: 0 }, 'tower'), 'needs a wall first');
  assert.equal(Places.unbuildable({ wall: 1, tower: 0, turret: 0, gate: 0 }, 'turret'), 'needs an archers\' tower first');
  assert.equal(Places.unbuildable({ wall: 1, tower: 4, turret: 0, gate: 1 }, 'tower'), '4 at most'); assert.equal(Places.unbuildable({ wall: 1, tower: 0, turret: 0, gate: 1 }, 'gate'), 'there is one already'); assert.equal(Places.unbuildable({ wall: 1, tower: 1, turret: 0, gate: 0 }, 'gate'), null);
  const t = await realm(); t.from.buildings.wall = 1; const page = text(t.look()); assert.match(page, /Build an archers' tower \(50 gold\)/); assert.match(page, /harpoon turret: needs an archers' tower first/);
});

test('places: an army leaves troops with its place and takes them back, and the land of a nation at peace takes a second press', async () => {
  const t = await realm(), { raiseArmy } = await src('sim'), army = raiseArmy(t.w, t.a.id, { from: t.from.id, troops: 200 }).army, was = t.from.garrison;
  t.click('pick', { key: `n:${army}`, value: '30' }); assert.deepEqual(t.click('station', { army: String(army) }), { ok: true, troops: 30 }); assert.equal(t.from.garrison, was + 30);
  assert.deepEqual(t.click('muster', { army: String(army) }), { ok: true, troops: 30 });
  t.click('pick', { key: `to:${army}`, value: String(t.to.id) }); const r = t.click('march', { army: String(army) });
  assert.equal(r.code, 'crossing'); assert.deepEqual(r.lands, [t.b.id]); assert.equal(t.ui.message, '', 'no refusal shown: a question');
  const asked = text(t.look()); assert.match(asked, new RegExp(`An act of war That road crosses the land of ${t.b.name}: marching there is an act of war`)); assert.match(asked, /March anyway/);
  assert.equal(t.click('stay'), null); assert.doesNotMatch(text(t.look()), /An act of war/, 'taken back');
  t.click('march', { army: String(army) }); assert.equal(t.click('cross').ok, true); assert.equal(t.w.armies.get(army).cross, true); assert.doesNotMatch(text(t.look()), /An act of war/);
});

test('places: the horses of the nation, the herds round its places, and an army that takes fresh ones', async () => {
  const t = await realm(), { raiseArmy } = await src('sim'); t.a.horses = 0;
  let page = text(t.look());
  assert.match(page, /Our horses 0 horses in the stables, room for \d+ · (no horse trainer|\d+ horse trainers?)/);
  assert.match(page, new RegExp(`${t.from.name}.*· (\\d+ wild horses, of \\d+ the land carries|no pasture)`));
  const army = raiseArmy(t.w, t.a.id, { from: t.from.id, troops: 200 }).army; // nothing in the stables: it goes on foot
  page = text(t.look()); assert.match(page, /200 troops on foot at/); assert.doesNotMatch(page, /Remount/, 'no horses to give');
  t.a.horses = 50.7;
  page = text(t.look()); assert.match(page, /Our horses 50 horses in the stables/); assert.match(page, /Remount/);
  assert.deepEqual(t.click('remount', { army: String(army) }), { ok: true, horses: 50 });
  page = text(t.look()); assert.match(page, /200 troops, 50 of them mounted, at/); assert.match(page, /Our horses 0 horses in the stables/); assert.doesNotMatch(page, /Remount/);
  t.a.horses = 500; assert.deepEqual(t.click('remount', { army: String(army) }), { ok: true, horses: 50 }, 'half its men at most');
  assert.match(text(t.look()), /200 troops, 100 of them mounted, at/); assert.doesNotMatch(text(t.look()), /Remount/, 'it has all it can use');
});

test('places: a spy is sent, reports, and is called home', async () => {
  const t = await realm(); let page = text(t.look()); assert.match(page, /Our people abroad.*Nobody yet/);
  t.click('pick', { key: 'spy', value: String(t.spy.id) }); t.click('pick', { key: 'nation', value: String(t.b.id) }); const r = t.click('send'); assert.equal(r.ok, true);
  page = text(t.look()); assert.match(page, new RegExp(`Gan Ning in ${t.b.name}, a recruit at .+ since day \\d+ · 0 reports`));
  t.w.rng.chance = () => false; for (let i = 0; i < 10; i++) t.step(t.w); // nobody unmasks them meanwhile
  page = text(t.look()); assert.match(page, /What our spies have told/); assert.match(page, /told by Gan Ning/); assert.match(page, /fresh: a siege there finds the weak works/);
  assert.deepEqual(t.click('recall', { id: String(r.agent) }), { ok: true }); assert.match(text(t.look()), /Our people abroad.*Nobody yet/);
});

test('places: nothing a name may hold gets into the page, and the page stands without a nation', async () => {
  const t = await realm({ name: '<img src=x onerror=alert(1)>"\'&' }); t.keeper.name = '<script>x</script>'; t.from.name = '<b>x</b>';
  t.click('pick', { key: `keeper:${t.from.id}`, value: String(t.keeper.id) }); t.click('appoint', { site: String(t.from.id) }); assert.doesNotMatch(t.look(), /<img|<script|<b>x/);
  assert.match(Places.page(null, null, Places.fresh(), 'Take the <field> first'), /Take the &lt;field&gt; first/);
});

test('places: a server older than this client, with no keepers, works or spies, still shows its places', async () => {
  const t = await realm(), { mapDocument } = await src('mapapi'), old = t.view(), map = JSON.parse(JSON.stringify(mapDocument(t.w)));
  delete old.intel; delete old.agents; old.you.may = old.you.may.filter((x) => !['appoint_magistrate', 'dismiss_magistrate', 'station_troops', 'muster_troops', 'send_spy', 'recall_spy'].includes(x));
  for (const p of old.places) { delete p.magistrate; delete p.works; delete p.occupied; delete p.herd; delete p.pasture; }
  delete old.horses; for (const a of old.armies) delete a.horses; old.you.may = old.you.may.filter((x) => x !== 'remount');
  const page = text(Places.page(old, map, Places.fresh()));
  assert.match(page, /older than this client/); assert.match(page, new RegExp(t.from.name)); assert.doesNotMatch(page, /Kept by|no works|undefined|NaN|Build an?|horse|mounted|on foot|pasture/);
  assert.doesNotMatch(text(t.look()), /older than this client/);
});
