// Golden trace of strategic-server/src/world.js generateWorld: every site's position, terrain, draws, name and links, and the final rng state.
import { bits, load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { generateWorld } = await load(spec, 'world');

const options = [{ seed: 1 }, { seed: 2 }, { seed: 3 }, { seed: 42 }, { seed: 2024 }, { seed: 5, sites: 40, size: 500 }, { seed: 9, sites: 200 }];
const cases = options.map((o) => {
  const w = generateWorld(o);
  return {
    options: o,
    sites: w.sites.map((s) => ({
      id: s.id, x: bits(s.x), y: bits(s.y), terrain: s.terrain, defense: s.defense, fertility: bits(s.fertility), ore: bits(s.ore),
      name: s.name, neighbors: s.neighbors,
    })),
    used: [...w.usedNames],
    state: w.rng.getState(),
  };
});

save(out, { source: 'strategic-server/src/world.js', cases });
