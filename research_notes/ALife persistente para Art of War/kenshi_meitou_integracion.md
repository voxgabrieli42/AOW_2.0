# Kenshi / MeitouClient: cómo mostrar dentro del juego una A-Life externa de NPC persistentes

Estado a **30-12-2026**. Versiones de referencia: MeitouClient **v0.60.0** (publicada el 30-12-2026, commit `c088a37`, API de mods **11**); Kenshi 1.0.65 / 1.0.68; KenshiLib v0.5.1 (05-09-2026); RE_Kenshi v0.3.5 (26-08-2026).

Avisos de método:
- El clon local `/home/gabriel/meitou/MeitouClient-git` está en **v0.28.2** (14-12-2026). El proyecto publicó unas 30 versiones menores en 16 días ([releases][m-rel]). Todo lo de Meitou de abajo se leyó en el tag v0.60.0 salvo que se diga otra cosa.
- El informe anterior (`research_notes/Opciones técnicas para Art of War/meitou_rekenshi_nue.md`, 11-12-2026) decía que Meitou no tenía multijugador ni hooks de estado remoto. **Ha quedado superado** desde v0.28.0.
- El comportamiento "del Kenshi original" descrito aquí viene sobre todo de la ingeniería inversa que documenta Meitou (marcas **Verified** = comprobado en el ejecutable; **Observed** = leído o visto, menos firme). No es documentación de Lo-Fi. Lo marcado como "Meitou" no es comportamiento vanilla.
- Nada se compiló ni se ejecutó. Las firmas se han leído, no probado.

## 1. ¿Cómo simula Kenshi (nativo) sus NPC y su mundo, y dónde están los límites?

### Takeaway
Fuera de la zona cargada Kenshi casi no simula: solo conserva como registro abstracto los pelotones "persistentes" (residentes de pueblos) y las campañas vivas; el resto se destruye a los ~64 s y se regenera luego desde listas de spawn. Los cambios de mundo (town overrides) se evalúan solo al cargar la zona del pueblo.

### Cited Findings
**Carga de zonas**
- El mundo es una rejilla de 64×64 sectores de 4608 unidades ([factions-squads-towns §1][m-fst]).
- La cámara pide el bloque 3×3 alrededor de la zona central, que solo cambia cuando el foco se aleja más de 0,9 zonas. Una zona abandonada aguanta 4 s. Un pueblo pide además su propio conjunto de zonas. Los personajes del jugador piden las zonas de una caja de ±340 unidades (timer de 6 s). Los NPC no piden ninguna ([character-stats, zonas][m-cs]).

**Pelotones (squads)**
- Clases: `Platoon` → `ActivePlatoon` (con personajes) / `UnloadedPlatoon` (abstracto) / `UniquePlatoon` ([factions-squads-towns §1][m-fst]).
- Tras 4 s fuera de toda zona cargada, un pelotón pasa a `UnloadedPlatoon` (personajes copiados a un registro en memoria) si tiene `persistent` o está en una campaña viva; si no, se destruye. Los residentes de pueblo son persistentes. Los *homeless squads* y los rellenos de pool no lo son. Un no persistente descargado dura unos 64 s (**Verified**) ([§1][m-fst]).
- No hay una pasada global del mundo: cada facción avanza **un** pelotón descargado por frame, una facción por frame ejecuta su gestor de guerra, y un pueblo y un nido por frame reciben crecimiento/spawn ([Off-screen world][m-fst]).
- El paso descargado no cura, no aplica necesidades ni combate (**Observed**). Según el paquete IA se mueve en abstracto o se queda quieto ([Off-screen world][m-fst]).
- Si todos los miembros mueren, `declareDead`; con la plantilla `regenerates` y el pueblo vivo, el pelotón se marca para rehacerse ([§1][m-fst]).
- Un foro de Steam describe lo mismo desde el jugador: los squads de pueblo/campamento se guardan; los *homeless* se generan alrededor del jugador según frecuencia y pool de la región y se borran al salir del área (opinión de usuarios, vista como extracto de búsqueda) ([hilo][st-327]).

**IA**
- Las listas de objetivos de un personaje salen de los paquetes del pelotón: `AI fallback` de la FACTION más `Leader AI Goals` / `AI Goals` / `AI packages` de la plantilla. También pesan las listas de RACE y FACTION. Los `AI Goals` de un CHARACTER no llegan al personaje. Un pelotón sin paquetes se queda parado y solo se defiende (**Verified**) ([Squads without packages][m-fst]).
- Cada miembro cargado ejecuta un *chooser* de objetivos; el paquete define además el trabajo abstracto (`unloaded func`) fuera de pantalla ([Off-screen world][m-fst]; [ai.md][m-ai]).

**Dialogue packages**
- 293 registros DIALOGUE_PACKAGE (1890 DIALOGUE, 22 783 líneas). Líder NPC: `dialog leader` de la plantilla, si no `dialogue package` del CHARACTER, si no `dialog squad`; resto: `dialog squad`, si no el del CHARACTER (**Observed** / **Verified** por sonda) ([dialogue.md][m-dlg]).
- El diálogo también manda sobre la IA: efectos `change AI` (sustituye los paquetes del squad) y `AI contract` (paquete temporal con duración en horas) ([ai.md][m-ai]).

**Campañas (raids, asaltos, visitas)**
- Un `FactionWarMgr` por facción; 179 registros FACTION_CAMPAIGN. El contenido va dirigido al jugador: raids/asaltos a pueblos **del jugador**; no existe campaña NPC-pueblo contra NPC-pueblo. Tipos: ASSAULT_TOWN (159), CONQUER_TOWN (0), DEFEND_TOWN (13), TRADER_VISIT (7). Tirada cada 6 h de juego si no hay campaña activa (**Verified**) ([Campaigns][m-fst]).

**World states y town overrides**
- `WORLD_EVENT_STATE` se evalúa en vivo a partir de NPC únicos (muerto/vivo/preso) y relaciones de aliado/enemigo del jugador; no se almacena ([Relations and world states][m-fst]).
- Un town override se comprueba **solo al cargar la zona del pueblo** (nada ocurre en el momento de la muerte); gana el candidato con más world states cumplidos; se omite en pueblos del jugador y durante la pantalla de carga ([Town overrides][m-fst]).

**Lo que ha dicho Lo-Fi**
- "Town populations slowly regenerate when residents die" y pathfinding de muy largo alcance a través de zonas descargadas (nota "Upcoming 0.75.0", 21-08-2015) ([feed Plans][lf-plans]).
- El Kenshi 1 dependía de un motor de un solo hilo y su mapa ronda los 1000 km²; Kenshi 2 reparte la lógica en varios hilos (Blog #36, 17-06-2020; entonces en UE4) ([Blog #36][lf-36]).
- Kenshi 2: la web oficial solo dice que se hace a su ritmo; no publica diseño de simulación (consultada 30-12-2026) ([kenshi2when.com][k2]). El paso a UE5 y World Partition consta solo por extractos de búsqueda de noticias de Steam ([hub][st-news]).

### Inferences
- "NPC individual persistente" no existe en vanilla salvo para residentes, únicos, personajes del jugador y campañas. Una A-Life tiene que ser **dueña de la identidad y del estado** y tratar los personajes del juego como proyecciones temporales.
- La "vida" fuera de pantalla nativa es tan pobre que no compite con una A-Life externa; el conflicto real es que el spawner nativo sigue creando sus propios squads y regenerando residentes.

### Gaps
- No encontré ningún blog o entrevista de Chris Hunt que explique el diseño de la simulación. Las búsquedas dieron notas de versión, una entrevista de 2011 solo enlazada ([interview][lf-int]) y una de PC Gamer (13-05-2025) cuyo texto recuperado no trata la simulación ([PC Gamer][pcg]).
- No hay información oficial sobre cómo simulará NPC Kenshi 2.
- No se investigó el contenido de las líneas de diálogo, solo cómo se asignan los paquetes.

## 2. ¿Qué datos del juego puede reutilizar una A-Life y con qué herramientas?

### Takeaway
Casi todo (pueblos, residentes, plantillas de squad, facciones, biomas, campañas, carreteras, colocación por zonas) está en los ficheros del juego y es legible con herramientas abiertas. Este host ya tiene una copia de `data/`.

### Cited Findings
- Disponible en `/home/gabriel/kenshi/data`: `gamedata.base`, `Newwworld.mod`, `Dialogue.mod`, `rebirth.mod`, `mods.cfg`, `leveldata.level`, `roads.level`, `globalPathing.path`, `leveldata/zone.X.Y.zone`, `newland/`, `land/`, `factionNames*.txt`, `namesF/M/MF.txt` (listado local, no se leyó el contenido).
- El esquema de registros FCS sale de `fcs.def`; el editor tiene 113 valores de tipo (`src/Meitou.Data/Fcs/FcsRecordType.cs`) y los datos base usan 78 ([fcs-mod.md][m-fcs]).
- SQUAD_TEMPLATE: `leader` (solo la primera entrada), `squad`/`squad2`, `choosefrom list`, `animals`, `slaves`, `prisoners`, `housemates`, `faction`, `world state`, `roaming military`, `dont multiply`, `AI packages`, `regenerates`, campos de tienda y de edificio ([§4 Squad templates][m-fst]).
- Residentes: listas `residents` / `default resident` / `bar squads` de FACTION + TOWN (con `residents override`), `v0` = cantidad y `v1` = prioridad ([Town residents][m-fst]).
- TOWN incluye nidos (`type` 0). Los pueblos tienen dos pools (residentes, itinerantes) con presupuesto y un `SpawnInfoList` ponderado; los sectores llevan BIOME_GROUP. 103 FACTION en el juego base ([§1][m-fst]).
- Relación inicial A→B: la explícita, o `min(A.default, B.default)`; hostil ≤ −30, aliado ≥ 50 (**Verified**) ([Relations][m-fst]).
- Colocación de pueblos/edificios: ficheros `.zone`/`.level` con el mismo contenedor binario FCS, documentados en [zones.md][m-zones]. Terreno en [terrain.md][m-terr].
- Carreteras: el juego tiene red de rutas y los NPC la usan como alternativa cuando falla el navmesh; los jugadores también la prefieren según `Nameless` 0,3 ([pathfinding.md][m-path]).
- Coordenadas: un comentario comunitario sitúa la esquina en (−147456, −147456) y la unidad en 1/10 m (ver `docs/BRIDGE.md` local, que lo marca como no confirmado).
- **OpenConstructionSet** (C#, MIT, v4.1.0 de 11-02-2025, NuGet `OpenConstructionSet`): carga, edita y guarda ficheros de datos, respeta load order y localiza instalaciones Steam/GOG ([repo][ocs]). `OpenConstructionSet.Dump` vuelca los datos a JSON ([repo][ocsd]).
- **Meitou.Data** (GPL-3.0) lee FCS, Ogre, Havok, saves y mundo ([src/Meitou.Data][m-data]).
- **KenshiLib** expone `GameData` en memoria (solo dentro del juego) ([repo][kl]).

### Inferences
- 64 × 4608 = 294 912 = 2 × 147 456. La rejilla (verificada) cuadra con la esquina comunitaria, así que x,z ∈ [−147456, +147456] es muy probablemente el mundo completo (≈29,5 km de lado si 1 u = 0,1 m, ≈870 km², coherente con los "~1000 km²" de Lo-Fi). Esto permite sustituir el "candidato" de `docs/BRIDGE.md`; confirmarlo con posiciones reales de pueblos leídas de las zonas.
- Para la A-Life conviene un exportador offline único (con OCS o Meitou.Data) a JSON: facciones+relaciones, TOWN con posición, plantillas de squad, biome groups, carreteras. Ojo a la licencia: OCS es MIT; Meitou.Data es GPL.
- No redistribuir datos del juego: exportar en la máquina que tiene su propia copia.

### Gaps
- No verifiqué el formato de `roads.level` / `globalPathing.path` ni si OCS lee `.zone`/`.level`.
- No conté pueblos ni plantillas en los datos locales (no se ejecutó nada).
- OCS: último push 02-2025; no comprobé compatibilidad con 1.0.68.

## 3. ¿Qué ofrece MeitouClient v0.60.0 (mods, subsistemas, APIs)?

### Takeaway
Meitou v0.60.0 ya trae casi exactamente los primitivos que una A-Life necesita: generar un pelotón abstracto desde una plantilla, mandarlo fuera de pantalla, observar su carga, descarga, muerte y desaparición, etiquetarlo, retenerlo y borrarlo, incluso como plugin solo de servidor. Los límites: se genera desde SQUAD_TEMPLATE (no desde una lista de individuos), y la API cambia muy deprisa.

### Cited Findings
**Estado y sistema de mods**
- Versiones: v0.60.0 (30-12), v0.59.x (29/30-12); v0.28.0 introdujo multijugador experimental y servidor dedicado ([releases][m-rel], [CHANGELOG][m-ch]). Repo: 619 estrellas, 114 forks (API de GitHub, 30-12).
- Mods C# cargados en proceso con `meitou.json`; Lib.Harmony incluido; sin BepInEx; las DLL de RE_Kenshi no se cargan. `ModApi.Version` 11, admite 1–11 ([modding.md][m-mod]).
- Registro con `ModContext.AddSystem`; `IMod.Initialize`; `IModDataPhase` puede **añadir registros** (`Add(id, type, name)`) solo en `EditData`/`EditLateData`; `IModSaveData`; `IStateHashed`; `AddWorldState`; `IWorldReady.Ready(World, bool fromSave)`; `SimCommand` propios con `Enqueue`, atendidos en `Inputs`; ajustes, teclas, UI, marcadores de mapa ([modding.md][m-mod]).
- Contrato de determinismo: simulación por ticks con hash de estado; las llamadas de mutación solo en fases seriales. Herramienta `meitou-tools mod-check` ([Determinism][m-mod]).
- Compatibilidad: ApiCompat vigila los miembros **públicos** de cuatro ensamblados; lo interno (Harmony) cambia sin aviso; un mod con un miembro retirado se desactiva con aviso ([Versioning][m-mod]).

**Subsistemas reimplementados**: carga del mundo y población, IA, pelotones, pathfinding (DotRecast), combate, saves, campañas, comercio, multijugador ([src/Meitou.Simulation][m-sim], [simulation.md][m-simd]).

**Fuera de pantalla en Meitou (difiere del original; activado por defecto)**: `KeepRoamers` (el squad itinerante conserva sus personajes), `KeepDowned`, `OffscreenFights` (cada 2 s, stand-ins hostiles a ≤300 pelean con probabilidad S_A²/(S_A²+S_B²)), `OffscreenHealing`, `KeepWild`, `OffscreenOverrides`. Hay modo "Faithful" ([Off-screen tier][m-simd]).

**APIs de población** (`PopulationSystem`, `src/Meitou.Simulation/Population/`)
- `int SpawnPlatoon(World world, int faction, string templateId, int homeSite, Vector2 around, float minRadius, float maxRadius, long money = 0, int maxMembers = 0)` y sobrecarga con `SpawnOptions` (`Money`, `MaxMembers`, `Female`, `AllowedRaces`, `RaceOverrides`). Crea un pelotón **descargado** de una SQUAD_TEMPLATE en un punto transitable del anillo; carga como un itinerante cuando el jugador se acerca; se mantiene fuera de pantalla y se guarda aunque nunca haya cargado (`Platoon.ModSpawned`). Devuelve −1 si falla ([PopulationRoaming.cs][m-roam]; [World hooks][m-mod]).
- El paquete IA y el trabajo vienen de la plantilla (`PlatoonJobs.For`) ([PopulationRoaming.cs][m-roam]).
- Los ids de pelotón **se reasignan en cada carga**: usar `Platoon.ModTags[context.Id]` y `world.Platoons.FindByTag(context.Id, tag)` ([modding.md][m-mod]).
- `HoldPlatoon(world, platoon, mod, held)`, `SendPlatoon(world, platoon, mod, Vector2? point | CharacterId follow)`: detiene sus viajes y lo mueve fuera de pantalla por carreteras. El *hold* **solo actúa fuera de pantalla**; cargado, sigue su paquete y se le dirige con órdenes ([Driving NPCs][m-mod]).
- `DespawnPlatoon(world, platoon)`: lo elimina del todo; rechaza pelotones de pueblo, del jugador, en creación, fase paralela o combates fuera de pantalla ([Driving NPCs][m-mod]).
- `DraftSquad(world, member)` (desde v0.57.0): convierte un squad salvaje cargado en pelotón del mod ([modding.md][m-mod], [CHANGELOG][m-ch]).
- `SpawnIntoPlayerSquad` crea un único CHARACTER, **pero solo en squads de jugador**: un squad NPC cargado de un save perdería el añadido. `Defect` / `DefectSquad` cambian de facción ([World hooks][m-mod]).
- `CharacterPlacement.Place(world, characters, at)` teletransporta a un punto transitable ([Placing characters][m-mod]).
- `ISpawnCustomizer.Customize(in SpawnContext, SpawnOptions)` ajusta raza/sexo/edad antes de generar (debe ser puro y thread-safe) ([Spawn customization][m-mod]).
- `CharacterCold.Name`, `.Faction`, `.Stats`, `.Medical` son propiedades públicas (`Name` con setter) ([CharacterTable.cs][m-ct]).

**Persistencia de un pelotón de mod** (según la doc y el código; no probado en juego)
- Se mantiene fuera de pantalla sean cuales sean los ajustes de "keep" y se guarda aunque no haya cargado ([PopulationRoaming.cs][m-roam]).
- `LastingId` se conserva mientras el pelotón NPC sale del mundo y vuelve, y entre saves ([Character ids][m-mod]).

**Escribir estado en un NPC materializado**
- Registros públicos `DebugCommand : SimCommand`: `DebugSetStats`, `DebugSetStatValues`, `DebugDamage(ids, cut, part)`, `DebugHeal(ids, limbs)`, `DebugSetHunger`, `DebugTeleport`, `DebugSetRelation` ([DebugCommands.cs][m-dbg]). Son comandos de depuración, no una API de mods documentada.
- `LimbSurgery.Amputate` / `Detach` / `Fit` (API de motor; fases seriales) ([Limb surgery][m-mod]).
- Objetos: `context.Population.Items.Create` + `Inventory.Add`; después `CharacterRefresh.Refresh(..., CharacterRefreshKind.Equipment)` ([modding.md][m-mod]).

**Órdenes e IA**
- `world.GiveOrder(actor, row, target, site, point, queued)` y `GiveOrder(actor, row, OrderOptions)` sirven para NPC; devuelve `Run`, `Blocked` o `Gone`; p. ej. `TaskType.MoveCusOrdered`. `CanOrder` comprueba sin dar la orden ([Ordering characters][m-mod]).
- Objetivos propios en el *chooser*: `IChooserOwner`, `ChooserRegistry.Goal` / `.Jobs`, `IModGoal`; comandos `ChangeAi`, `StartContract`, `EndContract` ([modding.md][m-mod]).

**Observación de eventos**
- `ICharacterSpawnObserver.CharacterSpawned(World, in CharacterSpawned)` con `Character, RecordId, TemplateId, SquadId, Faction, Site, Kind, IsUnique, IsRespawn, RespawnCount`; **no** dispara al cargar saves ni al volver squads almacenados ([CharacterSpawnObserver.cs][m-spawnobs]).
- `ICharacterLoadedObserver.Loaded`, `ICharacterRemovedObserver.Removed` ([modding.md][m-mod]).
- `ICharacterDeathObserver.Died(World, in CharacterDeath)`: toda muerte cargada **y las de combates fuera de pantalla**, con causa, sitio y asesino ([Deaths][m-mod]).
- `IKnockoutObserver`, `ILimbObserver`, `IHealthChangeObserver`, `ICombatHitObserver`, `IFactionChangeObserver`, `ICarryObserver`, `IHeldStateObserver`, `IRecruitObserver`, `IRaidObserver`, `ITownLifecycleObserver` (`TownLoaded`/`TownUnloading`), `ITownSwitchObserver` ([modding.md][m-mod]).
- `IPlatoonObserver.PlatoonChanged(World, in PlatoonNotice)`: `Added`, `Removed` (con `Gone`: `Despawned`, `LostFight`, `NoMembers`, `Dropped`, `ByMod`, `Other`), `Loaded`, `Unloaded`, `Arrived` ([Platoon notices][m-mod]).
- `IOffscreenFightRule.Judge(...)` → `Fight`/`Skip`/`FirstWins`/`SecondWins`; `IRemovalVeto.Keep(...)` para vetar `CorpseDecayed`, `CorpseUnloaded`, `PlatoonDespawned`, `PlatoonOrphaned`, `WildSquadDropped` ([modding.md][m-mod]).
- No hay un "zone load" genérico documentado para mods: existen los observadores de pueblo, de pelotón y de personaje cargado ([modding.md][m-mod]).

**Identidad persistente**
- `world.LastingIds.GetOrGive(characterId)` → `LastingId` de 64 bits estable entre saves, descargas y cambios de squad (`CharacterId` cambia en cada mundo). `Find`, `KeptIds`; `world.CharacterTags.Set(character, context.Id, tag)`. Dos ramas de un mismo save pueden repetir ids ([Character ids][m-mod]).

**Sustituir a los NPC nativos**
- `WithheldResidents.Withhold(world, character, modId)` / `Release`; `AllowGuestResidents`; `ApplyTownVersion(world, site, townId, keepResidents)`; `HoldTown`; `Squad.Dormant` para squads de jugador ([modding.md][m-mod]).

**El mod actual del proyecto**
- `src/ArtOfWar.Meitou/mod/meitou.json`: `apiVersion` 6, `gameVersion` `>=0.27.0` (local). Se compila contra `Meitou.References` 0.27.0 y no usa internals (`docs/MEITOU.md`, local).

### Tabla de operaciones

| Operación | Meitou v0.60.0 (API pública documentada) | KenshiLib / RE_Kenshi (C++, direcciones por RVA) |
|---|---|---|
| Generar | `PopulationSystem.SpawnPlatoon` (plantilla) | `RootObjectFactory::createRandomSquad`, `createRandomUnloadedSquad`, `createRandomCharacter` |
| Ordenar | `World.GiveOrder`, `SendPlatoon`, `IModGoal`, `ChangeAi` | `Character::addOrder`, `addGoal`, `addJob` |
| Leer | `World.Characters`, `CharacterCold` | `getPosition`, `getFaction`, `isDead`, `isDown`, `isUnconcious`, `Character::medical`; `GameWorld::getCharactersWithinSphere` |
| Eventos | observadores `I*Observer` | ninguno de alto nivel: hooks propios |
| Retirar | `DespawnPlatoon` | `GameWorld::destroy(RootObject*, bool justUnloaded, const char*)`, `Platoon::declareDead` |
| Persistir | `LastingIds`, `ModTags`, `CharacterTags`, `IModSaveData` | a mano (handles + save) |

**La columna KenshiLib no se puede dar por utilizable junto a la KenshiMP del proyecto**: esta exige Kenshi 1.0.68 y RE_Kenshi arranca 1.0.65 (ver §4).

Fuentes: [modding.md][m-mod]; [RootObjectFactory.h][kl-rof], [Character.h][kl-ch], [GameWorld.h][kl-gw], [Platoon.h][kl-pl].

### Inferences
- Flujo recomendado: (1) la A-Life guarda sus individuos; (2) al acercarse un jugador → `SpawnPlatoon` + `ModTags` = id de A-Life; (3) `ICharacterSpawnObserver` (primera vez) / `ICharacterLoadedObserver` → nombre, `CharacterTags`, heridas, equipo; (4) `Died` / `HealthChanged` / `PlatoonChanged` → devolver destinos; (5) al alejarse, `DespawnPlatoon` tras leer el estado.
- Cuatro huecos que el flujo debe cubrir:
  - **Doble simulación**: `OffscreenFights` está activado por defecto y puede matar pelotones de la A-Life que se dejen fuera de pantalla. Registrar un `IOffscreenFightRule` que devuelva `Skip` (o el veredicto de la A-Life), o despawnearlos.
  - **Estado al salir**: un pelotón cargado que se elimina no recibe `Unloaded`. `ICharacterRemovedObserver.Removed` se dispara con el personaje aún legible: capturar ahí ([modding.md][m-mod]).
  - **`homeSite` obligatorio**: `SpawnPlatoon` devuelve −1 si `homeSite < 0`, también para NPC sin hogar; hay que asignar un sitio cercano ([PopulationRoaming.cs][m-roam]).
  - **Modo `serverOnly`**: valen `AddSystem`, observadores, `Population`, `Enqueue` e `IModSaveData`; se rechazan `RegisterCommand`, goals/jobs propios, registros de datos y UI. O sea, en la tabla no está disponible `IModGoal`; quedan `GiveOrder`, `SendPlatoon` y `ChangeAi` ([Server-only plugins][m-mod]).
- Para individuos concretos: un grupo por SQUAD_TEMPLATE arquetípica (creada en la fase de datos) o `maxMembers: 1`. Crear un registro por NPC en caliente no es posible (la fase de datos es solo al cargar).
- Como `SpawnPlatoon` crea pelotones **descargados**, se puede llamar antes de que el jugador llegue; eso evita el problema de generar sobre terreno sin cargar.
- El mod actual (API 6) debería seguir cargando en 0.60.0 si no usa miembros retirados. `apiVersion` 11 hace falta para `serverOnly` e `ICharacterSpawnObserver` (v0.48.0); `DraftSquad` (v0.57.0) se controla con `gameVersion`.

### Gaps
- No probé que un mod pueda encolar los `DebugCommand` en un servidor, ni que sirvan para reproducir una herida concreta (parte, stun, vendaje, sangre). No vi una API documentada para fijar la salud de cada parte a un valor.
- No está probado en juego que nombre, apariencia, equipo y heridas de un pelotón de mod sobrevivan a descarga+save+carga.
- No comprobé la firma de `ChangeAi`/`StartContract` ni cómo se traduce un `string` de facción a su índice `int`.
- Varias APIs citadas están "Verified" solo con mundos sintéticos (tests del propio Meitou).

## 4. ¿Qué ofrece la vía RE_Kenshi / KenshiLib / KenshiMP (la de `KenshiAoW.dll`)?

### Takeaway
KenshiLib da acceso a las funciones internas del juego (crear, ordenar, destruir), pero sin eventos ni persistencia, con toolchain antiguo y con riesgo de cuelgues. Sirve para un prototipo C++, no es una API estable. **Restricción principal:** la KenshiMP del proyecto exige 1.0.68 y RE_Kenshi arranca 1.0.65, así que las llamadas de KenshiLib vía RE_Kenshi no se pueden dar por combinables con ella.

### Cited Findings
- Firmas (commit `1ce4a16`, 05-09-2026): `createRandomSquad(Faction*, Ogre::Vector3, TownBase* homeTown, int maxnum, Building* home, GameData* squad, RootObjectContainer*, AreaBiomeGroup*, Platoon*, bool permanentsquad, const hand& AItarget, TownBase*, float sizeMultiplier, SquadType, bool)`; `createRandomCharacter(Faction*, Ogre::Vector3, RootObjectContainer*, GameData*, Building*, float age)`; `createRandomUnloadedSquad(...)` ([RootObjectFactory.h][kl-rof]).
- `ZoneManager::activateZoneMap/deactivateZoneMap`, `Platoon::activate/deactivate/isLoaded/teleport`, `Faction::activateUnloadedPlatoons` existen en las cabeceras ([ZoneManager.h][kl-zm], [Platoon.h][kl-pl]).
- `docs/BRIDGE.md` (local): "KenshiMP needs Kenshi 1.0.68 and RE_Kenshi runs 1.0.65", por lo que con RE_Kenshi instalado hay que lanzar con `--norekenshi`. Además, el cliente KenshiMP 0.3.3 tiene desactivado el hook `FactionRelation` (dirección equivocada): las relaciones que envía el servidor **no tienen efecto en el juego**.
- KenshiLib: GPLv3 (los plugins en general también), compilador VS2010 (v100), Boost 1.60, solo RELEASE ([README][kl]). v0.5.1 el 05-09-2026 ([releases][kl-rel]).
- RE_Kenshi v0.3.5 (26-08-2026) se basa en Kenshi 1.0.65; en 1.0.68 el instalador crea un ejecutable compatible ([README][rek], [releases][rek-rel]).
- Según el informe local, `KenshiAoW.dll` **no enlaza KenshiLib**: es un plugin Ogre que localiza funciones de `SaveManager` por patrón (`docs/BATTLEMAP.md`, `client/battlemap/src/locate.hpp`); comprobé que `plugin.cpp` y `Makefile` no mencionan KenshiLib.
- Problemas documentados por otros proyectos: el hook de creación de squads quedó desactivado porque la carga de zonas crea 100+ squads y corrompía/colgaba ([The404Studios HOOKS.md][k404]); destruir dos veces con `GameWorld::destroy` toca memoria liberada ([KenshiCoop, ReplicatorItems.cpp][kc]).
- El puente local (`docs/BRIDGE.md`) define TCP+JSON+HMAC en 127.0.0.1:4042; el módulo de juego no se ha probado en un Kenshi real y los mensajes `army` se ignoran (no genera guarniciones).

### Inferences
- Con KenshiLib habría que reimplementar detección de muertes/descarga (polling), identidad y limpieza. El protocolo del puente es reutilizable en cualquiera de las dos vías.
- `createRandomSquad` con `permanentsquad` es el candidato a replicar la persistencia nativa; hay que probarlo.

### Gaps
- No hay documentación de KenshiLib sobre hilos, ciclo de vida ni estabilidad de estas llamadas; no verifiqué que ningún mod publicado use `createRandomSquad` de forma estable.

## 5. Multijugador: ¿quién manda sobre los NPC y qué implica?

### Takeaway
Meitou usa un servidor autoritativo con clientes réplica: es el encaje natural para NPC dirigidos por servidor, idénticos para todos. En la KenshiMP que usa el proyecto el servidor solo arbitra la propiedad de entidades; la IA de NPC corre en cada PC (según el fork NerChyS), así que no garantiza NPC idénticos.

### Cited Findings
- Meitou v0.28.0+: co-op y clanes por UDP/TCP/Steam P2P, servidor dedicado `--server`, imagen Docker, RCON ([CHANGELOG][m-ch]).
- El servidor publica el mundo y cada asiento recibe su vista: trozos por zona + overlays por facción y asiento; los datos derivados se calculan en la réplica ([replication.md][m-rep]).
- Paridad: servidor y clientes deben tener los mismos datos, scripts y DLL de mods (hash SHA-256), **salvo** los mods `"serverOnly": true` (API 11) ([What servers check][m-mod]).
- Un plugin `serverOnly` (carpeta `--plugins-dir`) puede usar `AddSystem` (observadores incluidos), `AddWorldState`, `IModSaveData`, `Population`, `Enqueue`, comandos de consola, Harmony; **no** puede traer registros `.mod`, `leveldata`, Lua ni implementar `IModDataPhase`, ni registrar UI/goals/jobs propios ([Server-only plugins][m-mod]).
- Coste de red observado: un cliente recibe 22 KB/s con 20 bots y 43 KB/s con 100; un delta son 42 bytes por personaje y envío ([replication.md][m-rep]).
- RCON puede generar personajes, matar, retirar y cambiar relaciones (desde v0.28.2) ([CHANGELOG][m-ch]).
- **KenshiMP del proyecto** (MIT): origen The404Studios/Kenshi-Online, fork NerChyS/Kenshi_mp para 1.0.68 (`docs/DESIGN.md` §4); cliente publicado 0.3.3 (`docs/BRIDGE.md`).
  - NerChyS README: "NPC AI runs locally on each PC"; daño de combate no sincronizado del todo; solo 1.0.68 Steam verificado ([README][ner]).
  - Lectura local de `KenshiMP.Server` (`docs/DESIGN.md` §11): 16 jugadores máx., ids de NPC 256–8191, paquete de posiciones truncado a 255 entidades, sin filtrado por zona, clientes autoritativos sobre sus entidades; la simulación de NPC parece vivir en el host (inferido allí, no confirmado).
  - The404Studios: el modelo define `AuthorityType::Server` para NPC y objetos ([API.md][k404api]); su spawn remoto principal es "NPC Hijack" (intercepta la creación de un NPC y lo teletransporta), con los hooks `SquadCreate` y `SquadAddMember` desactivados por cuelgues ([HOOKS.md][k404]). "Server-authoritative AI for shared NPCs" figura como tarea en CONTRIBUTING.
- xemou/KenshiMP es **otro proyecto con el mismo nombre** (GPLv3, KenshiLib 0.5.1): cada jugador posee su squad y el host comparte el mundo ([repo][kmp]).
- nhoral/KenshiCoop (AGPL-3.0): host autoritativo del mundo, cada cliente de su squad; objetivo actual 2 jugadores; Kenshi 1.0.65 ([repo][kcr]).
- zeroit789/kenshi-coop (MIT, fork de la misma familia, 1.0.68): servidor a 20 Hz cuyo `authority_validator.cpp` rechaza que un cliente mande sobre entidades que no son suyas ([repo][zer]).
- En el puente local, el soporte de más de dos jugadores y que un cliente real dibuje a los demás no están comprobados (`docs/BRIDGE.md`).

### Inferences
- **Meitou**: la A-Life vive fuera y entra por un plugin `serverOnly` que abre un socket y convierte mensajes en `SimCommand`; los clientes no instalan nada. Los mods C# tienen acceso total a .NET, así que abrir el socket parece posible; no vi prohibición, pero conviene probarlo.
- Los arquetipos de SQUAD_TEMPLATE propios exigen un `.mod` que **no** puede ir en un plugin `serverOnly`: usar plantillas vanilla, o un mod de datos normal que sí instalen los clientes.
- Las entradas externas rompen la reproducibilidad "desde el save" salvo que pasen por comandos en fase serial; en multijugador no afecta a las réplicas, que no simulan.
- **KenshiMP del proyecto**: no hay API de spawn de NPC desde el servidor; habría que generar en el host o añadir mensajes y hooks de cliente. Sin garantía de que todos vean lo mismo.

### Gaps
- No leí la sección de autoridad de entrada/comandos de `replication.md` completa; no verifiqué que un pelotón de mod se replique igual que uno nativo (es lo esperable).
- No revisé el código de spawn de NPC del cliente NerChyS ni de xemou.

## 6. Límites prácticos: rendimiento y problemas conocidos

### Takeaway
No hay cifras fiables del límite en Kenshi vanilla; en Meitou un servidor sostiene miles de personajes, pero el coste de guardar y el pathfinding lejano son los puntos a vigilar.

### Cited Findings
**Kenshi original** (todo extractos de búsqueda, anecdótico)
- El tope de 30 reclutas por defecto; autores de mods avisan de caídas de FPS e IA al superarlo ([hilo/mod][st-705]).
- RE_Kenshi señala que la lectura del heightmap es ineficiente, sobre todo en HDD ([features][rek-feat]).
- Motor mayormente de un hilo (Lo-Fi, 2020) ([Blog #36][lf-36]).

**Meitou**
- Mundo de servidor con ~2300 personajes vivos y 20 asientos de clan: publicar cuesta 0,19–0,27 ms/tick la parte pública ([replication.md][m-rep]).
- Tick del mundo 4,2 ms con 20 bots y 6,4 ms con 100, en ese banco; el tick es de 1/30 s ([replication.md][m-rep]).
- El servidor baja a 15 ticks/s si el trabajo suavizado supera 33,3 ms ([dedicated-server.md][m-ded]).
- Cadencia lejana: un personaje lejos de cámaras y jugadores avanza 1 de cada 4 ticks (`FarTickPeriod`) ([Far cadence][m-simd]).
- Pausa de captura de save en el hilo del tick, cifras más recientes (GC como el del juego, máquina compartida): ~2200 personajes 109 ms (antes 137); ~12 200 personajes 306–333 ms (antes 466–641). Con GC de estación de trabajo: ~250–264 ms y ~442–454 ms. Las cifras mayores que da el mismo documento son de una etapa intermedia ([simulation.md][m-simd]).
- Rutas largas: a más de 8000 unidades o en zonas descargadas usa red de carreteras ([pathfinding.md][m-path]).
- Un personaje en una zona sin navmesh activo queda **congelado**; el original lo oculta reteniendo la carga ([pathfinding.md][m-path]). La activación de pelotones espera al navmesh porque un residente creado antes quedaba bajo el suelo del edificio (#1125) ([simulation.md][m-simd]).
- Squads que desaparecen: en modo Faithful, itinerantes descargados se pierden (15 de 15 en seis minutos en una prueba) ([Off-screen tier][m-simd]).

### Inferences
- Presupuesto inicial prudente (hipótesis, no medido): decenas de NPC materializados por jugador, cientos en total; el resto solo en la A-Life.
- Para evitar inflado del save: `DespawnPlatoon` al desmaterializar y no dejar miles de pelotones de mod (se guardan aunque no hayan cargado).
- Vetar retiradas (`IRemovalVeto`) solo lo imprescindible; la propia doc lo aconseja.

### Gaps
- Sin cifras publicadas de FPS frente a número de NPC en vanilla ni en cliente Meitou.
- Sin fuentes sobre NPC que caen por el terreno tras spawns por script en vanilla.
- Los bancos de Meitou no miden específicamente muchos pelotones de mod.

## 7. Mods que "dan vida" al mundo y el hueco que llenaría una A-Life

### Takeaway
Los mods conocidos (Living World, Reactive World, Genesis, mods de squads errantes) trabajan con world states, town overrides y más listas de spawn: reaccionan a muertes de únicos y relaciones del jugador, pero no dan historia a individuos.

### Cited Findings
(Living World, Reactive World y el parche: descripción y fechas obtenidas de la API pública de Steam `GetPublishedFileDetails` el 30-12-2026; se leyó el comienzo de cada descripción. Genesis: solo extractos de búsqueda.)
- **Living World** (creado 17-06-2019, actualizado 28-11-2021, ~243 700 suscripciones): "a large number of world state triggers and town overrides"; pueblos que cambian de dueño si mueren NPC importantes, según también tus alianzas ([Workshop][lw]). La afirmación de que no añade facciones ni pueblos es solo de un extracto; su descripción menciona nuevos inicios y contenido (Tech Hunters, Reavers).
- **Reactive World** (creado 10-04-2018, actualizado 09-08-2026, ~582 300 suscripciones): amplía el sistema de reacción del mundo (guerra civil de los Dust Bandits, lugares que caen ante los Fogmen, Western Hive si secuestran a la reina) ([Workshop][rws]). Que no es compatible con Living World consta por extracto ([Nexus][rw]). Parche de unión (20 a 24-08-2023): exige hacer backup e importar la partida ([Workshop][rwp]).
- Genesis: modifica criterios de world states; usuarios reportan conflictos y también que conviven (anecdótico) ([discusión][gen]).
- Límite técnico de fondo: overrides solo al cargar zona y world states basados en únicos/alianzas ([factions-squads-towns][m-fst]).
- En Meitou hay mods de ecosistema (p. ej. Fiefdom, Living Voices) según el informe anterior local; no se revisaron de nuevo.

### Inferences
- Lo que no pueden hacer: que un NPC concreto, no único, tenga continuidad (heridas, rencores, desplazamientos, muerte definitiva); guerras NPC contra NPC con consecuencias graduales; migraciones; reacción fuera de pantalla; memoria del jugador por individuo. Ese es el hueco de la A-Life.
- Al convivir con estos mods, la A-Life debe **leer** el TOWN efectivo (override) y las relaciones en vivo en lugar de los datos base.

### Gaps
- Sin versiones declaradas ni descripción completa de Genesis; no se revisaron mods de ciudades pobladas, migraciones o encuentros aleatorios.
- No encontré ningún mod que haga A-Life real; "Kenshi Virtual Simulation Engine" (itch.io) dice simular acechadores fuera de pantalla, visto solo como extracto ([itch][kvse]).

[m-rel]: https://github.com/VlcekM/MeitouClient/releases
[m-ch]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/CHANGELOG.md
[m-mod]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/modding.md
[m-simd]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/simulation.md
[m-sim]: https://github.com/VlcekM/MeitouClient/tree/v0.60.0/src/Meitou.Simulation
[m-data]: https://github.com/VlcekM/MeitouClient/tree/v0.60.0/src/Meitou.Data
[m-fst]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/game/factions-squads-towns.md
[m-cs]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/game/character-stats.md
[m-dlg]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/game/dialogue.md
[m-dbg]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/src/Meitou.Simulation/DebugCommands.cs
[k404api]: https://github.com/The404Studios/Kenshi-Online/blob/db743a1/docs/API.md
[m-ai]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/game/ai.md
[m-path]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/game/pathfinding.md
[m-fcs]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/formats/fcs-mod.md
[m-zones]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/formats/zones.md
[m-terr]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/formats/terrain.md
[m-rep]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/replication.md
[m-ded]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/docs/dedicated-server.md
[m-roam]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/src/Meitou.Simulation/Population/PopulationRoaming.cs
[m-spawnobs]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/src/Meitou.Simulation/Population/CharacterSpawnObserver.cs
[m-ct]: https://github.com/VlcekM/MeitouClient/blob/v0.60.0/src/Meitou.Simulation/CharacterTable.cs
[kl]: https://github.com/BFrizzleFoShizzle/KenshiLib
[kl-rel]: https://github.com/BFrizzleFoShizzle/KenshiLib/releases
[kl-rof]: https://github.com/BFrizzleFoShizzle/KenshiLib/blob/1ce4a16/Include/kenshi/RootObjectFactory.h
[kl-ch]: https://github.com/BFrizzleFoShizzle/KenshiLib/blob/1ce4a16/Include/kenshi/Character.h
[kl-gw]: https://github.com/BFrizzleFoShizzle/KenshiLib/blob/1ce4a16/Include/kenshi/GameWorld.h
[kl-pl]: https://github.com/BFrizzleFoShizzle/KenshiLib/blob/1ce4a16/Include/kenshi/Platoon.h
[kl-zm]: https://github.com/BFrizzleFoShizzle/KenshiLib/blob/1ce4a16/Include/kenshi/ZoneManager.h
[rek]: https://github.com/BFrizzleFoShizzle/RE_Kenshi
[rek-rel]: https://github.com/BFrizzleFoShizzle/RE_Kenshi/releases
[rek-feat]: https://github.com/BFrizzleFoShizzle/RE_Kenshi/wiki/RE_Kenshi-Features
[kmp]: https://github.com/xemou/KenshiMP
[kcr]: https://github.com/nhoral/KenshiCoop
[kc]: https://github.com/nhoral/KenshiCoop/blob/5a761e1/src/plugin/sync/ReplicatorItems.cpp
[k404]: https://github.com/The404Studios/Kenshi-Online/blob/db743a1/docs/HOOKS.md
[ner]: https://github.com/NerChyS/Kenshi_mp
[zer]: https://github.com/zeroit789/kenshi-coop
[ocs]: https://github.com/lmaydev/OpenConstructionSet
[ocsd]: https://github.com/lmaydev/OpenConstructionSet.Dump
[lf-plans]: https://lofigames.com/tag/plans/feed/
[lf-36]: https://lofigames.com/blog-36-may-commuity-update/
[lf-int]: https://lofigames.com/interview/
[k2]: https://kenshi2when.com/
[st-news]: https://store.steampowered.com/news/app/233860
[pcg]: https://www.pcgamer.com/games/survival-crafting/too-many-games-let-their-players-succeed-says-developer-of-notoriously-tough-survival-rpg-kenshi-and-thats-mind-numbingly-boring-to-me/
[st-327]: https://steamcommunity.com/app/233860/discussions/0/3276942988970004699
[st-705]: https://steamcommunity.com/sharedfiles/filedetails/?id=705119823
[lw]: https://steamcommunity.com/workshop/filedetails/?id=1772722749
[rw]: https://www.nexusmods.com/kenshi/mods/114
[rws]: https://steamcommunity.com/workshop/filedetails/?id=1358096888
[rwp]: https://steamcommunity.com/sharedfiles/filedetails/?id=3022907629
[gen]: https://steamcommunity.com/workshop/filedetails/discussion/1880985984/2733047810432705395
[kvse]: https://problemchild1500.itch.io/kenshi-virtual-simulation-engine
