# SolarSystem: a real sky for Kenshi in Meitou

A MeitouClient code mod (C#) that places the sun and planets. The sun, Kenshi, its locked twin `Moon` and the wandering `Moon2` are point masses integrated with an n-body symplectic integrator (Yoshida 4, fixed 60 s step, double precision), with the first post-Newtonian correction and each body's proper-time lag (`relativityScale` exaggerates both; at 1 they are real and invisible).

What emerges, from `mod/data/system.json`:
- Seasons: 27° axial tilt, a 100-day year (the game's `days per year`), 3 % eccentricity. At the camera (54° S) days run from 6.1 h at midwinter to 17.9 h at midsummer, the original's 5:00–23:00.
- Moon hangs still in the north-east as in the original (tidally locked double planet), with a few degrees of libration over the year.
- Total solar eclipses most mornings for about 11 days round each equinox, when the sun's path crosses Moon.
- Day and night follow the game's clock: the planet's turn is taken from it, so the AI's hours never drift.

(Figures are the author's design targets from the original notes, not re-measured for this import.)

## Needs an unreleased MeitouClient API

The sky reaches the screen through `ModContext.Sky` (API 10). That API exists only on the author's local MeitouClient branch `sky-hook`; it is **not upstream** and not in any release. So `SolarSystem.Mod` builds only against a MeitouClient build from that branch and needs a game built from it. It is **not wired into `ArtOfWar.slnx` and is not built in CI**, like the other mods in `mods/meitou/` (which are also not in the solution).

`SolarSystem.Core` (the physics, no Meitou dependency), `SolarSystem.Tests` and `SolarSystem.Tool` do not need that branch.

## Layout

- `src/SolarSystem.Core`: integrator, Kepler/gravity, observer, `SkyView`, state file.
- `src/SolarSystem.Mod`: the tick system and `SkyPlacing` (Meitou side).
- `tests/SolarSystem.Tests`: energy and momentum over 1000 orbits, a Kepler period, Mercury's 43″/century, the solstices, the noon meridian, Moon staying put for a year, bit-identical runs and save/load.
- `tools/SolarSystem.Tool`: `dotnet run --project tools/SolarSystem.Tool -- mod/data/system.json sky 0 6 12 18 | year | eclipses | tune`. Run `tune` after changing a mass, radius or orbit, and copy Moon's `periodDays` and both moons' `meanAnomaly` into `system.json`.
- `mod/`: `meitou.json` and `data/system.json`.

## Use

```bash
dotnet test tests/SolarSystem.Tests
MeitouLib=/path/to/MeitouClient/build tools/pack.sh   # builds build/SolarSystem/
```

Copy `build/SolarSystem/` into the game's `mods` folder and enable it. Not tried in a running game from this repository.
