'use strict';
// 沙盘: the war table. Draws the map picture (GUI_Map.dds) and the iron pieces on it, and turns clicks into edits for /v1/table.
// Positions are map units (0..size) like the rest of the Art of War map; screen = map * scale + offset.
(function () {
  const POINT = { squad: 1, vehicle: 1, ship: 1, camp: 1, fort: 1, city: 1, bridge: 1 };
  const AREA = { occupation: 1 };
  const NAMES = { squad: 'Squad', vehicle: 'Vehicle', ship: 'Ship', camp: 'Camp', fort: 'Fort', city: 'City', bridge: 'Bridge', road: 'Road', march: 'March', sealane: 'Sea lane', front: 'Front line', occupation: 'Occupied ground' };
  const HAN = { squad: '兵', vehicle: '車', ship: '舟', camp: '營', fort: '堡', city: '城', bridge: '橋', road: '道', march: '行', sealane: '航', front: '線', occupation: '佔' };
  const FALLBACK = ['#b8321f', '#2f5d8a', '#4f7f67', '#c9a24a', '#6d3f87', '#a0522d', '#2e7d7a', '#8a8a2e'];

  class WarTable {
    constructor(canvas, { onEdit, onSelect, onHint }) {
      Object.assign(this, { canvas, onEdit, onSelect, onHint });
      this.ctx = canvas.getContext('2d');
      this.view = null; this.map = null; this.image = null; this.imageRect = null;
      this.tool = 'select'; this.side = 'own'; this.selected = null;
      this.scale = 1; this.ox = 0; this.oy = 0; this.fitted = false;
      this.draft = null; this.drag = null; this.pan = null; this.hover = null;
      new ResizeObserver(() => this.resize()).observe(canvas);
      this.#bind();
    }

    // ── data ──
    setView(view) {
      const sameArmy = this.view && view && this.view.army === view.army;
      this.view = view;
      if (!sameArmy) { this.fitted = false; this.userMoved = false; this.selected = null; this.draft = null; }
      if (this.selected != null && !view?.markers.some((m) => m.id === this.selected)) this.select(null);
      this.resize();
    }
    setMap(doc) { this.map = doc; this.#placeImage(); this.draw(); }
    setImage(img, bounds) { this.image = img; this.bounds = bounds; this.#placeImage(); this.draw(); }
    setTool(t) { this.tool = t; this.draft = null; this.canvas.style.cursor = t === 'select' ? 'default' : 'crosshair'; this.#hint(); this.draw(); }
    setSide(s) { this.side = s; }
    colour(faction) {
      const n = this.view?.nations.find((x) => x.id === faction) ?? this.map?.factions?.find((x) => x.id === faction);
      return n?.colour || n?.color || FALLBACK[Math.abs(faction) % FALLBACK.length];
    }
    piece(id) { return this.view?.markers.find((m) => m.id === id) ?? null; }
    select(id) { this.selected = id; this.onSelect?.(id == null ? null : this.piece(id)); this.draw(); }

    // Where the map picture lies on the table: its world bounds against the table's (the `game` bounds of /v1/map).
    #placeImage() {
      const size = this.view?.size ?? this.map?.size ?? 1000, g = this.map?.game, b = this.bounds;
      if (b && g) {
        const fx = (x) => ((x - g.minX) / (g.maxX - g.minX)) * size, fz = (z) => ((z - g.minZ) / (g.maxZ - g.minZ)) * size;
        this.imageRect = { x: fx(b.minX), y: fz(b.minZ), w: fx(b.maxX) - fx(b.minX), h: fz(b.maxZ) - fz(b.minZ) };
      } else this.imageRect = { x: 0, y: 0, w: size, h: size };
    }

    // ── geometry ──
    get size() { return this.view?.size ?? this.map?.size ?? 1000; }
    toScreen([x, y]) { return [x * this.scale + this.ox, y * this.scale + this.oy]; }
    toMap(sx, sy) { return [(sx - this.ox) / this.scale, (sy - this.oy) / this.scale]; }
    clampMap([x, y]) { const s = this.size; return [Math.min(s, Math.max(0, Math.round(x * 10) / 10)), Math.min(s, Math.max(0, Math.round(y * 10) / 10))]; }
    fit() { // the whole table
      const w = this.canvas.clientWidth, h = this.canvas.clientHeight, s = this.size;
      this.scale = Math.min(w, h) / s * 0.96; this.ox = (w - s * this.scale) / 2; this.oy = (h - s * this.scale) / 2; this.fitted = true;
    }
    home() { // around the army's tent: about 220 map units across
      const site = this.view && this.map?.sites?.find((x) => x.id === this.view.site);
      if (!site) return this.fit();
      const w = this.canvas.clientWidth, h = this.canvas.clientHeight;
      this.scale = Math.min(40, Math.min(w, h) / 220); this.ox = w / 2 - site.x * this.scale; this.oy = h / 2 - site.y * this.scale; this.fitted = true;
    }
    zoomAt(sx, sy, factor) {
      const next = Math.min(40, Math.max(0.2, this.scale * factor));
      const [mx, my] = this.toMap(sx, sy); this.scale = next; this.ox = sx - mx * this.scale; this.oy = sy - my * this.scale;
    }
    resize() {
      const dpr = window.devicePixelRatio || 1, w = this.canvas.clientWidth, h = this.canvas.clientHeight;
      if (!w || !h) return;
      if (this.canvas.width !== Math.round(w * dpr) || this.canvas.height !== Math.round(h * dpr)) { this.canvas.width = Math.round(w * dpr); this.canvas.height = Math.round(h * dpr); }
      if ((!this.fitted || !this.userMoved) && (this.view || this.map)) this.home(); // until the player pans or zooms, the tent stays in the middle
      this.draw();
    }

    hit(sx, sy) {
      const ms = [...(this.view?.markers ?? [])].reverse();
      for (const m of ms) if (m.at) { const [x, y] = this.toScreen(m.at); if (Math.hypot(sx - x, sy - y) < this.pieceSize() * 0.75) return m; }
      for (const m of ms) if (m.path && !AREA[m.kind]) { const pts = m.path.map((p) => this.toScreen(p)); for (let i = 1; i < pts.length; i++) if (segDist(sx, sy, pts[i - 1], pts[i]) < 7) return m; }
      for (const m of ms) if (m.path && AREA[m.kind] && inPoly(sx, sy, m.path.map((p) => this.toScreen(p)))) return m;
      return null;
    }
    pieceSize() { return Math.max(16, Math.min(34, 22 + 4 * Math.log2(this.scale / 2))); }

    // ── input ──
    #bind() {
      const c = this.canvas, pos = (e) => { const r = c.getBoundingClientRect(); return [e.clientX - r.left, e.clientY - r.top]; };
      c.addEventListener('contextmenu', (e) => e.preventDefault());
      c.addEventListener('wheel', (e) => { e.preventDefault(); this.userMoved = true; const [x, y] = pos(e); this.zoomAt(x, y, Math.exp(-e.deltaY * 0.0015)); this.draw(); }, { passive: false });
      c.addEventListener('mousedown', (e) => {
        const [x, y] = pos(e);
        if (e.button === 1 || e.button === 2 || (e.button === 0 && this.spaceDown)) { this.pan = { x, y, ox: this.ox, oy: this.oy }; this.userMoved = true; c.style.cursor = 'grabbing'; return; }
        if (e.button !== 0 || !this.view) return;
        if (this.tool === 'select') {
          const m = this.hit(x, y); this.select(m?.id ?? null);
          if (m?.mine) this.drag = { id: m.id, start: this.toMap(x, y), moved: false, orig: m.at ? [...m.at] : m.path.map((p) => [...p]) };
          return;
        }
        const p = this.clampMap(this.toMap(x, y));
        if (POINT[this.tool]) { this.onEdit({ op: 'add', kind: this.tool, side: this.side, at: p, label: '' }); return; }
        if (!this.draft) this.draft = { kind: this.tool, path: [p] };
        else if (e.detail >= 2) this.#finishDraft();
        else if (this.draft.path.length < 48) this.draft.path.push(p);
        this.#hint(); this.draw();
      });
      window.addEventListener('mousemove', (e) => {
        const [x, y] = pos(e);
        if (this.pan) { this.ox = this.pan.ox + x - this.pan.x; this.oy = this.pan.oy + y - this.pan.y; this.draw(); return; }
        if (this.drag) {
          const m = this.piece(this.drag.id); if (!m) { this.drag = null; return; }
          const [mx, my] = this.toMap(x, y), dx = mx - this.drag.start[0], dy = my - this.drag.start[1];
          if (Math.abs(dx) * this.scale + Math.abs(dy) * this.scale > 3) this.drag.moved = true;
          if (m.at) m.at = this.clampMap([this.drag.orig[0] + dx, this.drag.orig[1] + dy]);
          else m.path = this.drag.orig.map(([px, py]) => this.clampMap([px + dx, py + dy]));
          this.draw(); return;
        }
        if (e.target === c) { this.hover = this.draft ? this.clampMap(this.toMap(x, y)) : null; if (this.draft) this.draw(); }
      });
      window.addEventListener('mouseup', () => {
        if (this.pan) { this.pan = null; this.canvas.style.cursor = this.tool === 'select' ? 'default' : 'crosshair'; }
        if (this.drag) {
          const d = this.drag, m = this.piece(d.id); this.drag = null;
          if (m && d.moved) this.onEdit(m.at ? { op: 'move', id: m.id, at: m.at } : { op: 'move', id: m.id, path: m.path });
        }
      });
      window.addEventListener('keydown', (e) => {
        if (e.target.tagName === 'INPUT' || !this.canvas.offsetParent) return;
        if (e.code === 'Space') this.spaceDown = true;
        if (e.key === 'Escape') { this.draft = null; this.#hint(); this.draw(); }
        if (e.key === 'Enter' && this.draft) this.#finishDraft();
        if ((e.key === 'Delete' || e.key === 'Backspace') && this.selected != null && this.piece(this.selected)?.mine) this.onEdit({ op: 'remove', id: this.selected });
      });
      window.addEventListener('keyup', (e) => { if (e.code === 'Space') this.spaceDown = false; });
    }
    #finishDraft() {
      const d = this.draft, min = AREA[d.kind] ? 3 : 2;
      const path = d.path.filter((p, i) => i === 0 || p[0] !== d.path[i - 1][0] || p[1] !== d.path[i - 1][1]);
      if (path.length < min) { this.#hint(`${NAMES[d.kind]} needs at least ${min} points`); return; }
      this.draft = null; this.onEdit({ op: 'add', kind: d.kind, side: this.side, path, label: '' }); this.#hint(); this.draw();
    }
    #hint(text) {
      if (text) return this.onHint?.(text);
      if (this.draft) return this.onHint?.(`${NAMES[this.draft.kind]}: ${this.draft.path.length} point(s). Click to add, double-click or Enter to finish, Esc to drop.`);
      if (this.tool === 'select') return this.onHint?.('Drag your own pieces to move them. Right-drag or Space-drag to pan, wheel to zoom.');
      return this.onHint?.(POINT[this.tool] ? `Click to set down a ${NAMES[this.tool].toLowerCase()}.` : `Click to begin the ${NAMES[this.tool].toLowerCase()}.`);
    }

    // ── drawing ──
    draw() {
      const ctx = this.ctx, dpr = window.devicePixelRatio || 1, W = this.canvas.width / dpr, H = this.canvas.height / dpr;
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.fillStyle = '#2a1c14'; ctx.fillRect(0, 0, W, H);
      const s = this.size, [x0, y0] = this.toScreen([0, 0]), side = s * this.scale;
      // the table cloth: old paper
      const g = ctx.createRadialGradient(x0 + side / 2, y0 + side / 2, side * 0.1, x0 + side / 2, y0 + side / 2, side * 0.75);
      g.addColorStop(0, '#efe2c4'); g.addColorStop(1, '#cdb68a');
      ctx.fillStyle = g; ctx.fillRect(x0, y0, side, side);
      if (this.image && this.imageRect) {
        const r = this.imageRect, [ix, iy] = this.toScreen([r.x, r.y]);
        ctx.save(); ctx.globalAlpha = 0.92; ctx.imageSmoothingQuality = 'high'; ctx.drawImage(this.image, ix, iy, r.w * this.scale, r.h * this.scale); ctx.restore();
        ctx.save(); ctx.globalCompositeOperation = 'multiply'; ctx.fillStyle = '#e7d3a6'; ctx.fillRect(x0, y0, side, side); ctx.restore(); // tinted like the table's paper
      } else this.#gridAndSites(ctx);
      ctx.strokeStyle = '#5a3d26'; ctx.lineWidth = 2; ctx.strokeRect(x0, y0, side, side);
      if (!this.view) return;
      const ms = this.view.markers;
      for (const m of ms) if (AREA[m.kind]) this.#area(ctx, m);
      for (const m of ms) if (m.path && !AREA[m.kind]) this.#line(ctx, m);
      for (const m of ms) if (m.at) this.#point(ctx, m);
      for (const m of ms) if (m.label) this.#label(ctx, m);
      if (this.draft) this.#draftShape(ctx);
    }

    #gridAndSites(ctx) {
      const s = this.size, step = s / 10;
      ctx.save(); ctx.strokeStyle = '#8a6a3a33'; ctx.lineWidth = 1;
      for (let i = 1; i < 10; i++) { const [a, b] = this.toScreen([i * step, 0]), [c, d] = this.toScreen([i * step, s]); ctx.beginPath(); ctx.moveTo(a, b); ctx.lineTo(c, d); ctx.stroke(); const [e, f] = this.toScreen([0, i * step]), [g, h] = this.toScreen([s, i * step]); ctx.beginPath(); ctx.moveTo(e, f); ctx.lineTo(g, h); ctx.stroke(); }
      for (const site of this.map?.sites ?? []) {
        const [x, y] = this.toScreen([site.x, site.y]), r = 2 + (site.tier ?? 1) * 1.3;
        ctx.fillStyle = site.owner != null ? this.colour(site.owner) : '#6e5a44'; ctx.globalAlpha = 0.55;
        ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.fill(); ctx.globalAlpha = 1;
        if (this.scale > 1.1 || (site.tier ?? 1) >= 3) { ctx.fillStyle = '#3b281bcc'; ctx.font = '600 12px "Cormorant Garamond", serif'; ctx.fillText(site.name, x + r + 3, y + 4); }
      }
      ctx.restore();
    }

    #style(m) { return { colour: this.colour(m.faction), enemy: m.side === 'enemy', sel: m.id === this.selected }; }

    #point(ctx, m) {
      const [x, y] = this.toScreen(m.at), r = this.pieceSize() / 2, { colour, enemy, sel } = this.#style(m);
      ctx.save();
      // base: a disc in the nation's colour (black edge for what is believed to be the enemy's)
      ctx.shadowColor = '#0008'; ctx.shadowBlur = 4; ctx.shadowOffsetY = 2;
      ctx.fillStyle = colour; ctx.beginPath(); ctx.ellipse(x, y + r * 0.55, r * 0.95, r * 0.42, 0, 0, Math.PI * 2); ctx.fill();
      ctx.shadowColor = 'transparent';
      ctx.lineWidth = enemy ? 2.5 : 1.2; ctx.strokeStyle = enemy ? '#111' : '#2a1d14'; ctx.stroke();
      if (sel) { ctx.strokeStyle = '#e5c977'; ctx.lineWidth = 2.5; ctx.beginPath(); ctx.ellipse(x, y + r * 0.55, r * 1.25, r * 0.6, 0, 0, Math.PI * 2); ctx.stroke(); }
      // the iron figure
      const iron = ctx.createLinearGradient(x - r, y - r, x + r, y + r); iron.addColorStop(0, '#8d8f94'); iron.addColorStop(0.5, '#4b4d52'); iron.addColorStop(1, '#2b2c30');
      ctx.fillStyle = iron; ctx.strokeStyle = '#151515'; ctx.lineWidth = 1;
      FIGURES[m.kind]?.(ctx, x, y, r);
      if (enemy) { ctx.fillStyle = '#b8321f'; ctx.font = `${Math.round(r * 0.9)}px "Ma Shan Zheng", serif`; ctx.fillText('敵', x + r * 0.7, y - r * 0.6); }
      ctx.restore();
    }

    #line(ctx, m) {
      const pts = m.path.map((p) => this.toScreen(p)), { colour, enemy, sel } = this.#style(m);
      ctx.save(); ctx.lineCap = 'round'; ctx.lineJoin = 'round';
      if (sel) { ctx.strokeStyle = '#e5c97799'; ctx.lineWidth = 12; poly(ctx, pts); ctx.stroke(); }
      if (m.kind === 'road') {
        ctx.strokeStyle = '#5a3d26'; ctx.lineWidth = 5; poly(ctx, pts); ctx.stroke();
        ctx.strokeStyle = colour; ctx.lineWidth = 2; ctx.setLineDash([7, 5]); poly(ctx, pts); ctx.stroke();
      } else if (m.kind === 'sealane') { // a dashed course over the water, with an arrow at its end
        ctx.strokeStyle = '#1f3f5c'; ctx.lineWidth = 4; poly(ctx, pts); ctx.stroke();
        ctx.strokeStyle = colour; ctx.lineWidth = 2; ctx.setLineDash([3, 6]); poly(ctx, pts); ctx.stroke(); ctx.setLineDash([]);
        const [a, b] = pts.slice(-2), ang = Math.atan2(b[1] - a[1], b[0] - a[0]);
        ctx.strokeStyle = '#1f3f5c'; ctx.lineWidth = 2.5; ctx.beginPath();
        ctx.moveTo(b[0] + Math.cos(ang + 2.6) * 11, b[1] + Math.sin(ang + 2.6) * 11); ctx.lineTo(b[0], b[1]);
        ctx.lineTo(b[0] + Math.cos(ang - 2.6) * 11, b[1] + Math.sin(ang - 2.6) * 11); ctx.stroke();
      } else if (m.kind === 'march') {
        ctx.strokeStyle = '#1a1a1a'; ctx.lineWidth = 6; if (enemy) ctx.setLineDash([10, 6]); poly(ctx, pts); ctx.stroke();
        ctx.strokeStyle = colour; ctx.lineWidth = 3.5; poly(ctx, pts); ctx.stroke(); ctx.setLineDash([]);
        const [a, b] = pts.slice(-2), ang = Math.atan2(b[1] - a[1], b[0] - a[0]);
        ctx.fillStyle = colour; ctx.strokeStyle = '#1a1a1a'; ctx.lineWidth = 1.5; ctx.beginPath();
        ctx.moveTo(b[0] + Math.cos(ang) * 6, b[1] + Math.sin(ang) * 6);
        ctx.lineTo(b[0] + Math.cos(ang + 2.5) * 14, b[1] + Math.sin(ang + 2.5) * 14);
        ctx.lineTo(b[0] + Math.cos(ang - 2.5) * 14, b[1] + Math.sin(ang - 2.5) * 14); ctx.closePath(); ctx.fill(); ctx.stroke();
      } else { // front: a hard line with teeth toward the enemy (to the left of the drawing direction)
        ctx.strokeStyle = '#1a1a1a'; ctx.lineWidth = 4; if (enemy) ctx.setLineDash([8, 5]); poly(ctx, pts); ctx.stroke(); ctx.setLineDash([]);
        ctx.fillStyle = colour; ctx.strokeStyle = '#1a1a1a'; ctx.lineWidth = 1;
        for (let i = 1; i < pts.length; i++) {
          const [a, b] = [pts[i - 1], pts[i]], len = Math.hypot(b[0] - a[0], b[1] - a[1]), n = Math.floor(len / 14);
          const ux = (b[0] - a[0]) / len, uy = (b[1] - a[1]) / len;
          for (let k = 0; k < n; k++) {
            const px = a[0] + ux * (k * 14 + 4), py = a[1] + uy * (k * 14 + 4);
            ctx.beginPath(); ctx.moveTo(px, py); ctx.lineTo(px + ux * 8, py + uy * 8); ctx.lineTo(px + ux * 4 + uy * 7, py + uy * 4 - ux * 7); ctx.closePath(); ctx.fill(); ctx.stroke();
          }
        }
      }
      ctx.restore();
    }

    #area(ctx, m) {
      const pts = m.path.map((p) => this.toScreen(p)), { colour, enemy, sel } = this.#style(m);
      ctx.save(); poly(ctx, pts); ctx.closePath();
      ctx.fillStyle = colour + '40'; ctx.fill();
      ctx.clip(); ctx.strokeStyle = colour + '88'; ctx.lineWidth = 1.5; // hatching
      const xs = pts.map((p) => p[0]), ys = pts.map((p) => p[1]), x0 = Math.min(...xs), x1 = Math.max(...xs), y0 = Math.min(...ys), y1 = Math.max(...ys);
      for (let k = x0 - (y1 - y0); k < x1; k += 9) { ctx.beginPath(); ctx.moveTo(k, y1); ctx.lineTo(k + (y1 - y0), y0); ctx.stroke(); }
      ctx.restore(); ctx.save();
      poly(ctx, pts); ctx.closePath(); ctx.strokeStyle = sel ? '#e5c977' : enemy ? '#111' : colour; ctx.lineWidth = sel ? 3 : 2; if (enemy) ctx.setLineDash([6, 4]); ctx.stroke();
      ctx.restore();
    }

    #label(ctx, m) {
      const at = m.at ?? centroid(m.path), [x, y] = this.toScreen(at), off = m.at ? this.pieceSize() * 0.95 : 0;
      ctx.save(); ctx.font = '600 13px "Cormorant Garamond", serif'; const w = ctx.measureText(m.label).width;
      ctx.fillStyle = '#f4ead3e6'; ctx.strokeStyle = '#8a6a3a'; ctx.lineWidth = 1;
      ctx.fillRect(x - w / 2 - 4, y + off, w + 8, 16); ctx.strokeRect(x - w / 2 - 4, y + off, w + 8, 16);
      ctx.fillStyle = '#2a1d14'; ctx.fillText(m.label, x - w / 2, y + off + 12); ctx.restore();
    }

    #draftShape(ctx) {
      const pts = [...this.draft.path, ...(this.hover ? [this.hover] : [])].map((p) => this.toScreen(p));
      ctx.save(); ctx.strokeStyle = '#b8321f'; ctx.lineWidth = 2; ctx.setLineDash([6, 4]); poly(ctx, pts); if (AREA[this.draft.kind]) ctx.closePath(); ctx.stroke();
      ctx.fillStyle = '#b8321f'; for (const [x, y] of pts) { ctx.beginPath(); ctx.arc(x, y, 3, 0, Math.PI * 2); ctx.fill(); }
      ctx.restore();
    }
  }

  // Small iron figures, drawn around (x, y) with half-size r. fillStyle/strokeStyle are set by the caller.
  const FIGURES = {
    squad(ctx, x, y, r) { // a soldier with a spear
      ctx.beginPath(); ctx.arc(x, y - r * 0.78, r * 0.22, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(x - r * 0.32, y + r * 0.45); ctx.lineTo(x - r * 0.2, y - r * 0.5); ctx.lineTo(x + r * 0.2, y - r * 0.5); ctx.lineTo(x + r * 0.32, y + r * 0.45); ctx.closePath(); ctx.fill(); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(x + r * 0.45, y + r * 0.5); ctx.lineTo(x + r * 0.45, y - r * 1.15); ctx.lineWidth = 1.6; ctx.strokeStyle = '#2b2c30'; ctx.stroke();
      ctx.beginPath(); ctx.moveTo(x + r * 0.45, y - r * 1.35); ctx.lineTo(x + r * 0.33, y - r * 1.08); ctx.lineTo(x + r * 0.57, y - r * 1.08); ctx.closePath(); ctx.fillStyle = '#9a9ca1'; ctx.fill();
    },
    vehicle(ctx, x, y, r) {
      ctx.beginPath(); ctx.rect(x - r * 0.75, y - r * 0.45, r * 1.5, r * 0.6); ctx.fill(); ctx.stroke();
      for (const dx of [-0.45, 0.45]) { ctx.beginPath(); ctx.arc(x + dx * r, y + r * 0.25, r * 0.26, 0, Math.PI * 2); ctx.fill(); ctx.stroke(); }
    },
    ship(ctx, x, y, r) { // a junk: a hull and a battened sail
      ctx.beginPath(); ctx.moveTo(x - r * 0.9, y + r * 0.15); ctx.lineTo(x + r * 0.9, y + r * 0.15); ctx.lineTo(x + r * 0.6, y + r * 0.5); ctx.lineTo(x - r * 0.6, y + r * 0.5); ctx.closePath(); ctx.fill(); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(x - r * 0.05, y + r * 0.1); ctx.lineTo(x - r * 0.05, y - r * 0.95); ctx.lineTo(x + r * 0.55, y - r * 0.7); ctx.lineTo(x + r * 0.5, y - r * 0.05); ctx.closePath(); ctx.fill(); ctx.stroke();
      ctx.strokeStyle = '#1a1a1a'; ctx.lineWidth = 0.8; for (const k of [-0.7, -0.45, -0.2]) { ctx.beginPath(); ctx.moveTo(x - r * 0.05, y + k * r); ctx.lineTo(x + r * 0.53, y + (k + 0.08) * r); ctx.stroke(); }
    },
    camp(ctx, x, y, r) {
      ctx.beginPath(); ctx.moveTo(x - r * 0.8, y + r * 0.4); ctx.lineTo(x, y - r * 0.85); ctx.lineTo(x + r * 0.8, y + r * 0.4); ctx.closePath(); ctx.fill(); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(x, y + r * 0.4); ctx.lineTo(x - r * 0.18, y - r * 0.1); ctx.lineTo(x + r * 0.18, y - r * 0.1); ctx.closePath(); ctx.fillStyle = '#1a1a1a'; ctx.fill();
    },
    fort(ctx, x, y, r) {
      const w = r * 0.8; ctx.beginPath(); ctx.moveTo(x - w, y + r * 0.4); ctx.lineTo(x - w, y - r * 0.7);
      for (let i = 0; i < 4; i++) { const a = x - w + (i * 2 * w) / 4, b = a + w / 4; ctx.lineTo(a, y - r * 0.7); ctx.lineTo(a, y - r * 0.9); ctx.lineTo(b + w / 4, y - r * 0.9); ctx.lineTo(b + w / 4, y - r * 0.7); }
      ctx.lineTo(x + w, y - r * 0.7); ctx.lineTo(x + w, y + r * 0.4); ctx.closePath(); ctx.fill(); ctx.stroke();
    },
    city(ctx, x, y, r) { // a two-roofed tower
      ctx.beginPath(); ctx.rect(x - r * 0.35, y - r * 0.3, r * 0.7, r * 0.7); ctx.fill(); ctx.stroke();
      for (const [cy, w] of [[-0.3, 0.75], [-0.75, 0.55]]) { ctx.beginPath(); ctx.moveTo(x - r * w, y + cy * r); ctx.quadraticCurveTo(x, y + (cy - 0.35) * r, x + r * w, y + cy * r); ctx.lineTo(x, y + (cy - 0.4) * r); ctx.closePath(); ctx.fill(); ctx.stroke(); }
    },
    bridge(ctx, x, y, r) {
      ctx.beginPath(); ctx.moveTo(x - r * 0.9, y + r * 0.35); ctx.quadraticCurveTo(x, y - r * 0.75, x + r * 0.9, y + r * 0.35); ctx.lineTo(x + r * 0.9, y + r * 0.1); ctx.quadraticCurveTo(x, y - r, x - r * 0.9, y + r * 0.1); ctx.closePath(); ctx.fill(); ctx.stroke();
    },
  };

  function poly(ctx, pts) { ctx.beginPath(); pts.forEach(([x, y], i) => (i ? ctx.lineTo(x, y) : ctx.moveTo(x, y))); }
  function centroid(path) { const n = path.length; return [path.reduce((s, p) => s + p[0], 0) / n, path.reduce((s, p) => s + p[1], 0) / n]; }
  function segDist(px, py, a, b) {
    const dx = b[0] - a[0], dy = b[1] - a[1], l = dx * dx + dy * dy; let t = l ? ((px - a[0]) * dx + (py - a[1]) * dy) / l : 0; t = Math.max(0, Math.min(1, t));
    return Math.hypot(px - a[0] - t * dx, py - a[1] - t * dy);
  }
  function inPoly(x, y, pts) { let inside = false; for (let i = 0, j = pts.length - 1; i < pts.length; j = i++) { const [xi, yi] = pts[i], [xj, yj] = pts[j]; if ((yi > y) !== (yj > y) && x < ((xj - xi) * (y - yi)) / (yj - yi) + xi) inside = !inside; } return inside; }

  window.WarTable = WarTable; window.WarTable.NAMES = NAMES; window.WarTable.HAN = HAN;
})();
