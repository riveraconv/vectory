# VECTORY — Spec: Naves 10 · Rastro en pista

Versión 1.0 · 2026-12-30 · Estado: **etapas 1 a 3 hechas (0.55.2)**; lo que se aparta, en `docs/historial.md`

Además de las estelas y las toberas, cada nave **levanta lo que hay en la pista**: agua en mojado y polvo en seco, más cuanto más rápido va. Y a ratos, al pasar por **zonas ocultas** sorteadas en cada carrera, salta una **explosión** de agua, de polvo o de chispas, como si la nave hubiera tocado el suelo.

- **Maqueta**: `designs/naves-rastro.html` («VECTORY · Rastro en pista»), con los valores elegidos puestos. Con **T** se quita y se pone el rastro, con **E** se fuerza una explosión y con «Ver las zonas» se marcan las zonas ocultas.
- **Funciones de referencia**: `rastro`, `trI`, `burst`, `scrape`, `zones`, `sorteo`, `landing`, `fxLight`; los shaders, en `cloudM`, `dropM`, `sparkM` y `markM`; el sonido, en `golpe`, `rasVoice` y `snd.boom`.
- **Orden de mando**: **1) esta spec, 2) la maqueta**. Si algo no cuadra, el agente avisa antes de seguir. La conducción, el circuito, las luces y el motor de la maqueta son aproximados y **no** son parte de la spec.
- **Se apoya en**: `efectos-1-choques` (chispas), `efectos-3-aterrizaje`, `naves-7-idle` (vapor), `naves-8-movimiento` (muelles del casco), `circuito-luz-ambiente` (ambientaciones y mojado), `circuito-suelo-pianos-barrera` (suelos y `TrackVisualSurface`), `sonido-9-tuneles` y sus apartados del historial.
- **Va después de cerrar `naves-9-colision`.** Rama `feature/track-wake`, desde `develop`. Versión: la siguiente **minor** en la etapa 1; el tercer número sube en las siguientes.
- **Sin Blender.**

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Qué levanta | **Manda el suelo**: con lluvia, agua. Sin lluvia, polvo en Wipeout HD y agua más ligera en composite, que tiene charcos |
| Cuánto | Más velocidad, más rastro. Cantidad al **25 %** de la primera propuesta, y gotas, granos y chispas al **70 %** |
| Explosiones | **Zonas ocultas**, sorteadas en cada carrera, que saltan unas veces sí y otras no. **5 por km** y **60 %** de probabilidad. No se marcan en pista |
| Chispas | Solo en seco. La nave da un **toque hacia abajo** |
| Sonido | Rastro al **30 %** y explosiones al **50 %** de la primera propuesta |

**Las tablas de esta spec ya llevan esos porcentajes aplicados.** No hay que volver a multiplicar.

### 0.2 Propuestas de esta spec (el usuario las puede cambiar)

- En seco: polvo 45 %, chispas 30 %, las dos a la vez 25 %.
- PARTICLES baja menos el rastro que el resto de efectos (7), porque ya es poco.
- El polvo del aterrizaje pasa a ser de lo que haya en el suelo (5). Su sonido no cambia.
- El sorteo es nuevo también en REINTENTAR.

### 0.3 Lo que no cambia

**Nada de física**: ni agarre, ni velocidad, ni rumbo. No se tocan IA, equilibrio, récords ni fantasmas. El rastro es el mismo para todas las naves; solo depende de su ancho.

## 1. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. **Suelo y mojado**: de dónde se lee qué suelo ha salido en el sorteo y si `Wet` = 1, una sola vez al montar la carrera.
2. **Chispas**: si la simulación de `efectos-1` admite otra velocidad, vida, gravedad y rebote por emisión, sin cambiar las de los choques. Lo mismo con el humo y el polvo del aterrizaje.
3. **Vapor**: si el `MultiMesh` de `VaporView` sirve de base para la nube, y cómo recibe la luz de la ambientación y el tinte de la llama.
4. **Partículas sin estado** (6.1): si caben los datos por instancia que hacen falta o es mejor simularlas en C#, como las de ahora. Proponer una con números.
5. **Impulsos al casco**: cómo darle a `RideMotion` un impulso de altura, cabeceo e inclinación, sin tocar sus valores.
6. **Avisos de aterrizaje**: el punto que usa hoy `efectos-3`.
7. **Orden de dibujo**: nube, gotas y marcas frente a la sombra de contacto, las marcas del derrape, las manchas de los faros y la lluvia.
8. **Medida de referencia**: sección 9.

## 2. Reglas comunes

- `v` = km/h reales. `hw` = semiancho de la nave (`HullShape.HalfWidth`). `r(a; b)` = al azar entre a y b.
- Medidas de sitio: **lado** en veces `hw` a cada lado; **a lo largo** en metros, positivo hacia el morro. Todo nace **en la superficie visual** de la pista (`TrackVisualSurface`), con su normal, en peraltes y pianos también.
- **`w`**, el mojado: **1** con lluvia, **0,55** en composite sin lluvia, **0** en Wipeout HD sin lluvia. Con `w` > 0 sale agua; con 0, polvo. Dentro del túnel, igual que fuera.
- **Herencia**: parte de la velocidad de la nave que se lleva cada partícula.
- **Barrera**: nada la atraviesa. La velocidad de lado se recorta para que el recorrido total acabe a 0,5 m de ella.
- **Reparto en el paso**: lo que sale en un frame se reparte **entre la posición anterior y la actual** de la nave, con su edad corregida. A 396 km/h son casi 2 m por frame: sin esto sale a golpes.
- **Azar**: un generador propio por nave, solo para esto. El de la IA no se toca.
- **Tiempo de carrera**: la pausa lo congela todo. RESTART, salir y `PlaceAt` lo borran.

## 3. Rastro continuo (Kody)

### 3.1 Cuánto

`I` = limitar((`v` − 100) / 296; 0; 1,35)^1,25 × (1 + 0,35 × boost) × suelo × (1 + 0,2 × derrape)

- 0 a 100 km/h, 0,26 a 200, 0,61 a 300 y 1 a 396.
- `boost` sube y baja de 0 a 1 con τ 0,2 s. `suelo` pasa a 0 con τ 0,05 s cuando la nave está a más de 0,15 m sobre su altura normal: en el aire no hay rastro.
- `i` = mín(1; `I`).
- El vapor del idle se apaga entre 20 y 110 km/h: uno releva al otro.

### 3.2 Agua (`w` > 0)

| | Nube | Gotas |
|---|---|---|
| Por segundo | (12,5 + 52,5·`I`) × (0,5 + 0,5·`w`) | 201·`I`·`w` |
| Lado (× `hw`) / a lo largo | 0,3–0,8 / −3,4 a 0,6 | 0,3–0,95 / −3,4 a 1,4 |
| Velocidad de lado, hacia fuera | r(1,2; 3 + 5·`i`) m/s | r(0,8; 3 + 6,5·`i`) |
| Hacia arriba | r(0,5; 1,2 + 3,4·`i`) | r(1; 2,4 + 5·`i`) |
| Herencia | 0,16–0,55 | 0,2–0,75 |
| Freno del aire / gravedad | 2,4 /s · 1,6 m/s² | 0,7 /s · 14 m/s² |
| Vida | r(0,5; 1,1) × (0,8 + 0,3·`i`) s | 0,35–0,9 s |
| Radio o medio grueso | 0,2–0,34 → r(1; 1,7) × (0,75 + 0,5·`i`) m | 0,8–2,2 cm |
| Opacidad | (0,16 + 0,26·`i`) × (0,55 + 0,45·`w`) | 0,75 |

### 3.3 Polvo (`w` = 0)

| | Nube | Granos |
|---|---|---|
| Por segundo | 11 + 42,5·`I` | 73,5·`I` |
| Lado (× `hw`) / a lo largo | 0,25–0,85 / −3,6 a 0,4 | 0,2–0,95 / −3,4 a 1 |
| Velocidad de lado, hacia fuera | r(0,6; 1,6 + 3·`i`) m/s | r(0,5; 2 + 4·`i`) |
| Hacia arriba | r(0,3; 0,7 + 2·`i`) | r(0,5; 1,4 + 2,6·`i`) |
| Herencia | 0,14–0,48 | 0,15–0,6 |
| Freno del aire / gravedad | 1,9 /s · 0 | 1 /s · 12 m/s² |
| Vida | 0,8–1,7 s | 0,35–0,8 s |
| Radio o medio grueso | 0,26–0,45 → r(1,3; 2,4) × (0,75 + 0,45·`i`) m | 0,8–1,8 cm |
| Opacidad | 0,32 + 0,12·`i` | 0,7 |

**Ojo**: con esta cantidad, a alta velocidad las nubes de polvo pueden verse **sueltas, como bolas**, en vez de un rastro seguido. En la etapa 1 se prueba también **el doble de nubes con la mitad de opacidad**, que es la misma cantidad mejor repartida, y **elige el usuario con las dos capturas**. No se cambia sin enseñarlo. **Elegido: el doble de nubes con la mitad de opacidad.**

### 3.4 Marca en la pista

Una cinta pegada a la superficie, en tramos de 1,6 m o más, que empieza 1,6 m por detrás del centro.

| | Agua | Polvo |
|---|---|---|
| Aspecto | Dos labios de espuma a cada lado (al 72 % y, más flojo, al 42 % del medio ancho), con el centro limpio | Velo fino con ruido |
| Medio ancho | 0,8 × `hw`, crece un 35 % | 0,95 × `hw`, crece un 90 % |
| Vida | 0,75 s | 1,3 s |
| Opacidad | 0,19 × (0,5 + 0,5·`w`) × mín(1; 1,4·`I`) | 0,085 × mín(1; 1,4·`I`) |

Va **6 cm por encima** de la superficie y con desplazamiento de profundidad. Con menos se hunde donde el peralte gira (pasó en la maqueta). Entra suave en el primer 10 % de su vida: sin eso se ve un corte recto detrás de la nave.

## 4. Explosiones (Kody)

### 4.1 Zonas ocultas

- Se sortean **al montar cada carrera**, con semilla propia: **5 por km** de trazado.
- Cada zona es un círculo de radio r(2,4; 3,8) m. Su lado sale de (`u1` + `u2` + `u3` − 1,5) × 13 m, con tope de ±16 m: más cerca del centro, donde se corre.
- **Sin zonas** en los primeros 150 m desde la salida, ni desde 60 m antes hasta 200 m después del labio de una cresta.
- Una nave la activa si su centro la cruza, con margen de 0,35 × `hw`, **en el suelo**, a **150 km/h o más** y sin otra explosión suya en 0,7 s (0,8 s con agua). Entonces, **60 %** de probabilidad.
- El cruce se mira en todo el recorrido del paso, no solo en el punto final.
- Vale igual para los rivales. Cada nave tira su propio azar: si pasa el pelotón, revientan varias seguidas.
- En la maqueta da **una explosión cada 6 o 7 s** por nave a ritmo de carrera.

**Fuerza**: `k` = 0,45 + 0,55 × limitar((`v` − 150) / 246; 0; 1,3). De 0,45 a 150 km/h hasta 1 a 396 y 1,17 con boost.

**Qué salta**: con `w` > 0, siempre agua. En seco, polvo 45 %, chispas 30 %, las dos 25 %.

### 4.2 Agua

`m` = 0,6 + 0,4·`w`: 1 con lluvia y 0,82 en composite. **Por cada lado**, con `as` = r(0,7; 1,25) distinto en cada uno para que no salgan iguales, `e` = r(0,45; 1), `q` = 0,6 + 0,4·`k` y `h` = 0,55 + 0,45·`k`:

| | Gotas | Lámina (la cortina) | Nube |
|---|---|---|---|
| Cantidad | 210·`k`·`m` | 46·`k`·`m` | 26·`k`·`m` |
| Nacen durante | 0,13 s | 0,12 s | 0,16 s |
| Lado (× `hw`) / a lo largo | 0,2–0,75 / −2,5 a 3,4 | 0,3–0,7 / −2 a 2,2 | 0,3–0,9 / −3 a 1 |
| De lado | (3 + 13·`e`·`as`)·`q` | (4 + 11·`e`·`as`)·`q` | 2–8 |
| Hacia arriba | (3,5 + 11·`e`·r(0,5; 1))·`h` | (4 + 9·`e`)·`h` | 2–6 |
| Herencia | 0,72–1,02 | 0,76–1 | 0,55–0,95 |
| Freno / gravedad | 0,45 · 15 | 0,8 · 14 | 1,7 · 1,5 |
| Vida | 0,7–1,5 s | 0,55–1,05 s | 0,7–1,5 s |
| Tamaño | 1–3,4 cm | 0,18–0,34 → r(0,9; 1,8)·(0,7 + 0,4·`k`) m, estirada 3,4 veces en su dirección al nacer | 0,4–0,7 → r(1,9; 3,4)·(0,7 + 0,4·`k`) m |
| Opacidad | 0,85 | 0,6 | 0,3 |

Además, **2 ondas de charco** por lado en la pista: anillos de r(2,2; 3,6)·(0,7 + 0,4·`k`) m que se abren y se apagan en 0,9 s.

Las que nacen más tarde salen **donde estará la nave en ese momento**. Así la cortina dura unos 13 m y no es una bola.

### 4.3 Polvo

Por cada lado. Con «las dos», × 0,6. `e` = r(0; 1).

| | Nube | Granos |
|---|---|---|
| Cantidad | 52·`k` | 105·`k` |
| Nacen durante | 0,14 s | 0,12 s |
| Lado (× `hw`) / a lo largo | 0,05–0,8 / −2,5 a 2 | igual |
| De lado | 1 + 7,5·`e` | 1–10 |
| Hacia arriba | r(1,2; 2,4 + 7·(1 − 0,6·`e`)) | 1,5–8,5 |
| Herencia | 0,62–1 | 0,6–1 |
| Freno / gravedad | 1,5 · 1,2 | 0,8 · 14 |
| Vida | 0,9–2 s | 0,5–1,2 s |
| Tamaño | 0,35–0,6 → r(1,9; 3,6)·(0,65 + 0,45·`k`) m | 1–3 cm |
| Opacidad | 0,46 | 0,85 |

### 4.4 Chispas y toque

El casco baja, roza y suelta chispas **mientras dura el roce**:

- **Toque**, en el casco dibujado, por los muelles de `RideMotion`: impulso de **−6,2 × mín(1,15; 0,6 + 0,5·`k`) m/s** en altura, **±0,22 rad/s** en cabeceo y r(−0,5; 0,5) rad/s en inclinación. Baja unos **42 cm** a 160 km/h y **53 cm** a 396, a los 0,16 s, y rebota. La altura mínima de `naves-8` 3.9 **sigue mandando**. Sin multiplicar por la suspensión de cada nave.
- En cabina llega la parte que ya define `naves-8` 4.2, con COCKPIT SHAKE.
- **Roce**: empieza a los **0,07 s** y dura 0,15 + 0,12·`k` s.
- **Chispas**: 1050·`k` por segundo, bajando a la mitad al final. Nacen a ±(0,12–0,5) × mín(`hw`; 1,9) m, de −2,4 a 1 m a lo largo. De lado 0,5–9 ± 1,5 m/s, hacia arriba 0,4–6,5, herencia 0,4–0,9, freno 0,6, gravedad 17, vida 0,22–0,75 s. **Rebotan** con un 42 % de la velocidad vertical.
- Un **7 %** son brasas: más lentas (1–3 m/s) y largas (0,9–1,5 s).
- Colores y trazo, los de las chispas de los choques.
- **Dos arañazos al rojo** en la pista, a ±0,32 × mín(`hw`; 1,9) m, de 7 cm de ancho. Se enfrían de blanco cálido a rojo en 1,5 s.
- **Luz**: una sola luz naranja `#FF8A30` a 0,5 m de la pista, sin sombra, alcance 26 m, que se apaga con τ 0,07 s. **Solo en tu nave.** Se crea al montar la carrera y se queda a 0: nunca se añade en marcha.

### 4.5 Cabina

En cabina, y solo en tu nave, las explosiones de agua y polvo nacen **7 m por delante** y con **0,12 más de herencia**. Si nacen debajo, quedan detrás de la cámara y no se ven. Así pasan por los dos lados del cristal. **Nunca tapan el centro.**

## 5. Aterrizaje

Cambia **solo el polvo** de `efectos-3-aterrizaje` (sección 4). Umbrales, chispas, sacudida, suspensión y sonido, como hoy.

- **Medio** (3 a 8 m/s): la explosión de 4.2 o 4.3 con `k` = 0,3.
- **Fuerte** (8 m/s o más): con `k` = 0,8.
- Con `w` > 0, agua. En seco, polvo con el color de la ambientación, en vez del gris `#4A5670`.
- Sin zonas, sin toque extra y **sin el sonido de las explosiones**: el aterrizaje ya tiene el suyo.

## 6. Aspecto

### 6.1 Cómo se dibuja

Cuatro capas, cada una en **un solo dibujo** para todas las naves: marcas, nube, gotas y granos, y chispas.

En la maqueta las partículas **no guardan estado**: al nacer se escriben una vez su posición, su velocidad y su hora, y el shader calcula dónde están. Es muy barato, porque cada frame solo se suben las nuevas. En Godot sería un `MultiMesh` con búfer circular. Si el inventario (punto 4) ve que no caben los datos o no compensa, se simulan en C# como las chispas de hoy.

### 6.2 Nube

- Textura de nube (`CloudTexture`), con giro al azar, que se **deshace** con la edad en lugar de solo apagarse.
- **Volumen falso**: la luz le da por un lado. A **contraluz del sol se enciende**: es lo que más viste en HAZE y SUNSET, no se quita.
- Recibe la luz de la ambientación, el color de la barrera (azul o naranja según el tramo), la **llama de las toberas** y la luz de las chispas.
- Se funde con el suelo en los últimos 35 cm y con la cámara entre 9 y 3 m. En cabina, solo un 40 % de ese fundido.
- Mezcla normal, premultiplicada. Opacidad × (1 − edad/vida)^1,35. `edad/vida` se **limita a 1** antes de la potencia.
- Niebla de profundidad y de altura, como el vapor.

### 6.3 Gotas y granos

- Trazos orientados por su velocidad **relativa a la cámara**, con largo = velocidad × 0,009 s y tope de 1,1 m (granos, 0,7 m). Es el desenfoque real y lo que da la sensación de velocidad.
- Nunca menos de un píxel de grueso: por debajo, baja la opacidad en vez de adelgazar. Si no, chisporrotean.
- El agua **centellea** con las luces de la pista. Los granos, no.

### 6.4 Colores

- **Agua**: blanco frío (0,86; 0,93; 1), siempre por la luz del sitio. **No es azul**: el azul se lo da la barrera, y poco.
- **Polvo**, por ambientación:

| NIGHT | HAZE | DAY | SUNSET |
|---|---|---|---|
| `#8E98AE` | `#DDBB8C` | `#DCD3C2` | `#DDB094` |

  RAIN no lleva polvo. Van en `TrackAmbience`, en un campo `DustTrailColor`.
- En HAZE y SUNSET, la luz que recibe la nube va **a medio desaturar**. Con la luz tal cual, el polvo parecía fuego.
- **NIGHT con Wipeout HD** es donde menos se ve: el polvo se confunde con el suelo iluminado. Tiene que recibir la luz de los postes. Se revisa con el usuario en la etapa 1.

## 7. Interacción con otros sistemas

- **PARTICLES**: rastro al 50 / 75 / 100 %; explosiones y chispas al 25 / 50 / 100 %. Las marcas y el toque no cambian.
- **Rivales**: todo igual, sin la luz. A más de **150 m** de la cámara, la mitad de rastro; a más de **300 m**, nada.
- **Visibilidad**: ir detrás de un rival con lluvia se nota, pero **la pista y la curva siempre se ven**. Si en el juego tapan, se avisa y se baja la opacidad de los rivales.
- **Derrape**: sus marcas y chispas siguen. El rastro sube un 20 %.
- **Fantasma, naves de prueba, menú, selector y holograma**: nada.
- **Terminadas**: siguen dejando rastro mientras corran.
- **Límites**: 1.500 nubes, 4.000 gotas y granos, y 1.200 marcas. Las chispas comparten las 3.000 de `efectos-1`. Al llenarse, dejan de emitir las naves más lejanas, nunca la tuya.

## 8. Sonido (Kody)

Todo pasa por lo que ya tiene cada nave: distancia, lado, cabina, túnel y pausa. Mismas reglas de paso a C# que `sonido-9` 2.1.

### 8.1 Rastro, continuo

| | Agua | Polvo |
|---|---|---|
| Base | Ruido blanco por paso banda de 1500 + 1100·`I` Hz (Q 0,45), más el mismo ruido por paso alto de 5200 Hz al 30 % | Ruido marrón por paso banda de 420 + 260·`I` Hz (Q 0,5) × 1,6, más ruido blanco por paso banda de 1700 Hz (Q 0,6) al 32 % |
| Ondulación | Ruido marrón muy lento (× 0,35 de velocidad) sobre la ganancia, al 50 % | Igual (× 0,5) |
| Ganancia | 0,057 × (0,5 + 0,5·`w`) × mín(1,3; `I`) | 0,06 × mín(1,3; `I`) |

En los paso banda, la Q es lineal. Seguimiento, τ 0,08 s. Rivales, × 1,25 antes de la distancia.

### 8.2 Explosiones

- Calculadas **enteras en un búfer** al cargar: **3 variantes de cada una**, con `golpe()` de la maqueta. Agua 1,5 s, polvo 1,3 s, chispas 1,15 s. Pico normalizado a 0,85. Los últimos 80 ms bajan a 0.
- **Agua**: bofetada grave y blanda, cortina que se abre y lluvia fina que cae después.
- **Polvo**: golpe de aire sordo y soplo arenoso.
- **Chispas**: roce de bajos con agarrones, vibración de chasis y siseo. **Sin chasquidos sueltos ni notas**: nada de caja de caramelos ni de botella.
- Al sonar: variante al azar y velocidad × 0,92–1,08.
- Ganancia: agua 0,31, polvo 0,30, chispas 0,25, × (0,45 + 0,55 × mín(1,2; `k`)). Con «las dos», chispas enteras y polvo con la mitad de `k`.
- Rivales, × 1,3 antes de la distancia, y **como mucho 3 a la vez**. No cuentan para el tope de `sonido-8`.

### 8.3 Inspector

`WakeVolume` y `BurstVolume` (1 = lo de arriba), y `WakeCabin` (1,7) y `BurstCabin` (1,9), que en la maqueta compensan el filtro de cabina. El del juego es distinto: **los de cabina se ajustan de oído del usuario**.

## 9. Rendimiento

- Peor caso: 8 naves juntas a tope con lluvia, en la primera recta, en persecución y cabina. También HAZE con Wipeout HD. A 1600 × 900, sin vsync, con el método de los faros.
- **Objetivo**: **+0,5 ms** de media como mucho y **ningún pico nuevo**, tampoco en la primera explosión de la primera carrera. Los shaders se precalientan al cargar.
- Sonido: **+0,2 ms** por frame como mucho.
- Si se pasa, se propone por este orden: menos nube en los rivales lejanos, menos gotas en los rivales, marcas solo en las 4 naves más cercanas. **Lo de tu nave no se recorta.**
- Sin basura por frame y sin cambiar de shader ni crear luces en carrera.

## 10. Arquitectura

| Pieza | Tipo | Qué hace |
|---|---|---|
| `WakeSurface` | Pura | Suelo + lluvia → `w`, agua o polvo, y color |
| `WakeSettings` | Datos | Todos los valores de 3, 4 y 8 |
| `WakeEmitter` | Pura | `I` y lo que nace en cada paso (3) |
| `BurstZones` | Pura | Sorteo y cruces (4.1) |
| `BurstEmitter` | Pura | Agua, polvo y chispas (4.2 a 4.4), también para el aterrizaje |
| `WakeView` | Nodo, hijo de `Main` | Los cuatro dibujos de todas las naves y la luz |
| `WakeVoice`, `BurstGenerator` | Puras | 8.1 y 8.2 |

- `RideMotion` gana un `AddImpulse(altura, cabeceo, inclinación)`. **Los choques del bloque E usarán el mismo.**
- Grupo **«Rastro»** en el Inspector del `Player`, que usan también los rivales. Los valores validados pasan al código.
- **F9**: dibuja las zonas ocultas y cuenta las explosiones por nave. Una tecla de depuración fuerza una explosión en tu nave, solo en `OS.IsDebugBuild()`. El inventario dice cuál está libre.

## 11. Pruebas

### Automáticas (Texter)

1. `I`: 0 a 100 km/h; 0,26 a 200; 0,61 a 300; 1 a 396 (± 0,01). En el aire, 0 en menos de 0,3 s.
2. `w` en las 10 combinaciones de ambientación y suelo.
3. Emisión: misma cantidad en 1 s a 60, 144 y 240 fps (± 2 %).
4. A 396 km/h y 60 fps, sin huecos: lo que nace en un paso se reparte por todo el tramo recorrido.
5. Pegada al muro por los dos lados: ninguna partícula pasa la barrera.
6. Zonas: 5 por km (± 1 en total), ninguna en los tramos prohibidos, misma semilla = mismas zonas.
7. Cruce: a 594 km/h y 60 Hz no se salta ninguna. En el aire o a 149 km/h, no salta.
8. En 10.000 cruces, 60 % (± 2). En seco, 45 / 30 / 25 (± 2). En mojado, siempre agua.
9. Dos zonas a menos de 0,7 s: una explosión.
10. Toque: baja entre 38 y 58 cm de 160 a 396 km/h, y la punta más baja no pasa de los 0,45 m de `naves-8`.
11. Aterrizaje: 2,9 m/s, nada; 3 y 8 m/s, `k` 0,3 y 0,8; el color, el del suelo.
12. Límites: con 8 naves a tope y con boost, nunca más del máximo, y tu nave sigue emitiendo.
13. Con `delta` 0 no cambia nada. RESTART lo borra todo. Valores siempre finitos.
14. **La física no cambia**: el simulador de equilibrio da los mismos tiempos, y la IA, las mismas órdenes.
15. Sonido: pico ≤ 0,85 en cada búfer, última muestra a 0, sin basura. Con `I` = 0, salida igual que antes, muestra a muestra.

### Manual (Quax y el usuario)

1. Las 5 ambientaciones con los 2 suelos, a 150, 200, 300 y 396 km/h, junto a la maqueta.
2. Boost: más rastro, y vuelve suave.
3. Detrás de un rival con lluvia: se nota y se ve la curva.
4. Una carrera entera sin mirar F9: las explosiones **sorprenden, no cansan**.
5. Explosión de agua, polvo y chispas en persecución, cabina y orbital (F4).
6. Chispas: el toque se nota y no parece un choque. En cabina no marea.
7. Pelotón en la primera recta con lluvia: varias cortinas seguidas y sin tirones.
8. Cresta: en el aire se corta y al caer levanta agua o polvo.
9. Peralte y pianos: las marcas van pegadas y no se hunden.
10. Túnel: rastro y explosiones con eco.
11. De la parrilla a 200 km/h: el vapor deja paso al rastro sin hueco ni salto.
12. PARTICLES en LOW. Pausa. RESTART. TIME TRIAL con fantasma, que no levanta nada.
13. Sonido: el rastro acompaña sin tapar el motor.

## 12. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** | Sección 1. Informe, sin commit | Allan |
| **1 · Rastro** | 2, 3, 6 y 7, en tu nave y los rivales. Prueba de nubes de 3.3. Primera medida | Kody → Texter → Quax |
| **2 · Explosiones** | 4 y el dibujo de F9 | Kody → Texter → Quax |
| **3 · Aterrizaje** | 5 | Kody → Texter → Quax |
| **4 · Sonido y cierre** | 8, medida final y valores definitivos | Kody → Texter → Quax |

## 13. Fuera de esta spec

- Que el agua o el polvo **cambien el agarre** («Lluvia con efecto», sin aprobar en `design/ideas-mecanicas.md`).
- Gotas en el cristal de la cabina.
- Vapor como tercer tipo de rastro.
- Que el rebufo arrastre el rastro.
- Color de la estela según la pintura: va aparte.
- Si suben las velocidades (bloque D), revisar los 100, 150 y 396 km/h.

## 14. Al cerrar

- `docs/historial.md`: valores finales, lo que se aparta de la spec y las trampas.
- `docs/arquitectura.md`: las clases de 10 y `DustTrailColor` en «Cómo añadir una ambientación».
- `efectos-3-aterrizaje` 4: una nota de que su polvo lo sustituye esta spec.
- `CLAUDE.md`: versión y última spec.
