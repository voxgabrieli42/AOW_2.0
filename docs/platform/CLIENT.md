# Kenshi: Art Of War Online, the desktop client

*Warring States of the Great Desert, powered by Meitou.*

`client/desktop/` is the player's own program, outside the game: a desktop window in black lacquer, cinnabar and rice paper,
**powered by Meitou** (the open reimplementation of Kenshi that Art Of War now runs on). Nothing has to be set up: it finds the server, installs the
Meitou and the mods that server runs, makes a name for a new player (the Hall changes it) and keeps itself up to date. Six pages:

| Page | What it does |
|---|---|
| 大殿 Hall | Your banner (character, nation, rank, place, from `/v1/me`); once the game server has reported you, who you are in the war: a new or existing character and a nation that takes recruits, those with an army in the field first (`/v1/play`); the realm (season, day, wars, from `/v1/map`), and **出征 Take the field**: starts Meitou as a client of the game server |
| 沙盘 War Table | The tables of your nation's and your allies' armies (`/v1/table`). The map is Kenshi's own `GUI_Map.dds`, read from the Kenshi install; the iron pieces stand on it in each nation's flag colour. Set down squads, vehicles, camps, forts, cities and bridges; draw roads, marches, front lines and occupied ground; drag your own pieces, label them, take them off. Other officers' changes appear within three seconds |
| 城郭 Places | Your nation's places ([CITIES.md](../mechanics/CITIES.md), from `/v1/realm`): who keeps each one, its works and what may be built, what holding one lately taken takes and how restless it is; your armies' troops left with a place or taken from it, and their marches, where a road across the land of a nation at peace takes a second press that says it is an act of war; your spies abroad, sent and called home, and what they have told ([SPIES.md](../mechanics/SPIES.md)); the wild horses round each place, what the stables hold, the court's horse trainers, each army's riders, and fresh horses for an army at home ([HORSES.md](../mechanics/HORSES.md)) |
| 陣前 Battle | The battles of your nation, and single combat in them ([DUELS.md](../mechanics/DUELS.md), from `/v1/realm`): whom to call out and with what odds, a challenge to answer, the duel told blow by blow, your plan for the next exchanges. The page asks every five seconds while it is open; while you are in the game its slip is marked when somebody calls you out (it is asked every twenty) |
| 名刀 Meitou | The Meitou in use, the newest release, its notes; stable or nightly; update now |
| 百工 Mods | Whose work the server plays with: each mod's creator, licence and own page, what it does and what of Art of War it meets; whether the files are in place; and the others we know, with what each waits for ([MODS.md](MODS.md)) |
| 軍令 Settings | Player name, the Kenshi folder, the map picture and what it covers, whether the client updates itself, another server than the beta (map API `host:4043` or `https://…`, and its game server `host:27015`), whose Meitou releases |

Run it from the source: `cd client/desktop && npm install && npm start`. Tests: `npm test` (unit), `node scripts/e2e.mjs [outDir]`
(end to end: a throwaway strategic server, two officers online over the bridge, a stand-in GitHub serving a Meitou release, a fake Kenshi
with a `GUI_Map.dds`; an officer chooses their character and nation in the Hall, then the client installs Meitou by itself, opens a table from an
`artofwar://` link, presses Play and screenshots every page; ports 4080 to 4083, or four from `AOW_E2E_PORT`), and `node scripts/e2e-beta.mjs [outDir]` (the
packaged client with no settings, as a new player has it, against the beta server's door: it plays through the relay and updates itself; Linux, 14 ports), and
`node scripts/e2e-battle.mjs [outDir]` (the Battle page in its window, over the real rules and map API, with both armies moved by the script; Linux, 2 ports).
Electron needs Node 22 or later.

## The beta server

With no server in Settings the client plays on the beta ([server/](../../server/README.md)):

- **Where it is** (`lib/server.js`): the server publishes `server.json` on this repository's `beta-server` release, because its address changes when its
  tunnel starts again. The client asks at start, every six hours, when Play is pressed and when the server stops answering (at most every 15 seconds),
  and keeps the last answer (`cache/server.json`) for when GitHub cannot be reached. `server.json` names the server's `id`, its map API (`https`), its game
  (`wss`), the Meitou it runs and its mods, in load order.
- **The player's key** goes by the server's `id` (`aow-beta.key`), not by its address, so nobody loses their name when it moves.
- **Meitou** is kept at the version the server runs, newer ones or not, since a server refuses every other.
- **The server's mods** (`lib/mods.js`, [MODS.md](MODS.md#how-they-get-to-a-player)) are fetched as soon as the client knows of them, each from its creator's
  release and checked against the SHA-256 in the client's own catalogue. They go to a folder beside the client's, `ArtOfWarOnline-Game`, which the game
  takes for a Kenshi: links to the player's `data` and `locale`, and these mods. The player's Kenshi is not written to. Never while a game runs.
- **Take the field** asks whether the game server is up, installs that Meitou and whatever mods are still missing, and starts it with
  `--transport tcp --connect 127.0.0.1:<port> --player-id <name> --mods-cfg <the server's list>`. The port is the client's relay (`lib/relay.js`), which
  carries each connection on as a WebSocket. A server refuses a game with other mods than its own, so the player's own list is left out for that run;
  Kenshi's `mods.cfg` is never written. The client therefore stays on until the game ends, without a window if the player closes it.
- **When the game ends by itself** the Hall says why: what the relay knows (the link was lost, the server is full), or the last thing the game said
  (`cache/game.log`).

With a server of the player's choice it is as before: `MeitouClient --connect <game> --player-id <name>`, the newest Meitou, the player's own mods.

**To reach the War Table** a player takes the field, chooses a character and a nation in the Hall, and needs an army of that nation or an ally in
the field: the table stands in its tent. Founding a nation is not offered here: it takes a town of your own, which a Meitou server does not
report yet.

## Updates of the client itself

At start and every six hours (Settings turns it off) the client looks for a newer `client-v<version>` release of this repository (`lib/selfupdate.js`). It
downloads it, checks it against GitHub's `sha256` digest and unpacks it to `client.next/` beside the installed `client/`. Nothing changes for the
player until they press **Restart for version …** in the status line, or the next time they start the client.

A program cannot replace itself while it runs, so the new version's own executable does it once the client has closed (`lib/swap.js`, run as plain
Node): `client/` becomes `client.old/`, `client.next/` becomes `client/`, and the new version starts. When it has opened its window the old one is
deleted. If it has not within three minutes, or ends before, the old version is put back and that release is not tried again. `cache/client-update.log`
says what happened.

Only the copy that the setup installed updates itself. One unpacked by hand says that there is a newer version and links to it: its folder may hold other
things. Versions before 0.2.0 do not update themselves; running the setup again does it.

**How far it is tested**: on Linux with the packaged client, with one click and at the next start, and with a release that does not work (`e2e-beta.mjs`). For Windows
the swap and the way back ran with the real executable under Wine, also with Windows' rule that a folder in use cannot be renamed; the window itself
does not open under Wine, and nothing has run on a real Windows yet.

## Meitou updates

At start and every six hours (Settings: off switches it to "by hand") the client reads the releases of `VlcekM/MeitouClient` the way
Meitou's own launcher does (game tags `v<version>`, nightlies are pre-releases, the build is the asset `Meitou-<version>-<rid>.zip`;
one ETag-cached request, so an unchanged list costs none of GitHub's 60 requests an hour). A newer release for this computer is downloaded,
checked against GitHub's `sha256` digest, and its zip's top folder becomes `meitou/<version>/`; `meitou/current.json` then points at it.
The player's `meitou.local.json` (the path to Kenshi) and `meitou.user.json` come along. The two newest versions stay (Settings: 1 to 10).

Everything lives in one folder per user, shared with the setup (`client/setup/`):

| | |
|---|---|
| Windows | `%LOCALAPPDATA%\ArtOfWarOnline\` |
| Linux | `~/.local/share/ArtOfWarOnline/` |
| macOS | `~/Library/Application Support/ArtOfWarOnline/` |

`meitou/<version>/`, `meitou/current.json` (`{ version, tag, rid, exe }`), `client/` (the installed client, Windows), `client-settings.json`,
`cache/` (release lists, the decoded table map, the logs of the last game and the last update). The player's key for a server is the in-game plugin's own
file on Windows (`%APPDATA%\KenshiMP\aow-<host_port>.key`), so the client and the game are the same player; elsewhere `keys/` in that folder. Electron's own
folder is `ArtOfWarOnline` under the system's application data.

## The table's map

`GUI_Map.dds` is looked for under the Kenshi install's `data/` (found by the setting, `meitou.local.json`, `KENSHI_PATH`, then the Steam
libraries), decoded once (BC1/BC2/BC3 or uncompressed) and kept as `cache/table-map.png`. Any PNG or JPEG can be chosen instead. The picture
is taken to cover the game world from -147456 to 147456 on X and Z (Meitou's `WorldMap.MapExtent`, as `src/ArtOfWar.Meitou/WarMap.cs`
uses), and is lined up with the table through the `game` bounds `/v1/map` gives; Settings ("What the map picture covers") changes that, and
empty fields stretch it over the whole table. **Not checked against the real file yet**: if north and south come out swapped, swap min Z and
max Z. Without a picture the table shows the places of `/v1/map`.

## The tent in the game

The Meitou mod (`src/ArtOfWar.Meitou/WarTable.cs`): selecting a building whose record id starts with `aow_hq_tent` shows **War table**
on its panel (Meitou's `AddBuildingActions`), and the button opens `artofwar://table`. The client registers that link when it starts and
opens the War Table page; `artofwar://table/<army>` opens that army's table. **Not compiled yet** (no .NET SDK where it was written):
`AddBuildingActions` needs `Meitou.References` 0.28 or later (the project now builds against 0.31.1). The tent record itself, its mesh and the iron figures'
meshes are made in FCS and Blender, not here.

## The window in the game

F1 in the game opens the Art of War window ([MEITOU.md](MEITOU.md#the-art-of-war-window)). For it to show the player's own nation, the client leaves `ingame.json` in its cache folder when it starts
the game, and names it to the game in `AOW_CLIENT`: the map API's address, the player's name, where their key is kept (not the key) and the picture of the game's map
(`lib/ingame.js`). It is written again when the server's address changes while the game runs.

## Releases of the client

Push a tag `client-v<version>` (the version in `package.json`): `.github/workflows/client-release.yml` tests, packs
`ArtOfWarOnline-<version>-win-x64.zip` and `-linux-x64.zip` (one top folder holding `ArtOfWarOnline(.exe)`) and publishes them. The
setup downloads the newest non-prerelease `client-v*` release's `win-x64` zip into `%LOCALAPPDATA%\ArtOfWarOnline\client\`.
Locally: `npm run pack:win` / `npm run pack:linux` write the same zips to `dist/`.
