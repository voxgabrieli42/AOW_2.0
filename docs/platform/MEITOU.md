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
| The players | `CitizenSystem`, `CitizenCommand` (`RegisterCommand`) and the console command `nation` | A seat's identity (`key_…`, `steam_…`) is an account. Its player joins a nation, founds one from their own town (3 buildings, 10 people: the Node server's rule), leaves it, gives it orders, lists its court and looks at and marks the war tables of its armies. One networked command carries all of it (`CitizenAct`: enlist, found, resign, order, tables, edit, court); the server asks `Hierarchy.IssueOrder` and `WarTables`, as for an order in the desktop client, and answers the player's clan alone. A ruler who is away has their nation under protection. Everybody can see which nation a player serves, their title and rank, and a one-line answer to what they asked (accepted, or a rank rule's reason): nothing else of them. See [Orders from inside the game](#orders-from-inside-the-game). |
| The Art of War menu | `ArtWindow`, `Theme` (`AddUi`, an overlay of the HUD), `WarDesk` (Core, all it knows and does), `PlayerLink` (Bridge, the player's own line to the map API) | Opened and shut with **F1**. Five pages in the desktop client's look: Map, Realm, Command, Court, You. See [The Art of War window](#the-art-of-war-window). |
| The look | `mod/ui-theme.json`, `mod/tips.txt` | A theme for Meitou's own interface in the desktop client's colours, "Art Of War: lacquer and cinnabar". Meitou keeps its own until the player chooses this one in Settings, Interface. The loading screen's tips are the mod's (lines of Sun Tzu in Lionel Giles's translation, and how the nations work) in place of Kenshi's. |

The view the map and the notices read is made on the tick's thread once a strategic day and published with each snapshot
(`WorldSnapshot.Extra<StrategicView>()`); making it only reads the world, so a game that shows it runs the same strategic world as one that does
not. Each world hosted takes an epoch of its own (a process-wide counter), so after a load the notices take the loaded world as it is instead of
announcing its past.

Cost, measured on worlds of 1,500 to 1,800 days (release build, one core): a strategic day takes about 1 ms (median 0.9 to 1.5 ms, 95% under
2.6 ms, the slowest of 600 days 37 ms), a view 0.05 to 0.2 ms, and writing the world into a save about 0.1 s (2 MB of JSON before gzip). At the
default pace a day runs every 109 seconds of play.

## The Art of War window

The Battle Map of the C++ plugin ([BATTLEMAP.md](BATTLEMAP.md)), the orders window this mod had before (Z) and its report key (U), as one menu drawn with Meitou's own interface.

| Key | What it does |
|---|---|
| F1 | Open or close the menu. The Controls page can give it a second key ("Art of War: the menu") |
| Ctrl+F1 | Kenshi's own tutorials. Meitou's `toggle_help` stays bound to F1: the menu takes F1 as an interface key (`AddKeyInput`), which comes first. A key action could not take it: Meitou leaves out a mod's default key that a game action holds |
| Tab | Next page |
| Wheel, drag, `+` `-` | Zoom and move the map |
| F | The whole map |
| J / K (Map) | Next / last event |
| 1 to 9 (Command) | Choose that army |
| Click, Shift+click (Command) | Choose an army, add one |
| Right click (Command) | The chosen armies march there, or attack it if you are at war |
| Esc | Drop the question, the war table or the choice; then close |

In the classic (Faithful) HUD the button that opened the tutorials says **AOW** and opens the menu. Meitou's own HUD, the default, has no such button. F2 to F4, the Battle
Map's shortcuts to its nation pages, are not taken: in Meitou they are the three game speeds.

- **Map 沙盘** (the Battle Map) the nations' borders, places, armies and battles, and what happened lately. **Realm 天下** has two parts. *Factions*: every nation by power, with what its score is made of. Each flies the
  banner the desktop client shows for it (`BannerFace`, as `client/desktop/renderer/banner.js`): the one its founder chose, or its own colour and an emblem. *Reputation*:
  where you stand (character, nation, post, jail; with the client also the ground you stand on and your house), the bounties in the latest news, and how your nation stands with each other one (war, allied, lord, vassal, neutral).
- **Command 军令** the armies, their units and the units' orders; raise, join, split, detach and disband; the war table, with pieces and lines put down by hand.
- **Court 大殿** (the Government page) offices and people, edicts, treasury, colonies, and the dealings with other nations. **You 将** (Play) the characters, the rank, joining, founding and leaving a nation, and, to somebody of no nation, how one is chosen (what the server's greeting box said before).

**Where it gets what it shows.** The view of the nations (`StrategicView`) is in every joined game, so Map and Realm always work (Reputation's jail, ground and house lines need the client, and so do the map's marks for where you and your nation's players are). What only the player may know comes from the
map API with the player's own key, as in the desktop client: the client, when it starts the game, writes `ingame.json` in its cache (the API's address, the player's name, the
*path* of the key file, the picture of the game's map) and names it in the environment variable `AOW_CLIENT`. The key is never in that file, in the environment or in a log. The client keeps
the file up to date while the game runs, and the game reads it before every round, so a server that moves is found again. Only while the window is open, `PlayerLink` asks for
`/v1/me`, `/v1/realm` and, with a war table open, `/v1/table` every four seconds, and once for `/v1/map`; it follows no redirect.

**Without the client** (Meitou started directly, or a game of one's own) Command, Court and You do what goes over the game's own connection: march, attack, hold, retreat, an order to
all units, pieces on places, the court by number, joining, founding and leaving. The rest says to start the game from the client.

**It knows no rule.** A button is there when `you.may` of `/v1/realm` has the order; the server decides each one, and its answer is at the window's foot.
Its words are in English; what others wrote (names, news) is as they wrote it.

**Its look** is made from the client's own style sheet and fonts by `tools/meitou/theme` (`make.js` the pictures, `font.py` the brush characters the game's font lacks) into
`src/ArtOfWar.Meitou/mod/ui`. Its text is in the game's font. To see it without the game, with a real world and map server behind it:

```bash
tools/meitou/pack.sh
dotnet run --project tools/meitou/Smoke -p:MeitouLib=/path/to/MeitouClient -- preview /tmp/window
node tools/meitou/theme/preview.js /tmp/window [Exo2-SemiBold.woff2]   # a PNG for each page
```

## Orders from inside the game

What a player does from inside a game joined to the server (or a game of their own), and how the server holds to its rules:

- **The seat is the connection's.** `TryDecode(bytes, seat)` stamps the command with the seat of the connection it came over; the payload carries an act, a number and a
  text, and nothing in an order's text names who gives it (`Citizens.CleanOrder` takes the giver from the account's member, so an `actor` in the text is ignored).
- **The clan and the member.** A seat belongs to a clan (Meitou's `PlayerFaction`); its identity is the account; the account holds the member of a nation (`Account.Faction`,
  `Account.Member`). `CitizenSystem` ties them: the member's orders are the seat's, the answer is posted to the seat's clan and shown by seat, and a seat that is away or gone
  is no member at the game (a ruler's nation sleeps). The clan owns the characters in the Kenshi world, the member the rank in the nation; nothing makes the one follow the other
  yet (a clan's characters are not the nation's soldiers).
- **The door (`allow`).** `CitizenSystem.Allows` takes a request that is sound (known act, text at most 2,000 characters), from a seat that is at the game and has an
  identity, and, for an order, the court and the war table, from somebody whom the rank rules do not turn away: `CitizenDesk.Refusal`, which asks
  `Hierarchy.RankRefusal`. That is the rank part of `Hierarchy.IssueOrder` (`Allowed`: who may fire, jail, promote, make law, build, reinforce, command an army),
  read-only and in the same words. Tests run every order of the Node trace through both (the door refuses none that the world accepts) and many orders of each
  rank (what the door refuses the world refuses in the same words, and changes nothing).
  What the door cannot know (an army that is not theirs, a place that does not exist, a plot's rules) is the world's to refuse, in the tick. A war table asks only that
  the player serves a nation, as on the Node server; whether they may stand at that army's table is `WarTables`'.
- **A refusal is not silent.** A command turned away at the door never reaches the world, but Meitou tells the sender nothing of it. The server therefore posts the reason
  to the player's clan messages at the next tick and sets it as their window's last line (`Refused: only the ruler writes law.`).
- **What everybody is sent, and what only the player.** The snapshot extra is the same for every seat, so it holds only what may be known of everybody: each player's
  nation, title and rank, and, for each seat, the last answer as one line of at most 160 characters (`ReplyView`). That line is one of a fixed few: "The order is given.",
  "The war table is marked.", that a list is in the player's messages, the rank rules' reasons (the same words for every nation: `CitizenDesk.PublicReasons`), and, for every
  other refusal, "Refused: the reason is in your messages." Whatever names an army, a place, a nation or a number (the days and hops of a march, a road across the land of
  nations at peace, a town's size, the pieces of a war table, the people of a court) is told to the player's own messages only (`nation court`, `nation table 3` print the
  same). So the window shows "The order is given." and the list itself is read among the messages. **0.31.1's `ModContext` and `ModFrame` have no member that reads a
  player's messages**, so the window cannot show the list; this is why, without the desktop client, the court's members are numbers the player types.
- **Rules are the port's.** The window builds its orders with `OrderForms` (`march_army army= to=`; `unit_order order=hold`, which every unit of the army holds on; `retreat_army`;
  `promote`, `demote`, `assign_job`, `fire`, `jail`, `release`), the same JSON the console and the Node server take. Attack is the march to a place of another nation: when the
  nations are at war `Armies.MarchArmy` makes the army's mission "attack", when they are not it answers that the road is an act of war. A table's piece is put on a place
  (`place`) or a line through places (`route`); the server turns the places into the points the table keeps.

The console takes the same words: `nation court`, `nation table`, `nation table 3 add camp 12 north camp`, `nation table 3 add march 4 7 9`, `nation table 3 move 2 5`,
`nation table 3 label 2 ridge`, `nation table 3 remove 2`, `nation table 3 clear`.

## Install

```bash
tools/meitou/pack.sh     # builds build/ArtOfWar/
```

Copy `build/ArtOfWar/` into the game's `mods` folder and enable it in the launcher. The folder holds `meitou.json`, `ArtOfWar.Core.dll`,
`ArtOfWar.Bridge.dll`, `ArtOfWar.Meitou.dll`, `artofwar.json` (the settings), `ui-theme.json`, `tips.txt` and `ArtOfWar.mod`, an empty data mod (a code mod sits beside one). The mod is built
against `Meitou.References` 0.31.1 (code-mod API 10) and uses no internals; `gameVersion` in `meitou.json` is `>=0.31.0` (a bare `0.31.0` would
be refused by every later release, nightlies included).

On a server, every player needs the same build of the mod: Meitou refuses a game whose mods differ. Version 0.9.0 changes the citizens' extra (rank and answers), so a 0.8.0 client
cannot read what a 0.9.0 server sends. Version 0.9.1 adds the horses (herds by the land, horse trainers, stables, the remount order: [HORSES.md](../mechanics/HORSES.md)); 0.9.0 of `mods-v0.6.0` was built without them. Version 0.9.2 adds the look (the interface theme, the loading tips, the nations' colours and banners); the catalogue pins its package in the release `mods-v0.6.2`. The Art of War window
adds each nation's standing and banner to the view, so it goes out with a version of its own, given in the release commit.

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

`caravaneer` is the Red Caravaneer in person: whom he is made from, his red, how soon he is back and how often he deals ([TRADE.md](../mechanics/TRADE.md#in-the-world)).

## How it is checked

- `HostTests` (in `ArtOfWar.Core.Tests`) check the part that knows nothing of the game (`ArtOfWar.Core/Hosting`): days follow the clock and catch
  up a few a tick; a hosted world is exactly the world the Node server would run (views made every tick change nothing); a game save carries the
  world and its clock and goes on the same; damaged saves are refused and change nothing; a world saved by the Node server can be carried into a
  game; the view shows every place, nation and army where it should be.
- The mod compiles against `Meitou.References` 0.31.1 with warnings as errors.
- `ServedTests` and `MapFeedTests` check the nations of a strategic server: a map read into a view, the view sent and read back, which news is said and
  when, a server that falls silent, talks nonsense or begins a new world; and the same against the real Node server.
- `DeskTests` press every button a ruler has on every page and hand each order to the rules; they check who gets no button, a right click at war and at peace, the war table, armies that
  are gone, and news with fields missing. `PlayerLinkTests` run the player's line against a real `MapServer`: orders given and refused, a server gone and moved, a redirect not followed.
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

- `OrdersDeskTests` (in `ArtOfWar.Core.Tests`): a request's bytes round trip for every act, and a lying length or a cut-off request is refused before it is read; the citizens' view
  carries ranks and answers; a low rank is turned away in the words of the world and changes nothing; the seat, not an `actor` in the text, gives the order; the door
  agrees with `IssueOrder` for every rank and many orders, and refuses nothing a trace order of Node's gets accepted; a player who is promoted, then marches an army,
  leaves the world a second world given the same orders through `Hierarchy.IssueOrder` leaves (compared as saved); a war table piece put on a place is the piece
  `WarTables.Edit` makes; the table and the court are told to the player alone; the window's buttons make the requests the console's words make.
- `tools/meitou/Smoke` also runs `Orders.cs` and `Menu.cs` against the game's own assemblies: the key actions the mod asks for, F1 against the game's bindings and interface host, the classic HUD's button, the tent's button, the real `ModCommands` encode and decode, the door and its reasons, the same order
  as a command and as `IssueOrder`, the war table, and the window drawn by the game's own `UiHost` (its controls, a click, the command it queues, the answer it shows).
  Run on 2026-12-30 against Meitou 0.31.1: every line passed.
- `tools/meitou/live.sh <folder with MeitouClient> <Kenshi install>` runs the mod in the real thing: a dedicated server and a joined game, neither
  with a window, on a Kenshi install it only reads. A player lists the nations, joins one, is refused an order above their rank, and is still of that
  nation after the server has saved and started again. Run on 2026-12-16 with Meitou 0.31.1; every line passed. It takes 4.5 GB of memory and three
  minutes, so it is not part of the tests that run by themselves. Run again on 2026-12-30 with the orders of this version (a recruit's order of law turned away at the door
  with its reason, the court listed, the war tables asked for), 4020/4021, Meitou 0.31.1 and the install at `~/kenshi`: all ten lines passed, the server's and the game's logs
  held no error line, and the server's resident memory was about 1.7 GB when sampled in the middle of the run.

Run on 2027-01-01 with this menu, against Meitou 0.31.1 (`live.sh`'s ten lines passed): with `server/beta.json`'s flags, which name no greeting, neither a new
player nor a returning one got a message box (with `--motd` added, the returning one did), and in the joined game's classic HUD the button where the tutorials' was
opened the menu and its map.

Not checked here: a march given by a player of a real joined game: in the live run the player is a recruit of an AI nation and the orders above their rank are
refused, so the successful march and the promotion that allows it are run in Smoke (the ruler's promotion given to the strategic world, the march sent through the real
command bytes) and in `OrdersDeskTests`, not between two game processes; founding a
nation from a real town, which takes a clan of ten with three buildings (the rule and what follows are tested, the counting in a real game is not); and
more than two players at once.

Seen on screen on 2026-12-16, in a game joined to a Meitou 0.31.1 server beside the beta's other mods: the map, far and near, with its tooltips, and
the report key this version drops. Not seen: siege damage, for which the beta has no engines, and the War table button, which needs our data mod's tent.

## The magistrates

In the game's towns the strategic world's magistrates are at work in three ways ([CITIES.md](../mechanics/CITIES.md) "In the game"):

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
  ([DUELS.md](../mechanics/DUELS.md)).
- The Battle Map's Trade page: the players' market (`trade.js`) is not ported to C#, so a server whose nations live in the game has nothing to show.
- The Battle Map's territory toggle (T), and joining servers from inside the game (the client does that).
- Meitou's tutorial hints still pop up at the left edge: a mod has no way to turn them off. The player can, in Settings ("Tutorials").
- The Art of War window was built against the game's UI API, and drawn, clicked and dragged in the headless `UiHost` of Smoke, **but not seen in a running game** (no display on the build
  host): how the game's painter shows its sizes, turned pictures and text is unchecked.
- Lines and areas on the war table without the desktop client: a road, march, front or occupation through places is the console's (`nation table 3 add march 4 7 9`).
- Multiplayer: Meitou now has a dedicated server; the plan to run this mod on it as one world for every player is
  [ONE-WORLD.md](ONE-WORLD.md). Until then the Node server holds the strategic world, and the mod tells it who plays on the Meitou server.
- The players' market (`trade.js`): a save holding one is refused with a log line.
- Real owners: the towns are real, their rulers are not. Stack may belong to Ashgrave's Crew on the map while the Holy Nation walks its streets, and
  taking a town on the map changes nothing in it. The ground (hills, swamp) of a place is also the strategic world's own, not the land's.

## Licence

The repository has no licence file yet: choosing one is the owner's decision. Note that the mod links MeitouClient's assemblies, which are
GPL-3.0-or-later, so the mod folder as distributed (`ArtOfWar.Core.dll` included) would have to be offered under GPL-compatible terms.
