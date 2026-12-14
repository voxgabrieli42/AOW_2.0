// Golden trace of strategic-server/src/ground.js: the whole table, in order, and groundOf for every terrain, an unknown one and none.
import { load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { GROUND, groundOf } = await load(spec, 'ground');

const name = (g) => Object.keys(GROUND).find((k) => GROUND[k] === g) ?? null;
const table = Object.entries(GROUND).map(([k, g]) => ({ name: k, ...g, mix: Object.entries(g.mix), lost: Object.entries(g.lost) }));
const terrains = ['plains', 'forest', 'hills', 'swamp', 'mountain', 'desert', 'tundra', '', null];
const of = terrains.map((t) => name(groundOf(t === null ? undefined : { terrain: t })));
of.push(name(groundOf(null)), name(groundOf({})));

save(out, { source: 'strategic-server/src/ground.js', table, terrains, of });
