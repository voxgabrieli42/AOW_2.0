# The beta server

A server for a handful of testers, started with one command and reached by players who set up nothing. It is not the final server
([docs/platform/ONE-WORLD.md](../docs/platform/ONE-WORLD.md)): it runs on one machine, for up to 16 players, and the Kenshi world and the nations hardly touch yet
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
(`AOW_MAP_LISTEN`; [docs/platform/MEITOU.md](../docs/platform/MEITOU.md#on-a-server)). Without that line a fifth program, `aow-strategic` (`strategic-server/`, ports 4050, 4052 and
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
  their creators' own releases (`mods.mjs`; [docs/platform/MODS.md](../docs/platform/MODS.md)). Meitou refuses a player whose mods are not the server's, so the door tells the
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
- **Backups** go to a folder on the same machine unless `AOW_BACKUP_DIR` or `AOW_BACKUP_RSYNC` points elsewhere, and nothing sets that up by itself: until it does, a lost disk loses the world ([Backups and restore](#backups-and-restore)).

## Backups and restore

**What is saved.** Every folder of `~/aow-server/game/save` (the newest save, Meitou's three autosaves, the shutdown save). The mod world, the nations, is in each of them as
`meitou-mods/art-of-war.dat`, so one copy holds both worlds and they cannot disagree after a restore. Not saved: the passwords and keys in `data/`, the caches, Kenshi and the mods.

**When.** `aow-game` makes a backup every hour (`AOW_BACKUP_EVERY`, minutes; 0 for none), right after its own `save beta` through the console. By hand: `node server/backup.mjs`
(saves through the console first if the game server is up).

**Where.** `AOW_BACKUP_DIR`, default `~/aow-server-backups`; that is the second place and may be a mounted remote disk. `AOW_BACKUP_RSYNC=user@host:dir` also mirrors the folder
there after every backup (`rsync -a --delete` of the `hourly/` and `daily/` folders only, so nothing else at the target is removed; the target must not start with `-`, a local folder is made if its parent exists, a `host:dir` must exist; a failure is logged and does not undo the backup). The same machine's disk is not off the machine: **point one of the two at
another machine before the server holds anything that matters.**

```
<dir>/hourly/20261230T091530Z/     kept 2 days (48 hours back); the newest three of each kind are never pruned, and nothing is pruned while the clock is behind a copy
<dir>/daily/20261230/              the day's first one, kept 14 days
    save/<folders>/…   manifest.json (every file: size, SHA-256, time)   SHA256SUMS (`sha256sum -c SHA256SUMS` in the folder checks it)
```

- **Never while Meitou writes.** The copy follows a save of the keeper's own, whose command waits until the save is written. Meitou's autosave (every 10 minutes) can still land during
  the copy, so each save folder is looked at before and after it (files, sizes, times); one that changed is copied again, and left out, and told, if it keeps changing. A backup
  without the newest save (`beta`) is no backup and is not made. A copy is made as `.partial-…` and renamed when whole.
- `node server/backup.mjs list`, `node server/backup.mjs verify [hourly/<name>]`.

**Restore.** `node server/restore.mjs latest` (or `hourly/<name>`, `daily/<name>`, a backup folder; `--wait` until the game server is up again).

1. The backup is read against its checksums and copied beside the saves and read again: a damaged one changes nothing.
2. The keeper is held (the file `data/hold`, which starts with the restore's pid: a hold whose pid is gone is removed by the keeper, one made by hand stays until removed; a second restore refuses while one is there) so that it does not start the game server, which is stopped through its console: `stop` saves first.
3. The saves are set aside as `~/aow-server/game/save-aside-<time>`, never deleted (delete them yourself once the restored world is the one you want), and the copy takes their place with its file times,
   so the newest save is still the newest.
4. The keeper is let go and starts the game server from the newest save, which is the backup's. Without a keeper, start it with `server/start.sh`.

Both ends are pluggable for tests (`restore({ stop, release })`); no pm2 is involved.

**Tested.**
- `npm test` has stand-ins for the game server: the copy and its checksums, retention against an injected clock (20 days of hourly backups leave 49 hourly and 14 daily), a save being written
  (a separate process rewriting it) is never copied, the rsync mirror, a restore that sets aside and keeps, one that refuses a damaged backup or a game that will not stop, and a keeper with a game server
  taking a backup, being stopped through its console, held, and starting again from the restored save.
- **A real run**, 2026-12-30, on a throwaway Meitou 0.31.1 server of our own (a copy of the beta's newest save, own data folder, ports 4030 to 4032, the beta's mods): `server/prove-restore.mjs`
  noted day 6 01:33 and the mod world (read back with `StrategicHost.Read`, `tools/meitou/ReadWorld`: day 9087 of the strategic world, 18 nations, state hash `bcf44864aa05d192`), made a backup, ran the world on
  (game day 8 02:16, strategic day 9135, 22 nations), restored, and the game server came up again at day 6 01:33; the mod world read from its next save was the same (9087, 18 nations, the same hash, and the same hash again after 30 more days stepped from both).
  Not tested: an rsync target on another machine, a restore with players connected, and a backup taken during a real autosave (only a writer of our own).

## Tests

`cd server && npm ci && npm test` (the door, the copy of Kenshi, the keeper, the tunnel, backups and restore, with stand-ins; ports 4060 to 4099, or the range in `AOW_TEST_PORTS=4033-4039`).
`client/desktop/scripts/e2e-beta.mjs` runs the packaged client against this door and a real strategic server.
