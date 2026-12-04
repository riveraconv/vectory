# VECTORY — Spec: Sonido 7 · Aterrizaje

Versión 1.0 · 2026-12-03 · Estado: **definido, listo para implementar**

Al aterrizar tras una cresta, hoy no suena nada. Con esta spec suena un **crash de metal contra metal** que se convierte en un **roce arrastrado a velocidad**, con el **chisporroteo** de las chispas encima. Es un toque desde una altura, no una colisión: sucio y con peso, pero sin estridencia.

- **Un solo sonido para todas las naves** (sin carácter por nave).
- Tres niveles, los mismos que la sacudida de `pista-3d` y los efectos de `efectos-3-aterrizaje`:

| Velocidad de caída | Nivel | Qué suena |
|---|---|---|
| Menos de 3 m/s | Suave | golpe flojo (masa, crash y chatarra) |
| De 3 a 8 m/s | **Medio** | golpe + **roce** 0,38 s + **chispas** |
| 8 m/s o más | **Fuerte** | golpe + **roce** 0,6 s + **chispas** (el doble) |

- Para tu nave y para los rivales.

Es **solo sonido**. No cambia el aterrizaje, la sacudida, la compresión ni los efectos visuales de `efectos-3`.

Maqueta de referencia: **`designs/sonido-aterrizaje.html`** («VECTORY · Aterrizaje»). Funciones de referencia: **`landSound`**, y dentro `mass`, `crash`, `debris`, `scrape` y `sparks`. Disparo: `step` (al tocar el suelo). El motor, la pista, las naves y la vista de la maqueta son aproximados y **no** son parte de esta spec (la vista de cabina de la maqueta tampoco: en el juego se usa el filtro de cabina que ya hay). **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Rama: **`feature/audio-landing`** (nueva, desde la última integrada). Versión: la siguiente **minor** (0.35.0 si se parte de 0.34.0), en el commit de la última etapa.

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Cómo llega el **aviso de aterrizaje** de `pista-3d` (el mismo que usa `efectos-3`): velocidad de caída, si sale para las 8 naves y si ya hay una clasificación suave / medio / fuerte que se pueda **reutilizar** (no se duplican los umbrales).
2. Si el aviso sale también en contactos mínimos (rozar la cresta sin despegar de verdad). Si sale, se usa el mínimo de la sección 4 para no hacer ruido de más.
3. Cómo se suman hoy las **voces de un golpe** (`sonido-3`, 8; cola del boost de `sonido-6`) en tu sintetizador y en el de cada rival, para seguir el mismo patrón (voz con su envolvente, sin basura).
4. Si en `scripts/Audio/` ya hay **ruido** con semilla, **paso banda / paso bajo / paso alto** (`Biquad`) y un **seguidor** (`SynthMath.Follow`) para reutilizarlos.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Bases

Como en la `sonido-4` (1.1) y la `sonido-6` (2), con dos diferencias que hay que respetar:

- Todo va dentro del sintetizador puro, en bloques de 128 muestras, sin Godot y sin basura por bloque.
- **Q de los filtros:** en la maqueta (Web Audio), la Q de `lowpass` y `highpass` va en **dB** y en `Biquad` es lineal: `10^(dB/20)`. Por eso:
  - Q 0,5 dB → **1,06**;
  - Q por defecto de Web Audio (1 dB), donde la maqueta no pone Q → **1,12**.
  - La Q de `bandpass` ya es lineal y se copia tal cual.
- **Ruido (diferencia 1):** en esta spec el ruido es **`uniforme(−1…1)`**, sin el × 0,5 de las bases (la maqueta usa un búfer a escala completa). Cada ruido nuevo, de un `SynthRandom` con **semilla propia**.
- **Saturación (diferencia 2):** la maqueta usa un `WaveShaper`, que **recorta la entrada a −1…1** antes de la curva. Por eso aquí la saturación es:

  `sat(x) = tanh(2,5 · clamp(x, −1, 1))`

  (sin dividir por `tanh(k)`). Con la ganancia previa alta, la mayoría del golpe va recortado: es lo que le da el grano. No se cambia por la `sat_k` normalizada de otras specs.
- **Envolvente de golpe** `env(pico, a, τ)`: vale 0 al empezar, sube en línea recta hasta `pico` en `a` segundos y desde ahí baja hacia 0 con τ (`Follow`). La voz de cada parte se quita a los `a + 8·τ` s.
- `setTargetAtTime(x, t, τ)` → `SynthMath.Follow` por bloque con esa τ. `exponentialRampToValueAtTime` → planeo exponencial, como en `sonido-6` (2.1).

## 3. El sonido (etapa 1)

### 3.1 Niveles

Cada nivel da un volumen `G` y un brillo `k`:

| Nivel | `G` | `k` | Roce `sc` | Chispas `n` |
|---|---|---|---|---|
| Suave | 0,28 | 0,45 | — | — |
| Medio | 0,46 | 0,6 | 0,38 s | 26 |
| Fuerte | 0,65 | 0,75 | 0,6 s | 50 |

Todo lo de abajo se multiplica además por `LandingVolume` (= 1).

`t` = el momento del aterrizaje. Las partes empiezan en `t` salvo donde se dice otra cosa.

### 3.2 Masa (`mass`)

El peso de la nave, grave y seco:

- Seno que baja en exponencial de **66,7 Hz** (58 · 1,15) a **58 Hz** en **0,04 s**.
- `env(0,5 · G, 0,004 s, τ = 0,035 + 0,02 · k)`.

### 3.3 Crash (`crash`)

Ruido metálico, sin nota:

1. Ruido → envolvente propia: de 0 a 1 en **1,5 ms**, luego hacia 0 con τ **0,09 s**. La voz dura `0,09 · 8 + 0,1` s.
2. Ese ruido entra **en paralelo** en cinco paso banda, Q **4**, y se suman con su ganancia:

| Banda | Frecuencia | Ganancia |
|---|---|---|
| 0 | 620 Hz | 0,80 |
| 1 | 980 Hz | 1,00 |
| 2 | 1450 Hz | 0,90 |
| 3 | 2200 Hz | 0,75 |
| 4 | 3100 Hz | 0,55 |

   - Cada frecuencia, × `(1 + aleatorio(−0,015…0,015))` en cada golpe.
   - Cada ganancia, × `k^(0,25 · i)` (`i` = número de banda): los agudos bajan en los golpes flojos.
3. Suma × **4,5 · (0,6 + 0,6 · k)** → `sat` → paso bajo **6000 · (0,55 + 0,45 · k)** Hz, Q 1,06 → paso alto **160 Hz**, Q 1,12 → × **0,51 · G** (0,85 · 0,6).

### 3.4 Chatarra (`debris`)

Chasquidos metálicos sueltos justo detrás del crash:

- Cuántos: `floor(10 · (0,4 + 0,6 · k) + 0,5)` (redondeo de la maqueta: el ,5 sube; ojo, `Math.Round` de C# redondea al par).
- Cada uno:
  - `u = aleatorio(0…1)^1,6`; suena en `t + 0,015 + u · 0,22` s;
  - ruido → paso banda a una de **900 / 1500 / 2300 Hz** al azar, × `aleatorio(0,9…1,1)`, Q 4 → paso bajo **4500 Hz**, Q 1,12;
  - `env(0,14 · G · (1 − u) · aleatorio(0,5…1), 0,8 ms, τ = aleatorio(6…14 ms))`. (0,14 = 0,7 · 0,2.)

### 3.5 Roce (`scrape`) · solo medio y fuerte

Metal arrastrado a velocidad. Empieza en `t + 0,01` y dura `sc` (tabla 3.1):

1. **Ruido con temblor** («agarra y suelta»): el ruido se multiplica por una curva de **600 puntos** repartidos en `sc`, con interpolación lineal entre puntos. Cada punto, con `u` = posición de 0 a 1:

   `e(u) = min(1, x / 0,012) · (u < 0,25 ? 1 : exp(−(u − 0,25) · 4,2))`, y 0 si `u > 0,97`

   (`x` = segundos desde el inicio), × `aleatorio(0,45…1)` **distinto en cada punto**. Los aleatorios se sacan al empezar la voz, no por bloque.
2. Cuatro paso banda **en paralelo**, Q **6**, que bajan en exponencial hasta el **82 %** de su frecuencia en `sc`:

| Banda | Desde → hasta | Ganancia |
|---|---|---|
| 0 | 1250 → 1025 Hz | 0,80 |
| 1 | 2050 → 1681 Hz | 1,00 |
| 2 | 3000 → 2460 Hz | 0,85 |
| 3 | 4200 → 3444 Hz | 0,55 |

3. Suma × **2,2** → `sat` → paso alto **700 Hz**, Q 1,12 → paso bajo **6500 + 1500 · k** Hz, Q 1,06 → × **0,7 · G**.

### 3.6 Chispas (`sparks`) · solo medio y fuerte

Empiezan en `t + 0,03`. Ventana `w = 0,9 · sc`. **No se multiplican por `G`**: el nivel solo cambia cuántas hay y cuánto duran.

1. **Chasquidos**: `n` (tabla 3.1). Cada uno:
   - `u = aleatorio(0…1)^1,3`; suena en `t + 0,03 + u · w`;
   - ruido, `env(aleatorio(0,25…0,6) · (1 − 0,8 · u), 0,5 ms, τ = aleatorio(1,2…3,2 ms))`.
2. **Siseo**: ruido → paso banda **5200 Hz**, Q 0,8 → de 0 a **0,09** en línea recta en 0,03 s y luego hacia 0 con τ `w / 3`. La voz dura `w + 0,3` s.
3. Chasquidos y siseo juntos → paso alto **2400 Hz**, Q 1,12 → paso bajo **7000 Hz**, Q 1,06 → × **1,1**.

### 3.7 Mezcla

Todas las partes se suman en la misma mezcla que las voces de un golpe (`sonido-3`, 8; como la cola del boost), antes de `tanh(m · master)`. Sin buses nuevos. Pasan por el filtro de cabina que ya hay, como el resto de golpes.

Si en el juego queda fuerte o flojo comparado con la maqueta, se toca **`LandingVolume`**, no los niveles.

## 4. Cuándo suena (etapa 1)

- Con cada **aviso de aterrizaje** de `pista-3d`, con su velocidad de caída y el nivel de la sección 3.1 (umbrales 3 y 8 m/s, los de `pista-3d`).
- **Mínimo** `LandingMinSpeed` = **1 m/s**: por debajo no suena nada. Solo hace falta si el inventario (punto 2) dice que el aviso sale en contactos mínimos; si no, se deja igual y se apunta.
- **Una voz por nave**. Si aterriza otra vez con el sonido anterior aún sonando, el viejo se corta y empieza el nuevo.
- **Choque con la barrera** a la vez: suenan los dos.
- **Fantasma**: nada.
- **Pausa**: no avanza.
- **Recolocación**, **F10** (cambio de nave), **RESTART** o salir: lo que suene se corta sin sonido.

## 5. Rivales (etapa 2)

Cada rival lleva el mismo sonido cuando aterriza:

- misma voz, en su mezclador, con sus propios aleatorios;
- volumen × **0,87**, como su núcleo y su cola del boost;
- pasa por su filtro de distancia, la cabina, la atenuación y el lado, como el resto de sus capas (en la maqueta el rival va con un filtro, un lado y un volumen fijos, solo para oírlo desde fuera);
- **sin Doppler**: el golpe no tiene nota; el Doppler de su núcleo no se aplica aquí;
- a más de 400 m, no suena (como todo el rival).

## 6. Arquitectura

- Una clase pura nueva en `scripts/Audio/` (nombre orientativo `LandingVoice`), con `Start(level)`, `Cut()` y la muestra por bloque. Dentro, las cinco partes de la sección 3.
- Niveles y parámetros en el objeto de ajustes de sonido (sección 7).
- El sintetizador de tu nave y el de cada rival reciben el **aviso de aterrizaje** (inventario, punto 1) y disparan la voz.

## 7. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| `LandingVolume` | 1 |
| `LandingMinSpeed` | 1 m/s (solo si hace falta, sección 4) |
| Umbrales suave → medio → fuerte | 3 / 8 m/s (los de `pista-3d`, sin duplicar) |
| `G` suave / medio / fuerte | 0,28 / 0,46 / 0,65 |
| `k` suave / medio / fuerte | 0,45 / 0,6 / 0,75 |
| Roce medio / fuerte | 0,38 / 0,6 s |
| Chispas medio / fuerte | 26 / 50 |
| Rivales: factor | 0,87 |

## 8. Pruebas

### Unitarias mínimas

1. **Niveles**: caída de 2,9 m/s → suave, 3 → medio, 7,9 → medio, 8 → fuerte. Por debajo de `LandingMinSpeed`, nada.
2. **Partes**: en suave suenan masa, crash y chatarra, y **no** el roce ni las chispas. En medio y fuerte, las cinco.
3. **Duración**: en fuerte, la voz está por debajo de −60 dB antes de 1,2 s y queda libre. En suave, antes de 0,8 s.
4. **Chatarra**: suave → 7 chasquidos; medio → 8; fuerte → 9.
5. **Roce**: la banda 1 empieza en 2050 Hz y acaba en 1681 Hz a los `sc` s. A los `0,97 · sc` s, el roce vale 0.
6. **Chispas**: medio → 26 chasquidos; fuerte → 50. Su volumen no cambia con `G`.
7. **Saturación**: `sat(3)` = `sat(1)` = `tanh(2,5)`.
8. **Semilla**: con la misma semilla, la misma salida muestra a muestra.
9. **Corte**: con `Cut()` o al recolocar, la voz se calla en menos de 20 ms y no vuelve.
10. **Sin basura**: `Mix` con un aterrizaje sonando no reserva memoria.
11. **Sin cambios**: sin aterrizajes, la salida del sintetizador es la misma muestra a muestra que antes.
12. Los tres niveles: sin NaN, dentro de −1…1 después de la mezcla.

### Manual (el usuario)

1. TIME TRIAL, persecución y cabina: cresta con salto pequeño → golpe flojo, sin roce.
2. Salto medio → crash y roce corto con chispas.
3. Salto grande → crash más sucio, roce más largo y más chispas, **sin pasarse de volumen**.
4. Que el sonido cuadre con las chispas y el polvo de `efectos-3`.
5. RACE: un rival que aterriza cerca se oye, con su distancia y su lado.
6. Comparar con la maqueta: que se parezca. Si no, `LandingVolume`.

## 9. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Tu nave** | Secciones 2, 3, 4, 6 y 7 | Pruebas 1–12 · Manual 1–4, 6 · Commit `feat:` |
| **2 · Rivales** | Sección 5 · versión | Manual 5 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md` (y la línea de arquitectura si entra una clase).

## 10. Fuera de alcance

- Carácter por nave en el aterrizaje (descartado: un solo sonido).
- El rebote o zumbido de antigravedad al aterrizar (descartado: sonaba a goma).
- Cambios en el aterrizaje, la sacudida, la compresión o los efectos visuales de `efectos-3`.
- Vibración del mando.
- Lo que queda de «más ideas!»: túneles y muros.
