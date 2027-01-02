/**
 * Live Map API - Kenshi Factions & Empires
 */

const FACTIONS = [
  {
    "id": "holy_nation",
    "name": "The Holy Nation",
    "color": "#E8D8A0",
    "leader": "Holy Lord Phoenix",
    "territory_control": 28,
    "cities": 3,
    "military_strength": 450,
    "allies": [],
    "enemies": [
      "Shek Kingdom",
      "United Cities",
      "Flotsam Ninjas",
      "Anti-Slavers"
    ],
    "status": "expansionist",
    "morale": 80,
    "treasury": 15000
  },
  {
    "id": "united_cities",
    "name": "United Cities",
    "color": "#C8503C",
    "leader": "Emperor Tengu",
    "territory_control": 34,
    "cities": 5,
    "military_strength": 520,
    "allies": [],
    "enemies": [
      "Anti-Slavers",
      "The Holy Nation"
    ],
    "status": "dominant",
    "morale": 65,
    "treasury": 40000
  },
  {
    "id": "shek_kingdom",
    "name": "Shek Kingdom",
    "color": "#7B6BB0",
    "leader": "Esata the Stone Golem",
    "territory_control": 18,
    "cities": 2,
    "military_strength": 380,
    "allies": [],
    "enemies": [
      "The Holy Nation"
    ],
    "status": "stable",
    "morale": 85,
    "treasury": 6000
  },
  {
    "id": "western_hive",
    "name": "Western Hive",
    "color": "#6FA85A",
    "leader": "Hive Queen",
    "territory_control": 9,
    "cities": 1,
    "military_strength": 160,
    "allies": [],
    "enemies": [],
    "status": "isolated",
    "morale": 70,
    "treasury": 3000
  },
  {
    "id": "flotsam_ninjas",
    "name": "Flotsam Ninjas",
    "color": "#4F9DB5",
    "leader": "Moll",
    "territory_control": 6,
    "cities": 1,
    "military_strength": 110,
    "allies": [
      "Anti-Slavers"
    ],
    "enemies": [
      "The Holy Nation"
    ],
    "status": "resisting",
    "morale": 75,
    "treasury": 1200
  },
  {
    "id": "anti_slavers",
    "name": "Anti-Slavers",
    "color": "#E08A2C",
    "leader": "Tinfist",
    "territory_control": 5,
    "cities": 1,
    "military_strength": 140,
    "allies": [
      "Flotsam Ninjas"
    ],
    "enemies": [
      "United Cities",
      "The Holy Nation"
    ],
    "status": "resisting",
    "morale": 90,
    "treasury": 2500
  }
];

// Datos de muestra hasta que el mod exporte el estado real de la partida
const EVENTS = [
  { id: 'evt_001', title: 'Holy Nation vs Shek Kingdom', description: 'Choque fronterizo al norte', location: 'Border Zone', impact: 'Mayor', type: 'battle' },
  { id: 'evt_002', title: 'Incursión de Anti-Slavers', description: 'Ataque a una caravana de United Cities', location: 'Great Desert', impact: 'Menor', type: 'battle' }
];

const STRATEGIC_URL = process.env.STRATEGIC_URL || 'http://127.0.0.1:4040';

async function getJson(path) {
  const res = await fetch(STRATEGIC_URL + path, { signal: AbortSignal.timeout(4000) });
  if (!res.ok) throw new Error(`${path}: ${res.status}`);
  return res.json();
}

// Paleta de colores bien distintos entre si (adaptada de la paleta de 20 colores de Trubetskoy)
const PALETTE = ['#20b2aa', '#3cb44b', '#ffe119', '#4363d8', '#f58231', '#911eb4', '#46f0f0', '#f032e6', '#bcf60c',
  '#008080', '#9a6324', '#6a5acd', '#808000', '#00bfff', '#ff7f50', '#da70d6', '#7fffd4', '#a0522d', '#6b8e23', '#c71585'];

/** Un color por facción, estable mientras viva: el preferido es id % 20 y, si ya está cogido, el siguiente libre */
function assignColors(ids) {
  const taken = new Set(), out = new Map();
  for (const id of [...ids].sort((a, b) => a - b)) {
    let i = id % PALETTE.length;
    for (let k = 0; k < PALETTE.length && taken.has(i); k++) i = (i + 1) % PALETTE.length;
    taken.add(i); out.set(id, PALETTE[i]);
    if (taken.size === PALETTE.length) taken.clear();
  }
  return out;
}

const IMPACT = { captured: 'Mayor', razed: 'Mayor', battle_end: 'Menor', war: 'Mayor', peace: 'Mayor', alliance: 'Menor' };
const SHOWN_EVENTS = new Set(Object.keys(IMPACT));

export class LiveMapAPI {
  constructor() {
    this.cache = { world: null, timestamp: null };
    this.cacheTime = 2000;
  }

  /** Estado real del servidor estratégico, con datos de muestra si no responde */
  async loadWorld() {
    if (this.cache.world && Date.now() - this.cache.timestamp < this.cacheTime) return this.cache.world;
    try {
      const [state, feed] = await Promise.all([getJson('/api/state'), getJson('/api/feed')]);
      this.cache = { world: this.adapt(state, feed), timestamp: Date.now() };
    } catch (err) {
      console.error('Strategic server unavailable, using sample data:', err.message);
      if (this.cache.world && !this.cache.world.sample) return this.cache.world; // último dato bueno
      return this.sampleWorld();
    }
    return this.cache.world;
  }

  adapt(state, feed) {
    const snap = state.snapshot;
    const byId = new Map(snap.factions.map(f => [f.id, f]));
    const siteName = new Map(snap.sites.map(x => [x.id, x.name]));
    const name = id => byId.get(id)?.name ?? `#${id}`;
    const totalSites = snap.sites.length || 1;
    const palette = assignColors(snap.factions.map(f => f.id));

    const enemies = new Map(), allies = new Map();
    const link = (m, a, b) => { if (!m.has(a)) m.set(a, []); m.get(a).push(name(b)); };
    for (const w of snap.wars) { link(enemies, w.a, w.b); link(enemies, w.b, w.a); }
    for (const [a, b] of snap.alliances) { link(allies, a, b); link(allies, b, a); }

    const factions = snap.factions
      .filter(f => f.sites > 0)
      .sort((a, b) => b.sites - a.sites)
      .map(f => ({
        id: f.id, name: f.name, color: palette.get(f.id), leader: `${f.title ?? ''} ${f.leader}`.trim(),
        territory_control: Math.round((f.sites / totalSites) * 100), cities: f.sites,
        military_strength: f.troops, morale: Math.round(f.cohesion), treasury: Math.round(f.treasury),
        allies: allies.get(f.id) ?? [], enemies: enemies.get(f.id) ?? [],
        status: enemies.has(f.id) ? 'at_war' : f.rank, rank: f.rank, kind: f.kind, online: !!f.online
      }));

    const events = feed.events.filter(e => SHOWN_EVENTS.has(e.type)).slice(-8).reverse().map(e => ({
      id: e.seq, title: e.text, type: e.type, impact: IMPACT[e.type],
      location: siteName.get(e.site) ?? '', description: `${siteName.get(e.site) ?? 'Mundo'} · tick ${e.tick}`
    }));

    return {
      name: 'Art of War - Kenshi',
      sample: false,
      season: snap.season,
      tick: snap.tick,
      online_players: snap.onlinePlayers,
      factions,
      events,
      summary: {
        total_factions: factions.length,
        active_wars: snap.wars.length,
        active_alliances: snap.alliances.length,
        total_cities: snap.sites.length
      },
      world: {
        sites: snap.sites.map(x => ({ id: x.id, name: x.name, x: x.x, y: x.y, owner: x.owner, tier: x.tier, neighbors: x.neighbors })),
        wars: snap.wars.map(w => [w.a, w.b]),
        alliances: snap.alliances
      }
    };
  }

  sampleWorld() {
    return {
      name: 'Kenshi Factions & Empires', sample: true, factions: FACTIONS, events: EVENTS,
      summary: {
        total_factions: FACTIONS.length, active_wars: 5, active_alliances: 1,
        total_cities: FACTIONS.reduce((n, f) => n + f.cities, 0)
      }
    };
  }

  async getRecentEvents(limit = 20) {
    return (await this.loadWorld()).events.slice(0, limit);
  }

  async getFactionsStatus() {
    return this.loadWorld();
  }

  async getMapData() {
    const w = await this.loadWorld();
    return {
      name: 'Kenshi Political Map', sample: w.sample,
      dominantFactions: w.factions.map(f => ({ faction: f.name, control: f.territory_control, color: f.color }))
    };
  }

  async generateMapReport() {
    const events = await this.getRecentEvents(5);
    const factions = await this.getFactionsStatus();
    const map = await this.getMapData();

    let report = `MAP: KENSHI FACTIONS & EMPIRES\n\n`;
    report += `Last Updated: ${new Date().toLocaleString()}\n\n`;

    report += `TERRITORIAL CONTROL\n`;
    for (const faction of map.dominantFactions) {
      const bar = this.generateBar(faction.control);
      report += `${faction.faction}: ${bar} ${faction.control}%\n`;
    }
    report += `\n`;

    report += `FACTION STATUS\n`;
    for (const faction of factions.factions) {
      report += `\n**${faction.name}** (${faction.status.toUpperCase()})\n`;
      report += `Leader: ${faction.leader}\n`;
      report += `Territory: ${faction.territory_control}% | Cities: ${faction.cities} | Military: ${faction.military_strength}\n`;
      report += `Morale: ${faction.morale}% | Treasury: ${faction.treasury}g\n`;
      if (faction.allies.length > 0) report += `Allies: ${faction.allies.join(', ')}\n`;
      if (faction.enemies.length > 0) report += `Enemies: ${faction.enemies.join(', ')}\n`;
    }

    report += `\n\nRECENT EVENTS\n`;
    for (const event of events) {
      report += `\n**${event.title}**\n`;
      report += `${event.description}\n`;
      report += `Location: ${event.location} | Impact: ${event.impact}\n`;
    }

    return report;
  }

  async getAPIData() {
    return {
      map: await this.getMapData(),
      factions: await this.getFactionsStatus(),
      events: await this.getRecentEvents(10),
      timestamp: new Date()
    };
  }

  generateBar(percentage) {
    const filled = Math.round((percentage / 100) * 10);
    const empty = 10 - filled;
    return 'X'.repeat(filled) + '-'.repeat(empty);
  }

  clearCache() {
    this.cache = { world: null, timestamp: null };
  }
}

export default LiveMapAPI;
