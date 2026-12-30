# A-Life de S.T.A.L.K.E.R. (X-Ray, mods, AlifePlus, «Evolve», S.T.A.L.K.E.R. 2): notas para un blueprint reutilizable

Fecha de corte: 30-12-2026.

**Aviso legal antes de usar estas notas.** La licencia de AlifePlus (basada en PolyForm Perimeter 1.0.0) prohíbe *"Reproducing the software's implementation to build standalone replacements (even with credit)"* y la ingeniería inversa o extracción automatizada para reproducirlo en otro software; sí permite *"Independent implementations that do not reproduce this software's implementation"* — [LICENSE](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/LICENSE). Para otro juego hay que tomar ideas de diseño generales e implementar desde cero, sin seguir su código ni su arquitectura interna. OpenXRay y los scripts desempaquetados de Anomaly derivan de código de GSC: tratarlos como referencia, no copiar código (inferencia prudencial; no revisé sus licencias).

**Evidencia vista sólo en resultados de búsqueda** (no abrí la página o llegó truncada): declaraciones del lanzamiento de S2 (Windows Central truncada; PC Gamer y GameSpot sin abrir), itc.ua, digitalcitizen, las páginas de Nexus y las de ModDB (tutoriales de AI map, Warfare, AlifeGuard, AlifeBalance).

**Versiones de las fuentes de código** (commits fijados en los enlaces): OpenXRay `xray-16` 2a8e514 (20-12-2026, linaje Call of Pripyat); scripts desempaquetados de **Anomaly 1.5.3** 6187cf7 (24-10-2026); Stalker_GAMMA 91ad391 (17-12-2026); AlifePlus a2fbc3f (30-12-2026, docs 1.8.11-snapshot; la última etiqueta publicada es 1.8.10).

## 1. A-Life original (X-Ray): online/offline, planificación, grafos y diseño recortado

### Takeaway
A-Life es un sistema de LOD: los objetos existen siempre como «entidades de servidor» y sólo se instancian como objetos de juego dentro de un radio con histéresis; fuera de él avanzan por un grafo grueso (game graph) con un presupuesto fijo por tick. La tabla cruzada game graph ↔ level graph es la pieza que permite cambiar de LOD sin perder la posición.

### Cited Findings

**Online/offline (motor, OpenXRay 2026)**
- `online_distance = switch_distance × (1 − switch_factor)`, `offline_distance = switch_distance × (1 + switch_factor)` (histéresis) — [alife_switch_manager_inline.h](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_switch_manager_inline.h)
- Un objeto offline pasa a online si la distancia al actor es ≤ online_distance y uno online vuelve si es > offline_distance; hay vetos `can_switch_online()/can_switch_offline()`; los objetos acoplados (inventario, `ID_Parent != 0xffff`) siguen a su padre — [alife_dynamic_object.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_dynamic_object.cpp), [alife_switch_manager.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_switch_manager.cpp)
- El grupo (`CSE_ALifeOnlineOfflineGroup`, el «squad») conmuta como unidad, comprobando la distancia de sus miembros — [alife_online_offline_group.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_online_offline_group.cpp)
- Al volver offline, el motor destruye el objeto de juego y conserva la entidad de servidor con los hijos guardables; al volver online la re-spawnea — [alife_switch_manager.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_switch_manager.cpp)
- Iassenev (entrevista 2008, sobre SoC): *"offline behavior can be considered the LoD (level of detail) of the online"*; el radio online *"usually it is about 150 meters"*; offline no hay animaciones, sonidos, gestión activa de inventario ni suavizado de ruta — [Game Developer](https://www.gamedeveloper.com/game-platforms/interview-inside-the-ai-of-i-s-t-a-l-k-e-r-i-)

**Valores de `alife.ltx`**

| Config | switch_distance (m) | factor | objects_per_update | process_time (µs) | schedule_min/max (ms) | online/offline derivados (m) |
|---|---|---|---|---|---|---|
| Anomaly 1.5.3 | 750 | 0.1 | 20 | 900 | 1/1 | 675 / 825 |
| GAMMA «Alife optimization» | 450 (auto_switch: 1250 al cargar, luego 450) | 0.1 | 3 | 4320 | 170/470 | 405 / 495 |
| GAMMA «Turn this on if you stutter» | 1500 | 0.1 | 20 | 900 | 1/1 | 1350 / 1650 |

- Fuentes: [Anomaly alife.ltx](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/configs/alife.ltx); [GAMMA optimization](https://github.com/Grokitach/Stalker_GAMMA/blob/91ad3917ee9d13ddc43e734fc85c4c895206ad21/G.A.M.M.A/modpack_addons/G.A.M.M.A.%20Alife%20optimization/gamedata/configs/alife.ltx); [GAMMA stutter](https://github.com/Grokitach/Stalker_GAMMA/blob/91ad3917ee9d13ddc43e734fc85c4c895206ad21/G.A.M.M.A/modpack_addons/Turn%20this%20on%20if%20you%20stutter/gamedata/configs/alife.ltx) (no determiné cuál de los dos gana en el orden de carga por defecto de GAMMA). `time_factor = 6` (6 s de juego por segundo real), `normal_time_factor = 10`.

**Planificador**
- Dos pasadas por actualización: `update_switch()` (objetos del nivel actual) y `update_scheduled()` (round-robin de objetos «schedulable»); puede ejecutarse en hilo paralelo (`mtALife`) — [alife_update_manager.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_update_manager.cpp)
- El registro programado actualiza como máximo `objects_per_update` entidades por llamada, sin repetir ninguna en el mismo ciclo (`m_schedule_counter`); se instancia con el límite por tiempo desactivado (`false`) — [alife_schedule_registry.h](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_schedule_registry.h), [safe_map_iterator_inline.h](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/safe_map_iterator_inline.h)
- `process_time` alimenta el límite temporal del registro del nivel (pasada de switch). La fórmula `µs − µs·update_monster_factor/1000000` hace que `update_monster_factor` casi no tenga efecto (900 → 899,99991): parece un fallo de unidades (lectura propia del código) — [alife_update_manager.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_update_manager.cpp)

**Qué se simula offline**
- Movimiento: ruta sobre el game graph filtrada por máscara de terreno del personaje (`m_tpaTerrain`); cada actualización avanza `(Δt_juego_s / normal_time_factor) × speed` consumiendo aristas; velocidad distinta en el nivel del jugador (`m_fCurrentLevelGoingSpeed`) y fuera (`m_fGoingSpeed`); el primer Δt se descarta — [alife_monster_detail_path_manager.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_monster_detail_path_manager.cpp)
- Elección de tarea individual: si no tiene smart terrain, cada `smart_terrain_choose_interval` recorre todos los smart terrains habilitados y toma el de mayor `suitable()` — [alife_monster_brain.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrServerEntities/alife_monster_brain.cpp)
- Combate offline (SoC, según Iassenev): *"In offline mode this was simulated: the opponents took turns making moves"*, resultado por fórmula más azar — [Game Developer](https://www.gamedeveloper.com/game-platforms/interview-inside-the-ai-of-i-s-t-a-l-k-e-r-i-). En el código actual (linaje CoP) la llamada `check_for_interaction` está comentada con *"Do not forget to uncomment here!!!"*, aunque existen los gestores de combate/interacción — [alife_monster_abstract.cpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrGame/alife_monster_abstract.cpp)
- Noticias: *"To notify player about the offline activity, we used news, which were generated if some character could see an event or its consequences"* — [Game Developer](https://www.gamedeveloper.com/game-platforms/interview-inside-the-ai-of-i-s-t-a-l-k-e-r-i-)
- Los quests los generan los smart terrains; al cambiar de nivel el personaje se teletransporta al punto de destino y pasa a offline para que el jugador no lo vea — [entrevista AiGameDev 2008, copia en blog](https://blog.jilecek.cz/blog/2022/04/13/a-life-emergent-ai-and-s-t-a-l-k-e-r-an-interview/)

**Capa de mapa: level graph, game graph, cross table**
- Level graph (malla de «AI nodes», por nivel): rejilla con cabecera `{version, count, cell_size, factor_y, aabb, guid}`. Nodo v10 = 23 bytes: 12 B con 4 enlaces de 23 bits, cobertura alta y baja (2+2 B), plano (u16), posición empaquetada (5 B: xz en 3, y en 2). v11 = 24 B con enlaces de 25 bits — [LevelStructure.hpp](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/Common/LevelStructure.hpp)
- Game graph (global): cabecera `{u8 version, u16 vertex_count, u32 edge_count, u32 death_point_count, guid, levels}`; vértice `{local_point, global_point, level_id:8, level_vertex_id:24, u8 vertex_types[4], edge_offset, point_offset, u8 neighbour_count, u8 death_point_count}`; arista `{u16 vertex_id, float distance}`; los niveles tienen `{name, offset, id, section, guid}` — [game_graph_space.h](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrAICore/Navigation/game_graph_space.h)
- Cross table (por nivel): una celda por AI node `{u16 game_vertex_id más cercano, float distancia}`; cabecera con GUIDs de nivel y de juego para detectar datos desincronizados — [game_level_cross_table.h](https://github.com/OpenXRay/xray-16/blob/2a8e51405682f9aae63c184a8174b6862ef8ef5d/src/xrAICore/Navigation/game_level_cross_table.h)
- Construcción en el SDK (guías comunitarias): `level.ai` (mapa AI por nivel), `level.graph` (parte del grafo global de ese nivel), `game.graph` (unión), `level.gct` (cross table); los *graph points* se colocan en el editor y xrAI los traduce a vértices; el AI map debe ser conexo (sin islas) — [ModDB: creating AI map and graph](https://www.moddb.com/tutorials/creating-ai-map-and-graph), [ModDB: all.spawn](https://www.moddb.com/tutorials/working-on-allspawn-with-soc-level-editor). La búsqueda atribuye a estas guías un techo de ~3 millones de AI nodes y ~400 graph points por limitaciones de memoria de xrAI (dato comunitario no verificado).
- Los IDs de objeto son de 16 bits (`0xffff` = inválido); hay mods que liberan objetos para evitar el *crash* de 65k — [AlifeGuard](https://www.moddb.com/mods/stalker-anomaly/addons/alifeguard-1001)

**Diseño «completo» de 2002-2004 y recortes**
- Iassenev: estaba previsto ampliar tipos de quest y *"character behaviour would diversify due to introduction of requirements of food and sleep"*; también que los personajes pudieran desvelar el misterio de la Zona antes que el jugador; escenarios de escasez de munición no llegaron porque *"all characters received unlimited ammo"*; las zonas de historia se aislaron con *space restrictors*; los monstruos no usan GOAP — [Game Developer](https://www.gamedeveloper.com/game-platforms/interview-inside-the-ai-of-i-s-t-a-l-k-e-r-i-), [entrevista AiGameDev](https://blog.jilecek.cz/blog/2022/04/13/a-life-emergent-ai-and-s-t-a-l-k-e-r-an-interview/)
- *"Our A-life implementation does not claim to be full and pure"* — [misma entrevista](https://blog.jilecek.cz/blog/2022/04/13/a-life-emergent-ai-and-s-t-a-l-k-e-r-an-interview/)
- (De segunda mano: documentos internos de GSC filtrados, citados por el manifiesto de AlifePlus) tarea elegida por distancia y equipo, autocuración y comida, venta de botín, noticias dependientes de testigo, señal de socorro (*"(a) Ignore. (b) Kill and rob. (c) Rescue."*), recompensas de comerciantes sobre asesinos — [manifesto.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/manifesto.md)

### Inferences
- Coste offline ≈ O(entidades actualizadas por tick), no O(población); el precio es latencia: con N entidades y k por tick, cada una se actualiza cada N/k ticks, por lo que la lógica offline debe integrar Δt (como hace el movimiento).
- Las tres capas (nodos finos, grafo grueso, tabla de correspondencia precalculada) son el patrón reutilizable; en terreno abierto o de RTS equivaldría a navmesh/rejilla + grafo de regiones + mapa celda→región.

### Gaps
- No leí una explicación explícita de GSC de **por qué** se recortó la «A-Life completa» (rendimiento, jugabilidad, plazos).
- El código de xrAI/constructores de grafo no está en el checkout de OpenXRay consultado.
- No obtuve los `alife.ltx` originales de SoC/CS/CoP.

## 2. Smart terrains, simulation board, squads, trabajos, guerra de facciones, respawn y topes

### Takeaway
En CS/CoP (y Anomaly) el mundo es un tablero: los squads puntúan objetivos, caminan y ocupan smart terrains; el smart reparte trabajos a cada NPC y repone población. El código real es bastante más tosco que su fama, con varios defectos aprovechables como lecciones.

### Cited Findings
Todo lo siguiente es de los scripts de **Anomaly 1.5.3** salvo indicación.

**Estructuras**
- `SIMBOARD.smarts[id] = {smrt, squads{set}, population}`; `SIMBOARD.squads[id]`; los squads con objetivo scripted no cuentan para la población — [sim_board.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_board.script)
- El arranque siembra squads según una lista por smart, multiplicada por factores de población de stalkers/mutantes — [mismo](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_board.script)

**Elección de objetivo**
- `prior = (5 + props[facción] + Σ peso_comportamiento × props) × (1 + 1/dist)`; descarta smarts llenos (`population >= max_population`), deshabilitados, y cambios de nivel para mutantes — [simulation_objects.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/simulation_objects.script)
- `dist` es la distancia euclídea entre puntos globales del game graph ([utils_obj.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/utils_obj.script)). Como el factor sólo va de 1 a 2 y cae como 1/dist, la distancia apenas influye más allá de unos metros (lectura propia).
- Guarda un «top 5» y con 50 % toma el mejor, con 50 % uno aleatorio de los 5. El bucle sustituye la primera entrada peor, no la mínima, así que no es un top-5 exacto — [sim_board.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_board.script)
- El squad camina → `am_i_reached` → espera `idle_time` (por defecto aleatorio 2-8 horas de juego ≈ 20-80 min reales) → elige otra vez; `scripted_target` anula la elección; un objetivo de «ayuda» puede forzar destino — [sim_squad_scripted.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_squad_scripted.script)

**Asignación de trabajos (gulag)**
- El smart mantiene tablas de trabajos de stalker, monstruo y helicóptero, `npc_info[id]` y `npc_by_job_section` (un NPC por trabajo). Un NPC **sin** trabajo examina online toda la tabla y offline 1 candidato por llamada (`STEP_SIZE_OFFLINE = 1`). Uno **con** trabajo válido sólo busca uno libre de mayor prioridad; el límite es `now and #jobs or st and STEP_SIZE or STEP_SIZE_OFFLINE`, pero `st` no está declarada en ese bloque, así que (lectura propia) salvo que exista una `st` global el `STEP_SIZE = 5` no se usa. Sólo asigna con el smart en el nivel del actor, y `update_jobs()` sólo se llama con el smart online. Respeta el refugio en emisiones salvo trabajos exclusivos — [smart_terrain.script, `select_npc_job`](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/smart_terrain.script)
- El trabajo activa un esquema de lógica que ejecuta el planificador GOAP (campfire, camper, sleeper, animpoint…) — [architecture.md de AlifePlus, descripción de la cadena vanilla](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/architecture.md)

**Respawn y topes**
- Parámetros por smart: `max_population`, `respawn_idle` (def. 43200 s de juego = 2 h reales), `respawn_radius` (def. 150 m), `respawn_only_level`, `faction_controlled`, y por sección `spawn_squads` + `spawn_num` (cuota); `already_spawned[sección].num` se guarda en la partida — [smart_terrain.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/smart_terrain.script)
- `try_respawn`: no respawnea si el actor está a menos de `respawn_radius`; como máximo **un** squad por smart y ciclo, de una sección aleatoria bajo cuota; la cuota se multiplica por el factor de población (si < 1 actúa como probabilidad). La comprobación de `max_population` dentro de `try_respawn` está **comentada**: el tope de población filtra destinos, no el respawn — [mismo](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/smart_terrain.script)
- En las configs, `max_population` suele ser 1 (218 apariciones), 2 (150) o 3 (62) y `respawn_idle` suele ser 86400 (recuento propio) — [configs](https://github.com/Tosox/STALKER-Anomaly-gamedata/tree/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/configs)

**Guerra de facciones de Clear Sky**
- La página oficial describe una guerra por territorio, recursos y puntos de control hacia el centro de la Zona (de segunda mano, vía manifiesto) — [cs.stalker-game.com](https://cs.stalker-game.com/en/?page=gameplay)
- La documentación del mod Warfare (Call of Chernobyl) dice que su simulador de combate está ligado al rango «de forma similar a Clear Sky» y que las bases capturadas generan squads (≈1 por minuto) — [ModDB Warfare](https://www.moddb.com/addons/warfare)

### Inferences
- Modelo en dos niveles reutilizable: **estratégico** (squad → sitio, utilidad) y **táctico** (sitio → roles por NPC). El diseñador da contenido a los sitios; la IA no necesita saber qué es una fogata.
- Fallos a corregir: distancia sin peso real (usar coste de ruta con decaimiento útil), todos los squads de una facción puntúan igual, tope de población inconsistente.

### Gaps
- No encontré scripts desempaquetados de Clear Sky ni de CoP puro: **la mecánica exacta de la guerra de facciones de CS (puntos de recurso, reglas de captura, refuerzos) queda sin documentar**. Los scripts de Anomaly derivan de ese linaje pero no deben presentarse como vanilla CoP.
- Detalles de SoC (gulags originales) no verificados en código.

## 3. Era Anomaly / GAMMA: Warfare, combate offline y mods de A-Life

### Takeaway
Los mods cambian tres cosas: radios y presupuestos, quién decide el destino de los squads (Warfare, AlifePlus, BAO) y cómo se resuelven los combates no vistos (simulador en Lua basado en la suma de rangos).

### Cited Findings

**Combate offline (`sim_offline_combat.script`, autor Tronex, 2019; en Anomaly 1.5.3)** — [código](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_offline_combat.script)
- Modos: apagado / «full» (en cada `squad_on_update`) / sólo en smarts (`smart_terrain_on_update`); re-escaneo de tablas cada 30 s reales.
- Distancia de combate 20 m (40 m en Warfare), comparada en XZ al cuadrado; 1 oponente a la vez.
- Poder del NPC = su rango; mutante = factor de clase × 27000 ±20 % (rata 0,01, perro 0,1, chupasangre 0,5, quimera 1,3, pseudogigante 1,5); multiplicador por facción en Warfare.
- `daño = poder_atacante × (0,4 + rand×0,2)`; si el poder defensor cae a ≤0 muere el squad; si el daño acumulado supera el poder de un NPC aleatorio, muere ese NPC.
- Excluye squads de tareas y de dadores de quest; dos squads «especiales» (no `common`) no combaten entre sí; si uno es especial y comparten objetivo, **el otro se elimina directamente** (salvo que el especial sea monstruo/zombi).
- Contradicción comentario/código: el comentario dice que los niveles con más de 30 squads quedan fuera; el código hace lo contrario (sólo simula si `ceil(factor_pop × 30) < cuenta`). Fuera de Warfare sólo hay combate en niveles muy poblados; en Warfare el contador empieza en 30 y con factor 1 está activo siempre (lectura propia).

**Warfare (integrado en Anomaly)**
- Decide **cada smart con dueño**, no cada squad: cada 1-9 min de juego, con probabilidad `expansion_aggression` (50 en el preset del ejército) añade objetivos (máx. `max_smart_targets_per_base` = 2), monta una «invasión» de `max_population × invasion_size` squads (1-2,5), espera 5-30 min de juego (noche con `night_activity_chance` 50 %) y los envía — [smart_terrain_warfare.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/smart_terrain_warfare.script), [preset](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/configs/presets/warfare_default.ltx)
- Puntuación de objetivos con pesos por facción: `target_on_same_level_priority` 100, `base_priority` 10, `resource_priority` 5, `territory_priority` −5, etc. — [preset](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/configs/presets/warfare_default.ltx)
- Propiedad: un smart neutral pasa a la facción con más squads; el dueño actual lo conserva mientras tenga presencia — [`check_owner`](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/smart_terrain_warfare.script)
- Economía agregada: recursos acortan el respawn de facción (lerp 90→15) y bases aumentan el tamaño de invasión; reapariciones de facción con espera 30-120; bonus al enemigo del jugador — [warfare_factions.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/warfare_factions.script)
- `find_target` en `sim_squad_warfare.script` calcula una distancia que no usa y no encontré llamadas a ella: probablemente código muerto — [fuente](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_squad_warfare.script)
- Modo historia frente a Warfare: historia usa la elección por squad de la sección 2; Warfare modifica `generic_update` y dirige los squads desde los smarts — [sim_squad_warfare.script](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_squad_warfare.script)

**Mods populares**
- GAMMA: paquetes «Alife optimization», «Alife fixes», «Warfare Patch» — [modpack_addons](https://github.com/Grokitach/Stalker_GAMMA/tree/91ad3917ee9d13ddc43e734fc85c4c895206ad21/G.A.M.M.A/modpack_addons)
- AlifeGuard limita NPCs online y libera entidades; AlifeBalance modula tasas y cuotas — [AlifeGuard](https://www.moddb.com/mods/stalker-anomaly/addons/alifeguard-1001), [AlifeBalance](https://www.moddb.com/mods/stalker-anomaly/addons/alifebalance)
- Existen además Warfare ALife Overhaul (Vintar0; build de erepb) y Better A-Life Overhaul (conducción propia de squads y resolución offline) — [readme AlifePlus](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/readme.txt), [ModDB](https://www.moddb.com/mods/stalker-anomaly/addons/warfare-alife-overhaul-new)

### Inferences
- La resolución por suma de rangos favorece bolas de nieve: el vencedor sube de rango y gana más. Falta terreno, cobertura, munición, huida y heridos; las «eliminaciones directas» por squads especiales son una fuente de muertes injustificadas.

### Gaps
- No analicé los parches específicos de GAMMA sobre combate offline ni el código de BAO.
- Unidad exacta de los intervalos de respawn/patrulla de facción de Warfare no verificada.

## 4. AlifePlus

(Ver aviso de licencia arriba: lo que sigue describe el diseño a nivel conceptual, con base en su documentación pública; no es una especificación para reimplementarlo.)

### Takeaway
AlifePlus (autor Damian Sirbu) sustituye la «lotería ponderada» vanilla por un bucle causa→consecuencia a nivel de squad, sin spawns ni teletransportes para sus reacciones, con límites de tasa estrictos. Es la mejor referencia de «comportamiento con motivo», pero opera sobre squads, con parte del estado volátil y parte de los efectos sólo cerca del jugador.

### Cited Findings

**Proyecto y versiones**
- Repositorio oficial: [github.com/damiansirbu-stalker/AlifePlus](https://github.com/damiansirbu-stalker/AlifePlus); ModDB: [addon](https://www.moddb.com/mods/stalker-anomaly/addons/alifeplus-v1-0-01); Nexus: [mods/103](https://www.nexusmods.com/stalkeranomaly/mods/103?tab=docs). (Hay copias de terceros, p. ej. ArchiTecCTT/AlifePlus; el autor denuncia clones no autorizados.)
- Etiquetas Git: 1.1.0/1.1.1 (18/19-03-2026), 1.2.0 (30-03), 1.3.0 (11-04), 1.4.0 (19-04), 1.5.0 (27-04), 1.6.0 (17-05), 1.7.0 (28-05), 1.8.0 (29-06), 1.8.5 (26-07), 1.8.7 (16-08), 1.8.8 (28-09), 1.8.9 (11-10), 1.8.10 (09-12-2026) — [tags](https://github.com/damiansirbu-stalker/AlifePlus/tags)
- Hitos: 1.0.0 causas reactivas (massacre, squadkill, basekill, élites, wounded, harvest) y «radiantes» (stash, area); 1.1.0 élites de 10 niveles y *A-Life Ratio*; 1.2.0 sistema de necesidades (9) y noticias; 1.8.10 *Dynamic jobs* y refugio en emisiones; 1.8.11 (sin publicar) distingue hubs y outposts — [changelog](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/changelog)

**Filosofía (citas)**
- *"AlifePlus builds the A-Life GSC designed and cut."* / *"AlifePlus replaces the lottery with causes. An event in the Zone becomes a cause, the cause draws a consequence, and the consequence is the next event."* / *"There is no director and no script of what should happen."* / *"A consequence moves a squad that already exists."* / *"The simulation does not revolve around the player."* — [manifesto.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/manifesto.md)
- Lema: *"You are not special."* — [identity.txt](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/identity.txt)

**Qué añade** — [manifesto.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/manifesto.md)
- Reacciones: masacre (carroñeros, investigación de la facción, saqueadores), aniquilación de squad (venganza y persecución), pérdidas en base (refuerzo/evacuación), uso de botiquín (depredadores y ayuda), recogida de artefacto (robo), muerte de un alfa.
- Necesidades de stalkers (hambre, sueño, descanso, cura, refugio, dinero, suministro, trabajo, social) e instintos de mutantes (huir, alimentarse, dormir, vagar, manada), con ciclo día/noche.
- Territorio: conquista, enjambre e infestación; los puestos conquistados generan comerciante/barman/mecánico/médico y guardias.
- Mutantes «alfa» individuales con 10 niveles; economía de objetos reales (saqueo con propietario, comercio, trueque, mercado de facción); escondites (saquear, emboscar, rellenar); noticias PDA con quién/qué/dónde/cuándo.
- Dos filtros de decisión: **alineamiento** (qué puede hacer una facción/especie) y **personalidad** (probabilidad, con suelo y techo).

**Arquitectura (alto nivel)** — [architecture.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/architecture.md)
- Lua sobre el motor, apoyado en la librería `xlibs`; capa `ap_core_*` (productor, consumidor, broker de squads, limitador, caché, noticias/registro, mapa) y capa `ap_ext_*` (causas, consecuencias, tracker, mutadores de smart, economía).
- Flujo: eventos del motor y un «latido» propio → filtros → generador de causa → bus pub/sub → manejadores de consecuencia. Escribe básicamente un destino forzado (`scripted_target`); los trabajos individuales los sigue asignando el smart vanilla.
- Datos por squad: marcas de tiempo por necesidad, instinto y oportunidad. **Sólo de sesión** (se reinician al cargar; caché de 100 entradas); del tracker persisten los contadores de asesinatos y alfas. Fuera del tracker, las conquistas se restauran al cargar y el contador de viajes fuera de mapa también se guarda. Los temporizadores de 100 entradas frente a ~776 squads pueden expulsarse incluso dentro de una sesión (inferencia). Registro de actividad FIFO de 256 entradas.

**Números por defecto** — [architecture.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/architecture.md)
- 5 decisiones espontáneas/min; 20 eventos por categoría/60 s; 1 reacción por causante y hora de juego; 2 viajes fuera de mapa por nivel cada 48 h de juego; orden scripted caduca a las 7200 s de juego; retención tras llegar 300 s; conquista decae a las 48 h; máx. 3 conquistas por facción y nivel.
- Alcances: vista 200 m, radio 500 m (stalkers), olfato 300 m (mutantes).
- Cifra citada como contexto: `squad_on_update` se dispara ~6 624 veces/min sobre ~776 squads y sus filtros antiguos descartaban el 99,94 %.

**Rendimiento (afirmaciones del autor, sin verificación independiente)**
- Objetivo 0,1 ms de media y techo de 2 ms por llamada en cada flujo; sin trabajo continuo por fotograma — [architecture.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/architecture.md)

**Limitaciones y compatibilidad**
- Requiere Anomaly 1.5.3, xlibs y *modded exes* recientes; incompatible con Better A-Life Overhaul ≤1.4.4; reconoce y no toca squads de Warfare y BAO actual; los marcadores de mapa son de depuración y pueden fallar — [readme](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/readme.txt)
- El README anuncia economía *"online and offline"*, pero el changelog 1.8.11 corrige que un escondite se vaciara al llegar un squad lejos: ahora *"stays full until a squad loots it near you"* — [changelog](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/changelog)
- La facción de un smart sólo se recalcula online y vanilla la revierte al cargar, por lo que las conquistas hay que re-aplicarlas periódicamente — [architecture.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/architecture.md)
- El changelog 1.8.11 lista muchos fallos de ciclo de vida: perseguidores que abandonaban para comer, que no salían por conservar trabajo en su campamento, que aparecían junto al jugador al despertar, o que perdían la carrera tras cargar — [changelog](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/changelog)

### Inferences
- Con 5 decisiones/min y ~776 squads, una rotación completa rondaría 2,6 h reales (cálculo propio, ignorando el reparto entre nivel actual y resto y las causas reactivas): la «viveza» viene de priorizar eventos, no de que todos decidan a menudo.
- Ideas genéricas aprovechables: decisiones con motivo, cupos para evitar cascadas, noticias derivadas de hechos, los protagonistas de historia nunca se redirigen. La «memoria» de squad es sobre todo temporizadores; no hay memoria episódica persistente por individuo.

### Gaps
- No leí la sección de despacho completa ni medí rendimiento; no hay benchmarks independientes.
- Fecha exacta de la 1.0.0 no encontrada (la etiqueta más antigua es del 18-03-2026).

## 5. «Evolve»

### Takeaway
**No pude confirmar** ningún mod, modpack o función llamada «Evolve», «Evolved» o «A-Life Evolved», con búsquedas centradas en Anomaly/GAMMA y una adicional sobre S.T.A.L.K.E.R. 2, Call of Pripyat y Call of Chernobyl.

### Cited Findings
- Búsquedas web de «Evolve»/«A-Life Evolved»/«Evolution» + Anomaly sólo devolvieron mods de A-Life con otros nombres (AlifePlus, AlifeBalance, AlifeGuard) — [AlifePlus](https://www.moddb.com/mods/stalker-anomaly/addons/alifeplus-v1-0-01), [AlifeBalance](https://www.moddb.com/mods/stalker-anomaly/addons/alifebalance), [AlifeGuard](https://www.moddb.com/mods/stalker-anomaly/addons/alifeguard-1001)
- Ningún addon de GAMMA relevante contiene «evol» (la única coincidencia del filtro fue un arma, «…Shotgun Revolver») — [modpack_addons](https://github.com/Grokitach/Stalker_GAMMA/tree/91ad3917ee9d13ddc43e734fc85c4c895206ad21/G.A.M.M.A/modpack_addons)
- Una búsqueda adicional («Evolve»/«Evolved A-Life» en S.T.A.L.K.E.R. 2, Call of Pripyat, Call of Chernobyl, ModDB) sólo devolvió mods con otros nombres ([Real A-Life](https://www.nexusmods.com/stalker2heartofchornobyl/mods/2775), [A-Life Extended](https://www.nexusmods.com/stalker2heartofchornobyl/mods/273), [A-Life Uh.. Found A Way](https://www.nexusmods.com/stalker2heartofchornobyl/mods/1122)); su cobertura de CoP/CoC fue escasa.
- Una búsqueda de «evol…» en la documentación y textos ingleses de AlifePlus no dio resultados — [repo](https://github.com/damiansirbu-stalker/AlifePlus)
- Candidato sólo **conceptual**: el sistema *Alpha* de AlifePlus (un mutante que mata y sobrevive sube 10 niveles, con más daño y resistencia) es lo más parecido a «criaturas que evolucionan» — [manifesto.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/manifesto.md)

### Inferences
- Si quien pregunta oyó «Evolve» junto a A-Life, lo más plausible es AlifePlus (o su sistema Alpha) o un nombre mal recordado; es una conjetura, no un hallazgo.

### Gaps
- No revisé Discord ni Reddit ni la escena rusa; CoP/CoC/SoC quedan poco cubiertos. Conviene preguntar al usuario dónde vio el nombre.

## 6. S.T.A.L.K.E.R. 2: «A-Life 2.0»

### Takeaway
Se prometió una Zona viva; en noviembre de 2024 salió prácticamente sin simulación offline y con spawns cercanos. Los parches 1.1-2.1.5 restauraron progresivamente el offline, alejaron spawns y añadieron puntos de interés, y en diciembre de 2026 los parches siguen corrigiendo sobrepoblación y apariciones visibles.

### Cited Findings

**Promesa y lanzamiento**
- Antes del lanzamiento, GSC describía que la vida en la Zona ocurre tanto delante del jugador como fuera de su campo de visión — [itc.ua, 22-10-2024](https://itc.ua/en/news/s-t-a-l-k-e-r-2-developers-talk-about-a-life-2-0-life-simulation-system-and-mod-support)
- Tras el lanzamiento, GSC reconoció que A-Life 2.0 estaba en el juego pero no funcionaba bien, que hubo que reducir el área de spawn alrededor del jugador por optimización, y que la mención se retiró de la ficha de Steam — [Windows Central](https://www.windowscentral.com/gaming/stalker-2-devs-explain-why-a-life-is-broken-pledge-to-patch-it), [PC Gamer](https://www.pcgamer.com/games/fps/stalker-2-devs-reassure-players-yes-a-life-2-0-is-in-the-game-no-its-not-working-right-and-yes-fixes-are-on-the-way/), [GameSpot](https://www.gamespot.com/articles/stalker-2-developer-explains-why-a-life-2-0-was-pulled-from-the-games-description/1100-6528216/)

**Parches (notas oficiales de GSC en Steam)**
- **1.1 (19-12-2024)**: *"Fixed the issue with spawning NPCs behind the player's back"*; *"Greatly extended the distance at which A-Life NPCs are visible"*; *"Fixed the aggressive optimization issue that prevented A-Life NPCs to exist in Offline"*; *"In Offline mode, A-Life will continue to advance towards their goals over time"*; navegación offline por *"GameGraph (global AI navigation map)"*; NPCs atascados en la transición; más motivación para expandir territorio — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1786409468869143)
- **1.2 (13-02-2025)**: saqueo de cadáveres y curación entre NPCs; militares que aparecían sin fin junto a la aldea de novatos; spawns de cadáveres/NPC a la vista; acceso indebido a zonas de quest — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1791580425968833)
- **1.3 (18-03-2025)**: *"Made A-life encounters a bit more rare on average"*; NPCs de alto rango en la aldea inicial — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1794102528243740)
- **1.4 (15-05-2025)**: NPC que no se movía tras pasar a offline; rutas offline que entraban en zonas restringidas — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1799817379462711)
- **1.5 (25-06-2025)**: sin respawn delante del jugador; las guaridas limpiadas no se rellenan al momento; *"A-Life Director will no longer respawn characters at the edge of visualization. Instead, respawn moved further away from the player, while maintaining the Zone's population"*; más descansos e interacciones — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1803527891471996)
- **1.5.1 / 1.5.3 (07 y 08-2025)**: NPC que no se refugiaban offline durante emisiones; A-Life en hubs y zonas de quest; spawns en el aire, en radiación; chupasangres en grupos grandes — [1.5.1](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1803527891934441), [1.5.3](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1808061939463661)
- **2.0 (20-08-2026)**: *"the Zone isn't one constant gunfight. It's a lonely place where life carries on by its own rules"*; arreglos de sobrepoblación y guaridas que generaban masas — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1841579228665458). Prensa: más puntos de interés disputables y saqueo más frecuente — [digitalcitizen](https://www.digitalcitizen.life/s-t-a-l-k-e-r-2-update-2-0-adds-new-weapons-custom-difficulty-and-major-a-life-improvements/)
- **2.0.5 (10-09-2026)**: tasas de spawn anómalas, zombis apareciendo a la vista — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1843481262693223)
- **2.1 «Zone Lookout» (26-10-2026)**: *"Added option to increase A-Life NPC visualisation distance"*; NPC/cadáveres atascados en el aire al spawnear fuera de vista; cadáveres que cambiaban de sitio al cargar; más excesos de spawn — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1847286114044680)
- **2.1.5 (21-12-2026)**: opciones de modding para marcadores, incluida `HideWhenTargetOffline` — [notas](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1852363463748036)

**Arquitectura según mods (valores reportados por modders, leídos sólo vía resultados de búsqueda; Nexus rechazó la descarga)**
- Archivos tocados: `CoreVariables.cfg`, `ALifeDirectorScenarioPrototypes.cfg`, `AIGlobals.cfg` en `Stalker2/Content/GameLite/GameData/` — [mod 185](https://www.nexusmods.com/stalker2heartofchornobyl/mods/185?tab=description), [mod 273](https://www.nexusmods.com/stalker2heartofchornobyl/mods/273?tab=description)
- `ALifeGridVisionRadius` por defecto 8500 según un mod que lo sube a 17000 — [mod 558](https://www.nexusmods.com/stalker2heartofchornobyl/mods/558)
- `MaxAgentsCount`: un mod da 40 como valor por defecto — [mod 185](https://www.nexusmods.com/stalker2heartofchornobyl/mods/185?tab=description); otro habla de haber subido de 1000 a 2200 en su propio núcleo — [Real A-Life](https://www.nexusmods.com/stalker2heartofchornobyl/mods/2775). Cifras inconsistentes, posiblemente de parámetros o versiones distintas.
- v1.1 vanilla, según un mod: spawn a ~60-80 m y despawn a ~100-120 m — [A-Life Extended](https://www.nexusmods.com/stalker2heartofchornobyl/mods/273). «Real A-Life» configura ~900 m de spawn y ≥500 m de despawn (valores del mod) — [mod 2775](https://www.nexusmods.com/stalker2heartofchornobyl/mods/2775)

### Inferences
- Hay al menos dos capas: un **Director** que gestiona población/encuentros y una simulación de agentes con modo offline sobre un game graph (herencia directa de X-Ray). Si el Director rellena en el borde de una burbuja pequeña, el jugador percibe generación procedural, no vida.
- Retroadaptar persistencia sobre presupuestos de Unreal (streaming, coste por agente) parece haber sido el cuello de botella; el radio visible sólo pasó a ser opcional y ampliable dos años después.

### Gaps
- GSC no publica radios, presupuestos ni población. No encontré análisis técnico fiable a nivel de assets ni charla (GDC u otra) sobre A-Life 2.0. No consulté material de AI and Games. «8500» probablemente sean cm (85 m), sin confirmar.

## 7. Lecciones y blueprint para un sistema mejor

### Takeaway
Lo que da sensación de vida son **individuos persistentes, decisiones con causa y huellas descubribles**; lo que la destruye es el spawn visible, el vacío o la sobrepoblación, la resolución offline arbitraria y los radios demasiado pequeños.

### Cited Findings

**Qué hace que parezca real**
- Poder seguir a un NPC: Iassenev cuenta que siguió a un stalker entre niveles mientras buscaba artefactos, volvía al comerciante y aceptaba otra tarea — [citado en manifesto.md](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/manifesto.md)
- Noticias sólo si hubo testigo — [Game Developer](https://www.gamedeveloper.com/game-platforms/interview-inside-the-ai-of-i-s-t-a-l-k-e-r-i-)
- Reencontrar NPCs vistos antes (objetivo declarado del parche 1.1 de S2) — [notas 1.1](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1786409468869143)
- Silencio y ritmo: *"the Zone isn't one constant gunfight"* — [notas 2.0](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1841579228665458)

**Modos de fallo observados**

| Fallo | Dónde / versión | Contramedida propuesta (inferencia) |
|---|---|---|
| Spawn a la vista o en el borde de la burbuja | S2 1.0-2.1 ([1.5](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1803527891471996)) | Reponer en fuentes lejanas y que **caminen**; comprobar línea de visión además de distancia |
| Zona vacía / offline apagado | S2 lanzamiento ([1.1](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1786409468869143)) | El offline es requisito, no optimización opcional; métrica de encuentros/hora |
| Sobrepoblación y spawns sin fin | S2 1.2-2.1 | Tope global y regional aplicado en el **spawner**, no sólo en la elección de destino (cf. `try_respawn` de Anomaly) |
| NPC atascados en la transición; flotando; cadáveres movidos | S2 [1.1](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1786409468869143), [2.1](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1847286114044680) | Máquina de estados explícita para el cambio de LOD; posición canónica en el grafo grueso |
| Zonas de quest invadidas | S2 1.2-1.5.3 | Restrictores respetados también por el pathfinding offline |
| Eliminación automática del squad común frente a uno especial | Anomaly [`sim_offline_combat`](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_offline_combat.script) (la protección de especiales está desactivada en Warfare: `EXCLUDE_STORY_ID_WARFARE = false`) | Protegidos y comunes se resuelven con las mismas reglas de retirada o heridas; nadie se borra |
| Bola de nieve offline | [Combate por suma de rangos](https://github.com/Tosox/STALKER-Anomaly-gamedata/blob/6187cf7131134ca196feb3e1ecde7cded17ffb0b/gamedata/scripts/sim_offline_combat.script) (inferencia) | Rendimientos decrecientes, retirada, bajas parciales, cansancio |
| Límite de IDs (65k) | X-Ray ([AlifeGuard](https://www.moddb.com/mods/stalker-anomaly/addons/alifeguard-1001)) | IDs de 32/64 bits con generación; recolección de entidades irrelevantes |
| Estado perdido o revertido al cargar | [AlifePlus](https://github.com/damiansirbu-stalker/AlifePlus/blob/a2fbc3f47599bbc1a62c214d65936193e714079a/doc/architecture.md) | Todo estado que influya en decisiones se serializa |

### Inferences (blueprint propuesto, diseño propio)
1. **Mundo en tres capas**: navegación fina; grafo de regiones (vértices con posición, etiquetas de terreno y coste); tabla celda→vértice precalculada y versionada con hash. Los sitios («smart terrains») son datos: capacidad, roles/trabajos con prioridad y precondiciones, facción, recursos, reglas de reposición.
2. **Entidades canónicas** separadas de su representación: `Persona {id estable, rasgos, necesidades, equipo, relaciones, memoria de N hechos}` y `Grupo {miembros, líder, objetivo, motivo, región}`.
3. **LOD en 3 niveles** con histéresis (actual: cuerpo completo; cercano: movimiento y combate simplificados; lejano: eventos sobre el grafo). Radio de materialización mayor que el alcance de visión/disparo (con miras) y decidido también por visibilidad.
4. **Planificador** con presupuesto doble (conteo y microsegundos), colas por prioridad (eventos > cercanos > resto), integración por Δt y garantía de antigüedad máxima. Medir unidades y parámetros (evitar el caso `update_monster_factor`).
5. **Decisión por utilidad** con coste de **ruta** y decaimiento real, necesidades individuales, afinidad de facción, peligro recordado y ruido; guardar el «motivo» para depurar y para generar noticias. Reservas de plazas para evitar que todos vayan al mismo sitio.
6. **Reacciones causa→consecuencia** con cupos por categoría, por causante y por región, enfriamientos y caducidad de órdenes; las reacciones interrumpen planes rutinarios, nunca tareas de historia.
7. **Resolución offline estocástica** con fuerza, terreno, munición, heridas y moral; resultados que dejan huellas persistentes (cuerpos, botín, casquillos, campamentos vacíos) con TTL.
8. **Información**: hechos con testigos, propagación por contacto/comerciante/radio, pérdida si muere el testigo, distorsión opcional (rumores).
9. **Población**: cuotas por región y facción, natalidad/reclutamiento desde bordes y bases, corrección de deriva lenta y telemetría (población por región en el tiempo); simulaciones aceleradas en CI para detectar extinciones o monopolios.
10. **Herramientas**: overlay del grafo, inspector por entidad, registro de «por qué» y reproducción determinista (Iassenev: *"each component should have its debug draw/mode/screen"* — [entrevista](https://blog.jilecek.cz/blog/2022/04/13/a-life-emergent-ai-and-s-t-a-l-k-e-r-an-interview/)).

### Gaps
- El encargo cita la muerte masiva de NPCs de historia: no encontré evidencia documentada de ese fallo.
- No hay estudios de usuarios que midan qué propiedades generan sensación de vida; la lista anterior se basa en declaraciones de desarrolladores, notas de parches y diseño de mods.
- No hay cifras comparables de población total ni presupuestos de CPU por juego; habrá que medirlas con un prototipo propio.
