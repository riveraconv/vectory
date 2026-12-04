# VECTORY — Spec: Sonido 7 · Aterrizaje

Versión 3.0 · 2026-12-04 · Estado: **definido, listo para implementar**

> **Cambio respecto a la 2.0:** el aterrizaje deja de tener su propio generador de siete capas. Ahora suena como el **golpe medio entre naves** de la `sonido-8`: A · dos cascos, con las chispas de **siseo** (1.1) y la duración ×2. Cambian el volumen `G` y el brillo `k` según la caída, y el **suave** va sin roce ni chispas. **El disparo, los niveles, los umbrales, una voz por nave, los rivales y los cortes siguen igual** que en la 2.0. Se quita el generador de la 2.0 (`LandingGenerator` y sus capas propias).

Al aterrizar tras una cresta suena un golpe de casco: golpe de chasis, portazo doble, dos gonks algo desafinados, crujido, un crash pequeño, un roce corto y un siseo de chispas.

- **Un solo sonido para todas las naves.**
- Tres niveles, los de la sacudida de `pista-3d` y de `efectos-3-aterrizaje`:

| Velocidad de caída | Nivel | `G` | `k` | Qué suena |
|---|---|---|---|---|
| Menos de 3 m/s | Suave | 0,28 | 0,45 | golpe, portazo, gonks, crujido y crash, **sin** roce ni chispas |
| De 3 a 8 m/s | **Medio** | 0,46 | 0,6 | todo, con el roce corto y el siseo |
| 8 m/s o más | **Fuerte** | 0,65 | 0,75 | todo, más fuerte y más brillante |

- La **forma** del golpe es siempre la del **medio** de la `sonido-8` (`F` = 0): 6 granos de crujido, crash con amp 0,15 y τ 0,048 s, roce corto de 0,16 s y siseo de 0,24 s con 0,3 s de cola. Solo cambian `G` y `k`. El fuerte del aterrizaje **no** usa los valores del fuerte entre naves.
- Para tu nave y para los rivales.

Es **solo sonido**. No cambia el aterrizaje, la sacudida, la compresión ni los efectos visuales de `efectos-3`.

## Maqueta de referencia

**`designs/sonido-choques.html`** («VECTORY · Choques», versión final 1.2 + aterrizaje v3). Grupo **ATERRIZAJE**, teclas 1, 2 y 3.

En la maqueta, **`genLandingV3(fs, lvl, seed)`** llama a **`genHit(fs, 'ship', 'land_' + lvl, v, seed, 2)`**:

- con `G` y `k` de `HV.land_suave`, `HV.land_medio` y `HV.land_fuerte`;
- con `v` = 0 (`HIT.ship[0]`, A · dos cascos) en medio y fuerte;
- con `v` = 9 (`HIT.ship[9]`) en suave: A con roce corto, siseo y cola a 0.

La maqueta del aterrizaje de la 2.0 (`designs/sonido-aterrizaje.html`) **ya no es referencia**. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Rama: **`feature/audio-collisions`**, la de la `sonido-8`. Se hace **después** de las etapas 1.1 y 1.2 de la `sonido-8`, porque necesita su generador con el siseo. Commit `feat:`, sin subir versión (la sube la última etapa de la `sonido-8`).

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Qué queda del aterrizaje de la 2.0: la voz, el disparo, los niveles, los rivales, los parámetros y el `LandingGenerator`. Lo que **se queda** (secciones 3 y 4) y lo que **se quita** (el generador y sus capas).
2. Cómo se le pueden pasar `G` y `k` al `CollisionGenerator` de la `sonido-8` para el golpe medio entre naves, sin cambiar cómo suenan los choques. Por ejemplo, un `Render(kind, level, seed, buffer, G, k)` o un nivel nuevo. Si hay que tocar su firma, se avisa.
3. Si el búfer del aterrizaje (2 s por nave en la 2.0) da para el nuevo, que dura **2,97 s**.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. El sonido

### 2.1 Generador

El **`CollisionGenerator`** de la `sonido-8` con:

- `kind` = naves, forma del **medio** (3.3 de la `sonido-8`) con las chispas de **siseo** (3.5);
- `G` y `k` del nivel de aterrizaje (tabla de arriba);
- en **suave**, roce corto, granos de rascado y siseo **no se calculan**.

Todo lo demás, igual que el golpe medio entre naves: capas, orden de aleatorios, recorte de salida, × 0,87, fundido de 60 ms y duración ×2 ya aplicada. **Una semilla nueva en cada aterrizaje.**

### 2.2 Búfer

- **Duración**: **2,97 s** en los tres niveles (la cola de los gonks).
- **Sin basura**: un búfer por nave **reservado al empezar**, de **3 s** como mínimo, a la frecuencia de mezcla. Si el de la 2.0 era de 2 s, se agranda.
- **Fuera del hilo de audio**, como en la 2.0. Un retraso de hasta **30 ms** desde el aterrizaje es aceptable.

### 2.3 Mezcla

Igual que en la 2.0: una voz de un golpe por nave, antes de `tanh(m · master)`, por el filtro de cabina que ya hay. Sin buses nuevos. Si en el juego queda fuerte o flojo, se toca **`LandingVolume`**, no `G` ni `k`.

El aterrizaje **no** cuenta para la ventana anti-metralleta ni para el tope de golpes de la `sonido-8` (5.6). Un aterrizaje con un choque a la vez: suenan los dos.

## 3. Cuándo suena

Igual que en la 2.0:

- Con cada **aviso de aterrizaje** de `pista-3d`, con su velocidad de caída y el nivel de la tabla (umbrales 3 y 8 m/s).
- **Mínimo** `LandingMinSpeed` = 1 m/s, si se puso.
- **Una voz por nave**: si aterriza otra vez con el sonido anterior aún sonando, el viejo se corta (fundido de 5 ms) y empieza el nuevo.
- **Fantasma**: nada. **Pausa**: no avanza.
- **Recolocación**, **F10**, **RESTART** o salir: se corta sin sonido.

## 4. Rivales

Igual que en la 2.0: el mismo sonido, con **su propia semilla**, en su mezclador, × **0,87**, por su filtro de distancia, la cabina, la atenuación y el lado; **sin Doppler**; a más de 400 m, no suena. Solo hay que comprobar que usan la voz nueva.

## 5. Arquitectura

- La voz del aterrizaje deja de tener generador propio: llama al **`CollisionGenerator`** con `G`, `k` y «sin roce» en suave (inventario, punto 2).
- Se **quita** el `LandingGenerator` de la 2.0 y sus capas, si nada más los usa. Si la `sonido-8` reutilizó piezas suyas (`grain`, `plateColor`, el biquad), esas se quedan donde estén.

## 6. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| `LandingVolume` | 1 |
| `LandingMinSpeed` | 1 m/s (si se puso) |
| Umbrales suave → medio → fuerte | 3 / 8 m/s (los de `pista-3d`) |
| `G` suave / medio / fuerte | 0,28 / 0,46 / 0,65 |
| `k` suave / medio / fuerte | 0,45 / 0,6 / 0,75 |
| Rivales: factor | 0,87 |

## 7. Pruebas

### Unitarias mínimas

1. **Niveles**: 2,9 m/s → suave, 3 → medio, 7,9 → medio, 8 → fuerte.
2. **Duración**: 2,97 s en los tres niveles (± 1 bloque). Los últimos 60 ms bajan a 0 y la última muestra es 0.
3. **Reutilización**: con `G` = 0,5 y `k` = 0,6 (los del medio de la `sonido-8`), el búfer del aterrizaje es **el mismo muestra a muestra** que el del golpe medio entre naves con la misma semilla.
4. **Suave**: no se calculan roce corto, granos de rascado ni siseo. En medio y fuerte, sí.
5. **Pico**: en 20 semillas, suave ≤ 0,45, medio ≤ 0,66 y fuerte ≤ 0,82.
6. **Semilla**: misma semilla, mismo búfer; otra, distinto.
7. **Sin basura**: aterrizar no reserva memoria.
8. **Tiempo**: el sonido empieza menos de 30 ms después del aterrizaje.
9. **Corte**: al recolocar, la voz se calla en menos de 20 ms y no vuelve.
10. **Choques sin cambios**: los golpes de la `sonido-8` suenan igual muestra a muestra que antes de esta etapa.
11. Los tres niveles: sin NaN, dentro de −1…1 después de la mezcla.

### Manual (el usuario)

1. TIME TRIAL, persecución y cabina: salto pequeño → golpe de casco flojo, sin roce ni chispas.
2. Salto medio → golpe de casco con roce corto y siseo.
3. Salto grande → lo mismo, más fuerte, **sin pasarse de volumen**.
4. Comparar con la maqueta (grupo ATERRIZAJE, teclas 1, 2 y 3): que suene igual.
5. RACE: un rival que aterriza cerca se oye, con su distancia y su lado.

## 8. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Aterrizaje v3** | Secciones 2 a 6 · se quita el generador de la 2.0 | Pruebas 1–11 · Manual 1–5 · Commit `feat:` |

No se empieza sin validar las etapas 1.1 y 1.2 de la `sonido-8`. Al cerrar, su apartado corto en `docs/historial.md`.

## 9. Fuera de alcance

- El sonido de la 1.0 y de la 2.0 (trash, portazo con gonk de 72 Hz y chispas de soldadura) y todas sus variantes.
- Usar la forma del **fuerte** entre naves (F2 / F3) en el aterrizaje fuerte.
- Carácter por nave, rebote o zumbido de antigravedad.
- Cambios en el aterrizaje, la sacudida, la compresión o los efectos visuales de `efectos-3`.
- Vibración del mando.
