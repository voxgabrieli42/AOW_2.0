# Técnicas y algoritmos para simular grandes poblaciones de NPC persistentes (estado a diciembre de 2026)

**Marcador de fiabilidad:** `†` tras un enlace = la fuente no se abrió; el dato procede solo del resumen de un buscador y debe verificarse antes de citarlo como hecho. "No buscado" = no se hizo ninguna consulta (no indica que no existan fuentes); "no hallado" = se buscó sin éxito.

## 1. Decision-making: ¿qué combinar para miles de agentes actualizados a baja frecuencia?

### Takeaway
Para 1.000–50.000 NPC, la evidencia apunta a un esquema por capas: rutinas/schedules baratas como base, utility scoring (IAUS) o needs-based para elegir en puntos de decisión, y planificación (HTN/GOAP) solo para una minoría de casos; los costes por agente casi nunca se publican.

### Cited Findings

**Utility AI / IAUS (2009–2015; sigue siendo buena práctica)**
- En el IAUS cada decisión (DSE) es una lista de *considerations*: input normalizado a [0,1] → *response curve* → multiplicación de todos los scores. Un 0 en cualquiera descalifica la decisión y hace *early-out*, por lo que conviene evaluar primero las consideraciones baratas. — [Game AI Pro 3, cap. 13](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter13_Choosing_Effective_Utility-Based_Considerations.pdf)
- En Guild Wars 2: Heart of Thorns la mayoría de curvas salen de una paleta pequeña de presets; permitir curvas arbitrarias es potente pero intimidante para diseñadores. — [Game AI Pro 3, cap. 13](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter13_Choosing_Effective_Utility-Based_Considerations.pdf)
- Talk of the Town usa *utility-based action selection* (Mark 2009) para las rutinas diarias (trabajo, recados, ocio, visitas, casa). — [Game AI Pro 3, cap. 37](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter37_Simulating_Character_Knowledge_Phenomena_in_Talk_of_the_Town.pdf)

**Needs-based / smart objects (The Sims, 2000; clásico vigente)**
- Los objetos "anuncian" (*advertisements*) qué necesidades satisfacen; el agente puntúa todos los anuncios y elige. Refinamientos: *attenuation* no lineal por necesidad (p. ej. A(x)=10/x), puntuar el delta A(actual)−A(futuro), atenuar por distancia, filtrar por prerrequisitos antes de puntuar, y *weighted-random* entre los top-3 como compromiso entre predictibilidad y variedad. — [Zubek, "Needs-based AI"](https://robert.zubek.net/publications/Needs-based-AI-draft.pdf)
- Pitfall documentado: la atenuación por distancia es difícil de ajustar y produce conducta "pájaro en mano" (siempre algo peor pero cercano). — [Zubek](https://robert.zubek.net/publications/Needs-based-AI-draft.pdf)
- Forbus y Wright describen los objetos de The Sims como código que comprueba si la interacción es posible más un conjunto de *advertisements* (solo resumen de búsqueda). — [Programming Objects in The Sims](https://qrg.northwestern.edu/papers/Files/Programming_Objects_in_The_Sims.pdf)†
- *Smart Zones* (2015): la escena (roles + conductas) vive en una zona que hace el *casting* de NPC disponibles; control descentralizado, no hace falta razonar globalmente. — [Game AI Pro 2, cap. 11](https://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter11_Smart_Zones_to_Create_the_Ambience_of_Life.pdf)

**Schedules / rutinas**
- "1000 NPCs at 60 FPS" (Robert Zubek, sobre *Project Highrise*, Game AI Pro 3): probaron un planner proposicional (precondiciones como bit vectors, *plan caching*: solo se creaban un puñado de planes distintos) y lo abandonaron — no por rendimiento sino por *authoring* — a favor de scripts de rutina + horarios con bloques horarios y *oneshots* probabilísticos. — [Game AI Pro 3, cap. 34](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter34_1000_NPCs_at_60_FPS.pdf)
- El mismo capítulo ejecuta las acciones *open-loop* (cola de acciones; solo se vuelve a decidir al vaciarse o al fallar), y eliminaron hambre/cansancio internos porque eran "información oculta" difícil de entender; conclusión: la utilidad del detalle por NPC es inversamente proporcional al número de NPC que el jugador gestiona. — [Game AI Pro 3, cap. 34](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter34_1000_NPCs_at_60_FPS.pdf)
- KCD2: en el LOD lejano la conducta se elige por código a partir de hora del día, propiedades del NPC, restricciones y un *azar determinista*. — [Smrček, GDC 2026 (slides)](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)
- Watch Dogs: Legion: cada NPC "uprezzed" tiene horario de 24 h que se repite hasta que algo lo cambia (p. ej. hospitalización). — [Game Developer](https://gamedeveloper.com/design/how-watch-dogs-legion-s-play-as-anyone-simulation-works)
- **Radiant AI** (Oblivion 2006, Skyrim 2011; técnica antigua, la idea goals + schedules sigue vigente): NPC con objetivos generales (p. ej. "comer en tal ciudad a las 14:00") y condiciones, en lugar de rutinas scriptadas paso a paso. — [UESP, entrevista previa al lanzamiento](https://en.uesp.net/wiki/General:Oblivion_Fan_Interview)†
- Pitfall: objetivos sin restricciones producían conductas destructivas (matar a un mercader para conseguir skooma; robar o matar por una herramienta) y hubo que limitarlas. — [GamesBeat](https://gamesbeat.com/dimming-the-radiant-ai-in-oblivion/)†, [Escapist](https://escapistmagazine.com/?p=44251)†

**GOAP (F.E.A.R., 2005; válido pero de nicho)**
- F.E.A.R. desacopla *goals* y *actions*, planifica con A* al estilo STRIPS y añade coste por acción. — [Orkin, "Three States and a Plan", GDC 2006](https://pages.cs.wisc.edu/~dyer/cs540/handouts/gdc2006_orkin_jeff_fear.pdf)
- Un planner tipo GOAP genera de media menos de 1 plan/segundo/NPC, de como mucho ~4 acciones; en juego el tiempo de planificación observado es de "como mucho varios milisegundos". Se optimiza compactando datos (p. ej. `std::array` de 4 bytes en vez de `std::vector` para un plan). — [Jacopin, Game AI Pro 2, cap. 13](https://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter13_Optimizing_Practical_Planning_for_Game_AI.pdf)
- Si el problema cumple las restricciones SAS-PUT (acciones unarias, post-únicas, una vez por plan), un planner lineal en C++ entregó planes de 1–10 acciones a 3,4 millones de NPC en <1,5 ms en benchmarks inspirados en RDR2, AC Origins y Horizon Zero Dawn (benchmarks sintéticos, no los juegos reales). — [Prevost, Cazenave et al., IEEE SSCI 2022](https://www.lamsade.dauphine.fr/~cazenave/papers/IEEE_SSCI_2022.pdf)

**HTN (Transformers: Fall of Cybertron, Horizon; vigente)**
- HTN planifica hacia delante (*forward decomposition*) desde el estado actual; admite interrupción por planes de mayor prioridad y *partial plans* para abaratar (usados en Transformers: FoC). — [Humphreys, Game AI Pro, cap. 12](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter12_Exploring_HTN_Planners_through_Example.pdf)
- Guerrilla documenta el uso de planificación HTN en Horizon Zero Dawn; no se hallaron cifras de rendimiento. — [Guerrilla](https://www.guerrilla-games.com/read/the-ai-of-horizon-zero-dawn)†

**Behaviour trees (modular BT)**
- KCD/KCD2 usan *Modular Behavior Trees* propios en cada NPC; en KCD2 el update de BT bajó a 2,6 ms (−50 %) tras el rediseño de AI LOD, con ~2.400 NPC. — [Smrček, GDC 2026](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)
- En KCD2 se combinó GOAP con MBT para crear conductas (título de una charla GDC 2025 de Matěj Marko citada en las slides). — [Smrček, GDC 2026](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)

**Tabla comparativa** ("—" = sin cifra publicada encontrada)

| Técnica | Estado por NPC | Cadencia / coste | Escala publicada | Pitfalls | ¿Buena práctica 2026? |
|---|---|---|---|---|---|
| Schedules/scripts | rol, hogar, trabajo, índice de script | al vaciar la cola de acciones; muy barato | 1000 a 60 FPS ([GAIP3 c34](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter34_1000_NPCs_at_60_FPS.pdf)) | rigidez; fallos mal gestionados en open-loop | Sí, como base |
| Needs / smart objects | vector de necesidades + rasgos | al terminar acción; O(anuncios) | — | hunger/fatiga opacos a gran escala ([GAIP3 c34](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter34_1000_NPCs_at_60_FPS.pdf)) | Sí, con pocas necesidades |
| Utility / IAUS | inputs + (opcional) inercia | O(decisiones × considerations), early-out ([GAIP3 c13](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter13_Choosing_Effective_Utility-Based_Considerations.pdf)) | — | tuning; curvas en float | Sí, para elegir objetivos |
| BT / MBT | estado del árbol | tick frecuente; 2,6 ms total en KCD2 ([GDC26](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)) | ~2.400 | scripts inflados con ramas de LOD | Sí para ejecución local; innecesario abstracto |
| GOAP | world state compacto + plan | <1 plan/s/NPC ([GAIP2 c13](https://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter13_Optimizing_Practical_Planning_for_Game_AI.pdf)) | decenas por frame en planner clásico ([SSCI22](https://www.lamsade.dauphine.fr/~cazenave/papers/IEEE_SSCI_2022.pdf)) | coste exponencial; authoring | Selectivo |
| HTN | world state + plan | forward; partial plans ([GAIP1 c12](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter12_Exploring_HTN_Planners_through_Example.pdf)) | — | authoring de dominios | Sí, para planes multi-paso |

### Inferences
- Para un tick de 1 día, los BT de ejecución no aportan en la capa abstracta: lo natural es *goal selection* por utility (pocas veces: al terminar un objetivo o ante un evento) + plantillas HTN precompiladas para cadenas ("viajar → comprar → volver") + rutina por rol el resto del tiempo.
- *Plan caching* por (rol, objetivo, bitmask de estado) es muy rentable cuando las vidas son estereotipadas.
- Con 50.000 NPC y decisión media cada pocos días, se evalúan del orden de 10⁴ decisiones/tick; con ~10 decisiones × ~5 considerations son ~5×10⁵ evaluaciones de curva, trivial en un batch diario. Es estimación propia: hay que medirla.

### Gaps
- Radiant AI: solo fuentes no abiertas; sin cifras de coste o escala. Coste por agente en µs de IAUS: no hallado (la búsqueda sobre Dave Mark no devolvió nada útil).
- Sin cifras de planes/seg de Horizon ni de Transformers.
- El "daycycles" de KCD solo aparece mencionado en agregadores.

## 2. Level of Detail (LOD): NPC lejanos/offscreen, promoción/degradación y catch-up

### Takeaway
El patrón dominante y vigente es de 2–3 niveles (online / abstracto / estadístico), con presupuesto de CPU fijo y *time-slicing*, promoción bajo demanda que **genera** detalle coherente (alibi/uprez) y registro persistente solo para quienes importan.

### Cited Findings

**STALKER (2007; arquitectura clásica, aún referencia)**
- Comportamiento *offline* = LOD del *online*; solo tienen comportamiento online los personajes dentro de un radio "usualmente ~150 m" (ni siquiera todos los del nivel). Los *smart terrains* asignan tareas y prioridades; las misiones tienen prioridad. El combate offline se resolvía como un TBS por turnos. La IA offline es muy simple ("si no hay objetivo, intenta conseguir uno"). — [Entrevista a Dmitriy Iassenev (AiGameDev, restaurada)](https://blog.jilecek.cz/blog/2022/04/13/a-life-emergent-ai-and-s-t-a-l-k-e-r-an-interview/)
- Pitfall: sin *space restrictors*, personajes "de fuera" rompían escenas guionizadas. — [misma entrevista](https://blog.jilecek.cz/blog/2022/04/13/a-life-emergent-ai-and-s-t-a-l-k-e-r-an-interview/)
- En el código de OpenXRay (reimplementación del motor) el update manager separa `update_switch()` (online/offline) de `update_scheduled()` y limita el trabajo con `objects_per_update` y un presupuesto `process_time` leídos de config. — [alife_update_manager.cpp](https://raw.githubusercontent.com/OpenXRay/xray-16/dev/src/xrGame/alife_update_manager.cpp)
- STALKER 2 (2024): NPC fuera de rango en modo offline; el rango está atado al de streaming; GSC redujo antes del lanzamiento la zona donde opera A-Life por optimización (según prensa que cita a IGN). — [itechguides](https://www.itechguides.com/how-stalker-2-a-life-2-0-restores-off-screen-zone-activity/)† (secundaria)
- La directora creativa de GSC habría explicado que al mejorar rendimiento y corregir bugs "se estropeó accidentalmente la simulación" (paráfrasis de prensa de una entrevista con IGN). — [Gagadget](https://gagadget.com/en/542665-not-deleted-but-temporarily-restricted-the-developers-of-stalker-2-heart-of-chornobyl-revealed-the-reasons-for-the-problems-in-the-a-life-20-system-operation/). Parches posteriores (2025–2026) reportadamente restauraron simulación fuera de la vista y añadieron presets de distancia — solo fuentes secundarias: [itechguides](https://www.itechguides.com/how-stalker-2-a-life-2-0-restores-off-screen-zone-activity/)†

**LOD Trader (Sunshine-Hill, Game AI Pro; vigente conceptualmente)**
- Trata el LOD como una cartera: maximiza (reducción de probabilidad de *Break in Realism*)/(coste) con colas de prioridad de upgrades/downgrades; decide en decenas de µs; las probabilidades se suman en x = −ln(1−p). — [Game AI Pro, cap. 14](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter14_Phenomenal_AI_Level-of-Detail_Control_with_the_LOD_Trader.pdf)
- Tres tipos de ruptura: *unrealistic state*, *fundamental discontinuity* (estado incompatible con lo que el jugador recuerda: desaparecer, quedarse congelado horas) y *unrealistic long-term behavior* (vagar sin objetivos). La criticidad considera memoria del jugador y probabilidad de volver, no solo distancia. — [ídem](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter14_Phenomenal_AI_Level-of-Detail_Control_with_the_LOD_Trader.pdf)

**Alibi generation (Sunshine-Hill & Badler, AIIDE 2010)**
- Partir de agentes "estadísticos" con información mínima y generar objetivos/historia (*alibi*) solo al observarlos, de modo consistente; se argumenta que la simulación perceptual derivada es estadísticamente indistinguible de la completa (solo resumen de búsqueda; el PDF devolvió 403). — [AAAI](https://ojs.aaai.org/index.php/AIIDE/article/view/12389)†

**Kingdom Come: Deliverance 1→2 (2018→2025; estado del arte publicado)**
- KCD: ~600 NPC, 30 FPS, visibilidad 60–90 m, algunos NPC descargados, lógica de script inflada por ramas de LOD. El LOD ingenuo (quitar render/anim/física) rompe los scripts. — [Smrček, GDC 2026](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)
- KCD2: ~2.400 NPC (~1.400 en Kuttenberg) siempre presentes y simulados, 3 LOD: Close (70 visibles, ≤150 m), Middle (≤400 NPC o 600 m, simulación completa, posición y estado precisos, cambio rápido a Close), Far (puro código, "extremadamente barato", posición ±10 m, sin estados ni manejo de objetos, sin percepción; el movimiento usa solo paths). — [ídem](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)
- Memoria: un NPC Far baja a <50 kB (~25 % del completo). El nivel deseado se calcula cada frame (orden por distancia con histéresis, presupuesto, restricciones); el cambio no es instantáneo (limpieza del árbol, presupuesto de conductas, streaming). Un crimen promueve al NPC a Middle. — [ídem](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)
- El mismo sistema se reutiliza para *skip time*, *fast travel* y batallas; los animales no necesitan identidad (basta spawnearlos), lo que reduce a la mitad el número de NPC. — [ídem](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)

**Watch Dogs: Legion (2020)**
- *Census* es la base de conocimiento que rellena ingresos, vivienda, biografía; el perfil completo se genera al "uprezzear" por interacción (incluye familiares/amigos); los ciudadanos ignorados se borran al alejarse y los uprezzed antiguos sin uso se reciclan; colección activa de "cientos". — [Game Developer](https://gamedeveloper.com/design/how-watch-dogs-legion-s-play-as-anyone-simulation-works); charla: [GDC Vault, "Census"](https://www.gdcvault.com/play/1027018/Census-The-Systemic-Backbone-Behind)†

**Kenshi (motor anfitrión)**
- Las notas del repo indican que KenshiMP/Meitou envía a cada jugador las zonas en un bloque 3×3 alrededor de su vista y de cada uno de sus squads (`docs/ONE-WORLD.md`; fuente local, sin URL). No describen cómo simula el juego base los squads descargados.

**Crusader Kings III (2020–2026; referencia directa para estrategia)**
- Los personajes "de relleno" llegan a decenas de miles tras un par de siglos; Paradox recortó las fuentes que los generan. La sucesión era cuadrática ("mucho más barato elegir entre 100 que entre 4.000"). — [Dev Diary 187 (2025, copia en devtrackers)](https://devtrackers.gg/crusader-kings/p/0fbce8e3-dev-diary-187-performance-optimization)
- *Time-slicing*: trabajo diario/mensual/anual; "cada día solo se actualiza 1/30 de las personas, construcciones, epidemias…"; 63 sistemas diarios, 44 de ellos <0,3 ms. Scoring paralelizado ("tres veces más rápido"); IA por tiers, los gobernantes menores nunca evalúan interacciones imposibles; variables comprobadas pasan de ~500.000 a unos cientos por tick. — [ídem](https://devtrackers.gg/crusader-kings/p/0fbce8e3-dev-diary-187-performance-optimization)

**RimWorld, Dwarf Fortress, otros**
- RimWorld: según usuarios, desde 1.3 el juego borra periódicamente *world pawns* inútiles y los "en stasis" se actualizan unas 4 veces/día; limpiezas agresivas de mods rompen referencias (comunidad, no oficial). — [Steam](https://steamcommunity.com/sharedfiles/filedetails/comments/2982026860)†
- Dwarf Fortress: desde v0.40.01 ("world activation") el mundo sigue tras la generación; las *historical figures* se casan, tienen hijos, trabajan y mueren offscreen (wiki). — [DF Wiki: World activities](https://dwarffortresswiki.org/index.php/DF2014:World_activities)†. Solo una fracción de la población de cada sitio se rastrea como figura histórica, con límite configurable (wiki). — [DF Wiki: Historical figure](https://dwarffortresswiki.org/index.php/Historical_figure)†. Los ejércitos son grupos con propósito que se nutren de poblaciones agregadas. — [DF Wiki: Army](https://dwarffortresswiki.org/index.php/Army)†
- Project Zomboid: migración de zombis como proceso regional por celdas según saturación/"heat" (solo testimonios de jugadores). — [Steam](https://steamcommunity.com/app/108600/discussions/0/2984159549099104740)†
- X4: Foundations mantiene comercio, minería, combate y producción fuera del sector del jugador; la 4.00 mejoró la simulación de combate sin presencia. — [Steam store](https://store.steampowered.com/app/392160/)†
- Starsector: la economía es una simulación subyacente que casa oferta y demanda entre sectores (2016). — [Fractalsoftworks](https://fractalsoftworks.com/2016/04)†
- Bannerlord: las parties recalculan constantemente distancias a objetivos potenciales; TaleWorlds optimizaba el pathfinding y usaba heat maps para depurar la IA. — [TaleWorlds Dev Blog 30/05/19](https://taleworlds.com/en/Games/Bannerlord/Blog/112)† (solo resumen de búsqueda)

### Inferences
- Tres niveles para una capa estratégica: **L0 estadístico** (cohortes por asentamiento: contadores), **L1 persistente abstracto** (registro compacto, decisiones event-driven), **L2 materializado** (cerca de un jugador; lo ejecuta el juego, no la sim). El "LOD" relevante de la sim es L0↔L1; L2 no debe escribir estado salvo mediante comandos registrados.
- La promoción L0→L1 debe ser una función pura de (seed, asentamiento, índice de cohorte) + restricciones de los agregados (la suma de individuos materializados + cohorte = población), al estilo alibi/*knowledge implantation*.
- La regla de *fundamental discontinuity* implica: una vez que un jugador ha visto a un NPC, nunca degradarlo a anónimo ("pinned" por importancia: visto, pariente de visto, cargo). Para que no contradiga el determinismo: **el pin solo conserva identidad y detalle; no cambia resultados estratégicos** (ver §6, regla 8).
- Memoria: aun a 1 kB por NPC de registro L1, 50.000 = ~50 MB; el problema será CPU de relaciones y guardado, no RAM (estimación propia). Las cifras de KCD2 (50 kB) son de un motor 3D y no son comparables.
- "Catch-up al acercarse" es innecesario si el L1 ya se simula cada tick; solo hace falta interpolar la posición intradía desde la rutina.

### Gaps
- Sin cifras publicadas de coste por NPC offline en STALKER ni de su población total.
- Kenshi: se buscó y no se halló ninguna explicación oficial de Lo-Fi Games; un resumen de búsqueda atribuía a jugadores en Steam que los squads "persistentes" se guardan al salir del área y los "homeless" se borran, y que algunos dependen de world states, pero no se pudo localizar el hilo exacto (verificar empíricamente en el motor). Sin fuente oficial sobre las "batallas simuladas" de Bannerlord ni sobre world pawns de Ludeon (no hallado). Starsector offscreen: no hallado. Zonas congeladas de Caves of Qud: no buscado.
- No se obtuvieron el paper LOD Trader de 2013 ni la tesis de Sunshine-Hill.

## 3. Emergencia social y narrativa

### Takeaway
Lo más reutilizable: creencias con fuente/fuerza/decaimiento (Talk of the Town), reglas de *social physics* (CiF/Ensemble), memorias con caducidad y opiniones como modificadores que decaen (CK3), y *story sifting* sobre un log de eventos para sacar a la luz lo interesante.

### Cited Findings

**Talk of the Town (Ryan & Mateas)**
- Cada personaje mantiene *mental models* con *belief facets* (valor, predecesor, evidencia, fuerza, exactitud). Once tipos de evidencia (observación, declaración, mentira, eavesdropping, transferencia, confabulación, mutación, olvido…); la fuerza depende del tipo, decae con el tiempo y depende de la afinidad con la fuente; repetir algo refuerza la creencia propia (incluidas mentiras). — [Game AI Pro 3, cap. 37](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter37_Simulating_Character_Knowledge_Phenomena_in_Talk_of_the_Town.pdf)
- Propagación: en cada conversación se eligen los n sujetos de mayor *salience* mutua (n según relación y extroversión); la salience por parejas se amortiza actualizándola solo ante cambios. — [ídem](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter37_Simulating_Character_Knowledge_Phenomena_in_Talk_of_the_Town.pdf)
- Escala y coste: 300–500 NPC, ~250–400 mental models cada uno (hasta 500–600), ~800–1.200 belief facets; worldgen "unos minutos" y la simulación de conocimiento entre turnos ~1 minuto; los autores reconocen que "no es muy eficiente" y que la mutación de creencias (strings) es cara. — [ídem](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter37_Simulating_Character_Knowledge_Phenomena_in_Talk_of_the_Town.pdf)
- **Knowledge implantation**: como el conocimiento es caro, no se simula durante 1839–1979; al final se "implanta" probabilísticamente según salience y se simula solo la última semana. — [ídem](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter37_Simulating_Character_Knowledge_Phenomena_in_Talk_of_the_Town.pdf)
- Pitfall: la gente olvidaba dónde vivían sus padres; se arregló bajando la tasa de mutación de ese atributo. Preocupa la interacción entre muchos parámetros. — [ídem](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter37_Simulating_Character_Knowledge_Phenomena_in_Talk_of_the_Town.pdf)
- James Ryan, *Curating Simulated Storyworlds* (PhD, UC Santa Cruz, dic-2018): defiende el *curationism* — la narrativa emergente como relato/selección de lo ocurrido en la sim más que como invención. — [eScholarship](https://escholarship.org/content/qt1340j5h2/qt1340j5h2.pdf)†; comentario capítulo a capítulo de [Emily Short](https://emshort.blog/2019/05/21/curating-simulated-storyworlds-james-ryan/)†

**Social physics y Versu**
- Comme il Faut es el sistema social de Prom Week. — [Prom Week wiki](https://wbs.cdn.uib.no/wiki/Prom_Week)†
- Ensemble es el sucesor de CiF: reglas en lógica de primer orden con schema de usuario, con conceptos de *intent* y *volition*. — [Social Physics, ICIDS 2022](https://www.kmjn.org/publications/SocialPhysics_ICIDS22.pdf)†
- Samuel, Reed, Maddaloni, Mateas y Wardrip-Fruin, "The Scored Rule Engine: Next-Generation Social Physics", FDG 2015 (solo se verificó la ficha bibliográfica; no se leyó ni se confirmó su relación exacta con Ensemble). — [ficha](https://bibtex.github.io/FDG-2015-SamuelRMMW.html)
- Versu incluye un sistema de creencias (Evans & Short 2014), citado como *gossip system*. — [Game AI Pro 3, cap. 37](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter37_Simulating_Character_Knowledge_Phenomena_in_Talk_of_the_Town.pdf)

**Story sifting**
- *Felt* (ICIDS 2019): sifter basado en consultas sobre una sim basada en reglas. — [Kreminski et al.](https://mkremins.github.io/publications/Felt_SimpleStorySifter)†
- *Winnow* (AIIDE 2021): DSL de patrones de sifting **incremental** (detecta coincidencias parciales mientras ocurren); compila a patrones Felt; código abierto. — [paper](https://doi.org/10.1609/aiide.v17i1.18903)†, [repo](https://github.com/mkremins/winnow)†

**Nemesis (2014/2017)**
- Registro por orco: nombre y título, tribu, apariencia (incl. cicatrices), power level, rango, relaciones (rivales, guardaespaldas, seguidores), estilo de combate, rasgos (fortalezas, debilidades, miedos/odios), localización; jerarquía overlord → warchiefs → captains → soldiers con enlaces no jerárquicos. — [Patente US20160279522A1 / US10926179B2 (Warner Bros.)](https://patents.google.com/patent/US20160279522A1/en)
- Charla de Monolith sobre maximizar emociones positivas y negativas hacia orcos procedurales con relaciones de largo plazo. — [GDC 2018, 80.lv](https://80.lv/articles/gdc-helping-players-hate-or-love-their-nemesis)†

**CK3: memorias y opiniones**
- 1.7 introdujo memorias de personaje; unas se desvanecen y otras permanecen; se conservan más las de personajes jugadores o probables. — [Dev Diary #105](https://forum.paradoxplaza.com/forum/threads/development-diary-105-1-7-bastion-update.1540182/)†
- Pitfall de rendimiento: las opiniones obligaban a reinsertar la nueva fecha en una lista tras cada paso. — [Dev Diary 187](https://devtrackers.gg/crusader-kings/p/0fbce8e3-dev-diary-187-performance-optimization)
- **Sin verificar:** un resumen de búsqueda atribuía a un diario de rendimiento *posterior* (no identificado) que borrar entradas una a una de listas muy largas (memorias, dinastías, opiniones) era costoso. No citar como hecho.

**Historia generada**
- Caves of Qud genera historias de *sultans* con un sistema de eventos; si ninguno de los eventos aleatorios ha cumplido el destino del sultán, se añade uno que lo haga. — [Qud wiki](https://wiki.cavesofqud.com/wiki/Sultan_history)†; charla [GDC 2018](https://gdcvault.com/play/1025379/Procedurally-Generating-History-in-Caves)†; paper [Grinblat & Bucklew 2017](https://pcgworkshop.com/archive/grinblat2017subverting.pdf)†

### Inferences
- No copiar el modelo completo de Talk of the Town: 1.000 facets × 50.000 = 5×10⁷ facets. Alternativa: **rumores como objetos globales** (evento_id, distorsión, origen) y por asentamiento/grupo un bitset o "fuerza"; creencias individuales solo para NPC importantes (L1 pinned) y con *implantación* al promover.
- Relaciones dispersas con tope (p. ej. 8–32 aristas por NPC, expulsión por salience con desempate determinista), opiniones como base derivada de rasgos + lista corta de modificadores con fecha de expiración; calcular el decaimiento de forma analítica al leer (valor = f(hoy − t0)) evita actualizar cada día.
- Un event log estructurado (actor, verbo, objeto, lugar, día, causa) sirve a la vez para noticias, "leyendas", sifting y prompts de LLM.
- **Riesgo legal**: la patente Nemesis está concedida; conviene revisión legal antes de imitar su combinación jerarquía + memoria + ascensos por encuentros con el jugador. No se leyeron las reivindicaciones.

### Gaps
- Decaimiento de opiniones en CK3: un resumen de búsqueda atribuía a un foro que los modificadores temporales decaen (a mitad de duración valen la mitad), pero la página no pudo verificarse; no citar como hecho.
- Claims de la patente, contenido de la tesis de Ryan (no leída), detalles de *volition* de Ensemble, "legends"/rumores de Dwarf Fortress, sistemas de reputación de Kenshi/Bannerlord: no leídos o sin fuente.
- No se encontraron modelos epidemiológicos de rumor (SIR, Daley–Kendall) con aplicación en juegos; no se investigaron.

## 4. Agentes LLM

### Takeaway
En 2026 los LLM no son adecuados como motor de decisión de miles de NPC deterministas (por replay, latencia, validación y fiabilidad, más que por precio); lo publicado que funciona es híbrido (estado simbólico + LLM para texto/casos raros, con caché, modelos pequeños y muestreo).

### Cited Findings
- **Generative Agents** (Park et al., 2023): 25 agentes con memoria en lenguaje natural, reflexión y planificación; la ablación muestra que observación, planificación y reflexión contribuyen a la credibilidad. — [arXiv 2304.03442](https://arxiv.org/abs/2304.03442). El estudio habría costado "miles de dólares". — [Affordable Generative Agents, TMLR 2024](https://arxiv.org/pdf/2402.02053)
- **Affordable Generative Agents**: sustituye llamadas de interacción con el entorno por políticas aprendidas/cacheadas y comprime la memoria social para abaratar diálogos. — [arXiv 2402.02053](https://arxiv.org/pdf/2402.02053)
- **Project Sid** (Altera, 2024): 10–1.000+ agentes en Minecraft, sociedades de 50–100 y civilizaciones de 500–1.000; arquitectura PIANO; los autores reportan especialización y reglas colectivas; el rendimiento dependía de GPT-4o. — [arXiv 2411.00114](https://arxiv.org/pdf/2411.00114)
- **GARP** (2026): generative agents locales en Godot con un modelo de 3B; ~13 s por generación en GPU de consumo y >100 llamadas por agente y día simulado; demo de ~20 agentes; problemas de fiabilidad (salidas no parseables) y consistencia. — [arXiv 2611.11064](https://arxiv.org/pdf/2611.11064)
- **APS** (2026): muestreo adaptativo por prototipos; a 10M agentes y 8 rondas, 209.900 llamadas frente a 80M (381×) (solo resumen). — [arXiv 2605.27419](https://arxiv.org/html/2605.27419v1)†
- Alternativa sin LLM en runtime: políticas RL compartidas con persona fijada una vez; un baseline Qwen3-1.7B local tardaba 43,7 ms por decisión, fuera del presupuesto de frame (solo resumen). — [arXiv 2605.23652](https://arxiv.org/html/2605.23652)†
- **inZOI Smart Zoi**: modelo pequeño (0,5B Mistral NeMo Minitron) en la GPU del jugador, requiere RTX con ≥8 GB (wiki comunitaria). — [wiki](https://thegameswiki.com/inzoi/wiki/smart-zoi)†. En diciembre 2026 seguía siendo experimental; la v0.12.0 (2-dic-2026) añade órdenes en lenguaje natural. — [patch notes](https://playinzoi.com/en/news/11409)†. Un jugador: se percibe sobre todo como "globos de pensamiento" sobre la autonomía ya existente (anécdota). — [Steam](https://steamcommunity.com/app/2456740/discussions/0/836123794066162014/)†
- **NVIDIA ACE**: fuentes secundarias citan PUBG Ally y Total War: PHARAOH con modelos on-device en 2026; no se hallaron latencias medidas. — [arcanumrpgs](https://arcanumrpgs.com/blog/nvidia-ace/)† (baja fiabilidad)
- **Ubisoft NEO NPC / Teammates**: prototipo/I+D, no producto lanzado según las fuentes encontradas (secundarias). — [cinevva](https://app.cinevva.com/guides/ai-npcs-dialogue)†. **Inworld**: facturación por carácter/token; las fuentes dan precios de TTS contradictorios. — [dograh](https://www.dograh.com/hub/blogs/inworld-ai-pricing)†
- **Precios API (Anthropic, dic-2026, por millón de tokens in/out)**: Haiku 5.5 $0,10/$0,50 (prompts ≤100k); Sonnet 5.6 $2/$10; Opus 5.6 $4/$20; Batch −50 %; lecturas de caché 0,05–0,1× el input. — [Pricing](https://platform.claude.com/docs/en/about-claude/pricing). (No se consultaron precios de otros proveedores.)

### Inferences
- Coste ilustrativo (supuesto: 1.500 tokens in + 150 out por llamada, sin caché): Haiku 5.5 ≈ $0,000225 (batch ≈ $0,00011); Sonnet 5.6 ≈ $0,0045. Con 50.000 NPC, **por día de juego**: todos llaman cada tick → ≈ $11 (Haiku) / $225 (Sonnet); solo 1/30 despierta (~1.700 llamadas, la cadencia del scheduler de §6) → ≈ $0,38 (≈ $0,19 batch) / $7,50. El coste real depende de cuánto dure en tiempo real un día de juego (p. ej., 24 días por hora real multiplican por 24 el coste horario). A baja cadencia el precio de un modelo pequeño no lo descarta por sí solo.
- Lo que sí lo descarta como decisor autoritativo: la salida no es reproducible bit a bit entre ejecuciones/versiones (salvo grabándola), la latencia choca con un tick síncrono (GARP: ~13 s/generación local), las salidas requieren validación y fallan (GARP), y añade dependencia de red/proveedor.
- Extrapolando GARP: 20 agentes × 100 llamadas × 13 s ≈ 26.000 s de generación por día simulado si fuera en serie.
- Diseño híbrido: (1) la sim simbólica es la única autoridad; (2) el LLM recibe hechos (event log + rasgos) y devuelve texto; (3) caché por hash de (hechos, idioma, tono, versión de modelo); (4) si alguna decisión del LLM afecta al mundo, se elige de un menú validado por reglas y se **graba como input** en el log para replay; (5) fallback a plantillas/gramáticas sin red.
- Texto libre del jugador hacia un NPC LLM es superficie de prompt injection: nunca dar al modelo capacidad de mutar estado directamente.

### Gaps
- Sin datos fiables de retención/uso de NPC LLM en juegos lanzados, ni de coste por jugador; las fuentes comerciales sobre ACE/Inworld son de baja calidad.
- No se hallaron estudios 2026 comparando diálogo LLM vs plantillas en percepción de persistencia.

## 5. Demografía y economía; evitar deriva o colapso

### Takeaway
Los sistemas cerrados sin sumideros/fuentes controlados colapsan (lección de UO); la práctica es cerrar el bucle con *faucets/drains*, homeostasis, topes y agregados autoritativos. Hay poca literatura específica de juegos sobre demografía de NPC.

### Cited Findings
- **Ultima Online (1997)**: según Koster, la economía cerrada (todo se generaba de un pool fijo) colapsó porque los jugadores acaparaban (mataban ovejas y fabricaban montones de camisas); el "banco central" se quedó sin lana y no podía spawnear ovejas. La IA se desactivó aparte, por el coste de búsquedas radiales + pathfinding. No fue que los jugadores "mataran la ecología" en el sentido popular. — [Koster, "Did players destroy the UO ecology?"](https://www.raphkoster.com/?p=46439). Diseño del sistema de recursos: [serie de Koster](https://raphkoster.com/?p=517)†. Análisis económico con el término *faucet–drain*: [Simpson 1999](https://gwern.net/doc/economics/1999-04-07-simpson-theingameconomicsofultimaonline.html)†
- **Ecosistemas depredador–presa** (académico, no juegos comerciales): la extinción es el fallo habitual; en un build Unity la mayoría de partidas colapsaban casi sin importar los parámetros. — [MDPI 2022](https://www.mdpi.com/2227-9709/9/1/9/htm)†. Los simuladores con RL tienen dificultad para combinar realismo, robustez y coexistencia estable. — [tesis LIACS 2025-26](https://theses.liacs.nl/pdf/2025-2026-LopezRuizAAlejandro.pdf)†
- **Dwarf Fortress**: "no sobrecompliques" (operar al nivel de lo que ve el jugador o una capa por debajo), basar el modelo en análogos reales, iterar. — [Tarn Adams, Game AI Pro 2, cap. 41](https://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter41_Simulation_Principles_from_Dwarf_Fortress.pdf)
- **CK3**: la población de relleno llega a decenas de miles tras un par de siglos; se combate reduciendo fuentes; un mod popular ("Population Control") mata personajes al superar un umbral. — [Dev Diary 187](https://devtrackers.gg/crusader-kings/p/0fbce8e3-dev-diary-187-performance-optimization)
- **Watch Dogs: Legion**: reciclaje de ciudadanos sin interés. — [Game Developer](https://gamedeveloper.com/design/how-watch-dogs-legion-s-play-as-anyone-simulation-works)
- **Project Highrise**: la actividad económica de los NPC alimenta directamente el bucle económico central. — [Game AI Pro 3, cap. 34](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter34_1000_NPCs_at_60_FPS.pdf)

### Inferences (recomendaciones propias, sin fuente directa)
- Población agregada por asentamiento como verdad; nacimientos/muertes/migración como flujos con fracciones acumuladas en enteros; los individuos L1 son una "muestra nombrada" que debe cuadrar con el agregado.
- Fertilidad y migración dependientes de densidad (logística: nacimientos ∝ N·(1−N/K), K según comida/vivienda); suelo y techo por sitio; inmigración exógena mínima para sitios a punto de extinguirse; reemplazo de cargos vacantes por herederos (linaje), no por respawn anónimo.
- Economía: stocks con fuentes y sumideros explícitos (consumo, depreciación), precios con banda, ningún acaparamiento ilimitado por jugadores; auditoría de invariantes (conservación de bienes/dinero) en cada tick de test.
- Fauna/bandidos: poblaciones por región con refugio mínimo y respuesta funcional saturante; evitar Lotka–Volterra puro en tiempo discreto (oscila y extingue).
- Validar con *soak tests* headless: muchas seeds × décadas simuladas, con alarmas de deriva (población, pirámide de edad, precios, nº de relaciones).

### Gaps
- Pirámides de edad y homeostasis demográfica en RimWorld, DF, Bannerlord o KCD: no buscado. Literatura ABM demográfica académica: no buscada.
- Estabilización depredador–presa en juegos comerciales: se buscó una vez y solo aparecieron trabajos académicos/demos.

## 6. Determinismo e ingeniería de rendimiento

### Takeaway
Determinismo bit a bit entre runtimes exige evitar funciones transcendentales en float, RNG por (entidad, día, propósito), orden de iteración y desempates estables, y que la observación/LOD no altere resultados.

### Cited Findings
- El determinismo de floats entre máquinas es condicional (mismo compilador/arquitectura, control de FPU); FMA y optimizaciones son riesgo; las transcendentales (sin/cos…) han dado resultados distintos entre AMD e Intel; +, −, ×, ÷ y sqrt IEEE son más fiables. — [Gaffer on Games, Floating Point Determinism](https://gafferongames.com/post/floating_point_determinism/) (artículo de 2010; principios vigentes, detalles x87 anticuados)
- **Counter-based RNG** (Random123/Philox/Threefry, 2011): función sin estado de (counter, key); el n-ésimo valor se calcula directamente, ideal para streams por entidad y paralelismo; pasan BigCrush. — [Random123](https://github.com/DEShawResearch/random123)†, [paper SC11](https://users.cs.utah.edu/~hari/teaching/bigdata/random123sc11.pdf)†
- *Time-slicing* probado: 1/30 de la población por día (CK3) — [Dev Diary 187](https://devtrackers.gg/crusader-kings/p/0fbce8e3-dev-diary-187-performance-optimization); `objects_per_update` + presupuesto de tiempo (STALKER/OpenXRay) — [código](https://raw.githubusercontent.com/OpenXRay/xray-16/dev/src/xrGame/alife_update_manager.cpp). **Ojo:** un corte por tiempo de reloj no es determinista.
- Hilos: KCD2 movió la IA (>10 ms) a un hilo y difiere operaciones a fases autorizadas; desventaja: el orden de operaciones. — [GDC 2026](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)
- Datos: deduplicar identificadores, estructuras mínimas, vectores de bits para precondiciones. — [GAIP2 c13](https://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter13_Optimizing_Practical_Planning_for_Game_AI.pdf), [GAIP3 c34](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter34_1000_NPCs_at_60_FPS.pdf)
- La simulación por eventos discretos (cola de prioridad) evita calcular entre eventos; hay variantes de cola (splay, skip list, calendar, ladder). — [Wikipedia: DES](https://en.wikipedia.org/wiki/Discrete-event_simulation)† (secundaria). En juegos, trabajo de *simulation level-of-detail* atribuido a Chenney usa eventos discretos para saltar el cómputo entre sucesos (visibilidad y tráfico). — [Simulation Level Of Detail](https://www.academia.edu/52854015/Simulation_Level_Of_Detail)†

### Inferences — arquitectura recomendada (propuesta propia)
Contexto del repo: sim estratégica seeded con mulberry32, 1 tick = 1 día, ~120 sitios, referencia Node y port C# con paridad bit a bit (el `Math.Pow` de .NET ya difería de V8). 50.000 NPC ≈ 400 por sitio.

1. **Módulo A-Life separado y aditivo**: lee el estado estratégico y le devuelve solo agregados/eventos definidos; con A-Life desactivado, las trazas actuales no cambian.
2. **Aritmética entera / fixed-point** (necesidades, opiniones, scores en 0..10.000). Curvas de utility como **LUT o lineales a trozos generadas una vez y versionadas como datos**, nunca `pow/exp/log` en runtime. Producto de considerations en enteros **reescalando tras cada multiplicación** con el mismo truncado en ambos lenguajes (con escala 10.000, cuatro factores sin reescalar ya superan 2^53). Evidencia local: según el README del repo, `Math.Pow` de .NET difiere de V8 en el último bit en 1.567 de 21.730 casos.
3. **RNG sin estado**: `hash(worldSeed, entityId, day, purposeId, drawIndex)` (preferir Threefry, de sumas/rotaciones/XOR, o un mezclador basado en `Math.imul`; Philox necesita la mitad alta de un producto 32×32, que JS no ofrece de forma nativa porque `Math.imul` solo devuelve los 32 bits bajos). No usar el stream global mulberry32: añadir o promover un NPC desplazaría todos los sorteos posteriores.
4. **Layout SoA**: arrays paralelos (ageDay, siteId, role, goal, nextWakeDay, needs[], traits), IDs densos con generación, relaciones en pool de tamaño fijo por NPC; typed arrays en Node y `Span<T>`/structs en C#.
5. **Scheduler**: *calendar queue* por día (`nextWakeDay`), orden dentro del día por (prioridad, entityId); más un barrido rotatorio `id % 30 == day % 30` para mantenimiento mensual. Presupuesto por **número de ítems**, nunca por tiempo de reloj.
6. **Catch-up analítico** para lo lineal/periódico: edad = day − birthDay; necesidad = f(last, rate, Δt); opinión con expiración; posición = f(rutina, hora). Para lo no lineal, eventos programados.
7. **Fases**: leer snapshot → decidir (paralelizable, sin escrituras) → ordenar intenciones por clave estable → aplicar. Conflictos resueltos por orden, no por llegada de hilo.
8. **El agregado manda; los individuos encarnan los flujos**: cuántos nacen, mueren, migran o se alistan se decide a nivel de cohorte/asentamiento; las decisiones individuales eligen *quién*, no *cuántos*. Así observar o *pinear* un NPC (conservar identidad y detalle) es neutro para la estrategia por construcción. Los detalles de promoción salen de hash(seed, npcId, "alibi"). El pin se guarda en el save como metadato; las intervenciones explícitas del jugador (matar, reclutar, comerciar) son comandos con día y secuencia y sí cambian el mundo. Coste de esta opción: las metas individuales solo alteran la estrategia mediante eventos definidos. Alternativa válida si se quiere más agencia: tratar "visto/pinned" como input grabado que puede influir en el mundo (replay determinista, pero el resultado depende de quién miró).
9. **Verificación**: hash por día del estado A-Life en ambas implementaciones (o decidir que A-Life exista solo en C#, lo que ahorra mucho trabajo de paridad — decisión del propietario).

Orden de magnitud (estimación, sin medir): 50.000/30 ≈ 1.700 mantenimientos + algunos miles de despertares por tick; debería caber en decenas de ms en un hilo. Prototipar y medir antes de fijar topes.

### Gaps
- No se encontraron fuentes primarias sobre determinismo entre V8 y .NET más allá de lo observado en el repo; la documentación de `System.Math` consultada no mostró la nota de precisión por plataforma ([Math class](https://learn.microsoft.com/en-us/dotnet/api/system.math?view=net-11.0)).
- Sin benchmarks publicados de ECS para simulación social de 50k NPC; sin fuente de juegos sobre fórmulas cerradas de catch-up.

## 7. Qué hace que el mundo se *sienta* vivo (y qué no se nota)

### Takeaway
Cuenta lo que el jugador puede percibir, recordar y atribuir a una intención: pocos individuos nombrados persistentes, consecuencias visibles y noticias; la complejidad interna no observable se pierde.

### Cited Findings
- Sylvester: "el valor de un juego está en el modelo mental que proyecta en la mente del jugador"; con demasiadas piezas, lo interesante "se pierde en el silicio". (2013, sigue siendo referencia) — [The Simulation Dream](https://www.gamedeveloper.com/design/the-simulation-dream). La *apophenia* (percibir intención donde no la hay) es clave; pocos personajes nombrados (tope ~12 colonos en RimWorld) permiten recordar historias. — [Stanford GDT](https://gdt.stanford.edu/how-do-you-create-apophenia/)†
- "La utilidad del detalle por NPC es inversamente proporcional al número de NPC"; el estado interno oculto frustraba a diseñadores y jugadores. — [GAIP3 c34](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter34_1000_NPCs_at_60_FPS.pdf)
- DF: operar al nivel de lo que ve el jugador o una capa por debajo; no crear "ruido sin valor". — [Adams, GAIP2 c41](https://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter41_Simulation_Principles_from_Dwarf_Fortress.pdf)
- Las rupturas más visibles: desapariciones, NPC congelados, vagar sin objetivo; la memoria del jugador determina cuáles importan. — [LOD Trader](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter14_Phenomenal_AI_Level-of-Detail_Control_with_the_LOD_Trader.pdf)
- Warhorse: el mundo completo simulado da NPC correctamente posicionados, consecuencias y un mundo donde "el jugador no es necesario"; "conocer la posición del NPC es clave". — [GDC 2026](https://media.gdcvault.com/gdc2026/Slides/Petr_Smrcek_SupportingThousandsOfNPCsInKingdomComeDeliveranceAndKingdomComeDeliverance2.pdf)
- Talk of the Town: la creencia falible con fuentes citables ("Gary me lo dijo anoche en el diner") da diálogo y juego; un modelo de flujo abstracto sería más barato pero perdería esa profundidad. — [GAIP3 c37](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter37_Simulating_Character_Knowledge_Phenomena_in_Talk_of_the_Town.pdf)
- Bethesda: según un titular que resume a un diseñador, Radiant AI es una inversión enorme y cada mejora la hace menos perceptible. — [frvr](https://frvr.com/blog/news/elder-scrolls-designer-explains-that-radiant-ai-is-an-enormous-investment-for-bethesda-but-every-improvement-actually-makes-it-less-noticeable-to-players/)†. El lead designer de Skyrim, Bruce Nesmith, habría sugerido que las rarezas de Oblivion eran lo que la hacía notar. — [PC Gamer](https://www.pcgamer.com/games/the-elder-scrolls/after-hearing-the-king-of-funny-elder-scrolls-clips-explain-how-oblivion-npcs-work-i-have-a-newfound-respect-for-elves-who-steal-food-when-theyre-hungry-and-husbands-who-fight-their-wives-dogs)†
- Nemesis: individuos procedurales con relaciones de largo plazo con el jugador. — [80.lv](https://80.lv/articles/gdc-helping-players-hate-or-love-their-nemesis)†
- Un paper de 2025 halló que coherencia/consistencia influye en la credibilidad percibida del NPC (indirecto; solo resumen). — [HAL](https://hal.science/hal-05365236v1/file/Breaking_expectations_article_accepted_HAL.pdf)†

### Inferences
- Invertir en: (1) nombres, cargos y linajes persistentes; (2) noticias/rumores generados del event log, con fuente y retraso por distancia; (3) huellas físicas (ruinas, refugiados, tumbas, precios); (4) NPC con objetivos que chocan con el jugador (rivales, deudas, venganzas); (5) respuestas a "¿por qué?" (causa registrada en cada evento).
- Probablemente no se nota: simulación intradía de gente no observada, necesidades fisiológicas finas, percepción offscreen, creencias individuales de desconocidos, LLM en NPC de fondo.
- Telemetría propia: registrar qué noticias se abren y qué NPC se consultan, y podar sistemas que nadie mira.

### Gaps
- No se encontró ningún estudio controlado sobre si los jugadores detectan rutinas offscreen o propagación de rumores, ni umbrales de detección.
- Temas pedidos con cobertura débil en estas notas: Radiant AI, Kenshi offscreen, Mount & Blade (batallas simuladas), tesis de Ryan (no leída), detalle interno de Versu/Prom Week/Ensemble, X4/Starsector/Zomboid. No buscado: charlas de AI and Games. Conviene una segunda pasada si la arquitectura depende de ellos.
