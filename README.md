# Kenshi: Art Of War Online

*Warring States of the Great Desert, powered by [Meitou](https://github.com/VlcekM/MeitouClient).*

Art Of War is a strategic layer for Kenshi: nations rise, wage war, besiege towns and fall while players fight inside the game. This
repository (AOW 2.0) holds the whole project as it moves to C# and to MeitouClient, the open-source C# reimplementation of the Kenshi
engine. The first edition, a C++ RE_Kenshi plugin, lives on read-only in
[art-of-war-kenshi](https://github.com/voxgabrieli42/art-of-war-kenshi). Names, folders, ids and release tags: [docs/NAMING.md](docs/NAMING.md).

- **The desktop client** (`client/desktop/`): Kenshi: Art Of War Online itself for the player. Play (starts Meitou on the game server),
  the war table on Kenshi's own map, and Meitou kept up to date from its releases ([docs/CLIENT.md](docs/CLIENT.md)).
- **The Node strategic server** (`strategic-server/`), still the reference implementation: every C# module is tested against values produced
  by running the server's own JavaScript, so both sides give the same results, to the last bit, from the same seed.
- **The C# port of the strategic layer** (`src/ArtOfWar.Core`): the whole simulation and its saves, with no engine or network dependencies.
- **The Meitou mod** (`src/ArtOfWar.Meitou`): the strategic world running inside MeitouClient, on the game's clock, and the War table button
  on a headquarters tent ([docs/MEITOU.md](docs/MEITOU.md)).
- **The legacy Kenshi client** (`client/rekenshi/`): the RE_Kenshi plugin `KenshiAoW.dll` (C++), its installers and the Discord presence helper.
- The Discord bot (`discord-bot/`), the KenshiMP load test (`loadtest/`), the design documents (`docs/`) and research (`reports/`,
  `research_notes/`).

## Layout

| Path | What it is |
| --- | --- |
| `ArtOfWar.slnx` | Solution for the C# projects |
| `src/ArtOfWar.Core` | The ported strategic modules (`Js/` holds the JavaScript semantics they rely on; `Hosting/` runs a world inside a game) |
| `src/ArtOfWar.Meitou` | The MeitouClient code mod (`mod/` holds its manifest and settings) |
| `test/ArtOfWar.Core.Tests` | xUnit tests; `golden/` holds the values the Node server produced (`golden/COMMIT` says from which commit) |
| `tools/fixtures.sh`, `tools/trace/` | Regenerate the goldens by running the Node server's modules |
| `tools/parity/` | Find where C# and Node part ways: day hashes and whole-world dumps of both, and a diff of the two |
| `tools/meitou/` | `pack.sh` builds the mod folder; `Smoke/` runs the mod's system in a real Meitou world |
| `strategic-server/` | The Node strategic server (reference implementation, still the one that runs) |
| `client/desktop/` | Kenshi: Art Of War Online, the desktop client (Electron): `npm install && npm start`, `npm test` |
| `client/rekenshi/` | Legacy: the RE_Kenshi client plugin (C++), Linux and Windows installers |

## Build and test

You need the .NET 11 SDK (`net11.0`, the runtime Meitou's standard builds use) and Node 18 or later.

```bash
tools/fixtures.sh              # or: tools/fixtures.sh /path/to/strategic-server
dotnet test ArtOfWar.slnx
tools/meitou/pack.sh           # the Meitou mod folder, in build/ArtOfWar
```

`src/ArtOfWar.Meitou` restores `Meitou.References` (the game release's reference assemblies) from nuget.org.

Run `tools/fixtures.sh` again whenever a ported JavaScript module changes. If the tests fail after that, the two implementations no longer
agree. `TRACES="sim world" tools/fixtures.sh` regenerates only the named traces.

The Node server keeps its own tests: `cd strategic-server && npm test`.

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
| `persist.js` | `Persist`, `WorldJson` | a Node save of a 500-day world read, written back without losing a field, and continued 150 days as Node continues it |

Not ported, still Node only: the server and its network (`server.js`, `mapapi.js`, `bridge.js`, `bridge-tcp.js`, `botdoor.js`, `cli.js`,
`render.js`, `minimap.js`), the players' accounts and views (`players.js`, `realm.js`) and the players' market (`trade.js`, `caravan.js`).
The simulation never needs them until a person plays: a save holding a market (`w.trade`, made the first time a player trades) is read and
written back whole, but C# refuses to step it rather than run it without its caravans.

## Porting rules

- Port the leaf modules first (those that import nothing else from the server), then move up the import graph. The modules that import
  each other (`sim`, `hierarchy`, `armies`, `empire`, `battle`, `units`, `colonies`, `intrigue`, `realm`) are ported as one block and
  checked by running whole worlds tick by tick against the server.
- Draw random numbers in exactly the order the server does. One extra or missing draw changes everything after it.
- JavaScript integer operators (`|0`, `>>>`, `Math.imul`) wrap at 32 bits. In C#, use `uint` or `int` inside `unchecked` to get the
  same wrapping.
- `Math.round` rounds halves up (`JsMath.Round`), `sort` is stable (`SortJs`), and objects and maps iterate in insertion order (`JsMap`).
  .NET's defaults differ on all three.

## Licences

Third-party clones studied during the research are listed in `research/SOURCES.md` and not redistributed.
