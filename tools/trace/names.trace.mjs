// Golden trace of strategic-server/src/names.js: a fixed script of calls per seed, so the C# side can replay it draw for draw.
import { load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { makeRng } = await load(spec, 'rng');
const { placeName, leaderName, factionName, compass, personName } = await load(spec, 'names');

export const TERRAINS = ['desert', 'plains', 'forest', 'hills', 'swamp', 'mountain', null, 'unknown'];
export const ARCHETYPES = ['warmonger', 'builder', 'opportunist', null];
export const FACTION_CALLS = [
  { archetype: 'warmonger', terrain: 'desert' }, { archetype: 'builder', terrain: 'forest' }, { archetype: 'opportunist', terrain: 'hills' },
  { archetype: 'warmonger' }, { origin: 'secession', parentName: 'Iron Hounds', terrain: 'swamp' },
  { origin: 'successor', parentName: 'Iron Hounds', direction: 'Northern' }, { origin: 'successor', parentName: 'Iron Hounds' },
  ...Array.from({ length: 14 }, () => ({ origin: 'band', leader: 'Ghast Redhand' })),
  { origin: 'band' }, { origin: 'band' }, { origin: 'band' }, { origin: 'secession', parentName: '', archetype: 'builder' },
];

const cases = [1, 2, 3, 17, 4242].map((seed) => {
  const r = makeRng(seed);
  const places = [];
  for (let i = 0; i < 3; i++) for (const t of TERRAINS) places.push(t === null ? placeName(r) : placeName(r, t));
  const leaders = ARCHETYPES.map((a) => leaderName(r, a ?? undefined));
  const people = Array.from({ length: 5 }, () => personName(r));
  const w = { rng: r, usedNames: new Set(['Free Dustwell']), nextFactionId: 3 };
  const factions = FACTION_CALLS.map((o) => factionName(w, o));
  return { seed, places, leaders, people, factions, used: [...w.usedNames], state: r.getState() };
});

const points = [[0, 0, 10, 0], [0, 0, -10, 0], [0, 0, 0, 10], [0, 0, 0, -10], [0, 0, 10, 10], [0, 0, -10, -3], [5, 5, 5, 5], [0, 0, 10, 4.9], [0, 0, 10, 5.1]];
const compasses = points.map(([fx, fy, tx, ty]) => compass({ x: fx, y: fy }, { x: tx, y: ty }));

save(out, { source: 'strategic-server/src/names.js', terrains: TERRAINS, archetypes: ARCHETYPES, factionCalls: FACTION_CALLS, cases, points, compasses });
