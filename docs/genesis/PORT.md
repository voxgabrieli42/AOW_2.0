# Porting the strategic server to C#

How `src/ArtOfWar.Core` is ported from the Node strategic server (`strategic-server/`), and what is ported so far. The Node server is the
reference: every C# module is tested against values produced by running the server's own JavaScript, so both sides give the same results, to the
last bit, from the same seed.

## Ported so far

| JavaScript | C# | How it is checked |
| --- | --- | --- |
| `rng.js` (mulberry32) | `Rng` | draws, helpers and saved state for awkward seeds |
| `Math.hypot`, `Math.round`, `toFixed`, `String(number)` | `Js/JsMath`, `Js/JsNumber` | V8's own algorithms, bit for bit |
| `Map`/`Set` order, stable `sort` | `Js/JsCollections` | used by every module below |
| regular expressions, `trim`, `toLowerCase`, `String(v)`, `Number(v)`, truthiness | `Js/JsRegex`, `Js/JsString`, `Js/JsValue` | through the modules that use them |
| `names.js` | `Names` | a script of calls replayed draw for draw |
| `world.js` | `WorldGen`, `World`, `Site` | whole maps for seven seeds and sizes |
| `ground.js` | `Ground` | the table and `groundOf` |
| `banners.js` | `Banners`, `Banner` | presets, own banners, broken and hostile input (where JavaScript throws, C# throws `JsTypeError`) |
| `talk.js` | `Talk` | 672 replies: three trade documents, every topic in both languages, odd input |
| `**` (V8's `pow`, fdlibm) | `JsMath.Pow` | 21,730 cases bit for bit; .NET's `Math.Pow` differs in the last bit on 1,567 of them |
| `sim.js`, `hierarchy.js`, `armies.js`, `battle.js`, `units.js`, `colonies.js`, `intrigue.js`, `empire.js` | `Sim`, `Hierarchy`, `Armies`, `Battles`, `Units`, `Colonies`, `Intrigue`, `Empires` | four worlds of 1,200 to 1,500 days with and without bots, every day's whole state hashed; 101 player orders of every command table (73 carried out, 28 refused on purpose or by the rules) answered as Node answers them, and the 141 days after them |
| `cities.js` ([CITIES.md](../mechanics/CITIES.md)), `spies.js` ([SPIES.md](../mechanics/SPIES.md)) | `Cities`, `Spies` | ten small worlds from Node saves: magistrates sent and dismissed, garrison duty, a march across a neighbour's land refused and then taken, places that rise, spies at every rank sent, called home, unmasked (held, put to death, driven out), opening a gate and coming to rule; every day, every answer, what the rulers and a spy see, and a save in the middle (`cities.trace.mjs`) |
| `duel.js` ([DUELS.md](../mechanics/DUELS.md)) | `Duels` | the meter in 320 cases; eighteen battles from Node saves, full of duels with orders made up at random: every day, every answer, what the officers see, and a save in the middle of a fight |
| `persist.js` | `Persist`, `WorldJson` | a Node save of a 500-day world read, written back without losing a field, and continued 150 days as Node continues it |
| `realm.js`, and of `bridge.js` the players' side: `cleanOrder`, joining and leaving the game, `found`, `enlist`, leaving a nation, `order` | `Realm`, `Citizens` | the government as rulers, officers, recruits, prisoners and plotters see it on 110 days of a grown world, with the day after each look; then 1,500 orders made up at random (wrong kinds, half ids, words like `toString`) answered as Node answers them, with the days between |
| `players.js`, `wartable.js`, and of `mapapi.js` the map document and the answers the client uses | `Players`, `WarTables`, `PublicMap`, `Hosting/MapApi` | the map on 41 days of a growing world, then 1,600 requests, most made up at random, answered as Node answers them, with what is kept of the players after each |

Not ported, still Node only: the server and its network (`server.js`, the live stream of `mapapi.js`, `bridge-tcp.js` and the connection half of `bridge.js`, `botdoor.js`, `cli.js`,
`render.js`, `minimap.js`), the end of a season, the council, and the players' market (`trade.js`, `caravan.js`).
The simulation never needs them until a person plays: a save holding a market (`w.trade`, made the first time a player trades) is read and
written back whole, but C# refuses to step it rather than run it without its caravans.

Before a server is updated, `tools/parity/upgrade.sh <the commit it runs>` checks that worlds saved by it go on in the new version, the same in C# as in Node.

## Porting rules

- Port the leaf modules first (those that import nothing else from the server), then move up the import graph. The modules that import
  each other (`sim`, `hierarchy`, `armies`, `empire`, `battle`, `units`, `colonies`, `intrigue`, `realm`) are ported as one block and
  checked by running whole worlds tick by tick against the server.
- Draw random numbers in exactly the order the server does. One extra or missing draw changes everything after it.
- JavaScript integer operators (`|0`, `>>>`, `Math.imul`) wrap at 32 bits. In C#, use `uint` or `int` inside `unchecked` to get the
  same wrapping.
- `Math.round` rounds halves up (`JsMath.Round`), `sort` is stable (`SortJs`), and objects and maps iterate in insertion order (`JsMap`).
  .NET's defaults differ on all three.

