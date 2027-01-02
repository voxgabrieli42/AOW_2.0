// Draws one frame of the broadcast from a scene (see stage.js). Only the canvas 2D calls that both a browser
// and @napi-rs/canvas have, and nothing kept between frames but text widths: the same scene gives the same picture.
// Two layouts by the canvas's shape: wide (1920x1080) and tall (720x1280, for phones).
import { project, scaleOf } from './camera.js';

const FONT = 'Lato, "DejaVu Sans", system-ui, sans-serif';
const INK = '#f3e9dc', DIM = '#b9a898', NIGHT = '#120c0b', LAND = '#211815', PANEL = 'rgba(15,10,9,0.94)', RED = '#e8412f', GOLD = '#e0b354';
const STAGE = { parley: 'PARLAMENTO', orders: 'ÓRDENES', fight: 'COMBATE' };
const SEASON = { spring: 'primavera', summer: 'verano', autumn: 'otoño', fall: 'otoño', winter: 'invierno' };
const UNIT = { section: 'sección', squad: 'escuadra', platoon: 'pelotón', company: 'compañía', battalion: 'batallón', regiment: 'regimiento', brigade: 'brigada', division: 'división', corps: 'cuerpo', army: 'ejército' };
const MISSION = { attack: 'al ataque', siege: 'a sitiar', return: 'de vuelta', idle: 'en espera' };

const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
const num = (n) => String(Math.round(n || 0)).replace(/\B(?=(\d{3})+(?!\d))/g, '.');
const colourOf = (c) => (/^#[0-9a-f]{6}$/i.test(c ?? '') ? c : '#8d8078');
const dark = (c) => { const n = parseInt(c.slice(1), 16); return 0.299 * (n >> 16) + 0.587 * ((n >> 8) & 255) + 0.114 * (n & 255) < 140; };
const es = (title) => String(title ?? '').replace(/^Battle of /, 'Batalla de ');
const deadOf = (side) => Object.values(side.dead ?? {}).reduce((a, v) => a + v, 0);

const widths = new Map(); // font and text -> width: measuring is the dear part of drawing text
function width(ctx, text) {
  const key = ctx.font + '\n' + text; let w = widths.get(key);
  if (w == null) { if (widths.size > 4000) widths.clear(); w = ctx.measureText(text).width; widths.set(key, w); }
  return w;
}
function clip(ctx, text, max) { // the text, cut with an ellipsis if it is wider than max
  if (width(ctx, text) <= max) return text;
  let lo = 0, hi = text.length;
  while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (width(ctx, text.slice(0, mid).trimEnd() + '…') <= max) lo = mid; else hi = mid - 1; }
  return text.slice(0, lo).trimEnd() + '…';
}
const font = (ctx, px, weight = '') => { ctx.font = `${weight} ${Math.round(px)}px ${FONT}`.trim(); };
function box(ctx, x, y, w, h, r, fill, stroke, line = 1) {
  ctx.beginPath(); ctx.roundRect(x, y, w, h, r);
  if (fill) { ctx.fillStyle = fill; ctx.fill(); }
  if (stroke) { ctx.strokeStyle = stroke; ctx.lineWidth = line; ctx.stroke(); }
}

// Where things go. u is one design pixel: the wide layout is designed at 1920x1080, the tall one at 720x1280.
export function layoutOf(W, H) {
  const tall = H > W, u = tall ? W / 720 : H / 1080;
  // map: where the map is drawn. focus: the part of it the shot is framed in, clear of the panels.
  if (tall) return { tall, u, W, H, map: { x: 0, y: 136 * u, w: W, h: 770 * u }, focus: { x: 0, y: 136 * u, w: W, h: 770 * u }, head: { x: 22 * u, y: 20 * u }, card: { x: 16 * u, y: 922 * u, w: W - 32 * u, h: 262 * u }, ticker: { x: 0, y: H - 64 * u, w: W, h: 64 * u }, nations: null };
  return { tall, u, W, H, map: { x: 0, y: 0, w: W, h: H - 60 * u }, focus: { x: 470 * u, y: 142 * u, w: W - 930 * u, h: H - 60 * u - 162 * u }, head: { x: 40 * u, y: 32 * u }, card: { x: 40 * u, y: H - 60 * u - 30 * u - 262 * u, w: 860 * u, h: 262 * u }, ticker: { x: 0, y: H - 60 * u, w: W, h: 60 * u }, nations: { x: W - 40 * u - 430 * u, y: 32 * u, w: 430 * u } };
}

function drawMap(ctx, L, s) {
  const { u, map, focus } = L, { cam, doc, shot, now, state } = s, layers = state.layers, k = scaleOf(cam, focus), size = doc.size || 1000;
  const P = (x, y) => project(cam, focus, x, y);
  const seen = (x, y, m) => x > map.x - m && x < map.x + map.w + m && y > map.y - m && y < map.y + map.h + m;
  const colours = new Map((doc.factions ?? []).map((f) => [f.id, colourOf(f.colour)])), sites = new Map((doc.sites ?? []).map((t) => [t.id, t]));
  const zoom = clamp(0.72 + 0.11 * k, 0.8, 1.45) * u; // how big marks and labels are drawn: they grow a little as the camera closes in

  ctx.save(); ctx.beginPath(); ctx.rect(map.x, map.y, map.w, map.h); ctx.clip();
  ctx.fillStyle = NIGHT; ctx.fillRect(map.x, map.y, map.w, map.h);
  const [x0, y0] = P(0, 0), [x1, y1] = P(size, size);
  ctx.fillStyle = LAND; ctx.fillRect(x0, y0, x1 - x0, y1 - y0);
  ctx.strokeStyle = 'rgba(243,233,220,0.045)'; ctx.lineWidth = 1; ctx.beginPath(); // a faint grid: it shows the camera moving over empty ground
  for (let g = 0; g <= size; g += 50) { const [gx, gy] = P(g, g); ctx.moveTo(gx, y0); ctx.lineTo(gx, y1); ctx.moveTo(x0, gy); ctx.lineTo(x1, gy); }
  ctx.stroke();
  ctx.strokeStyle = '#4a3830'; ctx.lineWidth = 2 * u; ctx.strokeRect(x0, y0, x1 - x0, y1 - y0);

  if (layers.territory) for (const t of doc.sites ?? []) { // the ground each place holds
    if (t.owner == null) continue; const [x, y] = P(t.x, t.y), r = (28 + t.tier * 6) * k; if (!seen(x, y, r)) continue;
    ctx.fillStyle = ctx.strokeStyle = colours.get(t.owner) ?? '#8d8078'; ctx.lineWidth = 1.5 * u;
    ctx.globalAlpha = 0.15; ctx.beginPath(); ctx.arc(x, y, r, 0, 7); ctx.fill(); ctx.globalAlpha = 0.22; ctx.stroke();
  }
  ctx.globalAlpha = 1;

  if (layers.caravans) for (const c of s.others) { // caravans: small diamonds
    if (c.kind !== 'caravan') continue; const [x, y] = P(c.x, c.y), r = 5 * zoom; if (!seen(x, y, r)) continue;
    ctx.fillStyle = colours.get(c.faction) ?? '#8d8078'; ctx.strokeStyle = NIGHT; ctx.lineWidth = 1.5 * u;
    ctx.beginPath(); ctx.moveTo(x, y - r); ctx.lineTo(x + r, y); ctx.lineTo(x, y + r); ctx.lineTo(x - r, y); ctx.closePath(); ctx.fill(); ctx.stroke();
  }

  const followed = new Set(shot.armies ?? []);
  for (const a of s.armies) { // where each army is going: a line of dashes that runs towards the place
    const to = sites.get(a.target); if (!a.mission || a.mission === 'idle' || !to) continue;
    const [ax, ay] = P(a.x, a.y), [tx, ty] = P(to.x, to.y), d = Math.hypot(tx - ax, ty - ay); if (d < 24 * u) continue;
    const hostile = a.mission === 'attack' || a.mission === 'siege', on = followed.has(a.id);
    ctx.globalAlpha = a.alpha * (on ? 0.95 : 0.55); ctx.strokeStyle = hostile ? RED : colours.get(a.faction) ?? '#8d8078'; ctx.lineWidth = (on ? 4 : 2.5) * zoom;
    ctx.setLineDash([12 * zoom, 9 * zoom]); ctx.lineDashOffset = -now * 42 * zoom;
    ctx.beginPath(); ctx.moveTo(ax, ay); ctx.lineTo(tx, ty); ctx.stroke(); ctx.setLineDash([]);
    const ux = (tx - ax) / d, uy = (ty - ay) / d, hx = tx - ux * 14 * zoom, hy = ty - uy * 14 * zoom, h = 11 * zoom; // the arrow's head, just short of the place
    ctx.fillStyle = ctx.strokeStyle; ctx.beginPath(); ctx.moveTo(hx, hy); ctx.lineTo(hx - ux * h - uy * h * 0.6, hy - uy * h + ux * h * 0.6); ctx.lineTo(hx - ux * h + uy * h * 0.6, hy - uy * h - ux * h * 0.6); ctx.closePath(); ctx.fill();
  }
  if (layers.trails) for (const a of s.armies) { // where each army has been
    if (a.trail.length < 2) continue;
    ctx.globalAlpha = a.alpha * 0.5; ctx.strokeStyle = colours.get(a.faction) ?? '#8d8078'; ctx.lineWidth = 3 * zoom; ctx.lineCap = 'round'; ctx.lineJoin = 'round';
    ctx.beginPath(); a.trail.forEach(([wx, wy], i) => { const [x, y] = P(wx, wy); if (i) ctx.lineTo(x, y); else ctx.moveTo(x, y); }); ctx.stroke();
  }
  ctx.globalAlpha = 1; ctx.lineCap = 'butt';

  for (const t of doc.sites ?? []) { // the places
    const [x, y] = P(t.x, t.y); if (!seen(x, y, 80 * u)) continue;
    const r = (2.6 + t.tier * 1.25) * zoom, c = t.owner == null ? '#6b5a55' : colours.get(t.owner) ?? '#8d8078';
    ctx.fillStyle = c; ctx.strokeStyle = NIGHT; ctx.lineWidth = 2 * u; ctx.beginPath(); ctx.arc(x, y, r, 0, 7); ctx.fill(); ctx.stroke();
    if (layers.names && (t.tier >= 3 || k >= 2.2)) {
      font(ctx, clamp(11 + 2.1 * k, 13, 27) * u, t.tier >= 3 ? 'bold' : ''); ctx.textAlign = 'center'; ctx.textBaseline = 'alphabetic';
      ctx.lineWidth = 4 * u; ctx.strokeStyle = 'rgba(18,12,11,0.85)'; ctx.strokeText(t.name, x, y + r + 20 * zoom); ctx.fillStyle = INK; ctx.fillText(t.name, x, y + r + 20 * zoom);
    }
  }

  for (const b of doc.battles ?? []) { // battles going on: rings that spread from the place, and crossed swords
    const t = sites.get(b.site); if (b.result || !t) continue; const [x, y] = P(t.x, t.y); if (!seen(x, y, 80 * u)) continue;
    const on = shot.battle === b.id, hot = b.stage === 'fight';
    for (const off of [0, 0.5]) {
      const ph = (now * (hot ? 0.75 : 0.35) + off) % 1;
      ctx.globalAlpha = (1 - ph) * (on ? 1 : 0.7); ctx.strokeStyle = hot ? RED : GOLD; ctx.lineWidth = (on ? 4 : 3) * zoom;
      ctx.beginPath(); ctx.arc(x, y, (12 + 34 * ph) * zoom, 0, 7); ctx.stroke();
    }
    ctx.globalAlpha = 1; const q = 9 * zoom;
    for (const [w, c] of [[5.5 * zoom, NIGHT], [2.6 * zoom, hot ? '#ffd9cf' : '#fff1cf']]) {
      ctx.strokeStyle = c; ctx.lineWidth = w; ctx.lineCap = 'round'; ctx.beginPath(); ctx.moveTo(x - q, y - q); ctx.lineTo(x + q, y + q); ctx.moveTo(x + q, y - q); ctx.lineTo(x - q, y + q); ctx.stroke();
    }
    ctx.lineCap = 'butt';
    if (!on) { // a battle the camera is not on still says its name
      const label = es(b.name); font(ctx, 15 * zoom, 'bold'); const w = width(ctx, label) + 16 * zoom, h = 24 * zoom;
      box(ctx, x - w / 2, y + 44 * zoom, w, h, 5 * zoom, hot ? RED : GOLD); ctx.fillStyle = hot ? '#fff' : NIGHT; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText(label, x, y + 44 * zoom + h / 2 + 1);
    }
  }

  const stack = new Map(); // armies standing on the same spot are piled up, not drawn on top of each other
  for (const a of s.armies) {
    const [x, y] = P(a.x, a.y); if (!seen(x, y, 120 * u)) continue;
    const c = colours.get(a.faction) ?? '#8d8078', on = followed.has(a.id), w = 62 * zoom, h = 28 * zoom, spot = `${Math.round(x / (w * 0.6))}:${Math.round(y / (h * 0.6))}`, n = stack.get(spot) ?? 0;
    stack.set(spot, n + 1);
    const bx = x - w / 2, by = y - 16 * zoom - h - n * (h + 5 * zoom);
    ctx.globalAlpha = a.alpha;
    if (n === 0) { ctx.fillStyle = c; ctx.strokeStyle = NIGHT; ctx.lineWidth = 2 * u; ctx.beginPath(); ctx.moveTo(x, y - 3 * zoom); ctx.lineTo(x - 8 * zoom, by + h - 1); ctx.lineTo(x + 8 * zoom, by + h - 1); ctx.closePath(); ctx.fill(); ctx.stroke(); }
    box(ctx, bx, by, w, h, 5 * zoom, c, on ? '#fff' : NIGHT, (on ? 3.5 : 2) * u);
    font(ctx, 17 * zoom, 'bold'); ctx.fillStyle = dark(c) ? '#fff' : NIGHT; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText(num(a.troops), x, by + h / 2 - 2 * zoom);
    const m = clamp((a.morale ?? 0) / 100, 0, 1); // morale: a thin bar along the banner's foot
    ctx.fillStyle = 'rgba(18,12,11,0.7)'; ctx.fillRect(bx + 5 * zoom, by + h - 6 * zoom, w - 10 * zoom, 3 * zoom);
    ctx.fillStyle = m > 0.5 ? '#9be08a' : m > 0.25 ? GOLD : RED; ctx.fillRect(bx + 5 * zoom, by + h - 6 * zoom, (w - 10 * zoom) * m, 3 * zoom);
    if (on && a.general) {
      font(ctx, 16 * zoom, 'bold'); ctx.textAlign = 'left'; ctx.lineWidth = 4 * u; ctx.strokeStyle = 'rgba(18,12,11,0.9)'; ctx.strokeText(a.general, bx + w + 8 * zoom, by + h / 2); ctx.fillStyle = INK; ctx.fillText(a.general, bx + w + 8 * zoom, by + h / 2);
    }
  }
  ctx.globalAlpha = 1;
  if (s.fade > 0) { ctx.fillStyle = `rgba(10,6,6,${clamp(s.fade, 0, 1)})`; ctx.fillRect(map.x, map.y, map.w, map.h); } // a cut: only the map goes dark
  ctx.restore();
}

function header(ctx, L, s, extra) {
  const { u, W, tall } = L, { doc, now } = s, { x, y } = L.head;
  const live = (doc.battles ?? []).filter((b) => !b.result).length, parts = [`Día ${num(doc.day)}`, SEASON[doc.season] ?? doc.season];
  if (extra?.season?.n != null) parts.push(`temporada ${extra.season.n}`);
  parts.push(`${(doc.wars ?? []).length} guerras`, `${live} ${live === 1 ? 'batalla' : 'batallas'}`);
  if (!tall && doc.playersTotal) parts.push(`${doc.playersOnline} de ${doc.playersTotal} jugadores en línea`);
  font(ctx, 24 * u); const line = clip(ctx, parts.filter(Boolean).join('  ·  '), (tall ? W : W * 0.6) - 2 * x);
  if (tall) { ctx.fillStyle = NIGHT; ctx.fillRect(0, 0, W, L.map.y); }
  else box(ctx, x - 20 * u, y - 16 * u, Math.max(width(ctx, line), 470 * u) + 40 * u, 118 * u, 10 * u, PANEL);
  ctx.textAlign = 'left'; ctx.textBaseline = 'alphabetic';
  font(ctx, 46 * u, '900'); ctx.fillStyle = INK; ctx.fillText('ART OF WAR', x, y + 42 * u);
  const bw = width(ctx, 'ART OF WAR');
  font(ctx, 20 * u, 'bold'); const lw = width(ctx, 'EN VIVO') + 46 * u, lx = x + bw + 20 * u, ly = y + 8 * u;
  box(ctx, lx, ly, lw, 36 * u, 6 * u, RED);
  ctx.globalAlpha = 0.45 + 0.55 * (0.5 + 0.5 * Math.cos(now * 3.2)); ctx.fillStyle = '#fff'; ctx.beginPath(); ctx.arc(lx + 17 * u, ly + 18 * u, 6 * u, 0, 7); ctx.fill(); ctx.globalAlpha = 1;
  ctx.fillStyle = '#fff'; ctx.textBaseline = 'middle'; ctx.fillText('EN VIVO', lx + 32 * u, ly + 19 * u); ctx.textBaseline = 'alphabetic';
  font(ctx, 24 * u); ctx.fillStyle = DIM; ctx.fillText(line, x, y + 82 * u);
}

function nations(ctx, L, s) {
  if (!L.nations) return;
  const { u } = L, { x, y, w } = L.nations, { doc, shot } = s, rows = [...(doc.factions ?? [])].sort((a, b) => (b.score ?? 0) - (a.score ?? 0)).slice(0, 6), rh = 40 * u;
  const battle = (doc.battles ?? []).find((b) => b.id === shot.battle), inShot = new Set(battle ? battle.sides.map((d) => d.faction) : []);
  box(ctx, x, y, w, 54 * u + rows.length * rh + 10 * u, 10 * u, PANEL);
  ctx.textBaseline = 'middle'; font(ctx, 18 * u, 'bold'); ctx.fillStyle = GOLD; ctx.textAlign = 'left'; ctx.fillText('NACIONES', x + 20 * u, y + 28 * u);
  ctx.fillStyle = DIM; ctx.textAlign = 'right'; ctx.fillText('TROPAS    PODER', x + w - 20 * u, y + 28 * u);
  rows.forEach((f, i) => {
    const ry = y + 54 * u + i * rh, c = colourOf(f.colour);
    if (inShot.has(f.id)) box(ctx, x + 8 * u, ry, w - 16 * u, rh - 4 * u, 6 * u, 'rgba(243,233,220,0.1)');
    box(ctx, x + 20 * u, ry + 9 * u, 18 * u, 18 * u, 4 * u, c);
    font(ctx, 22 * u, 'bold'); ctx.fillStyle = INK; ctx.textAlign = 'left'; ctx.fillText(clip(ctx, f.name ?? '?', w - 230 * u), x + 50 * u, ry + 18 * u);
    font(ctx, 21 * u); ctx.textAlign = 'right'; ctx.fillStyle = DIM; ctx.fillText(num(f.troops), x + w - 100 * u, ry + 18 * u);
    font(ctx, 22 * u, 'bold'); ctx.fillStyle = INK; ctx.fillText(num(f.score), x + w - 20 * u, ry + 18 * u);
  });
}

function card(ctx, L, s) {
  const { u } = L, { x, y, h } = L.card, { doc, shot, now } = s, w = shot.kind === 'overview' && !L.tall ? 420 * u : L.card.w, colours = new Map((doc.factions ?? []).map((f) => [f.id, colourOf(f.colour)]));
  const battle = (doc.battles ?? []).find((b) => b.id === shot.battle), armies = s.armies.filter((a) => (shot.armies ?? []).includes(a.id));
  if (shot.kind === 'free') return;
  const a = clamp((now - s.since - 0.35) / 0.35, 0, 1); if (a <= 0) return; // the card comes in a moment after the camera
  ctx.save(); ctx.globalAlpha = a; ctx.translate(-(1 - a) * 30 * u, 0);
  const accent = battle ? (battle.stage === 'fight' ? RED : GOLD) : shot.kind === 'overview' ? DIM : GOLD;
  box(ctx, x, y, w, h, 10 * u, PANEL); ctx.fillStyle = accent; ctx.fillRect(x, y + 10 * u, 7 * u, h - 20 * u);
  const px = x + 30 * u, inner = w - 56 * u; ctx.textAlign = 'left'; ctx.textBaseline = 'alphabetic';
  const kicker = (text, more) => { font(ctx, 19 * u, 'bold'); ctx.fillStyle = accent; ctx.fillText(text, px, y + 38 * u); if (more) { const kw = width(ctx, text); font(ctx, 19 * u); ctx.fillStyle = DIM; ctx.fillText(more, px + kw + 14 * u, y + 38 * u); } };
  const title = (text) => { font(ctx, 40 * u, '900'); ctx.fillStyle = INK; ctx.fillText(clip(ctx, text, inner), px, y + 84 * u); };
  const bar = (bx, by, bw, part, c) => { ctx.fillStyle = 'rgba(243,233,220,0.12)'; ctx.fillRect(bx, by, bw, 7 * u); ctx.fillStyle = c; ctx.fillRect(bx, by, bw * clamp(part, 0, 1), 7 * u); };

  if (battle) {
    kicker(STAGE[battle.stage] ?? String(battle.stage).toUpperCase(), `día ${(battle.days ?? 0) + 1} de la batalla`);
    title(es(battle.name));
    const most = Math.max(1, ...battle.sides.map((d) => d.troops || 0));
    battle.sides.slice(0, 2).forEach((d, i) => {
      const ry = y + 112 * u + i * 52 * u, c = colours.get(d.faction) ?? '#8d8078', dead = deadOf(d);
      const troops = `${num(d.troops)} tropas`, losses = dead > 0 || d.wounded > 0 ? `${num(dead)} muertos · ${num(d.wounded)} heridos` : '', role = d.attacker ? 'ataca' : 'defiende';
      font(ctx, 19 * u); const lw = losses ? width(ctx, losses) + 16 * u : 0, rw = width(ctx, role) + 12 * u;
      font(ctx, 25 * u, 'bold'); const tw = width(ctx, troops), who = clip(ctx, d.name ?? '?', Math.max(120 * u, inner - 32 * u - tw - lw - rw - 24 * u)), nw = width(ctx, who); // the name gives way to the numbers
      box(ctx, px, ry, 20 * u, 20 * u, 4 * u, c);
      ctx.fillStyle = INK; ctx.textAlign = 'left'; ctx.fillText(who, px + 32 * u, ry + 19 * u);
      ctx.textAlign = 'right'; ctx.fillText(troops, px + inner, ry + 19 * u);
      font(ctx, 19 * u); ctx.fillStyle = DIM; ctx.textAlign = 'left'; ctx.fillText(role, px + 32 * u + nw + 12 * u, ry + 19 * u);
      if (losses) { ctx.fillStyle = '#ff9d8f'; ctx.textAlign = 'right'; ctx.fillText(losses, px + inner - tw - 16 * u, ry + 19 * u); }
      bar(px, ry + 29 * u, inner, (d.troops || 0) / most, c);
    });
    const note = battle.notes?.at(-1)?.text; if (note) { font(ctx, 20 * u, 'italic'); ctx.fillStyle = DIM; ctx.textAlign = 'left'; ctx.fillText(clip(ctx, note, inner), px, y + h - 18 * u); }
  } else if (shot.kind === 'overview') {
    kicker('PANORAMA'); title('El mundo en guerra');
    const marching = s.armies.filter((m) => m.mission && m.mission !== 'idle').length, live = (doc.battles ?? []).filter((b) => !b.result).length;
    [[(doc.wars ?? []).length, 'guerras'], [live, live === 1 ? 'batalla' : 'batallas'], [marching, 'en marcha'], [(doc.factions ?? []).length, 'naciones']].forEach(([n, label], i) => {
      const cx = px + (L.tall ? i : i % 2) * (inner / (L.tall ? 4 : 2)), cy = y + (L.tall ? 172 : 136 + Math.floor(i / 2) * 62) * u;
      font(ctx, (L.tall ? 54 : 40) * u, '900'); ctx.fillStyle = INK; const text = num(n); ctx.fillText(text, cx, cy);
      if (L.tall) { font(ctx, 20 * u); ctx.fillStyle = DIM; ctx.fillText(label, cx, cy + 32 * u); } else { const nw = width(ctx, text); font(ctx, 20 * u); ctx.fillStyle = DIM; ctx.fillText(label, cx + nw + 10 * u, cy - 2 * u); }
    });
  } else {
    kicker(shot.kind === 'army' ? 'EJÉRCITO' : 'EN MARCHA', `${num(armies.reduce((n, m) => n + (m.troops || 0), 0))} tropas`); title(shot.title || '');
    armies.slice(0, 3).forEach((m, i) => {
      const ry = y + 112 * u + i * 46 * u, c = colours.get(m.faction) ?? '#8d8078';
      box(ctx, px, ry, 20 * u, 20 * u, 4 * u, c);
      font(ctx, 23 * u, 'bold'); ctx.fillStyle = INK; ctx.textAlign = 'left'; const who = clip(ctx, m.general ?? 'Sin general', inner * 0.42); ctx.fillText(who, px + 32 * u, ry + 18 * u);
      const ww = width(ctx, who); font(ctx, 19 * u); ctx.fillStyle = DIM; ctx.fillText(`${UNIT[m.unit] ?? m.unit ?? ''} · ${MISSION[m.mission] ?? m.mission ?? ''}`, px + 32 * u + ww + 12 * u, ry + 18 * u);
      ctx.textAlign = 'right'; font(ctx, 23 * u, 'bold'); ctx.fillStyle = INK; ctx.fillText(`${num(m.troops)} tropas`, px + inner - 190 * u, ry + 18 * u);
      font(ctx, 19 * u); ctx.fillStyle = DIM; ctx.fillText('moral', px + inner - 118 * u, ry + 18 * u);
      const mo = clamp((m.morale ?? 0) / 100, 0, 1); bar(px + inner - 108 * u, ry + 7 * u, 108 * u, mo, mo > 0.5 ? '#9be08a' : mo > 0.25 ? GOLD : RED);
    });
    if (armies.length > 3) { font(ctx, 19 * u); ctx.fillStyle = DIM; ctx.textAlign = 'left'; ctx.fillText(`y ${armies.length - 3} más`, px, y + h - 16 * u); }
  }
  ctx.restore();
}

function ticker(ctx, L, s) {
  const { u } = L, { x, y, w, h } = L.ticker, { doc, now } = s;
  ctx.fillStyle = 'rgba(12,8,7,0.94)'; ctx.fillRect(x, y, w, h);
  const items = (doc.events ?? []).slice(0, 14).map((e) => `Día ${num(e.day)}:  ${es(e.title)}`);
  font(ctx, 20 * u, 'bold'); const lw = width(ctx, 'NOTICIAS') + 44 * u;
  if (items.length) {
    font(ctx, 25 * u); ctx.textBaseline = 'middle'; ctx.textAlign = 'left';
    const gap = 70 * u, ws = items.map((t) => width(ctx, t)), total = ws.reduce((a, v) => a + v + gap, 0);
    ctx.save(); ctx.beginPath(); ctx.rect(x + lw, y, w - lw, h); ctx.clip();
    let tx = x + lw + 30 * u - ((now * 95 * u) % total);
    for (let pass = 0; pass < 2 || tx < x + w; pass++) for (let i = 0; i < items.length && tx < x + w; i++) {
      if (tx + ws[i] > x + lw) { ctx.fillStyle = INK; ctx.fillText(items[i], tx, y + h / 2 + 1); ctx.fillStyle = RED; ctx.beginPath(); ctx.arc(tx + ws[i] + gap / 2, y + h / 2, 4 * u, 0, 7); ctx.fill(); }
      tx += ws[i] + gap;
    }
    ctx.restore();
  }
  ctx.fillStyle = RED; ctx.fillRect(x, y, lw, h); font(ctx, 20 * u, 'bold'); ctx.fillStyle = '#fff'; ctx.textAlign = 'left'; ctx.textBaseline = 'middle'; ctx.fillText('NOTICIAS', x + 22 * u, y + h / 2 + 1);
}

// scene: what stage.scene() gives, or null while the map has not been read. extra: { season } from /api/season, if known.
export function drawFrame(ctx, W, H, scene, extra) {
  const L = layoutOf(W, H), { u } = L;
  ctx.globalAlpha = 1; ctx.setLineDash([]); ctx.fillStyle = NIGHT; ctx.fillRect(0, 0, W, H);
  if (!scene) {
    font(ctx, 46 * u, '900'); ctx.fillStyle = INK; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText('ART OF WAR', W / 2, H / 2 - 30 * u);
    font(ctx, 26 * u); ctx.fillStyle = DIM; ctx.fillText('Esperando al servidor de la guerra…', W / 2, H / 2 + 30 * u);
    return;
  }
  const layers = scene.state.layers;
  drawMap(ctx, L, scene);
  header(ctx, L, scene, extra);
  if (layers.nations) nations(ctx, L, scene);
  if (layers.card) card(ctx, L, scene);
  if (layers.ticker) ticker(ctx, L, scene);
}
