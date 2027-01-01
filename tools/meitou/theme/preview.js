'use strict';
// Pictures of the war window as the game's interface host lays it out, without the game: the Smoke project writes its controls, a browser paints them.
//   dotnet run --project tools/meitou/Smoke -p:MeitouLib=... -- preview DIR && node tools/meitou/theme/preview.js DIR [FONT.woff2] [name...]
// FONT stands for the game's own (Exo 2 SemiBold). Colours, places and pictures are the game's; how its painter smooths them is not.
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

const [dir, font, ...only] = process.argv.slice(2), ui = path.resolve(__dirname, '../../../src/ArtOfWar.Meitou/mod/ui');
const data = (file, type) => `data:${type};base64,${fs.readFileSync(file).toString('base64')}`;
const esc = (s) => String(s).replace(/[&<>"]/g, (c) => `&#${c.charCodeAt(0)};`);
const rgba = (v) => (v ? `rgba(${v.slice(0, 3).map((x) => Math.round(x * 255)).join()},${v[3]})` : 'transparent');

function draw(c, i) {
  const p = c.properties, [cx, cy, cw, ch] = c.clip ?? [c.x, c.y, c.w, c.h], box = `box-sizing:border-box;position:absolute;left:${cx}px;top:${cy}px;width:${cw}px;height:${ch}px;overflow:hidden;opacity:${p.Alpha ?? 1};`;
  if (p.ImageTexture) {
    const name = path.basename(p.ImageTexture, '.png'), at = `position:absolute;left:${c.x - cx}px;top:${c.y - cy}px;width:${c.w}px;height:${c.h}px;transform:rotate(${p.ImageAngle ?? 0}rad);`;
    if (p.ImageUv) { // one cell of a sheet, white where it is tinted: the tint is painted through it
      const [u, v, uw, vh] = p.ImageUv.split(' ').map(Number), cut = `${100 * u / (1 - uw)}% ${100 * v / (1 - vh)}%/${100 / uw}% ${100 / vh}%`, url = data(path.join(ui, `${name}.png`), 'image/png');
      return `<div style="${box}"><i style="${at}${p.Colour ? `background:${rgba(p.Colour.split(' ').map(Number))};-webkit-mask:url(${url}) ${cut}` : `background:url(${url}) ${cut}`}"></i></div>`;
    }
    if (!p.Colour) return `<div style="${box}"><i class="p-${name}" style="${at}background-size:100% 100%"></i></div>`;
    const colour = rgba(p.Colour.split(' ').map(Number)); // a tint multiplies
    return `<div style="${box}"><i class="p-${name} m-${name}" style="${at}background-size:100% 100%;background-color:${colour};background-blend-mode:multiply"></i></div>`;
  }
  const align = p.TextAlign ?? '', size = 13.9 * (c.TextScale ?? 1), edit = c.Type === 'EditBox';
  return `<div style="${box}background:${rgba(c.back)};color:${rgba(c.ink)};font-size:${size}px;line-height:1.25;white-space:nowrap;display:flex;${edit ? 'border:1px solid #6e5a44;padding-left:5px;' : ''}`
    + `justify-content:${/Right/.test(align) ? 'flex-end' : /^Center|HCenter/.test(align) ? 'center' : 'flex-start'};align-items:${edit || /^Center|VCenter/.test(align) ? 'center' : 'flex-start'}"><span>${esc(c.Caption)}</span></div>`;
}

(async () => {
  const pictures = fs.readdirSync(ui).filter((f) => f.endsWith('.png')).map((f) => { const u = data(path.join(ui, f), 'image/png'), n = f.slice(0, -4); return `.p-${n}{background-image:url(${u})}.m-${n}{-webkit-mask:url(${u}) 0 0/100% 100%}`; }).join('\n');
  const css = `${pictures}@font-face{font-family:Game;src:url(${font ? data(font, 'font/woff2') : ''})}@font-face{font-family:Han;src:url(${data(path.join(ui, 'aow-han.ttf'), 'font/ttf')})}
    body{margin:0;background:linear-gradient(#8d9a9c,#7d6f58 55%,#5f523f);font-family:Game,Han,sans-serif;overflow:hidden}`;
  const browser = await chromium.launch();
  try {
    await Promise.all(fs.readdirSync(dir).filter((f) => f.endsWith('.json') && f !== 'ingame.json' && (!only.length || only.includes(f.slice(0, -5)))).map(async (f) => {
      const o = JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8')), page = await browser.newPage({ viewport: { width: o.width, height: o.height }, deviceScaleFactor: 2 });
      await page.setContent(`<style>${css}</style>${o.controls.map(draw).join('')}`);
      await page.evaluate(() => document.fonts.ready);
      await page.screenshot({ path: path.join(dir, f.replace(/json$/, 'png')) });
    }));
  } finally { await browser.close(); }
})();
