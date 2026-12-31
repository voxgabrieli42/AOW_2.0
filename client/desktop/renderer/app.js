'use strict';
// The window: pages, the Hall's cards, the war table's panels, the battles, Meitou's updates and the settings form.
(function () {
  const opened = (r) => { if (r.ok) return r.value; throw Object.assign(new Error(r.error), { code: r.code, status: r.status }); }; // what preload.js answers
  const wrap = (o) => Object.fromEntries(Object.entries(o).map(([k, v]) => [k, typeof v === 'function' ? (...a) => { const r = v(...a); return typeof r?.then === 'function' ? r.then(opened) : r; } : wrap(v)]));
  const aow = wrap(window.aow);
  const $ = (s) => document.querySelector(s), $$ = (s) => [...document.querySelectorAll(s)];
  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  // a nation's banner: from the map, which knows what it chose, else from the table or its bare id
  const flag = (id, n) => AowBanner.html(mapDoc?.factions?.find((f) => f.id === id) ?? { id, colour: board.colour(id), ...n });
  const mb = (n) => `${(n / 1048576).toFixed(n > 1e8 ? 0 : 1)} MB`;
  let settings = null, mapDoc = null, page = 'hall';

  // Plain-words answers to the server's refusals (strategic-server/src/players.js, wartable.js)
  const WHY = {
    offline: 'Join the game server first: the table stands in your army\'s tent, and only an officer in the field can reach it.',
    no_character: 'Choose your character and nation in the Hall first.',
    no_faction: 'You belong to no nation yet: join one in the Hall.',
    name_owned: 'That player name belongs to somebody else on this server.',
    no_name: 'Write your player name in Settings first.',
    table_lost: 'This headquarters is gone: the army fell, and its tent and table with it.',
    not_allowed: 'Only officers of this army\'s nation or its allies may stand at this table.',
    not_yours: 'That piece belongs to another nation.',
    table_full: 'There is no room left on the table for your nation\'s pieces.',
    unreachable: null,
    no_server: 'The beta server has not opened yet. This client looks for it by itself: nothing to do here.',
    playing: 'The game is running already.',
    no_kenshi: 'Kenshi was not found by itself: choose its folder in Settings.',
    unknown_mod: 'The server plays with mods this client does not know yet. It updates itself when it starts: close it and open it again in a few minutes.',
  };
  const why = (e) => WHY[e.code] ?? e.message;

  // ── window and pages ──
  $$('[data-win]').forEach((b) => b.addEventListener('click', () => aow.win(b.dataset.win)));
  function show(p) {
    page = p;
    $$('.slip').forEach((b) => b.classList.toggle('active', b.dataset.page === p));
    $$('.page').forEach((s) => s.classList.toggle('active', s.id === `page-${p}`));
    if (p === 'table') { loadTents(); board.resize(); }
    if (p === 'hall') refreshHall();
    if (p === 'mods') aow.mods.state().then(showMods);
    if (p === 'battle') { drawBattle(); loadBattle(); }
    if (p === 'places') { drawPlaces(); loadBattle(); }
  }
  window.aowShow = show;
  $$('.slip[data-page]').forEach((b) => b.addEventListener('click', () => show(b.dataset.page)));

  // ── the Hall ──
  let server = null, launching = false, playing = false; // what main.js says of the server; Play was pressed; the game runs
  const note = (t) => { $('#playNote').textContent = t; };
  const playButton = () => { $('#playBtn').disabled = launching || playing; };
  $('#playBtn').addEventListener('click', async () => {
    launching = true; playButton(); note('Looking for the game server…');
    try {
      const r = await aow.play(); playing = true; expecting = Date.now() + 10 * 60000; console.log('launched', r);
      note(server?.own ? `The game is starting, bound for ${r.server}.` : 'The game is starting. You may close this window while you play: the client stays on until the game ends.');
    } catch (e) {
      note(e.code === 'no_field' ? `The game server is not up yet (${e.message}). Meanwhile you can already choose your nation below and stand at its war tables.` : why(e));
    } finally { launching = false; playButton(); }
  });
  aow.onGameOver(({ code, why: reason }) => {
    playing = false; expecting = 0; playButton();
    note(!code ? '' : /lost|timed out|reset/i.test(reason ?? '') ? 'The link to the game server was lost. Take the field again: your character waits where you left them.' : `The game ended: ${reason ?? `code ${code}`}`);
    refreshHall();
  });

  async function refreshServer() {
    server = await aow.server().catch(() => null); playing = !!server?.playing; playButton(); showMods(await aow.mods.state());
  }
  async function refreshStatus() { // the line at the foot, on the pages that show nothing else of the server
    await refreshServer();
    try { mapDoc = await aow.api('map'); setServer(true); } catch (e) { setServer(false, e); }
  }
  async function refreshHall() {
    refreshServer().then(() => setServer(serverOk, serverWhy));
    try {
      mapDoc = await aow.api('map'); board.setMap(mapDoc);
      setServer(true);
      const wars = mapDoc.wars ?? [], names = new Map((mapDoc.factions ?? []).map((f) => [f.id, f]));
      const fname = (id) => names.get(id)?.name ?? `#${id}`;
      const alive = (mapDoc.factions ?? []).filter((f) => f.places > 0 || f.armies > 0).length;
      $('#realmCard').classList.remove('muted');
      $('#realmCard').innerHTML = `<div class="kv"><span>Season</span><span>${esc(String(mapDoc.season ?? '—').replace(/^./, (c) => c.toUpperCase()))}</span><span>Day</span><span>${esc(mapDoc.day)}</span><span>Nations</span><span>${alive}</span><span>Places</span><span>${(mapDoc.sites ?? []).length}</span></div>`
        + (wars.length ? `<div class="mt">${wars.slice(0, 5).map((w) => `<div class="war">${flag(w.a)}${esc(fname(w.a))} <span class="han">戰</span> ${flag(w.b)}${esc(fname(w.b))}</div>`).join('')}${wars.length > 5 ? `<div class="muted small">and ${wars.length - 5} more wars</div>` : ''}</div>` : '<div class="mt muted">No wars. For now.</div>');
    } catch (e) {
      setServer(false, e);
      $('#realmCard').innerHTML = `<span class="muted">${esc(why(e))}</span>`;
    }
    await refreshMe();
  }

  let expecting = 0, online = false, choosing = false, offered = ''; // expecting: until when a player who pressed Play is looked for often
  async function refreshMe() {
    if (!settings.name) { $('#meCard').innerHTML = 'Write your player name in <a href="#" data-go="settings">Settings</a>.'; showWho(null); return; }
    const rename = playing ? '' : ' <a href="#" class="small" data-rename>change</a>';
    try {
      const me = await aow.api('me'), you = me.you;
      online = !!me.player?.online;
      $('#meCard').classList.remove('muted');
      $('#meCard').innerHTML = `<div class="kv"><span>Player</span><span><b>${esc(settings.name)}</b> ${me.player?.online ? `<span style="color:var(--jade)">· ${me.player.council ? 'at the council' : 'in the field'}</span>` : '· away'}${rename}</span>`
        + `<span>Character</span><span>${esc(you?.name ?? (me.characters?.length ? `${me.characters.length} chosen` : 'none yet'))}</span>`
        + `<span>Nation</span><span>${you?.faction ? flag(you.faction.id) + esc(you.faction.name) : '—'}</span>`
        + `<span>Rank</span><span>${esc(you?.role ?? '—')}</span>`
        + `<span>Where</span><span>${esc(you?.place?.name ?? '—')}</span></div>`
        + (online || you ? '' : '<div class="hint mt">Take the field, and choose here who you are once you stand in it.</div>');
      showWho(AowWho.offer(me, mapDoc));
    } catch (e) { online = false; $('#meCard').innerHTML = `<span class="muted">${esc(why(e))}</span>${['name_owned', 'bad_name'].includes(e.code) ? rename : ''}`; showWho(null); }
  }
  const nameForm = $('#nameForm');
  document.addEventListener('click', (e) => { if (!e.target.closest('[data-rename]')) return; e.preventDefault(); nameForm.hidden = !nameForm.hidden; nameForm.elements.name.value = settings.name; nameForm.elements.name.focus(); });
  nameForm.addEventListener('submit', async (e) => {
    e.preventDefault(); const name = nameForm.elements.name.value.trim(); if (!name) return;
    settings = (await aow.saveSettings({ name })).settings; nameForm.hidden = true; fillForm(); await refreshMe();
  });

  // Who to be, and for which nation. Filled again only when what is offered changes, so a refresh does not undo what the player is choosing.
  const who = $('#whoForm'), NEW = 'new';
  let offerNow = null;
  function showWho(o) {
    offerNow = o;
    if (!o) choosing = false;
    $('#whoOther').hidden = !o?.settled || choosing;
    who.hidden = !o || (o.settled && !choosing);
    const key = JSON.stringify(o && [o.characters, o.nations.map((n) => [n.id, n.name, n.armies > 0]), o.canCreate, o.now]);
    if (o && key !== offered) {
      const had = { character: who.elements.character.value, nation: who.elements.nation.value };
      const options = (list) => list.map(([v, t]) => `<option value="${esc(v)}">${esc(t)}</option>`).join('');
      who.elements.character.innerHTML = options([...o.characters.map((c) => [c.id, c.faction ? `${c.name}, of ${c.faction.name}` : c.name]), ...(o.canCreate ? [[NEW, 'A new character']] : [])]);
      who.elements.nation.innerHTML = options([['', 'No nation yet'], ...o.nations.map((n) => [n.id, AowWho.about(n)])]);
      const keep = (select, v) => { if ([...select.options].some((x) => x.value === v)) select.value = v; };
      keep(who.elements.character, String(o.last ?? '')); keep(who.elements.character, had.character); keep(who.elements.nation, had.nation);
      if (!who.elements.newName.value && !o.characters.length) who.elements.newName.value = settings.name.slice(0, 24);
    }
    offered = o ? key : '';
    whoFields();
  }
  function whoFields() { // a new character needs a name, and one who serves a nation already cannot join another
    const v = who.elements.character.value, c = offerNow?.characters.find((x) => String(x.id) === v);
    $('#whoChar').hidden = !offerNow?.characters.length; $('#whoName').hidden = v !== NEW; $('#whoNation').hidden = !!c?.faction;
  }
  who.elements.character.addEventListener('change', whoFields);
  $('#whoOther').addEventListener('click', (e) => { e.preventDefault(); choosing = true; showWho(offerNow); });
  who.addEventListener('submit', async (e) => {
    e.preventDefault();
    const v = who.elements.character.value, c = offerNow?.characters.find((x) => String(x.id) === v), nation = c?.faction ? '' : who.elements.nation.value, button = who.querySelector('button');
    button.disabled = true; $('#whoMsg').textContent = '';
    try { await aow.api('play', AowWho.choice({ character: c?.id ?? null, newName: who.elements.newName.value, nation: nation ? Number(nation) : null })); choosing = false; who.elements.newName.value = ''; who.elements.character.value = ''; }
    catch (err) { $('#whoMsg').textContent = why(err); }
    finally { button.disabled = false; }
    await refreshMe();
  });
  document.addEventListener('click', (e) => { const go = e.target.closest('[data-go]'); if (go) { e.preventDefault(); show(go.dataset.go); } });

  let serverOk = null, serverWhy = null;
  function setServer(ok, e) {
    serverOk = ok; serverWhy = e; if (ok === null) return;
    const n = mods ? AowMods.credits(mods).mods : 0, play = n ? ` · <a href="#" data-go="mods">${n} mod${n === 1 ? '' : 's'}</a>` : '';
    const f = server?.field, field = !f ? '' : f.up ? ` · field open, ${f.players} of ${f.most} in it` : ' · the field is not open yet';
    $('#statusServer').innerHTML = ok ? `<span class="ok">●</span> ${esc(server?.name ?? 'Art Of War server')} · day ${esc(mapDoc?.day)}${field}${play}` : `<span class="bad">●</span> ${esc(e ? why(e) : 'no server')}`;
  }

  // ── the War Table ──
  let army = null, poll = null, busy = false;
  const board = new WarTable($('#board'), {
    onEdit: (edit) => sendEdit(edit),
    onSelect: (m) => showPiece(m),
    onHint: (t) => { $('#boardHint').textContent = t; },
  });
  board.setTool('select');
  $$('[data-tool]').forEach((b) => b.addEventListener('click', () => { $$('[data-tool]').forEach((x) => x.classList.toggle('active', x === b)); board.setTool(b.dataset.tool); }));
  $$('[data-side]').forEach((b) => b.addEventListener('click', () => { $$('[data-side]').forEach((x) => x.classList.toggle('active', x === b)); board.setSide(b.dataset.side); }));
  $('#tentRefresh').addEventListener('click', () => loadTents());
  $('#viewHome').addEventListener('click', () => { board.home(); board.draw(); });
  $('#viewAll').addEventListener('click', () => { board.fit(); board.draw(); });
  const boardMsg = (t) => { $('#boardMsg').textContent = t ?? ''; };

  async function loadTents() {
    const list = $('#tentList');
    try {
      if (!mapDoc) { mapDoc = await aow.api('map').catch(() => null); if (mapDoc) board.setMap(mapDoc); }
      const { tables } = await aow.api('tables');
      if (!tables.length) { list.innerHTML = '<li class="muted">No army of your nation or its allies is in the field.</li>'; boardMsg('No headquarters to stand in.'); return; }
      const site = (id) => mapDoc?.sites?.find((s) => s.id === id)?.name ?? 'in the field';
      list.innerHTML = tables.map((t) => `<li data-army="${t.army}" class="${t.army === army ? 'active' : ''}"><div class="t-name">${flag(t.faction)}Army ${t.army}${t.own ? '' : ' <span class="muted small">(ally)</span>'}</div><div class="t-meta">${esc(site(t.site))} · ${t.troops} troops · ${t.markers} pieces</div></li>`).join('');
      list.querySelectorAll('li[data-army]').forEach((li) => li.addEventListener('click', () => openTable(Number(li.dataset.army))));
      if (army == null || !tables.some((t) => t.army === army)) openTable(tables.find((t) => t.own)?.army ?? tables[0].army);
      else if (board.view?.army !== army) openTable(army);
      else boardMsg('');
    } catch (e) {
      list.innerHTML = ''; board.setView(null); boardMsg(why(e));
    }
  }

  async function openTable(id) {
    army = id;
    $$('#tentList li').forEach((li) => li.classList.toggle('active', Number(li.dataset.army) === id));
    try { const v = await aow.api('table', id); board.setView(v); showNations(v); boardMsg(''); }
    catch (e) { board.setView(null); boardMsg(why(e)); }
    clearInterval(poll);
    poll = setInterval(async () => { // other officers move pieces too
      if (page !== 'table' || busy || board.drag || army == null) return;
      try { const v = await aow.api('table', army); if (v.rev !== board.view?.rev) { board.setView(v); showNations(v); } }
      catch (e) { if (e.code === 'table_lost') { boardMsg(why(e)); board.setView(null); loadTents(); } }
    }, 3000);
  }

  async function sendEdit(edit) {
    if (army == null) return;
    busy = true;
    try { const v = await aow.api('edit', army, edit); board.setView(v); showNations(v); if (edit.op === 'add') { const mine = v.markers.filter((m) => m.mine); board.select(mine[mine.length - 1]?.id ?? null); } boardMsg(''); }
    catch (e) { boardMsg(why(e)); setTimeout(() => boardMsg(''), 4000); try { board.setView(await aow.api('table', army)); } catch { /* left as it was */ } }
    finally { busy = false; }
  }

  function showNations(v) {
    $('#nationList').innerHTML = (v?.nations ?? []).map((n) => `<li>${flag(n.id, n)}${esc(n.name)} <span class="muted small">· ${v.markers.filter((m) => m.faction === n.id).length} pieces</span></li>`).join('') || '<li class="muted">The table is bare.</li>';
  }

  function showPiece(m) {
    if (!m) { $('#pieceInfo').innerHTML = 'Choose a piece on the table.'; $('#pieceInfo').classList.add('muted'); $('#pieceEdit').hidden = true; return; }
    const n = board.view?.nations.find((x) => x.id === m.faction);
    $('#pieceInfo').classList.remove('muted');
    $('#pieceInfo').innerHTML = `<div class="piece-kv"><span>Piece</span><span><span class="han" style="color:var(--cinnabar)">${WarTable.HAN[m.kind]}</span> ${WarTable.NAMES[m.kind]}</span>`
      + `<span>Side</span><span>${m.side === 'enemy' ? 'the enemy, as we believe' : 'our own'}</span>`
      + `<span>Nation</span><span>${flag(m.faction, n)}${esc(n?.name ?? '')}</span><span>Set by</span><span>${esc(m.by ?? '—')}, day ${esc(m.day)}</span>`
      + (m.label ? `<span>Label</span><span>${esc(m.label)}</span>` : '') + '</div>';
    $('#pieceEdit').hidden = !m.mine; $('#pieceLabel').value = m.label ?? '';
  }
  $('#pieceSave').addEventListener('click', () => { if (board.selected != null) sendEdit({ op: 'label', id: board.selected, label: $('#pieceLabel').value }); });
  $('#pieceLabel').addEventListener('keydown', (e) => { if (e.key === 'Enter') $('#pieceSave').click(); });
  $('#pieceRemove').addEventListener('click', () => { if (board.selected != null) sendEdit({ op: 'remove', id: board.selected }); });
  $('#clearMine').addEventListener('click', () => { if (army != null && confirm('Take all of your nation\'s pieces off this table?')) sendEdit({ op: 'clear' }); });

  async function loadMapImage() {
    try {
      const m = await aow.mapImage(); if (!m) return board.setImage(null, null);
      const img = new Image(); img.onload = () => board.setImage(img, settings.mapBounds); img.src = m.url;
    } catch (e) { console.warn('map image:', e.message); }
  }

  // ── the battles, and single combat in them ──
  let realm = null, realmWhy = '', drawn = '';
  const duel = AowBattle.fresh(), battlePage = $('#battlePage');
  function drawBattle() {
    const html = AowBattle.page(realm, duel, realmWhy); if (html === drawn) return; // left alone while nothing changes, so a press is never lost
    const top = battlePage.scrollTop; battlePage.innerHTML = drawn = html; battlePage.scrollTop = top;
  }
  const called = () => !!realm?.battles.some((b) => b.room?.called);
  async function loadBattle() {
    try { realm = await aow.api('realm'); realmWhy = ''; }
    catch (e) { realm = null; realmWhy = e.code === 'offline' ? 'Take the field first: whoever is not in the game commands nobody. This page stays open beside it.' : why(e); }
    AowBattle.tell(realm, duel); $('#callDot').hidden = !called(); if (page === 'battle') drawBattle(); if (page === 'places') drawPlaces();
  }
  async function act(what, data) {
    const order = AowBattle.act(what, data, realm, duel); drawBattle(); if (!order) return;
    try { const r = (await aow.api('order', order)).order; duel.message = r.ok ? '' : `Not done: ${r.reason}.`; } catch (e) { duel.message = why(e); }
    await loadBattle(); drawBattle();
  }
  battlePage.addEventListener('click', (e) => { const b = e.target.closest('button[data-do]'); if (b) act(b.dataset.do, b.dataset); });
  battlePage.addEventListener('change', (e) => { const i = e.target; if (i.type === 'radio') act(i.name, { value: i.value }); else if (i.dataset.do) act(i.dataset.do, { on: i.checked }); });

  // ── the nation's places, its armies' garrison duty and marches, and its spies (the realm is the one the battles page asks for) ──
  const keep = AowPlaces.fresh(), placesPage = $('#placesPage'); let placesDrawn = '';
  function drawPlaces() {
    const html = AowPlaces.page(realm, mapDoc, keep, realmWhy); if (html === placesDrawn) return;
    const top = placesPage.scrollTop; placesPage.innerHTML = placesDrawn = html; placesPage.scrollTop = top;
  }
  async function actPlaces(what, data) {
    const order = AowPlaces.act(what, data, realm, keep); drawPlaces(); if (!order) return;
    try { AowPlaces.answered(order, (await aow.api('order', order)).order, keep); } catch (e) { keep.message = why(e); }
    await loadBattle(); drawPlaces();
  }
  placesPage.addEventListener('click', (e) => { const b = e.target.closest('button[data-do]'); if (b) actPlaces(b.dataset.do, b.dataset); });
  placesPage.addEventListener('change', (e) => { const i = e.target; if (i.dataset.do === 'pick') actPlaces('pick', { key: i.dataset.key, value: i.value }); });

  // ── Meitou ──
  function showMeitou(s) {
    $('#poweredVer').textContent = s.current ? `v${s.current.version}` : '';
    $('#mtCurrent').textContent = s.current ? `v${s.current.version}` : 'not installed';
    $('#mtInstalled').innerHTML = s.installed.map((v) => `<li>v${esc(v)}${v === s.current?.version ? ' <span class="muted">· in use</span>' : ''}</li>`).join('');
    $('#mtLatest').textContent = s.latest ? `v${s.latest.version}` : '—';
    $('#mtLatestMeta').textContent = s.latest ? `${s.latest.prerelease ? 'nightly' : 'stable'} · ${s.latest.published ? new Date(s.latest.published).toLocaleDateString() : ''} · ${mb(s.latest.size)}` : (s.checked ? '' : 'asking GitHub…');
    $('#mtNotes').textContent = s.latest?.notes || '—';
    $('#mtRepo').textContent = s.repository; $('#mtRid').textContent = s.platform ?? 'this computer';
    $('#mtUpdate').disabled = !!s.busy || !s.updateAvailable;
    $('#mtUpdate').textContent = s.busy ? 'Updating…' : s.updateAvailable ? `Install v${s.latest.version}` : s.latest ? 'Up to date' : 'Nothing to install';
    $('#mtProblem').textContent = s.problem ?? '';
    $('#updDot').hidden = !s.updateAvailable;
    const p = s.progress, bar = $('#mtProgress');
    bar.hidden = !p;
    if (p) {
      const pct = p.total ? Math.round((p.done / p.total) * 100) : 0;
      bar.querySelector('.bar').style.width = `${pct}%`;
      bar.querySelector('span').textContent = p.phase === 'download' ? `Forging v${s.busy}: ${mb(p.done)} of ${mb(p.total)}` : `Unpacking ${p.done} of ${p.total} files`;
    }
    $('#statusMeitou').textContent = s.busy ? `Meitou v${s.busy}: ${p?.phase ?? ''} ${p?.total ? Math.round((p.done / p.total) * 100) + '%' : ''}` : s.current ? `Meitou v${s.current.version}${s.updateAvailable ? ` · v${s.latest.version} ready` : ''}` : 'Meitou not installed';
    $('#meitouCard').classList.remove('muted');
    $('#meitouCard').innerHTML = `<div class="kv"><span>In use</span><span><b>${s.current ? 'v' + esc(s.current.version) : 'none yet'}</b></span><span>Newest</span><span>${s.latest ? 'v' + esc(s.latest.version) : '—'}</span><span>Updates</span><span>${settings.autoUpdate ? 'by themselves' : 'by hand'} · ${esc(s.channel)}</span></div>`
      + (s.busy ? '<div class="mt">Updating now…</div>' : s.updateAvailable ? '<div class="mt"><a href="#" data-go="meitou">A new Meitou is ready</a></div>' : '');
    if (launching && s.busy) note(`Getting Meitou ${s.busy}, the version the server runs: ${p?.phase === 'download' ? 'download' : 'unpacking'}${p?.total ? ` ${Math.round((p.done / p.total) * 100)}%` : ''}`);
    $('#mtPinned').textContent = s.pinned ? `The server runs Meitou ${s.pinned}, so this client keeps to that version, newer ones or not.` : '';
  }

  // ── the server's mods ──
  let mods = null;
  function showMods(s) {
    const top = $('#modsPage').scrollTop; mods = s; $('#modsPage').innerHTML = AowMods.page(s); $('#modsPage').scrollTop = top; setServer(serverOk, serverWhy);
    if (s.progress && launching) note(`Getting the server's mods: ${AowMods.state(s)[1].replace(/^Fetching /, '')}`);
    $('#statusMods').textContent = s.progress && !launching ? `Mods: ${Math.round((s.progress.done / Math.max(1, s.progress.total)) * 100)}%` : '';
  }
  aow.mods.onState(showMods);

  // ── this client's own updates ──
  function showClient(s) {
    const p = s.progress, el = $('#statusClient');
    if (p) el.textContent = `New client ${p.version}: ${p.phase === 'download' ? 'download' : 'unpacking'}${p.total ? ` ${Math.round((p.done / p.total) * 100)}%` : ''}`;
    else if (s.ready) el.innerHTML = `<button id="clientRestart" class="lacquer small" title="It is installed by itself the next time you start the client">Restart for version ${esc(s.ready)}</button>`;
    else if (s.newer && !s.installed) el.innerHTML = `<a href="#" data-open="${esc(s.page ?? '')}">Version ${esc(s.newer)} of this client is out</a>`;
    else el.textContent = `Client ${s.version}`;
  }
  aow.client.onState(showClient);
  document.addEventListener('click', (e) => {
    const link = e.target.closest('[data-open]'); if (link) { e.preventDefault(); aow.open(link.dataset.open); }
    if (e.target.closest('#clientRestart')) aow.client.restart().catch((err) => note(err.message));
  });
  aow.meitou.onState(showMeitou);
  $('#mtUpdate').addEventListener('click', () => aow.meitou.update().catch((e) => { $('#mtProblem').textContent = e.message; }));
  $('#mtCheck').addEventListener('click', () => aow.meitou.check().then(showMeitou).catch((e) => { $('#mtProblem').textContent = e.message; }));
  $('#mtAuto').addEventListener('change', async (e) => { settings = (await aow.saveSettings({ autoUpdate: e.target.checked })).settings; showMeitou(await aow.meitou.state()); });
  $('#mtNightly').addEventListener('change', async (e) => {
    if (e.target.checked && !confirm('Nightly builds are newer but may crash or harm your saves. Follow them?')) { e.target.checked = false; return; }
    settings = (await aow.saveSettings({ channel: e.target.checked ? 'nightly' : 'stable' })).settings; showMeitou(await aow.meitou.check());
  });

  // ── Settings ──
  const form = $('#settingsForm');
  function fillForm() {
    for (const k of ['name', 'server', 'game', 'kenshiPath', 'mapImage', 'repository', 'keep']) form.elements[k].value = settings[k] ?? '';
    for (const k of ['minX', 'maxX', 'minZ', 'maxZ']) form.elements[k].value = settings.mapBounds?.[k] ?? '';
    $('#mtAuto').checked = settings.autoUpdate; $('#mtNightly').checked = settings.channel === 'nightly'; $('#setSelf').checked = settings.selfUpdate;
  }
  form.addEventListener('submit', async (e) => {
    e.preventDefault();
    const v = (k) => form.elements[k].value.trim();
    const b = ['minX', 'maxX', 'minZ', 'maxZ'].map(v);
    const changes = { selfUpdate: $('#setSelf').checked, name: v('name'), server: v('server'), game: v('game'), kenshiPath: v('kenshiPath'), mapImage: v('mapImage'), repository: v('repository'), keep: Number(v('keep')),
      mapBounds: b.every((x) => x === '') ? null : { minX: Number(b[0]), maxX: Number(b[1]), minZ: Number(b[2]), maxZ: Number(b[3]) } };
    const r = await aow.saveSettings(changes); settings = r.settings; fillForm();
    $('#settingsMsg').textContent = r.refused.length ? `Not accepted: ${r.refused.join(', ')}` : '';
    if (!r.refused.length) { $('#settingsMsg').textContent = ''; flash($('#settingsForm button[type=submit]'), 'Sealed ✓'); }
    findKenshi(); loadMapImage(); mapDoc = null; refreshHall();
  });
  function flash(btn, text) { const t = btn.textContent; btn.textContent = text; setTimeout(() => { btn.textContent = t; }, 1600); }
  $$('[data-pick]').forEach((b) => b.addEventListener('click', async () => {
    const p = await aow.pick(b.dataset.pick); if (p) form.elements[b.dataset.pick === 'folder' ? 'kenshiPath' : 'mapImage'].value = p;
  }));
  $('#openHome').addEventListener('click', () => aow.open('home'));
  async function findKenshi() {
    const k = await aow.kenshi().catch(() => null);
    $('#kenshiFound').textContent = k?.dir ? `Kenshi found (${k.how}): ${k.dir}` : 'Kenshi was not found by itself: choose its folder.';
  }

  // ── start ──
  (async () => {
    settings = await aow.settings(); fillForm();
    const info = await aow.info();
    $('#aboutLine').textContent = `Kenshi: Art Of War Online ${info.version} · Electron ${info.electron} · its folder: ${info.home}`;
    showMeitou(await aow.meitou.state()); showClient(await aow.client.state()); showMods(await aow.mods.state());
    findKenshi(); loadMapImage(); refreshHall(); aow.ready();
    const refresh = () => (page === 'hall' ? refreshHall() : refreshStatus());
    setInterval(refresh, 30000);
    setInterval(() => { if (serverOk === false) refresh(); }, 5000); // until the server answers
    setInterval(() => { if (page === 'hall' && !online && Date.now() < expecting) refreshMe(); }, 4000); // just pressed Play: show it soon after they arrive
    setInterval(() => { if (page === 'battle' || page === 'places') loadBattle(); }, 5000);
    setInterval(() => { if (page !== 'battle' && page !== 'places' && online) loadBattle(); }, 20000); // somebody may call the player out while they look at another page
    setInterval(() => { if (page === 'battle' && realm?.battles.some((b) => AowBattle.told(b, duel)?.more)) { AowBattle.tell(realm, duel); drawBattle(); } }, 1700); // a day's exchanges, one by one
    aow.onOpenTable((a) => { if (a != null) army = a; show('table'); }); // from the tent in the game
  })();
})();
