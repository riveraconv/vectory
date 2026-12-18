# VECTORY — Spec: Circuito · Atmósfera

Versión 1.0 · 2026-12-17 · Estado: **hecha** (0.45.0 a 0.45.5; lo que se aparta de la spec, en `docs/historial.md`)

Las 5 ambientaciones de `circuito-luz-ambiente` (cerrada en 0.44.3) se ven **demasiado claras y planas**, en persecución y en cabina. Esta spec les pone encima una **capa de atmósfera**: baja la exposición y el ambiente, añade etalonaje con una tabla de color (LUT), viñeta, grano y niebla de altura bajo la pista. Cada ambientación lleva sus valores.

- **Maqueta**: `designs/circuito-atmosfera.html` («VECTORY · Atmósfera»). Usa la escena de la maqueta 5 con la pantalla partida entre la versión de hoy y la nueva, las capas activables y el JSON. **Los valores de partida de esta spec son los de la maqueta tal como viene.** El usuario no los ha retocado, porque el juicio de verdad se hace en el juego (sección 3).
- **LUT y herramienta**: `circuito-atmosfera-lut/` (junto a esta spec en `VECTORY components\Specs`). Lleva las 5 LUT, una LUT neutra, el JSON de la maqueta y `make_atmosphere_luts.py`. Ver la sección 5.
- **Se apoya en**: `circuito-luz-ambiente` y su historial (`TrackAmbience`, `RaceAmbience`, `vectory_fog`, `TunnelEnvironment`, calibrado), `efectos-9-vision-tunel` (`TunnelVisionView`, capa 1) y `settings` (EFFECTS).
- **Viene de**: la propuesta `propuesta-atmosfera.md` del usuario.
- **Rama**: `feature/track-atmosphere`, que sale de `develop`. Versión: sube el **segundo número** (de 0.44.x a 0.45.0) en la etapa 1.

---

## 0. Decisiones del usuario (no se discuten en la implementación)

| Tema | Decisión |
|---|---|
| Alcance | Las 4 capas baratas: **exposición y ambiente, etalonaje, viñeta y grano, y niebla de altura**. La **niebla volumétrica se queda fuera** (sección 10) |
| Orden | Primero la exposición y el ambiente; el etalonaje después, sobre la luz ya ajustada |
| Valores | Los de la maqueta como punto de partida. El ajuste fino se hace **en el juego**, con el modo de comparar de la sección 3 |
| Viñeta | **Siempre puesta**, por ambientación. No va con TUNNEL VISION ni tiene ajuste propio |
| Grano | Por ambientación, con **ajuste propio en SETTINGS**: `EFFECTS · FILM GRAIN`, `OFF / ON`, por defecto `ON` |
| Niebla de altura | Su altura va **respecto a la cota más baja del trazado de cada circuito**, no a una altura fija del mundo, para que con pendientes la pista nunca se meta en el manto |
| Cabina 3D | Se decide en la etapa 2 **con capturas con y sin** etalonaje en la cabina (sección 5.3) |

## 1. Qué hay hoy (para el inventario de la etapa 0)

Según el historial y la arquitectura (hay que **confirmarlo**):

- `RaceAmbience` monta el entorno propio de la carrera: cielo, sol o luna con PSSM, ambiente, niebla de profundidad, tonemap **ACES**, exposición y glow. Los `.tres` guardan **los valores de la maqueta 5**, y `RaceAmbience` los pasa a Godot con sus escalas de calibrado: exposición × 0,926 y blanco 16, sol × 1/π, ambiente = 1 + `AmbientEnergy` / π, etc.
- La única excepción es `d3`: su sol va ×3 en el `.tres` (`SunEnergy` 6,6).
- `WorldStyle` registra el entorno de carrera con su escala de glow, y BLOOM de SETTINGS manda sobre él.
- **SSAO, SSIL, SSR** y sondas de reflejo encendidos (`TrackRenderProfile`). La niebla volumétrica está montada pero apagada.
- **`vectory_fog`**: los shaders en suma (hologramas, cresta, campo de fuerza, lluvia, balizas, polvo, anclajes) calculan su niebla ellos mismos y se **apagan hacia negro**. Si se fundieran al color de la niebla, como hace la de Godot, se encenderían dentro de ella.
- `TunnelEnvironment` baja el ambiente y el cielo dentro del túnel. En `d1`, además, la luz de la niebla (`TunnelFogFollowsSky`).
- **`TunnelVisionView`**: un `CanvasLayer` en la capa 1 que lee la pantalla. Lleva **un solo shader siempre puesto**, que con intensidad 0 no hace nada. Va por debajo de la cabina 3D (capa 2) y del HUD (capa 3): solo toca el mundo.
- **La cabina 3D (`Cockpit3DView`) es un `SubViewport` con su propio mundo, cámara, luces y entorno** (exposición 1,75), pintado encima del mundo con mezcla premultiplicada. **El entorno de la carrera no la toca.** La copia del morro en cabina también tiene su entorno propio.
- Teclas de depuración ocupadas: F4, F5, F6, F7, F9, F10, F11 y F12. F8 no se usa.

## 2. Datos: lo nuevo en `TrackAmbience`

### 2.1 Campos

Los de luz ya existen y **cambian de valor**. Los demás son nuevos, en un grupo «Atmósfera» del Inspector:

| Campo | Para qué |
|---|---|
| `Exposure`, `AmbientEnergy`, `SunEnergy`, `Glow` | Ya existen. Valores nuevos de la tabla 2.2, **en las unidades de la maqueta**, como hasta ahora. `RaceAmbience` les aplica las mismas escalas de calibrado de siempre |
| `ColorLut` | `Texture3D`: la LUT de la ambientación (sección 5) |
| `GradeContrast`, `GradeSaturation`, `GradeBrightness` | Retoques **finos** de Godot sobre la LUT (`adjustment_contrast`, `_saturation`, `_brightness`). **Por defecto 1**: todo el etalonaje va en la LUT. Sirven para afinar en el juego sin generar una LUT nueva |
| `VignetteStrength`, `VignetteSoftness` | Viñeta (sección 7) |
| `GrainStrength`, `GrainSize` | Grano (sección 7). `GrainSize` en píxeles de pantalla |
| `HeightFogHeight` | Altura del manto, **en metros respecto a la cota más baja del trazado** (negativo = por debajo) |
| `HeightFogDensity` | Densidad de la niebla de altura (0 = sin ella) |

### 2.2 Valores de partida (de la maqueta)

Luz, «hoy → nueva». Las energías van en unidades de la maqueta, como en los `.tres`:

| | n1 · Noche despejada | n2 · Noche con lluvia | d1 · Bruma ámbar | d2 · Día limpio | d3 · Atardecer |
|---|---|---|---|---|---|
| `Exposure` | 1,05 → **0,90** | 1,10 → **0,95** | 0,85 → **0,78** | 1,00 → **0,82** | 1,00 → **0,95** |
| `AmbientEnergy` | 0,40 → **0,30** | 0,32 → **0,26** | 0,70 → **0,55** | 0,90 → **0,60** | 0,50 → **0,42** |
| `SunEnergy` | 0,35 (igual) | 0,08 (igual) | 2,4 → **2,2** | 3,4 → **3,0** | 6,6 (igual; ×3 de la maqueta) |
| `Glow` | 0,95 (igual) | 1,15 → **1,10** | 0,45 (igual) | 0,22 (igual) | 0,80 → **0,85** |

Atmósfera:

| | n1 | n2 | d1 | d2 | d3 |
|---|---|---|---|---|---|
| `ColorLut` | `lut_n1_clear_night.png` | `lut_n2_rain_night.png` | `lut_d1_amber_haze.png` | `lut_d2_clear_day.png` | `lut_d3_sunset.png` |
| Viñeta · suavidad | 0,38 · 0,55 | 0,45 · 0,60 | 0,32 · 0,60 | 0,22 · 0,50 | 0,32 · 0,55 |
| Grano · tamaño | 0,045 · 1,5 px | 0,060 · 1,5 px | 0,045 · 1,5 px | 0,022 · 1,5 px | 0,035 · 1,5 px |
| Niebla de altura · densidad | −45 m · 0,028 | −30 m · 0,040 | −35 m · 0,022 | −70 m · 0,012 | −50 m · 0,020 |

Intención de cada una, para el ajuste en el juego:

- **n1**: noche azul y fría, con los negros hundidos y la ciudad apagándose en un manto oscuro bajo la pista.
- **n2**: fría y lavada, con la viñeta y el grano más fuertes. La pista flota sobre nada.
- **d1**: más sucia, cálida y desaturada; el polvo ámbar se traga la ciudad.
- **d2**: con más pegada, y la barrera deja de quemarse. Viñeta y grano mínimos.
- **d3**: cálida, con las luces naranjas y la ciudad hundida en bruma rosada.

- **Las energías de la luz no son finales.** La maqueta no tiene SSAO ni SSIL, y su ACES no es el de Godot. Pasan por las escalas de siempre y se ajustan en la etapa 1 **mirando el juego**. Los valores finales se apuntan en el historial.
- **El etalonaje, la viñeta, el grano y la niebla de altura sí pasan casi tal cual**:
  - la LUT sale de la misma función que la maqueta;
  - la viñeta y el grano usan su fórmula;
  - la niebla de altura usa la de Godot.

## 3. Ajustar en el juego: modo de comparar (solo depuración)

Como el juicio de verdad es en el juego, va primero el modo de comparar. Funciona **solo con `OS.IsDebugBuild()`**, como las demás teclas de depuración.

- **F3**: alterna **ACTUAL / NUEVA** en caliente. ACTUAL son los valores de luz de 0.44.3, la LUT neutra, sin viñeta, sin grano y sin niebla de altura. Un texto pequeño en la capa de depuración (11) dice `ATMOSPHERE: CURRENT` o `ATMOSPHERE: NEW`.
- **Mayúsculas + F3**: en NUEVA, apaga una capa cada vez, en este orden: ninguna → sin exposición y ambiente → sin LUT → sin viñeta → sin grano → sin niebla de altura → ninguna. El texto dice cuál falta, por ejemplo `ATMOSPHERE: NEW · NO LUT`.
- **Nada de cambiar de shader**: F3 cambia **solo valores y texturas**. La LUT pasa a la neutra, la viñeta, el grano y la densidad a 0, y la luz a los valores de antes. `adjustment_enabled` queda siempre puesto.
- **Valores de antes**: los de la columna «hoy» de 2.2 van en una clase pura **solo de depuración** (`AtmosphereBaseline`). Se borra al cerrar la spec, junto con F3 (sección 9).
- **Ajuste en vivo**: `RaceAmbience` tiene en el Inspector un grupo **«Atmósfera · ajuste en vivo»** con los campos de 2.1, salvo la LUT. Arranca con los de la ambientación y, al cambiar uno desde el árbol remoto del editor, se aplica al momento (setter, no cada frame). Así se afina jugando, sin reiniciar.
- **F11** vuelca también los valores de la atmósfera de la ambientación actual (`[Atmosphere] d2 exposure 0.82 ...`), para pasarlos al `.tres`.
- **Si hay que tocar el etalonaje** más allá de `GradeContrast` / `GradeSaturation` / `GradeBrightness`, se ajusta en la maqueta, se copia el JSON y se regeneran las LUT con el script (sección 5).

## 4. Exposición y ambiente (etapa 1)

- Valores nuevos de 2.2 en los 5 `.tres`, con las mismas escalas de calibrado de `RaceAmbience`.
- **El objetivo de d2 es la barrera**: que deje de salir casi blanca. Antes de tocar nada, el inventario mide cuánto aporta cada parte en d2 (ambiente, SSIL y sol), con capturas de la barrera apagando una cada vez. Así se sabe si el exceso viene del ambiente, de que el SSIL lo cuenta dos veces o del sol. Si el SSIL es el culpable, se propone bajar su intensidad en d2 en vez de hundir el ambiente.
- `TunnelEnvironment` sigue igual: baja la luz desde los valores nuevos.
- Los cascos van con la luz del mundo, así que se revisan en las 5 ambientaciones. Si se oscurecen de más, se compensa con `HullLights`, como en `circuito-luz-ambiente`.

## 5. Etalonaje con LUT (etapa 2)

### 5.1 Las LUT

- Una por ambientación, de **32 × 32 × 32**, en una tira PNG de **1024 × 32**: 32 cortes por azul y, en cada corte, el rojo en horizontal y el verde en vertical, con el verde 0 arriba.
- Van en **`res://circuits/ambience/lut/`**, importadas como **`Texture3D`**: 32 cortes en horizontal y 1 en vertical, sin mipmaps y con filtro lineal.
- Llevan dentro todo el etalonaje de la maqueta: temperatura, tinte, negros, contraste (curva en S con pivote 0,45), saturación y virado de sombras y luces.
- **`make_atmosphere_luts.py`** las genera desde el JSON de la maqueta con la misma función (comprobado: coincide con la maqueta ±1 de 255). Corre con el Python del sistema y Pillow, fuera del juego, como las demás herramientas: `python tools/make_atmosphere_luts.py atmosfera-valores.json circuits/ambience/lut --neutral`. Se copia a `tools/` con una línea en CLAUDE.md, en Herramientas.

### 5.2 En el entorno de carrera

- `adjustment_enabled = true` **siempre**, puesto al montar la carrera (antes de la cuenta atrás), con `adjustment_color_correction` = `ColorLut` y contraste, saturación y brillo = los `Grade*` (1 por defecto).
- Godot aplica el etalonaje **después del tonemap**, como la maqueta. Antes de poner las LUT de verdad, el inventario hace estas comprobaciones:
  1. **LUT neutra**: la imagen no cambia. Se compara al píxel contra la de sin etalonaje, con `ForceAmbience` en n1 y d2; vale una diferencia de hasta 2/255. Si cambia más, es por el muestreo: Godot puede leer la LUT sin medio texel de margen. En ese caso se ajusta el script para generar la LUT para ese muestreo, y la neutra tiene que pasar.
  2. **Orientación**: con una LUT de prueba que cambia rojo por azul, el cielo azul de d2 sale rojo. Si sale otra cosa, la tira está girada o volteada para Godot y se corrige en el script, no a mano.
  3. **Espacio de color**: el resultado de una LUT real se parece a la maqueta en zonas de color plano (el cielo y la barrera). Si sale muy desviado, se avisa antes de seguir.

### 5.3 Cabina 3D: con o sin etalonaje

- La cabina 3D se pinta en su `SubViewport` con su entorno propio, así que **hoy no le llega el etalonaje del mundo**. Cuando la cabina está en pantalla, el mundo y la cabina pueden no casar.
- Se hacen **capturas en cabina** de las 5 ambientaciones con dos opciones, y **decide el usuario**:
  - **A**: la misma LUT también en el entorno de la cabina (`adjustment_*`, puesto al montar).
  - **B**: la cabina sin etalonaje, como hoy.
- En la opción A hay que vigilar que la mezcla premultiplicada no deje bordes raros en el halo de las pantallas.
- La copia del morro en cabina sigue con su entorno, sin etalonaje.

## 6. Niebla de altura (etapa 4)

### 6.1 La de Godot

- En el `Environment` de carrera: `fog_height` = cota más baja del trazado + `HeightFogHeight`, y `fog_height_density` = `HeightFogDensity`. El color es el de la niebla de la ambientación: Godot usa el mismo y no lleva color propio.
- La fórmula de Godot es la de la maqueta: `max(niebla de profundidad, 1 − exp(min(0, (y − altura) · densidad)))`.
- **Comprobación del inventario**: que la niebla de altura funciona con el **modo de niebla de hoy** (profundidad, de `FogBegin` a `FogEnd`) en Godot 4.7.2. Si en ese modo no funciona, **se avisa antes de cambiar nada**: pasar a la exponencial obliga a recalibrar las 5 nieblas.
- La cota más baja del trazado es la misma que usa la ciudad (`CityGroundY`, cota más baja − 260 m). Con los valores de 2.2, la losa y los anclajes de arriba quedan siempre fuera del manto.

### 6.2 Los shaders con `vectory_fog`

- Los shaders que calculan su niebla con `vectory_fog` (en suma, se apagan hacia negro) tienen que **sumar el término de altura** con la misma fórmula. Si no, los anclajes, el polvo y las balizas se ven enteros dentro del manto (lo pillamos en la maqueta).
- Dos globales nuevos: **`vectory_fog_height`** (altura en el mundo) y **`vectory_fog_height_density`**. Los pone `RaceAmbience` al montar, y con F3 cuando cambian.
- La cuenta va en la parte común de `vectory_fog` (el `.gdshaderinc` donde esté) si la hay. Si cada shader la hace por su cuenta, el inventario los lista y se cambian todos igual.
- Con densidad 0 el término no hace nada. **Es el mismo shader**, solo cambia el valor.

### 6.3 Túnel

- Dentro del túnel la nave está por encima del manto: no hace nada.
- En d1, `TunnelFogFollowsSky` ya baja la luz de la niebla: el manto la sigue solo, porque es el mismo color.

## 7. Viñeta y grano (etapa 3)

Van **dentro del shader de `TunnelVisionView`** (capa 1), al final, después del desenfoque. No es una pasada nueva ni un shader nuevo: son uniformes más. Al ir en la capa 1, no tocan la cabina 3D ni el HUD.

### 7.1 Viñeta

- `d` = distancia al centro corregida por el aspecto, de 0 en el centro a 1 en la esquina: `length((uv − 0,5) · (aspecto, 1)) / length((aspecto, 1) · 0,5)`.
- `color *= 1 − fuerza · pow(smoothstep(1 − suavidad, 1,12, d), 1,6)`.
- **No la multiplica TUNNEL VISION**: con TUNNEL VISION a 0 %, la viñeta sigue. Si el inventario ve que el `ColorRect` se oculta cuando la intensidad del túnel es 0, se deja visible y el desenfoque se salta por uniforme (rama sobre un uniforme, no un shader distinto).
- **Coste**: con el túnel a 0 la pasada sigue leyendo la pantalla. Se mide en la etapa 3 (sección 8).

### 7.2 Grano

- Ruido por celda de `GrainSize` píxeles de pantalla, que cambia **24 veces por segundo** con `TIME`. Así sigue vivo también en pausa, igual que el shader del túnel.
- `n = hash(celda + floor(TIME · 24) · (17,31, 41,77)) − 0,5`.
- Más en los medios tonos: `color += n · fuerza · (0,35 + 0,65 · (1 − (2·luma − 1)²))`.
- El hash es **entero**, no `fract(sin())`, por la trampa de las nubes del historial.
- **FILM GRAIN** en SETTINGS · EFFECTS:
  - `OFF / ON`, por defecto `ON`; se guarda en `effects` de `settings.json` como `true` / `false`.
  - Con `OFF`, la fuerza del grano es 0. Se aplica al momento, también desde la pausa.
  - La vista previa de EFFECTS no cambia.
  - Va después de COCKPIT SHAKE en la lista, con la explicación: «Fine film grain over the race image.».

## 8. Rendimiento

- **Referencia**: la de la etapa 0, sin vsync, a 1600 × 900, con el piloto en `circuit_01`, en persecución y cabina, en n2 y d2.
- **Objetivo**: con todo puesto, **no más de +0,3 ms** de media y **ningún pico nuevo**. Se miran los frames lentos y el peor frame.
- Lo que más puede costar es la pasada de la capa 1 con el túnel a 0. Si se pasa del objetivo, se propone cómo bajarlo: por ejemplo, saltar la lectura del desenfoque. **No se recorta la viñeta ni el grano.**
- Etalonaje y niebla de altura: dentro del tonemap y de la niebla que ya existen, casi gratis. Se mide igual.

## 9. Etapas

Cada etapa se valida con el usuario jugando, en las 5 ambientaciones, antes del commit.

| Etapa | Qué | Agentes |
|---|---|---|
| **0 · Inventario** | Lo de la sección 1; reparto de la luz de la barrera en d2 (4); LUT neutra, orientación y espacio de color (5.2); niebla de altura con el modo de hoy (6.1); dónde se calcula `vectory_fog` (6.2); si el `ColorRect` del túnel se oculta (7.1); medida de referencia (8). **Se avisa de cualquier pega antes de la etapa 1** | Allan |
| **1 · Exposición y ambiente** | Campos de 2.1 (todos, con valores neutros en lo que aún no se usa), luz nueva (4), `AtmosphereBaseline`, F3 y Mayúsculas + F3, grupo de ajuste en vivo, F11. Versión 0.45.0 | Kody → Texter → Quax |
| **2 · Etalonaje** | LUT en el repo y el script en `tools/` (5.1), entorno de carrera (5.2), capturas de cabina A y B, y lo que elija el usuario (5.3) | Kody → Texter → Quax |
| **3 · Viñeta y grano** | Sección 7 y FILM GRAIN en SETTINGS, con medida (8) | Kody → Texter → Quax |
| **4 · Niebla de altura** | Sección 6, con los shaders de `vectory_fog` | Kody → Texter → Quax |
| **5 · Cierre** | Valores finales en los `.tres` (y LUT regeneradas si se ha tocado el etalonaje). Se quitan F3, Mayúsculas + F3 y `AtmosphereBaseline`. El grupo de ajuste en vivo se queda. Historial con lo calibrado, arquitectura, CLAUDE.md y catálogo | Kody |
| **6 · Coste gráfico y fallo del atardecer** | Añadida por el usuario al cerrar la etapa 3. (1) Coste y consumo de la gráfica: el usuario nota que han subido. Medir frente a 0.44.3 (antes de esta spec) en tiempo de frame, frames lentos, peor frame y uso de GPU, por ambientación, en persecución y cabina, y localizar qué lo sube (atmósfera, entorno de la cabina con etalonaje, entorno gemelo del morro, lo que sea); proponer cómo bajarlo antes de tocar nada. (2) Fallo en d3 (atardecer): en el túnel, la luz que cae sobre la nave está mal. Reproducirlo con capturas antes de proponer el arreglo | Allan → Kody → Texter → Quax |

## 10. Pruebas

### Automáticas (Texter)

1. Los 5 `.tres`: campos nuevos dentro de rango. Viñeta de 0 a 0,8, suavidad de 0,2 a 1, grano de 0 a 0,15 y tamaño de 1 a 3; densidad de altura de 0 a 0,1 y altura de −200 a 0; `Grade*` de 0,5 a 1,5; y `ColorLut` asignada.
2. `AtmosphereBaseline` (mientras exista): los valores «hoy» de 2.2.
3. Lógica pura del modo de comparar: F3 alterna; Mayúsculas + F3 recorre las capas en el orden de la sección 3 y da la vuelta; los valores que salen en cada estado (luz de antes o nueva, LUT neutra o la suya, viñeta, grano y densidad a 0 o los suyos); y el texto de cada estado.
4. Altura de la niebla en el mundo: cota más baja + `HeightFogHeight`, en `circuit_01` y TEST HILLS.
5. SETTINGS: FILM GRAIN en el catálogo, después de COCKPIT SHAKE; por defecto ON; se guarda y se lee; un valor raro vuelve a ON con aviso; con OFF, la fuerza del grano que recibe el shader es 0 (`ActiveSettings`).
6. El script de las LUT (lo corre Texter una vez): la neutra es la identidad, y el JSON de la maqueta da las 5 LUT del repo píxel a píxel.

Las pruebas existentes siguen pasando. Las de SETTINGS que cuentan las opciones de EFFECTS se adaptan.

### Manual (Quax y el usuario)

1. Las 5 ambientaciones en persecución, cabina y pie de pista, con F3: NUEVA se ve más oscura y con más atmósfera que ACTUAL, y cada una con la intención de 2.2.
2. **d2: la barrera ya no sale casi blanca.**
3. Mayúsculas + F3: cada capa se apaga sola y el texto dice cuál. Al pulsar F3 en plena carrera no hay tirón.
4. Ajuste en vivo: cambiar la exposición desde el árbol remoto cambia la imagen al momento, y F11 vuelca los valores.
5. LUT: la neutra no cambia nada; cada ambientación con su color, sin bandas en los degradados del cielo.
6. Cabina: según lo que elija el usuario en 5.3, sin bordes raros en el halo de las pantallas.
7. Viñeta en las 5, también con TUNNEL VISION a 0 %. No oscurece la cabina 3D ni el HUD.
8. Grano: fino, vivo también en pausa, sin dibujos repetidos. FILM GRAIN en OFF lo quita al momento, también desde la pausa, y se recuerda al salir del juego.
9. Niebla de altura: desde la vista de persecución y desde arriba (cámara orbital F4), la ciudad se hunde en el manto y la pista nunca entra en él, tampoco en las bajadas de TEST HILLS. Los anclajes, el polvo y las balizas se apagan dentro del manto y no se ven como rayas brillantes.
10. Túnel: al entrar y salir, todo como antes en las 5. En d1, el manto sigue a la niebla.
11. Menú, selector, holograma y copia del morro **se ven igual que antes**.
12. BLOOM a 0 sigue quitando el glow en todas.
13. Rendimiento dentro del objetivo (sección 8).

## 11. Fuera de esta spec

- **Niebla volumétrica** (rayos de sol entre edificios, halos reales en las luces de la pista y del túnel). Se propone aparte, con medida propia, si con esto no basta.
- Que la viñeta suba dentro del túnel o con el boost.
- Etalonaje en el menú, el selector o el holograma.
- Un ajuste de SETTINGS para la viñeta.

## 12. Al cerrar

- `docs/historial.md`: los valores calibrados finales de cada ambientación, la elección de la cabina (5.3) y las trampas.
- `docs/arquitectura.md`: `AtmosphereBaseline` (si queda), el grupo de ajuste en vivo, los globales `vectory_fog_height*` y FILM GRAIN.
- CLAUDE.md: versión, última spec, `make_atmosphere_luts.py` en Herramientas y la tecla F3 fuera de la lista (si se quita).
- Catálogo de circuito: fila «Atmósfera» en «En el juego».
- `settings.md`: FILM GRAIN en la tabla de EFFECTS (con la versión subida).
