'use strict';
// The Places page (城郭, walls and their towns): the places of the player's nation and who keeps them, their works, what holding a place lately taken
// takes, the armies that may leave troops in a place or take them from it and march, the nation's horses and the wild herds round its places, and
// its spies abroad with what they have told (docs/mechanics/CITIES.md, docs/mechanics/SPIES.md, docs/mechanics/HORSES.md). It only draws what GET /v1/realm and the map say and what the player is choosing (ui); app.js asks and sends.
// An order to march across the land of a nation at peace is answered with the nations it would make war on: it goes only at a second press.
const AowPlaces = (() => {
  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const many = (n, one, more = `${one}s`) => `${n} ${n === 1 ? one : more}`;
  const WORKS = { wall: ['牆', 'wall', 'walls'], fort: ['堡', 'fort', 'forts'], tower: ['樓', 'archers\' tower', 'archers\' towers'], turret: ['弩', 'harpoon turret', 'harpoon turrets'], gate: ['門', 'gatehouse', 'gatehouses'] };
  // What the works cost and need, as the server's BUILD says (strategic-server/src/sim.js): towers stand on walls, turrets on towers.
  const BUILD = { tower: { cost: 50, needs: 'wall', most: 4 }, turret: { cost: 70, needs: 'tower', most: 2 }, gate: { cost: 60, needs: 'wall', most: 1 } };
  const FRESH = 30; // days a report helps a siege
  const an = (word) => `${/^[aeiou]/i.test(word) ? 'an' : 'a'} ${word}`, Up = (s) => String(s ?? '').replace(/^./, (c) => c.toUpperCase());

  const fresh = () => ({ picks: {}, crossing: null, message: '', last: null });
  const button = (what, label, data = {}, kind = 'ghost') => `<button class="${kind} small" data-do="${what}"${Object.entries(data).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('')}>${esc(label)}</button>`;
  const select = (key, options, chosen) => `<select data-do="pick" data-key="${esc(key)}">${options.map(([v, label]) => `<option value="${esc(v)}"${String(v) === String(chosen) ? ' selected' : ''}>${esc(label)}</option>`).join('')}</select>`;
  const siteName = (map, id) => map?.sites?.find((s) => s.id === id)?.name ?? `place ${id}`;
  const nationName = (map, realm, id) => realm?.abroad?.find((g) => g.id === id)?.name ?? map?.factions?.find((f) => f.id === id)?.name ?? `nation ${id}`;

  // Why a place cannot have one more of a work, or null (the server says the same and has the last word).
  function unbuildable(works, kind) {
    const b = BUILD[kind]; if (!b) return null;
    if (!(works[b.needs] >= 1)) return `needs ${an(WORKS[b.needs][1])} first`;
    return works[kind] >= b.most ? (b.most === 1 ? 'there is one already' : `${b.most} at most`) : null;
  }
  // Who may be sent to keep a place: not the ruler, nor a governor, a child or somebody locked up.
  const keepers = (realm) => realm.people.filter((p) => p.rank !== 'ruler' && p.rank !== 'governor' && !p.child && !p.jailed);
  // Who may be sent abroad as a spy: nobody of rank above officer, with no post, no player, no child, nobody locked up or away.
  const spies = (realm) => realm.people.filter((p) => ['recruit', 'member', 'officer'].includes(p.rank) && !p.player && !p.child && !p.jailed && !p.away && !p.office && !p.house && !p.colony && p.fief == null && p.warden == null);

  function place(p, realm, map, ui) {
    const k = p.magistrate, w = p.works, may = realm.you.may, o = p.occupied;
    // A server older than this client says nothing of keepers, works or occupation: those lines are left out, not shown as none.
    const keeper = k === undefined ? '' : k ? `<b>${esc(k.name)}</b> <span class="muted small">${k.member != null ? 'sent by the court' : 'a notable of the place'} · skill ${esc(k.skill)}% · loyalty ${esc(k.loyalty)}</span>` : '<span class="muted">nobody</span>';
    const works = !w ? '' : Object.entries(WORKS).filter(([key]) => w[key] > 0).map(([key, [han, one, more]]) => `<span class="tag" title="${esc(many(w[key], one, more))}">${han} ${esc(w[key])}</span>`).join(' ') || '<span class="muted small">no works</span>';
    const held = o ? `<p class="small why">Held by force${o.from != null ? `, taken from ${esc(nationName(map, realm, o.from))}` : ''}: it takes ${many(o.hold, 'soldier')} to hold it, and it has ${esc(p.garrison)}. Unrest ${esc(o.unrest)} of 10${o.unrest >= 7 ? ': it is close to rising' : ''}.</p>` : '';
    const appoint = may.includes('appoint_magistrate') ? `<div class="row small">${select(`keeper:${p.id}`, [['', 'Send somebody to keep it…'], ...keepers(realm).map((x) => [x.id, `${x.name} (${x.rank}, skill ${x.skill}%)`])], ui.picks[`keeper:${p.id}`] ?? '')} ${button('appoint', 'Send', { site: p.id }, 'lacquer')}${k?.member != null && may.includes('dismiss_magistrate') ? ` ${button('dismiss', 'Let the notable keep it', { site: p.id })}` : ''}</div>` : '';
    const build = w && (realm.you.sovereign || ['steward', 'governor'].includes(realm.you.rank))
      ? `<div class="row small">${Object.keys(BUILD).map((kind) => { const no = unbuildable(w, kind); return no ? `<span class="muted" title="${esc(no)}">${esc(WORKS[kind][1])}: ${esc(no)}</span>` : button('build', `Build ${an(WORKS[kind][1])} (${BUILD[kind].cost} gold)`, { site: p.id, building: kind }, 'lacquer'); }).join(' ')}</div>` : '';
    // The wild horses round the place, of those its land carries (a server older than this client says nothing of them).
    const herd = p.herd === undefined ? '' : p.pasture > 0 ? ` · ${esc(many(p.herd, 'wild horse'))}, of ${esc(p.pasture)} the land carries` : ' · no pasture';
    return `<li class="place"><div><b>${esc(p.name)}</b>${p.capital ? ' <span class="tag">capital</span>' : ''} <span class="muted small">${esc(p.garrison)} soldiers · ${esc(p.pop)} people${herd}</span></div>${keeper ? `<div class="small">Kept by ${keeper}</div>` : ''}${works ? `<div class="small">${works}</div>` : ''}${held}${appoint}${build}</li>`;
  }

  function army(a, realm, map, ui) {
    if (!a.yours) return '';
    const here = map?.sites?.find((s) => s.id === a.site), mine = realm.places.some((p) => p.id === a.site), n = ui.picks[`n:${a.id}`] ?? 10;
    const near = here ? [...(map.sites ?? [])].filter((s) => s.id !== a.site).sort((x, y) => Math.hypot(x.x - here.x, x.y - here.y) - Math.hypot(y.x - here.x, y.y - here.y) || x.id - y.id).slice(0, 30) : [];
    const duty = mine && (realm.you.may.includes('station_troops') || realm.you.may.includes('muster_troops'))
      ? `<div class="row small"><input type="number" min="1" step="1" value="${esc(n)}" data-do="pick" data-key="n:${a.id}" class="num"> ${button('station', 'Leave them with the garrison', { army: a.id })} ${button('muster', 'Take them from it', { army: a.id })}</div>` : '';
    const march = realm.you.may.includes('march_army') && near.length
      ? `<div class="row small">${select(`to:${a.id}`, [['', 'March to…'], ...near.map((s) => [s.id, `${s.name}${s.owner == null ? ' (nobody\'s)' : s.owner === realm.nation.id ? '' : ` (${nationName(map, realm, s.owner)})`}`])], ui.picks[`to:${a.id}`] ?? '')} ${button('march', 'March', { army: a.id }, 'lacquer')}</div>` : '';
    // Its horses: half its men at most ride. It takes fresh ones where it stands in a place of its own, while the stables have any.
    const h = realm.horses, most = h ? Math.floor(a.troops * h.most) : 0, riding = a.horses === undefined ? '' : a.horses > 0 ? `, ${esc(a.horses)} of them mounted,` : ' on foot';
    const remount = h && mine && realm.you.may.includes('remount') && h.stock >= 1 && (a.horses ?? 0) < most
      ? `<div class="row small">${button('remount', `Remount (${many(Math.min(most - (a.horses ?? 0), h.stock), 'horse')} from the stables)`, { army: a.id })}</div>` : '';
    return `<li><b>${esc(a.name ?? `Army ${a.id}`)}</b> <span class="muted small">${esc(a.troops)} troops${riding} at ${esc(siteName(map, a.site))}${a.next != null ? `, on the way to ${esc(siteName(map, a.target ?? a.next))}` : ''} · ${esc(a.mission)}</span>${duty}${remount}${march}</li>`;
  }

  // The nation's horses (docs/mechanics/HORSES.md): what its stables hold and who breaks the wild ones in.
  function horses(realm) {
    const h = realm.horses; if (!h) return '';
    return `<div class="panel"><h3><span class="han">馬</span> Our horses</h3><p><b>${esc(many(h.stock, 'horse'))}</b> in the stables, room for ${esc(h.stables)} · ${h.trainers > 0 ? esc(many(h.trainers, 'horse trainer')) : 'no horse trainer'}</p>`
      + `<p class="small">The horse trainers of the court break in the wild horses round the place where they stand; with nobody of the trade the ruler sees to it at the capital, at half the pace. An army takes all the horses it can use when it is raised, ${esc(Math.round(h.most * 100))} for every hundred men at most: mounted it charges harder on open ground and marches faster. At a siege horses count for nothing.</p></div>`;
  }

  function crossing(ui, map, realm) {
    const c = ui.crossing; if (!c) return '';
    return `<div class="panel warn"><h3><span class="han">犯境</span> An act of war</h3><p>${esc(Up(c.reason))}.</p><p class="small">${esc(c.lands.map((id) => nationName(map, realm, id)).join(' and '))} will go to war with your nation as the army comes into their land, and the garrison there will meet it.</p>${button('cross', 'March anyway', {}, 'lacquer')} ${button('stay', 'Not now')}</div>`;
  }

  function agents(realm, map, ui) {
    if (!realm.you.may.includes('send_spy')) return '';
    const list = (realm.agents ?? []).map((a) => `<li><b>${esc(a.name)}</b> <span class="muted small">in ${esc(a.inName ?? nationName(map, realm, a.in))}${a.rank ? `, a ${esc(a.rank)}` : ''}${a.siteName ? ` at ${esc(a.siteName)}` : ''} since day ${esc(a.since)} · ${many(a.reports, 'report')}${a.last != null ? `, the last on day ${esc(a.last)}` : ''}${a.jailed ? ' · locked up there' : ''}</span> ${a.rank === 'ruler' ? '<span class="tag">rules it for you</span>' : button('recall', 'Call home', { id: a.id })}</li>`).join('');
    const who = spies(realm), where = (realm.abroad ?? []).filter((g) => g.id !== realm.nation.id);
    const send = who.length && where.length
      ? `<div class="row small">${select('spy', [['', 'Send…'], ...who.map((x) => [x.id, `${x.name} (${x.rank}, skill ${x.skill}%)`])], ui.picks.spy ?? '')} to ${select('nation', [['', 'which nation?'], ...where.map((g) => [g.id, g.name])], ui.picks.nation ?? '')} ${button('send', 'Send as a spy', {}, 'lacquer')}</div>` : '<p class="small muted">Nobody free to go, or no nation near enough.</p>';
    return `<div class="panel"><h3><span class="han">間</span> Our people abroad</h3><p class="small">They serve another nation as its own people, rise only as it promotes them, and tell you what they see: the place where they serve; an officer also the land round it; a governor all of it. The higher they rise, the sooner they may be unmasked. One posted in a place your army besieges opens its gate. Four at most.</p><ul class="plain">${list || '<li class="muted small">Nobody yet.</li>'}</ul>${send}</div>`;
  }

  function intel(realm, map) {
    if (!realm.intel?.length) return '';
    const rows = [...realm.intel].sort((a, b) => a.age - b.age || a.site - b.site).map((x) => {
      const w = Object.entries(WORKS).filter(([k]) => x.works?.[k] > 0).map(([k, [han]]) => `${han} ${x.works[k]}`).join(' ') || 'no works';
      return `<li><b>${esc(x.name)}</b> <span class="muted small">of ${esc(x.ownerName ?? nationName(map, realm, x.owner))} · day ${esc(x.day)} (${x.age === 0 ? 'today' : many(x.age, 'day') + ' ago'})${x.age <= FRESH ? ' · fresh: a siege there finds the weak works' : ''}</span><div class="small">${esc(x.garrison)} soldiers, ${esc(x.pop)} people · ${esc(w)}${x.magistrate ? ` · kept by ${esc(x.magistrate.name)} (skill ${esc(x.magistrate.skill)}%, loyalty ${esc(x.magistrate.loyalty)})` : ''} <span class="muted">· told by ${esc(x.by)}</span></div></li>`;
    }).join('');
    return `<div class="panel"><h3><span class="han">諜報</span> What our spies have told</h3><p class="small">The map shows other nations' garrisons only to the nearest ten; these are counted.</p><ul class="plain">${rows}</ul></div>`;
  }

  function page(realm, map, ui, why = '') {
    const head = '<h2><span class="han">城郭</span> Places</h2>';
    if (!realm) return head + `<p class="lead">Here you keep your nation's places, its works and its spies.</p><div class="panel">${esc(why || 'Looking for your nation…')}</div>`;
    const message = `<div class="problem" id="placesMsg">${esc(ui.message)}</div>`, armies = realm.armies.map((a) => army(a, realm, map, ui)).join('');
    const older = realm.places.length > 0 && realm.places.every((p) => p.works === undefined)
      ? '<p class="small muted">This server is older than this client: it keeps no magistrates, works or spies yet.</p>' : '';
    return head + `<p class="lead">${esc(realm.nation.name)} holds ${many(realm.places.length, 'place')}.</p>` + older + message + crossing(ui, map, realm)
      + `<div class="panel"><h3><span class="han">城</span> Our places</h3><ul class="plain places">${realm.places.map((p) => place(p, realm, map, ui)).join('')}</ul></div>`
      + horses(realm)
      + (armies ? `<div class="panel"><h3><span class="han">軍</span> Our armies</h3><p class="small">An army may leave troops with a place of its own, all but three, or take four in five of its garrison. Marching across the land of a nation at peace with yours is an act of war.</p><ul class="plain">${armies}</ul></div>` : '')
      + agents(realm, map, ui) + intel(realm, map);
  }

  // What a click asks: changes ui, or returns the order to send. app.js hands the answer to answered().
  function act(what, data, realm, ui) {
    const num = (v) => (v === '' || v == null ? undefined : Number(v)), pick = (k) => num(ui.picks[k]);
    ui.message = '';
    switch (what) {
      case 'pick': ui.picks[data.key] = data.value; return null;
      case 'appoint': return { type: 'appoint_magistrate', site: num(data.site), member: pick(`keeper:${data.site}`) };
      case 'dismiss': return { type: 'dismiss_magistrate', site: num(data.site) };
      case 'build': return { type: 'build', site: num(data.site), building: data.building };
      case 'remount': return { type: 'remount', army: num(data.army) };
      case 'station': case 'muster': return { type: what === 'station' ? 'station_troops' : 'muster_troops', army: num(data.army), amount: pick(`n:${data.army}`) ?? 10 };
      case 'march': ui.crossing = null; ui.last = { army: num(data.army), to: pick(`to:${data.army}`) }; return { type: 'march_army', army: ui.last.army, to: ui.last.to };
      case 'cross': { const c = ui.crossing; ui.crossing = null; return c ? { type: 'march_army', army: c.army, to: c.to, force: true } : null; }
      case 'stay': ui.crossing = null; return null;
      case 'send': return { type: 'send_spy', member: pick('spy'), faction: pick('nation') };
      case 'recall': return { type: 'recall_spy', member: num(data.id) };
      default: return null;
    }
  }
  // The server's answer to the order act() returned: a road across the land of nations at peace waits for the second press.
  function answered(order, r, ui) {
    if (r?.ok) { ui.message = ''; return; }
    if (r?.code === 'crossing' && order?.type === 'march_army') { ui.crossing = { army: order.army, to: order.to, lands: r.lands ?? [], reason: r.reason }; ui.message = ''; return; }
    ui.message = `Not done: ${r?.reason ?? 'no answer'}.`;
  }
  return { page, act, answered, fresh, unbuildable };
})();
if (typeof module !== 'undefined') module.exports = AowPlaces;
