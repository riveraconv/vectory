# VECTORY — Spec: Sonido 5 · Rivales con sonido completo

Versión 1.0 · 2026-12-03 · Estado: **definido, listo para implementar**

Los rivales ganan lo que la `sonido-4` le dio a tu nave. Hasta ahora cada rival suena con el soplo de su nave, el empuje, el Doppler, la distancia y el soplido al pasar (`sonido-3`, 9). Con esta spec suma:

1. **Núcleo 2 antigravedad** de su nave: VECTOR K1, BLADE K2, HAMMER K3.
2. **Golpe al retomar el gas**, con su eco y su pop, y el **golpe largo del boost**.
3. **Firma** de su nave: VECTOR V2, BLADE B2, HAMMER H1. Con el **tsik** de BLADE y el **quejido** de HAMMER al frenar.

Todo pasa por el **Doppler** del rival (mueve el tono de todas las capas), su filtro de distancia, la cabina, la atenuación y el lado, como ahora. **No cambia nada de tu nave** ni lo que ya suena en los rivales.

Es **solo sonido**. Lo único que puede tocar la IA es la reacción en la salida (sección 7), y solo si hace falta.

Maqueta de referencia: **`designs/sonido-rivales.html`** («VECTORY · Rivales con sonido completo»). Es la maqueta de `sonido-4` con rivales encima. Funciones de referencia: `makeRival`, `rKick`, `rStopKick`, `stepRivals`, `audioRivals` y `rateOf`. Las escenas (`passMe`, `passIt`, `startGrid`, `curveEv`), el dibujo y el radar son **solo de la maqueta**. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa, salvo lo que esta spec marca como diferencia a propósito (5.4).

> **Ajustes de la maqueta.** Los valores de esta spec son los de serie. Si el usuario pega el JSON de **«Copiar ajustes»**, **mandan esos**. El bloque `rivales` (claves `rcore`, `rthr`, `rag2`, `rsig`, `rkick`, `revt`, `rpass`) da los volúmenes de las capas del rival, y `receta.rDop` da el Doppler. El resto de `receta` es la receta de tu nave: **los rivales la comparten**. No hay valores propios del rival para el núcleo 2, el golpe ni la firma.

Rama: **`feature/audio-rivals-full`** (nueva, desde la última integrada, con la `sonido-4` dentro). Versión: la siguiente **minor** (0.33.0 si se parte de 0.32.0), en el commit de la última etapa.

**Solo PC.** No hay versión de Android: no se mide ni se prueba en Android.

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Cómo es hoy `RivalEngineSynth`: qué voces lleva (núcleo `BlowCore`, empuje, soplido al pasar), cómo aplica `det` y `fac`, el filtro de distancia, la cabina y el corte a 400 m, y en qué orden mezcla.
2. Qué entradas recibe cada rival y de dónde salen: velocidad, **acelerar**, **freno**, **boost activo**. Si el freno o el boost no llegan al sintetizador del rival, se apunta qué expone la IA.
3. Si el `rate` del rival ya lleva el **bajón de vueltas al soltar** (`sonido-3`, el mismo de tu nave) o solo velocidad y gas.
4. Cómo conduce la IA: si **suelta el gas del todo** en las curvas, cuánto rato (el golpe solo salta si el gas suavizado baja del 5 %, y eso pide soltar unos **1,5 s**), si **frena** y si usa el **boost**. Si nunca suelta tanto, el golpe solo sonará en la salida y con el boost. Se apunta y se sigue.
5. Si en la salida los 7 rivales pisan **en el mismo frame** del verde o cada uno con su reacción.
6. Qué clases de la `sonido-4` se pueden **reutilizar tal cual** con otra nave y otras entradas: `AntiGravCore`/`AntiGravMath`, `KickVoice` (con su eco), `ShipSignature` (con tsik y quejido). Si alguna lee cosas de tu nave por dentro (Player, cámara, F7), se apunta qué hay que sacar a parámetros.
7. Coste de audio de hoy con los 8 en la salida, en PC: peor frame y frames lentos. Es la referencia para las etapas.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Bases

### 2.1 Reutilizar, no copiar

Los rivales usan **las mismas clases puras** que tu nave en la `sonido-4`: una instancia por rival, con la nave del rival. Si una clase depende de tu nave (por ejemplo, del freno del Player o del piloto F7), se le pasa por parámetro y se deja igual para tu nave. **Tu nave debe sonar igual muestra a muestra que antes** (prueba 12).

Todo lo de la `sonido-4`, 1.1 vale aquí: bloques de 128 muestras, sin Godot, sin basura por bloque, `SynthRandom` con **semilla propia por rival y por ruido**, Q en dB de la maqueta → Q lineal.

### 2.2 Velocidades

Los km/h son de **VECTOR** (punta 396). Para un rival BLADE o HAMMER se escalan con **su** punta: `k = top / 396` (`CoreMath.Scale`), como en tu nave.

### 2.3 Entradas y suavizados del rival

Por bloque, con las entradas del rival (inventario, punto 2), **iguales que las de tu nave**:

| Valor | Objetivo | τ subida / bajada |
|---|---|---|
| `S` (velocidad) | `v / top` | como el de tu nave |
| `g` (gas) | 1 con `gon`, 0 sin | 0,18 / 0,5 s |
| `b` (boost) | boost activo con `v` > 40 km/h | 0,15 / 0,6 s |
| `unl` (soltado) | 0 con `gon`, 1 sin | 0,25 / 0,08 s |
| `brS` (freno) | 1 con freno pisado y `S` > 0,02 | 0,12 / 0,25 s |

`gon` = acelerar o boost (sin suavizar). `Brake` = freno pisado (sin suavizar). `u = min(1, S)`. Si el sintetizador del rival ya suaviza alguno de estos, se usa ese y se dice.

### 2.4 Tono

`rr = rate · det · fac`, con `rate` el factor de tono de tu nave (`sonido-3`, 4.1, **con el bajón al soltar**) calculado con `v`, `g`, `b` y `unl` del rival. Si hoy el rival no lleva el bajón (inventario, punto 3), **se añade**. `det` y `fac` no cambian.

`rr` mueve **todas** las voces del rival: núcleo, núcleo 2, firma y golpe. El quejido de HAMMER no sigue al núcleo (como en tu nave), pero sí se multiplica por `fac`.

## 3. Núcleo 2 del rival (etapa 1)

Un `AntiGravCore` por rival, con la variante de su nave (`ShipCore`): VECTOR **K1**, BLADE **K2**, HAMMER **K3**. Las cuentas son **las de la `sonido-4`, 2.2 a 2.5**, con `v`, `gon`, `g`, `Brake` y `rr` del rival:

- `rate2 = rr · oct · (1 − drop · dd) · (1 − brD) · (1 − past)`. Ciclos, bajada al soltar, frenada, parada y «pasa de largo», iguales.
- Paso bajo, τ 0,06: `800 + bright · 2600 · g + 700 · u` Hz. **Sin** el término de cabina (la cabina del rival va en su salida, sección 6).
- Volumen, τ 0,06: `vol · 0,87 · 2,8 · (0,55 + 0,45 · min(1, v / (200·k))) · (bg + (1 − bg) · g) · fadeTop · in`. `vol` = capa `rag2` (100 %). **Sin** el × 0,9 de cabina.
- La **espera del golpe** (3.4 de la `sonido-4`) es la del golpe **de ese rival** (sección 4).

## 4. Golpe al retomar el gas del rival (etapa 2)

Un `KickVoice` por rival, con la voz del núcleo de su nave y con todo lo de la `sonido-3`, 7 y la `sonido-4`, 3: forma, más fuerte, subida de tono al final, eco agudo y pop.

### 4.1 Cuándo salta

Las mismas reglas que tu nave:

- al **pisar** con `g` < 0,05 o con `v` < 5 km/h (desde parado, una sola vez por pisada);
- al **encender el boost** con `v` > 60 km/h: golpe largo, duración y tono × 1,5;
- al **soltar** antes de `tp`: se corta sin pop.

### 4.2 Volumen

`_amp = 5 · KickVolume · 0,87 · capa rkick` (100 %). Mismo `KickVolume` que tu nave. Si en el juego queda fuerte o flojo, se toca la capa `rkick`, no `KickVolume`.

### 4.3 Pop

El *pujj* del pop suena en el mezclador del rival (con su distancia, cabina y lado), con su volumen × 0,87 × capa. **Sin bolas de fuego** en los rivales (fuera de alcance).

### 4.4 Tono y Doppler

En la maqueta, el golpe del rival toma `rr` (con `fac`) **al empezar** y no lo vuelve a mirar. **Diferencia a propósito:** en el juego, el golpe del rival multiplica su tono por `det · fac` **de cada bloque**, para que el Doppler se oiga también en el golpe mientras el rival pasa. El resto de la curva de tono del golpe (sube, `tp`, `KickEnd`) va igual que en tu nave.

### 4.5 Espera del núcleo 2

Igual que la `sonido-4`, 3.4, dentro del rival: al empezar su golpe, su núcleo 2 se aparta y entra al acabar.

## 5. Firma del rival (etapa 3)

Un `ShipSignature` por rival, con la firma de su nave: VECTOR **V2**, BLADE **B2**, HAMMER **H1**. Todo como en la `sonido-4`, 4:

- Nota `fs = f0 · rr` (con `det` y `fac`).
- Volumen, τ 0,08: `volF · 0,87 · 0,9 · (0,45 + 0,55 · min(1, v / (150·k))) · (1 − 0,5 + 0,5 · g) · nivel de la nave`. `volF` = capa `rsig`.
- La irregularidad de HAMMER H1 con su **propio** valor al azar por rival (semilla propia).

### 5.1 Tsik de BLADE

Salta en un rival BLADE **al soltar** el gas con `S` > 0,2 y **al empezar a frenar** con `S` > 0,1. Su amplitud es `a = capa revt · sigEvt · 0,87 · (0,5 + 0,5·u)`. Va al mezclador del rival. Sin `fac` (es un chasquido de tono fijo). El piloto F7 no le afecta.

### 5.2 Quejido de HAMMER

Continuo en un rival HAMMER, con su `brS`. Frecuencia `fq = f0 · 1,5 · (0,75 + 0,35·u) · fac`. Volumen, τ 0,08: `capa revt · sigEvt · 0,87 · 0,16 · brS · min(1, 2,5·u)`.

La capa `revt` gobierna el tsik y el quejido. La capa `rsig` gobierna solo la firma. Se pueden apagar por separado.

## 6. Mezcla y salida del rival

- Todo se suma en el mezclador del rival: núcleo + empuje + núcleo 2 + firma + golpe (con su eco y su pop) + tsik + quejido + soplido al pasar.
- Después, **como hoy**: filtro de distancia (`400 + 17 000 / (1 + d/25)` Hz) → cabina (paso bajo de 1300 Hz y × 0,7 siguiendo `cabS`) → salida. La atenuación y el lado los pone el `AudioStreamPlayer3D`, como ahora.
- Si hoy la salida del rival pasa por un `tanh`, se queda. Si con todo puesto satura más que antes (sobre todo en la salida, con 7 golpes a la vez), se dice y se ajusta de oído. No se toca `master` sin avisar.
- **Empuje**: no cambia (0,15 · `g`). Si hoy su filtro no sigue a `fac`, se queda así.

## 7. Salida en parrilla

En el verde los 7 rivales pisan desde parado, así que saltan **7 golpes** casi a la vez. En la maqueta cada rival pisa con una **reacción al azar de 0 a 0,3 s**, y así se oyen como una ola y no como un solo golpazo.

- Si la IA ya pisa con reacciones distintas (inventario, punto 5), no se toca nada.
- Si pisan todos en el mismo frame, cada rival espera un retardo al azar de **0 a 0,3 s** (parámetro `StartReaction`, en el bloque de los rivales) antes de pisar en el GO. Es el único cambio de IA de esta spec. **Se pregunta al usuario antes de hacerlo.**

## 8. Distancia, corte y rendimiento

- A más de **400 m**, el mezclador del rival entrega silencio sin calcular voces, **como hoy**. Los suavizados (2.3) y el estado del golpe sí avanzan, porque son baratos y así no hay saltos al volver. Un golpe que salte lejos no suena. Si estaba sonando al cruzar los 400 m, se corta sin pop.
- Con todo esto, cada rival lleva **más voces** (núcleo, núcleo 2, que en K2 son dos, golpe y firma). Se mide en PC con los 8 en la salida y en carrera (peor frame y frames lentos). Si empeora de forma clara, se avisa con lo medido **antes** de buscar arreglos.

## 9. Pausa, recolocación y fin

- **Pausa**: nada avanza, como el resto.
- **Recolocación de un rival**: como el `ResetDrive` de tu nave, en ese rival. `g`, `b`, `unl` y `brS` a 0, `dd` y `br` a 0, espera del golpe a 1. Se cortan sin sonido su golpe, su eco y su tsik. No salta el golpe al volver a pisar si la recolocación lo deja con el gas pisado.
- **Rival que termina**: sigue sonando con lo que haga (rueda sin gas), como ahora.
- **F10** (cambiar tu nave): no toca a los rivales. Las voces de cada rival se crean **una vez**, al montar la carrera, con la nave de ese rival.

## 10. Arquitectura

- `RivalEngineSynth` gana, por rival, un `AntiGravCore`, un `KickVoice` y un `ShipSignature`, creados con el `ShipCore` del rival (variantes K y firma de su nave).
- Las reglas de cuándo salta el golpe (4.1) son las mismas que las de tu nave. Si hoy están dentro del sintetizador de tu nave, se sacan a una pieza pura común (por ejemplo, `GasKick` con sus entradas) y la usan los dos.
- Sin nodos nuevos: los rivales siguen con su `AudioStreamPlayer3D` y su generador.
- Los volúmenes de las capas del rival y el Doppler, en el objeto de ajustes de sonido, bloque **«Rivales»** (sección 11).

## 11. Parámetros en el Inspector

Bloque **«Rivales»**. Si el usuario pega «Copiar ajustes», mandan esos (clave de la maqueta entre paréntesis).

| Parámetro | Valor |
|---|---|
| Núcleo (soplo) (`rivales.rcore`) | 100 % (× 0,87, como hoy) |
| Empuje (`rivales.rthr`) | 100 % (0,15 · `g`, como hoy) |
| Núcleo 2 (`rivales.rag2`) | 100 % |
| Firma (`rivales.rsig`) | 100 % |
| Golpe al retomar el gas (`rivales.rkick`) | 100 % |
| Tsik / quejido (`rivales.revt`) | 100 % |
| Soplido al pasar (`rivales.rpass`) | 100 % (como hoy) |
| Doppler (`receta.rDop`) | 100 % = el real. `fac = clamp(1 + (fac_real − 1) · rDop; 0,6; 1,6)` |
| Reacción en la salida (`StartReaction`, solo si hace falta, 7) | 0–0,3 s |

Si `rcore`, `rthr`, `rpass` y el Doppler ya existen con otro nombre, se reutilizan. Una capa a 0 % no se calcula.

El resto de valores (núcleo 2, golpe, firma) salen de la receta de tu nave (`EngineRecipe` y `GasBrakeSettings`), **los mismos**.

## 12. Pruebas

### Unitarias mínimas

1. **Variantes**: un rival VECTOR lleva K1 + V2, uno BLADE K2 + B2 y uno HAMMER K3 + H1.
2. **Tono**: con `fac` = 1,2, la nota del núcleo 2, la de la firma y la del golpe suben un 20 % respecto a `fac` = 1. El tsik no cambia.
3. **Núcleo 2**: con las mismas entradas, `ar0`, `dd`, parada y difuminado dan lo mismo que en tu nave (mismas pruebas de la `sonido-4`, con entradas de rival). Escalado con la punta del rival.
4. **Golpe**: salta al pisar desde parado, con `g` < 0,05 y al encender el boost a más de 60 km/h. No salta con `g` ≥ 0,05 y `v` ≥ 5. Una sola vez por pisada. Se corta al soltar antes de `tp`.
5. **Volumen del golpe**: el pico es 0,87 × el de tu nave con el mismo `KickVolume` y la capa al 100 %.
6. **Espera**: durante el golpe de un rival, su núcleo 2 vale ~0. El de los demás rivales y el tuyo no cambian.
7. **Tsik**: solo en rivales BLADE, al soltar con `S` > 0,2 y al empezar a frenar con `S` > 0,1.
8. **Quejido**: solo en rivales HAMMER y solo con freno.
9. **Corte**: a más de 400 m, silencio. Un golpe que salta lejos no suena y no deja nada sonando al volver.
10. **Recolocación**: tras recolocar un rival no queda ninguna voz suya sonando (golpe, eco, tsik).
11. **Sin basura**: `Mix` de un rival con todo puesto no reserva memoria.
12. **Sin cambios**: con las capas nuevas del rival a 0 %, su salida es la misma muestra a muestra que antes. **Tu nave**, igual que antes en todo caso.
13. Los rivales, de 0 a 496 km/h, con y sin gas, freno y boost: sin NaN, dentro de −1…1.

### Manual (el usuario)

1. RACE en `circuit_01`, en la parrilla: los rivales parados no tienen núcleo 2 (quitado) y suena su soplo.
2. Verde: los 7 golpes salen como una ola, sin saturar. El pop y el eco se oyen de cada uno.
3. Te adelanta uno: se reconoce qué nave es por su firma. El Doppler mueve todo el sonido del rival, también el golpe si pisa al pasarte.
4. Un rival frena delante: baja de vueltas su núcleo 2. Un BLADE hace tsik y un HAMMER, el quejido. Al salir de la curva, golpe si había soltado del todo.
5. Cabina: todo lo del rival más apagado, como antes.
6. Rendimiento en PC: peor frame y frames lentos parecidos a los de antes (inventario, punto 7).

## 13. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Núcleo 2** | Secciones 2, 3 y lo de 6, 8, 9 y 11 que le toca | Pruebas 1–3, 11–13 · Manual 1, 4 (núcleo 2) · Commit `feat:` |
| **2 · Golpe** | Sección 4 y 7 | Pruebas 4–6, 9, 10 · Manual 2, 3, 4 (golpe) · Commit `feat:` |
| **3 · Firma** | Sección 5 · versión | Pruebas 7, 8 · Manual 3–6 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md` (y la línea de arquitectura si entra una clase).

## 14. Fuera de alcance

- Petardeo, válvula de descarga, soplido al soltar, bolas de fuego, rugido, aire, boost, turbina y propulsor en los rivales.
- Cambios en tu nave.
- Estéreo propio (más allá del lado del `AudioStreamPlayer3D`) y el grupo AUDIO de SETTINGS.
- Android.
- Las ideas que quedan de «más ideas!»: **cola del boost** (la siguiente), aterrizaje, túneles y muros.
