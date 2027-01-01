// The nations' colours: old pigments, taken in turn from the five phases (fire, wood, earth, water, metal), so nations founded one after
// another look nothing alike. After the twelfth they come again lighter or darker. The same list and the same sum are in
// src/ArtOfWar.Core/NationColours.cs, so a nation has one colour in the client, in the game and in the pictures.
export const PIGMENTS = [
  [201, 64, 44], // cinnabar: fire
  [92, 154, 124], // jade: wood
  [212, 172, 78], // old gold: earth
  [74, 114, 170], // azurite: water
  [214, 206, 188], // bone: metal
  [152, 72, 108], // mulberry
  [79, 163, 168], // celadon
  [168, 104, 52], // ochre
  [124, 104, 170], // wisteria
  [140, 150, 158], // tin
  [224, 138, 88], // apricot
  [140, 152, 62], // moss
];
const SHADES = [0, 0.32, -0.3, 0.16, -0.16]; // towards white, or towards black

export function rgbOf(id) {
  const n = Math.max(0, Math.trunc(id) - 1), shade = SHADES[Math.floor(n / PIGMENTS.length) % SHADES.length], to = shade > 0 ? 255 : 0;
  return PIGMENTS[n % PIGMENTS.length].map((c) => Math.round(c + (to - c) * Math.abs(shade)));
}
export const colourOf = (id) => `#${rgbOf(id).map((c) => c.toString(16).padStart(2, '0')).join('')}`;
