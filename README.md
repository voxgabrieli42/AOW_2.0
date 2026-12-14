# Art Of War 2.0

Art Of War is a strategic layer for Kenshi: nations rise, wage war, besiege towns and fall while players fight inside the game. This
repository holds the whole project as it moves to C# and to [MeitouClient](https://github.com/VlcekM/MeitouClient), the open-source C#
reimplementation of the Kenshi engine:

- **The Node strategic server** (`strategic-server/`), still the reference implementation: every C# module is tested against values produced
  by running the server's own JavaScript, so both sides give the same results, to the last bit, from the same seed.
- **The C# port of the strategic layer** (`src/ArtOfWar.Core`), module by module, with no engine or network dependencies.
- **The current Kenshi client** (`client/`): the RE_Kenshi plugin `KenshiAoW.dll` (C++), its installers and the Discord presence helper.
- The Discord bot (`discord-bot/`), the KenshiMP load test (`loadtest/`), the design documents (`docs/`) and research (`reports/`,
  `research_notes/`).

## Layout

| Path | What it is |
| --- | --- |
| `ArtOfWar.slnx` | Solution for the C# projects |
| `src/ArtOfWar.Core` | The ported strategic modules (`Js/` holds the JavaScript semantics they rely on) |
| `test/ArtOfWar.Core.Tests` | xUnit tests; `golden/` holds the values the Node server produced (`golden/COMMIT` says from which commit) |
| `tools/fixtures.sh`, `tools/trace/` | Regenerate the goldens by running the Node server's modules |
| `strategic-server/` | The Node strategic server (reference implementation, still the one that runs) |
| `client/` | The RE_Kenshi client plugin (C++), Linux and Windows installers |

## Build and test

You need the .NET 11 SDK (`net11.0`, the runtime Meitou's standard builds use) and Node 18 or later.

```bash
tools/fixtures.sh              # or: tools/fixtures.sh /path/to/strategic-server
dotnet test ArtOfWar.slnx
```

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
