// Golden trace of strategic-server/src/talk.js: what the Red Caravaneer answers, for three trade documents (shaped as caravan.js builds
// them), every topic in both languages, odd inputs and each way of choosing the language.
import { load, save } from './common.mjs';

const [spec, out] = process.argv.slice(2);
const { talk } = await load(spec, 'talk');

const rules = { escort: { guard: { fee: 40, power: 1.5, most: 4 }, mercenary: { fee: 1250, power: 4, most: 2 } } };
const good = (name, n, price) => ({ key: name.toLowerCase(), sid: `${name}-sid`, name, n, level: 0, value: price, price });
const docs = [
  {
    you: { name: 'Ghast Redhand', discord: false, depotCats: 1234567, depot: [good('Hashish', 3, 80), good('Iron Plates', 40, 150), good('Rice', 1, 12)], depotValue: 98765.4 },
    keeper: { name: 'Red Caravaneer', cats: 50000, buy: 1.25, sell: 0.6, won: 1042, goods: [good('Katana', 1, 9000), good('Rice', 200, 45), good('Bread', 2, 4500), good('Hashish', 90, 100), good('Medkit', 3, 3000.5), good('Wraps', 9, 1000)] },
    shipments: [
      { hiver: 'Red 7', from: 'Dustwell', to: 'Ironspire', near: 'Dustwell', leg: 0, late: 0, doing: 'packing', secondsToLeave: 45, secondsThere: 7300, secondsBack: 14000, premium: 250.5 },
      { hiver: 'Red 9', from: 'Ironspire', to: 'Mossholt', near: 'Gloomglade', leg: 0, late: 2.6, doing: 'road', secondsToLeave: null, secondsThere: 120, secondsBack: 4000, premium: null },
      { hiver: 'Red 12', from: 'Mossholt', to: 'Dustwell', near: 'Sandreach', leg: 1, late: 0, doing: 'road', secondsToLeave: null, secondsThere: null, secondsBack: 86399, premium: null },
      { hiver: 'Red 13', from: 'A', to: 'B', near: 'C', leg: 0, late: 0, doing: 'road', secondsThere: 10, secondsBack: 20, premium: 5 },
    ],
    rules, routes: [{ state: 'active' }, { state: 'open' }, { state: 'active' }], trades: [{ forMe: true }, { forMe: false }, { forMe: true }, { forMe: 0 }],
  },
  {
    you: { name: 'Nissa', discord: true, depotCats: 0, depot: [], depotValue: 0 }, keeper: null, shipments: [], rules, routes: [{ state: 'done' }], trades: [{ forMe: false }],
  },
  {
    you: { name: null, discord: false, depotCats: 999.5, depot: [good('Rice', 1, 12)], depotValue: 1000.49 },
    keeper: { name: 'Red Caravaneer', cats: 0, buy: 1.3, sell: 0.55, won: 0, goods: [] },
    shipments: [
      { hiver: 'Red 1', from: 'X', to: 'Y', near: 'X', leg: 0, late: 11.5, doing: 'packing', secondsToLeave: null, secondsThere: null, secondsBack: null, premium: 0 },
      { hiver: 'Red 2', from: 'Y', to: 'X', near: 'Y', leg: 2, late: 0.4, doing: 'road', secondsThere: 89.6, secondsBack: 5399.6 },
    ],
    rules, routes: [], trades: [],
  },
];
const texts = [
  '', '   ', '﻿', 'hi', 'HELLO THERE', 'hié', 'hola', 'Buenas', 'Where are my goods?', '¿Dónde está mi mercancía?', 'when will it arrive', 'cuándo llega',
  'what do you sell', '¿Qué vendes?', 'show me your wares', 'tienes artículos?', 'guards', 'Necesito escolta', 'insurance please', '¿seguro?',
  'how much', 'cuánto cuesta', 'precios', 'routes', 'rutas comerciales', 'caravans', 'discord', 'vincular', 'is it safe?', 'bandits', 'peligro', 'robo',
  'depot', 'depósito', 'money', 'offers', 'ofertas', 'who are you', '¿quién eres?', 'thanks', 'gracias', 'bye', 'adiós', 'xyzzy', 'Bonjour',
  'İstanbul hi', 'ΟΔΟΣ', 'stockpile', 'thank you, bye', 'x'.repeat(299) + ' where', 'x'.repeat(296) + ' hi', 12345, null, ['where'], {}, true,
];
const langs = [null, 'es', 'en', 'fr'];
const replies = docs.map((d) => texts.map((t) => langs.map((l) => talk(d, t, l ?? undefined))));

save(out, { source: 'strategic-server/src/talk.js', docs, texts, langs, replies });
