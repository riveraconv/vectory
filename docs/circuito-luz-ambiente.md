# VECTORY — Spec: Circuito · Luz base y escenografía (ambientaciones)

Versión 1.1 · 2026-12-11 · Estado: **definido, listo para implementar paso a paso**

> v1.1: en RACE y TIME TRIAL la ambientación **se elige en SELECT CIRCUIT** (sección 2.4); el sorteo queda como opción RANDOM.

Primera de las tres specs de la **iluminación genérica** del catálogo de circuito. Las otras dos son `circuito-postes` (los postes de luz del kit) y `circuito-luz-naves` (la luz del circuito sobre cascos y cabinas, y la sombra de contacto). Esta va primero porque las otras dos se ajustan sobre su luz.

Esta spec convierte el fondo de color fijo de la carrera en **5 ambientaciones** de día y de noche, que se eligen en SELECT CIRCUIT o se sortean (RANDOM), cada una con cielo, sol o luna, sombras, luz ambiente, niebla y reflejos. Además pone la **escenografía**: una megaciudad sólida bajo el circuito, haces de anclaje y polvo de luz.

- **Maqueta**: `designs/circuito-luz-ambiente.html` (maqueta 5 del catálogo, «VECTORY · Luz base y escenografía»). Tiene la tabla de valores y el JSON de cada ambientación. Si algo de aquí choca con la maqueta, **manda la maqueta** en lo visual y esta spec en lo técnico.
- **Se apoya en**: `selector-circuito` (fila nueva de la sección 2.4), `circuito-kit-base` (4.2 uniformes globales, 4.3 `TrackRenderProfile`, 4.4 `TrackLightPool`), `circuito-suelo-pianos-barrera` (humedad y suelo), `circuito-tunel-wipeout` (`TunnelEnvironment`).
- **Sustituye** a `escenografia.md` v1.0, que era la ciudad de líneas y nunca se implementó. Esa spec queda **obsoleta**: se marca así en su cabecera, pero no se borra.
- **Rama**: `feature/track-ambience`, que sale de `develop`. Versión: sube el **segundo número** (de 0.43.x a 0.44.0) en la etapa 1.

---

## 0. Decisiones del usuario (no se discuten en la implementación)

| Tema | Decisión |
|---|---|
| Ambientaciones | **Las 5 entran en el sorteo**: noche despejada (`n1`), noche con lluvia (`n2`), día con bruma ámbar tipo Blade Runner (`d1`), día limpio tipo Wipeout (`d2`) y atardecer (`d3`) |
| Elección | En **RACE y TIME TRIAL** se elige en **SELECT CIRCUIT**, la misma pantalla donde se elige el circuito, entre **DAY** (`d2`), **SUNSET** (`d3`), **NIGHT** (`n1`), **HAZE** (`d1`) y **RAIN** (`n2`) (sección 2.4) |
| Sorteo | Opción **RANDOM** del mismo selector: **50 % noche / 50 % día** y, dentro de cada mitad, cualquier variante igual de probable. **RANDOM es la opción por defecto** la primera vez (propuesta; el usuario puede cambiarla) |
| Ciudad | **B · Sólida**: edificios con volumen, retranqueos, máquinas en las azoteas, antenas con baliza roja, ventanas que se encienden de noche y neones. La A (líneas) y la C (sólida con aristas) se descartan |
| Rejilla del abismo | **Fuera**: no se hace |
| Capas que sí van | Megaciudad, haces de anclaje, polvo de luz, nubes, estrellas (solo de noche) y lluvia (solo en `n2`) |
| Calidad | HD y espectacular, sin bajar nada respecto a la maqueta; la calidad se gana con rendimiento (sección 7), no recortando |

## 1. Qué hay hoy (para el inventario de la etapa 0)

Según el historial, hay que **confirmarlo en el inventario**:

- La carrera usa `WorldStyle`, un `WorldEnvironment` común con el menú: **fondo de color**, glow y **sin tonemap** (render lineal).
- La **luz ambiente** de la carrera la pone `ShipHull3D.SetUpWorldReflections`: el panorama de BLADE como cielo solo para reflejos, más el hemisferio.
- `TrackRenderProfile` tiene SSR, SSAO, SSIL y sondas de reflejo cada 250 m, y la **niebla volumétrica montada pero apagada**, a la espera de esta spec.
- **No hay luz direccional** de mundo: los cascos tienen su `HullLightRig` (3 direccionales en las capas 11 y 12) y la pista vive de su emisión y del `TrackLightPool`.
- `vectory_wetness` ya existe como global (de 0 a 1).
- `TunnelEnvironment` baja la luz ambiente y el cielo dentro del túnel.

**El inventario tiene que listar**, antes de tocar nada: dónde se crea cada `Environment` y `WorldEnvironment` (carrera, menú, selector, holograma), quién escribe `ambient_light` y `sky`, qué materiales de la carrera siguen siendo `unshaded`, y qué cambia si la carrera pasa a tener tonemap (sección 4.4).

## 2. Las ambientaciones como datos

### 2.1 Recurso `TrackAmbience`

Hay un `.tres` por ambientación en `res://circuits/ambience/` (`n1_clear_night.tres`, `n2_rain_night.tres`, `d1_amber_haze.tres`, `d2_clear_day.tres`, `d3_sunset.tres`). Cada uno lleva los valores de partida de la maqueta, en la tabla 2.2:

| Campo | Para qué |
|---|---|
| `Id`, `Name`, `IsNight` | Identidad y en qué mitad del sorteo va |
| `SkyTop`, `SkyHorizon`, `SkyBottom` | Degradado del cielo (sRGB) |
| `SunElevationDeg`, `SunAzimuthDeg`, `SunColor`, `SunEnergy`, `SunDiscSize`, `SunGlow` | Sol o luna: dirección, color, fuerza, disco y halo |
| `Clouds`, `CloudColor` | Cantidad (0–1) y color de las nubes |
| `AmbientSky`, `AmbientGround`, `AmbientEnergy` | Luz ambiente (hemisferio: arriba / abajo) |
| `FogColor`, `FogBegin`, `FogEnd` | Niebla de profundidad, en metros |
| `Exposure`, `Glow` | Exposición y fuerza del glow (ver 4.4) |
| `TrackLights` | Multiplicador de las luces de la pista: emisión y luces reales |
| `CityWindows`, `CityNeons` | Factor de ventanas encendidas y de neones |
| `DustColor`, `DustOpacity` | Color y opacidad del polvo de luz |
| `Stars`, `Rain`, `Wet` | Estrellas, lluvia y suelo mojado (0/1) |

### 2.2 Valores de partida (de la maqueta)

| | n1 · Noche despejada | n2 · Noche con lluvia | d1 · Bruma ámbar | d2 · Día limpio | d3 · Atardecer |
|---|---|---|---|---|---|
| Cielo arriba / horizonte / abajo | `#04060C` / `#3A2210` / `#0A0809` | `#07090E` / `#2B2430` / `#0A0A0D` | `#5A3B22` / `#D9903F` / `#4A2C16` | `#1F5FCF` / `#CFE8FF` / `#7F9AB8` | `#1B2550` / `#FF7B3A` / `#2A1630` |
| Sol / luna (elev. · rumbo) | luna 38° · 140° | luna 40° · 140° | sol 18° · 200° | sol 58° · 120° | sol 5° · 250° |
| Color · energía (maqueta) | `#9FB4FF` · 0,35 | `#8090B0` · 0,08 | `#FFB463` · 2,4 | `#FFF4E2` · 3,4 | `#FF8A45` · 2,2 |
| Nubes | 18 % `#20160F` | 95 % `#15161D` | 35 % `#C98A4A` | 40 % `#FFFFFF` | 55 % `#FF9A6A` |
| Ambiente arriba / abajo · energía | `#1B2340` / `#2A1608` · 0,4 | `#1C2232` / `#20140C` · 0,32 | `#D89A55` / `#3A2414` · 0,7 | `#A8D0FF` / `#4D525C` · 0,9 | `#6F5FA8` / `#3A1E22` · 0,5 |
| Niebla · de → a | `#1D120A` · 150 → 2.300 m | `#15161C` · 60 → 1.100 m | `#B87A3E` · 60 → 1.300 m | `#B7D3EE` · 500 → 4.200 m | `#7A4048` · 220 → 2.800 m |
| Exposición · glow (maqueta) | 1,05 · 0,95 | 1,1 · 1,15 | 0,85 · 0,45 | 1,0 · 0,22 | 1,0 · 0,8 |
| Luces de pista | × 1 | × 1,1 | × 0,45 | × 0,35 | × 0,7 |
| Ventanas · neones | × 1 · × 1 | × 1 · × 1,15 | × 0,12 · × 0,35 | × 0 · × 0,15 | × 0,35 · × 0,7 |
| Polvo | `#9EEFFF` 55 % | `#BFD8FF` 22 % | `#FFC890` 70 % | `#FFFFFF` 12 % | `#FFB37A` 50 % |
| Estrellas · lluvia · mojado | sí · no · no | no · sí · sí | no · no · no | no · no · no | no · no · no |

- **Las energías de la maqueta no se copian tal cual.** three.js divide la luz difusa entre π y Godot no; además, el ACES de three.js no es el de Godot (en las cabinas, 1,05 en la maqueta acabó en 1,75 en Godot). Se calibran **contra la maqueta midiendo zonas**, como ya se hizo con las cabinas, y los valores finales se apuntan en el historial.
- Los colores sí se copian tal cual. Si alguno ya existe en `Palette`, se usa el de `Palette`.

### 2.3 Sorteo: `AmbiencePicker` (puro, con tests)

Solo se usa cuando en SELECT CIRCUIT está elegido **RANDOM**.


- `Pick(Random, IReadOnlyList<TrackAmbience> permitidas)`: primero noche o día al 50 %, y luego una de esa mitad con la misma probabilidad. Si una mitad queda vacía, sale de la otra.
- `TrackDefinition` gana un campo opcional **`Ambiences`**, la lista de ambientaciones permitidas en ese circuito. **Vacía = las 5.** Así un circuito futuro puede quedarse sin lluvia, por ejemplo.
- La ambientación (elegida o sorteada) se fija **una vez al montar la carrera**, antes de crear las sondas de reflejo (que se actualizan una vez) y antes de que arranque la cuenta atrás.
- **Depuración**: una opción en el Inspector de `Track` (`ForceAmbience`) para fijar una ambientación, por encima de lo elegido en el menú. Las pruebas y las comparaciones al píxel la usan.

### 2.4 Elegirla en SELECT CIRCUIT

- **Dónde**: en el panel de telemetría de `CircuitSelectScreen` (spec `selector-circuito`), una fila nueva **`CONDITIONS`** encima de las opciones (SHIP SELECTION / BACK), con el estilo de la lista de opciones: `CONDITIONS   ‹ NIGHT ›`.
- **Valores, en este orden**: `RANDOM`, `DAY`, `SUNSET`, `NIGHT`, `HAZE`, `RAIN`. Los textos van en inglés, como el resto de los menús.
- **Qué ambientación es cada una**: `DAY` = `d2` día limpio, `SUNSET` = `d3` atardecer, `NIGHT` = `n1` noche despejada, `HAZE` = `d1` bruma ámbar y `RAIN` = `n2` noche con lluvia. Va en un mapa (`AmbienceChoice` → id del `.tres`), no repartido por el código.
- **Navegación**: la fila entra en la selección con W/S y ↑/↓. Cuando está seleccionada, **A/D, ←/→ y la rueda** cambian el valor, dando la vuelta, y el clic en `‹ ›` también. Lo que hoy hagan A/D y ←/→ con el circuito se mantiene **cuando la fila no está seleccionada**. Si hoy cambian el circuito siempre, el inventario lo dice y se propone cómo resolverlo antes de tocarlo.
- **Circuitos con lista `Ambiences`**: solo salen las opciones permitidas, más RANDOM. Si la opción guardada no vale en ese circuito, se pasa a RANDOM.
- **Vista previa**: la miniatura 3D del circuito y el fondo de la pantalla **no cambian** con la elección, porque es solo texto. Si el usuario quiere que la miniatura tome el color de la ambientación, se hace aparte.
- **Datos**: `GameSession` gana `Ambience` (la opción elegida). La carrera la lee al montar: si es RANDOM, sortea con `AmbiencePicker`; si no, usa esa.
- **Se recuerda**: la última opción por modo (RACE y TIME TRIAL por separado) se guarda en el mismo archivo de ajustes que la nave y la pintura.
- **Pausa y resultados**: REINTENTAR repite la **misma** ambientación que había, también si era RANDOM, para no cambiar las condiciones a mitad de un intento. Volver al menú y entrar otra vez con RANDOM sortea de nuevo.
- **Récords y fantasma**: no se separan por ambientación. El fantasma de TIME TRIAL se ve en cualquier ambientación.
- **Resultados** (opcional, si es barato): la ambientación de la carrera en pequeño junto al circuito, por ejemplo `NIGHT`.
- El fantasma, los récords y la física **no dependen** de la ambientación.

## 3. Cielo, sol y luna

### 3.1 Cielo: `ambience_sky.gdshader` (`shader_type sky`)

Es el mismo cielo de la maqueta:

- Degradado: arriba, horizonte y abajo, más una banda de brillo en el horizonte (`horizonte × 0,22 · e^(−16·|h|)`).
- **Disco y halo** del sol o la luna, siguiendo `LIGHT0_DIRECTION`: disco `pow(d, 900 / tamaño) × 14`, halo `pow(d, 14) × 0,55 × glow + pow(d, 3) × 0,12 × glow`.
- **Nubes**: fbm de 5 octavas proyectado en el plano del cielo, `d.xz / (h + 0,07)`, que se desplaza despacio con `vectory_time` (se congela en pausa). Se iluminan del lado del sol.
- Las **estrellas** van aparte (sección 5.4) para que no tiemblen.
- El cielo es el **fondo** de la carrera y la **fuente de reflejos** y de luz ambiente (sección 4.2).

### 3.2 Sol o luna: una `DirectionalLight3D` de mundo

- Dirección, color y energía de la ambientación.
- **Sombras**: PSSM de 2 cortes, con el lejano a unos 300 m. Las sombras se ven sobre todo de día: en `d2` duras y en `d3` larguísimas. Se ajusta en la etapa 1 hasta que la barrera, los postes (cuando lleguen) y las naves den una sombra limpia sin dientes de sierra.
- **Capas** (`light_cull_mask`): pista, kit, ciudad y túnel. **Los cascos y las cabinas quedan fuera en esta spec**: siguen con su `HullLightRig`. Meter la luz del mundo en los cascos es cosa de `circuito-luz-naves`; aquí no se toca su aspecto.
- **Dentro del túnel**, el sol se apaga en rampa con la `u` de `TunnelEnvironment`, por un factor `(1 − 0,95·u)`, como en la maqueta.

## 4. Entorno de la carrera

### 4.1 Separar la carrera del menú

`WorldStyle` es común a la carrera y al menú. La carrera pasa a tener **su propio `Environment`** (cielo, niebla, ambiente, exposición), y el menú, el selector y el holograma se quedan **exactamente como están**. Si el inventario muestra que separarlo rompe algo, se avisa antes.

### 4.2 Luz ambiente y reflejos

- `ambient_light_source = Sky`, con el color y la energía de la ambientación (hemisferio arriba / abajo). Si Godot no deja dar dos colores, se usa el cielo con su degradado y se ajusta la energía.
- `reflected_light_source = Sky`.
- Las **sondas de reflejo** (cada 250 m) se actualizan una vez **después** de poner la ambientación, para que el suelo mojado refleje este cielo.
- `ShipHull3D.SetUpWorldReflections` (panorama de BLADE) **no se toca en esta spec**. Los cascos siguen reflejando lo de siempre, y pasar a reflejar el cielo de la ambientación va con `circuito-luz-naves`. Si el panorama y el cielo nuevo chocan (por ejemplo, porque `SetUpWorldReflections` pisa el cielo de la carrera), se avisa.
- `TunnelEnvironment` sigue bajando ambiente y cielo dentro del túnel, pero ahora sobre los valores de la ambientación.

### 4.3 Niebla

- **Niebla de profundidad**, del color de la ambientación y de `FogBegin` a `FogEnd`, como en la maqueta.
- La **volumétrica** de `TrackRenderProfile` se queda **apagada** en esta spec; la usará `circuito-postes` para los haces, si hace falta. Encenderla aquí cambia todo el aspecto y sube el coste.
- La niebla afecta a la ciudad, al kit y a la pista, y no al cielo (el cielo ya lleva el horizonte).
- La niebla tiene que **comerse la ciudad lejana** igual que en la maqueta; en `d1` y `n2` es muy cerrada a propósito.

### 4.4 Tonemap y exposición: **se avisa antes de dejarlo puesto**

La carrera hoy va **sin tonemap**. Con un sol de día, sin tonemap se queman el cielo, la barrera clara y el túnel blanco. Se hace así:

1. Se prueba **ACES** (o el de Godot más parecido) con la `Exposure` de cada ambientación, **solo en el `Environment` de carrera**.
2. Se comparan al píxel las piezas actuales en `n1` (que debe parecerse a cómo se ve hoy): emisión de la barrera, pilotos, borde, meta, semáforo, cresta, túnel y HUD 3D de cabina.
3. **Se enseñan al usuario capturas de antes y después**, y no se deja puesto hasta que dé el visto bueno. Si el tonemap cambia mucho los neones o los naranjas (el borde de las bocas ya se recortaba a amarillo), se ajusta la emisión de esas piezas o se propone otra vía.
4. **El glow** se mantiene como hoy y se escala con `Glow` de la ambientación. BLOOM de SETTINGS sigue mandando: con BLOOM a 0 no hay glow en ninguna ambientación.

### 4.5 Luces de la pista según la ambientación

- Nuevo global **`vectory_track_lights`** (float): el `TrackLights` de la ambientación. `kit_emissive` y `kit_holo_*` lo multiplican, salvo el HUD, la cuenta atrás del marcador y las pantallas de los checkpoints, que siempre se leen igual.
- Las **luces reales** (`TrackLightPool`, fila de la barrera, túnel) multiplican su energía por `TrackLights^1,5`, como en la maqueta.
- Con lluvia (`Wet` = 1), **`vectory_wetness` = 1** en los dos suelos. El Wipeout HD también se moja: si su material no tiene la máscara de humedad, se le pone para que baje la rugosidad y se oscurezca (en la maqueta queda oscuro y brillante). En las demás ambientaciones vale lo de hoy: el suelo A lleva su humedad propia (charcos) y el Wipeout HD va seco.

## 5. Escenografía

### 5.1 Megaciudad · B Sólida

**Se genera por código en Godot, no en Blender.** Es una excepción a la regla del catálogo, porque la ciudad no es una pieza del kit sino el entorno: son unos 900 edificios repartidos con una semilla, y modelarlos uno a uno no da nada. Si el usuario prefiere Blender para las azoteas o las antenas, se cambia en la etapa 3.

- **Reparto** (semilla por circuito, en `TrackDefinition.CitySeed`; por defecto, el hash del id):
  - unos 900 edificios en un disco de 2,6 km de radio alrededor del circuito, más densos cerca;
  - **suelo de la ciudad a 260 m por debajo de la pista** (`CityGroundY` = −260 respecto a la cota más baja del trazado);
  - bajo el circuito (su caja + 80 m), solo edificios bajos de 30 a 160 m, que nunca suben a menos de 100 m de la pista;
  - fuera de esa caja, el 5 % son torres de 380 a 560 m y el resto mide de 60 a 300 m (× 1,4 a partir de 1,6 km);
  - huecos de al menos 6 m entre edificios.
- **Volúmenes**: cada edificio tiene de 1 a 3 cuerpos con retranqueos. Los de más de 220 m llevan 3 (55 %, 30 % y 15 % de la altura) y los de más de 120 m, 2 (72 % y 28 %); cada cuerpo es entre un 74 % y un 82 % del de abajo. Las azoteas llevan de 1 a 3 máquinas de 3–9 × 2–6 × 3–9 m. Las torres, y el 35 % de los edificios de más de 200 m, llevan antena de 20–65 m con **baliza roja** que parpadea (`0,15 + 0,85 · (0,5 + 0,5 · sin(3,2·t))^6`).
- **Una sola `MultiMesh`** de cajas para los cuerpos, otra para máquinas y antenas, y puntos o cartelas para las balizas. Las MultiMesh van por **sectores** (por ejemplo, 8 porciones del disco) para que Godot descarte lo que no ve.
- **Material `city_facade.gdshader`** (con luz), el mismo truco de la maqueta:
  - ventanas por coordenadas de mundo: celda de 3,4 × 3,8 m sobre cada fachada, hueco del 18 % al 82 % y del 22 % al 78 % de la celda;
  - el 16 % de las ventanas encendidas, con tres tonos (frío `#A6B8D8`, cian `#6BDBFF` y cálido `#FFC890`), por `CityWindows` × 1,5;
  - el cristal de las ventanas, oscuro (`#1A2433`), rugosidad 0,12 y metal 0,6, para que de día refleje el cielo;
  - **antialiasing de lejos**: cuando una celda ocupa menos de un píxel (`fwidth`), se pasa a la media (42 % de cristal y 5 % de luz), así no hay chisporroteo;
  - hormigón con tono por edificio, rugosidad 0,82 y azoteas sin ventanas.
- **Neones**: el 18 % de los edificios de más de 150 m lleva un cartel vertical de 12 × 25–60 m (60 % cian `#36E7FF` y 40 % magenta `#FF43D0`), emisivo por `CityNeons`.
- **Sombras**: la ciudad **no proyecta** sombras (sale muy cara a esta distancia), pero sí **recibe** las del sol si sale barato. Lo decide la medida de la etapa 3.

### 5.2 Haces de anclaje

- Cada 45 m de `s`, a los dos lados del canto de la losa, cuelga una línea de 160 m hacia abajo, cian `#36E7FF` × 0,7 en el arranque, que se apaga hacia abajo con `(1 − a)^1,8`, en suma.
- Una sola malla de líneas por circuito, generada al montar. En crestas y peraltes siguen la losa.

### 5.3 Polvo de luz

- Una mota cada 1,5 m de `s`, a 26–96 m del eje a un lado al azar y de 40 m por debajo a 50 m por encima de la pista. Sprite redondo de 1,1 m, en suma y sin escribir profundidad.
- Color y opacidad de la ambientación: en `d1` hace de polvo cálido en suspensión.
- Respeta **PARTICLES** de SETTINGS: LOW a la mitad de motas y HIGH al 100 %.

### 5.4 Estrellas y lluvia

- **Estrellas** (solo cuando `Stars` = 1): 2.500 puntos fijos en el cielo, en una esfera que sigue a la cámara, de tamaño fijo en pantalla y sin niebla.
- **Lluvia** (solo cuando `Rain` = 1): trazos en una caja de 70 × 42 × 70 m que sigue a la cámara.
  - Caen a 26 m/s, arrastrados por la velocidad de tu nave, con trazos de 0,9 m inclinados según la marcha.
  - Color `#9FB4D8` al 22 %, en suma.
  - Se hacen con `GPUParticles3D` (o una malla que se recoloca por shader). PARTICLES manda la cantidad: unos 1.200 trazos en LOW, 3.200 en MEDIUM y 5.000 en HIGH.
  - **Dentro del túnel no llueve**: se apaga con la `u` del túnel.
  - **Sonido de lluvia: fuera de esta spec.** Se propone aparte si el usuario lo quiere.

## 6. Etapas

Cada etapa se valida con el usuario antes del commit, como siempre.

| Etapa | Qué | Agentes |
|---|---|---|
| **0 · Inventario** | Lo de la sección 1; medida de referencia sin vsync en `circuit_01`, Tunnel-Test y TEST HILLS | Allan |
| **1 · Ambientaciones** | `TrackAmbience` + los 5 `.tres`, `AmbiencePicker` (tests), fila `CONDITIONS` en SELECT CIRCUIT con su lógica pura (tests), `Environment` de carrera propio, cielo, sol o luna con sombras, ambiente, reflejos, niebla, `vectory_track_lights`, mojado con lluvia. **Tonemap: capturas antes / después y visto bueno del usuario (4.4)** | Kody → Texter → Quax |
| **2 · Lluvia y estrellas** | 5.4, con PARTICLES | Kody → Texter → Quax |
| **3 · Escenografía** | Ciudad B (5.1), anclajes (5.2) y polvo (5.3), con la medida de rendimiento | Kody (y Tresde si al final hay piezas en Blender) → Texter → Quax |
| **4 · Cierre** | Calibrado final contra la maqueta, `escenografia.md` marcada como obsoleta, catálogo, historial y CLAUDE.md | Kody |

## 7. Rendimiento

- Referencia: la de la etapa 0 (sin vsync, 1600 × 900, piloto, `circuit_01`).
- **Objetivo**: con todo encendido (ciudad, sombras y lluvia), **no más de +2,5 ms** de media respecto a la referencia, y sin picos nuevos. Si se pasa, el orden para recortar es: sombras de la ciudad, segundo corte de PSSM, cantidad de lluvia en MEDIUM y densidad de la ciudad lejana. **Lo cercano no se toca.**
- Se mide la peor ambientación (`n2`, por la lluvia) y la más clara (`d2`, por las sombras duras).

## 8. Pruebas

### Automáticas (Texter)

- `AmbiencePicker`: reparto 50/50 en 10.000 sorteos (±2 %), las 5 salen, lista vacía = las 5, una mitad vacía, y semilla fija = resultado fijo.
- Fila `CONDITIONS` (lógica pura de la pantalla): orden RANDOM → DAY → SUNSET → NIGHT → HAZE → RAIN con vuelta en los dos sentidos, mapa a los ids `d2`/`d3`/`n1`/`d1`/`n2`, filtro por `Ambiences` del circuito, paso a RANDOM si la guardada no vale, memoria por modo, y REINTENTAR con la misma ambientación.
- Carga de los 5 `.tres`: todos los campos dentro de rango (colores válidos, `FogBegin` < `FogEnd`, elevación entre 0 y 90).
- Generador de ciudad (puro): misma semilla = misma ciudad; ningún edificio dentro de la caja del circuito por encima del límite; huecos mínimos; número de edificios, torres y antenas dentro de lo previsto.
- Fondo: `ForceAmbience` = `n1` y comparación al píxel con las capturas que el usuario valide en la etapa 1, a partir de entonces.

### Manual (Quax y el usuario)

1. SELECT CIRCUIT en RACE y en TIME TRIAL: la fila `CONDITIONS` cambia con A/D, ←/→, rueda y clic, y la carrera sale con lo elegido (las 5 opciones). Al volver al menú y entrar otra vez, cada modo recuerda la suya. Con RANDOM, en diez carreras salen días y noches más o menos a partes iguales y aparecen las 5. REINTENTAR repite la misma.
2. Cada ambientación, comparada con la maqueta en persecución, cabina y pie de pista: cielo, sol o luna, niebla, cuánto se ve la ciudad y cuánto lucen las luces de la pista.
3. `d2` y `d3`: sombras de la barrera y del túnel limpias, sin dientes; `d3` con las sombras largas.
4. `n2`: llueve, los dos suelos van mojados y reflejan la barrera y el cielo, y dentro del túnel no llueve.
5. Túnel: al entrar bajan la luz ambiente y el sol, y al salir vuelven, en todas las ambientaciones.
6. Ciudad: de lejos no chisporrotea, las ventanas se encienden de noche y casi no de día, las balizas parpadean y los neones se ven.
7. Haces de anclaje y polvo siguen la losa en crestas y peraltes (TEST HILLS).
8. Cascos, cabinas, menú, selector y holograma **se ven igual que antes** (en esta spec no se tocan).
9. BLOOM a 0 quita el glow en todas; PARTICLES cambia el polvo y la lluvia.
10. Rendimiento dentro del objetivo (sección 7).

## 9. Fuera de esta spec

- La luz del mundo sobre **cascos y cabinas** (sol, luces de pista, reflejos del cielo nuevo): `circuito-luz-naves`.
- **Postes de luz** y sus haces: `circuito-postes`. Con lo que ha pedido el usuario, el **haz** de los postes tiene que ser **sutil y translúcido, que no moleste**.
- Niebla volumétrica encendida.
- Sonido de lluvia.
- Que la miniatura 3D de SELECT CIRCUIT cambie según la ambientación elegida.

## 10. Al cerrar

- `escenografia.md`: en la cabecera, «Obsoleta: sustituida por `circuito-luz-ambiente`».
- Catálogo (`designs/catalogo-circuito.html` y `.md`): la fila «Luz base y escenografía» pasa a «En el juego».
- `selector-circuito.md`: se añade la fila `CONDITIONS` (con la versión subida).
- `docs/arquitectura.md`, `docs/historial.md` (con los valores calibrados finales) y CLAUDE.md, como siempre.
