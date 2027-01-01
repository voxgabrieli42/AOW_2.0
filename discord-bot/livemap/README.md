# Live-map Discord bot

The Discord bot of the Art of War Kenshi server plus the live-map API it reads. It was developed outside this repository (as `kenshi-discord-bot`) and is imported here as-is, apart from the secret clean-up below. It is a separate program from the Crimson Caravan trade bot one folder up (`discord-bot/`, `ws` only); the two share no code, so this lives in its own folder with its own `package.json`.

| Part | Files | Runs as |
|---|---|---|
| Slash-command bot (discord.js 14) | `bot.js`, `commands/`, `events/`, `deploy-commands.js` | `node bot.js` |
| Live-map API (express) | `api-start.js`, `api-server.js`, `livemap.js`, `visual-map.js`, `routes.js` | `node api-start.js` (port `PORT`, default 4010) |
| C++ live-map poster (DPP) | `cpp/`, `run-livemap-cpp.sh` | `cpp/build_bot.sh`, then `run-livemap-cpp.sh` |
| Discord rich-presence helper | `rich-presence/aow_presence.cpp` | built by hand |
| pm2 layout | `ecosystem.config.cjs` | `livemap-api`, `livemap-bot` |

The original Spanish README is `README.es.md`. Not measured here: nothing in this folder was run or built for the import.

## Setup

```bash
cd discord-bot/livemap
npm install
cp .env.example .env     # fill in your own values; .env is git-ignored
node deploy-commands.js  # registers the slash commands
node bot.js
```

## Environment variables

Nothing secret is stored in the repository. Hard-coded values in the original were replaced by these variables.

| Variable | Used by | Meaning |
|---|---|---|
| `DISCORD_TOKEN` | `bot.js`, `deploy-commands.js` | Bot token (secret) |
| `DISCORD_CLIENT_ID` | `deploy-commands.js` | Discord application id (was hard-coded) |
| `GUILD_ID` | `deploy-commands.js` | Guild for command registration |
| `KENSHI_SERVER_IP`, `KENSHI_SERVER_PORT` | `/join`, map presence | Server address shown to players |
| `MAP_CHANNEL_ID`, `SUGGESTIONS_CHANNEL_ID`, `FEEDBACK_CHANNEL_ID`, `MUSIC_CONTROL_CHANNEL_ID`, `ANNOUNCE_CHANNEL_ID` | commands | Channel ids (`ANNOUNCE_CHANNEL_ID` was hard-coded) |
| `LIVEMAP_PUBLIC_URL` | `routes.js`, `app-features.js`, `map-presence.js`, `/mapstatus` | Public base URL of the live map (was a private host name) |
| `LIVEMAP_API_URL` | `/mapvisual` | Where the API listens (default `http://127.0.0.1:4010`) |
| `STRATEGIC_URL` | `livemap.js` | Strategic server (default `http://127.0.0.1:4040`) |
| `PORT` | `api-start.js` | API port (default 4010); `api-start.js` loads `.env` itself |
| `LIVEMAP_ADMIN_TOKEN` | `api-server.js` | Needed (header `x-admin-token`) for `POST /api/livemap/cache/clear`; unset disables it. CORS allows GET/HEAD only |
| `DISCORD_BOT_TOKEN` | C++ bot | Token for the C++ poster; `run-livemap-cpp.sh` reads `LIVEMAP_BOT_TOKEN` from `~/.env.services` and exports it, so it never reaches pm2's config |
| `LIVE_MAP_CHANNEL_ID` | C++ bot | Channel the C++ bot posts the map to (was hard-coded) |
| `AOW_CLIENT_ID`, `AOW_MAP_URL`, `AOW_API` | `aow_presence.cpp` | Rich-presence application id, map link (both were hard-coded), API base |

## Not imported

- `node_modules`, `*.log`, `backup-*` folders (older copies of files already here), `cpp/build/` and the compiled `rich-presence/aow_presence` binary.
- `.env` (holds the live token, channel and guild ids) and the `.claude/` helper folder.
- `assets/` (about 2.4 GB: the base map, its layer PNGs, a `.dds` GUI map). The layers are community map art whose licence is not recorded here, and the bot's `visual-map.js` and `tools/bake-base-map.cjs` expect `assets/base-map.jpg`, `land-mask.png` and `roads-overlay.png` to exist. Supply your own.
- `database/` and the empty `reports/`, `research_notes/` folders.
