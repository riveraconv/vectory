# VECTORY — Catálogo de circuito

Estado a 2026-12-10. Índice de todas las piezas que puede llevar un circuito, cada una con su maqueta y su estado. Son **piezas predefinidas**: se diseñan una vez y se montan en cualquier circuito.

- Índice (página): https://claude.ai/artifact/4AWRHSvuUSJcPkRAEMhkb1
- Maqueta 1 · Suelo, pianos y barrera: https://claude.ai/artifact/2uRhkpM4ksmtCjNh8UeMpT
- Maqueta 2 · Meta y salida (meta, semáforo, parrilla y checkpoints): https://claude.ai/artifact/UZs3gvc9TnSMshrX8gk8gm
- Túnel · Paneles (maqueta de `circuito-tunel`): https://claude.ai/artifact/EyLoh1jBFkFrj59hjUL6s2
- Piezas en 3D: Suelo https://claude.ai/artifact/X8a1rqmhS8Tmn2dsB83JKz · Pianos https://claude.ai/artifact/F6Qk9bnCWfXoC3TTS9zHVa · Barrera https://claude.ai/artifact/598MKGPiMDdzGzHo1DGqn1 · Meta https://claude.ai/artifact/6zY1qNH23RLzXYnhEsLZTA · Semáforo https://claude.ai/artifact/Krg2gpDoKqB4hKN2GBJu1g · Parrilla https://claude.ai/artifact/36vz7ZdEUDer1a1gGYQzNH · Checkpoint https://claude.ai/artifact/ANhbXrouYJKp4UJ4Rs9xQn

## Cadena de trabajo (siempre igual)

Para cada pieza o grupo de piezas del catálogo, y **preguntando al usuario antes de cada paso**:

1. **Maqueta** nueva (o cambios en una que ya existe), con variantes y, si la pieza suena, el sonido en la misma maqueta.
2. **Pieza en 3D**: una ficha por pieza con la elegida, el visor (banco y pista) con el acabado previsto en Blender, medidas, alzado acotado, materiales `M_*`, animaciones y sonido, contrato del kit y JSON.
3. **Spec** con el proceso en Blender detallado, siguiendo la cadena de `circuito-suelo-pianos-barrera`: inventario → Blender → montaje → materiales y luz → reacciones (y sonido).
4. **Catálogo** al día: el índice (página) y esta copia.

**Orden de mando** en cada spec del catálogo: **1) la spec**, **2) las fichas «Pieza en 3D»**, **3) la maqueta**. Si algo no cuadra entre ellas, el agente avisa antes de seguir y, mientras, vale lo de más arriba.

## Reglas fijas

1. **Lo viejo se quita.** Cada pieza nueva sustituye a su versión hecha con líneas por código. Solo cambia lo visual.
2. **La física se queda.** Colisión, lógica (vueltas, sectores, salida) y eventos no se tocan. Las reacciones a la nave (chispas, marcas, destellos, sonidos, soplido de muros…) se **trasladan y se adaptan** a la pieza nueva.
3. **A medida de la física actual.** Pista de 40 m y cara interior de la barrera a 20,5 m del eje. Mover una colisión es una excepción que se avisa antes. La firma del trazado no cambia: récords y fantasmas siguen valiendo.
4. **Calidad máxima.** Blender: biseles con weighted normals, trim sheets, desgaste por zonas (máscaras de color de vértice) y luz incrustada en la geometría. Godot: PBR, SSR, SSAO/SSIL, ReflectionProbes, niebla volumétrica y glow. Luces reales solo donde importan (unas pocas OmniLight3D que se recolocan cerca de la nave, semáforo, meta); el resto, emisivo.
5. **Cada maqueta**: tramo de 40 m con niebla, ciudad y glow como en el juego, variantes para elegir y mezclar, vistas de persecución, cabina y pie de pista, y una nave con sus luces. Si la pieza suena, el sonido va en la misma maqueta.
6. **Pieza reutilizable**: script de Blender → `.glb` que Godot dobla por el marco de la pista (como el túnel) y que se declara en el `TrackDefinition` de cada circuito (las puntuales de meta, semáforo, parrilla y checkpoints se colocan solas).

## Decisiones

| Pieza | Estado | Elegido |
|---|---|---|
| Suelo de pista | En el juego (`circuito-suelo-pianos-barrera`) | **Aleatorio por carrera** entre **A · Composite mojado** (superficie continua casi negra, sin juntas, con charcos que reflejan; borde cian enrasado y pilotos azules en los carriles) y **Wipeout HD** (suelo B de la maqueta, continuo, sin juntas ni anclajes; borde blanco azulado). Los dos más claros y rugosos que en la maqueta (v1.2, decidido jugando). Con la losa (canto con línea naranja) igual para los dos |
| Pianos | En el juego (`circuito-suelo-pianos-barrera`) | **A · Rampa biselada**: placas de 2,5 m alternas naranja y grafito, con barniz, que suben a 13 cm hacia fuera; junta de luz entre placas que se enciende al pisarlas; vibración suave; sonido brrrr-rrr sordo al pisarlos. **Dentro de la pista, de 17,2 a 19,9 m**. Calculados por curvatura (vértice interior y salida exterior), retocables a mano |
| Barrera | En el juego (`circuito-suelo-pianos-barrera`) | **B · Paneles claros**, a **dos niveles** (v1.2): 2,96 m con labio superior, juntas cada 4 m con tornillos, franja azul en la junta entre niveles, pintura mate, ola de luz que sigue a la nave. Luces azules cada 24 m por lado, enfrentadas, todas encendidas (reales cerca de la nave, pintadas lejos), con parpadeo propio y estela hacia atrás a alta velocidad |
| Chevrons de curva | Dentro de la barrera B | Chevrons holográficos en la cara de la barrera exterior, en los tramos de `CurveWarnings`, que barren en el sentido de la marcha; en esos tramos la luz de la barrera es naranja |
| Meta | Spec hecha (`circuito-meta-salida`), pieza en 3D | **E · Torre voladiza**: torre de control clara a la derecha con ventanal, escalerilla y baliza naranja, y brazo en celosía de 50 m con pasarela que cruza la pista sin apoyo al otro lado, con marcador colgado (vuelta, posición, último tiempo y mejor vuelta). Destella al cruzar y la franja del brazo acompaña a la nave. Sonido **S2 · Arpegio largo** (no suena en la salida) y **soplo al pasar** |
| Semáforo | Spec hecha (`circuito-meta-salida`), pieza en 3D | **A · F1 clásico** rojo, colgado del brazo de la meta: 5 columnas de 2 luces con lentes, reflector y viseras; en la salida se apagan sin destello. **Cuenta en el marcador** de la meta (READY, 5-4-3-2-1, GO en cian). Sonido **1 · Pitidos** |
| Parrilla | Spec hecha (`circuito-meta-salida`), pieza en 3D | **F · Campo de fuerza**: barrera holográfica azul (#245BFF) de 5 × 2,2 m y 7 cm delante del morro de cada puesto, **sin número**, con emisor a ras de suelo; en el GO se deshace de arriba abajo y no vuelve. Sonido **3 · Pulso** |
| Checkpoints | Spec hecha (`circuito-meta-salida`), pieza en 3D | **J · Pórtico de autopista**: columnas en H y celosía con pasarela, tres carteles: nombre del circuito (ajustado al hueco), paso por el checkpoint (quién, sector y BETTER/WORSE con la diferencia) y `LAP n`. Sonido **3 · Telemetría** |
| Señal de cresta | Parcial | El tramo de barrera pasa a la franja en naranja con latido (spec de la barrera). Las balizas siguen de líneas, apoyadas en el labio de la barrera nueva; las nuevas, idea |
| Túnel · Paneles | Spec hecha (`circuito-tunel`) | Se repasará para pasarlo a material iluminado |
| Puente | Falta material | Diseño ya probado por el usuario; no está en `VECTORY components` ni en el repo |
| Balizas de cresta | Idea | Sustituyen a las de líneas de `elementos-circuito` |
| Paneles de frenada, balizas de vértice, escapatorias, estructura bajo la pista | Idea | — |
| Drones de TV, pantallas gigantes, gradas, torres de focos, patrocinadores, tráfico aéreo | Idea | Ambiente |

## Orden de specs

1. **Spec base del kit de circuito** (`circuito-kit-base`): cómo se hacen las piezas en Blender, cómo las dobla Godot por la pista, materiales PBR comunes y cómo se declaran en el `TrackDefinition`.
2. **Spec de suelo + pianos + barrera** (`circuito-suelo-pianos-barrera`) con lo elegido: qué se quita de lo viejo y qué efectos se trasladan.
3. **Spec de meta, semáforo, parrilla y checkpoints** (`circuito-meta-salida`), con sus sonidos.
4. El resto de piezas, una spec por elemento.

Ajustes (SETTINGS) se deja para cuando esté casi todo.
