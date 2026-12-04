# VECTORY — Spec: Sonido 7 · Aterrizaje

Versión 2.0 · 2026-12-04 · Estado: **definido, listo para implementar**

> **Cambio respecto a la 1.0:** se sustituye el sonido entero (el «trash» con roce y chispas de la 1.0 no convenció en el juego). **El disparo, los niveles, los rivales, los cortes y los parámetros de volumen siguen igual** que en la 1.0. Lo que cambia es la voz: ahora es un **generador muestra a muestra** con siete capas.

Al aterrizar tras una cresta suena un **toque de bajos a velocidad**, como el de un coche de rally que toca con los bajos: un golpe sordo de chasis con un **portazo de coche** («THUMP-chk»), un **gonk** grave de casco, un crujido corto, un **roce** áspero que agarra y suelta y **chispas de soldadura** que chisporrotean y se apagan después del roce. Metal contra metal, con peso, sin estridencias.

- **Un solo sonido para todas las naves.**
- Tres niveles, los de la sacudida de `pista-3d` y de `efectos-3-aterrizaje`:

| Velocidad de caída | Nivel | Qué suena |
|---|---|---|
| Menos de 3 m/s | Suave | golpe de chasis, portazo, gonk y crujido (flojos) |
| De 3 a 8 m/s | **Medio** | todo: también el roce (0,53 s), los granos y las chispas |
| 8 m/s o más | **Fuerte** | todo, más fuerte, con el roce más largo (0,84 s) y más chispas |

- Para tu nave y para los rivales.

Es **solo sonido**. No cambia el aterrizaje, la sacudida, la compresión ni los efectos visuales de `efectos-3`.

## Maqueta de referencia

**`designs/sonido-aterrizaje.html`** («VECTORY · Aterrizaje»), versión final. **Sustituye** a la maqueta de la 1.0.

El sonido de la maqueta **no** usa nodos de Web Audio: lo calcula **`genLanding(fs, lvl, seed)`** muestra a muestra en un búfer, con filtros biquad propios (`biq`) y su propio generador aleatorio (`mkRng`). Es JavaScript puro, **sin dependencias**, pensado para pasarlo **casi línea a línea a C#**. Por eso esta spec no repite cada fórmula: **el código de la maqueta es la referencia** y aquí van el orden, los valores y las reglas.

Funciones: `genLanding` y, dentro, en este orden, `thudLayer`, `doorLayer`, `gonkLayer`, `crunchLayer`, `scrapeLayer`, `scrapeGrains` y `sizzle`, con las auxiliares `grain`, `plateColor`, `biq` y `mkRng`. Los valores, en el objeto **`LAND`**.

El motor, la pista, las naves, la vista de cabina y el filtro y el lado del rival de la maqueta son aproximados y **no** son parte de esta spec. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Rama: si la 1.0 sigue en **`feature/audio-landing`** sin integrar, se sigue en esa rama. Si ya está integrada, rama nueva **`feature/audio-landing-v2`**. Versión: la siguiente **patch** sobre la que haya, en el commit de la última etapa.

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Qué hay ya de la **1.0** en el código: la voz (`LandingVoice` o como se llame), el disparo, los niveles, los rivales y los parámetros. Lo que **se queda** (sección 5) y lo que **se cambia** (la voz).
2. Dónde se puede **calcular el búfer** del aterrizaje (sección 2.2) sin bloquear el hilo de audio, y cuánto tarda. Si no hay un sitio claro, se pregunta.
3. Si en `scripts/Audio/` ya hay un **biquad** con las fórmulas RBJ (paso bajo, paso alto, paso banda de ganancia 0 dB en el pico) que se pueda reutilizar sin cambiar su comportamiento.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Bases

### 2.1 Cómo pasar la maqueta a C#

- **Biquad**: las fórmulas de `biq` son las RBJ (las de Web Audio). **La Q va en lineal tal cual** (aquí no hay conversión de dB: el generador ya usa Q lineal en todos sus filtros). El paso banda tiene ganancia 1 en el pico.
- **Ruido**: `R() * 2 − 1`, es decir `uniforme(−1…1)` **sin** el × 0,5 de las bases de otras specs.
- **Aleatorio**: `mkRng` es un xorshift de 32 bits. En C# vale el `SynthRandom` con semilla que ya hay: **no hace falta** que salga la misma secuencia que en la maqueta, solo que con la misma semilla salga lo mismo. **Cada aterrizaje, semilla nueva.**
- **Orden**: las capas consumen aleatorios en el orden de `genLanding`. Se respeta ese orden (así una semilla da siempre el mismo sonido).
- `Math.round` de JS (el ,5 sube) → `floor(x + 0,5)`, **no** `Math.Round` de C#.
- **Recorte de salida**: `tanh(1,3 · x) / tanh(1,3)` y luego paso bajo 7500 Hz.

### 2.2 Búfer

El sonido se calcula **entero al aterrizar** en un búfer y luego se reproduce:

- **Duración**: `max(1,2 s, roce + 0,25 + 0,45 s)` (suave 1,2 s; medio unos 1,23 s; fuerte unos 1,54 s). El mínimo de 1,2 s es para que la cola del gonk se apague y no se corte.
- Los **últimos 60 ms** bajan a 0 en línea recta.
- **Sin basura**: un búfer **reservado al empezar** por nave (2 s a la frecuencia de mezcla) y los filtros y voces preparados de antemano. Al aterrizar se reinician y se rellenan; no se crea nada nuevo.
- **No se calcula en el hilo de audio**: en la maqueta (JavaScript) el fuerte tarda unos 45 ms, mucho más que un bloque. Se calcula aparte (inventario, punto 2) y se reproduce cuando esté. Un retraso de hasta **30 ms** desde el aterrizaje es aceptable.

## 3. El sonido (etapa 1)

### 3.1 Niveles

Los mismos que en la 1.0. Cada nivel da un volumen `G`, un brillo `k` y un roce base `sc`:

| Nivel | `G` | `k` | `sc` | Roce real (`sc · 1,4`) |
|---|---|---|---|---|
| Suave | 0,28 | 0,45 | — | — |
| Medio | 0,46 | 0,6 | 0,38 s | 0,532 s |
| Fuerte | 0,65 | 0,75 | 0,6 s | 0,84 s |

Todo × `LandingVolume` (= 1), por fuera del generador.

### 3.2 Tono

**`pf` = 1,2**: lo grave y lo medio sube un 20 %. Se aplica a:

- el golpe de chasis y el portazo, en todas sus frecuencias;
- el roce, la vibración del chasis y los granos de rascado;
- y, con `√pf`, al crujido y a los dos chasquidos del cierre.

**No** se aplica al gonk ni a las chispas.

### 3.3 Las capas

Todas empiezan en el momento del aterrizaje (`t` = 0) salvo donde se dice otra cosa. `e(a, τ)` es la envolvente de golpe: sube en línea recta hasta 1 en `a` segundos y desde ahí cae con `exp(−(t − a) / τ)`.

| # | Capa (función) | Qué es | Valores clave |
|---|---|---|---|
| 1 | Golpe de chasis (`thudLayer`) | ruido muy grave + seno corto, sin resonancia | dos paso bajo 260·pf Hz, `e(2 ms, 25 ms)` × 1,6 · seno 68·pf Hz con caída 50 ms × 0,35 · × 1,35 · G · 0,3 s |
| 2 | Portazo (`doorLayer`) | golpe de aire, cuerpo de puerta, panel amortiguado y cierre doble | aire: dos paso bajo 90·pf Hz, `e(3 ms, 60 ms)` × 1,5 + seno 52·pf Hz con caída 70 ms × 0,35 · cuerpo: paso banda 180·pf (Q 1,2) × 2,4 + 330·pf (Q 1,5) × 1,7, `e(1 ms, 45 ms)` · panel: `plateColor(220·pf, 0,025)` de un toque `e(0,5 ms, 4 ms)`, × 4,25 · todo × G · (0,75 + 0,25 k) · 0,35 s · cierre: grano a 4 ms (3 ms, 2000–2400·√pf Hz, Q 6, 0,35 G) y grano a 16–22 ms (2,5 ms, 3100–3600·√pf Hz, Q 6, 0,25 G) |
| 3 | Gonk de casco (`gonkLayer`) | golpe grave de metal grande | base 72 Hz · proporciones 1 / 1,5 / 2,3 / 3,1 · τ 0,45 / 0,3 / 0,18 / 0,1 s · ganancias 1 / 0,6 / 0,4 / 0,25 · Q = π·f·τ · la primera con una gemela a +0,35 Hz (× 0,6) · cada frecuencia × (1 ± 0,5 %) · toque: ruido por paso bajo 900 Hz con `e(1 ms, 3 ms)` · × G · (0,7 + 0,3 k) · × **240** · dura `0,45 · 6 + 0,05` s |
| 4 | Crujido (`crunchLayer`) | granos cortos de metal en los primeros 40 ms | `round((5 + 5k) · 0,8)` granos · en 0–40 ms · 2–6 ms · 1500–4000·√pf Hz · Q 1,2–2,2 · 0,8 · G · (0,25…0,5) |
| 5 | Roce (`scrapeLayer`) · medio y fuerte | ruido áspero que agarra y suelta + vibración grave | desde 8 ms, dura `sc · 1,4` · ruido: paso alto 600 Hz (500·pf) y paso bajo 3840 Hz (3200·pf, tope 6500) × 0,85 · G · 0,55 · vibración: otro ruido por dos paso bajo 384 Hz (320·pf) × 1,7 · G · 0,9 · envolvente: sube en 15 ms, plana hasta el 30 %, cae con `exp(−(u − 0,3) · 4)`, 0 desde el 97 % · agarrones: objetivo al azar 0,35–1, nuevo cada `(1/45 s) · (0,5…1,5)`, seguido con τ 4 ms; multiplica a las dos partes |
| 6 | Granos de rascado (`scrapeGrains`) · medio y fuerte | chasquidos de rascado, más al principio | `round(roce · 90 · 0,8 · (0,6 + 0,6k))` · posición `8 ms + u^1,5 · roce · 0,95` · 3–14 ms · 840–3360 Hz (700–2800·pf) · Q 1,5–3 · 0,8 · G · (0,15…0,45) · (1 − 0,7 u) |
| 7 | Chispas de soldadura (`sizzle`) · medio y fuerte | micro-chasquidos sobre un siseo que parpadea, y chispazos gordos | desde 15 ms, duran `roce + 0,25 s` · densidad 900 · (0,5 + 0,5k) por segundo × envolvente · tamaño `−ln(1 − u) · 0,18 · 1,5`, signo al azar, con una muestra de rebote a × −0,6 · siseo: paso banda 5000 Hz (Q 0,6) × 0,45 · 0,07 · parpadeo 0,3–1 cada `(1/45 s) · (0,5…1,5)`, τ 6 ms · chispazos: `round(7 · (0,5 + 0,5k))`, 1–3 ms, 0,25–0,5 · todo por dos paso alto 2600 Hz y un paso bajo 7000 Hz · × 2,6 · G |

**El grano** (`grain`), común a 2, 4 y 6: ruido por un paso banda con su frecuencia y su Q, envolvente `min(1, t / 0,5 ms) · exp(−t / (dur · 0,5))`, dura `dur · 3`, × `2 · amp`.

**El panel** (`plateColor`): ocho paso banda en paralelo a `f0` × 1 / 1,47 / 1,81 / 2,33 / 2,65 / 3,03 / 3,62 / 4,17, con `τ = τ0 · (1/r)^0,4`, `Q = π·f·τ` y ganancia `1/√(i+1)`.

### 3.4 Salida

Todas las capas se suman en el búfer → `tanh(1,3 · x) / tanh(1,3)` → paso bajo 7500 Hz (Q 0,7) → × **0,87** → fundido final de 60 ms.

### 3.5 Mezcla

El búfer se reproduce como una voz de un golpe (`sonido-3`, 8; como la cola del boost), antes de `tanh(m · master)`, y pasa por el filtro de cabina que ya hay. Sin buses nuevos. Si en el juego queda fuerte o flojo, se toca **`LandingVolume`**, no los valores del generador.

## 4. Cuándo suena

Igual que en la 1.0:

- Con cada **aviso de aterrizaje** de `pista-3d`, con su velocidad de caída y el nivel de 3.1 (umbrales 3 y 8 m/s, los de `pista-3d`).
- **Mínimo** `LandingMinSpeed` = 1 m/s, si se puso en la 1.0.
- **Una voz por nave**: si aterriza otra vez con el sonido anterior aún sonando, el viejo se corta (fundido de 5 ms) y empieza el nuevo.
- **Choque con la barrera** a la vez: suenan los dos.
- **Fantasma**: nada. **Pausa**: no avanza.
- **Recolocación**, **F10**, **RESTART** o salir: se corta sin sonido.

## 5. Rivales (etapa 2)

Igual que en la 1.0: el mismo sonido, con **su propia semilla**, en su mezclador, × **0,87**, por su filtro de distancia, la cabina, la atenuación y el lado; **sin Doppler**; a más de 400 m, no suena. Si la 1.0 ya tenía los rivales hechos, esta etapa es solo comprobar que usan la voz nueva.

## 6. Arquitectura

- La voz del aterrizaje (la de la 1.0, o una nueva) pasa a contener el **generador**: una clase pura en `scripts/Audio/` (nombre orientativo `LandingGenerator`) con `Render(level, seed, buffer)` → número de muestras, y las siete capas como métodos privados. Sin Godot.
- Los valores de `LAND` como constantes de la clase (no hace falta sacarlos al Inspector; solo `LandingVolume` y los de 7).
- Se quita el código de la voz de la 1.0 que ya no se usa.

## 7. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| `LandingVolume` | 1 |
| `LandingMinSpeed` | 1 m/s (si se puso en la 1.0) |
| Umbrales suave → medio → fuerte | 3 / 8 m/s (los de `pista-3d`) |
| `G` suave / medio / fuerte | 0,28 / 0,46 / 0,65 |
| `k` suave / medio / fuerte | 0,45 / 0,6 / 0,75 |
| `sc` medio / fuerte | 0,38 / 0,6 s |
| Rivales: factor | 0,87 |

## 8. Pruebas

### Unitarias mínimas

1. **Niveles**: 2,9 m/s → suave, 3 → medio, 7,9 → medio, 8 → fuerte.
2. **Duración del búfer**: suave 1,2 s; medio 1,232 s; fuerte 1,54 s (± 1 bloque).
3. **Capas por nivel**: en suave no se calculan el roce, los granos ni las chispas. En medio y fuerte, sí.
4. **Cuentas**: crujido 6 / 6 / 7 granos (suave / medio / fuerte). Granos de rascado 37 (medio) y 64 (fuerte). Chispazos gordos 6 y 6.
5. **Final**: los últimos 60 ms bajan a 0 y la última muestra es 0. Justo antes del fundido, por debajo de −45 dB.
6. **Pico**: en 20 semillas, el fuerte nunca pasa de 0,95 y el suave de 0,6.
7. **Tono**: el paso alto del roce está a 600 Hz (500 · 1,2) y el paso bajo del golpe de chasis a 312 Hz (260 · 1,2). El gonk sigue en 72 Hz.
8. **Semilla**: con la misma semilla, el mismo búfer muestra a muestra; con otra, distinto.
9. **Sin basura**: aterrizar no reserva memoria.
10. **Tiempo**: calcular el fuerte tarda menos de 25 ms en Release, y el sonido empieza menos de 30 ms después del aterrizaje.
11. **Corte**: al recolocar, la voz se calla en menos de 20 ms y no vuelve.
12. **Sin cambios**: sin aterrizajes, la salida del sintetizador es la misma muestra a muestra que antes.
13. Los tres niveles: sin NaN, dentro de −1…1 después de la mezcla.

### Manual (el usuario)

1. TIME TRIAL, persecución y cabina: salto pequeño → toque de portazo y gonk flojos, sin roce.
2. Salto medio → portazo, gonk, roce y chispas.
3. Salto grande → lo mismo, más fuerte, con el roce y las chispas más largos, **sin pasarse de volumen**.
4. Comparar con la maqueta (mismas teclas 1, 2, 3): que suene igual. Si suena distinto, **es un fallo de traducción**: revisar Q, ruido y orden antes de tocar volúmenes.
5. RACE: un rival que aterriza cerca se oye, con su distancia y su lado.

## 9. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Generador nuevo** | Secciones 2, 3, 4, 6 y 7 · se quita la voz de la 1.0 | Pruebas 1–13 · Manual 1–4 · Commit `feat:` |
| **2 · Rivales** | Sección 5 · versión | Manual 5 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 10. Fuera de alcance

- El sonido de la 1.0 (trash, roce y chispas de entonces) y todas las variantes descartadas de la maqueta.
- Carácter por nave; rebote o zumbido de antigravedad; chapa amortiguada en el roce; crash.
- Cambios en el aterrizaje, la sacudida, la compresión o los efectos visuales de `efectos-3`.
- Vibración del mando.
- Lo que queda de «más ideas!»: túneles y muros.
