# Art of War in MeitouClient

This is the game mod by itself. On a server whose nations live in the strategic server it shows those instead: [On a server](#on-a-server).

`src/ArtOfWar.Meitou` is Art of War as a [MeitouClient](https://github.com/VlcekM/MeitouClient) code mod: the strategic world of the C# port
(`src/ArtOfWar.Core`) runs inside the game, on the game's clock, with no server. Nations rise, wage war and fall around the player's
characters; their places, armies and battles are on the world map, and the news of the nations comes on the notice line.

## What it does

| Part | Where | What it does |
|---|---|---|
| The strategic world | `StrategicSystem`, a system of the game's tick (after every standard system) | Runs the strategic days the game's clock makes due (`daysPerGameHour`), at most `maxDaysPerTick` a tick when it catches up. The first tick of a new game makes the world, from the game world's seed unless the settings name one. |
| Saves | the same system (`IModSaveData`) | The strategic world goes into the mod's part of each game save: persist.js's format, gzipped, with the game hour of its day 0, so a world keeps its pace across saves. A damaged one is logged and a new world starts. |
| The state hash | the same system (`IStateHashed`) | The strategic day, the generator's state and a few counts enter the game's state hash, so the game's determinism checks see the strategic world. |
| The places | `Anchoring` (Core), `StrategicSystem.Towns` | The 120 strategic places are Kenshi's own: its 27 towns, then villages, outposts, camps and bases, then the largest ruins, where they stand and under their names (two of one name are told apart by the nearest town). Done once to a world, new or saved: each place keeps its owner, people and garrison and goes to a town near it, and nations stay together. |
| The map | `WarMap` (`AddMapMarkers`), `Borders` (Core) | The nations' borders: a line of points in each nation's colour on its side, round the land nearest to its places. Every place in its nation's colour (towns, villages, outposts, camps), the armies (marching or camped, from the first zoom level) and the battles being fought, with names and tooltips. The game's own mark of such a town is left out. |
| The news | `Notices` (`AddFrame`), `NewsTicker` | The notable events (wars, peace, empires, collapses, captures, battles won...: `notices`) on the notice line as they happen, at most three a frame. A new game or a load does not announce the past. |
| Who is online | `PresenceSystem` and `src/ArtOfWar.Bridge`, only on a dedicated server whose environment names a bridge key | Tells the strategic server who is at the server's seats and where they stand, once a second, so the desktop client's Hall and War Table open to them ([BRIDGE.md](BRIDGE.md#a-meitou-servers-side)). It only reads the world. That server then runs no strategic world of its own: the one the players see in the client is the strategic server's. |
| Joined games | `ViewCodec`, `CitizensCodec` (`RegisterSnapshotExtra`) | A game joined to a server has no world of its own: the server sends it the strategic view and who serves which nation, so the map, the notices and the report work there too. Meitou sends an extra when its bytes change: the view (about 6 KB) once a strategic day. |
| The players | `CitizenSystem`, `CitizenCommand` (`RegisterCommand`) and the console command `nation` | A seat's identity (`key_…`, `steam_…`) is an account. Its player joins a nation, founds one from their own town (3 buildings, 10 people: the Node server's rule), leaves it or gives it orders; the server asks `Hierarchy.IssueOrder`, as for an order in the desktop client, and answers the player's clan alone. A ruler who is away has their nation under protection. Everybody can see which nation a player serves and their title, nothing else of them. |
| The look | `mod/ui-theme.json`, `mod/tips.txt` | A theme for Meitou's own interface in the desktop client's colours, "Art Of War: lacquer and cinnabar". Meitou keeps its own until the player chooses this one in Settings, Interface. The loading screen's tips are the mod's (lines of Sun Tzu in Lionel Giles's translation, and how the nations work) in place of Kenshi's. |
| The report | key action "Art of War: the nations" (U by default, rebound on the Controls page; it was N, which Storage has, [MODS.md](MODS.md)) | The day, the number of nations and wars and the three largest nations. |

The view the map and the notices read is made on the tick's thread once a strategic day and published with each snapshot
(`WorldSnapshot.Extra<StrategicView>()`); making it only reads the world, so a game that shows it runs the same strategic world as one that does
not. Each world hosted takes an epoch of its own (a process-wide counter), so after a load the notices take the loaded world as it is instead of
announcing its past.

Cost, measured on worlds of 1,500 to 1,800 days (release build, one core): a strategic day takes about 1 ms (median 0.9 to 1.5 ms, 95% under
2.6 ms, the slowest of 600 days 37 ms), a view 0.05 to 0.2 ms, and writing the world into a save about 0.1 s (2 MB of JSON before gzip). At the
default pace a day runs every 109 seconds of play.

## Install

```bash
tools/meitou/pack.sh     # builds build/ArtOfWar/
```

Copy `build/ArtOfWar/` into the game's `mods` folder and enable it in the launcher. The folder holds `meitou.json`, `ArtOfWar.Core.dll`,
`ArtOfWar.Bridge.dll`, `ArtOfWar.Meitou.dll`, `artofwar.json` (the settings), `ui-theme.json`, `tips.txt` and `ArtOfWar.mod`, an empty data mod (a code mod sits beside one). The mod is built
against `Meitou.References` 0.31.1 (code-mod API 10) and uses no internals; `gameVersion` in `meitou.json` is `>=0.31.0` (a bare `0.31.0` would
be refused by every later release, nightlies included).

On a server, every player needs the same build of the mod: Meitou refuses a game whose mods differ.

## On a server

A server has the nations in one of two places, and `server/beta.json` says which (`server/README.md`, "Whose nations").

**In the game.** With `AOW_MAP_LISTEN` in its environment (a port, 4053 on the beta) the mod runs them and answers the desktop client there, on 127.0.0.1 only:

- `MapServer` (`src/ArtOfWar.Bridge`) is the HTTP, `MapApi` (`src/ArtOfWar.Core/Hosting`) the answers. They come from other threads than the game's, so
  whoever works with the world holds `StrategicHost.Gate`. That is why the Hall still answers while the game stands still with nobody in it.
- Who is at the game is read from Meitou's seats, where the Node server is told by the bridge.
- `AOW_WORLD_FROM` names a world of the Node server to begin with, when the game's save has none yet.
- A world that cannot be read is not replaced by a new one, as it is in a game of one's own.

**Elsewhere.** With `AOW_MAP_URL` in the server's environment (the strategic server's map API, `http://127.0.0.1:4053`; the beta's keeper sets it), the nations are the
strategic server's and the mod runs none of its own:

- `MapFeed` (`src/ArtOfWar.Bridge`) asks for `/v1/map` every five seconds, on a thread of its own, and gets an answer only when it has changed. While the
  strategic server does not answer, the last map stands. `MapDocument` reads it into the same `StrategicView` the mod makes of a world of its own.
- The view goes to every player's game (`RegisterSnapshotExtra`, `ViewCodec`): 6 KB once a strategic day. A joined game runs no strategic world: its map,
  its notices and its report read what came. A server without `AOW_MAP_URL` sends the view of its own world the same way.
- What the public map does not tell stays unknown: a place's people and its colony are left out of the tooltip.
- The days run by the strategic server's clock, one every ten seconds on the beta. Saying everything would be a notice every six seconds, so of all that
  happened since the last one only the weightiest is said, every two minutes (`servedNotices`, `servedEvery`). The rest is in the client.

## Settings (`artofwar.json`)

| Setting | Default | Meaning |
|---|---|---|
| `seed` | 0 | The strategic world's seed; 0 takes the game world's, so each new game gets its own world. |
| `sites`, `startFactions` | 120, 6 | The size of the strategic map and the nations at the start (the Node server's defaults). |
| `daysPerGameHour` | 1 | Strategic days per game hour: one is a day about every 109 seconds at the game's normal speed (the Node server runs 6 a second). |
| `maxDaysPerTick` | 1 | Days run at most in one game tick while the world catches up with the clock. |
| `mapInset` | 0 | The fraction of each edge of the game's world map the strategic map leaves out. |
| `notices`, `news` | see the file | Event types shown on screen, and how many of the latest events a view keeps. |
| `servedNotices`, `servedEvery` | see the file, 120 | The same [on a server](#on-a-server): the types in order of weight, and the seconds between two. |
| `magistrateSquad` | `1122-gamedata.base` | The squad template whose leader stands in a town as its magistrate (Kenshi's "Civilian solo"); empty, nobody does ([below](#the-magistrates)). |
| `towerBuilding`, `turretBuilding` | `2881-gamedata.base`, `2870-gamedata.base` | The buildings that stand in a town for each archers' tower and each harpoon turret of the place (Kenshi's "Mounted Crossbow" and "Harpoon Turret"); empty, none is raised any more. |

An unknown setting or a value out of range stops the mod at start with the reason in the log, rather than being ignored.

## How it is checked

- `HostTests` (in `ArtOfWar.Core.Tests`) check the part that knows nothing of the game (`ArtOfWar.Core/Hosting`): days follow the clock and catch
  up a few a tick; a hosted world is exactly the world the Node server would run (views made every tick change nothing); a game save carries the
  world and its clock and goes on the same; damaged saves are refused and change nothing; a world saved by the Node server can be carried into a
  game; the view shows every place, nation and army where it should be.
- The mod compiles against `Meitou.References` 0.31.1 with warnings as errors.
- `ServedTests` and `MapFeedTests` check the nations of a strategic server: a map read into a view, the view sent and read back, which news is said and
  when, a server that falls silent, talks nonsense or begins a new world; and the same against the real Node server.
- `tools/meitou/Smoke` runs the mod's system, as built against that reference set, in a real Meitou world with the game's own assemblies bound at
  run time: the engine's ticks run the strategic days, the view reaches the snapshot, the state hash follows the world, a saved and loaded system
  goes on the same, the map markers are all of the game's marker set and on the map, and a player called to single combat hears of it once and
  answers. It needs a local MeitouClient build, or a release's zip, unpacked:

  ```bash
  tools/meitou/pack.sh
  dotnet run --project tools/meitou/Smoke -p:MeitouLib=/path/to/MeitouClient/src/Meitou.Game/bin/Debug/net11.0
  ```

- `ArtOfWar.Bridge.Tests` check the link to the strategic server against a stand-in (its proof, who is told of what, reconnecting, what is
  logged) and against the real Node server, asked as the desktop client asks it: offline, then online, a character and a nation chosen, the war
  table open, offline again. They need Node and `npm ci` in `strategic-server`, and are skipped without.
- `tools/meitou/presence.sh <folder with MeitouClient.dll>` runs the smoke test beside a throwaway strategic server: players at the seats of a
  Meitou server's world are online there. A release's zip, unpacked, will do as the folder (0.31.1 on 2026-12-16). Run by hand the same day with
  Meitou's own hub: players who join with their game's key, drop, return, share a name or change it.

- `tools/meitou/live.sh <folder with MeitouClient> <Kenshi install>` runs the mod in the real thing: a dedicated server and a joined game, neither
  with a window, on a Kenshi install it only reads. A player lists the nations, joins one, is refused an order above their rank, and is still of that
  nation after the server has saved and started again. Run on 2026-12-16 with Meitou 0.31.1; every line passed. It takes 4.5 GB of memory and three
  minutes, so it is not part of the tests that run by themselves.

Not checked here: founding a
nation from a real town, which takes a clan of ten with three buildings (the rule and what follows are tested, the counting in a real game is not); and
more than two players at once.

Seen on screen on 2026-12-16, in a game joined to a Meitou 0.31.1 server beside the beta's other mods: the map, far and near, with its tooltips, and
the report. Not seen: siege damage, for which the beta has no engines, and the War table button, which needs our data mod's tent.

## The magistrates

In the game's towns the strategic world's magistrates are at work in three ways ([CITIES.md](CITIES.md) "In the game"):

- **The gates.** The towns' magistrates close and lock their gates when an enemy army is near, and open them again when it has gone: the game mod
  writes `cities.json` each strategic day, and its KenshiLua script `scripts/init/magistrate.lua` acts on it in the world's tick.
- **In person.** Whoever keeps a place stands in its town, as one of the town's own faction and under the magistrate's name (`TownSystem`, with
  the game's `PopulationSystem.SpawnPlatoon`). Killed there, they are not back for ten strategic days.
- **The works.** A place's archers' towers and harpoon turrets stand in its town as buildings of the town (`PlannedBuilding.TownOwned`), beside its
  gates first. Nobody mans them yet.

The last two happen where a town is loaded, so where somebody plays. `AOW_TOWNS_LOG=1` in the environment has the log say where each work was put
and why nobody stands in a town.

## Not yet

- A window for battles: whoever is called to single combat reads it in the chat and answers with `nation order answer_duel on=yes`, or on the client's Battle page
  ([DUELS.md](DUELS.md)).
- The Battle Map's window (tabs for factions, command, government, trade and play): orders to armies and the court from inside the game.
  The orders reach the server (the console's `nation order march_army army=3 to=12`), and what the window would show is ported (`Realm.Of`);
  what is missing is the window itself (`AddUi` controls).
- Multiplayer: Meitou now has a dedicated server; the plan to run this mod on it as one world for every player is
  [ONE-WORLD.md](ONE-WORLD.md). Until then the Node server holds the strategic world, and the mod tells it who plays on the Meitou server.
- The players' market (`trade.js`): a save holding one is refused with a log line.
- Real owners: the towns are real, their rulers are not. Stack may belong to Ashgrave's Crew on the map while the Holy Nation walks its streets, and
  taking a town on the map changes nothing in it. The ground (hills, swamp) of a place is also the strategic world's own, not the land's.

## Licence

The repository has no licence file yet: choosing one is the owner's decision. Note that the mod links MeitouClient's assemblies, which are
GPL-3.0-or-later, so the mod folder as distributed (`ArtOfWar.Core.dll` included) would have to be offered under GPL-compatible terms.
