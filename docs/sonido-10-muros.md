# VECTORY — Spec: Sonido 10 · Soplido de muros

Versión 1.0 · 2026-12-04 · Estado: **definido, listo para implementar**

Cuando una nave va **pegada a la barrera** y a buena velocidad, el aire que queda entre la nave y el muro suena: un **soplo de aire con un silbido fino** que sube con la velocidad (variante **B3 · Silbido de ala**). Sale **por el lado del muro** que tienes cerca. Es la última idea de «más ideas!».

- **Un solo sonido para todas las naves**: VECTOR, BLADE y HAMMER suenan igual. Solo se escalan las velocidades con la punta de cada nave (2.2).
- Para tu nave y para los rivales.
- Volumen: **10 % en persecución** y **20 % en cabina**.
- Dentro de un túnel pasa por el eco de la `sonido-9`, como todo lo de la nave.

Es **solo sonido**. No cambia la física, las barreras, los choques ni los efectos visuales. Los roces y golpes contra la barrera siguen siendo los de la `sonido-8` y suenan **además** de este soplido.

## Maqueta de referencia

**`designs/sonido-muros.html`** («VECTORY · Soplido de muros»), versión final.

- **`AIR`**: los valores del soplido (B3).
- **`WallAir`**: la voz. Es genérica: de ella solo se usan las **bandas** y el **silbido** (`bands` y `whistle`). Las ramas `body`, `comb`, `pulse` y `grit` eran de las variantes descartadas y **no** van al juego.
- **`WallAir.update(v, gap, side, fac, lvl)`**: todo el comportamiento.
- **`gapOf(x)`**: la distancia al muro en la maqueta. En el juego sale de la pista (inventario, punto 2).

El motor de la maqueta (`Core`), el dibujo, la física, el piloto automático y el túnel aproximado **no** son parte de esta spec. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Rama: **`feature/audio-walls`**, desde la última integrada (con la `sonido-9` dentro). Versión: la siguiente **minor**, en el commit de la última etapa.

**Solo PC.**

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Dónde está la **barrera** en cada circuito: si va siempre a los dos bordes de la pista (40 m de ancho) o hay tramos sin barrera, y si dentro de los túneles la barrera es la misma.
2. Cómo se sabe, por frame y para cada nave (la tuya y las 7 de los rivales), su **posición lateral** respecto al eje de la pista y el **medio ancho** de la pista en ese punto. Con eso se calcula `gap` (sección 3).
3. El **medio ancho de cada nave** (la mitad de su envergadura) que usa hoy la colisión con la barrera, por nave.
4. Dónde se suma todo lo de **tu nave** antes de los graves y del envío del túnel (`sonido-9`, inventario, punto 3), y si a partir de ahí la señal es **mono o estéreo**. El soplido necesita llegar en estéreo a la salida de tu nave (sección 5).
5. Lo mismo para cada **rival**: el punto de su mezclador donde se suma todo, antes del filtro de distancia.
6. Cómo se pasa hoy el **`cabS`** (cabina/persecución) a los mezcladores.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Bases del sonido

### 2.1 Cómo pasar la maqueta a C#

Igual que la `sonido-9`, 2.1:

- **Biquad**: fórmulas RBJ, **Q lineal tal cual**, paso banda con ganancia 1 en el pico. La frecuencia se limita a 0,45 · fs (y la maqueta además a 18 000 Hz).
- **Ruido**: `R() * 2 − 1`, uniforme −1…1, con `SynthRandom` y **semilla propia por nave**.
- `setTargetAtTime(x, t, τ)` → `SynthMath.Follow` por bloque con esa τ.
- **Sin basura**: nada reserva memoria en el hilo de audio.

### 2.2 Velocidades

Los km/h de esta spec son de **VECTOR** (punta 396). En BLADE y HAMMER se escalan con su punta: `k = top / 396` (`CoreMath.Scale`), igual que el resto del motor. `u = min(1, v / top)`.

Exceso de boost: `bo = clamp((v − top) / (100 · k), 0, 1)`. Vale 0 sin boost y 1 con el boost completo (+100 km/h).

## 3. Distancia al muro

Por nave y por frame:

- `gap` = medio ancho de la pista − |posición lateral| − medio ancho de la nave (inventario, puntos 2 y 3). Son los metros que quedan entre el costado de la nave y la barrera **más cercana**. Si sale negativo, vale 0.
- `side` = **−1** si el muro cercano es el **izquierdo** y **+1** si es el **derecho**, visto desde la nave (en el sentido de la marcha).
- Solo cuenta el muro más cercano: con 40 m de ancho, nunca hay dos a menos de 6 m.
- En un tramo **sin barrera** (si existe, inventario, punto 1), ese lado no cuenta.

## 4. La voz (`WallAir`)

### 4.1 Señal

Un ruido blanco `w` (2.1) alimenta **dos** paso banda en paralelo que se suman:

| Rama | Frecuencia (Hz) | Q | Ganancia |
|---|---|---|---|
| **Aire** | `(450 + 1250 · u) · kf` | 1 | 0,8 |
| **Silbido** | `(1400 + 1800 · u) · kf` | 14 | 1,4 (0,35 × 4) |

con `kf = (1 + 0,12 · bo) · fac`. `fac` = 1 en tu nave y el Doppler en los rivales (sección 6). Las dos frecuencias siguen a su objetivo con **τ 0,05 s**.

Es decir: parado, aire a 450 Hz y silbido a 1,4 kHz; en punta, 1,7 kHz y 3,2 kHz; con boost completo, un 12 % más arriba.

### 4.2 Volumen

- **Cercanía**: `p = smoothstep(6, 0,6, gap)`. Vale 0 a 6 m o más y 1 a 0,6 m o menos. Ojo: los extremos van **al revés** (`t = clamp((gap − 6) / (0,6 − 6), 0, 1)`, `t² · (3 − 2t)`).
- **Velocidad**: `spd = smoothstep(60·k, 330·k, v) + 0,15 · bo`.
- **Ganancia**: `vol · 0,9 · 2,5 · p · spd`, seguida con **τ 0,04 s**.
- `vol` = `WallVolumeChase` (**0,10**) en persecución y `WallVolumeCabin` (**0,20**) en cabina, mezclados con `cabS`: `vol = lerp(0,10, 0,20, cabS)`.

### 4.3 Lado (solo tu nave)

- `pan = clamp(side · (0,35 + 0,55 · p), −1, 1)`, seguido con **τ 0,05 s**. Cuanto más pegado, más se va al lado del muro.
- Reparto de potencia constante, como el `StereoPanner` de Web Audio con entrada mono: `x = (pan + 1) / 2`, `L = s · cos(x · π/2)`, `R = s · sin(x · π/2)`.

## 5. Dónde suena: tu nave

- La voz (mono, tras la ganancia de 4.2) entra en el **envío del túnel** de tu nave junto con lo demás, antes de los graves de la `sonido-9` (por eso en un túnel lleva su eco y sus graves).
- La misma señal, ya repartida en L y R (4.3), se suma a la **salida de tu nave** antes del filtro de cabina y del `tanh(m · master)`. En cabina suena apagada por ese filtro, como en la maqueta.
- Si la salida de tu nave es mono hasta ese punto (inventario, punto 4) y meter el estéreo pide cambiar cómo está montada, **se pregunta antes**.

## 6. Rivales (etapa 2)

Cada rival lleva su `WallAir`, con su `gap`, la punta de su nave (2.2) y su **`fac` del Doppler** (el mismo de `sonido-5`, que ya mueve el resto de su sonido).

- **Sin `pan` propio**: se suma mono en el mezclador del rival, **antes** de su filtro de distancia, la cabina y la atenuación. El lado lo pone su `AudioStreamPlayer3D`, como al resto de su sonido.
- Volumen: el mismo `vol` de 4.2 (según tu cámara) × capa **`rivales.rwall`** (100 %).
- Pasa por el envío del túnel del rival, como el resto de lo suyo (`sonido-9`, 4.3).
- A más de **400 m**, nada (como el resto del rival).

## 7. Cuándo no suena

- Por debajo de **60 km/h** (escalado) o a más de **6 m** del muro: ganancia 0. Con ganancia 0 en las 8 naves, la voz **no se calcula** (se dejan avanzar los suavizados).
- **Fantasma y naves de prueba (F6)**: nada.
- **Pausa**: no avanza.
- **Recolocación**: los suavizados siguen sin cortes; si la nave queda lejos del muro, el soplido se apaga solo.
- **F10**, **RESTART** o salir: ganancias y frecuencias a sus valores de reposo, sin sonido.
- **TIME TRIAL**: solo tu nave.

## 8. Arquitectura

- **`WallAirVoice`** (puro, en `scripts/Audio/`, sin Godot): `WallAirVoice(fs, seed)`, `Update(v, top, gap, cabS, fac, volume)`, `Mix(output)` mono, `Pan` para tu nave y `Reset()`. Valores de 4.1 y 4.2 como constantes.
- **`WallGap`** (puro): `gap` y `side` a partir de la posición lateral, el medio ancho de la pista y el de la nave (sección 3).
- La **escucha** que ya calcula `u` y los cruces del túnel para las 8 naves calcula también su `gap` y `side` y se los pasa a sus mezcladores.

## 9. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| `WallVolumeChase` | 0,10 |
| `WallVolumeCabin` | 0,20 |
| `WallRange` (empieza a sonar, m) | 6 |
| `WallFull` (a tope, m) | 0,6 |
| `WallMinSpeed` (km/h de VECTOR) | 60 |
| `WallFullSpeed` (km/h de VECTOR) | 330 |
| Rivales: soplido de muros (`rivales.rwall`) | 100 % |

Si en el juego queda fuerte o flojo, se tocan los dos volúmenes, no los valores de 4.1.

## 10. Pruebas del sonido

### Unitarias mínimas

1. **`WallGap`**: pista de medio ancho 20 y nave de medio ancho 1,2. Lateral 0 → `gap` 18,8. Lateral +18 → `gap` 0,8, `side` +1. Lateral −18,5 → `gap` 0,3, `side` −1. Lateral +19,5 → `gap` 0.
2. **Cercanía**: `p` = 0 con `gap` 6 y 10; 1 con `gap` 0,6 y 0; ~0,5 con `gap` 3,3.
3. **Velocidad**: `spd` = 0 a 60 km/h; 1 a 330 y a 396; 1,15 a 496 (VECTOR). En HAMMER y BLADE, los umbrales escalados con `k`.
4. **Frecuencias**: VECTOR a 396 km/h sin boost: aire 1700 Hz y silbido 3200 Hz. Con `fac` 1,2, un 20 % más.
5. **Lado**: `side` +1 y `p` 1 → `pan` 0,9; `L` < `R`. Con `side` −1, al revés.
6. **Volumen por cámara**: con todo a tope, la salida en cabina dobla a la de persecución antes del filtro de cabina.
7. Ruido con semilla: misma semilla, misma salida. Sin NaN y dentro de −1…1 de 0 a 496 km/h y de 0 a 6 m.
8. **Sin basura**: `Mix` no reserva memoria.
9. **Sin cambios**: con las dos ganancias a 0 (o lejos del muro), la salida de la nave es la misma muestra a muestra que antes.
10. `Reset()` deja la voz en silencio en el bloque siguiente.

### Manual (el usuario)

1. `circuit_01`, persecución: a fondo, acercarse poco a poco a la barrera derecha. El soplido entra a unos 6 m y crece hasta ir pegado, por la derecha. Lo mismo por la izquierda.
2. Cabina: lo mismo, más apagado pero algo más presente (20 %).
3. Por debajo de 60 km/h, nada. Con boost pegado al muro, un poco más agudo.
4. Rozar la barrera: el roce de la `sonido-8` y el soplido suenan juntos sin taparse.
5. `Circuit_Tunnel-Test`: pegado al muro dentro del túnel, el soplido con eco.
6. RACE: un rival pegado al muro te adelanta; su soplido con su Doppler, desde su lado.
7. Comparar con la maqueta. Si suena distinto, **es un fallo de traducción**: revisar Q, frecuencias y suavizados antes de tocar volúmenes.
8. Rendimiento: peor frame y frames lentos como antes.

## 11. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Tu nave** | Secciones 2–5, 7, 8 y 9 (sin rivales) | Pruebas 1–10 · Manual 1–5, 7, 8 · Commit `feat:` |
| **2 · Rivales** | Sección 6 | Manual 6 y repasar 8 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 12. Fuera de alcance

- Las otras 8 variantes de la maqueta (V1–V3, B1, B2, H1–H3) y un sonido distinto por nave.
- Pulsos por las juntas de la barrera y eco propio de pared (el eco del túnel es el de la `sonido-9`).
- Cambios en los choques y roces de la `sonido-8`.
- El grupo AUDIO de SETTINGS.
- La música.
