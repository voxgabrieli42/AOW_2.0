# The beta server

A server for a handful of testers, started with one command and reached by players who set up nothing. It is not the final server
([docs/ONE-WORLD.md](../docs/ONE-WORLD.md)): it runs on one machine, for up to 16 players, and the Kenshi world and the nations hardly touch yet
([what is missing](#what-is-missing)).

## Start it

On a 64-bit Linux machine with Node 18.19 or later, as an ordinary user. No root, no open ports, no configuration.

```bash
git clone https://github.com/voxgabrieli42/AOW_2.0.git && cd AOW_2.0
AOW_PUBLISH=owner/repository server/start.sh
```

It installs pm2 and cloudflared in `~/.local` if they are missing, starts its programs and prints the address. `AOW_PUBLISH` names the GitHub
repository whose `beta-server` release tells the players' clients where the server is; it needs `gh`, signed in to an account that may write there.
Clients look on this repository (`client/desktop/lib/server.js`), so a server published elsewhere is found only by a client built for it. Without
`AOW_PUBLISH` the server runs, and only a client given the address finds it.

**The game server needs a copy of Kenshi**, because Meitou reads its data. Put the whole folder in `~/kenshi`, from the computer that has the game:

```bash
rsync -a --info=progress2 ~/.steam/steam/steamapps/common/Kenshi/ user@machine:kenshi/                     # Linux
scp -r "C:\Program Files (x86)\Steam\steamapps\common\Kenshi" user@machine:kenshi                          # Windows
```

Nothing else: the server sees it arrive, waits until it stops growing, installs Meitou and starts. If the copy breaks off, run the same `rsync` again: it goes on
from where it was, and the server starts again from the whole copy. Until then there are no nations either, unless they are the
strategic server's ([below](#whose-nations)).

## What runs

| pm2 name | What it does | Listens on |
|---|---|---|
| `aow-gate` | The one door: the map API and the game, and nothing else of the machine (`gate.mjs`) | 4054 |
| `aow-game` | Keeps the Meitou server: installs the version and the mods in `beta.json`, starts it, saves every five minutes, starts it again when it falls (`game.mjs`). The nations and the map API are in it | 4055 game, 4056 console, 4053 map API |
| `aow-tunnel` | Keeps a cloudflared tunnel to the door, and publishes its address (`tunnel.mjs`) | 4057 cloudflared's metrics |

All of them on 127.0.0.1 only. The world, the game's saves and the passwords are in `~/aow-server` (`AOW_SERVER_HOME`); the ports can be changed
(`config.mjs`).

```
 A player's computer                                            The server, behind any router
 the client ── https ────────────────► Cloudflare ─ tunnel ─► aow-gate ─► /v1/…   Meitou, our mod: the nations
   └ relay 127.0.0.1 ── wss /play ───►                                 └► /play   Meitou --listen, TCP: the game
       ▲
     Meitou --connect 127.0.0.1
```

### Whose nations

`"world": "mod"` in `beta.json` has the nations live in the game, beside the Kenshi world and in the same save, and our mod answers the clients
(`AOW_MAP_LISTEN`; [docs/MEITOU.md](../docs/MEITOU.md#on-a-server)). Without that line a fifth program, `aow-strategic` (`strategic-server/`, ports 4050, 4052 and
4053), has them, and the mod only shows them.

- **Changing to the mod** loses nobody's nation: the first start takes up the world the strategic server kept in `~/aow-server/data/world.json`, with its players and
  their keys. From then on it is in the game's saves, and that file stays as it was.
- **Changing back** goes on from that old file: what happened in the mod's world is not in it.
- **A world that cannot be read is never replaced.** The game then runs without nations, its log says why, and its saves keep what could not be read.
- **The days** pass with the game: one for each hour in Kenshi, about 109 seconds, and none while nobody plays. The strategic server makes one every ten seconds, always.

- **Why a tunnel.** The machine needs no public address and nobody opens a port, at either end. The game crosses it as a WebSocket. Measured with
  Meitou 0.31.1's own client and server code and a small made-up world: 8 players at once got about 15 updates a second each, as on the machine itself.
- **Its address changes** whenever cloudflared starts again. The new one is checked from outside and published within a minute. GitHub
  went on serving the old file for two more when that was measured; clients look again every 15 seconds while the server does not answer.
- **The mods** in `beta.json` (`mods`, names from the client's catalogue) are installed beside the copy of Kenshi, in `~/aow-server/kenshi-with-mods`, from
  their creators' own releases (`mods.mjs`; [docs/MODS.md](../docs/MODS.md)). Meitou refuses a player whose mods are not the server's, so the door tells the
  clients which they are and every client fetches the same files. Without a list the server has none, and the clients play without any.
- **The passwords** of the game's console and of its administrator are made on the first start (`~/aow-server/data/*.password`, for this user only).

## Every day

```bash
pm2 logs aow-game                                  # or aow-gate, aow-tunnel
node server/console.mjs players                    # the game's console: players, say …, kick …, ban …, save, help
node server/console.mjs say Ten minutes to the restart
git pull && server/start.sh                        # update; the world and the game are saved first, and whoever plays is cut off
pm2 stop aow-game aow-gate aow-tunnel              # stop it all; aow-game saves before it stops
```

- **Another Meitou version**: change `meitou` in `beta.json` and run `server/start.sh`. Players' clients install the same one by themselves.
- **Other mods**: change `mods` in `beta.json` and run `server/start.sh`. The world goes on: a save made without a mod loads with it. A client knows only the
  mods of its own catalogue, so release the client first when one is new to it.
- **It goes on from its own newest save.** One that does not load is passed over for the one before it, and it never begins a new world over an old one:
  if none loads, it says so and waits. The saves are in `~/aow-server/game/save`.
- **Memory**: Meitou's documentation measures 1.9 GB for a server started this way. Its heap may grow to 5 GB, and past 7 GB in all it is saved and started again.
- **After a reboot** pm2 brings it back if `pm2 startup` was ever set up for the user.

## What is missing

- **The Kenshi world and the nations hardly touch.** The nations hold Kenshi's own towns on the game's map, with their borders, and are in its notices, and
  that is all so far: the towns themselves keep their Kenshi rulers, no army walks the desert, no siege breaches a wall, and what players do in Kenshi does not move the war. They lead their nation from the client's Hall and War Table,
  or with `nation` in the game's console.
- **Not yet in the mod's world**: the end of a season (it is shown, and nothing happens on that day), the players' market and the council.
  A world with a market is not taken up.
- **A cut link ends the game** that was open; the player presses *Take the field* again. The tunnel that measured it longest lost its link twice in four days, for
  two seconds each.
- **The same Kenshi.** Meitou compares the core data files, so a player with another edition of Kenshi than the server's copy may be refused, and the game says why.
- **Backups** are the game's own saves and Meitou's autosaves, on the same disk.

## Tests

`cd server && npm ci && npm test` (the door, the copy of Kenshi, the keeper, the tunnel, with stand-ins; ports 4060 to 4099).
`client/desktop/scripts/e2e-beta.mjs` runs the packaged client against this door and a real strategic server.
