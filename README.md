# Art Of War: .NET build

The C# side of Art Of War, kept apart from the gameplay repository (`art-of-war-kenshi`). It holds two things:

- **The port of the strategic layer to C#**, module by module. The Node server in `art-of-war-kenshi/strategic-server`
  is still the reference: each ported module is tested against values produced by running the server's own
  JavaScript, so both sides give the same results from the same seed.
- **The Steamworks multiplayer work** (`src/ArtOfWar.Steam`, empty for now). Read the feasibility report in the
  gameplay repository first (`reports/Viabilidad de Art Of War Online.md` on the `worktree-kenshi-client-integration`
  branch): with Kenshi's AppID 233860 only an ownership check inside the game process is defensible; the rest
  needs an AppID of our own and Lo-Fi Games' written permission.

## Layout

| Path | What it is |
| --- | --- |
| `ArtOfWar.slnx` | Solution |
| `src/ArtOfWar.Core` | Ported modules (no engine or network dependencies) |
| `src/ArtOfWar.Steam` | Steamworks integration (not started) |
| `test/ArtOfWar.Core.Tests` | xUnit tests; `fixtures/` holds the server-generated expected values |
| `tools/fixtures.sh` | Regenerates the fixtures from the Node server |

## Ported so far

- `Rng` comes from `src/rng.js` (mulberry32). It has `Next`, `Int`, `Range`, `Chance`, `Pick` and `Shuffle`, plus
  `State`/`SetState`. A state saved by the server's `getState()` continues the same sequence when restored here.

## Build and test

You need the .NET 10 SDK and Node 20 or later, and a checkout of `art-of-war-kenshi` next to this folder
(or its `strategic-server` path in `AOW_SERVER`).

```bash
tools/fixtures.sh              # or: tools/fixtures.sh /path/to/strategic-server
dotnet test
```

Run `tools/fixtures.sh` again whenever a ported JavaScript module changes. If the tests fail after that, the two
implementations no longer agree.

## Porting rules

- Port the leaf modules first (those that import nothing else from the server), then move up the import graph.
  Next candidates: `names.js`, `banners.js`, `talk.js`, `ground.js`.
- Draw random numbers in exactly the order the server does. One extra or missing draw changes everything after it.
- JavaScript integer operators (`|0`, `>>>`, `Math.imul`) wrap at 32 bits. In C#, use `uint` or `int` inside
  `unchecked` to get the same wrapping.
