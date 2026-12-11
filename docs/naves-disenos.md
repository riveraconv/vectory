# VECTORY — Diseños de naves (casco y cabina)

Versión 2.0 · 2026-12-11 · Pone al día lo elegido. La v1.0 (2026-11-04) era de antes de los cascos y cabinas 3D, y usaba los nombres viejos (Interceptor = BLADE, Vanguard = HAMMER, Hoja = BLADE, Martillo = HAMMER).

Lienzo de la v1.0: **"VECTORY — Naves"** (https://claude.ai/artifact/5jM4zTQtPMVqRqEhS8P6UG), páginas **Cascos** y **Cabinas**. Son los diseños en líneas: la forma de cada nave sale de ahí, pero lo que se ve en el juego es lo de las tablas de abajo.

## Lo que hay en el juego

| Nave | Silueta (diseño en líneas) | Casco 3D | Cabina 3D | Specs |
|---|---|---|---|---|
| VECTOR (`ship_01`) | Nave original (referencia de equilibrio, solo interno) | **NOCTURNA**, estilo carreras, alas más cortas; 20 pinturas × con y sin librea | **Doble pantalla**, estilo carreras: `HULL STATUS` a la izquierda, velocidad y boost a la derecha; radar junto a `HULL STATUS` y minimapa junto a la velocidad | `cascos-3d-1-vector`, `cabinas-3d-1-vector` |
| BLADE (`ship_02`) | **E · HOJA**: cuña plana en flecha | **ASALTO**, estilo militar; 20 pinturas (camuflajes y lisas) × con y sin marcas | **Táctico** (disposición 4 · DEFINITIVA), estilo militar: pantallas bajas que sobresalen del salpicadero con visera, más el HUD de combate en el cristal | `cascos-3d-2-blade`, `cabinas-3d-2-blade` |
| HAMMER (`ship_03`) | **C · MARTILLO**: canard ancho en el morro | **MINERO**, estilo industrial, con compartimento del motor en el lomo, toberas y tuberías de Fundición, rejas laterales y escalerilla; 20 pinturas (algunas bicolor) × con y sin marcas de flota | **Colgante**, estilo industrial: pantallas CRT colgadas del techo, setas del boost y balizas | `cascos-3d-3-hammer`, `cabinas-3d-3-hammer` |

En las tres cabinas, desde dentro se ve **la copia del morro del casco 3D** (`cabinas-3d-4-morros`): VECTOR sin viga central en el cristal, BLADE con el cristal HUD más alto y los barrotes de su cúpula por dentro, y HAMMER sin la rejilla del parabrisas por fuera (las rejas laterales se quedan).

Reglas que siguen valiendo:

- **Cada nave con su estilo y su paleta propia** (VECTOR carreras, BLADE militar, HAMMER industrial), sin temática común.
- En cabina, **velocidad, boost y daño** van en el cuadro de mando, con una disposición distinta en cada nave. **Posición, vuelta y tiempos** siguen en las esquinas de la pantalla. La cámara exterior lleva siempre el HUD de pantalla.
- El ancho de colisión de cada nave sale de su forma real.

## Medidas de los diseños en líneas

| Nave | Largo | Envergadura | Semiancho geométrico | Toberas |
|---|---|---|---|---|
| BLADE (HOJA) | 8,8 m | 3,2 m | 1,6 m | 2 |
| HAMMER (MARTILLO) | 6,6 m | 5,0 m | 2,5 m | 2 |
| VECTOR | 7,2 m | 6,8 m | 3,4 m | 2 |

HAMMER tiene el punto más ancho **delante** (el canard) y BLADE **detrás** (las puntas en flecha).

## Historial de las cabinas

1. **2D (spec `naves-3b-cabinas`)**: VECTOR **Doble pantalla**, BLADE **Burbuja** y HAMMER **Búnker**, como capa 2D sobre la pantalla. Sustituidas por las 3D.
2. **3D**: cada una con su estilo realista y su cadena Blender → Godot. La de VECTOR parte de la Doble pantalla. La de BLADE parte de la Burbuja, pero con la disposición Táctico. La de HAMMER deja el Búnker por la Colgante.

## Opciones guardadas (no elegidas)

Se guardan por si se usan más adelante (otras naves, rivales, variantes).

**Siluetas de BLADE**
- A · DARDO: aguja larga sin alas, canards y estabilizadores cortos, 1 tobera. 9,6 m · semiancho 1,25 m.
- B · DELTA: fuselaje estrecho y ala delta muy barrida, 2 toberas juntas. 8,6 m · 2,3 m.
- C · AGUJA: sin alas horizontales, dos derivas altas inclinadas y quilla ventral. 9,6 m · 0,95 m.
- D · CATAMARÁN: dos cascos finos unidos por un ala, cápsula de cabina adelantada. 8,0 m · 1,6 m.

**Siluetas de HAMMER**
- A · BLOQUE: casco hexagonal corto y alto, alas cortas, 4 toberas en bloque 2×2. 7,0 m · 2,2 m.
- B · TRIMOTOR: tres motores grandes en triángulo, alas cortas caídas. 6,6 m · 2,1 m.
- D · ESCARABAJO: caparazón hexagonal con dos góndolas laterales. 6,2 m · 2,2 m.
- E · ARIETE: cuña baja que sube a un bloque trasero, 3 motores en fila. 7,0 m · 1,45 m.

Geometría exacta de las 11 siluetas: **`designs/naves-geometria.js`** (metros, morro hacia −Z, X a la derecha, Y arriba).

**Cabinas 2D de VECTOR**: CONSOLA, ARCO, YUGO y VISOR (código en `designs/cabinas-vector.js`, 1280×720). Las de BLADE y HAMMER se guardaron menos Cinta y Blindada.

**Cascos 3D**: las variantes no elegidas siguen en sus prototipos (`designs/casco-3d-vector.html`, `casco-3d-blade.html`, `casco-3d-hammer.html`). **Cabinas 3D**: las disposiciones no elegidas siguen en `designs/cabina-3d-blade.html` (1–3) y `designs/cabina-3d-hammer.html` (MANÓMETROS y OPERARIO).
