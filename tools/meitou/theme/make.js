'use strict';
// Draws the pictures of the window inside the game (src/ArtOfWar.Meitou/mod/ui) in the desktop client's look: its colours, its fonts, its meander.
// Needs Playwright with Chromium and the desktop client's packages (npm ci in client/desktop). Run: node tools/meitou/theme/make.js [name...]
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

const root = path.resolve(__dirname, '../../..'), out = path.join(root, 'src/ArtOfWar.Meitou/mod/ui'), fonts = path.join(root, 'client/desktop/node_modules/@fontsource');
const face = (family, weight, dir, match) => fs.readdirSync(path.join(fonts, dir, 'files')).filter((f) => match.test(f)).map((f) => {
  const range = f.match(/-(\d+)-400-normal/) ? ranges[f] : null;
  return `@font-face{font-family:'${family}';font-weight:${weight};src:url(data:font/woff2;base64,${fs.readFileSync(path.join(fonts, dir, 'files', f)).toString('base64')})${range ? `;unicode-range:${range}` : ''}}`;
}).join('\n');
const ranges = {}; // which of the many files of the brush font holds which characters, from its own style sheet
for (const m of fs.readFileSync(path.join(fonts, 'ma-shan-zheng/400.css'), 'utf8').matchAll(/files\/([^)]+?\.woff2)[\s\S]*?unicode-range:\s*([^;]+);/g)) ranges[m[1]] = m[2];

const client = fs.readFileSync(path.join(root, 'client/desktop/renderer/style.css'), 'utf8');
const vars = client.slice(client.indexOf(':root {'), client.indexOf('}\n', client.indexOf(':root {')) + 1); // the client's own colours, meander and grain

const slips = [['map', '沙盘', 'Map'], ['realm', '天下', 'Realm'], ['command', '军令', 'Command'], ['court', '大殿', 'Court'], ['you', '将', 'You']];
const seal = 'background:var(--cinnabar);border-radius:4px;display:grid;place-items:center;align-content:center;color:#f6e7cf;font-family:var(--han);box-shadow:inset 0 0 0 2px #f2d9b8,inset 0 0 0 3px var(--cinnabar)';
const slip = (on) => on ? 'background:linear-gradient(90deg,var(--red-deep) 0 4%,var(--cinnabar) 4% 50%,#a82c1a 50% 96%,var(--red-deep) 96%);color:#f6e7cf'
  : 'background:linear-gradient(90deg,#6b4f2c 0 4%,#8c6a3e 4% 50%,#7a5a33 50% 96%,#5c4325 96%);color:#23170f;filter:brightness(.88)';
const svg = (w, h, body) => `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}" style="display:block">${body}</svg>`;

// the characters of the nations' banners, in the order BannerFace.Glyphs has them
const source = fs.readFileSync(path.join(root, 'src/ArtOfWar.Core/Hosting/Desk/BannerFace.cs'), 'utf8');
const across = Number(source.match(/Across = (\d+)/)[1]), han = [...source.matchAll(/", '(.)'\)/gu)].map((m) => m[1]), cell = 40;
if (han.length > across * across) throw new Error('more characters than the picture holds');
const sheet = han.map((c, i) => `<span style="position:absolute;left:${i % across * cell}px;top:${Math.floor(i / across) * cell}px;width:${cell}px;font:34px/${cell}px var(--han);text-align:center;color:#fff">${c}</span>`).join('');

// name, width, height, picture, how many pixels to each of its own
const all = [
  ['title', 250, 34, `<div style="height:34px;display:flex;align-items:center;font:700 24px var(--serif);letter-spacing:.18em;text-transform:uppercase;color:var(--gold-2);text-shadow:0 1px 0 #000;white-space:nowrap">Art of War</div>`, 2],
  ['seal', 36, 36, `<div style="width:36px;height:36px;${seal};font-size:16px;line-height:14px"><span>兵</span><span>法</span></div>`, 2],
  ['meander', 240, 10, '<div style="width:240px;height:10px;background:var(--meander) repeat-x"></div>', 2],
  ['bar', 16, 56, '<div style="width:16px;height:56px;background:linear-gradient(#24170f,#140d09)"></div>', 1],
  ['paper', 960, 600, '<div style="width:960px;height:600px;background:var(--paper) var(--grain);box-shadow:inset 0 0 120px #6e4a2244"></div>', 1],
  // white, for the game to colour
  ['edge', 8, 32, '<div style="width:8px;height:32px;background:linear-gradient(#fffffff2 0 3px,#ffffff66 3px,#ffffff00)"></div>', 2],
  ['line', 8, 8, '<div style="width:8px;height:8px;background:linear-gradient(#fff0,#fff 25% 75%,#fff0)"></div>', 2],
  ['disc', 32, 32, svg(32, 32, '<circle cx="16" cy="16" r="13.5" fill="#fff" stroke="#15100c" stroke-width="3"/>'), 2],
  ['ring', 48, 48, svg(48, 48, '<circle cx="24" cy="24" r="20.5" fill="none" stroke="#fff" stroke-width="4"/>'), 2],
  ['flag', 36, 32, svg(36, 32, '<path d="M4 1v30" stroke="#15100c" stroke-width="3" stroke-linecap="round"/><path d="M5.5 3H34l-5 7.5 5 7.500H5.500z" fill="#fff" stroke="#15100c" stroke-width="2" stroke-linejoin="round"/>'), 2],
  ['stone', 32, 32, '<div style="width:32px;height:32px;border-radius:5px;background:#fff;box-shadow:inset 0 0 0 2px #15100ccc"></div>', 2],
  ['banner', 40, 52, svg(40, 52, '<path d="M1 1H39V50.4L20 43L1 50.4Z" fill="#fff" stroke="#15100c" stroke-width="1.5" stroke-linejoin="round"/>'), 2],
  ['plain', 8, 8, '<div style="width:8px;height:8px;background:#fff"></div>', 1],
  ['banner-han', cell * across, cell * across, `<div style="position:relative;width:${cell * across}px;height:${cell * across}px">${sheet}</div>`, 2],
  ['gaps', 400, 4, svg(400, 4, Array.from({ length: 39 }, (_, i) => `<path d="M${(i + 1) * 10} 0v4" stroke="#fff" stroke-width="2"/>`).join('')), 2],
  ['battle', 36, 36, `<div style="width:36px;height:36px;border-radius:50%;background:var(--vermilion);box-shadow:inset 0 0 0 2px #15100c,inset 0 0 0 4px var(--gold-2);color:#fff3dc;font:24px/36px var(--han);text-align:center">战</div>`, 2],
  ['capital', 20, 20, svg(20, 20, '<path d="M10 1l2.600 6 6.400.5-4.900 4.200 1.500 6.300L10 14.600 4.400 18l1.500-6.300L1 7.500 7.400 7z" fill="#e5c977" stroke="#15100c" stroke-width="1.200"/>'), 2],
];
for (const [id, han, en] of slips) for (const on of [false, true]) {
  all.push([`slip-${id}${on ? '-on' : ''}`, 92, 72, `<div style="width:92px;height:72px;border-radius:3px;box-shadow:inset 0 0 0 1px #0004;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:6px;${slip(on)}">`
    + `<span style="font:26px/1 var(--han)">${han}</span><span style="font:700 12px/1 var(--serif);letter-spacing:.12em;text-transform:uppercase">${en}</span></div>`, 2]);
}

// the fonts the page's words were really drawn with: one that lacks a character gives way to the computer's own without a word
const ours = /Ma Shan Zheng|Cormorant/;
async function usedFonts(page) {
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('DOM.enable'); await cdp.send('CSS.enable');
  const { root: top } = await cdp.send('DOM.getDocument'), { nodeIds } = await cdp.send('DOM.querySelectorAll', { nodeId: top.nodeId, selector: '#x *' });
  const names = new Set();
  for (const nodeId of nodeIds) for (const f of (await cdp.send('CSS.getPlatformFontsForNode', { nodeId })).fonts) names.add(f.familyName);
  await cdp.detach();
  return names;
}

(async () => {
  fs.mkdirSync(out, { recursive: true });
  const browser = await chromium.launch();
  try {
    for (const scale of [1, 2]) {
      const page = await browser.newPage({ deviceScaleFactor: scale });
      await page.setContent(`<style>${vars}\n${face('Ma Shan Zheng', 400, 'ma-shan-zheng', /-400-normal\.woff2$/)}\n${face('Cormorant Garamond', 700, 'cormorant-garamond', /-latin-700-normal\.woff2$/)}
        *{box-sizing:border-box}body{margin:0;background:transparent}#x{display:inline-block;vertical-align:top}</style><div id="x"></div>`);
      for (const [name, width, height, html, times] of all.filter((a) => a[4] === scale && (process.argv.length < 3 || process.argv.includes(a[0], 2)))) {
        await page.setViewportSize({ width, height });
        await page.evaluate(async (h) => { document.getElementById('x').innerHTML = h; document.body.offsetHeight; await document.fonts.ready; }, html);
        for (const f of await usedFonts(page)) if (!ours.test(f)) throw new Error(`${name}: a character our fonts do not have came out in ${f}`);
        await page.screenshot({ path: path.join(out, `${name}.png`), omitBackground: true, clip: { x: 0, y: 0, width, height } });
        console.log(name, width * times, height * times);
      }
      await page.close();
    }
  } finally { await browser.close(); }
})();
