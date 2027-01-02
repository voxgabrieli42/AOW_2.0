# One world: every player on one server

Status: plan and feasibility, 2026-12-15; steps 1 to 3 built and run headless 2026-12-30 (step 3: [MEITOU.md](MEITOU.md#orders-from-inside-the-game)). Nothing in this document has run for real players yet; every figure says where it comes from.

**The aim.** Kenshi: Art Of War Online plays like an MMO: there is one world, it runs all the time, and every player is in it at once. Nations,
armies, wars, towns and every NPC live on one large, robust server, not in each player's own save.

**The verdict.** Feasible now for up to 200 players on one server, because MeitouClient has gained what we were missing: an authoritative
dedicated server that simulates the whole Kenshi world and sends each player only what is near them. Art of War rides on it as a code mod
that runs on the server. More than 200 players at once in one Kenshi world is not possible without engine work: 200 is a hard limit in
Meitou, and nobody has measured more than 100. Past 200 the path is one shared strategic world over several Meitou servers ("shards").

## What changed: Meitou has a dedicated server

When the first edition was designed, the only Kenshi multiplayer was the KenshiMP line on RE_Kenshi, and our own load test showed that it
cannot be the base of a large world (`docs/genesis/DESIGN.md` §11): a hard cap of 16 players, clients that own their characters' positions, the first
client simulating every NPC, every entity sent to every client every tick, and players dropping at about 100 bots. In November 2026 Meitou's
maintainer still called multiplayer "kinda far off" ([MeitouClient #749](https://github.com/VlcekM/MeitouClient/issues/749)).

That is out of date. MeitouClient v0.30.1 (master of 2026-12-15) ships multiplayer with a dedicated server. All of the following is from its
own documentation (`docs/dedicated-server.md`, `docs/replication.md`, `docs/simulation.md`, `docs/modding.md`):

| | Meitou's dedicated server |
|---|---|
| Start | `--server --no-gpu --listen 27015` (UDP; `--transport tcp` or `steam` too). A Docker image, `ghcr.io/vlcekm/meitou-server:<version>`, takes the Kenshi install read-only on `/kenshi` and the saves, logs and caches on `/data`. |
| Authority | The server runs the one world: every character, NPC, town, fight and path. A joined game (`--connect host:port`) has no world of its own: it draws the frames the server sends and sends commands, which the server checks against the sender's seat. |
| Players | `--player-mode clans`: each player founds a clan of their own (or `coop`: all play one faction). `--max-players` up to **200** (`HubSettings.MostPlayers`, a constant). Offline players' characters leave the world; `--freeze-offline` and `--no-offline-raids` protect their bases. |
| What a player is sent | The zones in a 3x3 block round their view and round each of their squads, as keyframes then deltas (42 bytes a character a send), 15 Hz by default, packed with Brotli; a slow link gets every 2nd, 3rd... send instead of drops. |
| Scaling | Simulation on all cores but two (at most 16); NPCs far from every player step at 10 Hz or 3.75 Hz; path searches shared fairly between players. |
| Identity | Each game has its own key (ECDSA P-256), proven on every join; the identity is `key_<hash>`, or `steam_<SteamID64>` over Steam's transport. An allowlist, kicks, bans and mutes; "Give a faction" moves a player who lost their key back onto their clan. |
| Running it | Autosave every 10 minutes of play; RCON (Source protocol) and a web console with a live player map, chat, moderation and a character history in SQLite. |
| Mods | Server and clients must load the same mods, byte for byte, code mods included (checked at join; a mismatch is refused with the list of differences). A server never sends a client a DLL. A code mod can register **networked commands** (client to server) and **networked snapshot extras** (server to every client): mod API 9. |

**Measured by Meitou** (bots on one machine, not real players; `docs/replication.md`, "Capture and encode" and "UDP transport"):

| Bots, clans mode | World tick | Capture + encode | Sent to each client |
|---|---|---|---|
| 20 | 4.2 ms | 1.1 + 1.4 ms | 22 KB/s |
| 100 | 6.4 ms | 3.8 + 2.9 ms | 43 KB/s |

The tick budget at 30 Hz is 33 ms. With 100 players and 3,000 extra characters a Debug build took 28 to 57 ms a tick on a busy 12-core
machine, so a crowded world is close to the edge. Under 50 ms of delay with 1% loss, the worst gap between frames a bot saw doubled (136 to
262 ms); at 5% loss it reached 792 ms. A real player at about 400 ms saw characters flicker before the send pacing was added.

**Compared with the first edition's sync server** (our own load test, `docs/genesis/DESIGN.md` §11.2, 104 bots on loopback): the KenshiMP server sent
117 to 170 KB/s to each client and still dropped players or delivered only 11 to 69% of the updates; Meitou sends 43 KB/s to each of 100 and
applies every frame. Meitou already does what §11.2 recommended: updates by zone, deltas, and a per-client budget.

## How Art of War fits on that server

```
 Player's PC                                         The server (Linux, Kenshi install read-only)
 ┌───────────────────────────────┐                   ┌──────────────────────────────────────────────┐
 │ Kenshi: Art Of War Online      │  artofwar://       │ Meitou --server --listen 27015 --player-mode  │
 │ (desktop client: Hall, War     │ ─────────────┐    │ clans                                         │
 │ Table, Meitou updates)         │              │    │  ├─ the Kenshi world: NPCs, towns, fights     │
 │        │ Take the field         │              │    │  └─ ArtOfWar.Meitou (code mod)               │
 │        ▼                        │   UDP 27015  │    │       ├─ ArtOfWar.Core: nations, armies, law │
 │ Meitou --connect host:27015    │ ◄──────────► │    │       ├─ networked extra: StrategicView ───► every client's map and notices
 │  + the same ArtOfWar.Meitou    │  frames,     │    │       └─ networked commands ◄── orders, court, war table
 │    (map, notices, War table)   │  commands    │    │  the save holds both worlds (IModSaveData)    │
 └───────────────────────────────┘              │    └──────────────────────────────────────────────┘
                                                 │                    │ map API (HTTP 4043)
                                                 └───────────────────►│ /v1/map, /v1/table, /v1/me
```

- **The strategic world runs only on the server.** `StrategicSystem` already runs `ArtOfWar.Core` on the game's clock and keeps it in the game
  save (`docs/platform/MEITOU.md`). On a server that is one world for everyone, saved in the same file as the Kenshi world, so the two can never
  disagree after a restore.
- **Every player sees it through a networked snapshot extra.** Today `WarMap` and `Notices` read `WorldSnapshot.Extra<StrategicView>()`. A joined
  game has no world, so that extra is empty there until the mod registers a codec for it (`RegisterSnapshotExtra`, API 9). This is the first
  piece of work: without it a player on the server sees Kenshi but no nations.
- **Players act through networked commands.** Orders to armies, the court, laws and the war table become `RegisterCommand` types. The server
  reads the seat from the connection, never from the payload, and our `allow` check asks `Hierarchy` whether that player's rank may give the
  order. The 101 player orders already ported and checked against Node (`Hierarchy.IssueOrder`) are the rules.
- **A player is a Meitou clan and a member of a nation.** The seat's identity (`key_...` or `steam_...`) is the account; the clan is their
  characters; the strategic `Hierarchy` member is their rank. Tying a clan to a member is the second piece of work.
- **The map API moves next to the server.** The desktop client and the web map read `/v1/map`, `/v1/table` and `/v1/me` from the Node server
  when the nations are there. On the one-world server the mod serves them itself, from the world it runs. The Node server stays the reference for the port.
- **The strategic world may also stay on the Node server**, and the Meitou server's mod then only shows it and tells it who plays
  ([BRIDGE.md](BRIDGE.md#a-meitou-servers-side)). Such a server runs no strategic world of its own, so there is still only one. The Hall and the War
  Table work against it.
- **Mod parity is a release rule.** The server and every player must run the same build of `ArtOfWar.Meitou` and the same `mods.cfg`. The
  setup and the desktop client install the `mod-v<version>` that the server runs; the server's version is published with its address.

## The rules we follow

These are the rules of Meitou's server integration, plus the ones our own Steam research set (`docs/genesis/reports/Viabilidad de Art Of War Online.md` on
the `worktree-kenshi-client-integration` branch, and `src/ArtOfWar.Steam`, reserved for that work).

1. **The server is the authority.** Nothing a player's game sends is trusted beyond its seat: every new command type has an `allow` check.
2. **Same mods on both sides.** No player-specific or server-only code that changes the simulation's data or code.
3. **Players connect to our address over UDP**, with their game's key as their identity. Steam is optional: Meitou's Steam transport, lobbies
   and invites run as Kenshi's App ID 233860, which belongs to Lo-Fi Games. Our report found that using another developer's App ID has no
   clear permission, so the public server does not depend on it, and an `ArtOfWar.Steam` with our own App ID needs Lo-Fi Games' written
   consent first.
4. **The player count comes from our server**, never from Steam (Steam's figure for 233860 counts everyone playing Kenshi).
5. **Our name and art stay clear of Lo-Fi's marks** as the report advises; `docs/genesis/NAMING.md` holds the current names.

## What "robust" takes

| Risk | Today | Needed |
|---|---|---|
| Losing play on a stop | Meitou autosaves every 10 minutes; `docker stop` (SIGTERM) exits **without saving** | Stop only through RCON `stop` (saves first); a timed RCON `save` every few minutes; a supervisor that restarts it (`--restart unless-stopped`) |
| A damaged save | Kept as `autosave0`-`2` on the volume; the Node server renames a bad `world.json` and **starts a new world** | **Done** except the machine: hourly copies kept 2 days and daily ones 14, with checksums, and a restore that sets the saves aside, tested on a real server ([server/README.md](../../server/README.md#backups-and-restore)). The target is a folder or an rsync address: a second machine is still to be set up |
| A bad AOW save | The mod logs it and starts a new strategic world | **Done** for a server that serves its nations: it runs without any, says so, and its saves keep the bad data |
| Crowding | 100 bots spread out fit; a town full of players is unmeasured | **Measured** with 50 and 100 bots in one town, the mod on (the spread runs may not have loaded the bots' towns: [results](#load-test-results)); 200 not tried, and bots are not players |
| Eavesdropping | UDP and TCP are in the clear (Meitou's own note); only Steam's transport is encrypted | Accept for now and say so; never send passwords over the game link (the map API uses TLS) |
| Version drift | A client of another game or mod version is refused with the reason | The client updates Meitou and the mod to the server's versions before Play |

**Where it runs.** Not on the shared staging host: it has no Docker, opens only ports 4000-4099, and has 12 GB of memory where Meitou's example
gives the container 28 GB and 10 cores. The world server wants a machine of our own (a dedicated server or a large VPS) with a copy of Kenshi
on it. Traffic, worked out from Meitou's 43 KB/s a client and not measured with our mod: about 4 MB/s at 100 players and 9 MB/s at 200, so
about 11 to 22 TB a month if the server were full day and night.

## Load test results

Measured 2026-12-30 with `loadtest/meitou/run.mjs`: Meitou 0.31.1 `--server --no-gpu --low-end --texture-quality 4 --transport tcp`, started by `server/game.mjs` exactly as the beta runs it (the same eight mods and
ArtOfWar 0.8.0, the same arguments), from a copy of the beta's newest save, on the shared staging host (8 cores, 16 GB, the beta idle beside it). Meitou's bot swarm
(`MeitouClient --connect tcp://127.0.0.1:<port> --bots n`) ran in another process on the same machine. Each run began from a fresh copy of the save, waited 30 s for the bots to settle, and measured 100 s
(10 of the server's own 10-second `hub` log lines; the bots' own line for KB/s, frames and failures; `/proc` for memory and CPU).
**These are bots on the same machine, not players over the internet.** A bot gives an order about every 6 s and mostly stands where it starts, so the load per client is well below a player's:
the 1.4 to 2.5 KB/s a client here is far under Meitou's own 22 to 43 KB/s (table above), measured in a world with 3,000 extra characters. Read these as what the server costs with the clients connected, not as its limit.

- **Crowded**: Meitou starts every new clan in The Hub, so the bots are all in that one town and nothing had to be done for it.
- **Spread**: each bot's clan was moved with the console's `tp` to a town of its own (the map has 261). Whether those towns then loaded was **not checked** (the server log's `town <name>:` lines were not counted). A later observation on the same Meitou build saw a bot moved with `tp` leave its town unloaded, only the towns round the save's camera focus loading, so these runs may have loaded no more of the world than the crowded ones, which fits their equal cost.

| Bots, layout | World tick, ms | Capture / encode, ms | KB/s a client | Skipped sends in 100 s | Frames failed | Server RSS peak | CPU, % of one core (server / bots) |
|---|---|---|---|---|---|---|---|
| 50, spread | 3.3 (max 3.8) | 7.3 (max 32) / 7.6 (max 32) | 1.4 (worst line 1.6) | 1 of 1,341 sends | 0 | 2.26 GB | 73 / 8 |
| 50, crowded | 3.7 (max 4.9) | 7.8 (max 36) / 8.2 (max 34) | 2.5 (worst line 11.4, the first keyframes) | 2 of 1,341 | 0 | 2.23 GB | 73 / 12 |
| 100, spread | 4.8 (max 5.4) | 14.9 (max 48) / 11.5 (max 45) | 1.4 (worst line 1.5) | 11 of 1,337 | 0 | 2.54 GB | 124 / 14 |
| 100, crowded | 4.9 (max 6.6) | 15.2 (max 46) / 11.5 (max 44) | 1.4 (worst line 1.6) | 10 of 1,338 | 0 | 2.30 GB | 121 / 28 |

Means over the window unless a max is given. "Sends" are the server's send rounds (15 a second); a skipped send is one a slow link got fewer of; Meitou's counter stood at 40 to 56 by the end of each run, most of it from before the window, while the bots joined.
Nobody was refused, closed or dropped, and none of the runs came near the memory limits (the lowest memory available was 7.0 GB; the runs would have stopped under 2.5 GB, or with the server and bots over 4 GB).

- The tick budget at 30 Hz is 33 ms: the world tick stays at 3 to 7 ms; capture and encode, which Meitou does for the clients, grow with their number (about 15 + 12 ms at 100, as against Meitou's own 3.8 + 2.9 ms, which was measured on another machine and another world; the reason was not looked into).
- Crowding made no difference that these bots can show. Whether a town with 100 *players* fighting does is still not measured.
- **200 bots were not run.** This machine cannot take them within its limits: 100 bots already held the server and the bots at 3.1 GB of the 4 GB this work may use, the beta runs beside them, and the cores are shared. 200 is Meitou's own hard limit, and nobody has measured more than 100, here or by Meitou. Going from 50 to 100 bots took the server's CPU from 73 to 124% of a core and its memory from 2.2 to 2.5 GB; that is not a forecast for 200.
- The server's log of each run, the bots' log and `result.json` are kept out of the repository; `run.mjs` makes them again.

## Beyond 200: one strategic world, several Kenshi servers

Meitou caps a server at 200 seats, and one Kenshi world on one machine is the limit of its design. An MMO with more players at once needs
several Meitou servers, each a full copy of the Kenshi map with its own NPCs. What they can share is the strategic world: one set of nations,
armies, wars and markets, run by an `ArtOfWar.Server` that every shard's mod talks to (the bridge protocol of `docs/platform/BRIDGE.md` already does
this between a game server and the strategic server, outage and resync included). A player lives on one shard; the nation they serve is on all
of them. This is a later stage, and only worth starting once one server is regularly full.

## Plan, in order of risk

| Step | Work | Done when |
|---|---|---|
| 1. Mod on API 9: **done** 2026-12-16 | `Meitou.References` 0.31.1, `apiVersion` 9 | The mod loads in a `--server --no-gpu` world and in a joined game |
| 2. Shared view: **done**, not yet seen on a screen | `StrategicView` as a networked snapshot extra; `WarMap`, `Notices` and the report read it on a joined game | A joined game shows the server's nations, armies and news |
| 3. Orders: **done** 2026-12-30; the window not yet seen on a screen, and promote-then-march run in Smoke and the tests, not between two game processes | Player orders and the war table as networked commands with rank checks; a clan tied to a nation member ([MEITOU.md](MEITOU.md#orders-from-inside-the-game)) | A player joins a nation, rises, and marches an army from inside the game |
| 4. Robust server: **done** 2026-12-30, except a second machine | The keeper (pm2) saves every 5 minutes and stops through RCON; hourly and daily backups with checksums to `AOW_BACKUP_DIR` or an rsync target; `server/restore.mjs`, tested with stand-ins and on a real throwaway server (same game day, same mod world read back by `StrategicHost.Read`); the bad-save rule. No container (no Docker on the host) | Killing the server loses at most five minutes of play; a lost disk loses nothing once a second machine is the target (not set up) |
| 5. Map API from the world: **done** 2026-12-17 | `/v1/map`, `/v1/table`, `/v1/me` from the server's world, over TLS ([MEITOU.md](MEITOU.md#on-a-server)) | The desktop client's Hall and War Table show the live server |
| 6. Load test: **50 and 100 bots done** 2026-12-30, 200 not run | Meitou's bot swarm (`--connect --bots n`) against our server with the mod on, spread and crowded (`loadtest/meitou/`) | Figures for 50 and 100 bots [below](#load-test-results); 200 does not fit this machine and was not tried |
| 7. Public opening | Server address and versions published; allowlist for a closed test first | A closed test of 20 to 50 players |
| 8. Shards (later) | `ArtOfWar.Server` as the shared strategic world for several Meitou servers | Only when one server is regularly full |

## Open questions

- Steam identities (`steam_<id>`) are marked untested in Meitou's own docs; key files are what has been verified. Losing a key file means a new
  clan until an admin gives the old one back.
- How a strategic battle and a real Kenshi fight meet (`docs/mechanics/BATTLES.md`) is still open; on one server both are in the same process, which
  should make it easier, but nothing is designed yet.
- Meitou is GPL-3.0-or-later. Running it on our server is fine; distributing the mod alongside it needs GPL-compatible terms (`docs/platform/MEITOU.md`,
  "Licence"). The repository still has no licence.
- Meitou moves fast (protocol and API versions change between releases). The server and the mod must be upgraded together, and the mod pinned to
  the release it was built for.
