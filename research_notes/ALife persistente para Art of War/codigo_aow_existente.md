# Código existente de Art Of War (Kenshi) y puntos de enganche para una capa A-Life

Investigación solo de lectura, hecha el 2026-12-30. No se compiló, ni se ejecutaron servidores ni tests.

**Etiquetas de versión** (importan mucho):
- **[alife]**: el worktree estudiado, `c636959` (2026-12-14). Las rutas sin etiqueta son de aquí, relativas a `/home/gabriel/AOW_2.0/.claude/worktrees/alife/`. `S/` = `strategic-server/src/`, `C/` = `src/ArtOfWar.Core/`.
- **[main]**: `a52fff0` (2026-12-30), leído con `git show` en `/home/gabriel/art-of-war-kenshi` (ref `aow/main`). Está 154 commits por delante de `c636959`.
- **[beta]**: el checkout desplegado en `/home/gabriel/aow-server/AOW_2.0`, `f9c4895` (2026-12-18, ArtOfWar 0.8.0).
- **[Meitou]**: el clon de MeitouClient en `/home/gabriel/meitou/MeitouClient-git`, `ee70f42ff` (2026-12-14). El mod de [main] compila contra 0.31.1, así que la API puede haber variado.

## 1. ¿Qué entidades modela el mundo? ¿Hay personajes individuales persistentes?

### Takeaway
El mundo es un grafo de lugares y naciones con agregados (población, guarnición, tropas, bandas), pero **ya tiene individuos con nombre y estado**: miembros de la corte, casa imperial, líderes de unidad y, en [main], magistrados. Ninguno tiene necesidades, memoria, rutina ni viaje propio.

### Cited Findings
- Objeto `World` inicial: `seed, size, rng, tick, sites, factions, squads, wars, alliances, truces, events, stats, history, seq, next*Id, usedNames, chronicle, bots, routes, vassals, accounts, armies, messengers, plots, bounties, activity, onlinePlayers` — [S/world.js:65-70](strategic-server/src/world.js).
- Campos guardados (la referencia más fiable de las formas) — [C/WorldJson.cs](src/ArtOfWar.Core/WorldJson.cs):
  - World (l.127-153): además de lo anterior, `botQueue, battles, nextBattleId, trade`.
  - Site (l.170-175): `id, x, y, terrain, defense, fertility, ore, name, neighbors, owner, pop, tier, garrison, buildings, colony, conquered, expanded, _announced`.
  - Colony (l.177-180): `kind, since, men, women, children, houses, livestock, granary, weapons, quartered, remit, selfSufficient, harvest, sent`.
  - Faction (l.182-198): `id, kind, ai, bot, archetype, leader, name, capital, treasury, cohesion, parent, born, peakSites, momentum, online, offlineLosses, spies, grudge, members, laws, justice, research, tech, crime, favour, _spyLog, _dist, empire, armyCooldown, agitated, spied, protectedUntil, panicLaw, proposals, nextProposal`.
  - **Member** (l.200-210): `id, name, kind, rank, job, site, skill, loyalty, temper, joined, jail{until,offence,by}, order, record, rebel, house, office, fief, guard, warden, mission, born, ambition, wealth, horse, colony{site,role}, sway{by,s,how}, threatened`.
  - Squad (l.228-229): solo `id, size, site, born, favour` (banda errante, agregada).
  - Army (l.287-295): `id, faction, general, troops, elite, morale, supply, site, path, progress, mission, target, born, idleSince, fought, kit, levy, detached, name, units, nextUnit, incoming, wounded, discipline`.
  - Unit (l.297-300): `id, name, n, order, leader{name,skill,member}, special, train, panic, xp, men` (`men` = ids de miembros).
  - Messenger (l.302 ss.): `id, kind, faction, site, to, toFaction, path, progress, load, …`.
  - Route (l.234-236): `a, b, path, since, volume, guard, raided, caravans`.
- [main] añade: Site `magistrate{name,skill,loyalty,since,member}, unrest, from`; Faction `agents, intel` (espías); Member `hurt, cover`; edificios `tower, turret, gate` — [main] `C/WorldJson.cs` ~l.176-212, `C/World.cs:21`.
- Miembros: máximo `min(40, 3+2×lugares, +12 si imperio)`; se crean con `newMember`, que sortea con `w.rng` — [S/hierarchy.js:49-57 y `memberCap`](strategic-server/src/hierarchy.js).
- Los miembros ya «viven» cada día: lealtad, cárcel, habilidad, órdenes, delitos y reclutamiento en `stepHierarchy` — [S/hierarchy.js:395-425](strategic-server/src/hierarchy.js).
- La casa imperial nace, envejece y muere (60 días = 1 año, adulto a los 15) — [S/empire.js:11](strategic-server/src/empire.js), `houseDay` en l.161 ss. El que muere se quita con `splice` (l.168); un general perdido en una desbandada, igual — [S/armies.js, `rout`](strategic-server/src/armies.js).
- Las bandas errantes se mueven cada 3 días a un vecino, ganan o pierden 1 persona, fundan una nación (`size>=4`) o son absorbidas — [S/sim.js:271-295](strategic-server/src/sim.js).
- Al extinguirse una nación se borra `w.factions` (con sus `members`); quedan la `chronicle` y, a veces, una banda anónima de supervivientes — [S/sim.js:617-649](strategic-server/src/sim.js).
- Jugadores: `w.accounts` (`uid, name, faction, member, site, pos, online`, personajes) — [S/bridge.js:187](strategic-server/src/bridge.js). En [main], `C/Citizens.cs` y `CitizenSystem` son **cuentas de jugadores humanos, no habitantes NPC** (riesgo de confusión de nombres).
- Intriga y comercio: sobornos, amenazas, secuestros, complots (`w.plots`) — [S/intrigue.js:34-101](strategic-server/src/intrigue.js); mercado de jugadores con monederos, envíos y caravanas (`w.trade`) — [S/trade.js:22,127,221](strategic-server/src/trade.js). Estandartes: [S/banners.js](strategic-server/src/banners.js).
- «Colonists, garrisons and soldiers are numbers there, not characters in Kenshi's world» — [docs/DESIGN.md:333](docs/DESIGN.md).

### Inferences
- Población, guarnición y `squads` son el «depósito agregado» del que una A-Life podría materializar individuos; los `members` serían los primeros NPC notables y deberían referenciarse por id, no duplicarse.
- Crear habitantes A-Life con `addMember` rompería la paridad (consume `w.rng`) y alteraría economía, salarios y crimen.

### Gaps
- No se leyó [main] `spies.js`, `horses.js` ni `duel.js`.

## 2. ¿Cómo avanza el tiempo? ¿Sigue vivo el mundo sin jugadores? ¿Se recuperan días?

### Takeaway
La unidad es el día (`tick`). **Node avanza siempre por reloj real; la beta desplegada NO avanza cuando no hay nadie conectado** (Meitou `--pause-when-empty`), lo que choca de frente con el objetivo de A-Life «con o sin jugadores».

### Cited Findings
- `step(w)`: `tick++` y en orden squads, bots, presence, hierarchy, economy, empires, colonies, intrigue, trade, caravans, vassals, intel, AI, commanders, armies, bounties, combat, disasters, cleanup, cohesion, cleanup, historial cada 25 días — [S/sim.js:873-898](strategic-server/src/sim.js). [main] añade cities, horses, spies y `WarTables.Sweep` — [main] `C/Sim.cs:1575-1605`.
- Node: `setInterval` de 250 ms, `carry += speed/4`; `SPEED` por defecto 6 días/s — [S/server.js:21,102-113](strategic-server/src/server.js); pm2 `art-of-war-kenshi` con `autorestart`, `SPEED=6`, `max_memory_restart 400M` — [strategic-server/ecosystem.config.cjs](strategic-server/ecosystem.config.cjs).
- `carry` vive solo en memoria y al arrancar se carga la partida y se sigue: **no hay recuperación de tiempo caído** — [S/server.js:21-36](strategic-server/src/server.js). [main] conserva ese bucle (`server.js:126-133`).
- **Temporadas**: en Node el mundo se archiva y se sustituye tras 63 días reales; `carryPlayers` conserva solo las cuentas — `SEASON_DAYS` en [S/players.js](strategic-server/src/players.js), [S/server.js:31-35,68-79,110](strategic-server/src/server.js). El final de temporada no está portado a C# — [main] `docs/PORT.md`.
- Meitou: `DaysDue = floor((GameHours − StartHours) × DaysPerGameHour)`; como mucho `MaxDaysPerTick` por tick al ponerse al día; el primer tick crea el mundo — [C/Hosting/StrategicHost.cs:53-76](src/ArtOfWar.Core/Hosting/StrategicHost.cs). Por defecto 1 día por hora de juego (≈109 s reales) y 1 por tick — [src/ArtOfWar.Meitou/mod/artofwar.json](src/ArtOfWar.Meitou/mod/artofwar.json), [docs/MEITOU.md](docs/MEITOU.md).
- Epoch: cada mundo creado o cargado por un host toma un número nuevo, para que las noticias no anuncien el pasado — [C/Hosting/StrategicHost.cs](src/ArtOfWar.Core/Hosting/StrategicHost.cs) (`s_epochs`).
- [beta]: `beta.json` tiene `world: 'mod'`; el servidor arranca con `--pause-when-empty --freeze-offline --no-offline-raids` — `/home/gabriel/aow-server/AOW_2.0/server/game.mjs:31`. Su README (l.61): los días pasan con el juego, uno por hora de Kenshi, «none while nobody plays. The strategic server makes one every ten seconds, always».
- [main]: «A server stands still while nobody plays» (`StrategicSystem.Ready`) — `src/ArtOfWar.Meitou/StrategicSystem.cs` ~l.52.
- La actividad NPC escala con los conectados, `clamp(1.3−0.04×online, 0.6, 1.3)`, y las naciones de jugadores ausentes quedan protegidas — [docs/DESIGN.md:195](docs/DESIGN.md), [S/sim.js:671-690](strategic-server/src/sim.js).
- Procesos propios activos al investigar (no se tocaron): el servidor Meitou beta y sus scripts de `~/aow-server` (desde 12-18) y un `node src/server.js` de prueba lanzado desde el worktree `art-of-war-kenshi/.claude/worktrees/kenshi-client-integration` (desde 12-11).

### Inferences
- Con pausa no se acumulan «días perdidos»: el reloj de juego se detiene, así que no hay nada que recuperar al volver.
- Para «vivir sin jugadores» hay que: quitar la pausa (coste de CPU de todo Kenshi), o llevar A-Life/estrategia en un proceso aparte con reloj real (modo Node + mod como visor, ya soportado con `AOW_MAP_URL`), o hacer recuperación al despertar. Es una decisión del usuario.
- Con la escala por defecto un día estratégico es **una hora** de Kenshi y un «año» son 60 días estratégicos: las rutinas diarias de un NPC no pueden mapearse 1:1 a días estratégicos.

### Gaps
- No se verificó la velocidad real ni el día actual de los procesos en marcha.

## 3. ¿Cómo se representa el mapa? ¿Hay rutas y tiempos de viaje?

### Takeaway
Grafo de 120 lugares en un plano 1000×1000, sin carreteras ni terreno continuo; hay coste de viaje por arista y BFS por saltos. En [main] el grafo se ancla a los pueblos reales de Kenshi.

### Cited Findings
- Generación: puntos con distancia mínima `size×0.7/√sites`, terreno aleatorio (6 tipos con defensa, fertilidad, mineral), enlace a los 3 vecinos más cercanos y unión de componentes; 5 niveles camp→city — [S/world.js:4-71](strategic-server/src/world.js).
- `ground.js` solo afecta a batallas — [S/ground.js](strategic-server/src/ground.js).
- Coste de arista: `max(1, round(distancia/100 × terreno_destino × estación))` días (llanura 1, montaña 2.2, invierno 1.5) — [S/armies.js:21-24](strategic-server/src/armies.js).
- `findPath`: BFS **por saltos**, no por coste, restringido a tierra transitable — [S/armies.js:29-37](strategic-server/src/armies.js). [main] añade fronteras: cruzar tierra ajena es acto de guerra — [main] `docs/CITIES.md` «Borders».
- Otros viajeros: mensajeros (medio `hopCost` por salto, interceptables) — [S/empire.js:232-263](strategic-server/src/empire.js); caravanas de jugadores con posición interpolada (`travel`, `whereIs`), 30 unidades de mapa al día — [S/trade.js:150-180](strategic-server/src/trade.js), [docs/TRADE.md](docs/TRADE.md).
- Interpolación de ejércitos para pintar (`Progress/HopCost`) — `MakeView`, [C/Hosting/StrategicHost.cs:199 ss.](src/ArtOfWar.Core/Hosting/StrategicHost.cs).
- «Regiones»: solo una rejilla 3×3 de presentación — [S/mapapi.js:14-18](strategic-server/src/mapapi.js).
- Conversión a coordenadas de Kenshi: ±147456 en x/z, `calibrated:false` — [S/bridge.js:20,320](strategic-server/src/bridge.js).
- [alife]: el mapa estratégico se dibuja sobre el del juego sin casar con pueblos reales — [docs/MEITOU.md](docs/MEITOU.md) «Not yet».
- [main] `C/Anchoring.cs` (también en [beta]): mueve una vez cada lugar a un pueblo/aldea/ruina real (algoritmo húngaro, mantiene juntas las naciones), rehace enlaces y rutas y marca `World.Extra`; sin equivalente en Node (`Anchoring.cs:19-23,59`).

### Inferences
- Sirve como grafo de «smart terrains» de alto nivel (nodo = lugar, con dueño, edificios, peligro por guerra). Faltaría: rutas ponderadas (Dijkstra con `hopCost`), «puestos» o actividades con aforo por lugar, posiciones a mitad de arista para individuos, y puntos fuera de los 120 lugares.
- La A-Life debe guardar posiciones como id de lugar + progreso, no como x/y: el anclaje cambia coordenadas y enlaces.

### Gaps
- El código que genera los enlaces nuevos en `Anchoring.Anchor` no se revisó línea a línea.

## 4. ¿Qué reglas de determinismo y porte debe cumplir un módulo nuevo?

### Takeaway
Node es la referencia y C# debe coincidir bit a bit: mismo orden de sorteos, semántica JS y hash diario de **todo** el mundo. Un subsistema nuevo puede convivir si tiene flujo RNG propio persistido, no escribe en el mundo estratégico y su estado queda ausente (o fuera del guardado canónico) cuando está desactivado.

### Cited Findings
- mulberry32 con estado guardable — [S/rng.js:1-26](strategic-server/src/rng.js), [C/Rng.cs](src/ArtOfWar.Core/Rng.cs).
- Reglas: portar de hojas hacia arriba; mismo orden de sorteos; enteros a 32 bits; `Math.round`, `sort` estable y orden de inserción (`JsMath`, `SortJs`, `JsMap`) — [README.md](README.md) «Porting rules» ([main] `docs/PORT.md`). `JsMath.Pow` es fdlibm porque `Math.Pow` de .NET difiere (README).
- Goldens: `tools/fixtures.sh` ejecuta el JS y escribe `test/.../golden/*.json`; `golden/COMMIT` = `a48745a` — [tools/fixtures.sh](tools/fixtures.sh).
- `sim.trace.mjs`: 4 mundos de 1200-1500 días, hash por día de estado + eventos nuevos — [tools/trace/sim.trace.mjs](tools/trace/sim.trace.mjs). El canónico ordena claves salvo en ciertos diccionarios e incluye todo `w` menos `rng, bySite, events, chronicle` (tratados aparte) — [tools/trace/canon.mjs](tools/trace/canon.mjs).
- Depuración: `tools/parity/` (hashes, volcados, diff); [main] añade `tools/parity/upgrade.sh` para comprobar que mundos guardados continúan igual.
- Precedentes:
  - **Flujo RNG derivado**: `unitsOf` usa `makeRng(army.id*7919 + army.born)` — [S/units.js:36-39](strategic-server/src/units.js).
  - **Solo en un lado (Node)**: `trade.js`; `w.trade` se crea perezosamente; C# lo lee y reescribe pero se niega a avanzarlo — [C/Trade.cs](src/ArtOfWar.Core/Trade.cs), [C/Hosting/StrategicHost.cs, `Read`](src/ArtOfWar.Core/Hosting/StrategicHost.cs).
  - **Solo en un lado (C#)**: `Anchoring` ([main]/[beta]), marcado en `World.Extra`.
  - **Sistema aparte**: [main] `TownSystem` tiene su propio `IModSaveData` e `IStateHashed` (`TownSystem.cs:31-32,66`).
  - **Vista sin efectos**: `MakeView` no sortea ni modifica — [C/Hosting/StrategicHost.cs:199](src/ArtOfWar.Core/Hosting/StrategicHost.cs).
- Meitou: fases paralelas solo escriben su partición, azar con `Rng.Hash` + propósito del mod, nada de `World` fuera del tick; `meitou-tools mod-check` lo comprueba — [Meitou] `docs/modding.md:2823-2840`.

### Inferences
- Diseño compatible: módulo `alife` con estado propio y RNG propio cuyo **entero de estado se guarda** (`rngState` solo cubre `w.rng`); sembrar por NPC/día (`hash(seed,npcId,tick)`) evita depender del orden.
- Meter `w.alife` en el mundo cambia los hashes aunque no consuma sorteos: debe no existir si está apagado, o guardarse fuera (otro bloque `IModSaveData`).
- Leer el mundo estratégico es seguro para la paridad; escribir en él (muertes que restan `garrison`/`pop`) exige el mismo cambio en JS y C# con nuevas trazas, o romper la paridad a propósito.
- Decidir pronto si A-Life es solo C# (como Anchoring/TownSystem) o también Node; para «vivir sin jugadores» importa (ver §2).

### Gaps
- No se ejecutaron tests: no se afirma que pasen hoy.

## 5. ¿Qué puede hacer hoy el puente con el juego?

### Takeaway
En [alife] la capa estratégica **no crea ni retira NPC, ni recibe muertes de NPC, ni cambia la propiedad de pueblos**. [main] ya crea y retira un magistrado por pueblo y observa su muerte; la API de Meitou ofrece mucho más de lo que AOW usa.

### Cited Findings

| Capacidad | [alife] | [main] / [beta] | API [Meitou] sin usar por AOW |
|---|---|---|---|
| Crear/retirar escuadras | No. Los mensajes `army` se ignoran ([docs/BRIDGE.md:254](docs/BRIDGE.md)) | [main]: `TownSystem` usa `SpawnPlatoon`/`DespawnPlatoon`/`HoldPlatoon` para un magistrado por pueblo (`TownSystem.cs:193,220-231`) y coloca torres. [beta]: **no tiene** `TownSystem` | `SendPlatoon` (viaje fuera de pantalla), aviso `Arrived`, `SpawnIntoPlayerSquad` |
| Posición de jugadores | Uplink `positions` → `territory_enter` ([S/bridge.js:203-211](strategic-server/src/bridge.js); KenshiMP: parche l.201) | `PresenceSystem`: primer personaje seleccionado o cámara (`PresenceSystem.cs:76-86`; también en [beta]) | — |
| Muertes/combate | `kill` puntúa guerra y cobra recompensas ([S/bridge.js:212-238](strategic-server/src/bridge.js)); KenshiMP lo envía con uids de los dueños de entidades (parche l.346): no es un flujo de muertes de NPC | [main]: `ICharacterDeathObserver` solo para magistrados; el mundo estratégico no se entera ([main] `docs/CITIES.md`) | `ICharacterDeathObserver` cubre **todas** las muertes, incluidas peleas fuera de pantalla |
| Cambiar dueño de pueblo en Kenshi | No se encontró código | No se encontró código (el magistrado es de la facción propia del pueblo) | No investigado |
| Puertas | No | [main]: `magistrate.lua` cierra/abre según `cities.json` | — |
| Daño a edificios | No | `SiegeSystem` → `Fixtures.DamageBuilding` (`SiegeSystem.cs:54,107`; en [beta]) | — |
| Órdenes de jugadores | Puente `command`/chat `!aow`; el mod no tiene interfaz | Comando en red `citizen` y consola `nation` | — |

- Protocolo: TCP JSON por líneas, HMAC, puerto 4042 por defecto, `seq` + `epoch` reanudables; bajada `snapshot, world_event, territory, relations, army, jail, release` — [docs/BRIDGE.md](docs/BRIDGE.md), [S/bridge-tcp.js](strategic-server/src/bridge-tcp.js), [S/bridge.js:404-450](strategic-server/src/bridge.js). Las categorías `intrigue, presence, edict` no cruzan (l.15).
- Parche KenshiMP: `relations` no surte efecto en el juego; `jail` solo avisa — [docs/BRIDGE.md](docs/BRIDGE.md).
- `client/battlemap` (DLL RE_Kenshi, C++): localiza `newGame/load/save`, lee y **edita partidas guardadas** (bienes; mover personaje a la capital) — [client/battlemap/src/locate.hpp](client/battlemap/src/locate.hpp), [save.hpp:126-143](client/battlemap/src/save.hpp), [depot.hpp:33-37](client/battlemap/src/depot.hpp).
- Mod [alife]: sistema de tick, marcadores de mapa, avisos, tecla de informe; nada toca personajes — [src/ArtOfWar.Meitou/](src/ArtOfWar.Meitou/).
- [Meitou] (`docs/modding.md`): `SpawnPlatoon` crea una escuadra descargada, persistente, guardada y hasheada, que no se despawnea (l.2339-2347); `Platoon.ModTags` para reencontrarla tras cargar, pues los ids cambian (l.2345); `HoldPlatoon`/`SendPlatoon` (l.2465-2475); `IPlatoonObserver` (l.2499-2510); muertes (l.755-759). Meitou ya tiene un tier fuera de pantalla (`docs/simulation.md:895`).

### Inferences
- Enganche natural: **NPC A-Life = registro propio (autoritativo) + materialización como pelotón de 1 con `ModTag`** cuando hace falta, como los magistrados (`TownPlan.Tag/Read`). `TownPlan` (decisión pura y testeable en Core) + `TownSystem` (efectos en el juego) es el patrón a copiar.
- Las muertes fuera de pantalla llegan sin personaje (`death.Character` vacío): la identidad debe ir por tag de pelotón, lo que favorece pelotones unipersonales para NPC importantes.
- Antes de diseñar, medir cuántos pelotones persistentes aguanta Meitou.

### Gaps
- Nada de `TownSystem` se vio en pantalla por esta investigación; la API de 0.31.1 no se contrastó con el clon.

## 6. ¿Qué rendimiento se ha medido?

### Takeaway
La capa estratégica es barata (~1 ms por día con 120 lugares); el límite está en la simulación del juego. No hay medidas de miles de individuos.

### Cited Findings
- C#, un núcleo, mundos de 1500-1800 días: día ≈1 ms (mediana 0.9-1.5, p95 <2.6, peor de 600: 37 ms); vista 0.05-0.2 ms; guardar ≈0.1 s — [docs/MEITOU.md](docs/MEITOU.md).
- Mundo por defecto: 120 lugares, 6 naciones; Node arranca con 12 bots — [S/server.js:19](strategic-server/src/server.js).
- 4 semillas × 3000 días: 80-120 naciones fundadas y destruidas; la mayor, 12-19 lugares — [docs/DESIGN.md](docs/DESIGN.md) §10.1.
- KenshiMP, 16-104 bots: 3-25 % de un núcleo, 4-45 MB; el límite es el ancho de banda (tope fijo de 16 jugadores, 255 entidades por paquete) — [docs/DESIGN.md](docs/DESIGN.md) §11.
- [main] `docs/ONE-WORLD.md` (cifras de Meitou, no propias): 20 bots → tick 4.2 ms y 22 KB/s; 100 → 6.4 ms y 43 KB/s; presupuesto 33 ms a 30 Hz; con 100 jugadores + 3000 personajes extra en Debug, 28-57 ms; NPC lejanos a 10 o 3.75 Hz; tope 200 jugadores. Ejemplo de contenedor: 28 GB y 10 núcleos (el host compartido tiene 12 GB).

### Gaps
- No hay coste por día medido en Node, ni carga del mod con muchos pueblos cargados o NPC persistentes (pendiente en el plan de ONE-WORLD, paso 6).

## 7. ¿Qué persistencia existe?

### Takeaway
Un JSON versión 1 con el estado del RNG, intercambiable Node↔C#, con migración por valores por defecto. Los registros históricos crecen sin límite.

### Cited Findings
- `{version:1, rngState, world}`; Map/Set como `__map/__set`; se omiten `bySite, _dist, _mods, session` (las tres últimas **a cualquier profundidad**); escritura atómica — [S/persist.js:1-59](strategic-server/src/persist.js).
- Migración: `migrate()` rellena campos ausentes; no hay subida de versión — [S/persist.js](strategic-server/src/persist.js), [C/Persist.cs](src/ArtOfWar.Core/Persist.cs).
- Node autoguarda cada 30 s y al parar; partida ilegible → `.corrupt-<ts>` y mundo nuevo — [S/server.js:23-30,115-116](strategic-server/src/server.js).
- C# conserva campos desconocidos en World, Site, Faction, Member y Army (`WithExtra`), no en Unit/Squad — [C/WorldJson.cs](src/ArtOfWar.Core/WorldJson.cs).
- Dentro de la partida de Kenshi: magic `AoW1`, formato 1 (otro se rechaza), `StartHours`, JSON gzip — [C/Hosting/StrategicHost.cs:16,90-137](src/ArtOfWar.Core/Hosting/StrategicHost.cs). [main] en servidor compartido no reemplaza un mundo ilegible (`docs/MEITOU.md`).
- Tamaños: ≈2 MB de JSON a 1500-1800 días ([docs/MEITOU.md](docs/MEITOU.md)); `/home/gabriel/aow-server/data/world.json` 2.5 MB (12-17); **una** partida de la copia más antigua (`/home/gabriel/Documentos/art-of-war-kenshi/strategic-server/data/world.json`, 12-08) pesa 64.1 MB en el día 2 287 701: `chronicle` 45.6 MB (35 022 entradas), `history` 16.2 MB (91 508), con solo 2 naciones y 79 miembros.
- Límites: `events` ≤5000, 120 por crónica; `chronicle` e `history` sin tope — [S/sim.js:45-57,897](strategic-server/src/sim.js).

### Inferences
- A-Life necesita topes desde el primer día (memoria por NPC, muertos compactados o borrados) y probablemente su propio bloque o tabla (hay Postgres `gabriel_dev` disponible según las reglas del host; el proyecto hoy no lo usa en este código, aunque DESIGN §3 lo dibuja).
- Con un formato de `StrategicHost` rígido, es más seguro un `IModSaveData` separado que cambiar `Format`.

### Gaps
- No se midió el tamaño por miembro ni el tiempo de guardado de partidas grandes.

## 8. ¿Hay notas de diseño sobre NPC, población, rumores o «mundo vivo»?

### Takeaway
Existe la sección «Living world» (guerras de naciones NPC) y piezas sueltas; no hay ningún diseño de A-Life individual.

### Cited Findings
- §10 «Living world: NPC wars», sucesor de «Dynamic Wasteland»; referencias a revisar: Living World, Reactive World, Kenshi Kaizo, UWE — [docs/DESIGN.md:108-135](docs/DESIGN.md).
- Visión: mundo persistente; «server-side NPC sim» como requisito para 24-32 jugadores — [docs/DESIGN.md:15](docs/DESIGN.md).
- Offline: los jugadores «enviados a una cama, dormidos» — [docs/DESIGN.md](docs/DESIGN.md) §5.9.
- Pendiente: sin NPC de guarnición en el juego — [docs/DESIGN.md:304](docs/DESIGN.md), [docs/BRIDGE.md:276](docs/BRIDGE.md).
- [docs/BATTLES.md:41,69](docs/BATTLES.md): soldados veteranos con compañeros NPC a su cargo; el comandante controla NPC de su escuadra.
- Ya hay un evento `rumour` (corrupción) — [S/hierarchy.js:115](strategic-server/src/hierarchy.js).
- [main] `docs/ONE-WORLD.md`: «un mundo, siempre en marcha… every NPC live on one large, robust server» (plan, 12-15); no apto para el host compartido.
- [main] `docs/MODS.md:27`: el mod de terceros «The Wasteland Remembers» (pueblos que cotillean, rivales que vuelven, cazadores contratados), marcado «later», con la condición de que consulte antes los tribunales de AOW.
- Estudios previos en el repo: `reports/Opciones técnicas para Art of War.md` y `research_notes/Opciones técnicas para Art of War/` (IA 3D, cámara, Meitou, retransmisión); `research/SOURCES.md` (repos de terceros).

### Gaps
- Búsqueda por palabras clave en docs; no se leyeron issues ni PR de GitHub.

## 9. ¿En qué difieren las copias en disco?

### Takeaway
`alife` **no es la versión más reciente**: conviene rebasar sobre `main` antes de construir A-Life. Las dos copias «antiguas» no tienen C#, pero una de ellas guarda la ref más nueva.

### Cited Findings
- `/home/gabriel/AOW_2.0`: checkout en `csharp-port` `c636959` (igual que alife), con worktrees de otras ramas (beta-server, creator-mods, duels, horses, meitou-0.30-multiplayer, online-presence, towns); `origin/main` = `76aeb2d` (12-30, PR #41 towns-in-game).
- [main] `a52fff0` (PR #43 horses) frente a alife: ciudades, magistrados, espías, duelos, caballos, asedio, jugadores en el juego, `ArtOfWar.Bridge`, anclaje a pueblos reales, ONE-WORLD/CITIES/SPIES/PORT.
- [beta] `f9c4895`: tiene `Anchoring`, `Citizens`, `SiegeSystem`, `PresenceSystem`; no `TownSystem`.
- `/home/gabriel/art-of-war-kenshi`: `main` `67b8d1f` (12-12, Discord/Cao Cao bot); sin `src/`; extras `cao-cao-bot.js, discord.js, DISCORD_SETUP.md, steam-api.service`; sin `ground.js`; `research/NerChyS_Kenshi_mp`; worktrees `kenshi-client-integration`, `phase1-battlemap-live` y otro de agente. Refs remotas `aow/*` hasta `a52fff0`.
- `/home/gabriel/Documentos/art-of-war-kenshi`: `main` `cc3cc08` (12-04; 1 commit sin subir: dashboard en 0.0.0.0/Tailscale); worktree `tailscale-bind` (visor timelapse); solo `docs, loadtest, strategic-server, research`; `research/` con clones de KenshiLib, RE_Kenshi, NerChyS, The404Studios, nhoral, zeroit789; binarios de variantes de loadtest.

### Inferences
- Base recomendada: `origin/main` actualizado (incluyendo PR #43). Los puntos de enganche útiles (TownSystem, Anchoring, comandos en red, observadores) solo están allí.

### Gaps
- No se revisó el contenido de cada rama sin fusionar (p. ej. `squad-tactics`, naval) por si alguna toca NPC.
