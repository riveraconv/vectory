# VECTORY — Spec: Sonido 1b · Motores sintéticos (prueba de combos)

Versión 1.0 · 2026-12-01 · Estado: **definido, listo para implementar (prueba)**

El motor por grabaciones de la spec `sonido-1-motor-vector` ya está implementado, pero no convenció. Esta spec cambia el **origen** del sonido del motor: en lugar de samples, el motor se **sintetiza** en C#. Suenan **dos motores a la vez**, uno de **avión** (1 a 5) y uno de **nave** (A a E), más **cinco capas**: thruster, silbido, boost y antigravedad (la quinta es el segundo motor).

Salen **25 combos** (1-A, 1-B… 5-E). Esta spec **no elige** ninguno: monta los 25 con un **selector de depuración** en el juego para probarlos conduciendo. Cuando haya uno elegido, se hará una spec corta que fije el combo y retire el selector.

Es **solo sonido**: no cambia la conducción, el boost, la física ni lo que se ve.

Maqueta de referencia: **`sonido-motor-sintetico.html`** («Vector motor sintético»). Su script tiene las clases **`BQ`, `blep`, `smf`, `makeVars`, `Eng` y `Synth`**: son el sintetizador entero y hay que **portarlas a C# tal cual**. Esta spec las describe, pero **si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa. La pista, la conducción y la cámara de la maqueta son aproximadas y no forman parte de esta spec.

Qué se queda de la spec 1:
- La lectura de entradas (velocidad, punta base, acelerar, boost, cámara) y su enganche.
- Los **buses** `Engines`, `Effects` y `Master` con su compresor (−12 dB, ratio 3).
- Los rivales en **3D** con **Doppler**, filtro de distancia y soplido (secciones 7.3 a 7.5 de la spec 1).
- Pausa, recolocación, parrilla, fantasma y menú (sección 8 de la spec 1).
- La estructura: lógica pura (mezclador) + nodos que solo conectan.

Qué se sustituye:
- El motor granular, el ralentí, el thruster por sample y el silbido (secciones 4, 6.1, 6.2, 7.1 y 7.2 de la spec 1).
- Los efectos de bus de la spec 1 en `EnginePlayer` (paso bajo «tono», paso bajo y low shelf «cabina») y los de `EngineRivals`: ahora el filtrado va **dentro** del sintetizador. Se quitan o se dejan en bypass, para no filtrar dos veces.
- Los WAV de `vectory_audio_vector.zip` **dejan de usarse**, pero **no se borran** ni se quita su código de carga hasta que haya combo elegido. Basta con no usarlos.

Rama: `feature/audio-synth-combos`. Sale de `develop` con la spec 1 ya integrada. Si la spec 1 sigue en su rama sin integrar, se apunta en el inventario y se pregunta. Versión: la siguiente **minor**, que se sube en el commit de la última etapa.

Todo lo demás del documento maestro sigue aplicando: principios, flujo por etapa, SOLID, pruebas y commits tras validación.

---

## 1. Resumen

- **Sintetizador** (`Synth`): un mezclador en C# por nave que genera el audio muestra a muestra en un `AudioStreamGenerator`. Lleva dentro dos **motores** (`Eng`) y las capas.
- **Motores**: hay 10 algoritmos, del 1 al 5 de avión y de la A a la E de nave. Todos siguen la misma curva de tono con la velocidad: graves al arrancar y subiendo más pasada la mitad.
- **Capas**: motor avión, motor nave, thruster (ligado al acelerador), silbido (alta velocidad), boost (encendido, llamarada y soplido) y antigravedad (zumbido de levitación). Cada una con interruptor y volumen.
- **Combos**: 25 parejas avión + nave. Por defecto, avión al 100 % y nave al 70 %.
- **Selector de depuración**: un panel en el juego para pasar de combo, encender o apagar capas y mover volúmenes conduciendo. Recuerda la última elección.
- Etapas:
  - **0** · Inventario.
  - **1** · Sintetizador y sonido de tu nave (combo 1-A fijo).
  - **2** · Selector de depuración.
  - **3** · Rivales con el combo.

## 2. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Qué quedó de la spec 1: clases del mezclador, nodos, buses (`default_bus_layout.tres`) y efectos de bus, y cómo se cargan los WAV.
2. Si la spec 1 está integrada en `develop` o sigue en su rama.
3. Dónde se leen, por nave, la **velocidad**, la **punta base**, **acelerar**, **boost** y la **cámara activa**. Lo normal es reutilizar lo de la spec 1 tal cual.
4. El **mix rate** del proyecto (44 100 o 48 000 Hz) y el tamaño del búfer del generador. El sintetizador trabaja a la frecuencia que le den.
5. Cuánto cuesta hoy el audio en PC y, si se puede, en Android, con tu nave y los 7 rivales. Sirve de referencia para la etapa 3.
6. Cómo se muestra hoy cualquier panel o texto de depuración, si lo hay, para que el selector siga el mismo camino.

**Si algo es dudoso, se pregunta antes de seguir.**

## 3. Entradas y suavizados

Por nave, cada **bloque** (ver 4.1):

| Entrada | Qué es |
|---|---|
| `s` | velocidad / punta base, **sin limitar por arriba** (con boost pasa de 1; con VECTOR, 496 / 396 ≈ 1,25) |
| `acc` | 1 si se pulsa acelerar |
| `boost` | 1 si el boost está activo |
| `cab` | 1 en cabina, 0 en persecución (solo tu nave) |

Suavizado por bloque, con `dt` = duración del bloque: `x ← x + (objetivo − x) · (1 − e^(−dt/τ))`.

| Valor | Objetivo | τ |
|---|---|---|
| `S` (velocidad) | `s` | 0,03 s |
| `thr` (gas) | 1 si `acc` o `boost`; 0 si no | 1/6 s |
| `bon` (boost) | `boost` | 0,2 s |
| `te` (thruster) | 1 si `acc` o `boost`; 0 si no | 1/7 s al subir · 1/2,6 s al bajar |
| `cabS` (cámara) | `cab` | 0,08 s |
| `airW` (ondulación del silbido) | 0,82 + 0,18 · sen(0,33·t) · sen(0,71·t) | 0,5 s |
| `bonE` (llamarada del boost) | `boost` | 0,08 s al encender · 0,3 s al apagar |

Derivados: `u` = `S` limitado a 0–1. `smf(x)` = smoothstep con `x` limitado a 0–1: x² · (3 − 2x). `t` es el tiempo de la carrera, que se para con la pausa.

## 4. Sintetizador (etapa 1)

### 4.1 Bloques

- El mezclador rellena el generador en **bloques de 128 muestras**. Al empezar cada bloque calcula suavizados, frecuencias, ganancias y coeficientes de filtro. Dentro del bloque, todo es muestra a muestra con esos valores fijos.
- `sr` = mix rate real del proyecto.
- Mono. Salida final: `tanh(m · master)`, siempre dentro de −1…1.
- **Generador aleatorio con semilla** por nave (xorshift o similar; nada de `GD.Randf` por muestra). Sustituye a `Math.random()` de la maqueta.

### 4.2 Ruidos

Por muestra:

- `w` y `w2`: ruido blanco uniforme en −1…1, independientes.
- `b` y `b2`: ruido marrón. `br ← (br + 0,02·w) / 1,02` y `b = 3,5 · br` (igual con `w2` para `b2`).
- `fl` (aleteo lento): `fl ← fl + (w − fl) · 0,0015`.
- El motor de avión usa `w`, `b`; el de nave, `w2`, `b2`. El thruster, el silbido y el boost usan `w`, `b`; la banda de la antigravedad, `w2`.

### 4.3 Filtros

- **Biquads** de la «Audio EQ Cookbook» (clase `BQ` de la maqueta): `lp`, `hp`, `bp` (pico de 0 dB), `ls` (low shelf) y `hs` (high shelf). Los shelves usan Q 0,707. La frecuencia se limita a 10 Hz – 0,45·`sr`.
- Coeficientes recalculados **una vez por bloque**.
- Si en la spec 1 ya hay un biquad en C#, se reutiliza si da lo mismo.

### 4.4 Osciladores

- Fase en 0–1; se suma `f / sr` por muestra y se resta 1 al pasar de 1.
- Sierra con **polyBLEP** (`blep` de la maqueta): `2·fase − 1 − blep(fase, f/sr)`.
- Seno: `sen(2π · fase)`.

### 4.5 Curva de tono

- `cv` = 0,3·`S` + 0,7·`S`² si `S` ≤ 1; si no, 1 + 0,9·(`S` − 1).
- Frecuencia base de cada motor: `fF` = (`lo` + (`hi` − `lo`)·`cv`) × (1 + 0,04·`bon`) × (1 + 0,004·sen(2,3·`t`)).
- El motor de nave usa `t` + 17, para que su vibrato no vaya en fase con el de avión.

| `S` | 0 | 0,5 | 1 | 1,25 (boost) |
|---|---|---|---|---|
| `cv` | 0 | 0,325 | 1 | 1,225 |

### 4.6 Valores de cada motor por bloque

Para cada motor, con su tabla de 4.7:

- `load` = 0,55 + 0,45·`thr`.
- **Filtro principal** `lpT`: paso bajo de (`lp0` + `lp1`·`u`) · `load` · (1 + 0,3·`bon`) Hz, con su `q`.
- **Filtro de ruido** `lpN`: paso bajo de 180 + 500·`u` Hz, Q 0,7. En **TURBOFAN**: 400 + 1500·`u` Hz.
- **Banda** `roarBP`: en **JET CORE**, 300 + 900·`u` Hz con Q 1,2. En **AFTERBURNER**, `fF` con Q 4.
- **dc**: paso alto de 30 Hz, Q 0,707.
- `drive` = `drive0` · (0,65 + 0,35·`thr`).
- **Ganancia** `g` = `gain` · (0,72 + 0,28·`thr`) · (1 + 0,2·`bon`).
- Otros: `d` = `fF`/`sr` · `dl` = 1 + 0,004·sen(0,7·`t`) · `fmI` = 1 + 3,2·`u`·`load` + `bon` · `fw` = 7 + 18·`u` · `syR` = 1,4 + 2,2·`u`·`load` + 0,5·`bon` · `D1` = mín(4000; `sr`/`fF`) · `D2` = mín(4000; `sr`/(1,5·`fF`)) · `whG` = smf((`S` − 0,3)/0,7) · `crk` = 0,0004 + 0,002·`thr`·`u` · `flR` = 0,15 + 0,25·`u`.
- Cada motor tiene su propio estado: fases `o[0..7]`, dos líneas de retardo de 4096 muestras (`cb1`, `cb2`) con un índice común y el valor `tb`. Al cambiar de algoritmo, el estado se pone a cero.

### 4.7 Los diez motores

| # | Nombre | Tipo | `lo` | `hi` | `lp0` | `lp1` | `q` | `drive0` | `gain` |
|---|---|---|---|---|---|---|---|---|---|
| 1 | JET CORE | jet | 60 | 240 | 700 | 4200 | 0,7 | 1,5 | 0,85 |
| 2 | TURBOFAN | fan | 70 | 260 | 900 | 3800 | 0,9 | 1,6 | 0,85 |
| 3 | SCRAMJET | scram | 50 | 200 | 800 | 4000 | 0,8 | 1,6 | 2,4 |
| 4 | FLYBY | flyby | 40 | 150 | 900 | 5000 | 0,7 | 1,4 | 0,8 |
| 5 | AFTERBURNER | burner | 45 | 180 | 300 | 1600 | 0,9 | 1,6 | 1,0 |
| A | PLASMA DRIVE | plasma | 45 | 190 | 320 | 3400 | 2,6 | 1,4 | 0,78 |
| B | ANTIGRAV | fm | 50 | 200 | 1800 | 3600 | 0,8 | 1,5 | 0,7 |
| C | IMPULSE ROAR | comb | 55 | 230 | 700 | 3800 | 0,8 | 1,6 | 1,45 |
| D | ION TURBINE | turb | 40 | 170 | 900 | 2400 | 0,8 | 1,5 | 0,75 |
| E | HYPERDRIVE | sync | 42 | 170 | 600 | 3000 | 1,6 | 1,5 | 0,72 |

Muestra a muestra (`T` = 2π; `w`, `b` son los ruidos del motor; el resultado `y` se multiplica luego por `g` y por el volumen de su capa):

- **1 · JET CORE**: `y` = lpT(1,2·b + 0,25·w) + 0,6·roarBP(w). Fases `o0` a `fF` y `o1` a 6·`fF`. `y` += 0,25·sen(T·o0) + 0,12·sen(2T·o0) + 0,03·`whG`·sen(T·o1). `y` = tanh(`y`·`drive`).
- **2 · TURBOFAN**: sierra polyBLEP a `fF` multiplicada por (0,85 + 5·`fl`). `y` = lpT(0,35·sierra) + lpN(1,4·b + 0,2·w). `y` = tanh(`y`·`drive`).
- **3 · SCRAMJET**: entrada = 0,15·w + 0,2·b. Con probabilidad `crk` por muestra se le suma ±0,4 (chisporroteo). Peine con realimentación: `c1` = entrada + 0,78·`cb1`[retardo `D1`, interpolación lineal]; se escribe `c1` en `cb1`. `y` = tanh(dc(lpT(`c1`))·`drive`).
- **4 · FLYBY**: `x` = b + 0,4·w. Fase `o2` a `flR`. Retardo variable `dd` = 1 + `sr`·0,004·(0,5 + 0,5·sen(T·o2)) muestras, leído de `cb2` con interpolación lineal; se escribe `x` en `cb2`. Fase `o0` a `fF`/2. `y` = lpT(`x` + 0,8·retardado) + 0,3·sen(T·o0). `y` = tanh(`y`·`drive`).
- **5 · AFTERBURNER**: `tb` ← `tb` + (w − `tb`)·0,003. Fase `o1` a 7·`fF`. `y` = lpT(1,8·b)·(0,7 + 8·`tb`) + 0,8·roarBP(w) + 0,02·`whG`·sen(T·o1). `y` = tanh(`y`·`drive`).
- **A · PLASMA DRIVE**: tres sierras polyBLEP a `fF`·1, `fF`·1,006·`dl` y `fF`·0,994/`dl`, sumadas. Más 0,3 × sierra a 2,003·`fF`. Más 0,7·sen a `fF`/2. `y` = tanh(lpT(0,35·suma)·`drive`).
- **B · ANTIGRAV**: fases `o0` a `fF`, `o1` a 1,5·`fF`, `o2` a `fF`/2 y `o3` a `fw`. `y` = sen(T·o0 + `fmI`·sen(T·o1)) + 0,6·sen(T·o2). `y` ×= 1 − 0,22·(0,5 + 0,5·sen(T·o3)). `y` = lpT(tanh(0,7·`y`·`drive`)).
- **C · IMPULSE ROAR**: entrada = 0,1·w + 0,3·b. Dos peines: `c1` = entrada + 0,92·`cb1`[`D1`] y `c2` = entrada + 0,85·`cb2`[`D2`], con interpolación lineal; se escriben en sus líneas. `y` = dc(`c1` + 0,5·`c2`). `y` = tanh(lpT(`y`)·`drive`).
- **D · ION TURBINE**: fases a `fF`, 1,5·`fF`, 2,76·`fF`, `fF`/4 y `fF`/2. Tono = (0,5·sen + 0,3·sen + 0,12·sen de las tres primeras) × (0,8 + 0,2·sen de `fF`/4). `y` = 1,6·lpN(b) + tono + 0,35 × sierra polyBLEP a `fF`/2. `y` = lpT(tanh(`y`·`drive`)).
- **E · HYPERDRIVE**: dos parejas de sync duro (sin polyBLEP, el paso bajo se encarga). Maestro `o0` a `fF`; esclavo `o1` a `fF`·`syR`. Cuando el maestro da la vuelta, `o1` = `o0`·`syR`; luego `o1` se deja en 0–1. Igual con `o2`/`o3` a `fF`·1,004. `y` = 0,5·(`o1` + `o3` − 1) + 0,6·sen a `fF`/2. `y` = tanh(lpT(`y`)·`drive`).

Si la ganancia final de un motor es < 0,0005, ese motor no se calcula en el bloque (ahorro).

## 5. Capas

| Índice | Capa | Volumen por defecto | Máximo del deslizador |
|---|---|---|---|
| 0 | Motor avión | 100 % | 200 % |
| 5 | Motor nave | 70 % | 200 % |
| 1 | Thruster | 70 % | 200 % |
| 2 | Silbido | 100 % | 300 % |
| 3 | Boost | 100 % | 200 % |
| 4 | Antigravedad | 100 % | 200 % |

Los índices son los de la maqueta. El orden de la tabla es el de pantalla. Una capa apagada suena a 0. `VO` es el volumen de la capa (100 % = 1).

### 5.1 Motores

- `eA` = motor de avión × `g` × `VO[0]` · `eB` = motor de nave × `g` × `VO[5]`.

### 5.2 Thruster

- `kHi` = smf((`S` − 0,78)/0,22).
- Ganancia `thG` = 0,26 · `te` · (1 + 0,8·`kHi`) · (1 + 0,5·`bon`) · `VO[1]`.
- Filtros: `thLP` paso bajo de 250 + 2400·`te` + 2000·`bon` Hz (Q 0,7); `thBP` paso banda de 85 Hz (Q 1,4).
- Muestra: `x` = thLP(b) + 0,9·thBP(b); `x` ×= 0,85 + 6·`fl`; `th` = tanh(2·`x`)·`thG`.

### 5.3 Silbido

- `ka` = smf((`S` − 0,6)/0,4).
- Ganancia `airG` = 0,3825 · `ka`² · `airW` · (1 + 0,45·`bon`) · (0,5 + 0,05·`cabS`) · `VO[2]`. (0,3825 = 0,085 × 4,5.)
- Cadena: w → paso banda de 1800 + 3400·mín(1,25; `S`) Hz (Q 0,9) → high shelf de 5 kHz a −6 dB → paso bajo de 14 000 · (3200/14 000)^`cabS` Hz.
- Va **después** de los filtros de cabina (6), porque tiene su propio paso bajo.

### 5.4 Boost

Detecta los flancos de `boost`:

- **Al encender**: `ign` = 1, `ign2` = 1, `thF` = 140 Hz, fase del golpe a 0.
- **Al apagar**: `wh` = 1.

Por muestra, todo multiplicado por `VO[3]`:

- **Golpe** (mientras `ign` > 0,0005): `thF` ← `thF` + (36 − `thF`)·0,00025; seno a `thF` × `ign` × 0,7 + burstBP(w) × `ign2` × 1,2. burstBP es un paso banda de 700 Hz (Q 0,8). Después `ign` ×= e^(−1/(0,28·`sr`)) e `ign2` ×= e^(−1/(0,35·`sr`)).
- **Llamarada** (mientras `bonE` > 0,001): `x` = abBP(b + 0,3·w), con abBP paso banda de 450 + 700·`u` Hz (Q 0,55). Suma tanh(2,2·`x`)·0,8·`bonE`·(0,8 + 6·`fl`) + hissHP(w)·0,05·`bonE`, con hissHP paso alto de 2600 Hz (Q 0,7).
- **Soplido al soltar** (mientras `wh` > 0,001): whBP(w)·`wh`·0,6, con whBP paso banda de 300 + 1600·`wh` Hz (Q 1,3), actualizado por bloque. `wh` ×= e^(−dt/0,45) al final de cada bloque.

### 5.5 Antigravedad

- `agF` = 48 + 30·`u` Hz · `agW` = 1,5 + 6·`u` Hz · ganancia `agG` = 0,2 · (1 − 0,3·`u`) · `VO[4]`.
- Fases a `agF`, 1,5·`agF`, 2,01·`agF` y `agW`.
- Muestra: `ag` = [sen(1) + 0,5·sen(1,5) + 0,25·sen(2,01)] × (1 − 0,3·(0,5 + 0,5·sen(`agW`))) + 1,2·agBP(w2), todo × `agG`. agBP es un paso banda de 900 + 600·`u` Hz con Q 6.

## 6. Mezcla y buses

- Por muestra: `m` = cabLS(cabLP(`eA` + `eB` + `th` + `bo` + `ag`)) + silbido. Salida: tanh(`m` · `master`).
- **Cabina** dentro del sintetizador: cabLP = paso bajo de 18 000 · (1700/18 000)^`cabS` Hz (Q 0,707); cabLS = low shelf de 140 Hz a 6·`cabS` dB.
- `master` = **0,7** por defecto (parámetro del Inspector).
- Tu nave: un `AudioStreamPlayer` (no 3D) con su `AudioStreamGenerator`, al bus `EnginePlayer` → `Engines` → `Master`. `EnginePlayer` queda **sin efectos** (los de la spec 1 se quitan o se dejan en bypass).
- El compresor de `Master` (−12 dB, ratio 3) se queda.

## 7. Combos

25 combos en este orden. Por defecto: **1-A**.

| Combo | Avión | Nave |
|---|---|---|
| 1-A … 1-E | 1 · JET CORE | A, B, C, D, E |
| 2-A … 2-E | 2 · TURBOFAN | A, B, C, D, E |
| 3-A … 3-E | 3 · SCRAMJET | A, B, C, D, E |
| 4-A … 4-E | 4 · FLYBY | A, B, C, D, E |
| 5-A … 5-E | 5 · AFTERBURNER | A, B, C, D, E |

Al elegir un combo: motor avión y motor nave **encendidos**, avión al **100 %** y nave al **70 %**. Las demás capas **no cambian**. Los niveles de los 10 motores ya están igualados entre sí en la maqueta, así que los 25 combos usan la misma mezcla. El ajuste fino por combo se hará cuando haya uno elegido.

## 8. Selector de depuración (etapa 2)

- Un **panel de depuración** (en un `CanvasLayer`) que se muestra solo con el parámetro `AudioDebug` del Inspector activo, que en esta rama va **activo**. Se abre y se cierra con **F9** y con un botón pequeño en una esquina, para poder usarlo en Android.
- Contenido, de arriba abajo:
  - **Combo**: botones ◀ y ▶ y el nombre, por ejemplo «1-A · JET CORE + PLASMA DRIVE». Teclas **Re Pág / Av Pág** para pasar combo sin abrir el panel.
  - **Capas**: las seis, en el orden de la tabla de 5. Cada una con interruptor, deslizador de volumen y su porcentaje.
  - **General**: deslizador de `master` (0–100 %).
- Además, aunque el panel esté cerrado, se ve arriba un **texto pequeño** con el combo actual («COMBO 1-A»), solo con `AudioDebug` activo.
- Funciona con ratón y táctil. No pausa el juego y se puede usar conduciendo y en la pausa.
- **Recuerda** combo, capas, volúmenes y `master` en `user://audio_debug.cfg`, y los carga al arrancar. Si el archivo no existe o está mal, se usan los valores por defecto.
- Los cambios se aplican al momento al sintetizador de tu nave y, desde la etapa 3, al de los rivales (solo el combo y los motores).
- Va aparte de SETTINGS: no toca el grupo AUDIO, que sigue en COMING SOON.

## 9. Rivales (etapa 3)

- Cada rival tiene su **sintetizador reducido** en su `AudioStreamPlayer3D` (bus `EngineRivals`, que queda **sin efectos**): los **dos motores del combo actual** y el **thruster**. Sin silbido, sin boost, sin antigravedad y sin cabina interna.
- Mezcla del rival: motores con sus volúmenes del combo (avión 100 %, nave 70 %) × **0,87**, y thruster con ganancia fija **0,15** · `te`.
- **Desafinado** `det` fijo por rival, al azar entre 0,95 y 1,07, y **Doppler** `fac` como en la spec 1 (7.3). Los dos multiplican `fF` de los dos motores.
- **Distancia**: como en la spec 1 (7.4). El filtro de distancia (paso bajo de 400 + 17 000 / (1 + d/25) Hz) va al final del mezclador del rival.
- **Soplido al pasar**: como en la spec 1 (7.5), sumado en el mezclador del rival.
- **Cabina**: el bus `EngineRivals` se apaga como en la spec 1 (5.3: 1300 Hz y volumen × 0,7), pero hecho en el mezclador del rival: su paso bajo y su volumen siguen a `cabS` de tu cámara.
- **Ahorro**: si un rival está a más de **400 m**, su mezclador entrega silencio sin calcular.
- Si con 7 rivales no da en Android (cortes o chasquidos), se avisa con lo medido antes de buscar arreglos.

## 10. Interacción con otros sistemas

Igual que la sección 8 de la spec 1, con estos cambios:

- **Pausa**: los mezcladores dejan de avanzar (`t` y los suavizados se paran) y el generador se calla. Al volver, sigue donde estaba.
- **Recolocación**: `thr`, `bon`, `te` y `bonE` a 0 al momento, sin disparar el soplido del boost.
- **Parrilla y cuenta atrás**: con la nave parada suenan los motores a `S` = 0 y la antigravedad. Si se puede leer acelerar en la cuenta atrás, el thruster ruge con él.
- **Fantasma**, **menú** y **selector de naves**: sin sonido.
- **BLADE y HAMMER**: usan el mismo combo que VECTOR hasta su spec propia.

## 11. Parámetros en el Inspector

En el objeto de ajustes de sonido, un bloque **«Sintetizador»**:

| Parámetro | Valor |
|---|---|
| `AudioDebug` | activo en esta rama |
| Combo por defecto | 1-A |
| `master` | 0,7 |
| Volúmenes por defecto de las capas | tabla de 5 |
| Tabla de los 10 motores | tabla de 4.7 |
| Bloque | 128 muestras |
| Rivales: factor de motores / thruster / distancia de corte | 0,87 / 0,15 / 400 m |

## 12. Arquitectura

Respetar la estructura de carpetas y namespaces actual. Lógica pura, sin nodos de Godot:

- **Biquad**: la `BQ` de la maqueta (o la de la spec 1, si es igual).
- **Catálogo de motores** (datos): la tabla de 4.7, los nombres y la lista de los 25 combos.
- **Motor sintético** (`Eng`, puro): `SetVariant`, `Block(...)` y `Sample(w, b, fl)`.
- **Sintetizador** (`Synth`, puro): estado, suavizados, capas y `Mix(float[] salida, int frames)`. Sin Godot: se puede probar con un array.
- **Sintetizador de rival** (puro): la versión reducida de 9.
- **Ajustes de depuración** (datos): combo, capas, volúmenes y `master`, con su carga y guardado en un formato de texto simple.
- **Nodos de Godot** (solo conectan): los reproductores con su `AudioStreamGenerator`, que en `_Process` piden frames y los empujan (`PushBuffer`), y el panel de depuración. Sin reglas dentro.

Lo que se deja de usar de la spec 1 (mezclador granular y carga de WAV) no se borra en esta spec.

## 13. Pruebas

### Pruebas unitarias mínimas

Sintetizador (etapa 1):
1. `cv`: 0 → 0 · 0,5 → 0,325 · 1 → 1 · 1,25 → 1,225.
2. `fF` de JET CORE sin boost ni vibrato: `S` = 0 → 60 Hz · `S` = 1 → 240 Hz.
3. `blep`: 0 en mitad de fase (0,5) para cualquier `dt` pequeño.
4. Biquads: un paso bajo a 1000 Hz deja pasar un seno de 100 Hz casi entero y baja uno de 8 kHz más de 30 dB.
5. Con semilla fija y las mismas entradas, la misma salida dos veces seguidas.
6. Con todas las capas apagadas, silencio exacto.
7. Los 10 motores, solos, con `S` de 0 a 1,25 en pasos de 0,25 y con y sin gas: sin NaN, salida dentro de −1…1 y con sonido (RMS > 0,01).
8. Pausa (`dt` 0): no cambia ningún suavizado.
9. Boost: al encender, `ign` = 1; al apagar, `wh` = 1; la recolocación no dispara `wh`.

Selector (etapa 2):
10. La lista de combos tiene 25, en orden 1-A … 5-E. Siguiente desde 5-E da 1-A, y anterior desde 1-A da 5-E.
11. Elegir un combo pone avión y nave encendidos al 100 % y 70 % y no toca las demás capas.
12. Guardar y cargar los ajustes devuelve lo mismo. Un archivo roto da los valores por defecto.

Rivales (etapa 3):
13. Sintetizador de rival: sin NaN, dentro de −1…1, y silencio a más de 400 m.
14. Las pruebas de Doppler, distancia y soplido de la spec 1 siguen pasando.

Las pruebas existentes siguen pasando (las del motor granular, si molestan, se apuntan y se pregunta).

### Prueba manual

**Etapa 1 · Sintetizador (combo 1-A fijo)**
1. TIME TRIAL, parado en la parrilla: zumbido grave del motor más la antigravedad. Nada de los WAV de antes.
2. Acelerar a fondo: el tono sube con la velocidad, más deprisa pasada la mitad, sin chirriar en punta.
3. Pisar y soltar a media velocidad: el thruster entra rápido y se apaga despacio; el motor queda por encima.
4. Por encima de unos 240 km/h entra el silbido, suave.
5. Boost: golpe al encender, llamarada mientras dura y soplido al soltar.
6. Cambiar a cabina: todo más apagado y con más grave; al volver, sin saltos.
7. Pausa: silencio; al volver, sigue igual.
8. Comparar con la maqueta (combo 1-A, persecución): que se parezca.

**Etapa 2 · Selector**
9. F9 abre y cierra el panel. En Android, el botón de la esquina.
10. Pasar por los 25 combos conduciendo, con Re Pág / Av Pág y con los botones: cambia al momento, sin chasquidos fuertes.
11. Apagar y encender cada capa y mover sus volúmenes: se nota al momento.
12. Cerrar el juego y abrirlo: está el último combo con sus ajustes.
13. Con `AudioDebug` apagado: no hay panel ni texto de combo.

**Etapa 3 · Rivales**
14. RACE: en la parrilla se oyen los rivales, cada uno con su tono.
15. Te pasa un rival: más agudo al acercarse, más grave al alejarse y soplido al pasar.
16. Cambiar de combo en carrera: los rivales cambian también.
17. Cabina: rivales más apagados.
18. Medir fps y audio con los 8 en la salida, en PC y Android: sin cortes ni chasquidos.

## 14. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 2 | Informe corto. Sin commit |
| **1 · Sintetizador** | Secciones 3 a 7 (combo 1-A fijo), 10 y 11 | Pruebas 1–9 · Prueba manual 1–8 · Commit `feat:` |
| **2 · Selector** | Sección 8 | Pruebas 10–12 · Prueba manual 9–13 · Commit `feat:` |
| **3 · Rivales** | Sección 9 · versión | Pruebas 13–14 · Prueba manual 14–18 · Commit `feat:` |

No se empieza una etapa sin validar la anterior.

## 15. Fuera de alcance

- Elegir el combo final y ajustar su mezcla: spec aparte cuando esté decidido.
- Borrar el motor granular, los WAV y el selector de depuración: en esa misma spec.
- Sonido propio de freno y deceleración, BLADE y HAMMER, choques, derrape, interfaz y música.
- Los deslizadores de AUDIO en SETTINGS.
- Vibración del mando.
