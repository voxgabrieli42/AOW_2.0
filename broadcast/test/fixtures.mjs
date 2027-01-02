// A small war, shaped like the map API's /v1/map: every field the real document carries for the things used here.
const DEAD = { cut: 0, blunt: 0, arrow: 0, fire: 0, fall: 0, fright: 0, executed: 0, wounds: 0 };

export const site = (id, x, y, owner = null, more = {}) => ({ id, name: `Place${id}`, x, y, owner, tier: 3, terrain: 'plain', garrison: 50, region: 0, ...more });
export const army = (id, faction, x, y, more = {}) => ({ kind: 'army', id, faction, x, y, site: 0, target: 0, mission: 'idle', unit: 'battalion', troops: 100, morale: 80, general: null, ...more });
export const side = (faction, name, attacker, troops) => ({ faction, name, attacker, leader: null, armies: 1, troops, dead: { ...DEAD }, wounded: 0, panics: 0, punished: 0, cried: false });
export const battle = (id, siteId, stage, more = {}) => ({
  id, site: siteId, name: `Battle of Place${siteId}`, start: 100, days: 1, stage, until: null,
  sides: [side(1, 'Reds', true, 300), side(2, 'Blues', false, 200)], duel: null, result: null, fallen: [], notes: [], ...more,
});
export const world = (more = {}) => ({
  v: 1, day: 100, season: 'spring', size: 1000, seq: 1, daysPerSecond: 0.1,
  game: { minX: -1, maxX: 1, minZ: -1, maxZ: 1 }, regions: [{ name: 'Heartland', slug: 'heartland' }],
  sites: [site(0, 100, 100, 1), site(1, 500, 500, 2), site(2, 900, 100, 2), site(3, 900, 900, 1)],
  factions: [
    { id: 1, name: 'Reds', colour: '#c0392b', score: 700, places: 2, troops: 900, fieldTroops: 300, wars: [2], allies: [] },
    { id: 2, name: 'Blues', colour: '#2e86c1', score: 500, places: 2, troops: 600, fieldTroops: 200, wars: [1], allies: [] },
  ],
  assets: [], battles: [], wars: [{ a: 1, b: 2, since: 90, civil: false }], alliances: [], events: [],
  playersOnline: 0, playersTotal: 0, ...more,
});
