'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const zlib = require('node:zlib');
const { decodeDDS, encodePNG, shrink } = require('../lib/image');

function header(w, h, { fourcc, bits, masks, alpha = false }) {
  const b = Buffer.alloc(128);
  b.write('DDS ', 0, 'ascii'); b.writeUInt32LE(124, 4); b.writeUInt32LE(h, 12); b.writeUInt32LE(w, 16); b.writeUInt32LE(32, 76);
  if (fourcc) { b.writeUInt32LE(0x4, 80); b.write(fourcc, 84, 'ascii'); }
  else { b.writeUInt32LE(0x40 | (alpha ? 1 : 0), 80); b.writeUInt32LE(bits, 88); masks.forEach((m, i) => b.writeUInt32LE(m >>> 0, 92 + i * 4)); }
  return b;
}
const px = (img, x, y) => [...img.rgba.subarray((y * img.width + x) * 4, (y * img.width + x) * 4 + 4)];

test('DXT1: two colours and their mixes, with 1-bit transparency', () => {
  const block = Buffer.alloc(8);
  block.writeUInt16LE(0xf800, 0); block.writeUInt16LE(0x001f, 2); // red, blue: c0 > c1, four colours
  block.writeUInt32LE(0b11100100, 4); // pixels 0..3 take indices 0,1,2,3
  const img = decodeDDS(Buffer.concat([header(4, 4, { fourcc: 'DXT1' }), block]));
  assert.deepEqual([img.width, img.height], [4, 4]);
  assert.deepEqual(px(img, 0, 0), [255, 0, 0, 255]);
  assert.deepEqual(px(img, 1, 0), [0, 0, 255, 255]);
  assert.deepEqual(px(img, 2, 0), [170, 0, 85, 255]);
  const t = Buffer.from(block); t.writeUInt16LE(0x001f, 0); t.writeUInt16LE(0xf800, 2); // c0 <= c1: index 3 is transparent
  assert.equal(px(decodeDDS(Buffer.concat([header(4, 4, { fourcc: 'DXT1' }), t])), 3, 0)[3], 0);
});

test('DXT5: interpolated alpha', () => {
  const block = Buffer.alloc(16);
  block[0] = 255; block[1] = 0; // a0 > a1: eight steps
  block.writeUIntLE(0b010001, 2, 6); // pixel 0 → index 1 (0), pixel 1 → index 2 (219)
  block.writeUInt16LE(0xffff, 8); block.writeUInt16LE(0xffff, 10);
  const img = decodeDDS(Buffer.concat([header(4, 4, { fourcc: 'DXT5' }), block]));
  assert.equal(px(img, 0, 0)[3], 0); assert.equal(px(img, 1, 0)[3], 219); assert.equal(px(img, 2, 0)[3], 255);
  assert.deepEqual(px(img, 0, 0).slice(0, 3), [255, 255, 255]);
});

test('uncompressed BGRA, and a size not divisible by four', () => {
  const w = 3, h = 2, data = Buffer.alloc(w * h * 4);
  data.writeUInt32LE(0x80112233, 0); // A=80 R=11 G=22 B=33
  const img = decodeDDS(Buffer.concat([header(w, h, { bits: 32, masks: [0xff0000, 0xff00, 0xff, 0xff000000], alpha: true }), data]));
  assert.deepEqual(px(img, 0, 0), [0x11, 0x22, 0x33, 0x80]);
  assert.throws(() => decodeDDS(Buffer.from('not a dds at all, nothing like it, no header here, and that is the point')), /not a DDS/);
  assert.throws(() => decodeDDS(header(64, 64, { fourcc: 'DXT1' })), /cut short/);
});

test('PNG: a valid file that holds the same pixels; shrink halves big maps', () => {
  const img = { width: 2, height: 2, rgba: Buffer.from([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]) };
  const png = encodePNG(img);
  assert.deepEqual([...png.subarray(0, 8)], [137, 80, 78, 71, 13, 10, 26, 10]);
  const at = png.indexOf('IDAT'), len = png.readUInt32BE(at - 4), raw = zlib.inflateSync(png.subarray(at + 4, at + 4 + len));
  assert.deepEqual([...raw], [0, 1, 2, 3, 4, 5, 6, 7, 8, 0, 9, 10, 11, 12, 13, 14, 15, 16]);
  const big = shrink({ width: 16, height: 8, rgba: Buffer.alloc(16 * 8 * 4, 200) }, 4);
  assert.deepEqual([big.width, big.height, big.rgba[0]], [4, 2, 200]);
});
