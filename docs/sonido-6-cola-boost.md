# VECTORY — Spec: Sonido 6 · Cola del boost

Versión 1.0 · 2026-12-03 · Estado: **definido, listo para implementar**

Cuando el boost termina, hoy el rugido del boost simplemente se apaga. Con esta spec, encima suena una **cola**: un sonido propio de cada nave que nace algo por encima del motor, **cae de tono y se apaga** en 1,5–2 s. Así se oye que el empujón se acaba.

| Nave | Cola | Carácter |
|---|---|---|
| VECTOR | **V3 · Estela de aire** | aire afinado que baja y se aleja (carreras) |
| BLADE | **B1 · Postquemador** | rugido rasgado de caza que se apaga chisporroteando |
| HAMMER | **H3 · Turbina pesada** | quinta metálica que baja despacio, rechinando (bruto) |

- **Cola entera**: cuando el impulso acaba solo (fin del mantenimiento, 2,5 s después de lanzarlo).
- **Cola corta**: cuando se corta frenando (`boost`, 4: cancelación por frenada).
- Para tu nave y para los rivales.

Es **solo sonido**. No cambia el boost, ni el resto del motor, ni los efectos visuales (el anillo de encendido de las toberas se queda como está). No entran la explosión ni la luz de las toberas de la maqueta.

Maqueta de referencia: **`designs/sonido-cola-boost.html`** («VECTORY · Cola del boost»). Función de referencia: **`tailPlay`** (y `crackle` para el chisporroteo). Disparos: `boostStep` (tu nave) y `rBoostStep` (rivales). En la maqueta hay más colas (V1, V2, B2, B3, H1, H2): **solo entran las elegidas**. Las cargas de la maqueta se recargan en 6 s con 2 s de cooldown para probar seguido; en el juego no cambian (35 s y 10 s). **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Rama: **`feature/audio-boost-tail`** (nueva, desde la última integrada). Versión: la siguiente **minor** (0.34.0 si se parte de 0.33.0), en el commit de la última etapa.

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Cómo expone la clase del boost (`boost`, 8) el **final del impulso**, y si se puede distinguir si acabó **solo** (fin del mantenimiento) o **cancelado** por la frenada. Si no lo distingue, se propone un evento o un dato (por ejemplo, `Ended(bool completed)`), sin cambiar cómo funciona el boost.
2. Cómo le llega hoy al sintetizador de tu nave y al de cada rival el **boost activo** (`BoostActive`), y si los rivales tienen el mismo dato de final de impulso.
3. Cómo están hechas las voces de un golpe de la `sonido-3` (petardeo, válvula, golpe al retomar): para que la cola siga el mismo patrón (voz con su envolvente, sin basura).
4. Si ya hay en `scripts/Audio/` un **diente de sierra con polyBLEP** (`sonido-1b`), un **paso banda** y la **saturación** `tanh(k·x)/tanh(k)`, para reutilizarlos.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Bases

Como en la `sonido-4`, 1.1:

- Todo va dentro del sintetizador puro, en bloques de 128 muestras, sin Godot y sin basura por bloque.
- **Q de los filtros:** en la maqueta (Web Audio), la Q de `lowpass` y `highpass` va en **dB**. En `Biquad` es lineal: `10^(dB/20)`, así que 0,7 dB → **1,08**. La Q de `bandpass` ya es lineal y se copia tal cual.
- **Ruido blanco** = `0,5 · uniforme(−1…1)`, de un `SynthRandom` con **semilla propia** para cada ruido nuevo.
- **Diente de sierra** de −1 a 1 con polyBLEP. **Saturación** `sat_k(x) = tanh(k·x) / tanh(k)`.
- `setTargetAtTime(x, t, τ)` → `SynthMath.Follow` por bloque con esa τ.

### 2.1 Planeo (glide)

Las frecuencias de la cola bajan en **exponencial**, como `exponentialRampToValueAtTime`:

`f(t) = f₀ · (r^dep)^(min(1, t / T))`

`f₀` es la frecuencia de salida, `r` la proporción de caída de cada parte (tablas de abajo), `T` el tiempo del planeo y `dep` la profundidad (3.1). Se calcula por bloque.

### 2.2 Envolvente

Igual para las tres naves, con su `a` y su `τ`:

- de 0 a `a` en línea recta en **0,03 s**;
- se queda en `a` hasta **0,08 s**;
- desde **0,08 s** baja hacia 0 con τ (`Follow`).

La voz se quita a los **`2,4 · D`** s (sección 3.1).

## 3. La cola (etapa 1)

### 3.1 Duración, profundidad y volumen

| | Cola entera | Cola corta |
|---|---|---|
| `D` (duración) | `TailDur` de la nave | `TailDur · 0,5` |
| `dep` (profundidad de la caída) | 1 | 0,55 |
| Volumen | `TailLevel` de la nave × `TailVolume` | × 0,75 |

| Nave | `TailDur` | `TailLevel` |
|---|---|---|
| VECTOR | 1,6 s | 2,3 |
| BLADE | 1,5 s | 0,95 |
| HAMMER | 2,1 s | 1,53 |

`TailLevel` iguala las tres colas entre sí. Medido en la maqueta: el pico de la cola entera queda unos **3 dB por encima del rugido del boost** (la de HAMMER, unos 4 dB). `TailVolume` = 1. Si en el juego hace falta subirlas o bajarlas, se toca `TailVolume`, no los niveles.

### 3.2 Nota de salida

`f0 = f0 de la nave · rate · fac`:

- `f0` de la nave: la del núcleo (VECTOR 270 Hz, BLADE 392, HAMMER 247), la de `ShipCore`.
- `rate`: el factor de tono del núcleo (`EngineSynth.Rate`) **en el momento del disparo**, y se queda fijo durante la cola.
- `fac`: el Doppler del rival al disparar (1 en tu nave).

### 3.3 VECTOR · V3 Estela de aire

Dos bandas de ruido blanco y un siseo, a la envolvente con `a` = 1 y τ = `D / 2,6`:

| Parte | Filtro | Desde → hasta | Planeo `T` | Ganancia |
|---|---|---|---|---|
| Banda alta | paso banda, Q 12 | `5 · f0` → `1,3 · f0` (r = 0,26) | `1,1 · D` | 2,6 |
| Banda baja | paso banda, Q 12 | `2,5 · f0` → `0,28 · f0` (r = 0,112) | `1,1 · D` | 2,0 |
| Siseo | paso alto 3000 Hz, Q 1,08 | fijo | — | 0,06 |

Cada banda con su ruido propio. Con la cola corta (`dep` 0,55), la caída de cada banda es `r^0,55`.

### 3.4 BLADE · B1 Postquemador

A la envolvente con `a` = 1,1 y τ = `D / 3`. Cuatro partes, todas con el Doppler (`fac`) en la frecuencia de salida:

1. **Rasgado**: ruido blanco → paso banda **1800 · fac** Hz, Q 1,6, que planea con r = 0,28 en `D` → × 1,6 → `sat_3` → × 0,5 → envolvente.
2. **Grito**: dos dientes de sierra a **1300 · fac** Hz, desafinados **−9 y +9 cents**, que planean con r = 0,25 en `D`, × 0,5 cada uno → paso banda **2400 · fac** Hz, Q 2, que planea con r = 0,3 en `D` → × 0,25 → envolvente.
3. **Chisporroteo**: un **búfer fijo de 3 s** (creado una vez, con semilla), con un chasquido en el 0,4 % de las muestras (±1 en el 20 % de ellos, ±0,4 en el resto) y 0 en las demás, que se lee en bucle desde el principio → paso alto 1800 Hz, Q 1,08 → ganancia propia → envolvente. La ganancia propia va de **0,2** a **1,2** en línea recta hasta `0,6 · D` y desde ahí baja hacia 0 con τ `D / 4`. El chisporroteo **crece** mientras el rugido se apaga.

### 3.5 HAMMER · H3 Turbina pesada

A la envolvente con `a` = 1 y τ = `D / 2,4`:

1. **Cuerpo**: tres dientes de sierra, × 0,5 cada uno:
   - `0,5 · f0` desafinado −12 cents;
   - `0,5 · f0` desafinado +12 cents;
   - `0,749 · f0` (la quinta), sin desafinar.

   Planean con r = 0,5 en `1,2 · D`. Van a un paso banda **3 · f0**, Q 5, que planea con r = 0,45 en `1,2 · D` → `sat_2,5` → × 0,45 → envolvente.
2. **Rechinado**: ruido blanco → paso banda **6 · f0**, Q 18, que planea con r = 0,4 en `1,2 · D` → × 2,2 → envolvente.

### 3.6 Mezcla

La cola se suma en la misma mezcla que las voces de un golpe (`sonido-3`, 8), antes de `tanh(m · master)`. Sin buses nuevos. El rugido del boost se apaga como hasta ahora (no se toca).

## 4. Cuándo suena (etapa 1)

- **Cola entera**: el impulso acaba al terminar el mantenimiento.
- **Cola corta**: el impulso se cancela frenando. Parámetro `TailShortOnCancel` (activo). Si se desactiva, al cancelar no suena nada.
- **Una voz por nave**. Si salta una cola con otra sonando, la vieja se corta (en la práctica no pasa: el cooldown es de 10 s).
- **Pausa**: no avanza.
- **Recolocación** y **F10** (cambio de nave): la cola que suene se corta sin sonido.
- **Fin de carrera**: si el boost acaba cruzando la meta, suena igual.

## 5. Rivales (etapa 2)

Los rivales usan el boost por cargas igual que tú (`rivales-1`). Cada rival lleva su cola, la de **su** nave:

- misma voz, en su mezclador, con `rate · det` del rival y su `fac` al disparar (3.2);
- volumen × **0,87**, como su núcleo (en la maqueta va sin el 0,87: diferencia a propósito, para que cuadre con el resto de capas del rival);
- pasa por su filtro de distancia, la cabina, la atenuación y el lado, como el resto;
- entera o corta según cómo acabe su impulso (inventario, punto 2). Si el rival no tiene el dato de cancelación, siempre entera, y se apunta;
- a más de 400 m, no suena (como todo el rival).

## 6. Arquitectura

- Una clase pura nueva en `scripts/Audio/` (nombre orientativo `BoostTailVoice`), con `Start(ship, rate, fac, full)`, `Cut()` y la muestra por bloque. Las tres colas dentro, elegidas por la nave.
- La variante de cada nave va en `ShipCore` (`CoreCatalog`), como el núcleo 2 y la firma: VECTOR `V3`, BLADE `B1`, HAMMER `H3`.
- Parámetros en el objeto de ajustes de sonido (sección 7).
- El sintetizador de tu nave y el de cada rival reciben el **final del impulso** (inventario, punto 1) y disparan la cola.

## 7. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| `TailVolume` | 1 |
| `TailShortOnCancel` | activo |
| Cola corta: duración / profundidad / volumen | 0,5 / 0,55 / 0,75 |
| `TailDur` (VECTOR / BLADE / HAMMER) | 1,6 / 1,5 / 2,1 s |
| `TailLevel` (VECTOR / BLADE / HAMMER) | 2,3 / 0,95 / 1,53 |
| Rivales: factor | 0,87 |

## 8. Pruebas

### Unitarias mínimas

1. **Variantes**: VECTOR usa V3, BLADE B1 y HAMMER H3.
2. **Disparo**: al acabar el impulso solo, una cola entera. Al cancelarlo frenando, una corta. Con `TailShortOnCancel` desactivado, al cancelar nada.
3. **Duración**: la cola entera de VECTOR está por debajo de −60 dB a los `2,4 · D` (3,84 s) y la voz queda libre. La corta dura la mitad.
4. **Caída**: en V3, la banda alta va de `5 · f0` a `1,3 · f0` en `1,1 · D`. En la corta, a `5 · f0 · 0,26^0,55`.
5. **Doppler**: en un rival con `fac` = 1,2, todas las frecuencias de salida son × 1,2.
6. **Chisporroteo** de B1: la ganancia propia vale 0,2 al empezar y 1,2 a `0,6 · D`. Con la misma semilla, el mismo búfer.
7. **Corte**: con `Cut()` o al recolocar, la voz se calla en menos de 20 ms y no vuelve.
8. **Sin basura**: `Mix` con una cola sonando no reserva memoria.
9. **Sin cambios**: sin boost, la salida del sintetizador es la misma muestra a muestra que antes.
10. Las tres colas, con `rate` de 0,8 a 1,2: sin NaN, dentro de −1…1.

### Manual (el usuario)

1. TIME TRIAL con las tres naves, en persecución y cabina: lanzar el boost a fondo. A los 2,5 s, la cola de cada nave, clara por encima del rugido, sin tapar el núcleo.
2. Lanzar y frenar enseguida: la cola corta.
3. RACE: un rival que lanza el boost cerca. Se oye su cola, con su Doppler y su distancia.
4. Comparar con la maqueta (V3, B1, H3): que se parezca. Si no, `TailVolume`.

## 9. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Tu nave** | Secciones 2, 3, 4, 6 y 7 | Pruebas 1–4, 6–10 · Manual 1, 2, 4 · Commit `feat:` |
| **2 · Rivales** | Sección 5 · versión | Prueba 5 · Manual 3 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md` (y la línea de arquitectura si entra una clase).

## 10. Fuera de alcance

- La explosión al lanzar y la luz en las toberas de la maqueta (descartadas). El anillo de encendido de `efectos-5` se queda como está.
- Cambios en el boost (cargas, cooldown, impulso) o en el rugido del boost.
- Las demás colas de la maqueta.
- Lo que queda de «más ideas!»: aterrizaje, túneles y muros.
