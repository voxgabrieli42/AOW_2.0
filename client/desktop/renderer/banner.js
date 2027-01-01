'use strict';
// A nation's banner beside its name: the cloth, its stripe and one brushed character for the emblem, as armies wrote on theirs. A nation that
// chose none flies its own colour, with an emblem that stays the same for its life. The emblems are strategic-server/src/banners.js's.
// The characters are the simplified ones: the brush font (Ma Shan Zheng) has no others, and a missing one would come out in a plain font.
(function (root) {
  const GLYPHS = {
    dragon: '龙', bird: '凤', tiger: '虎', tortoise: '龟', sun: '日', moon: '月', skull: '骨', fist: '拳', tower: '塔', swords: '剑',
    eye: '目', hiver: '虫', wheel: '轮', horn: '角', crown: '冠', spear: '矛',
  };
  const ORDER = Object.keys(GLYPHS), HEX = /^#[0-9a-f]{6}$/i, BRONZE = '#8a6a3a', INK = '#1f1510', PAPER = '#ecdfc2';
  const hex = (c, other) => (typeof c === 'string' && HEX.test(c) ? c : other);
  const light = (c) => { const [r, g, b] = [1, 3, 5].map((i) => parseInt(c.slice(i, i + 2), 16)); return r * 0.299 + g * 0.587 + b * 0.114 > 125; };

  // What to draw for a nation of the map or of a war table ({ id, colour, banner }). Its words come from a server, so nothing else is let in.
  function parts(nation) {
    const b = nation?.banner, own = b && Object.hasOwn(GLYPHS, b.emblem);
    if (own) return { field: hex(b.field, BRONZE), glyph: GLYPHS[b.emblem], ink: hex(b.color, PAPER), stripe: hex(b.stripe, null) };
    const field = hex(nation?.colour, BRONZE), id = Number(nation?.id);
    return { field, glyph: Number.isInteger(id) && id > 0 ? GLYPHS[ORDER[(id - 1) % ORDER.length]] : '', ink: light(field) ? INK : PAPER, stripe: null };
  }

  function html(nation) {
    const { field, glyph, ink, stripe } = parts(nation);
    return `<span class="flag" aria-hidden="true" style="background:${field};color:${ink}${stripe ? `;border-top:2px solid ${stripe}` : ''}">${glyph}</span>`;
  }

  const banner = { parts, html, GLYPHS };
  if (typeof module !== 'undefined') module.exports = banner; else root.AowBanner = banner;
})(this);
