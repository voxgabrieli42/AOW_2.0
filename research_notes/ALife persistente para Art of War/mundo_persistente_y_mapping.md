# Mundos de juego persistentes "siempre vivos" y capa de representación del mundo (estado a diciembre de 2026)

Convenciones: cada hallazgo lleva fecha de la fuente; `s.f.` = página sin fecha, consultada el 2026-12-30. `[resumen de búsqueda]` = dato tomado del extracto del buscador, sin abrir la página. `[repo]` = archivo local del repositorio, leído el 2026-12-30. Lo que aparece en *Inferences* es análisis propio, no está medido ni citado.

## 1. ¿Always-on, catch-up o híbrido? Cómo lo hacen los juegos publicados

### Takeaway
Para un VM modesto conviene un híbrido: la capa estratégica corre continuamente (es barata), los individuos se materializan y actualizan de forma analítica o perezosa, y el detalle local solo existe cuando alguien mira. El fracaso mejor documentado (UO) vino de una economía cerrada, boom-bust sin pruebas largas y el coste de búsquedas y pathfinding; que el coste de infraestructura distribuida hundiera proyectos SpatialOS solo tiene indicios débiles.

### Cited Findings

**Ultima Online (ecología de recursos)**
- (2006-06-03) Los recursos eran "just a label". Los objetos los producían, comían, usaban como refugio o deseaban; las criaturas priorizaban comida, luego refugio y luego deseos. — [Koster, UO's resource system p.1](https://raphkoster.com/?p=517)
- (2006, comentario de Koster en esa página) La primera versión no sobrevivió al alpha; la que falló fue la segunda (beta), con comportamientos "incredibly slow". No hubo tercera. — [Koster p.1](https://raphkoster.com/?p=517)
- (2006-06-05) "On the closed loops, I have come to believe they were basically a mistake"; los recursos renovables no pueden estar en un circuito cerrado por el acaparamiento; "A lot of Alife sims end up in boom-bust, and that's not interesting to users"; hay que resolver el CPU de pathfinding y búsquedas para que el sistema sea viable. — [Koster p.3](https://raphkoster.com/?p=520)
- (2006-06-06, comentario de Koster) "We could have avoided some of the boom-bust and closed loop problems if we had simply been able to do test runs." — [Koster p.3](https://raphkoster.com/?p=520)
- (actualizado 2024-08-28) La IA se desactivó por el coste de "radial searches followed by pathfinding"; el colapso económico fue otra cosa: economía cerrada con un fondo fijo, los jugadores acapararon lana y ya no se podían generar ovejas. Koster rechaza el relato de que "los jugadores mataron todo". — [Koster, Did players destroy the UO ecology?](https://www.raphkoster.com/?p=46439)

**EVE Online**
- (2011-04-22) Time Dilation ralentiza el tiempo de juego para que el servidor sobrecargado pueda seguir; el post no fija un mínimo definitivo. — [CCP, Introducing TiDi](https://www.eveonline.com/news/view/introducing-time-dilation-tidi)
- (2025, dev post sobre SKINR) La física se simula a 1 Hz (tick de un segundo), lo que reduce las actualizaciones a los clientes. [resumen de búsqueda] — [Server Deep Dive – The Power of Pretty](https://www.eveonline.com/news/view/paint-your-ship-red-and-make-it-faster?origin=launcher)
- (2017) Con Lifeblood, los piratas NPC colocan sus propias bases (FOB) en el mapa; (expansión Havoc) pasan a formar parte de las Insurgencies por fases alrededor de un sistema hub. [resumen] — [foro oficial Lifeblood](https://forums.eveonline.com/t/lifeblood-pirate-forward-operating-bases-guristas-blood-raiders/29816), [Havoc: Expansion Notes](https://concord-killmail.eveonline.com/news/view/havoc-expansion-notes)

**Star Citizen (Quantum / Quanta / StarSim)**
- *Prometido* (presentación CitizenCon 2949, 2019): simulador de universo; cada "quanta" es un punto de datos que solo se renderiza cerca de un jugador; eligen trabajos (minería, seguridad, piratería) y las acciones de los jugadores retroalimentan. [resumen] — [AltChar](https://www.altchar.com/game-news/star-citizen-quanta-npcs-more-interesting-than-players-a7ZbD5Y39fmi)
- *Prometido* (s.f.) Se citan pruebas con hasta dos millones de quanta y un reparto 9:1 NPC/jugador; circulan en foros de comunidad. La fuente exacta de la cifra de dos millones **no está confirmada** (la entrevista de Wccftech con Zurovec de 2017-11-04 no la contiene). [resumen de búsqueda] — [hilo sobre el 9:1](https://robertsspaceindustries.com/spectrum/community/SC/forum/50259/thread/quantum-and-quanta-is-the-9-to-1-npc-vs-player-rat)
- *Entregado / estado* (wiki; columna de roadmap 1.0 fechada abril 2026; plan presentado en CitizenCon 2024): "StarSim is the successor to (or new name for) Quantum"; cubriría generación de NPC, economía, contratos, interdicción y eventos dinámicos. Sigue listado como plan para 1.0. — [Star Citizen Wiki, Release 1.0](https://starcitizen.tools/Update:Star_Citizen_Release_1.0)
- (hilo de comunidad, ~mediados de 2025) CIG habría pausado Quanta para construir antes los sistemas de juego a los que engancharlo. Rumor de foro, no comunicado oficial. [resumen] — [Spectrum, Quanta & Economy](https://robertsspaceindustries.com/spectrum/community/SC/forum/3/thread/qunta-amp-economy)
- (2025-08) El equipo de economía avanzaba en una nueva iteración con datos recogidos. [resumen] — [Monthly Report August 2025](https://starcitizen.tools/Comm-Link:Star_Citizen_Monthly_Report_-_August_2025)

**Dwarf Fortress**
- (wiki, s.f.) Desde v0.40.01 el mundo sigue evolucionando fuera de pantalla después de la generación ("world activation"): al empezar partida avanzan dos semanas y luego el mundo avanza al ritmo del juego; criaturas y ejércitos se mueven por el mapa mundial; en modo fortaleza llegan informes políticos. [resumen; el fetch devolvió 429] — [DF Wiki, World activities](https://dwarffortresswiki.org/index.php/World_activities)

**S.T.A.L.K.E.R. (A-Life online/offline)**
- (2017-08-16) Dos planos, online (dentro de un radio del jugador, ~150 m en vanilla) y offline (todo lo demás); Iassenev llama "detailed graph" al grafo de fondo. Fuente secundaria. — [Game Developer, A-Life](https://www.gamedeveloper.com/design/a-life-an-insight-into-ambitious-ai)
- (entrevista 2008) Los personajes offline siguen trazando rutas sobre el grafo de navegación global, sin animación, sonido ni pathfinding detallado. [resumen] — [Gamasutra, Inside the AI of S.T.A.L.K.E.R.](https://www.gamedeveloper.com/game-platforms/interview-inside-the-ai-of-i-s-t-a-l-k-e-r-i-)
- (código OpenXRay, rama dev, s.f.) El planificador offline procesa por lotes con presupuesto: parámetros `objects_per_update`, `process_time`, `schedule_min/max`, `update_monster_factor`. — [alife_update_manager.cpp](https://raw.githubusercontent.com/OpenXRay/xray-16/dev/src/xrGame/alife_update_manager.cpp)

**Otros mundos persistentes**
- Minecraft (wiki, s.f.): 20 ticks/s; se simulan los chunks dentro de la distancia de simulación; random ticks = 3 por subchunk de 16³ (Java). — [Minecraft Wiki, Tick](https://minecraft.wiki/w/Tick)
- Animal Crossing NH (s.f.): reloj real; malas hierbas acumuladas (penalizan por encima de 100), nabos que se pudren con saltos de reloj, vecinos que ya no se van sin permiso del jugador, noticias futuras borradas al retroceder. — [Nookipedia, Time travel](https://nookipedia.com/wiki/Time_travel)
- Foxhole (2025-01): guerras persistentes de semanas; récord "Charlie 9" de ~70-71 días (las fuentes difieren en un día) y >9 M de bajas; el estudio bajó los puntos de victoria para cerrarla. [resumen] — [PCGamesN](https://www.pcgamesn.com/foxhole/longest-deadliest-war), [GamesRadar](https://www.gamesradar.com/games/mmo/a-battle-in-this-ww2-mmo-went-on-for-over-2-months-and-killed-9-million-players-so-devs-stepped-in-to-end-it-early-only-for-one-last-hurrah-to-win-it-anyway)
- Eco (2015-09-07): "Each organism (plant or animal) is simulated individually, running continuously"; menciona catástrofes como sequías, subida del mar o meteoritos (sin plazo en este artículo). — [Wccftech, entrevista a los creadores](https://wccftech.com/chatting-creators-eco-global-survival-edition/amp/)
- Eco (s.f.): especies pueden extinguirse por sobreexplotación y el mundo está amenazado por un meteorito. — [Wikipedia, Eco](https://en.wikipedia.org/wiki/Eco_(2018_video_game))

**SEED (Klang), el comparable vivo más cercano** — nota: no es un proyecto fracasado; la premisa de tratarlo como tal está desactualizada.
- Early access desde 2026-07-21, mundo único compartido y persistente; los "Seedlings" (personajes de jugadores) viven, trabajan y mueren con el jugador desconectado; motor Unity. — [Wikipedia, Seed](https://en.wikipedia.org/wiki/Seed_(upcoming_video_game)) (página marcada como desactualizada)
- (2026-08-05, entrevista de 80 Level relatada por un agregador) Klang usa un modelo derivado de la familia Gemma con inferencia en hardware propio; cada Seedling construye un grafo de conocimiento subjetivo a partir de sus experiencias; una "social battery" limita la presión de interacción. No hay cifras de latencia, coste ni consistencia a largo plazo. Fuente secundaria. — [LetsDataScience](https://letsdatascience.com/news/klang-builds-seed-with-persistent-ai-npcs-a9596ff7)
- La comunicación oficial dice que no hay Seedlings NPC (cada uno pertenece a un jugador real). No es necesariamente contradictorio con lo anterior (IA que conduce personajes de jugador ausentes), pero conviene verificarlo. [resumen de búsqueda] — [seed.game](https://seed.game/r/7RTT9ZKS)
- Albion (2016): un solo mundo en ~600 clusters de ~1 km²; sin game loop ni `Update()` por objeto: cada cluster es un hilo que procesa eventos en orden (input, timers, resultados de BD y pathfinding); los mobs crean timers recurrentes; pathfinding e IO en hilos aparte; ~500 mobs/cluster; Cassandra para juego y Postgres para cuentas/mercado. — [Salz, Software Architecture of an MMO (PDF)](https://davidsalz.de/wp-content/uploads/2016/06/Albion-Online-Quo-Vadis-2016-talk.pdf)
- Space Station 13 (docs de fork, s.f.): un "master controller" ejecuta subsistemas con intervalo `wait`, presupuesto de tick y pausa/reanudación (`MC_TICK_CHECK`). [resumen] — [Paradise codedocs, subsystem](https://codedocs.paradisestation.org/datum/controller/subsystem.html)

**Proyectos fallidos**
- Worlds Adrift (2019-05-29): Bossa lo cierra porque no creció lo esperado; primer juego sobre SpatialOS. El artículo no menciona costes. — [Game Informer](https://gameinformer.com/2019/05/29/bossa-studios-to-close-worlds-adrift)
- (2019) En comentarios de comunidad se atribuye a Bossa que el coste de hosting no era compatible con la población y que el juego no podía alojarse fuera de la infraestructura de SpatialOS. Atribución débil. [resumen] — [Steam, Worlds Adrift](https://steamcommunity.com/app/322780/discussions/0/1644290458825499424)
- Chronicles of Elyria (2026): desarrollo 2016-2026; ~1,3 M$ en Kickstarter + 7,7 M$ en web; cierre de Soulbound anunciado en octubre de 2026. [resumen] — [Wikipedia](https://en.wikipedia.org/wiki/Chronicles_of_Elyria)

### Inferences
Comparativa:

| Modelo | A favor | En contra |
|---|---|---|
| Always-on a resolución fija | Causalidad simple; "qué pasó" es real; determinismo trivial | CPU constante; hay que recuperar tras caídas; cambios de reglas afectan historia en vivo |
| Catch-up perezoso/analítico | CPU ≈ 0 sin jugadores | Las interacciones (guerras, comercio, escasez) no tienen forma cerrada; riesgo de resultados dependientes del orden en que se observa; picos al volver |
| Híbrido (recomendado) | Coste acotado; historia causal; detalle donde importa | Hay que definir transiciones materializar/desmaterializar sin crear ni destruir población o bienes |

- Minecraft no parece recuperar el tiempo en chunks descargados (inferencia: la página citada no lo describe): es el modelo "congelar", el opuesto a lo que se busca.
- **Recomendación**: (1) capa estratégica (naciones, ejércitos, caravanas, economía) always-on y autoritativa; (2) individuos con estado compacto y "próximo evento" (simulación de eventos discretos), con rutina calculada analíticamente entre eventos (posición = f(horario, ruta, t)); (3) agente detallado solo cerca de observadores, a cargo del adaptador del motor. Tras una caída, el mismo bucle hace catch-up con un máximo por iteración.
- Lo que solo depende del tiempo (crecimiento, hambre, construcción, viaje) puede ser de forma cerrada; lo que depende de interacciones debe ser un evento en la cola.
- **Regla de determinismo**: observar no puede alterar el resultado. Si la escena detallada produce consecuencias (un combate), entran a la simulación como comandos registrados. Para materialización perezosa, usar azar derivado por clave `(seed, entidadId, día, propósito)` en vez del stream global, así el orden de visita no importa.
- Los riesgos documentados en UO (circuito cerrado, boom-bust, búsquedas radiales) se mitigan con grifos y sumideros explícitos, consultas sobre índices por región en lugar de búsquedas radiales, y corridas largas headless antes de publicar.
- Estado actual del proyecto [repo]: un día estratégico cuesta ~1 ms (mediana 0,9-1,5; p95 < 2,6 ms; peor de 600 días 37 ms; 1 núcleo, mundos de 1.500-1.800 días), con 120 sitios y 6 naciones por defecto (`docs/MEITOU.md`); el servidor Node corre 6 días/s en un `setInterval` de 250 ms (`strategic-server/src/server.js`, `src/ArtOfWar.Core/Hosting/HostSettings.cs`). A 6 días/s son 518.400 días estratégicos por día real ≈ 520 s de CPU/día ≈ 0,6 % de un núcleo. Ese 0,6 % **supone el núcleo C# en Release**: el coste de Node y el de mundos más viejos o grandes no está medido. Con ese supuesto, la capa estratégica no necesita catch-up perezoso.

### Gaps
- No hallé fuentes fiables sobre la ecología o el reloj de Wurm Online, el comportamiento de Eco con el servidor vacío, ni la simulación de Dual Universe.
- No hallé postmortem técnico de SEED, Worlds Adrift o Chronicles of Elyria con cifras de coste de simulación.
- El estado oficial de Quantum/StarSim en 2026 (CitizenCon 2026, roadmap 2027) no se pudo confirmar.
- No hallé cifras de "Abyssal/living NPC fleets" de EVE.
- No hallé una descripción primaria de cómo los idle games derivan formas cerradas; solo práctica común de topar el tiempo offline (p. ej. 24 h) y usar reloj de servidor — [ejemplo en Roblox DevForum](https://devforum.roblox.com/t/how-do-steal-a-games-calculate-offline-cash/3854950) (s.f.), [bugnet](https://bugnet.io/blog/how-to-fix-idle-game-offline-progress-wrong) (s.f.) [resumen].

## 2. Tiempo real ↔ tiempo del mundo: calendario y "qué pasó mientras no estabas"

### Takeaway
No hay un ratio estándar: los ejemplos van de 1:1 (Animal Crossing) a ~72-86:1 (Minecraft, RimWorld). Conviene separar el reloj de rutinas del reloj estratégico y presentar la ausencia como crónica filtrada más huellas visibles.

### Cited Findings
- Minecraft (s.f.): un día = 24.000 ticks = 20 min reales (72:1). — [Minecraft Wiki](https://minecraft.wiki/w/Tick)
- RimWorld (s.f.): 60.000 ticks/día, 60 ticks/s, 2.500 ticks/hora ≈ 16,67 min por día (86:1); la wiki también registra valores antiguos distintos. [resumen] — [RimWorld Wiki, Time](https://rimworldwiki.com/wiki/Time)
- Mod Time Control de RimWorld (s.f.): al alargar el día, movimiento, combate y decisiones van a la misma velocidad, mientras trabajo y eventos escalan con el día salvo opción. [resumen] — [Steam Workshop/catálogo](https://catalogue.smods.ru/archives/59607)
- Animal Crossing NH (s.f.): sincronizado 1:1 con el reloj de la consola; existe un "Island Newspaper" fechado. — [Nookipedia](https://nookipedia.com/wiki/Time_travel)
- Dwarf Fortress (s.f.): el jugador se entera del exterior mediante informes políticos. [resumen] — [DF Wiki](https://dwarffortresswiki.org/index.php/World_activities)
- EVE (2011-04-22): bajo carga, se dilata el tiempo de juego en lugar de descartar trabajo. — [CCP](https://www.eveonline.com/news/view/introducing-time-dilation-tidi)
- [repo, `docs/MEITOU.md`] En el mod, 1 día estratégico por hora de juego (≈109 s reales por día estratégico); las noticias salen como máximo 3 por frame y al cargar no se anuncia el pasado. El servidor Node ya mantiene una crónica por facción (`server.js`).

### Inferences
- A 6 días/s no puede haber rutinas diarias creíbles (un "día" dura 167 ms). Se necesitan dos escalas: **calendario del mundo** (día de 2-4 h reales, 6-12 días de mundo por día real) para rutinas, viajes y economía diaria; y la velocidad estratégica como parámetro independiente expresado en días de ese calendario, con temporadas como unidad política. Cambiar la escala exige rebalancear `sim.js` y sus goldens.
- Con día de 2 h, una hora de mundo = 5 min reales: un viaje de 8 h de mundo = 40 min reales, visible para un jugador en una sesión. Con día de 20 min las rutinas se ven completas pero un NPC apenas puede caminar lejos; la solución usual es que la distancia estratégica use su propia tabla de velocidades, no la locomoción del motor.
- Con días de horas, evitar que un jugador que entra siempre a la misma hora vea siempre la misma fase: elegir un día que no divida 24 h (p. ej. 2 h 20 min).
- "Mientras no estabas": (a) eventos con importancia 0-3, sujeto, lugar y causas (`causedBy`); (b) resumen por relevancia para *ese* jugador (sus lugares, personas, rutas) con un máximo de ~5 titulares y detalle navegable; (c) huellas físicas derivadas del estado: ruinas, tumbas, campamentos, precios, refugiados; (d) rumores que viajan por el grafo con retardo.

### Gaps
- No hallé estudios ni charlas que comparen ratios de compresión con la experiencia del jugador, ni datos de CK3 o Kenshi sobre duración de día.

## 3. Ingeniería de escala: presupuesto de tick, eventos, particionado, determinismo y ECS

### Takeaway
Según estimación propia, por medir: para decenas de miles de NPC no haría falta paralelismo; un hilo determinista con cola de eventos y presupuesto por lote sobra, si no se hacen búsquedas globales. El ECS importa poco para el coste de decisión; las trampas reales son el determinismo numérico y el orden de iteración.

### Cited Findings

**Planificación**
- Albion (2016): lógica de cada zona en un solo hilo, dirigida por eventos, IO y pathfinding en workers. — [Salz](https://davidsalz.de/wp-content/uploads/2016/06/Albion-Online-Quo-Vadis-2016-talk.pdf)
- OpenXRay: presupuesto de objetos y tiempo por actualización offline. — [código](https://raw.githubusercontent.com/OpenXRay/xray-16/dev/src/xrGame/alife_update_manager.cpp)
- SS13: subsistemas con presupuesto y reanudación. [resumen] — [docs](https://codedocs.paradisestation.org/datum/controller/subsystem.html)

**Benchmarks ECS** — [friflo/ECS.CSharp.Benchmark-common-use-cases](https://github.com/friflo/ECS.CSharp.Benchmark-common-use-cases). Corrida 2024-08-08; Mac Mini M2 (8 núcleos), .NET 8.0.0 Arm64; Arch 1.2.8, Friflo 3.0.0-preview.10, Flecs.NET 4.0.0, DefaultEcs 0.18.0-beta01. **El autor del benchmark es el autor de Friflo.**

| Prueba | Arch | Friflo | Flecs.NET | DefaultEcs |
|---|---|---|---|---|
| Query 100k entidades, 1 componente | 211 µs | 48,6 µs | 49,9 µs | 45,9 µs |
| Query 100k, 5 componentes | 229 µs | 48,1 µs | 77,8 µs | 318 µs |
| Add/remove 1 comp., 100 entidades | 8,4 µs (12.000 B) | 5,8 µs | 3,8 µs | 1,4 µs |
| Crear 100 entidades, 3 comp. | 6,4 µs | 3,9 µs | 17,4 µs | 7,6 µs |

**Mantenimiento (API de GitHub, consultada 2026-12-30)**
- Arch v3.2.0, 2026-12-04 (mucho más nuevo que lo medido arriba) — [releases](https://github.com/genaray/Arch/releases)
- Friflo engine-v3.6.0, 2026-03-23 — [releases](https://github.com/friflo/Friflo.Engine.ECS/releases)
- Flecs.NET v4.0.3, 2024-11-23; último push 2025-05-25, mientras Flecs (C) publicó v4.2.0 el 2026-11-04 — [Flecs.NET](https://github.com/BeanCheeseBurrito/Flecs.NET/releases), [flecs](https://github.com/SanderMertens/flecs/releases)
- DefaultEcs 0.17.2, 2022-02-20; último push 2024-03-01 — [releases](https://github.com/Doraku/DefaultEcs/releases)
- Unity Entities 1.3 (referencia): chunks de 16 KiB, un array por componente; capacidad según el arquetipo. — [Unity docs](https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/concepts-archetypes.html)

**Determinismo**
- .NET (2026-10-16): `Math.Sin` "calls into the underlying C runtime, and the exact result ... may differ between different operating systems or architectures". — [Math.Sin](https://learn.microsoft.com/en-us/dotnet/api/system.math.sin?view=net-11.0)
- .NET (2026-07-01): misma semilla da la misma serie, pero la doc advierte que un ejemplo puede producir secuencias distintas en versiones distintas de .NET. — [System.Random](https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-random)
- ECMAScript (archivo, s.f.): la precisión de `Math.sin` y afines depende de la implementación; fdlibm se recomienda, no se exige. [resumen] — [es-discuss](https://esdiscuss.org/topic/es6-accuracy-of-special-functions)
- [repo, `README.md`] El port ya usa mulberry32 propio, `hypot/round/toFixed/pow` con algoritmos de V8 (`Math.Pow` de .NET difiere en el último bit en 1.567 de 21.730 casos), colecciones con orden de inserción y sort estable; 4 mundos de 1.200-1.500 días verificados con hash del estado completo cada día.

### Inferences
- **Aritmética de agentes (supuestos, no medidas)**: 50.000 NPC, 1 decisión por hora de mundo, día de 2 h ⇒ 50.000/300 s ≈ 167 decisiones/s. A 20 µs por decisión = 3,3 ms de CPU/s ≈ 0,3 % de un núcleo. Incluso a 200 µs es ~3 %. En cambio, tocar los 50.000 a 4 Hz = 200.000 updates/s y solo compensa si cada uno cuesta < 1-2 µs.
- **Memoria**: 50.000 × 512 B ≈ 26 MB; × 4 KiB (con nombre, relaciones, inventario como objetos) ≈ 200 MB. Ambos caben de sobra; medir el heap real y vigilar pausas de GC (structs/arrays, no un grafo de objetos).
- El benchmark mide iteración y cambios estructurales, **no** el coste de decidir de un NPC ni consultas relacionales; no usarlo para estimar capacidad.
- **ECS**: no hace falta para la capa estratégica ya portada (rompería paridad). Para la capa de individuos, arrays SoA propios ordenados por id dan control total del orden; si se quiere librería, Friflo o Arch detrás de una interfaz interna, fijando versión y sin depender del orden de iteración de queries tras cambios estructurales (no verifiqué garantías de orden en ninguna). DefaultEcs parece estancada.
- **Cola de eventos**: heap/timing wheel con clave total `(tiempo, prioridad, entidadId, secuencia)`; el presupuesto corta *entre* eventos, nunca reordena ni omite. El reloj de pared decide cuántos eventos procesar, no qué ocurre.
- **Particionado**: particionar datos por región (índices, interest management), no hilos ni procesos. Si algún día se paraleliza: fase de lectura paralela + aplicación secuencial ordenada por id, o un modelo de actores solo entre mundos independientes.
- **Numérica para módulos nuevos**: enteros/punto fijo (distancias en metros, tiempo en minutos de mundo, dinero entero), sin trigonometría; nunca `System.Random` ni orden de `Dictionary/HashSet`; en JS mantenerse bajo 2^53. Evita los problemas de paridad en origen. Versionar la simulación y decidir cuándo termina la obligación de paridad con Node (cada sistema nuevo se escribiría dos veces).

### Gaps
- No hallé cifras publicadas de memoria por agente ni de agentes por núcleo para NPC con decisiones completas.
- Sin benchmarks ECS de 2026 sobre .NET 11 en x64 Linux.
- No confirmé en documentación primaria las garantías de `double` entre JIT/arquitecturas para + − × ÷ sqrt (generalmente reproducibles en x64/SSE2, pero sin cita aquí).

## 4. Persistencia: snapshots, event log, replay, migración y almacenes

### Takeaway
Snapshot periódico + log append-only de comandos (para replay) + tabla de eventos narrativos (para "legends") en SQLite; no hace falta event sourcing puro ni Postgres para el estado.

### Cited Findings
- Azure (s.f.): con streams largos, crear snapshots cada N eventos y reproducir solo los posteriores; el patrón añade complejidad que no se justifica en la mayoría de sistemas. [resumen] — [Event Sourcing pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/event-sourcing)
- Estudio de 19 sistemas event-sourced (2021): tácticas de evolución = eventos versionados, weak schema, upcasting, transformación in situ y copy-and-transform. [resumen] — [Overeem et al. (PDF)](https://dspace.library.uu.nl/bitstream/1874/412217/1/1_s2.0_S0164121221000674_main.pdf)
- Factorio (2014): modo depuración con CRC del mapa completo cada tick; el replay lo recalcula y falla al primer desajuste; se comparan dos volcados legibles (a costa de ir a pocos FPS). — [FFF #47](https://factorio.com/blog/post/fff-47) [resumen]
- Factorio (s.f.): un modo "heavy" guarda y recarga cada tick para destapar estado no serializado. [resumen] — [wiki Desynchronization](https://wiki.factorio.com/Desynchronization)
- Factorio (2024): un bug de determinismo por hilos necesitaba cuatro factores y llevaba en el código desde 2017. [resumen] — [FFF #415](https://direct.factorio.com/blog/post/fff-415)
- SQLite (s.f.): lectores ilimitados, un escritor a la vez; hasta 281 TB; ideal para almacenamiento local con poca concurrencia de escritura y < 1 TB. — [When to use](https://sqlite.org/whentouse.html)
- SQLite WAL (2026-08-25): lectores y escritor no se bloquean; con `synchronous=NORMAL` se puede perder durabilidad de las últimas transacciones ante corte de energía; no funciona en sistemas de ficheros de red. — [WAL](https://sqlite.org/wal.html)
- LiteDB (release 5.0.21, 2024-07-05; repo con actividad en 2026-12, según API de GitHub): documento embebido 100 % C#. La descripción viene de resultados de búsqueda. [resumen] — [litedb-org/LiteDB](https://github.com/litedb-org/LiteDB)
- RocksDB v11.14.0 (2026-12-02): KV embebido LSM. — [releases](https://github.com/facebook/rocksdb/releases)
- [repo, `docs/MEITOU.md`] Guardar el mundo estratégico: ~0,1 s y 2 MB de JSON antes de gzip; el formato es el de `persist.js`, compartido con Node. El servidor Node autoguarda cada 30 s (`server.js`).

### Inferences
- **Esquema**: `snapshot(world_version, sim_version, sim_time, rng_state, hash, blob comprimido)`; `command_log(seq, sim_time, comando, versión)` = única entrada externa; `event(id, sim_time, tipo, región, actores, importancia, causa, payload_version)` + `event_actor(event_id, entity_id)` indexado = legends consultable. Con seed + versión + comandos se reconstruye todo, por lo que los eventos son una proyección, no la fuente de verdad.
- El replay solo es válido con el mismo binario de simulación; por eso el snapshot es la verdad entre versiones. Migraciones `vN→vN+1` sobre snapshot; conservar un corpus de saves antiguos en tests.
- **Tamaño (supuestos)**: 5.000 eventos narrativos por día de mundo × 150 B × 12 días de mundo/día real ≈ 9 MB/día ≈ 3,3 GB/año sin índices. Aplicar retención por importancia (agregar lo trivial en resúmenes por temporada).
- Autoguardar 2 MB cada 30 s ≈ 5,8 GB escritos/día; para el mundo persistente, snapshot cada varios minutos + command log da la misma recuperación con mucho menos I/O.
- **Almacén**: SQLite (un proceso escritor encaja exactamente con la simulación de un hilo). Postgres solo si varios servicios deben consultar la historia o escribir. LMDB/RocksDB aportan escritura masiva KV que aquí no se necesita y complican las consultas; LiteDB no lo lee Node de forma natural (SQLite sí). El núcleo define un puerto de almacenamiento y no conoce ninguno.

### Gaps
- Sin fuente primaria consultada sobre LMDB; sin comparativas recientes SQLite/LMDB/RocksDB/LiteDB para este tipo de carga.

## 5. Representación del mundo ("mapping")

### Takeaway
La base común más útil es un grafo jerárquico dispersado sobre el mapa: regiones → sitios/POI anotados → rutas con coste, peligro y capacidad; la navegación local (navmesh/grid) queda en el motor. Sirve a ejércitos, caravanas e individuos con distintos parámetros de coste sobre las mismas aristas.

### Cited Findings
- STALKER / OpenXRay (código, s.f.): el game graph tiene cabecera con niveles, vértices, aristas y "death points"; cada vértice guarda level id (8 bits), id de vértice del level graph (24 bits), tipos de terreno y vecinos; cada arista, destino y distancia de camino. Es un grafo global que apunta a grafos de nivel. — [game_graph_space.h](https://raw.githubusercontent.com/OpenXRay/xray-16/dev/src/xrAICore/Navigation/game_graph_space.h)
- HPA* (Botea, Müller, Schaeffer, 2004): abstrae el mapa en clusters enlazados con distancias precalculadas; "up to 10 times faster" que A* optimizado, con caminos a ~1 % del óptimo (mejor caso). [resumen del abstract] — [ficha UAlberta](https://papersdb.cs.ualberta.ca/~papersdb/view_publication.php?pub_id=585)
- Mejoras (Jansen y Buro, 2007): suavizado más rápido y cálculo perezoso de pesos de aristas abstractas. [resumen] — [HPA* Enhancements](https://ojs.aaai.org/index.php/AIIDE/article/view/18791)
- Contraction Hierarchies / CCH (Dibbelt et al., 2014): el preprocesado de CH depende de los pesos; CCH separa una fase solo topológica de una "customization" ligera para pesos cambiantes. [resumen] — [arXiv 1402.0402](https://arxiv.org/abs/1402.0402)
- Navmesh frente a waypoints (A* de Amit Patel, s.f.): el navmesh mantiene el mapa manejable, pero la calidad del camino se resiente y puede requerir suavizado. [resumen] — [Map representations](https://theory.stanford.edu/~amitp/GameProgramming/MapRepresentations.html)
- Red Blob / A* de Amit Patel (s.f.): menos nodos = A* más rápido; nodos más cercanos a donde realmente se mueven las unidades = mejor calidad. [resumen] — [Map representations](https://theory.stanford.edu/~amitp/GameProgramming/MapRepresentations.html)
- Influence maps (Game AI Pro 2, cap. 30, 2015): arquitectura modular por capas consultables; el mapa informa, no decide. [resumen] — [Dave Mark (PDF)](https://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter30_Modular_Tactical_Influence_Maps.pdf)
- (s.f.) Influencia a distinta granularidad: fina para decisiones bajas, particiones grandes para altas; se puede montar sobre el grafo de áreas existente. [resumen] — [GameDev.net](https://www.gamedev.net/articles/programming/artificial-intelligence/the-core-mechanics-of-influence-mapping-r2799)
- CK3 (dev diary 2, c. 2019-2020): las baronías son provincias propias y cada condado agrupa normalmente 2-5; las baronías no cambian de condado (jerarquía estable). [resumen] — [Paradox forum](https://forum.paradoxplaza.com/forum/threads/ck3-dev-diary-2-the-medieval-map.1274052/)
- H3 (s.f.): apertura 7, siempre 12 pentágonos por resolución; área media del hexágono ~5,16 km² (res 7) y ~0,74 km² (res 8). Es un índice geodésico sobre icosaedro. [resumen] — [h3geo restable](https://h3geo.org/docs/core-library/restable/)
- Albion (2016): mundo como clusters ~1 km² con handoff al cambiar de zona. — [Salz](https://davidsalz.de/wp-content/uploads/2016/06/Albion-Online-Quo-Vadis-2016-talk.pdf)
- [repo, `world.js` / `docs/MEITOU.md`] El mapa estratégico actual es **sintético**: 120 sitios aleatorios con separación mínima en un cuadrado de 1000, enlazados a sus 3 vecinos más cercanos y luego conectados; terreno sorteado por sitio. El mod lo superpone al mapa del juego (con `mapInset` 0,12); no se deriva de su geografía.

### Inferences
**Modelo propuesto (datos puros, versionados, con enteros):**
- `Region` (polígono o celdas; terreno, fertilidad, recursos, dueño, amenaza) → `Site` (ciudad, aldea, campamento, cruce, puerto) → `Slot`/smart terrain (trabajo, cama, comida, refugio, guardia; capacidad y horario).
- `Edge` (a, b, longitud, tipo: camino/sendero/campo/agua/puerta, multiplicador por clase de viajero, peligro, capacidad, estado abierto/cortado).
- Capas de influencia: un entero por región y facción/amenaza, propagado por las aristas cada N horas de mundo.

| Uso | Sobre el grafo | Falla en |
|---|---|---|
| Ejércitos | coste con suministro y terreno; control de nodos y aristas; batalla en nodo o punto de arista | maniobra fuera de ruta, frentes, formaciones |
| Caravanas | coste = tiempo + peligro + peaje; capacidad; contratos | atajos no modelados |
| NPC individual | sitio→sitio y slot→slot; posición = (arista, progreso) | movimiento local, edificios, cobertura, combate |

- **Navmesh vs waypoints**: para el viaje abstracto, grafo de rutas (tipo waypoint) por ser pequeño, estable y portable; navmesh solo en el motor para el movimiento local.
- La posición canónica `(edgeId, progreso)` o `(siteId, slotId)` permite materializar en el motor: el adaptador convierte a coordenadas y usa su navmesh.
- Tamaños orientativos: cientos a pocos miles de nodos; con eso basta A*/Dijkstra con caché de árboles por destino. HPA*/CH solo si el grafo crece a >10⁴-10⁵ nodos; los cortes frecuentes (asedios) penalizan CH clásico.
- **Extracción desde un mapa existente** (pipeline propio, offline): (1) leer ciudades/POI con posición del juego; (2) rasterizar coste desde heightmap, agua, caminos y, si hay, navmesh (celdas de 50-200 m); (3) rutas entre vecinos con A* sobre el raster y vecindad por Delaunay/k-vecinos; fusionar tramos compartidos en cruces; (4) regiones por Dijkstra multifuente desde los sitios; (5) validar conectividad y revisar a mano con un overlay; (6) exportar un fichero con hash que el núcleo cargue igual en mod y juego propio. Las distancias deben guardarse como enteros en el fichero para que el hardware no afecte.
- Hex/quadtree: útiles como índice espacial o raster de extracción, no como modelo de juego. H3 no aporta nada en un mapa plano de fantasía.
- Migrar el generador aleatorio actual a "cargador de grafo" mantiene la simulación (usa `neighbors`) pero cambia los goldens: tratar el generador sintético como un proveedor más del mismo formato.

### Gaps
- No hallé fuente sobre extracción automática de grafos estratégicos desde mapas de juegos (el pipeline es propuesta propia).
- No obtuve documentación de formato de mapas de provincias de Paradox (la wiki no cargó) ni cifras de CH para juegos; los PDF de Game AI Pro no se pudieron extraer: no hay datos verificados sobre [Flow Field Tiles](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf). HAA* no se investigó.

## 6. Núcleo independiente del motor

### Takeaway
El núcleo debe ser una librería sin reloj, sin IO y sin tipos de motor: recibe comandos y avances de tiempo, emite eventos y vistas. El proyecto ya tiene esa forma en la capa estratégica; falta un puerto de "mundo/mapa" y la capa de individuos.

### Cited Findings
- [repo, `README.md`] `ArtOfWar.Core` no tiene dependencias de motor ni red; `Hosting/` ejecuta un mundo dentro de un juego; el mod MeitouClient y el servidor Node son huéspedes/implementaciones de la misma lógica.
- [repo, `docs/MEITOU.md`] El mod corre los días que marca el reloj del juego (con `maxDaysPerTick`), publica una vista de solo lectura por snapshot y mete día, estado del RNG y conteos en el hash de estado del juego.
- Factorio (s.f.): multijugador por lockstep determinista con comprobaciones de integridad; los desyncs vienen de bugs del juego o de mods, no de la latencia. [resumen] — [wiki Desynchronization](https://wiki.factorio.com/Desynchronization)
- Albion (2016): cliente Unity y servidor C# autoritativo con interest management. — [Salz](https://davidsalz.de/wp-content/uploads/2016/06/Albion-Online-Quo-Vadis-2016-talk.pdf)
- STALKER (código): el grafo global referencia vértices del grafo de nivel, separando simulación abstracta de navegación del motor. — [game_graph_space.h](https://raw.githubusercontent.com/OpenXRay/xray-16/dev/src/xrAICore/Navigation/game_graph_space.h)

### Inferences
- **Puertos**: entrada `Apply(Command)`, `AdvanceTo(simTime, budget)`; salida `DrainEvents(sinceSeq)`, `Query(View)`; dependencias inyectadas: `IWorldMapSource`, `ISaveStore`, `IEventSink`, telemetría.
- **Fuera del núcleo**: render, física, navmesh y steering, animación, combate en tiempo real, `deltaTime`/reloj de pared, hilos del motor, IO, red, texto localizado (emitir claves + parámetros), ids de objetos del motor.
- **Materialización** (contrato del adaptador): `Materialize(npcId)` → el motor crea el actor; mientras está encarnado el núcleo marca esa entidad como "externa" y no resuelve sus consecuencias; el motor devuelve un `OutcomeReport` (muerto, herido, movido, botín) que entra como comando; `Dematerialize` al alejarse, con histéresis (p. ej. entrar a 150 m, salir a 200 m).
- **Autoridad**: para un mundo 24/7 el modelo es servidor autoritativo + snapshots/deltas a adaptadores; lockstep solo cuando el núcleo corre embebido dentro de un juego con lockstep propio (caso del mod).
- Para el juego futuro, el mismo ensamblado .NET puede usarse embebido o como proceso aparte tras un protocolo; mantener el formato de comandos/vistas serializable permite ambos. Motores no .NET quedan cubiertos por el modo servidor.
- Evitar APIs exclusivas de net11 en el núcleo si algún huésped futuro usa un runtime más antiguo (p. ej. Unity): multi-target.

### Gaps
- No hallé un caso público bien documentado de un núcleo de simulación compartido entre un mod de un juego ajeno y un juego standalone.

## 7. Operación con poco presupuesto: 24/7, recuperación, backups, observabilidad y soak

### Takeaway
Un único proceso supervisado, snapshots + backup en caliente de SQLite, métricas del propio mundo y corridas headless multisemilla aceleradas como puerta de publicación. El riesgo principal no es el CPU sino el colapso o crecimiento desbocado no detectado.

### Cited Findings
- SQLite (s.f.): la Online Backup API copia una base viva de forma incremental bloqueando solo durante las lecturas y produce un snapshot; `VACUUM INTO` genera una copia compactada de una base viva. — [Backup API](https://www.sqlite.org/backup.html)
- Litestream (v0.5.7, 2026-01-30): replica el WAL de SQLite a S3/GCS/Azure/SFTP y restaura desde snapshot + WAL. [resumen] — [pkg.go.dev](https://pkg.go.dev/github.com/benbjohnson/litestream@v0.5.7)
- UO (2006): Koster atribuye parte de los boom-bust y circuitos cerrados a no haber podido hacer corridas de prueba. — [Koster p.3](https://raphkoster.com/?p=520)
- (s.f.) Ejemplo de suite headless que barre semillas y enumera probabilidades de economía. [resumen] — [Solo Dev Stack](https://solodevstack.com/blog/testing-a-godot-game-solo-headless-smoke-suite)
- (2021) Uso de agentes (RL) para medir límites de inflación en una economía multijugador. [resumen] — [SciTePress](https://www.scitepress.org/Papers/2021/103928/103928.pdf)
- [repo] `tools/parity/` ya produce hashes diarios y volcados comparables; 1 día estratégico ≈ 1 ms.

### Inferences
- **Proceso**: supervisor de usuario (p. ej. pm2), límite de heap explícito, `SIGTERM` ⇒ snapshot (Node ya lo hace), escritura atómica (tmp + rename o transacción), arranque = último snapshot válido (verificar hash) + comandos posteriores + catch-up limitado. Si un tick lanza excepción, detener y conservar estado; no continuar con mundo corrupto.
- **Backups**: cada hora `VACUUM INTO`/backup API, rotación (24 horarios, 14 diarios) y copia fuera del VM; probar la restauración periódicamente. Litestream si se quiere RPO de segundos.
- **Métricas**: población total y por región, nacimientos/muertes por causa, stocks, precios, dinero creado vs destruido, naciones vivas y concentración (cuota de la mayor), guerras activas, regiones sin eventos en N días, eventos/s por tipo, profundidad y retraso de la cola, ms p50/p95/p99 por sistema, RSS, pausas GC, edad del último snapshot.
- **Soak**: a ~1 ms/día estratégico, 100.000 días ≈ 100 s por semilla; 100 semillas ≈ 17 min en 10 núcleos (1.000 núcleo-s × 10; ≈ 2,8 h de un núcleo, asumiendo coste constante, lo que probablemente no se cumpla si el mundo crece). La capa de individuos costará más.
- **Invariantes** automáticos: conservación (bienes/dinero salvo grifos/sumideros contados), sin población negativa ni huérfanos, población dentro de banda, ninguna facción > X % durante > Y días sin reacción, ninguna región muerta > Z días, tamaño del estado acotado, determinismo (dos corridas, mismo hash; guardar-recargar igual que corrida continua).
- Antes de desplegar una versión nueva, ejecutarla N días sobre una copia del mundo real y comparar métricas.
- Coste: en un VM ya disponible el coste marginal es casi nulo; el límite es compartir 10 núcleos/12 GB, así que correr el soak con prioridad baja o en CI.

### Gaps
- No hallé charlas ni artículos (GDC u otros) específicos sobre detectar colapso de población o regiones muertas en mundos persistentes.
- No hallé cifras publicadas de coste mensual de operar un mundo persistente pequeño.
