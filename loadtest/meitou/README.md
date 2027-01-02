# Load test of the Meitou game server

Meitou's own bot swarm against the beta's game server, on one machine. Results and what they do and do not say: [docs/platform/ONE-WORLD.md](../../docs/platform/ONE-WORLD.md#load-test-results).

```bash
node loadtest/meitou/setup.mjs                                         # ~/aow-lt from ~/aow-server (read only there): Meitou twice, a copy of the newest save, the mods
node loadtest/meitou/run.mjs --bots 50  --layout spread  --seconds 100  # ports 4030-4032; writes ~/aow-lt/out/50-spread/{result.json,server.log,bots.log}
node loadtest/meitou/run.mjs --bots 100 --layout crowded --seconds 100
```

- It starts `server/game.mjs` with its own `AOW_SERVER_HOME`, ports (`--port`, default 4030, 4031 for the console, 4032 for the mod's map API), `AOW_GAME_ARGS="--low-end --texture-quality 4"`
  and a copy of `server/beta.json` with `maxPlayers` 120 (the shipped 16 would refuse the bots). The server therefore loads the mods and the ArtOfWar mod exactly as the beta does.
- `crowded`: Meitou starts each new clan in The Hub. `spread`: the console's `tp` moves each bot's clan to a town of its own; that those towns then load is not checked (count the server log's `town <name>:` lines).
- A run stops what it has started when it ends or on SIGINT/SIGTERM, and ends early if the available memory falls under 2.5 GB or the server and bots hold more than 4 GB.
- Meitou writes `log.txt` beside its program, so the server and the bots each run from a copy of it; the beta's own is never shared or written.
- Figures come from Meitou's log lines (the `hub` line every 10 s, and the bots' line) and `/proc`. The counters in the `hub` line run on; `result.json` gives their growth over the window and their value at its end.
