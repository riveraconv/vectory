# VECTORY — Spec: Sonido 2 · Soltar gas y frenar

Versión 1.0 · 2026-12-01 · Estado: **definido, listo para implementar (prueba en el juego)**

> **Nota (2026-12-01):** los efectos visuales de la **sección 6** (fogonazo, vapor del soplido, brillo magnético bajo la nave y franja de cabina) **no se hacen**: no convencieron. La **etapa 3** pasa a ser la **bola de fuego** sincronizada con cada golpe del petardeo, según la spec `sonido-2b-petardeo-bola-fuego`, en esta misma rama y con la subida de versión de esta spec. El soplido y el freno se quedan sin efecto visual. El sonido de esta spec sigue igual.

Primera mejora del sonido sobre el motor **5-B** (`sonido-1c-motor-5b`). Añade lo que pasa al **soltar el gas** (bajón de vueltas, petardeo de la postcombustión y soplido de descarga) y al **frenar** (aerofreno y freno magnético). Lo nuevo también **se ve**: un fogonazo en la boca con cada golpe del petardeo, una nube de vapor con el soplido y un brillo magnético bajo la nave al frenar. **El sonido y la imagen van sincronizados**: los dos salen de los **mismos eventos**.

Se monta **todo activado** para verlo en el juego. Lo que no guste se apaga desde el **Inspector**, sin otra spec.

**No se tocan** las toberas (`efectos-5-toberas`) ni el retroempuje. Los efectos nuevos van aparte y no cambian nada de la llama.

Maqueta de referencia: **`sonido-gas-freno.html`** («Vector gas y freno»), con **SOLTAR · LOS DOS**, **FRENO · LOS DOS**, **BAJÓN DE VUELTAS · SÍ** y los volúmenes de soltar y freno al **100 %**. Los valores de esta spec son los de la maqueta. **Si algo no cuadra, manda la maqueta** y se avisa. Lo que la maqueta hace en la lógica principal (`fxLogic`, `fxChase`, `magI`) es la referencia de los eventos y de los efectos visuales; lo que hace dentro de `Synth`, la del sonido. La pista, la nave, la conducción y el dibujo plano de la maqueta son aproximados: los efectos visuales se pasan a 3D con los tamaños de esta spec.

Se apoya en lo que ya existe:
- El **sintetizador** del 5-B y sus capas (`sonido-1b`, `sonido-1c`).
- Las entradas de **acelerar**, **frenar** y **boost**, la **velocidad** y la **punta base** de tu nave.
- Las **bocas** de las toberas de cada casco (`Exhaust_*`) y la técnica del **chasquido** del daño 3 (`efectos-5-toberas`, 7.1), como modelo para el fogonazo.
- El ajuste **PARTICLES** de SETTINGS, el **glow** del `WorldEnvironment`, la **cámara** (persecución o cabina), la pausa y la recolocación.

Rama: `feature/audio-gas-brake`, que sale de `develop`. Versión: la siguiente **minor**. Se sube en el commit de la última etapa.

Todo lo demás del documento maestro sigue aplicando: principios, flujo por etapa, SOLID, pruebas y commits tras validación. Nada de destellos a pantalla completa.

---

## 1. Resumen

- **Eventos de gas y freno** (lógica pura, uno por nave, cada frame): detecta cuándo se suelta el gas, decide los **golpes del petardeo** y el **soplido**, y lleva la **fuerza de frenada** y el **latido magnético**. El sintetizador y los efectos visuales leen lo mismo.
- **Al soltar el gas** (a más de unos 140 km/h):
  - **Bajón de vueltas**: el motor cae un poco de tono y lo recupera al pisar.
  - **Petardeo**: golpes graves durante algo más de un segundo, cada vez más espaciados, cada uno con su **fogonazo** en una boca.
  - **Soplido**: descarga de aire que baja de tono, con una **nube de vapor**.
- **Al frenar**:
  - **Aire**: aerofreno, un rugido de aire que crece con la velocidad.
  - **Magnético**: zumbido de campo que tira y cae de tono, y retuerce la antigravedad, con un **brillo** cian bajo la nave que late con él.
- Solo **tu nave**. Los rivales quedan fuera (sección 12).
- Etapas:
  - **0** · Inventario.
  - **1** · Eventos y sonido al soltar.
  - **2** · Sonido al frenar.
  - **3** · Bola de fuego del petardeo (spec `sonido-2b-petardeo-bola-fuego`; sustituye a la sección 6).

## 2. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Cómo está hoy el sintetizador del 5-B: dónde se calculan los valores por bloque, cómo recibe las entradas y en qué hilo y en qué `_Process` rellena el generador.
2. Dónde se lee **frenar** en tu nave y si está disponible en cada frame igual que acelerar y boost.
3. Cómo se pasan datos de la lógica del juego al mezclador cada frame. Los eventos (golpes, soplido) tienen que llegar en el **mismo frame** en que se dibujan. Si el mezclador corre en otro hilo, se apunta cómo pasarlos sin riesgo (cola por frame).
4. Las **bocas** de las toberas (`Exhaust_*`) de VECTOR, BLADE y HAMMER, y cómo está hecho el **chasquido** del daño 3 (sprite, material, capa).
5. Un punto **bajo el casco** de cada nave para el brillo magnético, y a qué altura queda de la pista.
6. Cómo se pinta hoy algo encima de la vista de **cabina** (para el tinte magnético).
7. Cómo se lee el ajuste **PARTICLES**.

**Si algo es dudoso, se pregunta antes de seguir.**

## 3. Eventos de gas y freno (etapa 1)

Lógica pura, **una por nave** (de momento solo la tuya), que se actualiza **cada frame** con `dt`, en el mismo sitio que alimenta al sintetizador.

### 3.1 Entradas

- `gas` = acelerar **o** boost activo.
- `brk` = frenar.
- `s` = velocidad / punta base (sin limitar) · `u` = `s` limitado a 0–1.
- Modo **soltar** (NADA, PETARDEO, SOPLIDO, LOS DOS) y modo **freno** (NADA, AIRE, MAGNÉTICO, LOS DOS), del Inspector.
- Generador aleatorio **con semilla** por nave.

### 3.2 Soltar el gas

- **Disparo**: si en el frame anterior había `gas`, ahora no, y `s` > **0,35**:
  - con PETARDEO o LOS DOS: `liftWin` = 1;
  - con SOPLIDO o LOS DOS: evento **soplido** con `bu` = `u`.
- Si hay `gas`: `liftWin` = 0. El petardeo se corta al momento al volver a pisar.
- `liftWin` ×= e^(−dt/0,6).
- **Golpes**: si `liftWin` > 0,01 y el modo tiene petardeo, en cada frame hay un golpe con probabilidad mín(1; 14 · `liftWin` · (0,4 + 0,6·`u`) · `dt`). Cada golpe es un evento con:
  - fuerza `a` = 0,5 + 0,5·aleatorio;
  - tono `pf` = 110 + 150·aleatorio Hz;
  - **boca**: una al azar de las de la nave (en VECTOR, izquierda o derecha).

### 3.3 Frenar

- `bt` = 1 si `brk` y `s` > 0,02; 0 si no.
- **Fuerza de frenada** `brS`: suavizado hacia `bt` con τ **0,12 s** al subir y **0,25 s** al bajar.
- **Latido magnético**: fase `mgT` ← `mgT` + (12 + 10·`u`)·`dt` (en vueltas, de 0 a 1).
- **Intensidad magnética** `mi` = `brS` · (0,4 + 0,6·`u`) · (0,75 + 0,25·sen(2π·`mgT`)), solo con MAGNÉTICO o LOS DOS; si no, 0.

### 3.4 Lo que sale cada frame

`brS`, `mgT`, `mi`, la lista de **golpes** del frame y, si lo hay, el **soplido**. El sintetizador y los efectos visuales leen esto mismo. En la maqueta el sintetizador calcula su propio `brS` con la misma fórmula; aquí lo calcula **solo** esta lógica.

## 4. Sonido al soltar (etapa 1)

Dentro del sintetizador del 5-B. `lv` = volumen de soltar (100 % = 1). `w` y `b` son el ruido blanco y el marrón del sintetizador (`sonido-1b`, 4.2).

### 4.1 Bajón de vueltas

- `unl` se suaviza por bloque hacia 0 con `gas` (τ **0,08 s**) y hacia 1 sin `gas` (τ **0,25 s**).
- Con el bajón activo, la frecuencia `fF` de los **dos motores** se multiplica por 1 − 0,06 · `unl` · `u`.

### 4.2 Petardeo

- Cada **golpe** que llega: `popE` = `a`, `popF` = `pf`, fase a 0. Si llega uno mientras suena otro, lo sustituye.
- Por muestra: fase += `popF`/`sr`; golpe = (sen(2π·fase)·0,8 + popBP(w)) · `popE` · 0,7 · `lv`; `popE` ×= e^(−1/(0,035·`sr`)).
- popBP: paso banda de **380 Hz**, Q **1**, que se procesa en todas las muestras (también sin golpe).
- No se calcula con `popE` < 0,001.

### 4.3 Soplido

- Al llegar el **soplido**: `bw` = 1, `bwU` = `bu`.
- Por bloque: paso banda bwBP de 500 + 1800·`bw` Hz, Q **1,4**; al final del bloque, `bw` ×= e^(−dt/0,4).
- Por muestra: bwBP(w) · `bw` · 0,45 · (0,3 + 0,7·`bwU`) · `lv`.
- No se calcula con `bw` < 0,001.

### 4.4 Mezcla

Petardeo, soplido y los sonidos de freno (sección 5) se suman a la mezcla **antes** de los filtros de cabina, junto al motor, el thruster, el boost y la antigravedad: `m` = cabLS(cabLP(motores + thruster + boost + antigravedad + nuevos)) + silbido.

## 5. Sonido al frenar (etapa 2)

`bv` = volumen de freno (100 % = 1). `brS` y `mgT` vienen de la lógica (3.3).

### 5.1 Aire

- Solo con AIRE o LOS DOS. Ganancia `abrG` = 0,7 · `brS` · `u` · `bv`.
- Filtros: abrBP paso banda de 500 + 900·`u` Hz (Q 0,6) y abrLP paso bajo de 300 Hz (Q 0,7).
- Por muestra: `x` = 0,8·abrBP(w) + 0,6·abrLP(b); sonido = tanh(1,5·`x`) · `abrG` · (0,8 + 6·`fl`).

### 5.2 Magnético

Solo con MAGNÉTICO o LOS DOS. `mag` = `brS`.

- **Sobre la antigravedad** (si su capa está encendida): `agF` ×= 1 − 0,25·`mag`·`u`; `agW` += 10·`mag`; ganancia × (1 + 0,8·`mag`).
- **Voz propia**:
  - frecuencia `mgF` = 40 + 60·`u` Hz (cae de tono al frenar, porque cae la velocidad);
  - ganancia `mgG` = 0,25 · `mag` · `bv` · (0,3 + 0,7·`u`);
  - por muestra: `x` = sen(2π·fase) + 0,5·sen(4π·fase); sonido = tanh(3·`x`) · (1 − 0,5·(0,5 + 0,5·sen(2π·`mgT`))) · `mgG`.
- **Latido sincronizado**: al empezar cada frame, el sintetizador toma `mgT` de la lógica y lo sigue avanzando dentro del frame con 12 + 10·`u` vueltas por segundo. Así el latido del sonido y el del brillo van a la par.
- No se calcula con `mgG` < 0,0005.

## 6. Efectos visuales (sustituida: no se hace; la etapa 3 es la spec `sonido-2b-petardeo-bola-fuego`)

Solo **tu nave**. Todos **sin luz** (`unshaded`), sin escribir profundidad, por encima de 1 de brillo donde se diga, para que los recoja el **glow**. Ninguno toca la llama, las bocas ni el retroempuje.

### 6.1 Fogonazo del petardeo

- Por cada **golpe** (3.2), en el **mismo frame**, un sprite redondo que mira a la cámara en la **boca** del golpe, **0,3 m** por detrás de ella.
- **Fuerza** `f`: empieza en 1 y cae con τ **0,08 s**. Se quita con `f` < 0,02.
- **Radio**: 0,7 × (0,6 + 1,2·(1 − `f`)) m. Se abre mientras se apaga.
- **Color** radial, aditivo: centro (1,0; 0,86; 0,67), al 35 % **#FF7A2A** y transparente en el borde.
- **Intensidad**: mín(1; 1,6 · `f` · `a`) × un factor de brillo que se ajusta a ojo con el glow (empezar en 2) y se apunta.
- Con PARTICLES en **LOW**, la mitad de tamaño.
- En **cabina** no se ve, porque el casco no se dibuja.

### 6.2 Vapor del soplido

- Por cada **soplido**, una nube que mira a la cámara, centrada entre las bocas, que nace **1,3 m** por detrás de ellas y se aleja **1,5 m** más hacia atrás en **0,7 s**. Va **con la nave**.
- **Radio**: de 0,35 a 2,2 m en esos 0,7 s (lineal).
- **Color** (0,78; 0,88; 1,0), mezcla normal (no aditiva), con borde suave.
- **Opacidad**: 0,32 · (1 − `k`) · (0,3 + 0,7·`bu`), con `k` = edad / 0,7.
- Con PARTICLES en **LOW**, no sale.
- En cabina no se ve.

### 6.3 Brillo magnético

- Un **plano** horizontal bajo el casco, en el punto del inventario (5), un poco por encima de la pista, de **3,2 m de ancho × 5 m de largo**, con una elipse radial: cian **#36E7FF** en el centro, azul **#245BFF** a la mitad y transparente en el borde.
- Aditivo. Intensidad = `mi` (3.3) × un factor de brillo que se ajusta a ojo (empezar en 1,5) y se apunta.
- No se dibuja con `mi` < 0,01.
- **Cabina**: un degradado azul **#245BFF** en el **30 % de abajo** de la pantalla, de opacidad 0,35·`mi` abajo a 0 arriba. No es un destello a pantalla completa: solo la franja de abajo.

## 7. Interacción con otros sistemas

- **Pausa**: la lógica no avanza (con `dt` 0) y no salen eventos. Al volver, sigue igual.
- **Recolocación**: `liftWin`, `brS`, `unl` a 0 al momento y sin soplido. Se borran los fogonazos y el vapor que hubiera.
- **Parrilla y cuenta atrás**: con la nave parada, `s` < 0,35: nunca salta el petardeo ni el soplido.
- **Terminada**: al cruzar la meta, si se suelta el gas, petardea y sopla como en carrera.
- **Fantasma, menú y selector**: nada.
- **Toberas y retroempuje**: sin ningún cambio. El fogonazo y el vapor van por encima de la llama, sin modificarla.
- **SETTINGS**: PARTICLES LOW reduce el fogonazo y quita el vapor. El grupo AUDIO sigue en COMING SOON.

## 8. Parámetros en el Inspector

En el bloque **«Sintetizador»** del objeto de ajustes de sonido:

| Parámetro | Valor por defecto |
|---|---|
| Modo al soltar | **LOS DOS** (NADA / PETARDEO / SOPLIDO / LOS DOS) |
| Bajón de vueltas | **sí** · 6 % |
| Volumen al soltar | **100 %** |
| Modo al frenar | **LOS DOS** (NADA / AIRE / MAGNÉTICO / LOS DOS) |
| Volumen de freno | **100 %** |
| Velocidad mínima para soltar | s = 0,35 |
| Petardeo: ventana / ritmo | τ 0,6 s / 14 por s × (0,4 + 0,6·u) |
| Petardeo: fuerza / tono / caída | 0,5–1 / 110–260 Hz / τ 0,035 s |
| Soplido: caída / banda | τ 0,4 s / 500 + 1800·bw Hz, Q 1,4 |
| Frenada: suavizado | 0,12 s subida · 0,25 s bajada |
| Aire / magnético: ganancia | 0,7 / 0,25 |
| Latido magnético | 12 + 10·u por s |

Y en el objeto de **ajustes de efectos**, un bloque **«Gas y freno»**: brillo del fogonazo (2), brillo magnético (1,5) y los tamaños de la sección 6.

## 9. Arquitectura

Respetar la estructura de carpetas y namespaces actual. Lógica pura, sin nodos de Godot:

- **Eventos de gas y freno** (puro, uno por nave): `Update(dt, entradas, rng)` → `brS`, `mgT`, `mi`, golpes del frame y soplido. Es lo único que decide cuándo hay golpe o soplido.
- **Sintetizador**: recibe por frame `brS`, `mgT`, los modos, los volúmenes y la lista de eventos, y suma las voces nuevas. No genera eventos por su cuenta.
- **Efectos de gas y freno** (puro): lleva la vida de cada fogonazo y de cada nube (fuerza, tamaño, opacidad) a partir de los mismos eventos.
- **Nodos de Godot** (solo conectan y dibujan): los sprites del fogonazo y del vapor colgados de las bocas, el plano magnético bajo el casco y la franja de cabina. Sin reglas dentro.

## 10. Pruebas

### Pruebas unitarias mínimas

Eventos y soltar (etapa 1):
1. Soltar el gas a `s` = 0,9 con LOS DOS: `liftWin` = 1 y un soplido con `bu` = 0,9. A `s` = 0,3: nada.
2. Volver a pisar: `liftWin` = 0 al momento.
3. Con semilla fija, los golpes salen en los mismos frames. Con PETARDEO desactivado, nunca.
4. Cada golpe tiene `a` en 0,5–1, `pf` en 110–260 Hz y una boca válida de la nave.
5. Bajón: sin gas y `u` = 1, la frecuencia del motor tiende a × 0,94; con gas, a × 1.
6. Sintetizador: un golpe suena (pico > 0,1) y se apaga en menos de 0,3 s. Un soplido suena y a los 2 s su pico está por debajo de 0,01. Sin eventos, el petardeo y el soplido no suenan.
7. Pausa (`dt` 0): ni eventos ni cambios.

Frenar (etapa 2):
8. `brS` tiende a 1 frenando a más de 0,02 y a 0 soltando el freno o parado.
9. Aire: ganancia 0 con `u` = 0 y 0,7 con `u` = 1 y `brS` = 1.
10. Magnético: `mi` = 0 con el modo AIRE. Con MAGNÉTICO, `brS` = 1 y `u` = 1, entre 0,5 y 1.
11. El sintetizador toma `mgT` de la lógica al empezar cada frame.

Visuales (etapa 3):
12. Fogonazo: `f` = 1 al nacer; radio 0,42 m al nacer y 1,26 m al apagarse; se quita por debajo de 0,02.
13. Vapor: radio 0,35 m al nacer y 2,2 m a los 0,7 s; opacidad 0 a los 0,7 s. Con PARTICLES LOW, no nace.
14. Recolocación: sin fogonazos ni vapor.

Las pruebas existentes siguen pasando.

### Prueba manual

**Etapa 1 · Soltar**
1. TIME TRIAL, a más de 150 km/h, soltar el gas: el motor baja un poco de tono, suena el soplido y unos golpes graves cada vez más espaciados durante algo más de un segundo.
2. Volver a pisar en medio del petardeo: se corta.
3. Soltar a menos de 130 km/h: nada.
4. Probar cada modo en el Inspector (NADA, PETARDEO, SOPLIDO, LOS DOS) y el bajón sí/no.
5. Comparar con la maqueta: que se parezca.

**Etapa 2 · Frenar**
6. Frenar fuerte desde la punta: rugido de aire que baja con la velocidad y zumbido magnético que cae de tono. La antigravedad se retuerce.
7. Frenar casi parado: casi no suena.
8. Probar AIRE, MAGNÉTICO y LOS DOS en el Inspector.
9. Cabina: todo más apagado, como el resto del motor.

**Etapa 3 · Visuales**
10. Persecución, soltar el gas a fondo: cada golpe con su fogonazo naranja en una boca, **a la vez** que el sonido.
11. El vapor sale con el soplido y se deshace detrás.
12. Frenar con MAGNÉTICO: brillo cian bajo la nave que late **al ritmo** del zumbido.
13. Cabina al frenar: franja azul abajo; sin fogonazos ni vapor.
14. PARTICLES en LOW: fogonazo pequeño y sin vapor.
15. Las toberas y el retroempuje, exactamente como antes.
16. Mirar los fps en PC y Android soltando y frenando a menudo.

## 11. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 2 | Informe corto. Sin commit |
| **1 · Eventos y soltar** | Secciones 3 y 4, y lo de 7 y 8 que les toca | Pruebas 1–7 · Prueba manual 1–5 · Commit `feat:` |
| **2 · Frenar** | Sección 5 | Pruebas 8–11 · Prueba manual 6–9 · Commit `feat:` |
| **3 · Bola de fuego** | Spec `sonido-2b-petardeo-bola-fuego` (en lugar de la sección 6) · versión | Pruebas de la spec 2b · Prueba manual de la spec 2b · Commit `feat:` |

No se empieza una etapa sin validar la anterior.

## 12. Fuera de alcance

- **Rivales**: ni sonido ni efectos de soltar y frenar (quizá más adelante).
- Cualquier cambio en las **toberas** o el **retroempuje**.
- Elegir el modo definitivo: se hace en el Inspector tras probar; si hace falta limpiar lo que sobre, spec corta aparte.
- Las siguientes mejoras: reacción a la pista, boost, punta sostenida, estéreo, daños, arranque en parrilla y motores de BLADE y HAMMER.
