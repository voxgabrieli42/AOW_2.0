/**
 * Kenshi Visual Map Generator
 * Generates SVG map showing territorial control, factions, and boundaries
 */

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { Delaunay } from 'd3-delaunay';
import sharp from 'sharp';

export class KenshiVisualMap {
  constructor() {
    this.width = 1200;
    this.height = 900;
    this.padding = 50;

    this.factionColors = {
  "The Holy Nation": "#E8D8A0",
  "United Cities": "#C8503C",
  "Shek Kingdom": "#7B6BB0",
  "Western Hive": "#6FA85A",
  "Flotsam Ninjas": "#4F9DB5",
  "Anti-Slavers": "#E08A2C"
};

    this.territories = [
  {
    "id": "holy_nation",
    "name": "Okran's Pride",
    "faction": "The Holy Nation",
    "control": 28,
    "x": 330,
    "y": 330,
    "radius": 130,
    "cities": 3
  },
  {
    "id": "united_cities",
    "name": "Great Desert",
    "faction": "United Cities",
    "control": 34,
    "x": 830,
    "y": 500,
    "radius": 160,
    "cities": 5
  },
  {
    "id": "shek_kingdom",
    "name": "Stenn Desert",
    "faction": "Shek Kingdom",
    "control": 18,
    "x": 640,
    "y": 230,
    "radius": 110,
    "cities": 2
  },
  {
    "id": "western_hive",
    "name": "West",
    "faction": "Western Hive",
    "control": 9,
    "x": 150,
    "y": 560,
    "radius": 80,
    "cities": 1
  },
  {
    "id": "flotsam_ninjas",
    "name": "North-West",
    "faction": "Flotsam Ninjas",
    "control": 6,
    "x": 230,
    "y": 150,
    "radius": 70,
    "cities": 1
  },
  {
    "id": "anti_slavers",
    "name": "Spring",
    "faction": "Anti-Slavers",
    "control": 5,
    "x": 560,
    "y": 600,
    "radius": 70,
    "cities": 1
  }
];
  }

  /**
   * Generate complete SVG map
   */
  generateSVGMap(factionData = null) {
    if (factionData && factionData.world) return this.renderWorld(factionData);
    return this.renderSample(factionData);
  }

  /**
   * Carga el mapa base (assets/base-map.jpg|png) y deriva de él la máscara de tierra.
   * Devuelve null si no hay mapa base. El resultado se cachea hasta que cambie el archivo.
   */
  async prepareBase() {
    const dir = path.join(path.dirname(fileURLToPath(import.meta.url)), 'assets');
    const file = ['base-map.jpg', 'base-map.png'].map(n => path.join(dir, n)).find(f => fs.existsSync(f));
    if (!file) return (this._prep = null);
    const mtime = fs.statSync(file).mtimeMs;
    if (this._prep?.mtime === mtime) return this._prep;

    const S = 800;
    const baseBuf = await sharp(file).resize(S, S, { fit: 'fill' }).removeAlpha().png().toBuffer();
    const { data } = await sharp(baseBuf).raw().toBuffer({ resolveWithObject: true });
    const land = Buffer.alloc(S * S);
    for (let i = 0; i < S * S; i++) {                       // mar = el color plano del océano
      const r = data[i * 3], g = data[i * 3 + 1], b = data[i * 3 + 2];
      land[i] = (Math.abs(r - 0x6c) + Math.abs(g - 0x9f) + Math.abs(b - 0xb0) > 70 && r > b) ? 255 : 0;
    }
    const rawOpts = { raw: { width: S, height: S, channels: 1 } };
    const solid = await sharp(land, rawOpts).blur(5).threshold(110).png().toBuffer();   // cierra huecos pequeños
    const grey = img => img.extractChannel(0).raw().toBuffer();     // un solo canal, sin sorpresas al decodificar el PNG
    const inlandRaw = await grey(sharp(solid).blur(6).threshold(235));       // tierra a salvo de la costa
    const soft = await grey(sharp(solid).blur(1.2));
    const white = Buffer.alloc(S * S * 3, 255);
    const maskTile = await sharp(white, { raw: { width: S, height: S, channels: 3 } })
      .joinChannel(soft, rawOpts).png().toBuffer();
    const canvasMask = await sharp({ create: { width: this.width, height: this.height, channels: 4, background: { r: 0, g: 0, b: 0, alpha: 0 } } })
      .composite([{ input: maskTile, left: 30, top: 80 }]).png().toBuffer();

    const roadsFile = path.join(dir, 'roads-overlay.png');
    const roads = fs.existsSync(roadsFile)
      ? await sharp(roadsFile).resize(S, S, { fit: 'fill' }).png().toBuffer() : null;

    return (this._prep = { mtime, S, baseBuf, roads, inlandRaw, canvasMask });
  }

  /** Posición de cada sitio en el lienzo; con mapa base, los que caen en el mar se llevan a la tierra más cercana */
  sitePositions(sites, M, prep) {
    const pos = new Map();
    for (const x of sites) {
      let lx = 12 + (x.x / 1000) * (M.size - 24), ly = 12 + (x.y / 1000) * (M.size - 24);
      if (prep) {
        const S = prep.S, ok = (a, b) => a >= 0 && b >= 0 && a < S && b < S && prep.inlandRaw[Math.floor(b) * S + Math.floor(a)] > 0;
        if (!ok(lx, ly)) {
          const a0 = (x.id * 47) % 360;                       // el ángulo de partida reparte los sitios que se amontonan
          search: for (let r = 4; r <= 420; r += 4)
            for (let k = 0; k < 36; k++) {
              const ang = ((a0 + k * 10) * Math.PI) / 180, cx = lx + Math.cos(ang) * r, cy = ly + Math.sin(ang) * r;
              if (ok(cx, cy)) { lx = cx; ly = cy; break search; }
            }
        }
      }
      pos.set(x.id, [M.x + lx, M.y + ly]);
    }
    return pos;
  }

  /**
   * Mapa político: territorios por celdas de Voronoi, fronteras entre facciones y líneas de frente.
   * opts.layer: 'all' (un solo SVG) | 'fills' | 'lines' | 'top' (capas por separado, sobre un mapa base)
   */
  renderWorld(data, opts = {}) {
    const layer = opts.layer || 'all', prep = opts.prep || null;
    const want = l => layer === 'all' || layer === l;
    const esc = t => String(t).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
    const f = n => n.toFixed(1);
    const { sites, wars, alliances } = data.world;
    const W = this.width, H = this.height;
    const M = { x: 30, y: 80, size: 800 };
    const pos = this.sitePositions(sites, M, prep);
    const color = new Map(data.factions.map(fa => [fa.id, fa.color]));
    const col = id => color.get(id) || '#666666';
    const byId = new Map(sites.map(x => [x.id, x]));

    const centroid = new Map();
    for (const x of sites) {
      const [cx, cy] = pos.get(x.id), c = centroid.get(x.owner) || { x: 0, y: 0, n: 0 };
      c.x += cx; c.y += cy; c.n++; centroid.set(x.owner, c);
    }
    const mid = id => { const c = centroid.get(id); return c ? [c.x / c.n, c.y / c.n] : null; };

    const delaunay = Delaunay.from(sites, x => pos.get(x.id)[0], x => pos.get(x.id)[1]);
    const vor = delaunay.voronoi([M.x, M.y, M.x + M.size, M.y + M.size]);
    const key = (p, q) => {
      const a = `${p[0].toFixed(2)},${p[1].toFixed(2)}`, b = `${q[0].toFixed(2)},${q[1].toFixed(2)}`;
      return a < b ? `${a}|${b}` : `${b}|${a}`;
    };
    const edgesOf = [];
    const edges = i => {
      if (edgesOf[i]) return edgesOf[i];
      const m = new Map(), poly = vor.cellPolygon(i);
      if (poly) for (let k = 0; k < poly.length - 1; k++) m.set(key(poly[k], poly[k + 1]), [poly[k], poly[k + 1]]);
      return (edgesOf[i] = m);
    };
    const warSet = new Set(wars.flatMap(([a, b]) => [`${a}-${b}`, `${b}-${a}`]));
    const front = [];
    sites.forEach((x, i) => {
      for (const j of delaunay.neighbors(i)) {
        const y = sites[j];
        if (j <= i || x.owner === y.owner) continue;
        const ej = edges(j);
        for (const [k, seg] of edges(i)) if (ej.has(k)) front.push({ seg, war: warSet.has(`${x.owner}-${y.owner}`) });
      }
    });
    const line = (e, stroke, w) => `<line x1="${f(e.seg[0][0])}" y1="${f(e.seg[0][1])}" x2="${f(e.seg[1][0])}" y2="${f(e.seg[1][1])}" stroke="${stroke}" stroke-width="${w}"/>`;

    let svg = `<svg width="${W}" height="${H}" xmlns="http://www.w3.org/2000/svg" font-family="DejaVu Sans, sans-serif">\n`;
    if (layer === 'all') svg += `  <rect width="${W}" height="${H}" fill="#0d1117"/>\n  <rect x="${M.x}" y="${M.y}" width="${M.size}" height="${M.size}" fill="#141a22"/>\n`;

    if (want('fills')) {
      svg += `  <g stroke="none">`;
      sites.forEach((x, i) => {
        const poly = vor.cellPolygon(i);
        if (poly) svg += `<path d="M${poly.map(p => `${f(p[0])} ${f(p[1])}`).join('L')}Z" fill="${col(x.owner)}" fill-opacity="${prep ? 0.46 : 0.5}"/>`;
      });
      svg += `</g>\n`;
    }

    if (want('lines')) {
      if (!prep) {   // sin mapa base se dibujan los enlaces de la simulación; con él ya hay caminos reales
        svg += `  <g stroke="#ffffff" stroke-opacity="0.22" stroke-width="0.8">`;
        for (const x of sites) for (const n of x.neighbors) {
          const o = byId.get(n);
          if (o && x.id < n) svg += `<line x1="${f(pos.get(x.id)[0])}" y1="${f(pos.get(x.id)[1])}" x2="${f(pos.get(o.id)[0])}" y2="${f(pos.get(o.id)[1])}"/>`;
        }
        svg += `</g>\n`;
      }
      svg += `  <g stroke-linecap="round">`;
      for (const e of front.filter(e => !e.war)) svg += line(e, '#fbfdff', 1.6);
      for (const e of front.filter(e => e.war)) svg += line(e, '#2a0606', 8);
      for (const e of front.filter(e => e.war)) svg += line(e, '#ff4d4f', 4);
      svg += `</g>\n`;
    }

    if (want('top')) {
      svg += `  <g stroke="#0d1117" stroke-width="1.2" fill="#ffffff">`;
      for (const x of sites) {
        const [cx, cy] = pos.get(x.id);
        svg += `<circle cx="${f(cx)}" cy="${f(cy)}" r="${(2.2 + (x.tier || 1) * 1.1).toFixed(1)}"/>`;
      }
      svg += `</g>\n  <rect x="${M.x}" y="${M.y}" width="${M.size}" height="${M.size}" fill="none" stroke="#2c3644" stroke-width="2"/>\n`;
      svg += `  <text x="${M.x}" y="42" font-size="28" font-weight="bold" fill="#ffffff">ART OF WAR - MAPA POLITICO EN VIVO</text>
  <text x="${M.x}" y="66" font-size="14" fill="#9aa7b8">Estacion: ${esc(data.season)}  |  Tick ${data.tick}  |  Jugadores en linea: ${data.online_players}</text>
  <g font-size="13" font-weight="bold" text-anchor="middle">`;
      for (const fa of data.factions.slice(0, 8)) {
        const p = mid(fa.id);
        if (!p) continue;
        const name = fa.name.length > 26 ? fa.name.slice(0, 25) + '...' : fa.name;   // los nombres largos no caben en el mapa
        const half = name.length * 3.9 + 4;                                           // medio ancho aproximado del texto
        const cx = Math.min(Math.max(p[0], M.x + half), M.x + M.size - half);         // el texto nunca sale del mapa
        for (const [dx, dy] of [[-1, 0], [1, 0], [0, -1], [0, 1], [-1, -1], [1, 1]])
          svg += `<text x="${f(cx + dx)}" y="${f(p[1] + dy)}" fill="#0d1117">${esc(name)}</text>`;
        svg += `<text x="${f(cx)}" y="${f(p[1])}" fill="#ffffff">${esc(name)}</text>`;
      }
      svg += `</g>\n`;

      const PX = M.x + M.size + 30;
      svg += `  <text x="${PX}" y="${M.y + 18}" font-size="16" font-weight="bold" fill="#ffffff">TERRITORIO (${sites.length} sitios)</text>\n`;
      let y = M.y + 46;
      for (const fa of data.factions.slice(0, 12)) {
        const bar = Math.round((fa.territory_control / Math.max(1, data.factions[0].territory_control)) * 250);
        svg += `  <rect x="${PX}" y="${y - 11}" width="12" height="12" fill="${fa.color}"/>
  <text x="${PX + 20}" y="${y}" font-size="12" fill="#e6edf3">${esc(fa.name.slice(0, 28))}</text>
  <rect x="${PX + 20}" y="${y + 4}" width="${bar}" height="4" fill="${fa.color}"/>
  <text x="${PX + 305}" y="${y}" font-size="12" fill="#9aa7b8" text-anchor="end">${fa.cities} (${fa.territory_control}%)</text>\n`;
        y += 30;
      }
      y += 8;
      svg += `  <text x="${PX}" y="${y}" font-size="16" font-weight="bold" fill="#ff4d4f">LINEAS DE FRENTE (${wars.length})</text>\n`;
      const nm = new Map(data.factions.map(fa => [fa.id, fa.name]));
      for (const [a, b] of wars.slice(0, 5)) {
        y += 20;
        svg += `  <text x="${PX}" y="${y}" font-size="12" fill="#e6edf3">${esc((nm.get(a) || '#' + a).slice(0, 34))}</text>\n`;
        y += 15;
        svg += `  <text x="${PX + 14}" y="${y}" font-size="12" fill="#ff4d4f">vs ${esc((nm.get(b) || '#' + b).slice(0, 30))}</text>\n`;
      }
      svg += `  <text x="${PX}" y="${H - 58}" font-size="11" fill="#6e7b8c">Linea roja gruesa: frente de guerra</text>
  <text x="${PX}" y="${H - 42}" font-size="11" fill="#6e7b8c">Linea blanca fina: frontera en paz</text>
  <text x="${PX}" y="${H - 26}" font-size="11" fill="#6e7b8c">${new Date().toISOString().slice(0, 19)}Z</text>\n`;
    }
    return svg + `</svg>`;
  }

  /** PNG final: con mapa base se compone por capas (base, territorios y frentes recortados a la tierra, y etiquetas) */
  async renderPng(data) {
    const prep = data.world ? await this.prepareBase() : null;
    const png = svg => sharp(Buffer.from(svg)).png().toBuffer();
    if (!prep) return png(this.generateSVGMap(data));
    const clip = async svg => sharp(await png(svg)).composite([{ input: prep.canvasMask, blend: 'dest-in' }]).png().toBuffer();
    const [fills, lines, top] = await Promise.all([
      clip(this.renderWorld(data, { layer: 'fills', prep })),
      clip(this.renderWorld(data, { layer: 'lines', prep })),
      png(this.renderWorld(data, { layer: 'top', prep }))
    ]);
    return sharp({ create: { width: this.width, height: this.height, channels: 4, background: '#0d1117' } })
      .composite([{ input: prep.baseBuf, left: 30, top: 80 }, { input: fills },
        ...(prep.roads ? [{ input: prep.roads, left: 30, top: 80 }] : []), { input: lines }, { input: top }])
      .png().toBuffer();
  }

  renderSample(factionData = null) {
    const territories = factionData ? this.updateTerritories(factionData) : this.territories;

    let svg = `<?xml version="1.0" encoding="UTF-8"?>
<svg width="${this.width}" height="${this.height}" xmlns="http://www.w3.org/2000/svg">
  <!-- Background -->
  <defs>
    <linearGradient id="bgGradient" x1="0%" y1="0%" x2="100%" y2="100%">
      <stop offset="0%" style="stop-color:#1a1a2e;stop-opacity:1" />
      <stop offset="100%" style="stop-color:#16213e;stop-opacity:1" />
    </linearGradient>

    <radialGradient id="terrGradient" cx="50%" cy="50%" r="50%">
      <stop offset="0%" style="stop-opacity:0.8" />
      <stop offset="100%" style="stop-opacity:0.4" />
    </radialGradient>
  </defs>

  <rect width="${this.width}" height="${this.height}" fill="url(#bgGradient)"/>

  <!-- Title -->
  <text x="${this.width/2}" y="40" font-size="32" font-weight="bold" fill="#FFFFFF" text-anchor="middle">
    KENSHI POLITICAL MAP
  </text>

  <!-- Timestamp -->
  <text x="${this.width/2}" y="65" font-size="14" fill="#CCCCCC" text-anchor="middle">
    Last Updated: ${new Date().toLocaleString()}
  </text>

  <!-- Territory Boundaries (borders) -->
  <g id="borders" stroke="#444444" stroke-width="2" fill="none">`;

    // Draw territory borders
    for (const territory of territories) {
      svg += `
    <!-- Border: ${territory.name} -->
    <circle cx="${territory.x}" cy="${territory.y}" r="${territory.radius}"
            stroke="#666666" stroke-width="1" fill="none" opacity="0.5"/>`;
    }

    svg += `
  </g>

  <!-- Territories (filled regions) -->
  <g id="territories">`;

    // Draw filled territories
    for (const territory of territories) {
      const color = this.factionColors[territory.faction] || '#FFFFFF';
      const opacity = 0.4 + (territory.control / 100) * 0.4; // Opacity based on control

      svg += `
    <!-- Territory: ${territory.name} (${territory.faction}) -->
    <circle cx="${territory.x}" cy="${territory.y}" r="${territory.radius}"
            fill="${color}" opacity="${opacity}" stroke="${color}" stroke-width="2"/>

    <!-- Territory Label -->
    <text x="${territory.x}" y="${territory.y - 30}" font-size="14" font-weight="bold"
          fill="#FFFFFF" text-anchor="middle">${territory.name}</text>

    <!-- Faction Name -->
    <text x="${territory.x}" y="${territory.y}" font-size="12" fill="#FFFFFF" text-anchor="middle">
      ${territory.faction}
    </text>

    <!-- Control Percentage -->
    <text x="${territory.x}" y="${territory.y + 25}" font-size="11" fill="#CCCCCC" text-anchor="middle">
      ${territory.control}% Control
    </text>

    <!-- Cities Count -->
    <text x="${territory.x}" y="${territory.y + 45}" font-size="10" fill="#AAAAAA" text-anchor="middle">
      ${territory.cities} Cities
    </text>`;
    }

    svg += `
  </g>

  <!-- Legend -->
  <g id="legend" font-size="12">
    <rect x="20" y="${this.height - 200}" width="220" height="180" fill="#000000" opacity="0.7" stroke="#CCCCCC" stroke-width="1"/>

    <text x="30" y="${this.height - 180}" font-size="14" font-weight="bold" fill="#FFFFFF">
      LEGEND
    </text>`;

    let yOffset = this.height - 155;
    for (const [faction, color] of Object.entries(this.factionColors)) {
      svg += `
    <circle cx="35" cy="${yOffset - 2}" r="6" fill="${color}"/>
    <text x="50" y="${yOffset + 3}" fill="#FFFFFF">${faction}</text>`;
      yOffset += 25;
    }

    svg += `
  </g>

  <text x="${this.width - 20}" y="${this.height - 20}" font-size="16" fill="#FFFF00" text-anchor="end">Mapa esquemático - datos de muestra</text>

</svg>`;

    return svg;
  }

  /**
   * Update territories with fresh faction data
   */
  updateTerritories(factionData) {
    if (!factionData.factions) return this.territories;

    return this.territories.map(territory => {
      const factionInfo = factionData.factions.find(f => f.name === territory.faction);
      if (factionInfo) {
        return {
          ...territory,
          control: factionInfo.territory_control,
          cities: factionInfo.cities
        };
      }
      return territory;
    });
  }

  /**
   * Generate static PNG/image URL for Discord embedding
   * Returns SVG data URI
   */
  getSVGDataURI(factionData = null) {
    const svg = this.generateSVGMap(factionData);
    const encoded = Buffer.from(svg).toString('base64');
    return `data:image/svg+xml;base64,${encoded}`;
  }

  generateASCIIMap() {
    return this.territories.map(t => `${t.faction}: ${t.control}% (${t.name})`).join('\n');
  }
}

export default KenshiVisualMap;
