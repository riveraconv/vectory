# VECTORY — Spec: Sonido 4 · Núcleo 2 antigravedad, golpe de gas y firma de cada nave

Versión 1.0 · 2026-12-03 · Estado: **definido, listo para implementar**

Añade **dos capas nuevas** al motor de tu nave y **retoca el golpe al retomar el gas**. **No cambia nada más**: el núcleo «soplo», sus capas, el bamboleo, el difuminado en punta, soltar y frenar, la válvula, el petardeo y los rivales siguen exactamente como los dejó `sonido-3-motores-naves` (con lo que diga su apartado del historial).

1. **Núcleo 2 antigravedad**: un segundo núcleo, hecho con la misma voz del golpe de gas (el soplo de la nave una octava abajo), siempre puesto y **oscilando**. Pocos ciclos a baja velocidad, más a media, rápidos en alta, y se difumina en los últimos 40 km/h antes de la punta. Fuerte con el gas pisado; al soltar **baja de vueltas** poco a poco y queda en segundo plano. Al frenar baja más. Parado no suena.
2. **Golpe al retomar el gas**: **más fuerte**, sube un poco de tono al final, deja un **eco agudo**, y el núcleo 2 **espera** a que acabe y entra después (relevo sin corte).
3. **Firma de cada nave**: una capa sutil, distinta en textura y movimiento, que dice qué nave es. VECTOR **brillo de flujo** (V2), BLADE **campo** (B2) con un «tsik» digital, HAMMER **subgrave** (H1) con un quejido metálico al frenar.

Es **solo sonido** de tu nave. Los rivales no cambian (sección 9).

Maqueta de referencia: **`designs/sonido-nucleo2-firma.html`** («VECTORY · Firma de nave»). Es la maqueta de `sonido-3` con todo lo de esta spec encima, en Web Audio. Funciones de referencia: `agShape`, `initAG`, `agVoice`, `buildAG`, `agRate`, el bloque del núcleo 2 y el de la firma en `audio`, `kick`, `stopKick`, `initSig`, `sigVoice`, `tsik` y los disparos de `tsik` en `step`. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa. En la maqueta hay más variantes (K1-K3 a mano, V1/V3, B1/B3, H2/H3, ralentí en parado): **solo entran las elegidas**.

> **Ajustes de la maqueta.** Los valores de esta spec son los de serie de la maqueta. Si el usuario pega el JSON de **«Copiar ajustes»** (claves `receta.agXxx`, `receta.kickXxx`, `receta.sigXxx`, `capas.ag2`, `capas.sig`, `soltarFrenar.kv`), **mandan esos**. La tabla de la sección 10 dice qué clave va a qué campo.

Rama: **`feature/audio-core2-signature`** (nueva, desde la última integrada). Versión: la siguiente **minor** (0.32.0 si se parte de 0.31.1), en el commit de la última etapa.

---

## 1. Bases

### 1.1 Traducción de la maqueta a C#

Igual que en `sonido-3`, 3.1: todo va dentro del sintetizador puro (`EngineSynth`, bloques de 128 muestras), sin Godot, sin basura por bloque, con generadores `SynthRandom` con semilla propia para cada ruido nuevo.

- `setTargetAtTime(x, t, τ)` → `SynthMath.Follow` por bloque con esa τ.
- **Q de los filtros:** en Web Audio, la Q de `lowpass` y `highpass` va en **dB**; en `Biquad` es lineal: `10^(dB/20)`. 0,7 dB → **1,08**; 1,1 dB → **1,14**. La de `bandpass` ya es lineal y se copia tal cual.
- **PeriodicWave** de Web Audio normaliza el pico a 1: las ondas con armónicos se normalizan igual (como `BlowCore.ToneNorm`).
- Una «voz del núcleo» (`coreVoice` en la maqueta) es un **`BlowCore`** nuevo de la misma nave, con su propia semilla, tocado con `SetRate(rate, cents)`. Sin el bamboleo del núcleo.

### 1.2 Velocidades

Todos los km/h de esta spec son de **VECTOR** (punta 396). En BLADE y HAMMER se escalan por su punta con `k = top / 396` (`CoreMath.Scale`), igual que el resto del motor. `v` es la velocidad suavizada del sintetizador (`S · top`), `u = min(1, v/top)`.

### 1.3 Entradas nuevas

El sintetizador ya recibe gas, boost, cabina, velocidad y `BrakeStrength`. Le falta el **freno pisado** (booleano, sin suavizar): `EngineSynth.Brake`, que el Player pasa por `EngineSynthView.SetSource` junto con lo demás. `gon` = gas pisado o boost activo (`Accelerate || BoostActive`), sin suavizar.

---

## 2. Núcleo 2 antigravedad (etapa 1)

### 2.1 La voz

Por nave (sale de `ShipCore`, sección 8):

| Nave | Variante | Voz |
|---|---|---|
| VECTOR | **K1 · Golpe** | un `BlowCore` de la nave a `rate2` |
| BLADE | **K2 · Golpe doble** | K1 + otro `BlowCore` a `2 · rate2`, × 0,45 |
| HAMMER | **K3 · Golpe con cuerpo** | K1 + tono grave: dos osciladores de armónicos 1 · 0,3 · 0,1 (normalizados) a `f0 · rate2 · 0,5`, desafinados ±5 cents, × 0,18 cada uno, por un paso bajo de 600 Hz (Q 1,08) |

- `rate2 = rate · oct · (1 − drop · dd) · (1 − brD) · (1 − past)` (2.4 y 2.5), seguido con τ 0,09. `rate` es el factor de tono del núcleo de ahora (`EngineSynth.Rate`, ya con el bajón de vueltas). `oct = 0,5`.
- El **vaivén de tono** (`wow`, 2.2) se suma en cents a todas las partes (en `SetRate(…, cents)` y en el desafinado de los osciladores de K3).

Cadena: voz → **paso bajo** (Q 1,14) → **oscilación** (2.2) → **espera del golpe** (3.4) → ganancia (2.6) → mezcla.

Paso bajo, τ 0,06: `800 + bright · 2600 · g + 700 · u − (cabina ? 200 : 0)` Hz, con `bright = 0,6` y `g` el gas suavizado del sintetizador (`Throttle`).

### 2.2 La oscilación

Un ciclo de fase `φ` que avanza a `ar` ciclos/s (2.3), por muestra:

- forma: `s(φ) = ((1 + cos 2πφ) / 2)^p`, con **`p = 2`** (`agSharp`; con `p` entero, multiplicaciones, sin `Pow` por muestra);
- volumen: `am = 1 − depth + depth · s`, con **`depth = 0,9`**;
- tono: `wow = 25 · (s − media)` cents, con `media` = la media de `s` en un ciclo (con `p = 2`, **0,375**). Por bloque basta.

`ar` sigue a su objetivo con τ 0,25; `depth` y la amplitud del vaivén, con τ 0,1.

### 2.3 Ciclos por segundo

`from = top − 40·k` (donde empieza el difuminado). Con `smooth` = smoothstep limitado a 0–1:

- `v ≤ 200·k`: `ar0 = 2,0 + (6,5 − 2,0) · smooth(v / (200·k))`
- `v > 200·k`: `ar0 = 6,5 + (17,0 − 6,5) · smooth((v − 200·k) / max(1, from − 200·k))`
- `ar = ar0 · (1 − 0,45 · dd) · (1 − brD) · (1 − 0,6 · past)`

### 2.4 Soltar el gas: bajada de vueltas

`dd` va de 0 a 1 cuando se suelta y vuelve a 0 al pisar:

- objetivo 1 sin `gon`, 0 con `gon`; τ **0,48 s** al subir (`agDropTime` 1,2 s / 2,5) y **0,12 s** al bajar.
- Baja el tono un **25 %** (`drop`) y los ciclos un **45 %** (`dropRate`) a la vez: se oye bajar de vueltas, de más a menos, en algo más de 1 s.

### 2.5 Frenar y parar

- **Frenar**: `br` sigue a 1 con el freno pisado y `v > 1` km/h (τ 0,35), si no a 0 (τ 0,6). `brD = 0,25 · br`: tono y ciclos un 25 % más abajo mientras se frena.
- **Parado, quitado**: `inT = smooth(v / (40·k))`; `in` lo sigue con τ 0,15 al subir y **0,333 s** al bajar (`agStop` 1 s / 3). Así, al llegar a 0 **no se corta en seco**: se apaga en ~1 s.
- **Pasa de largo**: `past = 0,25 · (1 − in)`: mientras se apaga, sigue bajando de tono (y los ciclos, × 0,6 de eso).

### 2.6 Volumen

Objetivo, τ 0,06:

```
vol2 · 2,8 · (0,55 + 0,45 · min(1, v / (200·k))) · (bg + (1 − bg) · g) · fadeTop · in · (cabina ? 0,9 : 1)
```

- `vol2`: volumen de la capa (100 %).
- `bg = min(1, 0,15 + 0,20)`: sin gas queda al **35 %** (`agBg` 15 % + `agLiftVol` 20 %).
- `fadeTop = 1 − smooth((v − from) / (40·k))`: se difumina del todo de 356 a 396 km/h. **Con el boost, por encima de la punta, sigue apagado** (no lo quita el boost, al revés que `CoreMath.TopFade`).

Medido en la maqueta: con gas, al nivel del soplo o un poco por encima; al soltar, también al nivel del soplo (unos 9 dB más que la primera versión), y baja de vueltas.

### 2.7 Lo que no toca

No cambia el núcleo, su bamboleo, su difuminado ni ninguna capa. El núcleo 2 no pasa por `HighFade` ni por el filtro del núcleo.

---

## 3. Golpe al retomar el gas (etapa 2)

Todo lo de `sonido-3`, 7 sigue igual (cuándo salta, `GasKick`, corte, pop y bolas de fuego) salvo esto, en `KickVoice`:

### 3.1 Más fuerte

- `_amp = 5 · KickVolume` (antes `3 · KickVolume`): × 5/3, unos +4,4 dB.
- Arranca al **40 %** del pico (antes 25 %): `g = amp · (0,4 + 0,6 · t / tp)` hasta `tp`.

> **Ojo:** en el juego `KickVolume` ya vale 3 (decisión del usuario), y en la maqueta el golpe va con `kv` = 1. El cambio de esta spec es **relativo** (× 5/3 y el 40 %). Si en el juego queda demasiado fuerte, se baja `KickVolume`, no la constante.

### 3.2 Un poco de tono al final

Desde `tp`, el tono va hacia `rate · (1 + 0,2)` (antes hacia `rate`), con la misma τ `0,7 · fade`. `rate` es el que se le pasa en `Start` (como ahora). Parámetro `KickEnd` = 0,2.

### 3.3 Eco agudo

Solo la parte final del golpe entra en un eco corto:

- envío: 0 hasta `tp`; rampa lineal hasta `0,9 · KickEcho` (**0,45**) en `tp + 0,4 · fade`;
- envío → paso alto 1800 Hz (Q 1,08) → línea de retardo de **0,13 s** con realimentación **0,42** (sin filtro dentro del bucle) → salida;
- entra la señal del golpe **ya con su volumen** (la de `Sample`) y sale solo la parte mojada, sumada al golpe;
- la línea es un **búfer fijo** (0,5 s a la frecuencia de mezcla, creado una vez), que se vacía en `Stop` y al empezar un golpe nuevo. Tras el fin del golpe el eco se apaga solo: `Active` no debe cortar la cola del eco antes de que caiga por debajo de ~−80 dB (o, más simple, mantenerlo vivo `endT + 1,5 s`).
- Al cortar el golpe (`Cut`), el envío se cierra con el golpe; lo que ya esté en el eco se apaga solo.

### 3.4 El núcleo 2 espera

Mientras suena el golpe, el núcleo 2 se aparta y **entra cuando el golpe se apaga** (relevo sin corte):

- al empezar un golpe: la «espera» va a `1 − KickDuck` (**0**) con τ 0,03;
- desde `tp + 0,5 · fade`: vuelve a 1 con τ `0,8 · fade`;
- si se corta el golpe: vuelve a 1 con τ 0,08.

Con el boost, `fade` y `tp` son los del golpe largo (× 1,5), como ahora. La espera la calcula el sintetizador a partir del estado de `KickVoice` (hace falta exponer `Fade` y si se ha cortado).

---

## 4. Firma de cada nave (etapa 3)

Una capa sutil por nave, encima de todo, que sigue la nota del núcleo: `fs = f0 · rate` (f0 de la nave). Se distingue por la textura y el movimiento, no por la nota.

### 4.1 VECTOR · V2 Brillo de flujo

- ruido blanco (0,5 · uniforme) → banda a `fs · 4 · (1 + 0,15·u)`, **Q 22** → × 2,4;
- más un seno a `fs · 2 · (1 + 0,1·u)` con vibrato de 3 Hz, ±5 cents, × 0,07;
- frecuencias seguidas con τ 0,1; nivel de la firma **× 1,12**.

### 4.2 BLADE · B2 Campo

- modulación en anillo: seno portador a `fs · 2,5` (τ 0,08) multiplicado por un seno de `70 + 50·u` Hz (τ 0,2);
- × temblor `1 − 0,3 + 0,3 · sen(2π · 12 Hz · t)`, × 0,2; nivel **× 0,6**.
- **Tsik** (4.5).

### 4.3 HAMMER · H1 Subgrave

- onda de armónicos 1 · 0,5 · 0,2 (normalizada) a `fs / 2` (τ 0,1) → saturación `tanh(2,5·x) / tanh(2,5)` → paso bajo 600 Hz (Q 1,08) → × 0,32;
- × irregularidad `1 + 0,35 · rnd`: `rnd` es un valor al azar en −1…1 que cambia de objetivo cada 0,4–1,2 s (al azar) y lo sigue con τ 0,35;
- nivel **× 0,3**.
- **Quejido al frenar** (4.6).

### 4.4 Volumen de la firma

Objetivo, τ 0,08: `volF · 0,9 · (0,45 + 0,55 · min(1, v / (150·k))) · (1 − 0,5 + 0,5 · g) · nivel de la nave`. Suena en toda la curva (también en punta y con el boost) y sube con el gas (`sigGas` 50 %). Medido: unos 8 dB por debajo del soplo; la de HAMMER, al ser grave, algo más arriba.

### 4.5 Tsik de BLADE

Salta (solo BLADE, con la firma encendida):

- al **soltar el gas** con `S > 0,2`, y
- al **empezar a frenar** (flanco del freno) con `S > 0,1`.

Con `a = volF · 1,0 · (0,5 + 0,5·u)` (`sigEvt` 100 %):

- chasquido: ruido blanco → paso alto 4500 Hz (Q 1,08); de 0 a `0,22·a` en 3 ms y, desde 5 ms, hacia 0 con τ 0,018 s;
- pitido: seno de 3400 a 1500 Hz en exponencial en 0,07 s; de 0 a `0,09·a` en 4 ms y, desde 20 ms, hacia 0 con τ 0,025 s;
- se quita a los 0,3 s. Una voz; si salta otro, empieza de nuevo.
- Con el piloto de depuración (F7, `quietLift`) no suena al soltar, como la válvula.

### 4.6 Quejido de HAMMER al frenar

Continuo (solo HAMMER, con la firma encendida):

- onda de armónicos 1 · 0,4 · 0,25 · 0,1 (normalizada) a `fq = f0 · 1,5 · (0,75 + 0,35·u)` (τ 0,2; **no** sigue el tono del núcleo), con vibrato de 3,2 Hz y ±14 cents;
- → banda a `fq`, Q 4 → `tanh(2·x) / tanh(2)` → paso bajo 1400 Hz (Q 1,08);
- volumen, τ 0,08: `volF · 1,0 · 0,16 · BrakeStrength · min(1, 2,5·u)`.

---

## 5. Mezcla

Las dos capas nuevas y el eco van en la misma suma que el resto, antes de `tanh(m · master)`. Sin buses nuevos. Si con todo puesto la salida satura más que antes, se dice y se ajusta de oído (como `sonido-3`, 8); no se toca `master` sin avisar.

## 6. Recolocación

En `ResetDrive`: `dd`, `br` y la espera del golpe a su reposo (0, 0 y 1); `in` se queda como esté (va con la velocidad); se vacía el eco y se corta el tsik.

## 7. Pausa y cambio de nave

- Pausa: como el resto, no avanza.
- F10 (otra nave): `SetCore` rehace también las voces del núcleo 2 y la firma de la nueva nave (una vez, no por bloque).

## 8. Arquitectura

- `ShipCore` (`CoreCatalog`) gana lo propio de cada nave: la variante del núcleo 2 (`K1`, `K2`, `K3`) y la de la firma (`V2`, `B2`, `H1`), como enums o datos. VECTOR K1 + V2, BLADE K2 + B2, HAMMER K3 + H1.
- `EngineLayer`: `AntiGrav = 7`, `Signature = 8`, `Count = 9`. `EngineRecipe.Layers` y `Volumes` crecen a 9 (las dos nuevas encendidas al 100 %).
- Clases puras nuevas en `scripts/Audio/` (nombres orientativos): `AntiGravCore` (voz, oscilación, bajada, frenada y parada, volumen y espera del golpe) con sus cuentas en un `AntiGravMath` estático, y `ShipSignature` (las tres firmas, tsik y quejido). El eco va en `KickVoice`.
- Los parámetros de ajuste del núcleo 2 y de la firma, en `EngineRecipe` (Inspector, bloque «Sintetizador», subgrupos «Núcleo 2» y «Firma»); los del golpe (`KickEnd`, `KickEcho`, `KickDuck`), en `GasBrakeSettings`.
- `EngineSynthView.SetSource` gana el freno (1.3); el Player se lo pasa.

## 9. Rivales

**No cambian.** Ni núcleo 2 ni firma (`RivalEngineSynth` sigue igual). Si más adelante el usuario quiere que cada rival lleve su firma para reconocerlo al adelantar, será otra spec.

## 10. Parámetros en el Inspector

Si el usuario pega «Copiar ajustes», mandan esos (clave de la maqueta entre paréntesis).

**Capas**: Núcleo 2 (`capas.ag2`) **100 %**; Firma (`capas.sig`) **100 %**.

**Núcleo 2**

| Parámetro | Valor |
|---|---|
| Parado: entra con la velocidad hasta (`agIn`) | 40 km/h |
| Al frenar: bajada de vueltas extra (`agBrake`) | 25 % |
| Al parar: se apaga en (`agStop`, ×0,1 s) | 1 s |
| Al parar: sigue bajando de tono (`agPast`) | 25 % |
| Sin gas: en segundo plano (`agBg`) | 15 % |
| Sin gas: volumen extra (`agLiftVol`) | 20 % |
| Sin gas: bajada de vueltas, tono (`agDrop`) | 25 % |
| Sin gas: frenada de los ciclos (`agDropRate`) | 45 % |
| Sin gas: tiempo de la bajada (`agDropTime`, ×0,1 s) | 1,2 s |
| Ciclos a 0 km/h (`agLow`, ×0,1 Hz) | 2,0 |
| Ciclos a 200 km/h (`agMid`, ×0,1 Hz) | 6,5 |
| Ciclos en alta (`agHigh`, ×0,1 Hz) | 17,0 |
| Se difumina en los últimos (`agFade`) | 40 km/h |
| Profundidad (`agDepth`) | 90 % |
| Forma (`agSharp`) | 2 |
| Vaivén de tono (`agWow`) | 25 cents |
| Brillo con gas (`agBright`) | 60 % |
| Nota respecto al núcleo (`agOct`) | 50 % |

**Golpe**

| Parámetro | Valor |
|---|---|
| Volumen (`soltarFrenar.kv`) | sin cambio (`KickVolume` 3 en el juego) |
| Subida de tono al final (`kickEnd`) | 20 % |
| Eco agudo al final (`kickEcho`) | 50 |
| Núcleo 2 espera a que acabe el golpe (`kickDuck`) | 100 % |

**Firma**

| Parámetro | Valor |
|---|---|
| Sube con el gas (`sigGas`) | 50 % |
| Movimiento (`sigMot`) | 100 % (× vibrato, temblor e irregularidad) |
| Tsik / quejido (`sigEvt`) | 100 % |

## 11. Pruebas

### Unitarias mínimas

- **Ciclos**: `ar0` vale 2,0 a 0 km/h, 6,5 a 200 y 17,0 en `from`; crece siempre; en BLADE y HAMMER, con los umbrales escalados.
- **Difuminado**: el volumen del núcleo 2 es el entero antes de `from`, 0 en la punta y 0 por encima (boost).
- **Soltar**: tras soltar, `dd` pasa de 0,5 hacia los 0,33 s y de 0,9 hacia 1,1 s; al pisar vuelve a 0 en menos de 0,4 s; el tono y los ciclos bajan lo que dicen 2.3 y 2.4.
- **Parado**: con `v` que cae de golpe a 0, el volumen no cae a 0 en un bloque: sigue por encima del 30 % a los 0,3 s y por debajo del 5 % a 1,1 s.
- **Frenar**: con freno, tono y ciclos un 25 % más abajo en estado estable.
- **Golpe**: el pico es 5/3 del de antes con el mismo `KickVolume`; al empezar vale el 40 % del pico; tras `tp` el tono tiende a `rate · 1,2`; el eco no suena antes de `tp` y sí después; la espera del núcleo 2 vale 0 durante el golpe y vuelve a ~1 tras `tp + 3·fade`; con `Cut`, vuelve a 1.
- **Firma**: cada nave usa su variante; el tsik salta al soltar y al empezar a frenar solo en BLADE y no por debajo de los umbrales; el quejido solo con freno en HAMMER.
- **Sin basura**: `Mix` con las capas nuevas no reserva memoria (como las pruebas de `sonido-3`).
- **Sin cambios**: con las dos capas nuevas apagadas, el eco a 0, `KickEnd` 0 y el golpe en ×3/25 %, la salida es la misma muestra a muestra que antes.

### Manual (el usuario)

- Las tres naves en `circuit_01`, en cabina y persecución: el núcleo 2 sube de ciclos con la velocidad, se difumina antes de la punta, baja de vueltas al soltar y al frenar, y al parar se va suave.
- Salida de curvas: el golpe se oye claro; el núcleo 2 no lo tapa y entra cuando acaba, con el eco agudo de puente.
- Se reconoce qué nave llevas por la firma; el tsik de BLADE y el quejido de HAMMER no molestan.
- Rendimiento: peor frame y frames lentos como antes (sin picos al cambiar de nave con F10 ni al saltar el golpe).

## 12. Etapas

1. **Núcleo 2** (sección 2, con la entrada del freno). Validación del usuario → commit.
2. **Golpe** (sección 3, con la espera del núcleo 2). Validación → commit.
3. **Firma** (sección 4). Validación → commit con la subida de versión.

Al cerrar cada una, su apartado corto en `docs/historial.md` (y la línea de arquitectura si entra una clase).

## 13. Fuera de alcance

- Rivales (sección 9), estéreo, grupo AUDIO de SETTINGS.
- Las demás variantes de la maqueta y el modo «ralentí» en parado.
- Las ideas de «más ideas!» que quedan (cola del boost, aterrizaje, túneles, muros).
