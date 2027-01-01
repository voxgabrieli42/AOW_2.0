// The controller: sees what is on air and changes how it is looked at, with the mouse, the keyboard or a gamepad.
// Everything it does is one small change sent to the server with the control token; the server's director and
// every stage follow. Text from the server only ever goes in through textContent.
import { createStage } from '/shared/stage.js';
import { drawFrame } from '/shared/render.js';
import { DEFAULT_STATE, LAYERS } from '/shared/state.js';
import { scaleOf } from '/shared/camera.js';

const $ = (id) => document.getElementById(id), el = (tag, text, cls) => { const e = document.createElement(tag); if (text != null) e.textContent = text; if (cls) e.className = cls; return e; };
const now = () => performance.now() / 1000, sleep = (ms) => new Promise((ok) => setTimeout(ok, ms)), clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
const LAYER_NAME = { territory: 'Territorio', names: 'Nombres', trails: 'Estelas', caravans: 'Caravanas', card: 'Tarjeta', nations: 'Naciones', ticker: 'Noticias' };
const STAGE_NAME = { parley: 'parlamento', orders: 'órdenes', fight: 'combate' }, MISSION = { attack: 'ataca', siege: 'sitia', return: 'vuelve', idle: 'espera' };
const canvas = $('preview'), ctx = canvas.getContext('2d', { alpha: false }), stage = createStage();
let token = sessionStorage.getItem('aow-control-token') || '', state = DEFAULT_STATE, doc = null, scene = null;

// The token may come once in the address, after the #, which is never sent to any server; it is taken out of the address at once.
if (location.hash.length > 1) { token = decodeURIComponent(location.hash.slice(1)); history.replaceState(null, '', location.pathname); }

async function send(patch) {
  const r = await fetch('/api/state', { method: 'POST', headers: { 'content-type': 'application/json', authorization: `Bearer ${token}` }, body: JSON.stringify(patch) });
  if (r.status === 401) return gate('Esa clave no es la de este servidor.');
  if (r.ok) { state = await r.json(); show(); }
}
let freeTimer = null, freeNext = null; // the free camera is sent at most 15 times a second
function sendFree(free) { freeNext = free; if (freeTimer) return; freeTimer = setTimeout(() => { freeTimer = null; send({ mode: 'free', free: freeNext }); }, 66); state = { ...state, mode: 'free', free }; }

function gate(note) {
  sessionStorage.removeItem('aow-control-token'); $('desk').hidden = true; $('gate').hidden = false;
  if (note) $('gate-note').textContent = note; $('token').focus();
}
$('gate').addEventListener('submit', async (ev) => {
  ev.preventDefault(); token = $('token').value.trim();
  const r = await fetch('/api/status', { headers: { authorization: `Bearer ${token}` } });
  if (!r.ok) return gate('Esa clave no es la de este servidor.');
  sessionStorage.setItem('aow-control-token', token); $('token').value = ''; open();
});

function show() { // the controls as the server has them
  for (const b of document.querySelectorAll('#modes [data-mode]')) b.classList.toggle('on', b.dataset.mode === state.mode);
  $('zoom').value = Math.log2(state.zoom); $('zoom-out').textContent = `×${state.zoom.toFixed(2)}`;
  $('cut').value = state.cutSeconds; $('cut-out').textContent = state.cutSeconds;
  $('delay').value = state.delaySeconds; $('delay-out').textContent = state.delaySeconds;
  for (const k of LAYERS) { const box = $(`layer-${k}`); if (box) box.checked = state.layers[k]; }
  for (const li of document.querySelectorAll('.pick li')) li.classList.toggle('on', (state.mode === 'battle' || state.mode === 'army') && li.dataset.target === String(state.target));
}
function lists() { // what there is to point the camera at
  if (!doc) return;
  const names = new Map(doc.factions.map((f) => [f.id, f.name])), sites = new Map(doc.sites.map((s) => [s.id, s]));
  const pick = (li, mode, target) => { li.dataset.target = String(target); li.tabIndex = 0; li.addEventListener('click', () => send({ mode, target })); li.addEventListener('keydown', (e) => { if (e.key === 'Enter') send({ mode, target }); }); return li; };
  const battles = (doc.battles ?? []).filter((b) => !b.result).map((b) => pick(el('li', `${b.name.replace(/^Battle of /, 'Batalla de ')} · ${STAGE_NAME[b.stage] ?? b.stage} · ${b.sides.map((s) => `${s.name ?? '?'} ${s.troops}`).join(' contra ')}`), 'battle', b.id));
  $('battles').replaceChildren(...(battles.length ? battles : [el('li', 'ninguna ahora', 'dim')]));
  const armies = (doc.assets ?? []).filter((a) => a.kind === 'army').sort((a, b) => (a.mission === 'idle') - (b.mission === 'idle') || b.troops - a.troops)
    .map((a) => pick(el('li', `${names.get(a.faction) ?? '?'} · ${a.troops} · ${MISSION[a.mission] ?? a.mission}${a.mission !== 'idle' && sites.get(a.target) ? ' ' + sites.get(a.target).name : ''}${a.general ? ' · ' + a.general : ''}`, a.mission === 'idle' ? 'dim' : ''), 'army', a.id));
  $('armies').replaceChildren(...(armies.length ? armies : [el('li', 'ninguno', 'dim')]));
  show();
}
async function status() {
  try {
    const r = await fetch('/api/status', { headers: { authorization: `Bearer ${token}` } }); if (r.status === 401) return gate(); const s = await r.json(), rows = [];
    for (const [name, p] of Object.entries(s)) {
      rows.push(el('li', `${name === 'wide' ? 'Ancho' : 'Vertical'} ${p.width}×${p.height}: ${p.fps?.toFixed?.(0) ?? '?'} de ${p.target} fotogramas por segundo dibujados`));
      for (const d of p.destinations ?? []) rows.push(el('li', `${d.name}: ${d.state === 'live' ? 'en vivo' : d.state === 'retrying' ? 'reintentando' : d.state}`, d.state === 'live' ? 'live' : 'dim'));
    }
    $('stream').replaceChildren(...(rows.length ? rows : [el('li', 'No hay emisión en marcha.', 'dim')]));
  } catch { /* asked again in a moment */ }
}

async function readMap() { try { const m = await (await fetch('/api/map')).json(); if (!m.error) { doc = m; stage.push(m, now(), state); lists(); } } catch { /* the next try is in a moment */ } }
async function follow() {
  for (;;) {
    try { const r = await fetch(`/api/state?rev=${state.rev}&air=${state.air?.n ?? -1}`); if (r.ok) { const s = await r.json(); if (!freeTimer) state = s; else state = { ...s, free: state.free, mode: state.mode }; show(); } else await sleep(2000); } catch { await sleep(2000); }
  }
}
function frame() {
  scene = stage.scene(now(), state); drawFrame(ctx, canvas.width, canvas.height, scene, null);
  if (scene) $('air').textContent = `En el aire: ${scene.shot.kind === 'overview' ? 'panorama' : scene.shot.kind === 'free' ? 'cámara libre' : scene.shot.title.replace(/^Battle of /, 'Batalla de ')}${state.delaySeconds ? ` · con ${state.delaySeconds} s de retraso` : ''}`;
  pad(); requestAnimationFrame(frame);
}

// The camera as it is now, to start the free camera from what is on air and not from somewhere else.
const freeNow = () => (state.mode === 'free' ? state.free : scene ? { x: scene.cam.x, y: scene.cam.y, radius: scene.cam.radius } : state.free);
const moveFree = (dx, dy, zoom = 1) => { const f = freeNow(); sendFree({ x: clamp(f.x + dx, 0, 1000), y: clamp(f.y + dy, 0, 1000), radius: clamp(f.radius * zoom, 20, 700) }); };
const cycle = (kind) => { // the next battle, or the next army on the march, after the one pinned
  if (!doc) return;
  const list = kind === 'battle' ? (doc.battles ?? []).filter((b) => !b.result).map((b) => b.id) : (doc.assets ?? []).filter((a) => a.kind === 'army' && a.mission !== 'idle').map((a) => a.id);
  if (list.length) send({ mode: kind, target: list[(list.indexOf(state.target) + 1) % list.length] });
};
const ACTIONS = {
  next: ['Siguiente plano', () => send({ cut: true, mode: 'auto' })], auto: ['Automática', () => send({ mode: 'auto' })], overview: ['Panorama', () => send({ mode: 'overview' })],
  battle: ['Siguiente batalla', () => cycle('battle')], army: ['Siguiente ejército', () => cycle('army')],
  zoomIn: ['Acercar', () => (state.mode === 'free' ? moveFree(0, 0, 0.8) : send({ zoom: state.zoom * 1.25 }))], zoomOut: ['Alejar', () => (state.mode === 'free' ? moveFree(0, 0, 1.25) : send({ zoom: state.zoom / 1.25 }))],
};

// Mouse: drag and wheel on the preview.
let drag = null;
canvas.addEventListener('pointerdown', (ev) => { if (!scene) return; drag = { x: ev.clientX, y: ev.clientY }; canvas.setPointerCapture(ev.pointerId); });
canvas.addEventListener('pointermove', (ev) => {
  if (!drag || !scene) return; const r = canvas.getBoundingClientRect(), k = scaleOf(scene.cam, { w: r.width, h: r.height });
  moveFree(-(ev.clientX - drag.x) / k, -(ev.clientY - drag.y) / k); drag = { x: ev.clientX, y: ev.clientY };
});
canvas.addEventListener('pointerup', () => { drag = null; });
canvas.addEventListener('wheel', (ev) => { ev.preventDefault(); moveFree(0, 0, ev.deltaY > 0 ? 1.12 : 0.89); }, { passive: false });

// Keyboard.
const KEYS = { a: 'auto', o: 'overview', n: 'next', ' ': 'next', b: 'battle', m: 'army', '+': 'zoomIn', '=': 'zoomIn', '-': 'zoomOut' };
window.addEventListener('keydown', (ev) => {
  if (ev.target.matches('input:not([type=range]):not([type=checkbox]), textarea') || ev.ctrlKey || ev.metaKey || ev.altKey || $('desk').hidden) return;
  const step = freeNow().radius * 0.15, arrow = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] }[ev.key];
  if (arrow) { ev.preventDefault(); return moveFree(...arrow); }
  if (ev.key.toLowerCase() === 'f') return sendFree(freeNow());
  const action = KEYS[ev.key.toLowerCase()]; if (action) { ev.preventDefault(); ACTIONS[action][1](); }
});

// Gamepad: sticks move and zoom the free camera; each action has a button, which can be changed and is remembered.
const PAD_DEFAULT = { next: 0, auto: 1, battle: 2, army: 3, zoomOut: 4, zoomIn: 5, overview: 9 };
let padMap = { ...PAD_DEFAULT }, learning = null, held = new Set(), padAt = 0;
try { const saved = JSON.parse(localStorage.getItem('aow-pad') ?? 'null'); if (saved) for (const k of Object.keys(PAD_DEFAULT)) if (Number.isInteger(saved[k])) padMap[k] = saved[k]; } catch { /* the usual buttons */ }
function padTable() {
  $('pad').tBodies[0].replaceChildren(...Object.entries(ACTIONS).map(([key, [name]]) => {
    const tr = el('tr'), b = el('button', learning === key ? 'pulsa un botón…' : 'cambiar'); b.type = 'button';
    b.addEventListener('click', () => { learning = learning === key ? null : key; padTable(); });
    tr.append(el('td', name), el('td', `botón ${padMap[key]}`), el('td')); tr.lastChild.append(b); return tr;
  }));
}
function pad() {
  const gp = [...(navigator.getGamepads?.() ?? [])].find(Boolean), t = now();
  $('pad-name').textContent = gp ? gp.id : 'Conecta un mando y pulsa cualquier botón.';
  if (!gp || $('desk').hidden) return;
  gp.buttons.forEach((b, i) => {
    if (!b.pressed) return held.delete(i); if (held.has(i)) return; held.add(i);
    if (learning) { padMap[learning] = i; learning = null; localStorage.setItem('aow-pad', JSON.stringify(padMap)); return padTable(); }
    for (const [key, n] of Object.entries(padMap)) if (n === i) ACTIONS[key][1]();
  });
  const dead = (v) => (Math.abs(v) < 0.18 ? 0 : v), dt = Math.min(0.1, t - padAt), [lx, ly, , ry] = [0, 1, 2, 3].map((i) => dead(gp.axes[i] ?? 0)); padAt = t;
  if (lx || ly || ry) { const f = freeNow(); moveFree(lx * f.radius * 1.4 * dt, ly * f.radius * 1.4 * dt, Math.exp(ry * 1.2 * dt)); }
}

function open() {
  $('gate').hidden = true; $('desk').hidden = false;
  if (!open.done) { open.done = true; readMap(); setInterval(readMap, 2500); follow(); status(); setInterval(status, 3000); requestAnimationFrame(frame); }
}
for (const b of document.querySelectorAll('#modes [data-mode]')) b.addEventListener('click', () => (b.dataset.mode === 'free' ? sendFree(freeNow()) : send({ mode: b.dataset.mode })));
$('next').addEventListener('click', ACTIONS.next[1]);
$('zoom').addEventListener('input', (e) => send({ zoom: 2 ** Number(e.target.value) }));
$('cut').addEventListener('input', (e) => send({ cutSeconds: Number(e.target.value) }));
$('delay').addEventListener('change', (e) => send({ delaySeconds: Number(e.target.value) }));
$('layers').append(...LAYERS.map((k) => { const label = el('label'), box = el('input'); box.type = 'checkbox'; box.id = `layer-${k}`; box.addEventListener('change', () => send({ layers: { [k]: box.checked } })); label.append(box, ` ${LAYER_NAME[k]}`); return label; }));
padTable(); show();

if (token) fetch('/api/status', { headers: { authorization: `Bearer ${token}` } }).then((r) => (r.ok ? (sessionStorage.setItem('aow-control-token', token), open()) : gate('Esa clave no es la de este servidor.'))).catch(() => gate('El servidor no responde.'));
else gate();
