# VECTORY — Spec: Sonido 8 · Choques

Versión 1.2 · 2026-12-04 · Estado: **etapas 0 a 3 implementadas · 1.2 pendiente**

> **Cambio en la 1.2** (sale de la maqueta, versión final 1.2): el golpe **fuerte entre naves** deja de ser A · dos cascos. Es **F3 · chapa hundida** con la vista en persecución y **F2 · choque de coches** en cabina, según la vista **al sonar el golpe** (sección 3.6). El medio entre naves, la barrera y el roce **no cambian**. Etapa aparte, **1.2 · Fuerte entre naves** (sección 11).

> **Cambio en la 1.1:** en el golpe **medio y fuerte entre naves**, las chispas de soldadura (`sizzle`) sonaban a «caja de caramelos»: chasquidos sueltos que suenan a cosas pequeñas rebotando. Se cambian por un **siseo**: ruido agudo que parpadea y se apaga, **sin ningún chasquido** (sección 3.5). Todo lo demás del golpe entre naves (A · dos cascos) **no cambia**. Las chispas del golpe contra la barrera y las del roce continuo **tampoco cambian**. Va como etapa aparte, **1.1 · Chispas de naves** (sección 11), con commit `fix:`.

Los choques contra la **barrera** y **entre naves** suenan, en la línea del aterrizaje (`sonido-7` v2.0): metal con peso, golpe de chasis, portazo, gonk de casco, crujido, roce áspero y chispas de soldadura. En el fuerte hay además un **crash** de chapa, porque aquí sí es una colisión.

| Contacto | Roce | Medio | Fuerte |
|---|---|---|---|
| **Barrera** | roce continuo con chispas | golpe pesado | golpe pesado, con más crash |
| **Naves, de lado** | roce continuo más suave, con chispas | — | golpe de **dos cascos** |
| **Naves, por detrás** | **roce sordo** grave, sin chispas | golpe de **dos cascos** (alcance) | golpe de dos cascos |

- **Un solo sonido para todas las naves.**
- Para tu nave y para los rivales (también entre dos rivales).
- **Nunca a modo de metralleta**: un golpe real da un solo sonido, aunque la colisión mande muchos avisos (sección 5).

Es **solo sonido**. No cambia la física, el daño, la sacudida ni los efectos de `efectos-1`.

## Maqueta de referencia

**`designs/sonido-choques.html`** («VECTORY · Choques»), versión final.

Hay dos piezas:

- **Golpes (medio y fuerte)**: se calculan **enteros en un búfer**, como el aterrizaje, con **`genHit(fs, kind, lvl, v, seed, len)`**. Capas, en este orden: `thud`, `door` (y su gemelo), `gonk` (uno por casco), `crunch`, `crash`, `scrapeB`, `grainsB` y `sizzle` (barrera) o `sparkSpray` en modo `'siseo'` (naves, v1.1). Auxiliares: `grain`, `plateColor`, `Biquad`/`biq`, `env` y `mkRng`. Valores en **`HIT`** y **`HV`**.
- **Roce (continuo)**: se genera **en tiempo real, bloque a bloque**, con la clase **`ScrapeVoice`** (`start`, `stop`, `process`). Valores en **`RT`**.

La elección final de la maqueta: **barrera** `HIT.wall[1]` (B · Pesado) para medio y fuerte y `RT.wall[0]` para el roce; **naves** `HIT.ship[0]` (A · Dos cascos) para medio y fuerte, `RT.side[0]` para el roce de lado y `RT.rear` para el roce por detrás. **Duración ×2**: `LEN = 2`. **Chispas de naves**: `SPK = 'siseo'` (v1.1). Las demás variantes de `HIT` (también las metálicas M1–M3, índices 3–5) y `RT`, y los modos `'esmeril'` y `'fina'` de `sparkSpray`, **no** son parte de esta spec. No hace falta portarlas.

Es JavaScript puro, sin dependencias, pensado para pasarlo **casi línea a línea a C#**. Por eso la spec no repite cada fórmula: **el código de la maqueta es la referencia**, y aquí van el orden, los valores efectivos y las reglas. La pista, las naves, las chispas dibujadas, el motor y el filtro y el lado del rival de la maqueta son aproximados y **no** son parte de esta spec. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Rama: **`feature/audio-collisions`**, desde la última integrada (con la `sonido-7` v2.0 dentro). Versión: la siguiente **minor**, en el commit de la última etapa.

**Solo PC.**

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Qué avisos de choque hay hoy y desde dónde se escuchan para las 8 naves. Es lo mismo que usa `efectos-1` (su evento de choque): tipo (barrera / naves), nivel, **tipo de roce** (de lado / por detrás), las naves implicadas, si es el inicio de un golpe o un frame de roce, y la espera de 0,3 s. Si los efectos ya tienen un punto único de escucha, se usa ese.
2. **Cada cuánto llegan** esos avisos en los casos malos, medido en F9 o en la consola: nave aplastada contra la barrera, dos naves encajadas, roce que parpadea, salida con los 8 juntos. Cuántos avisos de golpe por segundo y cuántos cortes de roce por segundo. Es la referencia de la sección 5.
3. Si el **generador del aterrizaje** (`LandingGenerator` o como se llame) tiene ya `grain`, `plateColor`, el biquad RBJ, `thud`, `door`, `gonk`, `crunch` y `sizzle` reutilizables **sin cambiar cómo suena el aterrizaje**. Lo que se pueda compartir se saca a una pieza común; si no, se apunta.
4. Dónde se calcula hoy el búfer del aterrizaje fuera del hilo de audio y cuánto tarda, para hacer lo mismo con los golpes (que son más largos: hasta 3,7 s).
5. Cómo se mezcla hoy el aterrizaje en tu nave y en los rivales (voz de un golpe, factor 0,87, filtro de distancia, cabina, lado, corte a 400 m), para hacerlo igual.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Bases

### 2.1 Cómo pasar la maqueta a C#

Igual que la `sonido-7`, 2.1:

- **Biquad**: fórmulas RBJ, **Q lineal tal cual**, paso banda con ganancia 1 en el pico. En la maqueta la frecuencia se limita a 0,45 · fs.
- **Ruido**: `R() * 2 − 1`, uniforme −1…1, sin × 0,5.
- **Aleatorio**: `SynthRandom` con semilla. Misma semilla, mismo resultado; **cada golpe y cada roce, semilla nueva**. Las capas consumen aleatorios en el orden de `genHit` y de `ScrapeVoice.process`.
- `Math.round` de JS → `floor(x + 0,5)`.
- **Recorte de salida**: `tanh(1,3 · x) / tanh(1,3)`, y luego × 0,87. En los golpes, entre medias, paso bajo 7500 Hz (Q 0,7).

### 2.2 Niveles

Los de siempre (`barreras-y-colisiones` y `rivales-3-contacto`): **roce** con menos de 30 km/h de cierre, **medio** de 30 a 90 y **fuerte** con 90 o más.

| Nivel | `G` | `k` |
|---|---|---|
| Medio | 0,5 | 0,6 |
| Fuerte | 0,72 | 0,8 |

El roce no usa `G` ni `k`: lleva su propio volumen (sección 4).

### 2.3 Duración ×2

La maqueta alarga con `len` = 2. Con `x = len − 1 = 1`:

- roce corto tras el golpe (`scr`) y chispas del golpe (`spk`, `sz.tail`): × 2;
- crash `tau` × 1,6 · gonk `tm` × 1,35 · golpe de chasis `tau` × 1,4 · panel del portazo `ptau` × 1,5;
- en el roce continuo, el apagado al soltar: τ 0,035 · (1 + 2,4) = **0,119 s**.

Las tablas de la sección 3 ya llevan estos valores aplicados. En C# se ponen **los valores efectivos** como constantes; no hace falta llevar `len`.

## 3. Golpes · medio y fuerte (etapa 1)

### 3.1 Búfer

Se calcula **entero al llegar el golpe** y luego se reproduce, como el aterrizaje:

- **Duración**: `max(1 s, cola del gonk más larga, spk + sz.tail + 0,45 s)`, con la cola del gonk = `0,45 · tm · 6 + 0,05 + dt`. Da **3,69 s** en la barrera y **2,97 s** entre naves.
- Los **últimos 60 ms** bajan a 0 en línea recta.
- **Sin basura**: búferes reservados al empezar, de **4 s** a la frecuencia de mezcla. Uno por nave para la barrera y otro para naves. Los filtros y voces, preparados de antemano.
- **Fuera del hilo de audio**, como el aterrizaje (inventario, punto 4). Un retraso de hasta **30 ms** desde el aviso es aceptable.

### 3.2 Barrera · B (pesado)

`F` = 0 en medio, 1 en fuerte. Todo empieza en `t` = 0 salvo lo indicado.

| Capa | Valores |
|---|---|
| Golpe de chasis (`thud`) | amp 2,1 · dos paso bajo 220 Hz · seno 60 Hz · τ **0,049 s** |
| Portazo (`door`) | amp 1 · `pf` 1 · panel 4,25 · `ptau` **0,045** · sin gemelo |
| Gonk (`gonk`) | f0 62 Hz · `tm` **1,35** · gn 185 · dt 0 |
| Crujido (`crunch`) | 6 / 9 granos · en 0–35 ms · 1200–3200 Hz · amp 0,7 |
| Crash (`crash`) | bandas 300 / 500 / 820 / 1150 / 1630 / 2300 Hz · Q 3 · ganancias 1 / 0,85 / 0,7 / 0,5 / 0,35 / 0,25 · drive 2,6 · paso bajo 4200 Hz · amp 0,35 / 0,75 · τ **0,08 / 0,144 s** |
| Roce corto (`scrapeB`) | desde 6 ms · dura **0,5 / 0,9 s** · paso alto 380 Hz · paso bajo 2600 Hz · `sc` 0,7 · vibración 2,3 |
| Granos de rascado (`grainsB`) | gr 60 · 600–2400 Hz |
| Chispas (`sizzle`) | desde 10 ms · duran **0,4 / 0,7 s** · cola **0,4 s** · amp 2 · el resto como el aterrizaje (dens 900, crack 1,5, fizz 0,45, pops 7, flick 45, 2600–7000 Hz) |

### 3.3 Naves · A (dos cascos)

| Capa | Valores |
|---|---|
| Golpe de chasis | amp 1,3 · paso bajo 300 Hz · seno 80 Hz · τ **0,0308 s** |
| Portazo | amp 0,9 · `pf` 1,2 · panel 4,25 · `ptau` **0,0375** · **gemelo** a 9 ms con `G` × 0,7 |
| Gonk ×2 | casco 1: f0 72 Hz · `tm` **1,08** · gn 150 · dt 0. Casco 2: f0 84,5 Hz · `tm` **1,08** · gn 120 · dt 5 ms |
| Crujido | 6 / 10 granos · en 0–30 ms · 1500–4000 Hz · amp 0,7 |
| Crash | bandas 430 / 710 / 1150 / 1620 / 2290 / 3240 Hz · Q 3,5 · ganancias 1 / 0,8 / 0,7 / 0,55 / 0,4 / 0,3 · drive 2 · paso bajo 5000 Hz · amp 0,15 / 0,5 · τ **0,048 / 0,08 s** |
| Roce corto | dura **0,16 / 0,3 s** · paso alto 600 Hz · paso bajo 3600 Hz · `sc` 0,7 · vibración 1,2 |
| Granos de rascado | gr 60 · 840–3360 Hz |
| Chispas (v1.1) | **siseo** (3.5) · duran **0,24 / 0,5 s** · cola **0,3 s** · amp 1,8. **No** se calcula `sizzle` |

El **medio** entre naves es el alcance y el **fuerte**, el golpe de lado o el alcance fuerte: **el mismo sonido**, según el nivel. Cuál de los dos es lo dice el aviso de `rivales-3-contacto`; el sonido no distingue.

### 3.4 Capas nuevas frente al aterrizaje

Las demás capas son las del aterrizaje con otros valores (y un desplazamiento `i0`). Las nuevas son:

- **`crash`**: ruido con `env(1,5 ms, τ)` por seis paso banda en paralelo (frecuencia × (1 ± 1,5 %) al azar, ganancia × `k^(i·0,25)`) → × `drive · (0,6 + 0,6k)` → `tanh` → paso bajo `lp · (0,55 + 0,45k)` (Q 0,5) → paso alto 150 Hz → × `amp · G`. Dura `τ · 8 + 0,05 s`.
- **`thud`**, **`door`** y **`gonk`** con parámetros: los mismos cálculos que en el aterrizaje, con amp, frecuencias, `τ`, `tm`, `gn` y `dt` de las tablas.
- **`scrapeB`** y **`grainsB`**: los de aterrizaje (`scrapeLayer`, `scrapeGrains`) con paso alto, paso bajo, `sc`, vibración, gr y banda de la tabla. Agarrones como en el aterrizaje: 45 por segundo, 0,35–1, τ 4 ms.

### 3.5 Siseo de chispas entre naves (v1.1)

Sustituye a `sizzle` **solo** en el golpe medio y fuerte entre naves. En la maqueta, `sparkSpray(out, fs, i0, d, G, k, o, 'siseo', R)`, con `i0` = 10 ms, `d` = 0,24 s (medio) o 0,5 s (fuerte), cola `o.tail` = 0,3 s y `o.amp` = 1,8.

- **Dura** `D = d + 0,3 s`.
- **Envolvente**: `min(1, t / 0,008) · (t < 0,3·d ? 1 : exp(−(t − 0,3·d) / (0,3·D)))`.
- **Parpadeo**: objetivo al azar **0,45–1**, nuevo cada `(1/30 s) · (0,5…1,5)`, seguido con τ **8 ms**.
- **Señal**: `0,15 · envolvente · parpadeo · ruido`.
- **Filtros**: dos paso alto **3000 Hz** (Q 0,7) y un paso bajo **9000 Hz** (Q 0,7).
- **Salida**: × `amp · G` (1,8 · `G`), sumado al búfer como antes.
- **Aleatorios**, por muestra y en este orden: si toca, el nuevo objetivo del parpadeo, y luego el ruido.
- **Sin chasquidos ni chispazos**: en este modo no hay ni micro-chasquidos ni pops.

### 3.6 Fuerte entre naves: F3 y F2 (v1.2)

En la maqueta, `HIT.ship[8]` (F3) y `HIT.ship[7]` (F2), con `genHit(…, 'fuerte', v, seed, 2)`. Los dos parten de la barrera B con dos cascos:

| | F3 · chapa hundida (persecución) | F2 · choque de coches (cabina) |
|---|---|---|
| Golpe de chasis | amp 2,1 · paso bajo 220 Hz · seno 60 Hz · τ 0,035 s | igual |
| Portazo | amp 1 · pf 1 · panel 4,25 · ptau 0,03 s · gemelo a 9 ms | igual |
| Gonks | 62 Hz (tm 1, gn 132) y 73 Hz a 6 ms (tm 1, gn 106) | igual |
| Crujido | 6 / 9 granos en 40 ms · 1000–2800 Hz · amp 0,7 | 8 / 12 granos en 60 ms · 900–2600 Hz · amp 0,75 |
| Crash | 300…2300 Hz · Q 3 · drive 2,6 · lp 3600 · amp 0,35 / 0,7 · τ 0,05 / 0,09 s · **banda que baja de 900 a 240 Hz en 0,18 s** (Q 5, × 3) | 260…2000 Hz · Q 3 · drive 2,8 · lp 3200 · amp 0,35 / 0,7 · τ 0,05 / 0,085 s |
| Crash de más (`crashX`) | uno a 30 ms (× 0,5 de amp, τ × 1,4) | dos: a 22 ms (× 0,7, τ × 1,3) y a 55 ms (× 0,5, τ × 1,6) |
| Roce corto | 0,45 s · hp 380 · lp 2600 · rum 2,3 · granos 60, 600–2400 Hz | 0,55 s · hp 350 · lp 2400 · rum 2,4 · granos 50, 500–2000 Hz |
| Chispas | siseo 0,25 s · amp 1,4 · cola 0,15 s | igual |

- Todo × 2 de duración, como el resto. Duran **3,70 s**.
- Los crash de más van justo después del crash principal y antes del roce, con sus propios aleatorios (por ese orden). La banda que baja actualiza su frecuencia cada 32 muestras sin vaciar el filtro.
- La vista es la de **tu cámara** al pedir el golpe: también para los rivales. Si cambia mientras suena, el golpe sigue como empezó.

## 4. Roce continuo (etapa 2)

### 4.1 La voz

Una **`ScrapeVoice` por nave**, creada al montar la carrera y **nunca destruida**. Se calcula **bloque a bloque en el hilo de audio**, como el motor: es barata (unos pocos biquads y un grupo fijo de **12 granos**).

- `start(params, seed)`: si la voz estaba callada, reinicia filtros y estado; pone los filtros del tipo de roce y lanza un **clic de entrada** (un grano: Q 4, 4 ms).
- `stop()`: apaga sin cortar.
- **Envolvente**: sube con τ **5 ms** y baja con τ **0,119 s** (2.3).
- Salida: `0,87 · tanh(1,3 · G · env · y) / tanh(1,3)`.
- Sin basura: los granos son un grupo fijo; si están todos ocupados, el nuevo no sale.

### 4.2 Tipos

| Valor | Barrera (`RT.wall[0]`) | Naves, de lado (`RT.side[0]`) | Naves, por detrás (`RT.rear`) |
|---|---|---|---|
| `G` | 0,42 | 0,32 | **0,85** |
| Rascado | paso alto 600 · paso bajo 3840 Hz · `sc` 0,85 | 600 · 3400 Hz · 0,7 | — (sin rascado) |
| Vibración grave | dos paso bajo 384 Hz × 1,5 | 384 Hz × 1,2 | dos paso bajo **240 Hz × 1,8** + cuerpo paso banda **150 Hz** (Q 1,2) × **1,5** |
| Agarrones | 45 /s · 0,35–1 · τ 4 ms | igual | **14 /s · 0,55–1** |
| Granos | 70 /s · 840–3360 Hz · amp 0,35 | 40 /s · 840–3000 Hz · 0,3 | **6 /s · 250–380 Hz · 0,45** |
| Chispas | dens 900 · fizz 0,45 · pops 10 /s · × 2,4 | 600 · 0,35 · 6 · × 1,6 | **ninguna** |
| Clic de entrada | 2400 Hz · 0,35 | 2000 Hz · 0,3 | 400 Hz · 0,3 |

Las chispas del roce son las de `sizzle` en continuo: micro-chasquidos al azar (tamaño `−ln(1 − u) · 0,27`, con rebote × −0,6 en la muestra siguiente), chispazos de 1–3 ms y siseo paso banda 5000 Hz que parpadea (0,3–1, 45 por segundo, τ 6 ms). Todo por dos paso alto 2600 Hz y un paso bajo 7000 Hz.

El **roce por detrás** es sordo y leve **en carácter**, pero se tiene que **oír bien**, también en cabina. Por eso su `G` es el más alto de los tres: al ser grave, se oye menos.

### 4.3 Cuándo suena

- Empieza con el primer aviso de roce de esa nave y sigue mientras lleguen.
- Si cambia el **tipo** (de lado ↔ por detrás, o de naves a barrera) con la voz sonando, se cambian los parámetros **sin** apagar ni lanzar otro clic.
- Si una nave roza la barrera y otra nave **a la vez**, manda la **barrera**.
- Un golpe medio o fuerte suena **encima** del roce, que sigue.

## 5. Sin metralleta (etapas 1 y 2)

La colisión puede mandar muchos avisos por un solo golpe real: una nave aplastada contra el muro, rebotes de un frame, dos naves encajadas o un roce que toca y suelta. **El sonido nunca puede sonar a metralleta.** Estas reglas son **solo de sonido**: no tocan la espera de 0,3 s, el daño ni los efectos.

1. **Un golpe por nave y tipo cada 0,6 s.** Tras sonar un golpe de barrera en una nave, los golpes de barrera de esa nave se ignoran durante **0,6 s** (`HitSoundCooldown`). Igual con los golpes entre naves. Barrera y naves llevan cada uno su propia ventana.
2. **Salvo si es más fuerte.** Si dentro de la ventana llega un **fuerte** y el que sonaba era un **medio**, suena el fuerte, el medio se corta con un fundido de **5 ms** y la ventana empieza de nuevo. Uno igual o más flojo no suena.
3. **Un sonido por pareja.** Un golpe entre dos naves suena **una vez**, no una por nave. Suena en la nave que embiste (o en la de menor identificador si es mutuo), y la ventana cuenta **para las dos**.
4. **El roce no se reinicia.** Los avisos repetidos de roce mantienen la voz, no la vuelven a arrancar. Si el contacto **parpadea**, la voz espera **0,15 s** (`ScrapeHold`) desde el último aviso antes de empezar a apagarse. Si vuelve el contacto en ese rato, sigue sin cortes y **sin clic de entrada**.
5. **Tope en la carrera**: como mucho **4 golpes** sonando a la vez entre todas las naves (`MaxHitVoices`). Si llega otro con el tope lleno: si es tuyo, sustituye al del rival más lejano (fundido de 5 ms); si es de un rival más cercano que el más lejano que suena, lo sustituye; si no, no suena.
6. **Aterrizaje aparte**: el aterrizaje no cuenta para la ventana ni para el tope. Un aterrizaje con golpe de barrera suenan los dos (como dice la `sonido-7`).
7. **Golpes que no cuentan** por la espera de 0,3 s (barrera por lado, naves por pareja): tampoco suenan, como en los efectos.

Con esto, el peor caso de una nave es **un golpe cada 0,6 s por tipo** (dos si se cuela uno más fuerte) y un roce continuo.

## 6. Mezcla

- **Tu nave**: los golpes como una voz de un golpe y el roce como una voz continua, antes de `tanh(m · master)`, por el filtro de cabina que ya hay. Sin buses nuevos. Como el aterrizaje.
- **Rivales** (etapa 3): igual que el aterrizaje del rival. Su mezclador, × **0,87**, su filtro de distancia, la cabina, la atenuación y el lado. **Sin Doppler.** A más de **400 m**, ni golpes ni roce. Si el roce sonaba al cruzar los 400 m, se apaga sin clic.
- **Volumen**: `CollisionVolume` (= 1) para los golpes y `ScrapeVolume` (= 1) para el roce, por fuera del generador. Si en el juego quedan fuertes o flojos, se tocan esos, no los valores de las tablas.

## 7. Cuándo no suena

- **Fantasma y naves de prueba (F6)**: nada.
- **Atravesables** (terminadas y recién recolocadas): no chocan entre naves, así que tampoco suenan entre naves. Contra la barrera, sí.
- **TIME TRIAL**: solo barrera.
- **Pausa**: no avanza nada. El roce se queda congelado y sigue al quitar la pausa si el contacto sigue.
- **Recolocación** de una nave: se cortan sin sonido su golpe y su roce, y su ventana vuelve a 0.
- **F10**, **RESTART** o salir: se corta todo sin sonido.
- **F9 con CONTACT desactivado**: sin contacto, sin sonido entre naves.

## 8. Arquitectura

- **`CollisionGenerator`** (puro, en `scripts/Audio/`, sin Godot): `Render(kind, level, seed, buffer)` → número de muestras. Las capas como métodos privados y los valores de 3.2 y 3.3 como constantes. Comparte con el aterrizaje lo que diga el inventario (punto 3) **sin cambiar el aterrizaje**.
- **`ScrapeVoice`** (pura): `Start(type, seed)`, `SetType(type)`, `Stop()`, `Mix(buffer)`. Un objeto por nave.
- **`CollisionSoundGate`** (pura): las reglas de la sección 5. Recibe los avisos con su tiempo y devuelve qué hacer: sonar, sustituir, ignorar, mantener o apagar el roce. Sin audio dentro, para probarla sola.
- **Escucha**: un solo sitio para los avisos de las 8 naves (inventario, punto 1), que pasa por el `CollisionSoundGate` y manda a la voz de cada nave.

## 9. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| `CollisionVolume` | 1 |
| `ScrapeVolume` | 1 |
| `HitSoundCooldown` (por nave y tipo) | 0,6 s |
| `ScrapeHold` | 0,15 s |
| `MaxHitVoices` | 4 |
| `G` / `k` medio | 0,5 / 0,6 |
| `G` / `k` fuerte | 0,72 / 0,8 |
| `G` roce barrera / de lado / por detrás | 0,42 / 0,32 / 0,85 |
| Rivales: factor | 0,87 |
| Corte de los rivales | 400 m |

## 10. Pruebas

### Unitarias mínimas

Golpes (etapa 1):
1. **Duración**: barrera 3,69 s; naves 2,97 s (fuerte, 3,70 s desde la 1.2) (± 1 bloque). Los últimos 60 ms bajan a 0 y la última muestra es 0.
2. **Capas**: en naves hay dos gonks (72 y 84,5 Hz, el segundo a 5 ms) y portazo gemelo a 9 ms. En la barrera, un gonk de 62 Hz y sin gemelo.
3. **Cuentas**: crujido barrera 6 / 9, naves 6 / 10 (medio / fuerte).
4. **Pico**: en 20 semillas, la barrera fuerte nunca pasa de 0,97 y la media, de 0,86. Naves fuerte, 0,93; media, 0,75. Desde la 1.2, naves fuerte: F2 0,96 y F3 0,98 (la maqueta da 0,955 y 0,977).
5. **Semilla**: misma semilla, mismo búfer; otra, distinto.
6. **Tiempo**: el más largo se calcula en menos de 25 ms en Release, y el sonido empieza menos de 30 ms después del aviso.
7. Sin NaN, dentro de −1…1.

Chispas de naves (etapa 1.1):
7b. En el golpe entre naves no se calcula `sizzle`; en el de barrera, sí (sin cambios muestra a muestra respecto a la etapa 1).
7c. Siseo solo, en 20 semillas: valor eficaz de los primeros 0,4 s ≈ **0,015** en medio y ≈ **0,029** en fuerte (± 25 %); pico por debajo de 0,2.
7d. El pico del golpe entre naves sigue igual que en la etapa 1 (medio ≤ 0,75, fuerte ≤ 0,93).

Fuerte entre naves (etapa 1.2):
7e. F3 y F2: los mismos valores muestra a muestra que la maqueta con la misma semilla. Medio y barrera, sin cambios.
7f. Con la vista en cabina suena F2; fuera, F3. Lo de los rivales, igual (tu vista).

Roce (etapa 2):
8. Roce de barrera durante 2 s: sin NaN, pico < 0,6. Por detrás: las chispas no se calculan, y su valor eficaz es **mayor** que el de barrera.
9. Al soltar (contando los 0,15 s de `ScrapeHold`), a los 0,8 s del último aviso está por debajo de −45 dB.
10. Cambiar de tipo con la voz sonando: sin salto (diferencia entre muestras seguidas < 0,1) y sin clic de entrada.
11. **Sin basura**: `Mix` no reserva memoria.

Sin metralleta (etapas 1 y 2):
12. 10 avisos de golpe medio de barrera de la misma nave en 1 s → **2** sonidos (en 0 y en 0,6 s o después).
13. Medio y, a los 0,2 s, fuerte → suenan los dos; el medio se corta. Fuerte y luego medio → solo el fuerte.
14. Golpe de barrera y golpe con otra nave a la vez → suenan los dos.
15. Golpe entre dos naves → **un** sonido, y la ventana cuenta para las dos.
16. Roce que parpadea (0,05 s sí, 0,05 s no, durante 2 s) → la voz arranca **una vez** y no se apaga.
17. 6 golpes a la vez de naves distintas → suenan 4. Si uno es tuyo, el tuyo está entre ellos.
18. Un golpe que no cuenta por la espera de 0,3 s no suena.

Generales:
19. **Sin cambios**: sin choques, la salida es la misma muestra a muestra que antes. El aterrizaje suena igual que antes.
20. Recolocar: en menos de 20 ms no queda nada de esa nave sonando.

### Manual (el usuario)

1. TIME TRIAL, persecución y cabina: rozar la barrera → roce áspero con chispas, que se apaga poco a poco al separarse.
2. Golpe medio y fuerte contra la barrera: pesado, con cola. El fuerte, con crash, sin pasarse de volumen.
3. Quedarse aplastado contra la barrera hasta la recolocación: **nada de metralleta**. Roce continuo y, como mucho, algún golpe suelto.
4. Comparar con la maqueta: que suene igual. Si suena distinto, **es un fallo de traducción**: revisar Q, ruido y orden antes de tocar volúmenes.
5. RACE: puerta con puerta con un rival → roce con chispas. Pegado detrás tocándole → **roce sordo que se oye bien**, en persecución y en cabina.
6. Alcanzar a un rival (medio) y que te embistan de lado (fuerte): dos cascos, con cola, y las chispas como un **siseo**, sin sonar a caja de caramelos (v1.1).
7. Salida con los 8 juntos: sin festival de golpes.
8. Golpes entre rivales cerca: se oyen con su distancia y su lado. Lejos (> 400 m), nada.

## 11. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Golpes** | Secciones 2, 3, la parte de golpes de 5 y 6, 7, 8 y 9, en tu nave | Pruebas 1–7, 12–15, 17–20 · Manual 2, 4, 6 · Commit `feat:` |
| **1.1 · Chispas de naves** (v1.1) | Sección 3.5 y la fila de chispas de 3.3. Nada más | Pruebas 7b–7d · Manual 4 y 6 · Commit `fix:` |
| **1.2 · Fuerte entre naves** (v1.2) | Sección 3.6 | Pruebas 1, 4, 7e y 7f · Manual 6 · Commit `feat:` |
| **2 · Roce** | Sección 4 y el punto 4 de 5, en tu nave | Pruebas 8–11, 16 · Manual 1, 3, 5, 7 · Commit `feat:` |
| **3 · Rivales** | Sección 6 para los rivales · versión | Manual 8 y repasar 7 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 12. Fuera de alcance

- Las variantes descartadas de la maqueta (barrera A y C para golpes, naves B, C y M1–M3, los roces B y C, y las chispas `'esmeril'` y `'fina'`).
- Cambiar las chispas del golpe contra la barrera o del roce continuo (siguen siendo las de soldadura).
- Cambiar el sonido con la velocidad de la nave o con el ángulo del choque (más allá del nivel).
- Carácter por nave o por material de barrera.
- Sonido del daño acumulado, piezas sueltas o restos.
- Cambios en el aterrizaje, los efectos visuales, la física o el daño.
- Vibración del mando.
- De «más ideas!»: el **soplido al pasar cerca de los muros** y los **túneles**.
