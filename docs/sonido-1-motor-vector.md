# VECTORY — Spec: Sonido 1 · Motor de VECTOR

Versión 1.0 · 2026-11-26 · Estado: **definido, listo para implementar**

Primera spec de **sonido**. Hasta hoy el juego no tiene audio. Esta spec monta el **motor de VECTOR**: un **ralentí**, el **motor**, que sube de vueltas con la velocidad, un **thruster** que sigue al acelerador y un **silbido de aire** hacia la punta. Cambia con la **cámara**: abierto en persecución y apagado por el casco en cabina. Monta también los **rivales**, que suenan en 3D, con **efecto Doppler** y un **soplido** cuando te pasan cerca.

Es **solo sonido**: no cambia la conducción, el boost, la física ni lo que se ve.

Plan del sonido (se irá completando sobre la marcha):

1. **Motor de VECTOR** (esta).
2. Freno, deceleración y boost.
3. Motores de BLADE y HAMMER.
4. Resto de efectos (choques, derrape, aterrizaje, interfaz…).
5. Música.

Maqueta de referencia: el artefacto **«Vector motor y thruster»** (claude.ai/artifact/LAjXHCCGcdCTTQh1QCQa1q). Se decidió con **RALENTÍ · VECTOR propio v1**, **MOTOR · #53 referencia**, **THRUSTER · C · Ronco** y **PUNTA A · trozos cortos**. Las otras opciones de sus desplegables (#12, propio v2, thrusters A y B y puntas B y C) quedan descartadas.

Los valores de esta spec son los de la maqueta. **Si algo no cuadra entre esta spec y la maqueta, manda la maqueta** y se avisa. La pista, las naves, la conducción, el boost y la cámara de la maqueta son aproximados: no son parte de esta spec. Lo único que se toma de su conducción es la velocidad punta como referencia: en la maqueta, la punta base es 432 km/h y con boost llega a 547 km/h.

Archivos de sonido (**`vectory_audio_vector.zip`**), WAV mono a 44,1 kHz y 16 bits:

| Archivo | Qué es | Duración |
|---|---|---|
| `vector_motor.wav` | Motor (pod racer #53) | 2,85 s |
| `vector_ralenti.wav` | Ralentí propio, bucle sin costura | 8,0 s |
| `vector_thruster.wav` | Thruster Ronco, bucle sin costura | 4,0 s |

El motor es material de Star Wars. Vale porque VECTORY es de uso personal y no se publica.

Se apoya en lo que ya existe:
- La **velocidad** de cada nave y su **punta base** (el factor `th` de `efectos-velocidad` es velocidad / punta base, limitado a 0–1; aquí se usa sin limitar por arriba, ver 3.1).
- Las entradas de **acelerar** y **boost** de cada nave (`conduccion-avanzada`, `boost`).
- La **cámara**, en persecución o cabina.
- El grupo **AUDIO** de `settings` (MASTER, MUSIC, ENGINES, EFFECTS), que sigue en COMING SOON: esta spec deja los buses preparados para él.
- La pausa, la recolocación, la parrilla y la cuenta atrás, el fantasma y el menú.

Rama: `feature/audio-engine-vector`, que sale de `develop`. Versión: la siguiente **minor** sobre la que haya al empezar. Se sube en el commit de la última etapa.

Todo lo demás del documento maestro sigue aplicando: principios, flujo por etapa, SOLID, pruebas y commits tras validación.

---

## 1. Resumen

- **Motor**: se reproduce `vector_motor.wav` en **trocitos muy cortos** (granular). Cada trozo sale de la posición del archivo que toca a la velocidad, con el tono que toca. Así el sonido sigue a la velocidad, acelere o frene, y nunca se acaba.
- **Ralentí**: `vector_ralenti.wav`, también a trozos. Domina parado y se funde con el motor entre unos 20 y 150 km/h.
- **Punta**: a partir de unos 300 km/h, los trozos del motor se hacen más cortos y seguidos, y el tono sigue subiendo, sin pasarse.
- **Thruster**: bucle de `vector_thruster.wav` ligado al **acelerador**, no a la velocidad. Entra rápido al pisar, se apaga despacio al soltar y empuja más a partir de unos 350 km/h y con boost.
- **Silbido de aire**: ruido filtrado que entra hacia los 260 km/h y crece hasta la punta.
- **Cabina**: el motor y los rivales más apagados, con más grave en el motor. El silbido, más bajo y apagado.
- **Rivales**: el mismo motor en 3D, cada uno con su tono, Doppler, filtro de distancia, thruster y un soplido al pasarte cerca.
- Etapas:
  - **0** · Inventario.
  - **1** · Motor y ralentí de tu nave.
  - **2** · Thruster, silbido y cabina.
  - **3** · Rivales.

## 2. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Qué hay hoy de audio en el proyecto: buses (`default_bus_layout.tres`), nodos de audio y cualquier código de sonido.
2. Cómo leer, **para cada nave** (tú y los rivales), la **velocidad**, la **punta base**, la **velocidad con boost**, si se pulsa **acelerar** y si el **boost** está activo. Si los rivales no exponen sus entradas, se apunta qué exponen.
3. La **escala del mundo**: si 1 unidad = 1 m y en qué unidades está la velocidad. Hace falta para el Doppler (sección 7.3).
4. Cómo se sabe la **cámara activa** (persecución o cabina) y dónde están su posición y su velocidad.
5. Cómo se importan los WAV: tienen que quedar **sin comprimir** (PCM de 16 bits) para poder leer sus muestras desde C# (`AudioStreamWav.Data`). Confirmar que se puede.
6. Si `AudioStreamGenerator` con `AudioStreamPlayer` y `AudioStreamPlayer3D` funciona bien en el proyecto, también en **Android**: latencia, tamaño de búfer y coste con 1 + 7 generadores.
7. Si `AudioStreamPlayer3D` aplica **Doppler** a un `AudioStreamGenerator`. Da igual la respuesta, porque esta spec no usa el Doppler de Godot (sección 7.3), pero se apunta.
8. Cómo funcionan la **pausa**, la **recolocación**, la **cuenta atrás** (si se puede leer acelerar antes de la salida) y el **fantasma**, para enganchar el sonido.

**Si algo es dudoso, se pregunta antes de seguir.**

## 3. Valores de entrada

Todo se calcula **por nave**, cada frame.

### 3.1 Velocidad relativa `s`

- `s` = velocidad / punta base. **No se limita a 1**: con boost pasa de 1 (en la maqueta llega a 547 / 432 ≈ 1,27).
- Donde se diga «limitado», es entre 0 y 1.

### 3.2 Gas y boost suavizados

Suavizado exponencial, como en las specs de efectos. Con `k` en «por segundo»: `x ← x + (objetivo − x) · mín(1; k·Δt)`.

| Valor | Objetivo | k |
|---|---|---|
| `thr` (gas) | 1 si se pulsa acelerar **o** el boost está activo; 0 si no | 6 /s |
| `bon` (boost) | 1 con boost activo; 0 si no | 5 /s |
| `thrEnv` (thruster) | 1 si se pulsa acelerar **o** el boost está activo; 0 si no | **7 /s** al subir · **2,6 /s** al bajar |

### 3.3 Función de suavizado

`sm(x)` = smoothstep con `x` limitado: `x` = clamp(x; 0; 1), `sm` = x² · (3 − 2x).

### 3.4 Parámetros que cambian con el tiempo

Todo volumen, frecuencia de filtro o tono que esta spec da en función de la velocidad se aplica **suavizado**, nunca a saltos. Se usa una aproximación exponencial con constante de tiempo `τ`: `x ← x + (objetivo − x) · (1 − e^(−Δt/τ))`. Si no se dice otra cosa, `τ` = **0,03 s**. Es el `setTargetAtTime` de la maqueta.

## 4. Motor granular (etapa 1)

### 4.1 Mezclador

- **Un mezclador en C#** por nave que rellena un `AudioStreamGenerator` (44,1 kHz, mono). Va en `_Process`: rellena todos los frames libres del búfer (`GetFramesAvailable`).
- Los WAV se cargan una vez a un `float[]` (−1…1) y se comparten entre todas las naves.
- Cada **voz** del mezclador es una lista de **trozos** (granos) activos más el momento del próximo trozo.
- **Trozo**: posición de inicio en el archivo (s), velocidad de lectura `rt` (tono), volumen `g`, duración `gd`. Se lee con **interpolación lineal** avanzando `rt` muestras del archivo por muestra de salida, multiplicado por una ventana de **Hann**: `w(i)` = sen²(π·i / n), con `n` = `gd` × 44 100.
- Los parámetros de un trozo (posición, tono y volumen) se fijan **al crearlo** y no cambian durante el trozo.
- **Siguiente trozo**: el próximo empieza a `hop` × (0,9 + 0,2·aleatorio) segundos del anterior. Si el mezclador se ha quedado atrás, el siguiente empieza ya.
- Si el volumen de la voz es < 0,002, no se crean trozos (ahorro).
- **Generador aleatorio con semilla** por nave, para las pruebas.

### 4.2 Tabla de nivel de cada archivo

La grabación del motor no tiene el mismo volumen en todo el archivo. Para que el trozo suene igual de fuerte salga de donde salga:

- Tramo útil del archivo: de `t0` a `t1` (tabla de 4.3).
- **64 puntos** repartidos de `t0` a `t1`. En cada uno, el RMS de una ventana de **0,09 s** centrada en él (+ 0,00001).
- `ref` = la **mediana** (el valor 33.º de los 64 ordenados).
- **Ganancia** de cada punto = clamp(`ref` / RMS; **0,35**; **3**).
- `gainAt(p)`: la ganancia del punto más cercano a la posición `p` (redondeando el índice (p − t0) / (t1 − t0) × 63, limitado a 0–63).

### 4.3 Tramos útiles

| Archivo | `t0` | `t1` |
|---|---|---|
| `vector_motor.wav` | 0,045 s | 2,015 s |
| `vector_ralenti.wav` | 0,15 s | 7,8 s |

### 4.4 Voz del motor

- **Posición** `posOf(s, t)`, con `u` = `s` limitado y `L` = `t1` − `t0`:
  - `p` = `t0` + `L` × mín(`u`; 0,86);
  - `w` = clamp((`u` − 0,75) / 0,25; 0; 1);
  - `wan` = `t0` + `L` × (0,74 + 0,1 × sen(0,41·`t`) + 0,04 × sen(1,07·`t`));
  - posición = `p` × (1 − `w`) + `wan` × `w`.
  - A tope no se queda en el final del archivo, donde ya se apaga, sino que pasea despacio por la zona del 60-88 %.
- Al crear el trozo se le suma un desvío al azar de **±0,01 s** (uniforme). Si se sale del archivo, se limita a [0; duración − `gd`·`rt` − 0,01].
- **Tono** `rateOf(s)`:
  - `s` ≤ 1: 0,72 + 0,4 × `s`²;
  - `s` > 1: 1,12 + 0,25 × (`s` − 1).

  | km/h (punta 432) | 0 | 100 | 200 | 300 | 350 | 400 | 432 | 547 (boost) |
  |---|---|---|---|---|---|---|---|---|
  | Tono | 0,72 | 0,74 | 0,81 | 0,91 | 0,98 | 1,06 | 1,12 | 1,19 |

- **Duración del trozo** (punta más revolucionada): `kT` = sm((`s` − 0,7) / 0,3); `gd` = 0,1 − 0,05 × `kT` s; `hop` = `gd` / 2. Por debajo de unos 300 km/h son 0,1 s a 20 por segundo; a tope, 0,05 s a 40 por segundo.
- **Fundido con el ralentí**: `mx` = sm((`s` − 0,04) / 0,3).
- **Volumen** de la voz: `lvlE` = 0,78 × (0,72 + 0,28·`thr`) × (1 + 0,25·`bon`) × `mx`. Cada trozo lleva `lvlE` × `gainAt(posición)`.

### 4.5 Voz del ralentí

- Sobre `vector_ralenti.wav`, trozos de **0,1 s** cada **0,05 s** (con el mismo ±10 % de 4.1).
- Posición: `t0` + (`t1` − `t0`) × (0,5 + 0,45 × sen(0,37·`t`)), con el mismo desvío de ±0,01 s.
- Tono: 1 + 0,35 × `s`.
- Volumen: 0,55 × `gainAt(posición)` × (1 − `mx`), con la tabla de nivel del ralentí.

### 4.6 Tiempo `t`

`t` es el tiempo de la carrera: se para con la pausa. Cada nave lleva un **desfase** propio, para que dos naves no paseen igual por el archivo.

## 5. Buses y mezcla

### 5.1 Buses

| Bus | Envía a | Efectos (en orden) |
|---|---|---|
| `EnginePlayer` | `Engines` | Paso bajo «tono» · Paso bajo «cabina» · Low shelf «cabina» |
| `EngineRivals` | `Engines` | Paso bajo «cabina» · Amplificador «cabina» |
| `Air` | `Effects` | (el filtrado va en el mezclador, sección 6.2) |
| `Engines` | `Master` | — |
| `Effects` | `Master` | — |
| `Master` | — | Compresor |

- `Engines` y `Effects` quedan **listos** para los deslizadores ENGINES y EFFECTS de SETTINGS. No se enganchan aquí: siguen en COMING SOON.
- El **compresor** de `Master`: umbral **−12 dB**, ratio **3**. El resto de sus valores, los de Godot por defecto.
- Volumen general: el de la maqueta por defecto (deslizador al 70 %) da **0,64** (−3,9 dB) en `Master`. Se ajusta a oído y se apunta.

### 5.2 Tono del motor

- Paso bajo «tono» de `EnginePlayer`: corte = 4000 + 9000·`thr` + 5000·`bon` Hz, con `τ` 0,08 s. Al soltar el gas, el motor se oscurece un poco.

### 5.3 Cabina

Al pasar de persecución a cabina y al revés, con `τ` **0,08 s**:

| | Persecución | Cabina |
|---|---|---|
| `EnginePlayer` · paso bajo «cabina» | 18 000 Hz | **1700 Hz** |
| `EnginePlayer` · low shelf «cabina» (140 Hz) | 0 dB | **+6 dB** |
| `EngineRivals` · paso bajo «cabina» | 18 000 Hz | **1300 Hz** |
| `EngineRivals` · volumen | 1 | **0,7** (−3,1 dB) |

Los efectos de bus de Godot no suavizan solos: el suavizado se hace en código, cambiando el corte y la ganancia cada frame.

## 6. Thruster y silbido (etapa 2)

### 6.1 Thruster

- Bucle de `vector_thruster.wav` en el mezclador de tu nave, sumado al motor (va por `EnginePlayer` y le afecta la cabina). Empieza en un punto al azar del bucle.
- **Tono**: 0,9 + 0,15 × `s` limitado + 0,08·`bon` (`τ` 0,1 s).
- **Empuje en punta**: `kHi` = sm((`s` − 0,78) / 0,22). Entra hacia los 340 km/h y está completo a la punta.
- **Volumen**: 0,26 × `thrEnv` × (1 + 0,8·`kHi`) × (1 + 0,5·`bon`).
- **Paso bajo propio** (biquad de 2.º orden en el mezclador): 700 + 6500·`thrEnv` + 6000·`bon` Hz (`τ` 0,05 s). Al pisar se abre en brillo; al soltar se cierra.

### 6.2 Silbido de aire

- Un **mezclador aparte** en tu nave, que va por el bus `Air` (así no le afectan los filtros del motor).
- **Ruido blanco** → paso banda (centro 1800 + 3400 × mín(1,25; `s`) Hz, Q **0,9**, `τ` 0,1 s) → high shelf a **5 kHz** de **−6 dB** → volumen → paso bajo (14 000 Hz en persecución, 3200 Hz en cabina, `τ` 0,1 s).
- **Ondulación lenta** `airW`: objetivo 0,82 + 0,18 × sen(0,33·`t`) × sen(0,71·`t`), con `k` 2 /s.
- **Entrada**: `ka` = sm((`s` − 0,6) / 0,4). Empieza hacia los 260 km/h.
- **Volumen** = 0,085 × `ka`² × `airW` × (1 + 0,45·`bon`) × (**0,5** en persecución · **0,55** en cabina), con `τ` 0,08 s.
- Los filtros (paso banda, shelf y paso bajo) son biquads de la «Audio EQ Cookbook», en C#, con coeficientes recalculados cada frame.

## 7. Rivales (etapa 3)

### 7.1 Su motor

- Cada rival tiene su mezclador (`AudioStreamGenerator` en un **`AudioStreamPlayer3D`** colgado de la nave, bus `EngineRivals`), con **una voz de motor** sobre `vector_motor.wav`. Hasta que BLADE y HAMMER tengan su sonido (spec 3), **todas las naves usan el de VECTOR**.
- **Sin ralentí**, sin punta revolucionada (trozos de **0,1 s** cada **0,05 s** siempre) y sin silbido.
- **Desafinado** `det` fijo por rival, al azar entre **0,95** y **1,07** (en la maqueta, 0,96, 1,03 y 1,06), para que no suenen todos igual.
- Posición `posOf(mín(1; s); t + desfase)` · tono `rateOf(s)` × `det` × `fac` (Doppler, 7.3) · volumen **0,68** × `gainAt`.

### 7.2 Su thruster

- Bucle de `vector_thruster.wav` en el mismo mezclador, volumen fijo **0,15** y tono (0,9 + 0,15 × `s` limitado) × `fac` (`τ` 0,03 s).

### 7.3 Doppler

Se calcula en código y se aplica al **tono** (de los trozos y del thruster). El Doppler de Godot va **apagado** (`doppler_tracking` desactivado en el `AudioStreamPlayer3D` y en la cámara), para que haya una sola fuente y sea igual que la maqueta.

- `u` = vector unitario de la cámara (oyente) al rival.
- `vL` = velocidad de la cámara · `vS` = velocidad del rival (m/s, vectores del mundo).
- `fac` = clamp((`c` + `vL`·`u`) / (`c` + `vS`·`u`); 0,6; 1,6), con `c` = **343 m/s**. Si se acerca, sube; si se aleja, baja.
- Se suaviza con `k` **12 /s**.

### 7.4 Distancia y lado

- El `AudioStreamPlayer3D` pone el **lado** (panorama) y la **atenuación**. En la maqueta: modelo inverso, distancia de referencia **8 m**, factor **1,4**, máximo **2000 m** (volumen = 8 / (8 + 1,4 × (d − 8)) a partir de 8 m). Se escoge `attenuation_model` = `INVERSE_DISTANCE` y se ajusta `unit_size` hasta que suene parecido. Se apuntan los valores.
- **Filtro de distancia**: paso bajo en el mezclador del rival, de 400 + 17 000 / (1 + d / 25) Hz (`τ` 0,05 s). El filtro de atenuación de Godot, apagado.

### 7.5 Soplido al pasar

- Ruido blanco → paso banda de **900 × `fac`** Hz, Q **0,7** (`τ` 0,05 s) → volumen, en el mismo mezclador del rival.
- **Volumen** = mín(1; `vr` / 50) × 0,5 / (1 + (d / 7)²), con `vr` = |`vS` − `vL`| (m/s) y `d` la distancia (m). Solo se oye cuando el rival pasa cerca y rápido.

## 8. Interacción con otros sistemas

- **Pausa**: el sonido de las naves se **para** (los mezcladores dejan de avanzar y el generador se calla). Al volver, sigue donde estaba.
- **Recolocación**: `thr`, `bon` y `thrEnv` a 0 al momento. El motor sigue con la velocidad que quede.
- **Parrilla y cuenta atrás**: ralentí. Si durante la cuenta atrás se puede leer acelerar aunque la nave no se mueva (inventario, punto 8), el **thruster** ruge con él. Si no se puede, nada y se apunta.
- **Terminada**: la nave rueda sola sin gas; suena lo que toque a su velocidad.
- **Cabina**: sección 5.3. El sonido de tu nave **no** es 3D: va igual en las dos cámaras, solo cambian los filtros.
- **Fantasma**: **sin sonido**.
- **Menú y selector**: **sin sonido** en esta spec.
- **SETTINGS**: el grupo AUDIO sigue en COMING SOON. Los buses `Engines` y `Effects` quedan listos para él.

## 9. Parámetros en el Inspector

Van a un **objeto de ajustes de sonido**, con un bloque propio del motor de VECTOR (para que BLADE y HAMMER tengan el suyo en la spec 3).

| Parámetro | Valor |
|---|---|
| Archivos | `vector_motor.wav` · `vector_ralenti.wav` · `vector_thruster.wav` |
| Tramos útiles (motor / ralentí) | 0,045–2,015 s / 0,15–7,8 s |
| Tabla de nivel | 64 puntos · ventana 0,09 s · mediana · 0,35–3 |
| Tono del motor | 0,72 + 0,4·s² · por encima de 1: 1,12 + 0,25·(s − 1) |
| Trozos del motor | 0,1 s / 20 por s → 0,05 s / 40 por s, de s = 0,7 a 1 · desvío ±0,01 s · espaciado ±10 % |
| Paseo en punta | de u = 0,75 a 1 · zona 0,74 ± 0,1 ± 0,04 · tope de avance 0,86 |
| Fundido ralentí → motor | s de 0,04 a 0,34 |
| Volumen del motor | 0,78 × (0,72 + 0,28·thr) × (1 + 0,25·bon) |
| Ralentí: trozos / tono / volumen / paseo | 0,1 s cada 0,05 s / 1 + 0,35·s / 0,55 / 0,5 ± 0,45 a 0,37 rad/s |
| Suavizados gas / boost / thruster | 6 /s / 5 /s / 7 /s subida · 2,6 /s bajada |
| Tono del bus (paso bajo) | 4000 + 9000·thr + 5000·bon Hz |
| Thruster: volumen / empuje en punta / paso bajo / tono | 0,26 / + 80 % de s = 0,78 a 1 / 700 + 6500·thrEnv + 6000·bon Hz / 0,9 + 0,15·s + 0,08·bon |
| Silbido: banda / shelf / volumen / entrada | 1800 + 3400·s Hz, Q 0,9 / 5 kHz −6 dB / 0,085 · × 0,5 fuera, × 0,55 cabina / s de 0,6 a 1 |
| Cabina | motor 1700 Hz + 6 dB a 140 Hz · rivales 1300 Hz × 0,7 · silbido 3200 Hz · τ 0,08 s |
| Rivales: volumen / desafinado / thruster | 0,68 / 0,95–1,07 / 0,15 |
| Doppler | c = 343 m/s · 0,6–1,6 · 12 /s |
| Distancia | inverso · 8 m · 1,4 · 2000 m · paso bajo 400 + 17 000 / (1 + d/25) Hz |
| Soplido | 900·fac Hz, Q 0,7 · mín(1; vr/50) × 0,5 / (1 + (d/7)²) |
| Compresor | −12 dB · ratio 3 |

## 10. Arquitectura

Respetar la estructura de carpetas y namespaces actual. Lógica pura, sin nodos de Godot:

- **Ajustes de sonido** (datos): todo lo de la sección 9.
- **Muestras** (datos): un archivo cargado a `float[]` más su tramo útil y su tabla de nivel. Se cargan una vez y se comparten.
- **Entradas del motor** (datos): `s`, acelerar, boost, cámara (solo tu nave) y, en los rivales, distancia, `u`, `vL` y `vS`.
- **Estado del motor** (puro, uno por nave): `Update(delta, entradas)` con `thr`, `bon`, `thrEnv`, `airW`, `fac`, los volúmenes, tonos y cortes de filtro, y su suavizado.
- **Mezclador** (puro, uno por nave): `Mix(float[] salida, int frames, rng)` con las voces granulares, los bucles, el ruido y los biquads. No sabe nada de Godot: se puede probar con un array.
- **Nodos de Godot** (solo conectan): el `AudioStreamPlayer` o `AudioStreamPlayer3D` con su `AudioStreamGenerator`, que en `_Process` le pide frames al mezclador y los empuja (`PushBuffer`). También el que cambia los efectos de bus con la cámara. Sin reglas dentro.

## 11. Pruebas

### Pruebas unitarias mínimas

Motor y ralentí (etapa 1):
1. `rateOf`: 0 → 0,72 · 0,5 → 0,82 · 1 → 1,12 · 1,27 → 1,1875.
2. `posOf` con `t0` = 0,045 y `t1` = 2,015: `s` = 0 → 0,045 · `s` = 0,5 → 1,03 · `s` = 1 con `t` = 0 → 1,50 (centro del paseo).
3. Duración del trozo: `s` ≤ 0,7 → 0,1 s · `s` = 1 → 0,05 s · `hop` siempre la mitad.
4. Tabla de nivel con un archivo de prueba de volumen constante: las 64 ganancias valen 1. Con la segunda mitad del tramo a doble volumen, la mediana cae en la mitad fuerte: ganancia 1 en ella y 2 en la floja (salvo los puntos de la frontera).
5. Fundido: `s` = 0 → todo ralentí · `s` = 0,19 → mitad y mitad · `s` ≥ 0,34 → todo motor.
6. Mezclador con semilla fija y entradas fijas: la misma salida dos veces seguidas. Con volumen 0, silencio y sin trozos creados.
7. Suavizados: con `delta` 0 (pausa), nada cambia. `thrEnv` sube de 0 a más de 0,9 en 0,35 s y tarda más en bajar.

Thruster, silbido y cabina (etapa 2):
8. Thruster: sin gas, volumen 0 · gas a 300 km/h, 0,26 · gas a punta, 0,468 · gas a punta con boost, 0,702.
9. Silbido: `s` = 0,5 → 0 · `s` = 1 en persecución → 0,0425 × `airW` · en cabina → 0,04675 × `airW`.
10. Biquads: un paso bajo a 1000 Hz deja pasar un seno de 100 Hz casi entero y baja uno de 8 kHz más de 30 dB.

Rivales (etapa 3):
11. Doppler: rival quieto delante y tú a 100 m/s hacia él → `fac` = 443/343 ≈ 1,29. Rival alejándose a 50 m/s con tú quieto → 343/393 ≈ 0,87. Nunca sale de 0,6–1,6.
12. Filtro de distancia: d = 0 → 17 400 Hz · d = 25 → 8900 Hz · d = 500 → 1210 Hz.
13. Soplido: d = 7 m, `vr` = 50 → 0,25 · d = 70 → menos de 0,005.

Las pruebas existentes siguen pasando.

## 12. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 2 | Informe corto. Sin commit |
| **1 · Motor y ralentí** | Secciones 3, 4 y 5 (sin la cabina de 5.3), y lo de la sección 8 que les toca | Pruebas 1–7 · Prueba manual 1–6 · Commit `feat:` |
| **2 · Thruster, silbido y cabina** | Sección 6 y 5.3 | Pruebas 8–10 · Prueba manual 7–12 · Commit `feat:` |
| **3 · Rivales** | Sección 7 · versión | Pruebas 11–13 · Prueba manual 13–18 · Commit `feat:` |

No se empieza una etapa sin validar la anterior.

### Prueba manual

**Etapa 1 · Motor y ralentí**
1. TIME TRIAL, parado en la parrilla: suena el ralentí, un zumbido con ondulación lenta, sin graves.
2. Acelerar a fondo: el ralentí se funde con el rugido del motor hacia los 20-150 km/h, y el tono sube con la velocidad.
3. De 300 km/h a la punta, el tono sigue subiendo claramente, sin volverse estridente.
4. Aguantar la punta un rato: no hay «clac clac» ni bucle evidente; suena más revolucionado.
5. Soltar el gas y frenar: el tono baja con la velocidad, sin cortes ni saltos.
6. Comparar con la maqueta (persecución, sin rivales cerca) acelerando, en punta y frenando: que se parezca.

**Etapa 2 · Thruster, silbido y cabina**
7. A media velocidad, pisar y soltar: el thruster entra rápido y se apaga despacio. El motor siempre queda **por encima** del thruster.
8. Pasados unos 350 km/h, el thruster empuja más. Con boost, más todavía.
9. El silbido entra suave hacia los 260 km/h y crece hasta la punta. En persecución, discreto.
10. Cambiar a cabina: el motor se apaga y gana grave, y el silbido baja y se apaga. Volver a persecución: todo vuelve, sin saltos.
11. Pausa con todo sonando: silencio. Al volver, sigue igual.
12. Comparar con la maqueta en las dos cámaras.

**Etapa 3 · Rivales**
13. RACE: en la parrilla y en la salida se oyen los rivales alrededor, cada uno con su tono.
14. Dejar que te pase un rival: se oye por su lado; más agudo al acercarse, más grave al alejarse, y un soplido al pasar cerca.
15. Adelantar a un rival: lo mismo al revés.
16. Un rival lejos se oye apagado y bajo; cerca, claro.
17. En cabina, los rivales más apagados.
18. Mirar los fps y el audio con los 8 en la salida, también en Android: sin cortes ni chasquidos del generador.

## 13. Fuera de alcance

- **Freno, deceleración y boost** con sonido propio (petardeo al soltar, aire de freno, golpe de encendido del boost): spec 2.
- **BLADE y HAMMER** con su motor: spec 3. Hasta entonces usan el de VECTOR.
- Choques, derrape, aterrizaje, daños, interfaz y música.
- Los deslizadores de AUDIO en SETTINGS.
- Sonido en el menú, el selector y el fantasma.
- Vibración del mando.
