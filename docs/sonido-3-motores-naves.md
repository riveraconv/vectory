# VECTORY — Spec: Sonido 3 · Motores de naves estilo Wipeout

Versión 1.0 · 2026-12-02 · Estado: **definido, listo para implementar**

Cambia **el sonido del motor** de las tres naves. El motor **5-B** (AFTERBURNER + ANTIGRAV, `sonido-1c-motor-5b`) y sus capas se sustituyen por un **núcleo estilo Wipeout**, uno por nave. Ese núcleo es un **«soplo»**: aire que atraviesa resonancias afinadas a la nota del motor. Tiene una **nota casi fija** y **no tiene curva de revoluciones**. El gas no mueve unas rpm: cambia el volumen, el brillo y da un pequeño empujón de tono. Encima van capas nuevas (rugido, empuje, aire, boost, turbina y propulsor), un **golpe al retomar el gas** y una **válvula de descarga** al soltar.

Del sonido de soltar gas y frenar (`sonido-2-gas-freno` y `sonido-2b-petardeo-bola-fuego`) se queda la lógica de eventos y la bola de fuego. Cambian el **sonido del petardeo** y el **volumen del soplido**, y se añade la **válvula**.

Es **solo sonido**: no cambia la conducción, la física, el boost ni lo que se ve, salvo las dos bolas de fuego del final del golpe (7.4).

Maqueta de referencia: **`sonido-motores-naves.html`** («VECTORY · Motores de naves»). Es una página con **Web Audio**: los nodos de la maqueta se traducen a DSP en el sintetizador de C# que ya existe (`sonido-1b`, 4.1: bloques de 128 muestras en un `AudioStreamGenerator`). Esta spec da todos los valores. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa. Las funciones de referencia son `blowVoice`, `coreVoice`, `audio`, `step`, `initAudio`, `initTurb`, `initJet`, `crack`, `blow`, `bov` y `kick`. La pista, la nave, la conducción, la cámara y las teclas de la maqueta son aproximadas y no forman parte de la spec.

> **Ajustes de la maqueta.** Los valores por defecto de esta spec son los de la maqueta tal como se publicó. Si se han movido deslizadores, el botón **«Copiar ajustes»** de la maqueta da los valores en uso (capas, soltar y frenar, receta): **mandan esos** y se apuntan en el Inspector.

Rama: **`feature/audio-gas-brake`** (la misma de las specs 2 y 2b). Si la spec 2b ya está cerrada en la rama, se sigue encima. Versión: la siguiente **minor** sobre la que haya al empezar, o el siguiente **patch** si las specs 2/2b ya subieron la minor en esta rama sin integrar. Se sube en el commit de la última etapa.

Todo lo demás del documento maestro sigue aplicando: principios, flujo por etapa, SOLID, pruebas y commits tras validación.

---

## 1. Resumen

- **Núcleo por nave** (sección 4): VECTOR, BLADE y HAMMER, cada una con su soplo. Mismo comportamiento para las tres:
  - **tono casi fijo**: sube un 18 % con la velocidad y llega pronto, más un 5 % de empujón con el gas;
  - **bamboleo antigravedad**: temblor lento de volumen y de tono que va más deprisa por debajo de 200 km/h y gana amplitud hacia la punta;
  - **difuminado en punta**: por encima de 370 km/h baja al 53 % de su volumen.
- **Capas** (sección 5): rugido grave, empuje, aire de velocidad, boost, turbina alta (> 300 km/h) y propulsor de caza (> 300 km/h).
- **Soltar y frenar** (sección 6): la misma lógica de la spec 2, con estos cambios: petardeo nuevo (*pujj*), soplido al 40 % y válvula de descarga propia de cada nave.
- **Golpe al retomar el gas** (sección 7): un bucle corto del núcleo que acelera a trompicones (*woo-boo-boo-boo*), sube de tono y de volumen, revienta en un *pujj* con dos bolas de fuego y se difumina. Salta al pisar el gas desde parado o con el gas por debajo del 5 %, y al pulsar el boost (más largo y más agudo).
- **Rivales** (sección 9): suenan con el núcleo de su nave.
- **Se quitan**: los motores AFTERBURNER y ANTIGRAV, y el thruster, el silbido, el boost y la antigravedad de las specs 1b/1c, con los filtros de cabina generales.
- Etapas:
  - **0** · Inventario.
  - **1** · Núcleo de las tres naves.
  - **2** · Capas.
  - **3** · Soltar, válvula y golpe al retomar.
  - **4** · Rivales y limpieza.

## 2. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Cómo está hoy el sintetizador del 5-B: clases, bloques, ruidos, biquad (`BQ`), suavizados, capas y su Inspector.
2. Qué hay de las specs 2 y 2b: lógica de eventos de gas y freno, sonidos de soltar y frenar, bola de fuego y en qué etapa quedaron.
3. Dónde se leen por nave la **velocidad**, la **punta base**, **acelerar**, **frenar**, **boost** y la **cámara**, y si hay un sitio común para saber **qué nave** es (VECTOR, BLADE, HAMMER), tanto la tuya como cada rival.
4. El **mix rate** y si el sintetizador de rival (1b, sección 9) está en uso.
5. Si hay algo hecho para generar **osciladores de sierra** con polyBLEP y **senos**, para reutilizarlo.
6. Cuánto cuesta hoy el audio en PC y en Android con tu nave y los 7 rivales, como referencia.

**Si algo es dudoso, se pregunta antes de seguir.**

## 3. Bases

### 3.1 Traducción de la maqueta a C#

| Web Audio | En el sintetizador |
|---|---|
| `setTargetAtTime(objetivo, t, τ)` | suavizado exponencial hacia el objetivo con τ: `x ← x + (obj − x)·(1 − e^(−dt/τ))` |
| `linearRampToValueAtTime(v, t1)` | rampa lineal hasta `v` en `t1` |
| `exponentialRampToValueAtTime(v, t1)` | rampa exponencial: `x = x0·(v/x0)^((t − t0)/(t1 − t0))` |
| `BiquadFilter` paso banda y `peaking` | biquad del cookbook (la `BQ` del juego). Paso banda con pico de 0 dB. La Q es lineal |
| `BiquadFilter` **paso bajo y paso alto** | en Web Audio la Q de estos dos va **en dB**. En esta spec **ya está pasada a Q lineal** (Q = 10^(Q_dB/20)) |
| `detune` (cents) | frecuencia × 2^(cents/1200) |
| `OscillatorNode` sine / sawtooth | seno / sierra con polyBLEP (`sonido-1b`, 4.4) |
| `WaveShaper` | la curva dada, aplicada a la muestra |
| `playbackRate` de un ruido | se puede ignorar (cambia muy poco el color del ruido). Si se quiere, ver 5.1 |

- Las **envolventes** de los sonidos de un golpe (petardeo, soplido, válvula y golpe al retomar) se calculan **muestra a muestra**, porque algunas duran pocos milisegundos. Las ganancias y frecuencias que se mueven despacio pueden ir por bloque.
- **Ruidos**: el blanco de la maqueta va en **±0,5**. En esta spec se escribe `wh` = 0,5·`w`, con `w` el blanco ±1 del sintetizador (`sonido-1b`, 4.2). El **marrón** `b` es el mismo de la 1b: `br ← (br + 0,02·w)/1,02` y `b` = 3,5·`br`. Cada fuente de ruido de la maqueta es un bucle aparte con arranque al azar, así que en C# cada fuente lleva **su propio generador** con semilla (para que no salgan correladas).
- `smooth(x)` = smoothstep con x limitado a 0–1: x²·(3 − 2x).

### 3.2 Entradas y suavizados

Por nave, cada bloque:

| Valor | Qué es |
|---|---|
| `v` | velocidad en km/h |
| `VMAX` | **punta base** de la nave (VECTOR: 396) |
| `gas` | 1 si acelerar **o** boost; 0 si no |
| `bst` | 1 si el boost está activo |
| `cab` | 1 en cabina, 0 en persecución |

Suavizados nuevos, como `sm` de la maqueta:

| Valor | Objetivo | τ al subir | τ al bajar |
|---|---|---|---|
| `g` (gas) | `gas` | 0,18 s | 0,5 s |
| `b` (boost) | `bst` | 0,15 s | 0,6 s |

`g` y `b` sustituyen a `thr`, `bon`, `te` y `bonE` de la 1b para todo lo de esta spec.

**Umbrales en km/h**: los de esta spec son los de VECTOR (punta 396, 496 con boost). En BLADE y HAMMER se escalan por **su punta base / 396**, para que caigan en el mismo punto de su curva. Por ejemplo, 370 km/h de VECTOR es 0,934 × su punta.

## 4. Núcleo (etapa 1)

### 4.1 Tono (la receta)

Con los valores de la receta (sección 11):

- `s` = (1 − e^(−`v`/`sat`)) / (1 − e^(−`VMAX`/`sat`)), con `sat` = 140 km/h.
- `Pn` = 1 + `rise`·mín(1,15; `s`) + `push`·`g` + 0,06·`b`, con `rise` = 0,18 y `push` = 0,05.
- **Factor de tono** `rate` = `Pn` / (1 + `rise` + `push`). Va de unos 0,81 parado y sin gas a 1 en punta con gas.
- **Bajón de vueltas** (sustituye a 4.1 de la spec 2): con el bajón activo, `rate` ×= 1 − 0,06·`unl`·mín(1; `v`/`VMAX`). `unl` sigue como en la spec 2.
- El núcleo sigue a `rate` con τ **0,09 s**.

### 4.2 El soplo

Cada núcleo es la suma de:

- **Bandas**: por cada banda `[ratio, amp, Q]`, un paso banda de `f0`·`ratio`·`rate` Hz con esa Q, sobre un ruido blanco `wh`. Ganancia fija = `amp` · 0,13 / (0,29 · √((`f0`·`ratio`/Q) / (`sr`/2))). Esto iguala el nivel de bandas de distinta anchura. Se calcula una vez con la frecuencia de reposo.
- **Cuerpo**: ruido marrón `b` → paso bajo de 0,6·`f0`·`rate` Hz (Q 1,08) × `body`.
- **Tono** (solo si `tone` > 0): dos osciladores a `f0`·`rate`, desafinados −7 y +7 cents. Cada uno es la suma de senos de los armónicos 1, 2, 3 y 4 con amplitudes 1 · 0,35 · 0,15 · 0,06, **normalizada a pico 1** (× 0,857). Ganancia de cada uno: `tone` · 0,22.
- Todas las frecuencias del núcleo siguen a `rate` con τ 0,09 s.

### 4.3 Los tres núcleos

| Nave | `f0` (Hz) | Bandas `[ratio, amp, Q]` | `body` | `tone` | `lpb` (Hz) |
|---|---|---|---|---|---|
| **VECTOR** | 270 | [1; 1; 10] · [2; 0,5; 8] · [0,5; 0,35; 6] | 0,6 | — | 1800 |
| **BLADE** | 392 | [1; 1; 14] · [1,5; 0,4; 12] · [2; 0,35; 10] | 0,3 | — | 2800 |
| **HAMMER** | 247 | [1; 0,8; 9] · [2; 0,4; 8] | 0,6 | 0,45 | 1700 |

VECTOR suena a carreras, BLADE a militar (más agudo y tenso, con una quinta) y HAMMER a industrial (más grave, con zumbido de máquina). Las otras seis versiones probadas están en `design/motores-naves-soplos.md`, por si algún día se quieren.

### 4.4 Cadena del núcleo

soplo → **filtro** paso bajo (Q 1,07) → **bamboleo de volumen** → **ganancia del núcleo**.

- Filtro: `lpb` + `bright`·5200·`g` + 1500·`b` − (300 en cabina) Hz, τ 0,05 s. `bright` = 0,7.
- **Bamboleo** (4.5): ganancia 1 + `prof` · sen(2π · `wr` · t).
- **Ganancia**: `capaNúcleo` · `hiF` · (0,5 + 0,5·`g` + 0,15·`b`) · (0,9 en cabina; 1 en persecución), τ 0,03 s.
- **Difuminado en punta**: `kH` = (`v` − 370)/26 limitado a 0–1; `hiF` = 1 − (1 − 40/75) · smooth(`kH`). Por encima de 396 km/h, y con el boost, se queda en 0,533.

### 4.5 Bamboleo antigravedad

- **Ritmo**: `wr` = `wobFast` + (2,2 − `wobFast`) · mín(1; `v`/200) Hz, con `wobFast` = 3,6 Hz. Es 3,6 Hz parado y 2,2 Hz desde 200 km/h.
- **Amplitud extra en altas**: `wd` = 1 + (`wobDeep` − 1) · ((`v` − 200)/(`VMAX` − 200) limitado a 0–1), con `wobDeep` = 1,6.
- **Volumen**: `prof` = mín(0,45; `wob`·0,16·`wd`), con `wob` = 0,4.
- **Tono**: un seno a 0,32·`wr` Hz con amplitud `wob`·9·`wd` cents, sumado al `detune` de **todas las bandas y de los osciladores de tono** del núcleo.
- `wr`, `prof` y la amplitud de tono se suavizan con τ 0,3 s, 0,2 s y 0,2 s.

## 5. Capas (etapa 2)

Cada capa tiene su **interruptor** y su **volumen** (`capa`, 100 % = 1) en el Inspector (sección 11). Una capa apagada vale 0. Todas se suman a la mezcla (8).

### 5.1 Rugido grave

- `b` → paso bajo de 110 + 120·`g` + 80·`b` Hz (Q 1,10), τ 0,05 s.
- Ganancia: `capa` · (0,25 + 0,75·`g`) · 0,9.
- En la maqueta este ruido se reproduce a velocidad 0,8 + 0,3·`v`/`VMAX` (un ruido marrón algo más claro a más velocidad). Se puede imitar subiendo un poco la frecuencia del paso bajo con la velocidad, o ignorarlo.

### 5.2 Empuje

- `wh` → paso banda de 900 + 1400·`v`/`VMAX` + 800·`b` Hz (Q 0,8).
- Ganancia: `capa` · `g` · 0,28 · (0,35 + 0,65·mín(1; `v`/`VMAX`)) · (0,6 en cabina).

### 5.3 Aire de velocidad

- `va` = mín(1,3; `v`/`VMAX`).
- `wh` → paso alto de 2000 + 2500·`va` Hz (Q 1,08), τ 0,1 s.
- Ganancia: `capa` · `va`² · 0,22 · (1 en cabina; **0,5 en persecución**), τ 0,1 s.

### 5.4 Boost

- **Rugido sostenido**: `b` → paso bajo de 650 Hz (Q 1,11), × `capa` · `b` · 0,55.
- **Soplido al encender** (cuando el boost pasa a activo): `wh` → paso banda (Q 1,2) que sube en exponencial de 250 a 2800 Hz en 0,66 s. Ganancia de 0 a 0,55 en rampa lineal en 0,275 s y luego exponencial hasta 0,001 a los 1,1 s. Se quita a los 1,2 s. En la maqueta no depende del volumen de la capa. Aquí se multiplica por `capa` para que se apague con ella.

### 5.5 Turbina alta

Silbido de turbina muy revolucionada, discreto, que entra por encima de 300 km/h.

- `kT` = (`v` − 300)/96 limitado a 0–1 · `sT` = smooth(`kT`).
- `fT` = 2300 + 1500 · ((`v` − 300)/196 limitado a 0–1) Hz, τ 0,12 s. Va de 2300 Hz a 300 km/h a 3800 Hz a 496 km/h.
- Cuatro senos a `fT` × 1 · 1,5 · 2,01 · 0,5, con ganancias 0,6 · 0,22 · 0,12 · 0,18. Llevan un vibrato de 5,3 Hz y ±4 cents.
- Más `wh` → paso banda de `fT` Hz (Q 9) × 0,9.
- Todo → paso alto de 1400 Hz (Q 1,08) → ganancia `capa` · `sT` · 0,05 · (0,55 + 0,45·`g`), τ 0,1 s.

### 5.6 Propulsor de caza

Grito agudo y rasgado tipo F-22, con poco aire. Entra por encima de 290 km/h.

- `kJ` = (`v` − 290)/110 limitado a 0–1 · `sJ` = smooth(`kJ`) · `vj` = mín(1,25; `v`/`VMAX`).
- **Rasgado**: `wh` → paso banda de 1300 + 700·`vj` + 500·`b` Hz (Q 1,6) → × 1,6 → tanh(3·x) → × 0,55.
- **Grito**: tres sierras (polyBLEP) a `fJ` = 1050 + 400·`vj` + 250·`b` Hz: `fJ` −9 cents, `fJ` +9 cents y 2,003·`fJ`, con ganancias 0,6 · 0,6 · 0,4 → paso banda de 2200 + 900·`vj` + 600·`b` Hz (Q 2,2) → × 0,22. Frecuencias con τ 0,2 s y filtros con τ 0,15 s.
- **Chisporroteo**: impulsos sueltos, unos 290 por segundo. En cada muestra, con probabilidad 288/`sr` (0,006 a 48 kHz), un impulso de ±1 (15 % de las veces) o de ±0,35 (el resto), con signo al azar → paso alto de 1800 Hz (Q 1,08) → × 0,9.
- **Cuerpo**: `b` → paso bajo de 700 Hz (Q 1,08) → × 0,25.
- Todo → paso alto de 600 Hz (Q 1,08) → ganancia `capa` · `sJ` · 0,09 · (0,35 + 0,65·`g`) · (1 + 0,5·`b`) · (0,6 en cabina), τ 0,12 s.

## 6. Soltar y frenar (etapa 3)

La **lógica de eventos** de la spec 2 (sección 3) no cambia: disparo al soltar el gas por encima de 0,35 de la punta, `liftWin`, golpes del petardeo con su fuerza `a` y su boca, `brS` y `mgT`. La **bola de fuego** de la spec 2b tampoco cambia. Solo cambia lo que suena.

### 6.1 Petardeo nuevo (*pujj*)

Sustituye al sonido de 4.2 de la spec 2, el de tono grave tipo tambor, que no gustó. Cada golpe, con fuerza `a` y `amp` = `a` · 0,7 · `lv` (`lv` = volumen al soltar):

- **Puj**: `b` → paso bajo (Q 1,11) que empieza en (700 + 400·aleatorio) Hz y baja en exponencial a 220 Hz en 0,18 s. Ganancia: de 0 a 1,5·`amp` en rampa lineal en 8 ms y, desde los 20 ms, exponencial hacia 0 con τ 0,075 s.
- **Jj**: `wh` → paso banda de (900 + 300·aleatorio) Hz (Q 0,8). Ganancia: de 0 a 0,35·`amp` en rampa lineal en 15 ms y, desde los 30 ms, exponencial hacia 0 con τ 0,1 s.
- Se quita a los 0,7 s. Si llega un golpe mientras suena otro, suenan los dos (no se sustituye). Basta con un grupo de 6 voces, reciclando la más vieja.
- `brillo` = 1 en el petardeo normal (las dos frecuencias de inicio se multiplican por él). El pop del golpe al retomar usa 1,3 (7.4).

### 6.2 Soplido al soltar

Igual que en 4.3 de la spec 2, con la ganancia **× 0,4**: bwBP(`w`) · `bw` · 0,45 · (0,3 + 0,7·`bwU`) · `lv` · **0,4**.

### 6.3 Válvula de descarga (nueva)

Aire agudo neumático que aletea (*tu-tu-tu-tu*) y se frena, como los coches de tuning. Salta **con el soplido**, en el mismo evento de soltar el gas (spec 2, 3.2), si la válvula está activa. Cada nave tiene la suya:

| Nave | `f0` | `f1k` | Q | `pk` | Aleteo (ritmo inicial → final, Hz) | Forma | `sm` (Hz) | `d` (s) | Pssh |
|---|---|---|---|---|---|---|---|---|---|
| **VECTOR** | 2543 | 0,714 | 1,42 | 6237 | 15,37 → 13,95 | sierra | 96,6 | 0,535 | no |
| **BLADE** | 3294 | 0,645 | 3,94 | 6114 | 22,98 → 7,94 | cuadrada | 91,1 | 1,066 | 0,388 |
| **HAMMER** | 3662 | 0,732 | 1,60 | 5491 | 21,55 → 13,06 | cuadrada | 81,9 | 1,046 | 0,271 |

Con `vol` = `ov` · (0,4 + 0,6·`u`) (`ov` = volumen de la válvula, `u` = velocidad/punta limitada a 1):

- **Aire**: `wh` → paso alto de 1600 Hz (Q 1,08) → paso banda de `f0` (Q de la tabla) que baja en exponencial a `f0`·`f1k` en `d` → `peaking` a `pk` Hz (Q 3, +6 dB) → **aleteo** → **envolvente**.
- **Aleteo**: ganancia = 0,5 + 0,5 · pasobajo(`osc`), con `osc` una onda de ±1 (sierra que sube o cuadrada, según la tabla) cuyo ritmo baja en exponencial del inicial al final en `d`. El paso bajo es de `sm` Hz (Q 1,08) y redondea cada golpe. Va muestra a muestra.
- **Envolvente**: de 0 a 1,4·`vol` en rampa lineal en 15 ms y, desde los 50 ms, exponencial hacia 0 con τ `d`/3. Se quita a los 2,2·`d`.
- **Pssh** (BLADE y HAMMER): `wh` → paso alto de 3000 Hz (Q 1,08), con ganancia `pssh`·0,9·`vol` y, desde los 10 ms, exponencial hacia 0 con τ 0,06 s.

En la maqueta, estos valores salen de una semilla fija por nave. Aquí van **ya calculados**: no hace falta portar el generador.

### 6.4 Frenar

El sonido del freno (aire y magnético, spec 2, sección 5) **no cambia**, salvo una cosa: la parte del magnético que retorcía la **antigravedad** (5.2, primer punto) se quita, porque la capa de antigravedad desaparece (sección 8).

## 7. Golpe al retomar el gas (etapa 3)

### 7.1 Cuándo salta

- **Al pisar el gas** (`gas` pasa de 0 a 1) si, en el frame anterior, `g` < **0,05** o `v` < **5 km/h**. Así suena **una vez** al arrancar desde parado, también desde la parrilla al dar la salida, y al volver a acelerar tras soltar del todo. No vuelve a sonar mientras sigas pisando, ni con un toque corto de gas que no llegue a bajar del 5 %.
- **Al pulsar el boost** (`bst` pasa de 0 a 1) con `v` > 60 km/h: versión **larga** (× 1,5 de duración) y **más aguda** (× 1,5 de tono).
- Solo hay **un golpe** a la vez: si salta otro, el anterior se corta (7.3).
- Se puede desactivar en el Inspector.

### 7.2 Cómo suena

Con `d` = `kickDur` · `dur` (1,4 s, o 2,1 s con boost), `fade` = `kickFade` · `dur` (0,6 s, o 0,9 s), `kv` = volumen del golpe y `t0` el instante del disparo. El pico llega en `tp` = `t0` + 0,8·`d`.

- **Voz**: una **copia del núcleo de la nave** (bandas, cuerpo y tono de 4.2), con su propio `rate`:
  - empieza en `r0` = `rate`(t0) · `kickLow` · `pitch` (`kickLow` = 0,5, una octava por debajo; `pitch` = 1, o 1,5 con boost);
  - desde `t0` + 10 ms sube hacia `r1` = `r0` · (1 + `kickRev`) con τ `d`/2,2 (`kickRev` = 0,55);
  - desde `tp` se desliza hacia `rate`(t0) con τ 0,7·`fade`, para empalmar con la nota del núcleo;
  - **sin** bamboleo.
- **Filtro**: paso bajo (Q 1,14) que sube en exponencial de 900 Hz en `t0` a 4500 Hz en `tp`. Desde ahí va hacia el valor del filtro del núcleo (4.4) con τ 0,8·`fade`.
- **Boo-boo**: ganancia = 0,5 + `lg` · sen(fase del `lfo`):
  - ritmo del `lfo`: 7 Hz (`kickBoo`) en `t0`, sube en exponencial a 11,2 Hz en `t0` + 0,5·`d`, sube en exponencial a 7·`kickAcc` = 49 Hz en `tp` (`kickAcc` = 7) y desde ahí va hacia 63,7 Hz con τ `fade`;
  - `lg`: 0,5 hasta `t0` + 0,55·`d`, baja en rampa lineal a 0,12 en `tp` y desde ahí va hacia 0 con τ 0,6·`fade`. Así los golpes se funden en un tono continuo.
- **Volumen**: `amp` = 3 · `kv`. Ganancia: 0,25·`amp` en `t0`, sube en rampa lineal a `amp` en `tp` y desde ahí exponencial hacia 0 con τ `fade`. Se quita en `tp` + 5·`fade`.
- El núcleo **no** se aparta ni baja mientras suena el golpe.

### 7.3 Corte

Si se **suelta el gas** (`gas` pasa de 1 a 0) mientras suena el golpe, se corta: su ganancia va a 0 con τ 15 ms y se quita a los 0,1 s. Si aún no había llegado al pico, no hay pop ni bolas.

### 7.4 Pop final

En `tp`, si el golpe sigue sonando:

- un **petardeo** de 6.1 con `a` = 1, `amp` = 0,7 · 1,6 · `kv` y `brillo` = 1,3;
- **dos bolas de fuego** (spec 2b), una en cada boca de la nave, con `a` = 1 y 0,9. En HAMMER, en las dos bocas que use el petardeo. Si la nave tiene una sola boca, una bola con `a` = 1.

## 8. Mezcla, buses y lo que se quita (etapas 1 y 2)

- **Mezcla**: `m` = núcleo + rugido + empuje + aire + boost + turbina + propulsor + petardeo + soplido + válvula + golpe + freno. Salida: tanh(`m` · `master`).
- **Sin filtros de cabina generales**: la maqueta no los tiene. La cabina solo cambia lo que dice cada capa (núcleo, empuje, aire, propulsor). Se quitan cabLP y cabLS de la 1b y su suavizado.
- `master`: empezar en **1** y ajustarlo **de oído** comparando con la maqueta (persecución y cabina, a 0, a 250 y en punta) hasta que el núcleo suene al mismo nivel. Se apunta el valor. La maqueta lleva al final un compresor (−14 dB, ratio 4). En el juego se queda el compresor de `Master` (−12 dB, ratio 3).
- **Se quitan** del sintetizador, con sus parámetros y sus pruebas:
  - los motores **AFTERBURNER** y **ANTIGRAV** (catálogo de la 1c);
  - el **thruster**, el **silbido**, el **boost** (golpe, llamarada y soplido) y la **antigravedad** de la 1b (5.2 a 5.5);
  - los suavizados que solo usaban ellos (`thr`, `bon`, `te`, `cabS`, `airW`, `bonE`), si nadie más los lee.
- El bus `EnginePlayer` y el compresor de `Master` se quedan como están.

Orden: en la **etapa 1** se cambian los dos motores por el núcleo y se apagan las capas viejas. En la **etapa 2** entran las capas nuevas y se borran las viejas.

## 9. Rivales (etapa 4)

- El sintetizador reducido de cada rival (1b, sección 9) cambia los dos motores por el **núcleo de su nave** (4.2 y 4.3), con su `rate` de 4.1 calculado con su velocidad y su gas, y el filtro de 4.4. No lleva bamboleo, difuminado, capas, golpe ni válvula.
- El **thruster** del rival de la 1b se cambia por el **empuje** (5.2) con ganancia fija 0,15 · `g` del rival.
- Ganancia del núcleo del rival: × **0,87**, como hasta ahora.
- El **desafinado** `det` de cada rival y el **Doppler** `fac` multiplican su `rate`, como antes multiplicaban `fF`.
- Distancia, filtro de distancia, soplido al pasar, cabina y corte a 400 m: **igual** que en la 1b.
- Con el sintetizador de rival cambiado, se borran del todo los restos de AFTERBURNER y ANTIGRAV.
- Si con 7 rivales no da en Android (cortes o chasquidos), se avisa con lo medido antes de buscar arreglos.

## 10. Interacción con otros sistemas

- **Pausa**: no avanza nada (ni suavizados, ni envolventes, ni el golpe). Al volver, sigue igual.
- **Recolocación**: `g`, `b`, `unl` y `brS` a 0 al momento. Se cortan sin sonido el golpe al retomar, la válvula, el soplido y los petardeos que hubiera. No salta el golpe al volver a pisar si la recolocación deja la nave con el gas pisado (cuenta como si `g` fuera 1).
- **Parrilla y cuenta atrás**: con la nave parada suena el núcleo en reposo (`rate` ≈ 0,81, ganancia 0,5). Si se puede pisar el gas en la cuenta atrás, el golpe salta al pisar (desde parado). Si no, salta al dar la salida si el jugador ya tiene pisado el gas: se dispara en el primer frame de carrera con `gas` = 1.
- **Terminada**: todo sigue sonando igual tras la meta.
- **Fantasma**, **menú** y **selectores**: sin sonido.
- **SETTINGS**: el grupo AUDIO sigue en COMING SOON.

## 11. Parámetros en el Inspector

En el bloque **«Sintetizador»** del objeto de ajustes de sonido. Si se usó «Copiar ajustes» en la maqueta, mandan esos valores.

**Capas** (encendidas todas)

| Capa | Volumen |
|---|---|
| Núcleo | 100 % |
| Rugido grave | 70 % |
| Empuje | 60 % |
| Aire de velocidad | 50 % |
| Boost | 100 % |
| Turbina alta | 60 % |
| Propulsor de caza | 50 % |

**Receta**

| Parámetro | Valor |
|---|---|
| `rise` · subida de tono con la velocidad | 18 % |
| `sat` · velocidad a la que llega el tono | 140 km/h |
| `push` · empujón de tono por gas | 5 % |
| `bright` · brillo por gas | 70 % |
| `wob` · bamboleo | 40 % |
| `wobFast` · ritmo del bamboleo a 0 km/h | 3,6 Hz |
| `wobDeep` · amplitud del bamboleo en punta | × 1,6 |
| Difuminado del núcleo | de 370 km/h a la punta, hasta 40/75 |
| `master` | 1 (ajustar de oído, sección 8) |

**Soltar, frenar y golpe** (encendidos todos)

| Parámetro | Valor |
|---|---|
| Bajón de vueltas · petardeo · soplido · válvula · freno aire · freno magnético · golpe al retomar | sí |
| `lv` · volumen al soltar (petardeo y soplido) | 100 % |
| `ov` · volumen de la válvula | 100 % |
| `bv` · volumen de freno | 100 % |
| `kv` · volumen del golpe | 100 % |
| `kickLow` · tono del golpe respecto al núcleo | 50 % |
| `kickRev` · subida de tono del golpe | 55 % |
| `kickDur` · duración | 1,4 s |
| `kickBoo` · ritmo del boo-boo al empezar | 7 Hz |
| `kickAcc` · aceleración del boo-boo al final | × 7 |
| `kickFade` · difuminado final | 0,6 s |
| Umbral de gas / velocidad de parado | 5 % / 5 km/h |
| Golpe del boost: velocidad mínima / duración / tono | 60 km/h / × 1,5 / × 1,5 |

**Núcleos y válvulas**: las tablas de 4.3 y 6.3, como datos por nave.

## 12. Arquitectura

Respetar la estructura de carpetas y namespaces actual. Lógica pura, sin nodos de Godot:

- **Catálogo de núcleos** (datos): las tablas de 4.3 y 6.3, por nave.
- **Núcleo soplo** (puro): bandas, cuerpo y tono, con `SetRate` y su `detune` de bamboleo. Lo usan tu nave, el golpe al retomar y los rivales.
- **Capas** (puras): rugido, empuje, aire, boost, turbina y propulsor. Cada una recibe `v`, `VMAX`, `g`, `b` y `cab`.
- **Voces de un golpe** (puras, con grupo reutilizable): petardeo *pujj*, válvula, soplido del boost y golpe al retomar. Cada una con su envolvente muestra a muestra.
- **Golpe al retomar** (puro): decide cuándo salta y cuándo se corta (7.1 y 7.3), y emite el evento del pop para el sonido y para la bola de fuego en el mismo frame.
- **Sintetizador** (puro): suavizados, receta, mezcla y `Mix(float[] salida, int frames)`.
- **Nodos de Godot** (solo conectan): los de ahora. La bola de fuego del pop sale por el mismo camino que la del petardeo (spec 2b).

## 13. Pruebas

### Pruebas unitarias mínimas

Núcleo (etapa 1):

1. `rate`: parado y sin gas = 1/(1,23) ≈ 0,813; en punta con gas = 1; con el bajón, sin gas y en punta, × 0,94.
2. `hiF`: 1 a 370 km/h y por debajo; 0,533 a 396 km/h y por encima (VECTOR).
3. Bamboleo: `wr` = 3,6 Hz a 0 km/h y 2,2 Hz desde 200; `wd` = 1 hasta 200 y 1,6 en punta.
4. Ganancia de las bandas: dos bandas con la misma `amp` y Q distinta dan un RMS parecido (±3 dB) con ruido blanco.
5. Los tres núcleos, de 0 a 496 km/h, con y sin gas: sin NaN, salida dentro de −1…1 y con sonido (RMS > 0,01).
6. Con la misma semilla, la misma salida dos veces seguidas.

Capas (etapa 2):

7. Turbina y propulsor: ganancia 0 por debajo de 300 y 290 km/h; a pleno en punta.
8. Aire: en persecución, la mitad que en cabina.
9. Con todas las capas apagadas y el núcleo apagado, silencio exacto.
10. Las pruebas que quedan de la 1b y la 1c (las de los motores quitados se borran) siguen pasando.

Soltar, válvula y golpe (etapa 3):

11. Petardeo: un golpe suena (pico > 0,1) y a los 0,5 s está por debajo de 0,01. Sin tono fijo: su espectro no tiene un pico estrecho por debajo de 300 Hz.
12. Soplido: ganancia × 0,4 respecto a la spec 2.
13. Válvula: salta con el soplido al soltar por encima de 0,35 de la punta; nunca por debajo. Cada nave usa su fila de la tabla. Se apaga antes de 2,2·`d`.
14. Golpe: salta al pisar desde `v` = 0; salta al pisar con `g` < 0,05; **no** salta con `g` ≥ 0,05 y `v` ≥ 5; salta **una sola vez** por pisada.
15. Golpe del boost: salta al pulsar el boost a más de 60 km/h, con duración y tono × 1,5.
16. Corte: soltar el gas antes de `tp` corta el golpe sin pop ni bolas; después de `tp`, el pop y las bolas ya salieron una sola vez.
17. Pausa y recolocación: nada avanza; tras recolocar no queda ninguna voz sonando.

Rivales (etapa 4):

18. Sintetizador de rival con el núcleo de cada nave: sin NaN, dentro de −1…1, silencio a más de 400 m.
19. Las pruebas de Doppler, distancia y soplido siguen pasando.

### Prueba manual

**Etapa 1 · Núcleo**
1. TIME TRIAL con VECTOR, parado: soplo grave con su temblor, más rápido que en marcha. Nada del 5-B.
2. Acelerar a fondo: no hay subida de revoluciones de coche. La nota sube poco y pronto, se abre de agudos con el gas y tiembla más despacio y más ancho en altas.
3. De 370 km/h a la punta, el núcleo se difumina y queda más atrás.
4. Soltar y pisar: cambia el volumen y el brillo, no unas rpm.
5. Repetir con BLADE (más agudo y tenso) y HAMMER (más grave, con zumbido).
6. Comparar con la maqueta (cada nave, persecución y cabina): que se parezca, y ajustar `master`.

**Etapa 2 · Capas**
7. Rugido y empuje con el gas; aire en altas (más bajo en persecución); rugido y soplido del boost.
8. Por encima de 300 km/h: turbina aguda y discreta y grito del propulsor, sin tapar al núcleo.
9. Cabina: núcleo, empuje y propulsor algo más bajos; aire más alto.

**Etapa 3 · Soltar y golpe**
10. Soltar a más de 150 km/h: bajón de vueltas, *pujj* del petardeo con sus bolas de fuego, soplido más bajo que antes y la válvula *tu-tu-tu*. Cada nave con su válvula.
11. Arrancar desde parado: golpe *woo-boo-boo-boo* que acelera, sube de tono y volumen, hace *pujj* con dos bolas de fuego y se difumina hasta la nota del núcleo.
12. Soltar del todo, esperar a que el gas baje del 5 % y pisar: golpe. Un toque corto sin llegar al 5 %: nada.
13. Pulsar el boost a más de 60 km/h: golpe más largo y más agudo.
14. Soltar en mitad del golpe: se corta, sin pop.
15. Frenar: aire y magnético como antes.

**Etapa 4 · Rivales**
16. RACE: los rivales suenan cada uno con el núcleo de su nave, con Doppler y soplido al pasar.
17. Medir fps y audio con los 8 en la salida, en PC y Android: sin cortes ni chasquidos.

## 14. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 2 | Informe corto. Sin commit |
| **1 · Núcleo** | Secciones 3, 4 y lo de 8, 10 y 11 que les toca | Pruebas 1–6 · Prueba manual 1–6 · Commit `feat:` |
| **2 · Capas** | Sección 5 y lo que se quita de 8 | Pruebas 7–10 · Prueba manual 7–9 · Commit `feat:` |
| **3 · Soltar y golpe** | Secciones 6 y 7 | Pruebas 11–17 · Prueba manual 10–15 · Commit `feat:` |
| **4 · Rivales** | Sección 9 · versión | Pruebas 18–19 · Prueba manual 16–17 · Commit `feat:` |

No se empieza una etapa sin validar la anterior.

## 15. Fuera de alcance

Ideas guardadas para más adelante, cada una en su spec:

- **Cola del boost**: un silbido que baja de tono al acabarse la barra.
- **Sonido de pista**: soplido al pasar cerca de los muros (en estéreo), eco y graves en los túneles y golpe con rebote de antigravedad al aterrizar tras una cresta.
- **Rivales con núcleos distintos** (por ejemplo, uno por rival) y un Doppler más marcado al adelantar.
- Los deslizadores de AUDIO en SETTINGS, la música, los choques, el derrape, los daños y la interfaz.
