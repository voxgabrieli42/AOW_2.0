# Where everything lives

This repository, [voxgabrieli42/AOW_2.0](https://github.com/voxgabrieli42/AOW_2.0), is the home of the Art of War project: the game mods, the servers, the client and the bots.

## Other repositories and branches

| Where | What |
| --- | --- |
| [github.com/voxgabrieli42/art-of-war-kenshi](https://github.com/voxgabrieli42/art-of-war-kenshi) | The older repository. Its history is preserved here, as the branches `legacy/art-of-war-kenshi-main` and `legacy/kenshi-client-integration`. |
| branch `legacy/meitou-artofwar-core` | An early local C# port of the strategic simulation, kept as a branch. |
| [github.com/voxgabrieli42/MeitouClient](https://github.com/voxgabrieli42/MeitouClient) | Our fork of MeitouClient, the game client the mods run on. |
| [github.com/voxgabrieli42/meitou-fiefdom](https://github.com/voxgabrieli42/meitou-fiefdom) | A separate Meitou mod repository. |

## Imported from loose work

| What | Where | Notes |
| --- | --- | --- |
| Live-map Discord bot and live-map API (Node, discord.js, with a C++ poster) | [`discord-bot/livemap/`](../discord-bot/livemap/README.md) | A different program from Crimson Caravan (`discord-bot/`: `ws` only, no shared code), so it has its own folder and `package.json` rather than being merged. Hard-coded ids and URLs became environment variables, documented in its README. Left out: `.env`, logs, backups, build output, the 2.4 GB map `assets/`. |
| SolarSystem, a Meitou code mod that places the sun and planets | [`mods/meitou/SolarSystem/`](../mods/meitou/SolarSystem/README.md) | Needs `ModContext.Sky`, which exists only on an unreleased MeitouClient branch (`sky-hook`); not in `ArtOfWar.slnx`, not built in CI. Its physics core and 7 tests build and pass on their own. |
| `aow-servers`, a Claude Code plugin with an `/aow` pane of the servers | [`tools/claude-code/aow-servers/`](../tools/claude-code/aow-servers/README.md) | Source files only. |
