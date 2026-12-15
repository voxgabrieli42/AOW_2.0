// Golden trace of strategic-server/src/banners.js: cleanBanner on presets, valid and broken banners, and values that are no banner at all.
import { load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { EMBLEMS, BANNERS, FOUNDING, cleanBanner } = await load(spec, 'banners');

const inputs = [
  'dawn', 'spears', 'nope', '', { preset: 'hive' }, { preset: 'Hive' }, { preset: 3 }, { preset: false }, { preset: null, field: '#112233', color: '#445566', emblem: 'sun' },
  { field: '#aabbcc', color: '#ddeeff', emblem: 'moon' }, { field: '#aabbcc', color: '#ddeeff', emblem: 'moon', stripe: '#a1b2c3' },
  { field: '#aabbcc', color: '#ddeeff', emblem: 'moon', stripe: '' }, { field: '#aabbcc', color: '#ddeeff', emblem: 'moon', stripe: null },
  { field: '#aabbcc', color: '#ddeeff', emblem: 'moon', stripe: 0 }, { field: '#aabbcc', color: '#ddeeff', emblem: 'moon', stripe: false },
  { field: '#aabbc', color: '#ddeeff', emblem: 'moon' }, { field: 'aabbcc', color: '#ddeeff', emblem: 'moon' }, { field: '#aabbcg', color: '#ddeeff', emblem: 'moon' },
  { field: '#aabbcc', color: '#ddeeff', emblem: 'Moon' }, { field: '#aabbcc', color: '#ddeeff', emblem: 7 }, { field: '#aabbcc', emblem: 'moon' },
  { field: '#aabbcc\n', color: '#ddeeff', emblem: 'moon' }, { field: ['#aabbcc'], color: '#ddeeff', emblem: 'moon' },
  { field: '#aabbcc', color: [['#ddeeff']], emblem: 'moon' }, { field: '#aabbcc', color: '#ddeeff', emblem: 'moon', stripe: ['#010203'] },
  { field: 123456, color: '#ddeeff', emblem: 'moon' }, null, 0, 1, true, false, [], ['dawn'], {},
];
const cases = inputs.map((input) => {
  try { return { input, output: cleanBanner(input) }; } catch (e) { return { input, throws: e.constructor.name }; }
});

save(out, { source: 'strategic-server/src/banners.js', emblems: EMBLEMS, banners: BANNERS, founding: FOUNDING, cases });
