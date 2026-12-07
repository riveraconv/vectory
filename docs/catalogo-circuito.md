# VECTORY — Catálogo de circuito

Estado a 2026-12-07. Índice de todas las piezas que puede llevar un circuito, cada una con su maqueta y su estado. Son **piezas predefinidas**: se diseñan una vez y se montan en cualquier circuito.

- Índice (página): https://claude.ai/artifact/4AWRHSvuUSJcPkRAEMhkb1
- Maqueta 1 · Suelo, pianos y barrera: https://claude.ai/artifact/2uRhkpM4ksmtCjNh8UeMpT
- Túnel · Paneles (maqueta de `circuito-tunel`): https://claude.ai/artifact/EyLoh1jBFkFrj59hjUL6s2

## Reglas fijas

1. **Lo viejo se quita.** Cada pieza nueva sustituye a su versión hecha con líneas por código. Solo cambia lo visual.
2. **La física se queda.** Colisión, lógica (vueltas, sectores, salida) y eventos no se tocan. Las reacciones a la nave (chispas, marcas, destellos, sonidos, soplido de muros…) se **trasladan y se adaptan** a la pieza nueva.
3. **A medida de la física actual.** Pista de 40 m y cara interior de la barrera a 20,5 m del eje. Mover una colisión es una excepción que se avisa antes. La firma del trazado no cambia: récords y fantasmas siguen valiendo.
4. **Calidad máxima.** Blender: biseles con weighted normals, trim sheets, desgaste por zonas (máscaras de color de vértice) y luz incrustada en la geometría. Godot: PBR, SSR, SSAO/SSIL, ReflectionProbes, niebla volumétrica y glow. Luces reales solo donde importan (unas pocas OmniLight3D que se recolocan cerca de la nave, semáforo, meta); el resto, emisivo.
5. **Cada maqueta**: tramo de 40 m con niebla, ciudad y glow como en el juego, variantes para elegir y mezclar, vistas de persecución, cabina y pie de pista, y una nave con sus luces.
6. **Pieza reutilizable**: script de Blender → `.glb` que Godot dobla por el marco de la pista (como el túnel) y que se declara en el `TrackDefinition` de cada circuito.

## Decisiones

| Pieza | Estado | Elegido |
|---|---|---|
| Suelo de pista | Spec hecha (`circuito-suelo-pianos-barrera`) | **Aleatorio por carrera** entre **A · Composite mojado** (paneles casi negros de 5 × 10 m con juntas hundidas y charcos que reflejan; borde cian enrasado y pilotos azules en los carriles) y **Wipeout HD** (suelo B de la maqueta: paneles gris de 4 × 4 m con anclajes, borde blanco azulado). Con la losa (canto con línea naranja) igual para los dos |
| Pianos | Spec hecha (`circuito-suelo-pianos-barrera`) | **A · Rampa biselada**: placas de 2,5 m alternas naranja y grafito, con barniz, que suben a 13 cm hacia fuera; junta de luz entre placas que se enciende al pisarlas; vibración suave. **Dentro de la pista, de 17,2 a 19,9 m**. Calculados por curvatura (vértice interior y salida exterior), retocables a mano |
| Barrera | Spec hecha (`circuito-suelo-pianos-barrera`) | **B · Paneles claros**: gris claro de 1,48 m con labio superior, juntas cada 4 m con tornillos, franja azul en el labio, ola de luz que sigue a la nave y luces reales azules cerca de la nave |
| Chevrons de curva | Spec hecha, dentro de la barrera B | Chevrons naranja `>>` en la cara de la barrera exterior, en los tramos de `CurveWarnings`, que barren en el sentido de la marcha. Sustituyen a los de líneas |
| Señal de cresta | Parcial | El tramo de barrera pasa a la franja del labio en naranja con latido (spec de la barrera). Las balizas, idea |
| Túnel · Paneles | Spec hecha (`circuito-tunel`) | Se repasará para pasarlo a material iluminado |
| Puente | Falta material | Diseño ya probado por el usuario; no está en `VECTORY components` ni en el repo |
| Meta, semáforo, parrilla, checkpoints, balizas de cresta | Idea | Sustituyen a los de líneas de `elementos-circuito` |
| Paneles de frenada, balizas de vértice, escapatorias, estructura bajo la pista | Idea | — |
| Drones de TV, pantallas gigantes, gradas, torres de focos, patrocinadores, tráfico aéreo | Idea | Ambiente |

Nota: los chevrons de la barrera B y los pianos A son naranjas; si junto carga, los chevrons pueden pasar a cian (se decide al probarlo, etapa 3 de la spec).

## Orden de specs

1. **Spec base del kit de circuito** (`circuito-kit-base`): cómo se hacen las piezas en Blender, cómo las dobla Godot por la pista, materiales PBR comunes y cómo se declaran en el `TrackDefinition`.
2. **Spec de suelo + pianos + barrera** (`circuito-suelo-pianos-barrera`) con lo elegido: qué se quita de lo viejo y qué efectos se trasladan.
3. El resto de piezas, una spec por elemento.

Ajustes (SETTINGS) se deja para cuando esté casi todo.
