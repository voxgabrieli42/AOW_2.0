'use strict';
// Kenshi's map picture (GUI_Map.dds) for the war table: a DirectDraw Surface decoder (BC1/DXT1, BC2/DXT3, BC3/DXT5,
// and uncompressed 24/32-bit with any channel masks; the DX10 header for the same formats) and a small PNG writer,
// so the table can show the map the game itself shows. Only the first mip level is read.
const zlib = require('node:zlib');

const fourcc = (s) => s.charCodeAt(0) | (s.charCodeAt(1) << 8) | (s.charCodeAt(2) << 16) | (s.charCodeAt(3) << 24);
const DXT1 = fourcc('DXT1'), DXT3 = fourcc('DXT3'), DXT5 = fourcc('DXT5'), DX10 = fourcc('DX10');
// DXGI formats the DX10 header may name
const DXGI = { 71: 'bc1', 72: 'bc1', 74: 'bc2', 75: 'bc2', 77: 'bc3', 78: 'bc3', 28: 'rgba8', 29: 'rgba8', 87: 'bgra8', 91: 'bgra8', 88: 'bgrx8', 93: 'bgrx8' };

function decodeDDS(buf) {
  if (buf.length < 128 || buf.readUInt32LE(0) !== 0x20534444) throw new Error('not a DDS file');
  const height = buf.readUInt32LE(12), width = buf.readUInt32LE(16);
  if (!width || !height || width > 16384 || height > 16384) throw new Error(`unsupported size ${width}x${height}`);
  const pfFlags = buf.readUInt32LE(80), cc = buf.readUInt32LE(84);
  let offset = 128, format = null;
  if (pfFlags & 0x4) { // FOURCC
    if (cc === DXT1) format = 'bc1'; else if (cc === DXT3) format = 'bc2'; else if (cc === DXT5) format = 'bc3';
    else if (cc === DX10) { format = DXGI[buf.readUInt32LE(128)] ?? null; offset = 148; }
    if (!format) throw new Error('unsupported DDS compression');
  } else if (pfFlags & 0x40) { // RGB
    const bits = buf.readUInt32LE(88);
    if (bits !== 24 && bits !== 32) throw new Error(`unsupported ${bits}-bit DDS`);
    format = { bits, r: buf.readUInt32LE(92), g: buf.readUInt32LE(96), b: buf.readUInt32LE(100), a: pfFlags & 0x1 ? buf.readUInt32LE(104) : 0 };
  } else throw new Error('unsupported DDS pixel format');

  const rgba = Buffer.alloc(width * height * 4);
  if (typeof format === 'string' && format.startsWith('bc')) blocks(buf, offset, width, height, format, rgba);
  else if (typeof format === 'string') { // DX10 uncompressed
    need(buf, offset + width * height * 4);
    for (let i = 0, p = offset; i < width * height; i++, p += 4) {
      const o = i * 4;
      if (format === 'rgba8') { rgba[o] = buf[p]; rgba[o + 1] = buf[p + 1]; rgba[o + 2] = buf[p + 2]; rgba[o + 3] = buf[p + 3]; }
      else { rgba[o] = buf[p + 2]; rgba[o + 1] = buf[p + 1]; rgba[o + 2] = buf[p]; rgba[o + 3] = format === 'bgra8' ? buf[p + 3] : 255; }
    }
  } else masked(buf, offset, width, height, format, rgba);
  return { width, height, rgba };
}

function need(buf, end) { if (buf.length < end) throw new Error('the DDS file is cut short'); }

function masked(buf, offset, width, height, f, rgba) {
  const step = f.bits / 8; need(buf, offset + width * height * step);
  const chan = (mask) => { if (!mask) return null; let shift = 0; while (!((mask >>> shift) & 1)) shift++; const max = mask >>> shift; return { shift, max }; };
  const r = chan(f.r), g = chan(f.g), b = chan(f.b), a = chan(f.a);
  const get = (v, c) => (c ? Math.round((((v >>> c.shift) & c.max) * 255) / c.max) : 255);
  for (let i = 0, p = offset; i < width * height; i++, p += step) {
    const v = step === 4 ? buf.readUInt32LE(p) : buf[p] | (buf[p + 1] << 8) | (buf[p + 2] << 16);
    const o = i * 4; rgba[o] = get(v, r); rgba[o + 1] = get(v, g); rgba[o + 2] = get(v, b); rgba[o + 3] = a ? get(v, a) : 255;
  }
}

function blocks(buf, offset, width, height, kind, rgba) {
  const bw = Math.ceil(width / 4), bh = Math.ceil(height / 4), size = kind === 'bc1' ? 8 : 16;
  need(buf, offset + bw * bh * size);
  const alpha = new Uint8Array(16);
  for (let by = 0; by < bh; by++) for (let bx = 0; bx < bw; bx++) {
    let p = offset + (by * bw + bx) * size;
    alpha.fill(255);
    if (kind === 'bc2') { for (let i = 0; i < 16; i++) { const n = (buf[p + (i >> 1)] >> ((i & 1) * 4)) & 15; alpha[i] = n * 17; } p += 8; }
    else if (kind === 'bc3') { bc3Alpha(buf, p, alpha); p += 8; }
    const c0 = buf.readUInt16LE(p), c1 = buf.readUInt16LE(p + 2), bits = buf.readUInt32LE(p + 4);
    const pal = [rgb565(c0), rgb565(c1), null, null];
    if (c0 > c1 || kind !== 'bc1') { pal[2] = mix(pal[0], pal[1], 2, 1); pal[3] = mix(pal[0], pal[1], 1, 2); }
    else { pal[2] = mix(pal[0], pal[1], 1, 1); pal[3] = [0, 0, 0]; }
    for (let i = 0; i < 16; i++) {
      const x = bx * 4 + (i & 3), y = by * 4 + (i >> 2); if (x >= width || y >= height) continue;
      const k = (bits >>> (i * 2)) & 3, c = pal[k], o = (y * width + x) * 4;
      rgba[o] = c[0]; rgba[o + 1] = c[1]; rgba[o + 2] = c[2];
      rgba[o + 3] = kind === 'bc1' && c0 <= c1 && k === 3 ? 0 : alpha[i];
    }
  }
}

function bc3Alpha(buf, p, out) {
  const a0 = buf[p], a1 = buf[p + 1], pal = [a0, a1];
  if (a0 > a1) for (let i = 1; i < 7; i++) pal.push(Math.round(((7 - i) * a0 + i * a1) / 7));
  else { for (let i = 1; i < 5; i++) pal.push(Math.round(((5 - i) * a0 + i * a1) / 5)); pal.push(0, 255); }
  let bits = 0n; for (let i = 0; i < 6; i++) bits |= BigInt(buf[p + 2 + i]) << BigInt(8 * i);
  for (let i = 0; i < 16; i++) out[i] = pal[Number((bits >> BigInt(3 * i)) & 7n)];
}

const rgb565 = (v) => [((v >> 11) & 31) * 255 / 31 | 0, ((v >> 5) & 63) * 255 / 63 | 0, (v & 31) * 255 / 31 | 0];
const mix = (a, b, wa, wb) => a.map((v, i) => Math.round((v * wa + b[i] * wb) / (wa + wb)));

// RGBA → PNG (8-bit RGBA, no filtering beyond "none").
function encodePNG({ width, height, rgba }) {
  const raw = Buffer.alloc((width * 4 + 1) * height);
  for (let y = 0; y < height; y++) { raw[y * (width * 4 + 1)] = 0; rgba.copy(raw, y * (width * 4 + 1) + 1, y * width * 4, (y + 1) * width * 4); }
  const head = Buffer.alloc(13); head.writeUInt32BE(width, 0); head.writeUInt32BE(height, 4); head[8] = 8; head[9] = 6;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', head), chunk('IDAT', zlib.deflateSync(raw, { level: 6 })), chunk('IEND', Buffer.alloc(0))]);
}

const CRC = (() => { const t = new Uint32Array(256); for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; } return t; })();
function crc32(b) { let c = 0xffffffff; for (const v of b) c = CRC[(c ^ v) & 255] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; }
function chunk(type, data) {
  const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
  const td = Buffer.concat([Buffer.from(type, 'ascii'), data]);
  const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(td));
  return Buffer.concat([len, td, crc]);
}

// Halves an image until it fits `most` pixels on its longer side (a 8192² map would be 256 MB in the window).
function shrink(img, most = 4096) {
  let { width, height, rgba } = img;
  while (Math.max(width, height) > most) {
    const w = width >> 1, h = height >> 1, out = Buffer.alloc(w * h * 4);
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) for (let c = 0; c < 4; c++) {
      const at = (yy, xx) => rgba[((y * 2 + yy) * width + x * 2 + xx) * 4 + c];
      out[(y * w + x) * 4 + c] = (at(0, 0) + at(0, 1) + at(1, 0) + at(1, 1) + 2) >> 2;
    }
    width = w; height = h; rgba = out;
  }
  return { width, height, rgba };
}

module.exports = { decodeDDS, encodePNG, shrink };
