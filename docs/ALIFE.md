# A-Life: the people of the world

The strategic layer knows how many people live in a town. `ArtOfWar.ALife` makes some of them somebody: a name, a home, a trade, a few needs
and a few people they care for. They sleep, work, drink, trade, flee and die on a map of places and ways, in the world's own time, whether or
not a player is near. It is the first step of the plan in [the report](../reports/ALife%20persistente%20para%20Art%20of%20War.md) (phases 1
and 2, and part of 3): the core and its map, with no game yet. Nothing here has run inside Kenshi.

## What is here

| Path | What it is |
| --- | --- |
| `src/ArtOfWar.ALife` | The core. No engine, clock, file, network or strategic-layer reference: any game can host it |
| `src/ArtOfWar.ALife.Hosting` | Art Of War as its host: the strategic world read as a map and as the state of its places. Read only |
| `test/ArtOfWar.ALife.Tests` | 20 tests: determinism, saves, invariants, causes, and that the strategic world is untouched |
| `tools/alife/Soak` | A long run with no game, on a map from a seed or beside a strategic world: what the world came to, what it cost |

The Meitou mod does not load any of it yet, and the strategic layer does not read it: with or without its people a strategic world runs the
same days, to the last bit (a test holds the two saves equal after 400 days).

## The map

`WorldGraph` is the shared ground: regions, places with what each offers (`PostKind`: beds, fields, mines, workshops, markets, gates, tavern
seats) and the ways between them with a length, a kind and a danger, all whole numbers. It answers where something is, what is there and
what it costs to get there; the last metres are the game's. It is data: `SyntheticGraph.Make` builds one from a seed, `StrategicMap.Of` reads
one off a strategic world's sites and links, and `WorldGraph.FromJson` reads the document an exporter of a game's real geography will write.
A way cut or opened is state of the world, not of the map.

## The people

Three levels, as in the report: the **number** of a place's inhabitants is the host's to say; the **people** are the share the world follows
by name (50 in a thousand, at most 40 a place, by default); the **body** a game shows near a player is not written yet. When the number
falls below those followed, the world says who died, moved or left; when it rises, who came of age. Nobody followed is ever turned back into
a number.

A person keeps the hours of their trade, and at each moment something ends they choose again: every choice open to them (sleep, work, the
tavern, a trading journey, fleeing, going home, visiting) gets a score from what they need, what they are like, the hour and the place, and
the best wins. `Life.Why(id)` says what won and over what. Every event keeps its cause, so `Life.Because(event)` gives the chain: somebody
left town because it lost its people, because it grew dangerous, because it changed hands.

## The contract with a host

```csharp
var life = Life.Create(settings, graph, places);     // minute 0
life.Apply(Command.SetPlace(minute, place, state));  // also SetRoad, Kill
bool there = life.AdvanceTo(minute, budget);         // false: budget ran out, call again
life.Look(id); life.Where(id); life.At(place); life.EventsSince(id); life.TakeCensus();
life.Write(stream); Life.Read(stream, graph);
```

- **Time is the world's.** Minutes, 1440 to a day; the host says how far to run. `Inhabitants` maps one strategic day to an hour, the
  game's own scale (24 strategic days to a Kenshi day).
- **Everything from outside is a command** with a minute. A world's whole course is its settings, its map and its commands.
- **Chance has no state.** A draw is a function of (seed, who, when, what for): `Keyed.Hash`. There is no generator to advance, so the
  strategic layer's `w.rng` is never touched and deciding for one person before another changes nothing.
- **Looking changes nothing.** Every view only reads; a test runs a watched world beside an unwatched one.
- **The budget counts steps**, never milliseconds, so a slow machine gets the same world later, not a different one.
- **A save is canonical**: two worlds in the same state write the same bytes. What can be worked out from the people is not saved.
- **Everything is capped**: the chronicle, the remembered dead, each person's memory and bonds.

Whole numbers throughout: no floating point decides anything.

## Measured

On this server (one core, .NET 11, Release), `tools/alife/Soak`:

| Run | People | Cost | Save |
| --- | --- | --- | --- |
| Map from a seed, 120 places, 3,000 days, 8 seeds | 2,631 to 2,976 at the end (2,702 to 3,061 at the start) | 10 to 13 ms a day of the people, 0.38 to 0.44 µs a decision | 647 kB (238 bytes a person) |
| Beside a strategic world, 4,800 strategic days (200 days of the people) | 30 at the start, 2,385 at the end | 0.43 ms a strategic day, beside 2.1 ms for the strategic day itself | 608 kB |

The same seed run twice gives the same hash after 2,000 days. Over the eight seeds coin a head stays between 93 and 245 and guards near 17
in a hundred. The long runs found three drifts that short tests did not, now fixed: coin compounding without end, every violent death
making guards without limit, and people napping until rested and then sitting up all night.

```bash
dotnet run -c Release --project tools/alife/Soak synthetic 1 1000 120
dotnet run -c Release --project tools/alife/Soak strategic 1 2400 120
```

## Not done, and known to be rough

- **No game.** Showing somebody near a player as a Meitou platoon, and bringing their death back as `Command.Kill`, is phase 4 of the report
  and starts with the in-game checks of phase 0.
- **`Inhabitants` is not saved** (what it last told the people, and the day it began), and a world whose sites are moved by `Anchoring`
  needs a new map: both wait for the mod.
- **A world at war is restless.** Beside a strategic world, 2,400 people fled 11,441 times in 200 of their days: 24 strategic days pass in
  one of theirs, so armies come and go by the hour. `StrategicMap.Threat` and `Inhabitants.Fade` are a first measure; the time scale is
  the owner's decision 5.
- **News is instant.** Kin mourn the moment somebody dies, wherever they are. Witnesses and delay are phase 5.
- **Coin is not conserved**: wages and board come from and go to nowhere, and the poor are not hungry.
- **The real geography** of Kenshi is not read yet; the map is the strategic one, or one from a seed.
- **Nothing goes back to strategy.** The chronicle holds what should (`KilledOnRoad`, `Slain`); applying it is the owner's decision 2.
