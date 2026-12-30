# Documentation

The online side of Art of War is a Meitou dedicated server running the ArtOfWar mod, with the Node **strategic server** (the nations, wars and map API) beside it, a **gate** and a **tunnel** in front, the **desktop client** players join with, a **Discord** bot and a read-only **public map**.
Its code lives in `server/` (the beta: gate, keeper, tunnel), `strategic-server/` (strategic server, public map, Discord modules), `src/` (C# port and the Meitou mod), `client/desktop/` (the client), `discord-bot/` (Crimson Caravan and the live-map bot) and `loadtest/` (load tests).
Documents state facts and mark what was measured. Start at [platform/ONE-WORLD.md](platform/ONE-WORLD.md) for the server plan, or at the folder that fits your question.

```
docs/
  README.md                 this index
  mechanics/                what players live through
    BATTLES.md              battles as events: parley, fear, intelligence, the chronicle
    DUELS.md                single combat inside battles
    SIEGE.md                wall materials and building destruction
    SPIES.md                spies who are people
    CITIES.md               places: works, magistrates, garrisons, borders
    TRADE.md                Crimson Caravan: goods and cats, in the game or on Discord
    COMBAT-MODE.md          first-person, manual combat mod
    HORSES.md               herds by the land, horse trainers, stables, mounted armies
  genesis/                  why and how the project came to be
    DESIGN.md               the original design doc (v0.1) and the first edition's measurements
    PORT.md                 porting the strategic server from Node to C#
    NAMING.md               the names: what players see, code, files
    PROJECTS.md             where everything lives: older repositories, imports
    reports/                research reports (Spanish)
    research_notes/         the notes behind the reports
  platform/                 what runs it
    ONE-WORLD.md            plan: every player on one server; load-test results
    MEITOU.md               the mod inside MeitouClient; on a server
    BRIDGE.md               game server <-> strategic server protocol
    CLIENT.md               the desktop client
    MODS.md                 other people's mods and the catalogue
    BATTLEMAP.md            the map API and the legacy in-game battle map
```

Also: [server/README.md](../server/README.md) (the beta server), [strategic-server/public-map/](../strategic-server/public-map/server.mjs) (the public map), [strategic-server/DISCORD_SETUP.md](../strategic-server/DISCORD_SETUP.md) and [discord-bot/livemap/README.md](../discord-bot/livemap/README.md) (Discord), [research/SOURCES.md](../research/SOURCES.md) (third-party clones).
