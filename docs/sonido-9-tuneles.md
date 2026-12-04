# VECTORY — Spec: Sonido 9 · Túneles

Versión 1.1 · 2026-12-04 · Estado: **definido, listo para implementar**

Dentro de un túnel, **todo lo que suena en la pista** suena con **eco y graves reforzados**: variante **B · Catedral**. El túnel no cambia ningún sonido. Es un **efecto de mezcla**, como una sala, por el que pasa lo que suena dentro. Además, cada nave hace un **golpe de aire en la boca** al entrar y al salir.

- **Un solo efecto para todas las naves.**
- Para tu nave y para los rivales. Cada uno según **su propia posición**: si un rival entra antes que tú, lo oyes con eco desde fuera.
- **Sin paso de anillos** (descartado).
- Como ningún circuito lleva túnel, se empieza creando uno de pruebas: **Circuit_Tunnel-Test** (sección 2).

Es **solo sonido**, salvo el circuito nuevo. No cambia la geometría del túnel, su pulso, la física ni los efectos visuales.

## Qué pasa por el túnel

**Tu nave**

1. El motor completo: núcleo (soplo), empuje, silbido, turbina (> 300 km/h) y bamboleo antigravedad.
2. El núcleo 2 antigravedad.
3. La firma de la nave, con el tsik de BLADE y el quejido de HAMMER.
4. El golpe al retomar el gas, con su eco agudo.
5. Soltar gas: el soplido y la válvula de descarga.
6. El petardeo al frenar.
7. La cola del boost.
8. El aterrizaje tras una cresta.
9. Los choques: golpes medio y fuerte contra la barrera y entre naves, y los roces.

**Rivales**

10. Todo su motor: núcleo, empuje, núcleo 2, firma, golpe de gas, tsik y quejido.
11. El soplido al pasar, con su Doppler.
12. Sus aterrizajes y choques.

**Del propio túnel**

13. El golpe de aire en la boca, al entrar y al salir (sección 6).

**No pasa**: la música (cuando la haya) ni los sonidos de menús o HUD.

En resumen: **todo lo que sale del mezclador de una nave** pasa por el túnel. Lo que no es de ninguna nave, no.

## Maqueta de referencia

**`designs/sonido-tuneles.html`** («VECTORY · Túneles»), versión final.

- **`TunnelFx`**: el efecto, puro y bloque a bloque (`constructor`, `setVariant`, `process`). Valores en **`TV[1]`** (B · Catedral).
- **`inside(s)`**: cuánto está una nave dentro del túnel.
- **`genMouth(fs, enter, k, amp, R)`**: el golpe de aire de la boca, entero en un búfer.
- Los graves (lowshelf) y los envíos se hacen en la maqueta con nodos de Web Audio. Aquí van sus fórmulas (3.2).

Es JavaScript puro, pensado para pasarlo **casi línea a línea a C#**. El motor de la maqueta es una aproximación (Vector VE2, rival BLADE BL2) y **no** es parte de esta spec; tampoco la pista, el dibujo del túnel ni las variantes A y C. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Rama: **`feature/audio-tunnels`**, desde la última integrada (con la `sonido-8` dentro). Versión: la siguiente **minor**, en el commit de la última etapa.

**Solo PC.**

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Si los **túneles** de `elementos-circuito` (sección 7) están hechos: la lista `Tunnels` de `TrackDefinition` (pares inicio–fin en `s`), su validación, su geometría y su pulso. **Si no están hechos, se para y se avisa**: el circuito de la sección 2 los necesita.
2. Cómo están hechos `test_oval` y `test_hills` (formato del trazado, ancho, checkpoints, `IsTest`, catálogo), para hacer el circuito nuevo igual.
3. Cómo se sabe la **`s`** de cada nave (la tuya y las 7 de los rivales) en cada frame, para calcular `inside`.
4. **Dónde se suma todo lo de tu nave** antes del filtro de cabina y del `tanh(m · master)`: motor, golpe, petardeo, cola del boost, aterrizaje, choques… Si no es un único punto, se apunta cuáles son.
5. Lo mismo para cada **rival**: el punto de su mezclador donde se suma todo, antes del filtro de distancia (`sonido-5`, 6).
6. **Cómo y desde dónde se llenan** los generadores de audio (tu nave y rivales): hilo, orden, tamaño de bloque y si los frames son estéreo (`Vector2`). Esto decide cómo se juntan los envíos de los rivales con el efecto (sección 5.3).
7. Qué **atenuación por distancia** aplica hoy el `AudioStreamPlayer3D` de cada rival (modelo, `UnitSize`, `MaxDistance`…), para poder calcular la misma ganancia a mano.
8. Cómo funciona hoy la **cabina** para tu nave (filtro y `cabS`), para que la parte con eco pase por lo mismo.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Etapa 1 · Circuito de pruebas Circuit_Tunnel-Test

Un circuito de pruebas, plano, con **un túnel largo en la recta opuesta a la meta**. Sirve para probar esta spec y cualquier cosa de túneles que venga después.

### 2.1 Datos

- Nuevo `TrackDefinition` en **`res://circuits/circuit_tunnel_test.tres`**, con `Id = "circuit_tunnel_test"`, **`DisplayName = "Circuit_Tunnel-Test"`** e `IsTest = true`.
- En el catálogo va **detrás de `test_hills`**. Como es de pruebas, lo oculta el mismo interruptor `IncludeTestCircuits`.
- En el selector sale con la etiqueta naranja `TEST`, como los otros.

### 2.2 Trazado

Un óvalo **plano**, en **sentido horario**, como los otros circuitos de pruebas:

- Dos rectas de **600 m** y dos curvas de 180° de radio constante **150 m**. Total ≈ **2.142 m** (la misma planta que `test_hills`, pero sin desniveles ni peraltes).
- **Meta** en la mitad de la **recta 1** (la de arriba en el dibujo), con su parrilla de 8.
- **3 checkpoints**, como en `test_oval`: a la salida de la curva 1, en la mitad de la recta 2 y a la salida de la curva 2.
- Ancho, barreras, suelo y demás elementos, los de siempre, generados como ya hace `Track`.

Distancias desde la meta (aproximadas):

| Tramo | `s` |
|---|---|
| Recta 1, segunda mitad | 0–300 m |
| Curva 1 | 300–771 m |
| Recta 2 | 771–1.371 m |
| Curva 2 | 1.371–1.842 m |
| Recta 1, primera mitad | 1.842–2.142 m |

### 2.3 Túnel

- **Uno**, en la **recta 2**: de **`s` = 821** a **`s` = 1.221** (400 m). Empieza 50 m después de salir de la curva 1 y acaba 150 m antes de la curva 2, como en el dibujo del usuario.
- Todo lo del túnel (sección octogonal en celosía, anillos cada 8 m, bocas dobles, largueros, pulso) es lo de `elementos-circuito`, sin cambios.
- La validación del túnel no debe dar ningún aviso.

### 2.4 Pruebas de la etapa

Unitarias:

1. Longitud ≈ 2.142 m (± 5 m), sentido horario, 2 curvas y recta más larga ≈ 600 m (con los datos del selector).
2. El túnel de 821 a 1.221 pasa la validación sin avisos.
3. Las firmas de `circuit_01`, `test_oval` y `test_hills` no cambian.

Manual (el usuario):

1. SELECT CIRCUIT: aparece **Circuit_Tunnel-Test** con la etiqueta `TEST`, después de TEST HILLS, con sus datos (≈ 2.1 KM, 2 curvas).
2. RACE y TIME TRIAL completos en el circuito: parrilla, semáforo, vueltas, checkpoints, récords y fantasma.
3. El túnel en la recta 2, con su celosía, bocas y pulso, en persecución y en cabina.

Cierre: commit `feat:` del circuito. **No se pasa al sonido sin validar esta etapa.**

## 3. Bases del sonido

### 3.1 Cómo pasar la maqueta a C#

Igual que la `sonido-8`, 2.1:

- **Biquad**: fórmulas RBJ, **Q lineal tal cual**, paso banda con ganancia 1 en el pico. La frecuencia se limita a 0,45 · fs.
- **Ruido**: `R() * 2 − 1`, uniforme −1…1.
- **Aleatorio**: `SynthRandom` con semilla. **Cada golpe de boca, semilla nueva.**
- `setTargetAtTime(x, t, τ)` → `SynthMath.Follow` por bloque con esa τ.
- **Sin basura**: nada reserva memoria en el hilo de audio.

### 3.2 Graves (lowshelf)

Es el `lowshelf` de Web Audio (RBJ con pendiente `S` = 1). Con `G` en dB, `f` y `fs`:

- `A = 10^(G / 40)`, `w = 2π · f / fs`, `c = cos w`, `α = sin w / 2 · √2`
- `b0 = A·((A+1) − (A−1)·c + 2√A·α)`
- `b1 = 2A·((A−1) − (A+1)·c)`
- `b2 = A·((A+1) − (A−1)·c − 2√A·α)`
- `a0 = (A+1) + (A−1)·c + 2√A·α`
- `a1 = −2·((A−1) + (A+1)·c)`
- `a2 = (A+1) + (A−1)·c − 2√A·α`

Todo dividido por `a0`. Con `G` = 0 la salida es **igual a la entrada**. Los coeficientes se recalculan **por bloque** cuando cambia `G`.

## 4. Dentro o fuera

### 4.1 `inside(s)`

Para cada túnel (inicio `a`, fin `b`):

`u = smoothstep(a − 2, a + 10, s) · (1 − smoothstep(b − 6, b + 2, s))`

con `smoothstep(e0, e1, x)`: `t = clamp((x − e0)/(e1 − e0), 0, 1)`, `t² · (3 − 2t)`.

- El efecto entra en los primeros **10 m** de la boca y sale en los últimos **6 m**.
- Con varios túneles, `u` = el del túnel en el que esté la nave (no se solapan; la validación ya lo impide).
- Fuera de cualquier túnel, `u` = 0.
- La cola del eco **no se corta** al salir: se apaga sola (sección 5).

### 4.2 Suavizado

`u` se calcula una vez por frame para cada nave. Los valores que dependen de él (graves y envío) lo siguen con **τ 0,04 s** por bloque. Así no hay saltos aunque la nave vaya a 496 km/h.

## 5. El efecto

### 5.1 Por nave: graves y envío

En el punto donde se suma todo lo de la nave (inventario, puntos 4 y 5):

1. **Graves**: lowshelf a **110 Hz** con `G = 7 dB · u`. Está **siempre**, pero con `u` = 0 vale 0 dB y no cambia nada.
2. **Envío**: lo que sale de los graves, × `u` × factor de cabina, va al efecto (5.2). Lo que sale de los graves sigue su camino de siempre (cabina o distancia, `tanh`, salida).

Factor de cabina: **1** en persecución y **0,55** en cabina, siguiendo `cabS`. Vale para el envío de tu nave y para el de los rivales.

### 5.2 `TunnelFx`

**Un solo** `TunnelFx` para toda la carrera, creado al montar la carrera y **nunca destruido**. Entra una señal mono (la suma de los envíos) y sale **estéreo**: solo la parte con eco.

**Eco de paredes** (un peine por lado) y **techo** (un eco simple). Los retardos son **fijos por carrera**, con `W` = medio ancho de la pista + 2 m y `H` = 11 m:

| Retardo | Fórmula | Con medio ancho 12 m |
|---|---|---|
| Pared izquierda `dl` | 2 · (W + 1,5) / 343 | 0,0904 s |
| Pared derecha `dr` | 2 · (W − 1,5) / 343 | 0,0729 s |
| Techo `dc` | 2 · H / 343 | 0,0641 s |

El ±1,5 m es solo para que los dos lados no suenen iguales. **No sigue a la nave.**

Por muestra, con `x` = entrada (como `process` de la maqueta):

- Peine de cada lado: `o = buf[i]`; `f = o · (1 − 0,55) + f · 0,55`; `buf[i] = x + f · 0,35`. Sale `o`.
- Techo: `cO = buf[i]`; `buf[i] = x`.
- Cola: pre-retardo de **0,03 s** (búfer de 0,06 s) → paso alto **100 Hz** (Q 0,7) → × **0,015** → **Freeverb**.

**Freeverb** (el clásico):

- 8 peines por canal: 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 muestras. 4 pasa todo: 556, 441, 341, 225. El canal derecho, cada uno **+23**. Todo × `fs / 44100`, redondeado (`round((t + 23) · fs / 44100)` en el derecho).
- Realimentación: `0,84 · 0,28 + 0,7` = **0,9352**. Amortiguación: `d1 = 0,35 · 0,4` = **0,14**, `d2` = **0,86**.
- Peine: `o = buf[i]`; `f = o · d2 + f · d1`; `buf[i] = xi + f · fb`. Se suman las 8 salidas.
- Pasa todo, en serie: `bo = buf[i]`; `y = −x + bo`; `buf[i] = x + bo · 0,5`.

**Salida**:

- `L = 0,22 · ecoIzq + 0,15 · cO + 1,02 · colaL`
- `R = 0,22 · ecoDer + 0,15 · cO + 1,02 · colaR`

(1,02 = 0,34 × 3.) Todo × **`TunnelWet`** (= 1).

### 5.3 Dónde suena

- La salida del `TunnelFx` se suma a la **salida de tu nave**, en estéreo (L y R por separado), **antes** de su filtro de cabina y del `tanh(m · master)`. Así, en cabina, el eco también suena apagado.
- **Envíos de los rivales**: cada rival manda lo de 5.1 **× su atenuación por distancia**, calculada igual que la de su `AudioStreamPlayer3D` (inventario, punto 7). El eco sale por tu nave, que no es posicional, así que la distancia se pone a mano. Sin filtro de distancia ni lado en el envío: el eco del túnel es difuso.
- Los envíos de todas las naves de **un mismo tramo de tiempo** se suman en un búfer y el efecto lo procesa **una vez**. Cómo alinearlos depende del punto 6 del inventario. Si los generadores se llenan en orden en el mismo hilo, se llenan primero los rivales y luego tu nave. **Si no se puede alinear sin cambiar cómo se llenan hoy, se pregunta antes.**
- Rivales a más de **400 m**: no mandan nada (ya están callados).

## 6. Golpe de aire en la boca

Cada nave, **al cruzar el inicio** de un túnel, suena un golpe de entrada, y **al cruzar el fin**, uno de salida. Es `genMouth` de la maqueta, entero en un búfer y fuera del hilo de audio, como el aterrizaje:

- `k = min(v / 110 m/s, 1,25)`, con `v` la velocidad de esa nave. 110 m/s = 396 km/h; con boost puede pasar de 1.
- Amplitud `amp` = **1,2** × `MouthVolume` (= 1).
- **Entrada**: dura 0,55 s; el soplo sube de 220 a 880 Hz en 0,35 s; cae con τ 0,13 s.
- **Salida**: dura 0,7 s, al 70 %; el soplo baja de 900 a 252 Hz en 0,35 s; cae con τ 0,2 s.
- Los dos: subida de 35 ms, dos paso bajo de 170 Hz (× 3) más el soplo por paso banda Q 1,4 (× 0,8), y los últimos 30 ms bajan a 0. El paso banda se recalcula **cada 32 muestras**, sin reiniciar su estado.
- Se suma en el **mezclador de esa nave**, antes de los graves y del envío (por eso el de entrada ya lleva algo de eco y el de salida, el eco que queda).
- **Un golpe de boca por nave a la vez**: si salta otro, sustituye al anterior con un fundido de 5 ms.
- Búferes de **0,75 s** reservados al empezar, uno por nave.
- Un cruce se detecta comparando la `s` de este frame con la del anterior. Una recolocación **no** cuenta como cruce.

## 7. Cuándo no suena

- **Sin túneles** en el circuito: `u` = 0 siempre, nada cambia.
- **Fantasma y naves de prueba (F6)**: nada, como el resto del sonido.
- **Pausa**: el efecto no avanza; la cola se queda congelada y sigue al quitar la pausa.
- **Recolocación** de una nave: su `u` se recalcula en la nueva posición, con su suavizado. No suena golpe de boca.
- **F10**, **RESTART** o salir: se vacían los búferes del efecto (`Reset()`) y se cortan los golpes de boca, sin sonido.
- **TIME TRIAL**: solo tu nave.

## 8. Arquitectura

- **`TunnelFx`** (puro, en `scripts/Audio/`, sin Godot): `TunnelFx(fs, dl, dr, dc)`, `Mix(input, outL, outR)`, `Reset()`. Valores de 5.2 como constantes.
- **`TunnelZone`** (puro): `Inside(s, tunnels)` → `u`, y la detección de cruces (`Entered`, `Exited`) entre dos `s`.
- **`LowShelf`** (puro): 3.2, con `SetGain(dB)`.
- **`MouthGenerator`** (puro): `Render(enter, k, seed, buffer)` → número de muestras.
- **Escucha**: un solo sitio que, cada frame, calcula `u` y los cruces de las 8 naves y se los pasa a sus mezcladores.

## 9. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| `TunnelWet` | 1 |
| `TunnelBass` (dB) | 7 |
| `TunnelBassFreq` | 110 Hz |
| `TunnelCabin` (factor de envío en cabina) | 0,55 |
| `MouthVolume` | 1 |

Si en el juego queda fuerte o flojo, se tocan estos, no los valores de 5.2. Si los golpes y roces (aterrizaje, choques) **retumban de más** dentro del túnel, se le dice al usuario: la solución prevista es bajar los graves solo para golpes y roces, **pero no se hace sin preguntar**.

## 10. Pruebas del sonido

### Unitarias mínimas

1. **`Inside`** con un túnel de 300 a 600: `u` = 0 en 298, 1 en 310 y en 450, 1 en 594, 0 en 602. Con dos túneles, cada uno el suyo.
2. **Cruces**: de 299 a 301, entrada; de 599 a 601, salida; de 301 a 302, nada; un salto por recolocación, nada.
3. **`LowShelf`**: con 0 dB, salida igual a la entrada muestra a muestra. Con 7 dB, un seno de 40 Hz sube ~6,9 dB y uno de 2 kHz no cambia (± 0,5 dB).
4. **`TunnelFx`**, fs 48 000, ruido uniforme ±0,3 con semilla durante 2 s y luego silencio:
   - sin NaN y pico < 1 (la maqueta da 0,41);
   - valor eficaz del canal L frente a la entrada, durante el ruido: **−6 dB** (± 1,5);
   - cola entre 0,51 y 0,64 s tras cortar, frente al valor eficaz durante el ruido: **−15,6 dB** (± 3).
5. Entrada a 0 desde el principio → salida a 0.
6. **`MouthGenerator`**: entrada 0,55 s y salida 0,7 s; la última muestra es 0; con `k` 0,75 y `amp` 1, el pico de la entrada ronda 0,29 (± 0,1). Misma semilla, mismo búfer.
7. **Sin basura**: `Mix` del efecto, de los graves y de las naves no reserva memoria.
8. **Sin cambios**: en un circuito sin túneles, la salida es la misma muestra a muestra que antes.
9. `Reset()` deja la salida a 0 en el bloque siguiente.

### Manual (el usuario), en Circuit_Tunnel-Test

1. Persecución: al entrar, golpe de aire y el motor se vuelve grande, con eco y más grave. Al salir, golpe de salida y el eco se apaga solo, sin corte.
2. Cabina: lo mismo, más apagado.
3. Dentro: acelerar, soltar, frenar (petardeo), boost. Todo con eco.
4. Dentro: rozar la barrera y darle un golpe. Que no retumbe de más (sección 9).
5. RACE: un rival delante entra antes que tú y se oye con eco desde fuera. Te adelanta dentro del túnel: su soplido y su Doppler, con eco.
6. Comparar con la maqueta. Si suena distinto, **es un fallo de traducción**: revisar Q, retardos y orden antes de tocar volúmenes.
7. En `circuit_01` (sin túnel): todo suena exactamente igual que antes.
8. Rendimiento: peor frame y frames lentos como antes.

## 11. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Circuito** | Sección 2: Circuit_Tunnel-Test | Pruebas y manual de 2.4 · Commit `feat:` |
| **2 · Tu nave** | Secciones 3, 4, 5 (sin rivales), 6, 7, 8 y 9, en tu nave | Pruebas 1–9 · Manual 1–4, 6–8 · Commit `feat:` |
| **3 · Rivales** | Envíos, graves y golpes de boca de los rivales (5.1, 5.3, 6) | Manual 5 y repasar 8 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 12. Fuera de alcance

- Las variantes A (Cerrado) y C (Metálico) de la maqueta.
- El paso de anillos (descartado).
- Eco que siga la posición lateral de la nave o el ancho real en cada punto.
- Cambiar la música o los sonidos de menú y HUD dentro del túnel.
- Cambios en la geometría, el pulso o la física del túnel.
- Túneles en `circuit_01`, `test_oval` o `test_hills`.
- De «más ideas!»: el **soplido al pasar cerca de los muros**.
