// Prepara assets/base-map.jpg y assets/land-mask.png a partir del paquete de capas de Kenshi.
// Uso: node tools/bake-base-map.cjs      (tarda ~1 min; lee imagenes de 16385x16385 en modo secuencial)
const sharp = require('sharp');
const fs = require('fs');
const path = require('path');
const A = path.join(__dirname, '..', 'assets');
const P = path.join(A, 'fullmap_all_layers_fullres_transparent');
const SIZE = 1600;
const big = f => sharp(f, { limitInputPixels: false, sequentialRead: true });

(async () => {
  const t0 = Date.now();
  // 1. Terreno completo: colores + relieve + sombras + agua
  const terrain = await big(path.join(P, 'fullmap_vanila_COMPOSED_(fixed-hmap_colors-shadows).png'))
    .resize(SIZE, SIZE, { kernel: 'lanczos3' }).flatten({ background: '#6c9fb0' }).png().toBuffer();
  console.log('terreno', ((Date.now() - t0) / 1000).toFixed(0) + 's');

  // 2. Bordes de las zonas de Kenshi, tenues
  const zones = await big(path.join(P, 'LAYERS', 'fullmap_vanila_LAYER-INFO_(zoneborders-azp).png'))
    .resize(SIZE, SIZE, { kernel: 'lanczos3' }).ensureAlpha(0.7).png().toBuffer();

  // 3. Caminos en vectores, con trazo ensanchado para que se vean a esta escala
  let svg = fs.readFileSync(path.join(P, 'VECTORS', 'fullmap-Roads-NO-BCKGRND.svg'), 'utf8');
  svg = svg.replace(/(width|height)="5780\.26mm"/g, `$1="${SIZE}"`)
    .replace(/\sstroke-opacity="[\d.]+"/g, '')
    .replace(/stroke-width="[\d.]+"/g, 'stroke-width="20" stroke-opacity="0.8"')
    .replace(/stroke="(black|#000000|#faff39)"/g, 'stroke="#24150a"');
  const roads = await sharp(Buffer.from(svg)).png().toBuffer();
  console.log('caminos', ((Date.now() - t0) / 1000).toFixed(0) + 's');

  await sharp(terrain).composite([{ input: zones }])
    .jpeg({ quality: 90, mozjpeg: true }).toFile(path.join(A, 'base-map.jpg'));
  fs.writeFileSync(path.join(A, 'roads-overlay.png'), roads);   // capa aparte: se dibuja sobre los territorios

  // 4. Mascara de tierra (256x256): mar = color plano del oceano
  const { data, info } = await sharp(terrain).resize(256, 256).raw().toBuffer({ resolveWithObject: true });
  const mask = Buffer.alloc(256 * 256);
  for (let i = 0; i < 256 * 256; i++) {
    const [r, g, b] = [data[i * info.channels], data[i * info.channels + 1], data[i * info.channels + 2]];
    mask[i] = (Math.abs(r - 0x6c) + Math.abs(g - 0x9f) + Math.abs(b - 0xb0) > 70 && r > b) ? 255 : 0;
  }
  await sharp(mask, { raw: { width: 256, height: 256, channels: 1 } }).png().toFile(path.join(A, 'land-mask.png'));
  console.log('listo', ((Date.now() - t0) / 1000).toFixed(0) + 's', fs.statSync(path.join(A, 'base-map.jpg')).size, 'bytes');
})().catch(e => { console.error(e); process.exit(1); });
