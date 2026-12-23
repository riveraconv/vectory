# VECTORY — Catálogo de circuito

Estado a 2026-12-22. Índice de todas las piezas que puede llevar un circuito, cada una con su maqueta y su estado. Son **piezas predefinidas**: se diseñan una vez y se montan en cualquier circuito.

- Índice (página): https://claude.ai/artifact/4AWRHSvuUSJcPkRAEMhkb1
- Maqueta 1 · Suelo, pianos y barrera: https://claude.ai/artifact/2uRhkpM4ksmtCjNh8UeMpT
- Maqueta 2 · Meta y salida (meta, semáforo, parrilla y checkpoints): https://claude.ai/artifact/UZs3gvc9TnSMshrX8gk8gm
- Maqueta 3 · Señal de cresta: https://claude.ai/artifact/BqGYjfB4BceXe58UvfvExD
- Maqueta 4 · Túnel 2.0 (5 variantes, con sonido): https://claude.ai/artifact/Jo6Qfd1EeERnzy3WLAYA2M
- Maqueta 5 · Luz base y escenografía: https://claude.ai/artifact/Ggdq25toZx7Fic6vV3DQBi
- Maqueta 6 · Postes de luz: https://claude.ai/artifact/E2EPR3TLpBGtDXAQLBYySC
- Maqueta 7 · Luz sobre naves y suelo: https://claude.ai/artifact/UDwmE8WqhP73cuR2P7U5WC
- Atmósfera: https://claude.ai/artifact/EzXV8ZwgVnYt7FvW7mhBhn
- Túnel · Paneles (maqueta vieja de `circuito-tunel`, sustituida): https://claude.ai/artifact/EyLoh1jBFkFrj59hjUL6s2
- Piezas en 3D: Suelo https://claude.ai/artifact/X8a1rqmhS8Tmn2dsB83JKz · Pianos https://claude.ai/artifact/F6Qk9bnCWfXoC3TTS9zHVa · Barrera https://claude.ai/artifact/598MKGPiMDdzGzHo1DGqn1 · Meta https://claude.ai/artifact/6zY1qNH23RLzXYnhEsLZTA · Semáforo https://claude.ai/artifact/Krg2gpDoKqB4hKN2GBJu1g · Parrilla https://claude.ai/artifact/36vz7ZdEUDer1a1gGYQzNH · Checkpoint https://claude.ai/artifact/ANhbXrouYJKp4UJ4Rs9xQn · Túnel B https://claude.ai/artifact/1f5yULgHjGKfCdmgqn3Z8d · Postes https://claude.ai/artifact/4c152mdyAxRScAZg8pgxRd

## Cadena de trabajo (siempre igual)

Para cada pieza o grupo de piezas del catálogo, y **preguntando al usuario antes de cada paso**:

1. **Maqueta** nueva (o cambios en una que ya existe), con variantes y, si la pieza suena, el sonido en la misma maqueta.
2. **Pieza en 3D**: una ficha por pieza con la elegida, el visor (banco y pista) con el acabado previsto en Blender, medidas, alzado acotado, materiales `M_*`, animaciones y sonido, contrato del kit y JSON.
3. **Spec** con el proceso en Blender detallado, siguiendo la cadena de `circuito-suelo-pianos-barrera`: inventario → Blender → montaje → materiales y luz → reacciones (y sonido). Desde el túnel 2.0, con el **reparto por subagentes** (Allan, Tresde, Kody, Texter, Quax).
4. **Catálogo** al día: el índice (página) y esta copia.

Las piezas que son **holograma puro** (sin nada que modelar, como la señal de cresta) se saltan la ficha y la etapa de Blender: sus medidas y su JSON van en la spec.

**Orden de mando** en cada spec del catálogo: **1) la spec**, **2) las fichas «Pieza en 3D»**, **3) la maqueta**. Si algo no cuadra entre ellas, el agente avisa antes de seguir y, mientras, vale lo de más arriba.

## Reglas fijas

1. **Lo viejo se quita.** Cada pieza nueva sustituye a su versión hecha con líneas por código. Solo cambia lo visual.
2. **La física se queda.** Colisión, lógica (vueltas, sectores, salida) y eventos no se tocan. Las reacciones a la nave (chispas, marcas, destellos, sonidos, soplido de muros…) se **trasladan y se adaptan** a la pieza nueva.
3. **A medida de la física actual.** Pista de 40 m y cara interior de la barrera a 20,5 m del eje. Mover una colisión es una excepción que se avisa antes. La firma del trazado no cambia: récords y fantasmas siguen valiendo.
4. **Calidad máxima.** Blender: biseles con weighted normals, trim sheets, desgaste por zonas (máscaras de color de vértice) y luz incrustada en la geometría. Godot: PBR, SSR, SSAO/SSIL, ReflectionProbes, niebla volumétrica y glow. Luces reales solo donde importan (unas pocas OmniLight3D que se recolocan cerca de la nave, semáforo, meta); el resto, emisivo.
5. **Cada maqueta**: tramo de 40 m con niebla, ciudad y glow como en el juego, variantes para elegir y mezclar, vistas de persecución, cabina y pie de pista, y una nave con sus luces. Si la pieza suena, el sonido va en la misma maqueta.
6. **Pieza reutilizable**: script de Blender → `.glb` que Godot dobla por el marco de la pista y que se declara en el `TrackDefinition` de cada circuito (las puntuales de meta, semáforo, parrilla, checkpoints y cresta, y el túnel por la lista `Tunnels`, se colocan solas).
7. **Colores de luz, los del juego.** Los de las maquetas y fichas son aproximados: en Godot salen de `Palette` y se igualan a lo que ya hay en pista.

## Decisiones

| Pieza | Estado | Elegido |
|---|---|---|
| Suelo de pista | En el juego (`circuito-suelo-pianos-barrera`) | **Aleatorio por carrera** entre **A · Composite mojado** (superficie continua casi negra, sin juntas, con charcos que reflejan; borde cian enrasado y pilotos azules en los carriles) y **Wipeout HD** (suelo B de la maqueta, continuo, sin juntas ni anclajes; borde blanco azulado; con los mismos pilotos de carril azules que el A, spec `circuito-pilotos-wipeout`). Los dos más claros y rugosos que en la maqueta (v1.2, decidido jugando). Con la losa (canto con línea naranja) igual para los dos |
| Pianos | En el juego (`circuito-suelo-pianos-barrera`) | **A · Rampa biselada**: placas de 2,5 m alternas naranja y grafito, con barniz, que suben a 13 cm hacia fuera; junta de luz entre placas que se enciende al pisarlas; vibración suave; sonido brrrr-rrr sordo al pisarlos. **Dentro de la pista, de 17,2 a 19,9 m**. Calculados por curvatura (vértice interior y salida exterior), retocables a mano |
| Barrera | En el juego (`circuito-suelo-pianos-barrera`) | **B · Paneles claros**, a **dos niveles** (v1.2): 2,96 m con labio superior, juntas cada 4 m con tornillos, franja azul en la junta entre niveles, pintura mate, ola de luz que sigue a la nave. La franja alumbra el panel, el borde del suelo y los pianos con una luz continua, naranja en curvas y crestas (`circuito-postes` 10.1; las luces redondas cada 24 m, quitadas en 0.46.3) |
| Chevrons de curva | Dentro de la barrera B | Chevrons holográficos en la cara de la barrera exterior, en los tramos de `CurveWarnings`, que barren en el sentido de la marcha; en esos tramos la luz de la barrera es naranja |
| Meta | En el juego (`circuito-meta-salida`), pieza en 3D | **E · Torre voladiza**: torre de control clara a la derecha con ventanal, escalerilla y baliza naranja, y brazo en celosía de 50 m con pasarela que cruza la pista sin apoyo al otro lado, con marcador colgado (vuelta, posición, último tiempo y mejor vuelta). Destella al cruzar y la franja del brazo acompaña a la nave. Sonido **S2 · Arpegio largo** (no suena en la salida) y **soplo al pasar** |
| Semáforo | En el juego (`circuito-meta-salida`), pieza en 3D | **A · F1 clásico** rojo, colgado del brazo de la meta: 5 columnas de 2 luces con lentes, reflector y viseras; en la salida se apagan sin destello. **Cuenta en el marcador** de la meta (READY, 5-4-3-2-1, GO en cian). Sonido **1 · Pitidos** |
| Parrilla | En el juego (`circuito-meta-salida`), pieza en 3D | **F · Campo de fuerza**: barrera holográfica azul (#245BFF) de 5 × 2,2 m y 7 cm delante del morro de cada puesto, **sin número**, con emisor a ras de suelo; en el GO se deshace de arriba abajo y no vuelve. Sonido **3 · Pulso** |
| Checkpoints | En el juego (`circuito-meta-salida`), pieza en 3D | **J · Pórtico de autopista**: columnas en H y celosía con pasarela, tres carteles: nombre del circuito (ajustado al hueco), paso por el checkpoint (quién, sector y BETTER/WORSE con la diferencia) y `LAP n`. Sonido **3 · Telemetría** |
| Señal de cresta | En el juego (`circuito-cresta`) | **E · Reactiva**: franja holográfica naranja (#FF9D32) de dos filas de chevrons que apuntan hacia arriba, en el **labio** de cada cresta, de lado a lado sin tocar la barrera (de 0,35 a 1,91 m), sin colisión. Seguidilla del centro a las barreras que acelera al acercarte (0,5 → 2,4 barridos/s); al cruzarla cualquier nave, destello y onda desde su punto. Sonido **7 · Stab de sinte** al cruzarla tú. Se queda el tramo naranja con latido de la barrera B. Holograma puro: **sin pieza de Blender ni ficha** «Pieza en 3D». Sustituye a las balizas de líneas |
| Túnel | En el juego (`circuito-tunel-wipeout`, 0.43.0), pieza en 3D | **B · Wipeout blanco**: sección facetada de 44 × 14,8 m, paneles blancos lacados con barniz y juntas negras, tapas de registro y placa de sector; líneas de luz (el azul de la barrera del juego, `KitBarrierGlow`) en las 7 aristas con cometas que corren hacia delante y línea del techo que late; marco negro cada 24 m; boca blanca con collar y filo de luz, **sin rótulo** (decisión del usuario); balizas sobre la barrera que corren hacia la boca; 8 luces reales dentro que siguen a la nave, sondas de reflejo y ambiente que baja dentro. Sonido: el de `sonido-9` con el techo de la pieza (14,8 m). Sustituye al túnel de paneles, ya borrado del repo. **A · Cuadernas** y **E · Galería**, guardadas en la maqueta para más adelante |
| Luz base y escenografía | En el juego (`circuito-luz-ambiente`) | **5 ambientaciones**, elegidas en SELECT CIRCUIT (`CONDITIONS`) o sorteadas con RANDOM (50 % noche / 50 % día; dentro, cualquiera igual de probable): noche despejada, noche con lluvia (suelos mojados), día con bruma ámbar (Blade Runner), día limpio (Wipeout) y atardecer. Cada una con cielo y nubes, sol o luna con sombras, ambiente, niebla, exposición, glow, factor de las luces de pista y de las ventanas y neones de la ciudad. **Ciudad B · Sólida** (retranqueos, azoteas, antenas con baliza roja, ventanas que se encienden de noche, neones), haces de anclaje y polvo de luz. **Sin rejilla del abismo** |
| Atmósfera | En el juego (`circuito-atmosfera`) | Capa sobre las **5 ambientaciones**, con valores propios en cada una: **exposición y ambiente** más bajos, **etalonaje con LUT** (también en la cabina 3D), **viñeta** siempre puesta y **grano** fino (FILM GRAIN en SETTINGS), y **niebla de altura** colgada de la cota más baja del trazado: la ciudad se hunde en el manto y la pista nunca entra. Sin niebla volumétrica |
| Postes de luz | En el juego (`circuito-postes`, 0.46.3), pieza en 3D | Cuatro tipos en el kit, **uno solo por circuito** (`PostStyle` en su `TrackDefinition`; por defecto **A**): **A · Mástil voladizo** (13 m, brazo de 6,8 m, luminaria LED con filo azul), **B · Pórtico de luz** (cruza la pista a 11 m, cada 120 m), **C · Columna halo** (9 m inclinada, anillo de luz) y **E · Brazo LED** (sobre el labio de la barrera, brazo único inclinado con la luz en una tira a lo largo). A, B y C van colgados del canto de la losa con una **ménsula**. Reparto automático: exterior de las curvas cada 30 m, rectas cada 60 m alternando lados; nada en túneles (ni a < 40 m de sus bocas), junto a la meta o los checkpoints, ni en la zona de un salto. 6 luces reales alrededor de tu nave (2 con sombra), el resto charco de luz pintado, y haz sutil según la ambientación. **D · Torre de focos**, descartada |
| Luz sobre naves | En el juego (`circuito-luz-naves`, 0.47.4) | Los **cascos**, el tuyo y los de los rivales, reciben el sol o la luna de cada ambientación, los postes, el labio de la barrera (discreto en los rivales) y el destello de los choques. **Sombra de contacto marcada** con la silueta de cada nave. La **cabina 3D** nota al pasar los postes, el túnel y el labio; su ambiente, sus reflejos y su luz principal no cambian. La luz de las naves en pista, los faros y el freno ya estaban en el juego (`efectos-8`, etapa 3) |
| Puente | Falta material | Diseño ya probado por el usuario; no está en `VECTORY components` ni en el repo |
| Paneles de frenada, balizas de vértice, escapatorias, estructura bajo la pista | Idea | — |
| Drones de TV, pantallas gigantes, gradas, torres de focos, patrocinadores, tráfico aéreo | Idea | Ambiente |

## Orden de specs

1. **Spec base del kit de circuito** (`circuito-kit-base`): cómo se hacen las piezas en Blender, cómo las dobla Godot por la pista, materiales PBR comunes y cómo se declaran en el `TrackDefinition`. Hecha.
2. **Spec de suelo + pianos + barrera** (`circuito-suelo-pianos-barrera`) con lo elegido: qué se quita de lo viejo y qué efectos se trasladan. Hecha.
3. **Spec de meta, semáforo, parrilla y checkpoints** (`circuito-meta-salida`), con sus sonidos. Hecha.
4. **Spec de la señal de cresta** (`circuito-cresta`), con su sonido. Hecha.
5. **Spec del túnel 2.0** (`circuito-tunel-wipeout`), con el cambio de `sonido-9` (v1.3). Hecha.
6. **Iluminación genérica**, en tres specs: `circuito-luz-ambiente` (ambientaciones, sorteo, ciudad B; hecha, con su capa `circuito-atmosfera`, también hecha), `circuito-postes` (Blender de los 4 tipos, reparto y luz; **hecha**) y `circuito-luz-naves` (casco y cabina con la luz del circuito, sombra de contacto; **hecha**).
7. El resto de piezas, una spec por elemento.

Ajustes (SETTINGS) se deja para cuando esté casi todo.
