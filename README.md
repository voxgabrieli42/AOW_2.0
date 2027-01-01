# Kenshi: Art Of War Online

*Warring States of the Great Desert, powered by [Meitou](https://github.com/VlcekM/MeitouClient).*

## Install

You need your own copy of Kenshi (Steam or GOG), and nothing else. The setup checks your PC, finds Kenshi, and downloads Meitou and the client.

**Windows 10 or 11**

1. Download [ArtOfWarOnline-Setup.exe](https://github.com/voxgabrieli42/AOW_2.0/releases/latest/download/ArtOfWarOnline-Setup.exe).
2. Run it. It doesn't need administrator rights. If Windows says "Windows protected your PC", click **More info**, then **Run anyway**.
3. Click **Install**. When it finishes, play from the Start menu or the desktop: **Kenshi - Art Of War Online**.

To remove it, go to Settings → Apps → Installed apps → Kenshi: Art Of War Online → Uninstall.

**Linux** (Ubuntu, Debian, Fedora, Arch, openSUSE and other distributions from 2021 on): paste this into a terminal.

```sh
sh -c "$(curl -fsSL https://github.com/voxgabrieli42/AOW_2.0/releases/latest/download/ArtOfWarOnline-Setup.sh || wget -qO- https://github.com/voxgabrieli42/AOW_2.0/releases/latest/download/ArtOfWarOnline-Setup.sh)"
```

It asks for your password if it has to install libraries. When it's done, play **Kenshi - Art Of War Online** from your app menu, or run `artofwar-online`.

To remove it, run `~/.local/share/ArtOfWarOnline/uninstall.sh`.

Both setups install for your user only. If the setup can't find Kenshi, it asks where it is. After that there is nothing to set up: the client finds the
server by itself, installs the version of Meitou and the mods that server runs (some 260 MB the first time), and keeps itself up to date. Press **Take the
field** to play. Your own Kenshi and your own mods are left as they are.
The mods are the work of other people, who gave them away: the client's **Mods** page and [docs/MODS.md](docs/MODS.md) say whose each one is.
For the details of the setup, see [client/setup](client/setup/README.md) (Windows) and [client/setup/linux](client/setup/linux/README.md) (Linux).

**One world, always running, with every player in it.** Art Of War Online turns Kenshi into a persistent war: nations rise, raise armies,
besiege towns and fall, and players join them as rulers, officers or soldiers. Everyone plays on one large server. The Kenshi world, its NPCs
and the nations of Art of War all live there, not in each player's own save. The design follows Sun Tzu's *The Art of War*: supply, terrain,
intelligence, costly sieges, and avoiding needless war.

It is built on [MeitouClient](https://github.com/VlcekM/MeitouClient), the open-source C# reimplementation of the Kenshi engine, whose
dedicated server simulates the whole world for up to 200 players and sends each one only what is near them. Art of War runs on that server as
a code mod. How it fits, what was measured, and what is left to build: [docs/ONE-WORLD.md](docs/ONE-WORLD.md).

> Not affiliated with Lo-Fi Games. Meitou is a separate project; we neither ship nor rename it.

## How it fits together

```
 Your PC                                                  The Art Of War server
 Kenshi: Art Of War Online (desktop client)               Meitou dedicated server (--server --listen, clans)
   Hall · War Table · Meitou updates      ── map API ──►    └─ ArtOfWar.Meitou: the strategic world (ArtOfWar.Core)
   Take the field ─► Meitou --connect     ◄── UDP ────►        nations, armies, law, wars, saved with the Kenshi world
                     + the same ArtOfWar.Meitou mod            shared to every player; orders checked by rank
```

- **The server is the authority.** It runs every character, town and fight, and the strategic world beside them. A player's game draws what
  the server sends and sends orders, which the server checks against that player's seat and rank.
- **One save holds both worlds**, so the Kenshi world and the nations can never disagree after a restore.
- **Same mods everywhere.** The server and every player load the same build of the Art of War mod; the desktop client and the setup keep a
  player on the server's versions.

## Where it stands

| Part | State |
|---|---|
| Strategic simulation in C# (`src/ArtOfWar.Core`) | Done: the whole simulation and its saves, checked against the Node server day by day ([docs/PORT.md](docs/PORT.md)) |
| Meitou mod (`src/ArtOfWar.Meitou`) | Runs the strategic world on the game's clock, map markers, news, the War table button, siege damage that breaches walls into ruins, each town's magistrate in person and its towers and turrets as buildings ([docs/CITIES.md](docs/CITIES.md)); on a server, sends the nations to every joined game and takes the players' orders, whether it runs them itself or shows the strategic server's; built against Meitou 0.31 ([docs/MEITOU.md](docs/MEITOU.md), [docs/SIEGE.md](docs/SIEGE.md)) |
| Desktop client (`client/desktop`) and setup (`client/setup`) | Hall (your character and nation), War Table, Places (who keeps each place, its works, garrison duty, marches, spies, the nation's horses: [docs/CITIES.md](docs/CITIES.md), [docs/SPIES.md](docs/SPIES.md), [docs/HORSES.md](docs/HORSES.md)), Battle (single combat, [docs/DUELS.md](docs/DUELS.md)), Play joins the beta server with nothing to set up; keeps Meitou and itself up to date ([docs/CLIENT.md](docs/CLIENT.md)) |
| Beta server (`server/`) | For a handful of testers: one command on a Linux machine, reached without opening a port; Meitou with the mods of `beta.json`, the nations on the game's map ([server/README.md](server/README.md)) |
| Other people's mods | Six of them work for every clan on a server, beside our own; each creator is credited in the client; how all 22 we looked at compare with Art of War ([docs/MODS.md](docs/MODS.md)) |
| One-world server | Planned: the mod on Meitou's mod API 9, the strategic view shared with every player, orders as networked commands, a supervised and backed-up server ([docs/ONE-WORLD.md](docs/ONE-WORLD.md#plan-in-order-of-risk)) |
| Node strategic server (`strategic-server`) | Still runs the strategic world the players see and its map API, told by the game server who plays ([docs/BRIDGE.md](docs/BRIDGE.md)); the reference for the port; replaced by the server mod step by step |
| Legacy client (`client/rekenshi`) | The first edition's RE_Kenshi plugin, kept for players on unmodified Kenshi; no new features |

## Rules

- **Nothing from a player is trusted beyond their seat.** Every order type has a check on the server.
- **Players connect to our server's address.** Steam is not required: Meitou's Steam transport runs as Kenshi's own App ID, which belongs to
  Lo-Fi Games, so the public server does not depend on it. Our own Steam integration (`src/ArtOfWar.Steam`) waits for our own App ID and Lo-Fi
  Games' written consent.
- **Player counts come from our server**, never from Steam.
- **A damaged save stops the server** rather than starting a new world over a live one; backups live off the machine.

## Layout

| Path | What it is |
| --- | --- |
| `ArtOfWar.slnx` | Solution for the C# projects |
| `src/ArtOfWar.Core` | The strategic simulation (`Js/` holds the JavaScript semantics it relies on; `Hosting/` runs a world inside a game) |
| `src/ArtOfWar.Meitou` | The MeitouClient code mod (`mod/` holds its manifest and settings); [GPL-3.0](src/ArtOfWar.Meitou/LICENSE), with Core and Bridge, which it is made of |
| `src/ArtOfWar.ALife` | The people of the world: persistent individuals on a shared map of places and ways, with no engine or strategic-layer dependency ([docs/ALIFE.md](docs/ALIFE.md)) |
| `src/ArtOfWar.ALife.Hosting` | Art Of War as a host of the people: the strategic world read as their map and as the state of their towns (read only) |
| `src/ArtOfWar.Bridge` | The game server's side of the bridge: tells the strategic server who plays, and reads its nations |
| `mods/meitou/` | Our other game mods: Together (other people's mods for every clan of a server), Combat Mode, Squad Tactics, SolarSystem (needs an unreleased Meitou API; not in the solution) |
| `tools/mods/` | `pack.sh` builds the packages we host; `check.mjs` compares the catalogue of mods with what their creators publish |
| `test/ArtOfWar.Bridge.Tests` | xUnit tests of the bridge, also against the real strategic server |
| `test/ArtOfWar.Core.Tests` | xUnit tests; `golden/` holds the values the Node server produced (`golden/COMMIT` says from which commit) |
| `test/ArtOfWar.ALife.Tests` | xUnit tests of the people: determinism, saves, invariants, causes, and that the strategic world is untouched |
| `tools/fixtures.sh`, `tools/trace/`, `tools/parity/` | Regenerate the goldens from the Node server; find where C# and Node part ways; check that an older version's worlds go on |
| `tools/meitou/` | `pack.sh` builds the mod folder; `Smoke/` runs the mod's system in a real Meitou world; `presence.sh` runs it beside a strategic server |
| `tools/alife/Soak` | A long run of a world of people with no game: what it came to and what it cost |
| `client/desktop/` | Kenshi: Art Of War Online, the desktop client (Electron) |
| `client/setup/` | The Windows setup (one exe) |
| `client/rekenshi/` | Legacy: the RE_Kenshi plugin (C++), its Linux and Windows installers |
| `strategic-server/` | The Node strategic server: reference for the port, and the map API until the server mod serves it |
| `server/` | The beta server: the door, the keeper of the Meitou server and the tunnel, started with one command |
| `loadtest/` | The first edition's KenshiMP load test (the measurements in `docs/DESIGN.md` §11) |
| `discord-bot/` | Crimson Caravan, the trade bot ([docs/TRADE.md](docs/TRADE.md)); `livemap/` holds the live-map Discord bot and API |
| `tools/claude-code/` | `aow-servers`, a Claude Code plugin: the `/aow` pane of the servers |
| `docs/` | [ONE-WORLD](docs/ONE-WORLD.md) (the server plan), [DESIGN](docs/DESIGN.md), [MEITOU](docs/MEITOU.md), [MODS](docs/MODS.md) (other people's mods), [CLIENT](docs/CLIENT.md), [PORT](docs/PORT.md), [NAMING](docs/NAMING.md), [SIEGE](docs/SIEGE.md), [BATTLEMAP](docs/BATTLEMAP.md), [BATTLES](docs/BATTLES.md), [DUELS](docs/DUELS.md), [CITIES](docs/CITIES.md) (works, magistrates, occupation, borders), [SPIES](docs/SPIES.md), [HORSES](docs/HORSES.md) (herds by the land, horse trainers, stables, mounted armies), [BRIDGE](docs/BRIDGE.md), [TRADE](docs/TRADE.md), [PROJECTS](docs/PROJECTS.md) (where everything lives: the older repositories and what was imported) |
| `reports/`, `research_notes/` | Research (Spanish reports, English notes) |

## Build and test

You need the .NET 11 SDK (`net11.0`, the runtime Meitou's standard builds use) and Node 18 or later.

```bash
tools/fixtures.sh              # or: tools/fixtures.sh /path/to/strategic-server
dotnet test ArtOfWar.slnx
tools/meitou/pack.sh           # the Meitou mod folder, in build/ArtOfWar
```

`src/ArtOfWar.Meitou` restores `Meitou.References` (the game release's reference assemblies) from nuget.org. Run `tools/fixtures.sh` again
whenever a ported JavaScript module changes; `TRACES="sim world" tools/fixtures.sh` regenerates only the named traces.

The other parts keep their own tests: `cd strategic-server && npm test`, `cd server && npm test`, `cd client/desktop && npm test`, `client/setup/test.sh`.

## Run a server

**For a handful of testers**, on a Linux machine, behind any router, as an ordinary user:

```bash
AOW_PUBLISH=owner/repository server/start.sh     # then copy your Kenshi folder to ~/kenshi: server/README.md
```

**For everyone**, with the mod that joins both worlds: not ready for players yet (see [where it stands](#where-it-stands)). The shape it will take, on a Linux
machine with a copy of Kenshi:

```bash
# 1. The strategic server: the nations, and the map API the players' clients read (TCP 4043)
cd strategic-server && npm ci && npm run build && MAP_HOST=0.0.0.0 DATA_DIR=/srv/aow/strategic node src/server.js   # under your service manager
sudo install -o 1000 -m 400 /srv/aow/strategic/bridge.key /srv/aow/game-bridge.key   # for the game server: its container runs as uid 1000

# 2. The game server (UDP 27015)
tools/meitou/pack.sh                                   # the mod, copied into the Kenshi install's mods and enabled in mods.cfg
docker run -d --name aow --restart unless-stopped --network host \
  -v /srv/kenshi:/kenshi:ro -v aow-data:/data -v /srv/aow/game-bridge.key:/run/aow.key:ro -e AOW_BRIDGE_KEYFILE=/run/aow.key \
  -e MEITOU_ADMIN_PASSWORD=... -e MEITOU_RCON_PASSWORD=... \
  ghcr.io/vlcekm/meitou-server:<version> --player-mode clans --max-players 200 --freeze-offline --no-offline-raids --rcon-port 27016
```

`--network host` is what lets the game server reach the bridge, which listens on this machine only. Only TCP 4043 and UDP 27015 are for players: the
strategic server's dashboard (4040) has controls and no login, and its bridge (4042) is for game servers. The map API is plain HTTP, so the
players' keys cross the network in the clear: put it behind TLS or on a private network.

Without Docker: unpack the release's `Meitou-<version>-linux-x64.zip` and run
`KENSHI_PATH=/srv/kenshi MEITOU_DATA_DIR=/srv/aow/meitou ./MeitouClient --server --no-gpu --listen 27015 ...` with the same variables.

Stop it with RCON `stop`, which saves first; `docker stop` alone loses the play since the last autosave.

## Licences

The repository has no licence yet. The mod links MeitouClient's assemblies (GPL-3.0-or-later), so the mod as distributed must be offered under
GPL-compatible terms. Third-party clones studied during the research are listed in `research/SOURCES.md` and not redistributed.
