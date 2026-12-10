# VECTORY — Spec: Señal de cresta (kit de circuito)

Versión 1.0 · 2026-12-10 · Estado: **definido, listo para implementar**

Pieza **puntual** del kit de circuito (`circuito-kit-base`, 2: tipo Puntual): una **franja holográfica de chevrons naranjas** que cruza la pista en el **labio** de cada cresta, con su sonido. **Sustituye a las balizas de cresta de líneas** (`elementos-circuito` 9.2). Decidido sobre la **maqueta 3 del catálogo** («VECTORY · Señal de cresta»):

| | Elegido |
|---|---|
| **Franja** | **E · Reactiva**: dos filas de chevrons que apuntan hacia arriba, con una seguidilla del centro hacia las barreras que **acelera según te acercas** al labio y una **onda** que sale desde donde la cruza la nave |
| **Sonido** | **7 · Stab de sinte**, **al cruzar la franja** |

Maqueta de referencia: **`designs/circuito-cresta.html`**. Funciones de referencia: `bandMat` (shader de la franja, con `uV = 4`), `VARS[4]`, `setBand`, el cálculo de `ph` y de `crossT` / `uSX` en `frame`, y `WARN[1]` (el stab). **Solo entra lo elegido**: las variantes A–D, los demás sonidos y la opción «al acercarse» no se implementan. El motor y el salto de la nave de la maqueta son aproximaciones para tener referencia y **no forman parte de la spec**.

**No hay ficha «Pieza en 3D» ni etapa de Blender**: la franja es un holograma puro, sin emisor ni soporte (no toca la barrera ni el suelo), así que no hay nada que modelar. Es una malla de Godot con su shader, como el campo de fuerza de la parrilla. Las medidas, el material y el JSON que irían en la ficha están en esta spec (secciones 3, 4 y 9).

**Orden de mando**: **1) esta spec**, **2) la maqueta** (comportamiento, tiempos y sonido que la spec no diga). Si algo no cuadra entre ellas, el agente **avisa antes de seguir** y, mientras tanto, vale lo de más arriba.

Se aplican las **reglas fijas del catálogo**: lo viejo se quita (solo lo visual), la física y la lógica se quedan, a medida de la física actual (pista de 40 m, barrera a 20,5 m), calidad máxima y pieza reutilizable. Todo lo demás del documento maestro sigue valiendo: flujo por etapas, SOLID, pruebas y commits tras validación.

Rama: **`feature/circuit-crest-band`**, desde la última integrada (con `circuito-kit-base`, `circuito-suelo-pianos-barrera` y `circuito-meta-salida`). Versión: la siguiente **minor**, en el commit de la última etapa.

---

## 1. Etapa 0 · Inventario

Informe corto, sin cambiar nada:

1. **Balizas de cresta** de hoy (`elementos-circuito` 9.2, con la base bajada al labio de la barrera, 1,48 m, en `circuito-suelo-pianos-barrera` v1.1): cómo se dibujan, qué método de `Track` las crea y qué nombre usaría `Replaces`.
2. **`CrestWarnings`** de cada circuito (`circuit_01`, TEST OVAL, TEST HILLS, Circuit_Tunnel-Test): qué guarda cada entrada (una `s`, un tramo…) y **si esa `s` cae en el labio**, es decir, donde la pista deja de subir y empieza a caer. Si no cae ahí (por ejemplo, si marca la cima o el inicio de la subida), se apunta en cada cresta a cuántos metros está el labio y **se pregunta** antes de seguir.
3. **Tramo naranja de la barrera** en la cresta (`circuito-suelo-pianos-barrera` 4.4): que está hecho y de qué `s` lee. **No se toca** (sección 6).
4. **Cruce de una `s` en el aire**: que la lógica que detecta los cruces (meta, checkpoints) sigue funcionando cuando la nave salta la cresta, y qué da para cada nave (su `s`, su lateral). La franja usa lo mismo.
5. Estado del **kit**: colocación de puntuales, `TrackKitUniforms`, `vectory_ships`, `vectory_time`, y cómo se hizo el campo de fuerza (`circuito-meta-salida` 5): malla, shader aditivo y capa de render.
6. **Sonido de efectos**: cómo se hicieron los de `circuito-meta-salida` (síntesis en C#, reverb, eco de lado a lado, limitador). El stab se hace igual.

Si algo es dudoso, se pregunta antes de seguir.

## 2. Bases comunes

- Coordenadas del kit: **x** lateral (+x a la derecha de la marcha), **y** altura sobre la pista, **z** a lo largo de `s`.
- Reloj de carrera (`vectory_time`): todo **se congela en pausa**.
- Destello: `f = (1 − t / d)²` durante `d` segundos desde el disparo (0 después). Si se dispara de nuevo a mitad, empieza otra vez.
- Sonidos como en `circuito-meta-salida` 2.4: síntesis en C#, reverb compartida de 2,6 s, limitador a la salida de efectos, envolvente «env» (de 0 a `pico` en `ataque`, lineal, y caída exponencial hasta −80 dB en `caída`), grupo **EFFECTS**, solo **tu nave**.

## 3. Pieza `crest_chevron_band`

### 3.1 Colocación y forma

- **Una franja por cada `CrestWarnings`**, en la `s` del labio (inventario 2). Se coloca sola: no hace falta declararla en `Pieces`.
- **Plano vertical** que cruza la pista de lado a lado, perpendicular a la marcha:
  - ancho **40 m** (x de −20 a +20); la cara de la barrera está a ±20,5 m, así que los extremos visibles quedan a **55 cm** de ella (el shader se funde de 19,4 a 19,95 m). **No toca la barrera.**
  - de **y = 0,35** a **y = 1,91** m (alto 1,56 m: dos filas de 0,72 m con 0,12 m entre ellas).
- **Dos capas** iguales, separadas **6 cm** (z = ±0,03), para darle un pelín de grosor.
- Se orienta con el **marco de la pista** en esa `s`: gira en planta y se ladea con el peralte (para que las dos puntas queden a la misma altura sobre el suelo). En la vertical **no** se inclina con la pendiente: en el labio la pista está casi plana. Si en alguna cresta la pendiente pasa de **3°** en el labio, se avisa.
- **Sin colisión** (kit 2.5): las naves la atraviesan.
- **Nada en el suelo** y nada en la barrera.

### 3.2 Malla

Un `QuadMesh` (o `PlaneMesh` vertical) de 40 × 1,56 m con `uv` de 0 a 1, por capa. `uv.x = 0` en la izquierda (x = −20) y `uv.y = 0` abajo. Material de la sección 4 en las dos capas.

## 4. Material de la franja (`crest_band.gdshader`)

Shader propio: **aditivo**, sin escribir profundidad, por las dos caras, sin luz (unshaded). Color **naranja de la paleta `#FF9D32`**.

### 4.1 Medidas de los chevrons (variante E)

| Parámetro | Valor |
|---|---|
| Ancho de celda `cw` | 1,6 m |
| Alto de fila `rh` | 0,72 m |
| Hueco entre filas `gap` | 0,12 m |
| Grueso del trazo `th` | 0,12 m |
| Ancho de la onda de la seguidilla `w` | 0,09 |

### 4.2 Dibujo

Con `x = (uv.x − 0,5) · 40` e `y = uv.y · 1,56`, en metros:

- **Fila**: 0 si `y < rh`; 1 si `y > rh + gap`; en el hueco no hay chevrons.
- **Celda** (centradas en x = 0): `xi = x / cw + 0,5`, `i = floor(xi)`, centro `xc = i · cw`. Punto en la celda: `p = ((fract(xi) − 0,5) · cw ; yl − rh / 2)`, con `yl` la altura dentro de su fila.
- **Chevron que apunta hacia arriba** (`^`): dos segmentos, de `(−0,4 · cw ; −0,3 · rh)` a `(0 ; 0,3 · rh)` y de ahí a `(0,4 · cw ; −0,3 · rh)`. `d` = distancia de `p` al más cercano.
- **Trazo**: `st = 1 − smoothstep(th/2 ; th/2 + 0,025 ; d)`. **Halo**: `ha = 1 − smoothstep(th/2 ; th/2 + 0,4 ; d)`.
- Las celdas que no caben enteras (`|xc| + 0,4 · cw > 19,9`) no se dibujan. Con 1,6 m caben 25 por fila, de −19,2 a +19,2 m.
- **Filos**: dos líneas finas que marcan la franja, abajo y arriba: `exp(−(y / 0,02)²) + exp(−((y − 1,56) / 0,02)²)`, con brillo 0,35 + `f`.
- **Fondo**: 0,025 · (1 + 4 · `f`).

### 4.3 Seguidilla reactiva

- **Fase** de cada chevron: `ph = |xc| / 20 · 0,55 + fila · 0,1` (del centro hacia las barreras; la fila de arriba, un pelín después).
- **Pulso**: `pul = exp(−(fract(Φ − ph) − 0,5)² / w²)`.
- `Φ` es una fase que se **acumula** en CPU (no `t · ritmo`, para que no salte al cambiar el ritmo): cada fotograma, `Φ += dt · ritmo`, con
  - `ritmo = 0,5 + 1,9 · cerca²` barridos por segundo (de 0,5 lejos a 2,4 en el labio),
  - `cerca = 1 − min(1 ; dL / 260)`, y `dL` la distancia en `s` de **tu nave** al labio, **por delante** (al pasarlo, vuelve a ser casi una vuelta y el ritmo cae a 0,5).
  - Una `Φ` por franja. Se congela en pausa.

### 4.4 Cruce: destello y onda

Al cruzar la franja **cualquier nave** (su `s` pasa por la del labio, también en el aire):

- **Destello** de **0,5 s** (`f`, sección 2).
- **Onda** durante **1,5 s** desde el punto lateral `xs` por donde cruzó: con `r = 26 · t` m, `pul = max(pul ; exp(−((|xc − xs| − r) / 2,2)²) · (1 − t / 1,5))`. Sale hacia las dos barreras y se apaga.
- Si cruza otra nave, el destello y la onda empiezan de nuevo desde su punto.

### 4.5 Brillo y color

- `I = (0,3 + 2,3 · pul) · st + ha · (0,16 + 0,5 · pul) + f · (2,6 · st + 0,25 · ha)`, más los filos y el fondo de 4.2.
- × fundido de los extremos `1 − smoothstep(19,4 ; 19,95 ; |x|)`.
- × líneas de barrido `0,86 + 0,14 · sen(90 · y − 7 · t)` y parpadeo `0,94 + 0,06 · sen(37 · t)`.
- Color: `#FF9D32` mezclado hacia blanco cálido (1 ; 0,93 ; 0,8) en `clamp(0,3 · pul + 0,5 · f ; 0 ; 0,6)`.
- × **0,55** por capa (son dos, aditivas).
- Con la niebla del circuito, se apaga con la distancia como el resto de luces del kit.
- El brillo pasa de 1 y entra en el **glow**, como las luces del kit. Si en Godot queda más fuerte o más flojo que en la maqueta, se ajusta a ojo y se apunta el valor final.

## 5. Sonido: 7 · Stab de sinte

**Al cruzar tu nave la franja**, en cada cresta y en cada vuelta (también en el aire):

- **Acorde** de La menor: **220 ; 329,63 ; 493,88 Hz** (La, Mi, Si), **dos sierras por nota** desafinadas −9 y +9 cents. Duran 0,22 s.
- → **paso bajo** de **4.200 a 500 Hz** en **0,15 s** (exponencial), Q 4.
- → env ataque **3 ms**, pico **0,05**, caída **0,16 s**.
- **Eco de lado a lado** desde la salida de la envolvente: dos retardos de **0,14 s** en serie (izquierda → derecha, panorama −0,8 y +0,8) con realimentación **0,32**, mezcla 0,3. El mismo que el del arpegio de meta, con otros valores.
- Bus × **0,5**, rev **0,25**.
- **El volumen final se ajusta al implementar**, jugando (decisión del usuario). El de la maqueta es solo una referencia.

## 6. Barrera en la cresta: sin cambios

El tramo de la **franja del labio en naranja con latido** de `circuito-suelo-pianos-barrera` 4.4 **se queda como está** (de 45 m antes a 45 m después de cada `CrestWarnings`, 2,2 × (1,2 + 0,3 · sen(2π · 0,8 · t)), sin ola azul, fundido de 3 m). La franja de chevrons va **además** de él. Si en el inventario resulta que la `s` del labio no es la de `CrestWarnings`, el tramo naranja sigue centrado en `CrestWarnings` y se avisa.

## 7. Lo que se quita

- Las **balizas de cresta de líneas** (`elementos-circuito` 9.2), con su base en el labio de la barrera: fuera, con `Replaces` (inventario 1). Su lógica (si tiene alguna) se queda; solo cambia lo visual.
- La idea «Balizas de cresta» del catálogo queda **cerrada** con esta pieza.

## 8. Colocación y validación

- Va en **todos los circuitos** que tengan `CrestWarnings` (TEST HILLS y los que vengan). Si un circuito no tiene, no sale.
- **Validación** (aviso en consola, sin colgar):
  - una cresta dentro de un túnel o a menos de 10 m de su boca;
  - una cresta a menos de 30 m de la meta, de un checkpoint o de otra cresta;
  - un circuito de ancho distinto de 40 m (la franja no se escala);
  - pendiente de más de 3° en el labio (3.1).
- **Firma del trazado, récords y fantasmas no cambian.**

## 9. Arquitectura

- Escena `assets/track_kit/crest_chevron_band/crest_chevron_band.tscn` con las dos capas, y su ficha `TrackPieceDef` (`.tres`) con los `Replaces` de las balizas viejas.
- Shader `shaders/track_kit/crest_band.gdshader`.
- **`CrestBandModel`**, clase pura que se puede probar sin Godot: ritmo y fase (4.3), destello y onda (4.4). La pieza solo pasa sus valores al shader.
- La pieza **escucha** los cruces de la lógica de carrera; no contiene reglas de carrera.
- Sonido: una clase en el catálogo de efectos, como los de `circuito-meta-salida`.

Datos de la pieza (para la ficha y el agente):

```json
{
  "piece": "crest_chevron_band",
  "type": "point",
  "replaces": ["crest_beacons_lines"],
  "placement": { "from": "CrestWarnings", "at": "lip", "frame": "track", "pitch": "vertical" },
  "size_m": { "width": 40, "y0": 0.35, "height": 1.56, "layers": 2, "layer_gap": 0.06 },
  "edge_fade_m": [19.4, 19.95],
  "collision": false,
  "color": "#FF9D32",
  "chevron": { "cell_w": 1.6, "row_h": 0.72, "row_gap": 0.12, "stroke": 0.12, "pulse_w": 0.09 },
  "sequence": { "phase": "abs(xc)/20*0.55 + row*0.1", "rate_far": 0.5, "rate_near": 2.4, "near_dist_m": 260 },
  "cross": { "flash_s": 0.5, "ripple_s": 1.5, "ripple_speed_mps": 26, "ripple_width_m": 2.2, "any_ship": true },
  "sound": { "name": "stab_7", "on": "player_cross", "bus": 0.5, "rev": 0.25 }
}
```

## 10. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| Altura de abajo / alto total | 0,35 / 1,56 m |
| Ancho de celda / alto de fila / hueco / trazo | 1,6 / 0,72 / 0,12 / 0,12 m |
| Ritmo lejos / en el labio | 0,5 / 2,4 barridos por segundo |
| Distancia a la que empieza a acelerar | 260 m |
| Duración del destello | 0,5 s |
| Onda: duración / velocidad / ancho | 1,5 s / 26 m/s / 2,2 m |
| Brillo general (multiplicador) | 1 |
| Volumen del stab | 100 % (se ajusta al implementar) |

## 11. Pruebas

### Unitarias

1. **Ritmo**: con `dL ≥ 260`, 0,5; con `dL = 0`, 2,4; con `dL = 130`, 0,5 + 1,9 · 0,25 = 0,975.
2. **Fase**: `Φ` no salta al cambiar el ritmo (dos fotogramas seguidos con ritmos distintos dan una `Φ` continua).
3. **Destello**: 1 en t = 0, 0 en t ≥ 0,5; volver a disparar lo reinicia.
4. **Onda**: radio 26 · t; apagada en t ≥ 1,5; con otra nave empieza desde su lateral.
5. **Celdas**: con 1,6 m, 25 por fila, centros de −19,2 a +19,2; ninguna pasa de 19,9.
6. **Cruce en el aire**: una nave que pasa la `s` del labio saltando cuenta como cruce.
7. **Firmas** de todos los circuitos, sin cambios. Las pruebas existentes siguen pasando.

### Manual (el usuario)

**Etapa 1 · Montaje**

1. TEST HILLS (y cualquier circuito con `CrestWarnings`): una franja en el labio de cada cresta, de lado a lado, recta, sin tocar la barrera ni el suelo; con peralte, ladeada con la pista. Ya no hay balizas de líneas.
2. La nave la atraviesa sin chocar, en el suelo y en el aire.
3. Vueltas, sectores y salida, igual; firmas, récords y fantasmas, sin cambios.

**Etapa 2 · Material**

4. Chevrons naranjas que apuntan hacia arriba, en dos filas, con su halo, los dos filos y las líneas de barrido; comparar con la maqueta (E · Reactiva) en persecución, cabina y pie de pista, con los dos suelos (forzar `FloorStyle`).
5. Seguidilla del centro hacia las barreras: tranquila de lejos y cada vez más rápida al acercarte al labio.
6. Desde la subida de la cresta se ve bien contra el cielo y la ciudad; el glow no la emborrona.
7. Pausa: seguidilla congelada.

**Etapa 3 · Reacciones y sonido**

8. Al cruzarla tú o un rival: destello y onda desde el punto por donde pasa la nave.
9. Stab de sinte al cruzarla tú (también saltando), con su eco de lado a lado. Ajustar el volumen jugando y apuntar el valor.
10. El tramo naranja con latido de la barrera sigue igual alrededor de la cresta.
11. Rendimiento: FPS antes y después en la cresta de TEST HILLS, con las 8 naves.

## 12. Etapas

La cadena de `circuito-suelo-pianos-barrera`, **sin la etapa de Blender** (no hay nada que modelar):

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Montaje** | Escena de la pieza (3), colocación por `CrestWarnings` (8), `Replaces` de las balizas (7), validación | Pruebas 5–7 · Manual 1–3 · Commit `feat:` |
| **2 · Material** | Shader (4.1–4.3, 4.5), `CrestBandModel` (ritmo y fase) | Pruebas 1–2 · Manual 4–7 · Commit `feat:` |
| **3 · Reacciones y sonido** | Destello y onda (4.4), stab (5) | Pruebas 3–4 · Manual 8–11 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 13. Fuera de alcance

- Las variantes A–D de la franja, los sonidos 1–6 y 8–10, y el aviso «al acercarse».
- El motor y el salto de la nave de la maqueta.
- Cambiar la física de las crestas, el salto o el aterrizaje.
- Luces reales de la franja (solo emisivo).
- Que la franja suene para los rivales.
- Grupo AUDIO de SETTINGS.
