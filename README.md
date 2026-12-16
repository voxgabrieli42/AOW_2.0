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

Both setups install for your user only and keep Meitou up to date. If the setup can't find Kenshi, it asks where it is.
For the details, see [client/setup](client/setup/README.md) (Windows) and [client/setup/linux](client/setup/linux/README.md) (Linux).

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
| Meitou mod (`src/ArtOfWar.Meitou`) | Runs the strategic world on the game's clock, map markers, news, the War table button, siege damage that breaches walls into ruins; single player only, built against Meitou 0.28 ([docs/MEITOU.md](docs/MEITOU.md), [docs/SIEGE.md](docs/SIEGE.md)) |
| Desktop client (`client/desktop`) and setup (`client/setup`) | Hall, War Table, Meitou updates, Play joins a Meitou server ([docs/CLIENT.md](docs/CLIENT.md)) |
| One-world server | Planned: the mod on Meitou's mod API 9, the strategic view shared with every player, orders as networked commands, a supervised and backed-up server ([docs/ONE-WORLD.md](docs/ONE-WORLD.md#plan-in-order-of-risk)) |
| Node strategic server (`strategic-server`) | Still runs the live map API and is the reference for the port; replaced by the server mod step by step |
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
| `src/ArtOfWar.Meitou` | The MeitouClient code mod (`mod/` holds its manifest and settings) |
| `test/ArtOfWar.Core.Tests` | xUnit tests; `golden/` holds the values the Node server produced (`golden/COMMIT` says from which commit) |
| `tools/fixtures.sh`, `tools/trace/`, `tools/parity/` | Regenerate the goldens from the Node server; find where C# and Node part ways |
| `tools/meitou/` | `pack.sh` builds the mod folder; `Smoke/` runs the mod's system in a real Meitou world |
| `client/desktop/` | Kenshi: Art Of War Online, the desktop client (Electron) |
| `client/setup/` | The Windows setup (one exe) |
| `client/rekenshi/` | Legacy: the RE_Kenshi plugin (C++), its Linux and Windows installers |
| `strategic-server/` | The Node strategic server: reference for the port, and the map API until the server mod serves it |
| `loadtest/` | The first edition's KenshiMP load test (the measurements in `docs/DESIGN.md` §11) |
| `discord-bot/` | Crimson Caravan, the trade bot ([docs/TRADE.md](docs/TRADE.md)) |
| `docs/` | [ONE-WORLD](docs/ONE-WORLD.md) (the server plan), [DESIGN](docs/DESIGN.md), [MEITOU](docs/MEITOU.md), [CLIENT](docs/CLIENT.md), [PORT](docs/PORT.md), [NAMING](docs/NAMING.md), [SIEGE](docs/SIEGE.md), [BATTLEMAP](docs/BATTLEMAP.md), [BATTLES](docs/BATTLES.md), [BRIDGE](docs/BRIDGE.md), [TRADE](docs/TRADE.md) |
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

The other parts keep their own tests: `cd strategic-server && npm test`, `cd client/desktop && npm test`, `client/setup/test.sh`.

## Run a server

Not ready for players yet (see [where it stands](#where-it-stands)). The shape it will take, on a Linux machine with a copy of Kenshi:

```bash
tools/meitou/pack.sh                                   # the mod, copied into the Kenshi install's mods and enabled in mods.cfg
docker run -d --name aow --restart unless-stopped -p 27015:27015/udp \
  -v /srv/kenshi:/kenshi:ro -v aow-data:/data -e MEITOU_ADMIN_PASSWORD=... -e MEITOU_RCON_PASSWORD=... \
  ghcr.io/vlcekm/meitou-server:<version> --player-mode clans --max-players 200 --freeze-offline --no-offline-raids --rcon-port 27016
```

Stop it with RCON `stop`, which saves first; `docker stop` alone loses the play since the last autosave.

## Licences

The repository has no licence yet. The mod links MeitouClient's assemblies (GPL-3.0-or-later), so the mod as distributed must be offered under
GPL-compatible terms. Third-party clones studied during the research are listed in `research/SOURCES.md` and not redistributed.
