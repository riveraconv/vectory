# VECTORY — Spec: Circuito · Luz sobre naves

Versión 1.0 · 2026-12-23 · Estado: **en curso** (etapas 1 a 4 hechas y validadas; sigue la 5)

Tercera y última spec de la **iluminación genérica** del catálogo, después de `circuito-luz-ambiente` (con `circuito-atmosfera`) y `circuito-postes`. Hace que las naves **parezcan estar dentro del circuito**: les da el sol o la luna, los postes y la barrera, la cabina nota las luces al pasar y cada nave lleva su sombra de contacto.

- **Inventario** (qué hay hoy, lo probado y las opciones): `docs/circuito-luz-naves-inventario.md`.
- **Maqueta 7**: `designs/circuito-luz-naves.html`. Es del 11 de diciembre: en ella la barrera aún tiene luces reales y el túnel no alumbra los cascos. Hoy es al revés.
- **Orden de mando**: 1) esta spec, 2) el inventario, 3) la maqueta. Si algo no cuadra, se avisa antes de seguir.
- **Se apoya en**: `circuito-luz-ambiente`, `circuito-atmosfera`, `circuito-postes` (10.1, labio), `circuito-tunel-wipeout`, `efectos-8-luces` (siluetas), `cabinas-3d-4-morros` y sus apartados del historial.
- **Rama**: `feature/ship-lighting`, desde `develop` (la crea el usuario). Versión: **0.47.0** en la etapa 1, y sube el tercer número en las siguientes.

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Casco | Recibe la luz del circuito y sus reflejos (maqueta 7) |
| Sol y luna | Dan en los cascos. En cada ambientación **se tiene que notar claramente la luz que toca** |
| Luces propias | De noche, **a la mitad**: quedan como relleno |
| Rivales | Reciben **todo**: sol, postes, túnel, sombra y también el labio, **discreto y según lo cerca que estén de la barrera** |
| Cabina | **Solo las luces al pasar**. Su ambiente, sus reflejos y su luz principal no cambian |
| Sombra de contacto | **Marcada** (maqueta 7) |

### 0.2 Propuestas de esta spec (el usuario las puede cambiar)

- **El sol del casco es una luz aparte de la de la pista** (2.1).
- **Meta, checkpoints y semáforo siguen sin luz real**: son un instante por vuelta.
- **El destello de un choque en la barrera sí alumbra los cascos** (2.3).
- **La sombra usa la silueta de cada nave**, con la fuerza de la maqueta (4).
- **Fuera del túnel, el casco sigue reflejando el cielo** y no las sondas de la pista: están cada 250 m y darían saltos.

## 1. Lo que no cambia

- El menú, el selector de naves, su holograma y el fantasma se ven **igual que hoy**.
- El suelo, la barrera, los postes, el túnel y la ciudad, también, salvo por la sombra de contacto.
- Física, firmas, récords y fantasmas. Pinturas, daños y luces de las naves (`efectos-8-luces`).
- Las luces del túnel y sus sondas, que **ya dan en los cascos**.

## 2. Etapa 1 · Sol, postes y luces propias

### 2.1 El sol del casco

El sol de la pista (`RaceAmbience.Sun`) **no se abre a los cascos**. En el atardecer está a 5°, y una barrera de 2,96 m da unos **34 m de sombra**: las naves irían a la sombra casi toda la vuelta.

En su lugar, en carrera, la **luz principal** de `HullLightRig` pasa a hacer de sol:

- **Dirección y color**: los del sol o la luna de la ambientación (`SunElevationDeg`, `SunAzimuthDeg`, `SunColor`).
- **Fija en el mundo**: deja de girar con la nave, así que al tomar una curva la luz recorre el casco.
- **Energía**: valor nuevo por ambientación, `HullSun` (2.4).
- **Sombra**: la que ya tiene, solo de los cascos sobre sí mismos. Ni la barrera ni la ciudad se la quitan.
- **Túnel**: × (1 − 0,95 · u), con la misma u que el sol de la pista. Los rivales comparten un juego de luces, así que usan la u de tu nave.
- **Sin luces nuevas ni sombras nuevas.** Vale para tu nave y para el juego de los rivales.

El **contraluz** y el **relleno** siguen colgados de la nave y son los que escala `HullLights`. El contraluz deja su naranja de siempre: con la principal más baja parecía un sol que no estaba, también en el túnel (visto por el usuario jugando). En carrera va con el color del cielo de la ambientación (`AmbientSky`), sin brillos, y se apaga en el túnel con el sol.

Fuera de carrera (menú, selector y holograma) y en la **copia del morro** de la cabina, la luz principal queda como hoy.

### 2.2 Postes

`LightPostPool` añade `HullLayer` y `RivalLayer` a lo que alumbra. No cambia nada más: ni energías, ni ventana, ni sombras.

- La sombra de los 2 focos que la llevan también caerá sobre los cascos. **A vigilar**: rayas o manchas en el propio casco. Si salen, se corrige con el sesgo de la sombra (`ShadowBias`, `ShadowNormalBias`), sin empeorar la del suelo.

### 2.3 Destello de los choques

`BarrierFlashLights` añade las mismas dos capas. Es la luz naranja que ya sale al rozar la barrera.

### 2.4 Valores

| Ambientación | `HullSun` (nuevo) | `HullLights` (0.46.3 → ahora) | Lo que se tiene que notar |
|---|---|---|---|
| n1 · Noche despejada | 1,45 | 2 → **1,15** | Luna fría tenue, y el paso bajo cada poste |
| n2 · Noche con lluvia | 1,6 | 2 → **1,2** | Casi sin luna: mandan los postes y el labio |
| d1 · Bruma ámbar | 1,15 | 1 → **0,8** | Luz cálida baja, contraste suave |
| d2 · Día limpio | 1,10 | 1 → **0,7** | Sol blanco desde arriba, sombra marcada en el propio casco |
| d3 · Atardecer | 1,30 | 1 → **0,7** | Naranja rasante por un lado y el otro frío |

En 0.46.3 la luz principal era 0,76 de día y 1,53 de noche. Son energías de Godot, **ajustadas con capturas** en la etapa 1 (`circuit_01`, suelo A) para cumplir los límites de abajo; lo fino, jugando. De noche las propias no se quedan en la mitad justa: con 1, BLADE se perdía entre postes.

**Límites al ajustar** (casco visto por detrás, media de VECTOR, BLADE y HAMMER con su pintura por defecto):
- Quemado (luminancia > 245) por debajo del **2 %** en las cinco, también justo bajo un poste. Hoy, con los postes, saldría un 8 % en n1.
- De noche entre postes, no por debajo del **70 %** del brillo de hoy: la nave se tiene que leer.
- De noche, bajo un poste, al menos un **25 %** más que entre postes.

### 2.5 Ajuste en vivo

`HullSun` y `HullLights` entran en el ajuste en vivo de `RaceAmbience` y en el volcado de F11, como los demás de la ambientación.

## 3. Etapa 2 · Luz del labio en los cascos

La luz del labio está **pintada** en el panel, el suelo y los pianos, así que no llega a las naves. Se imita con luces reales pequeñas que **solo alumbran cascos**.

### 3.1 Qué luces

| | Tu nave | Cada rival |
|---|---|---|
| Luces | 2, una por barrera | 1, en la barrera más cercana |
| Capa | `HullLayer` | `RivalLayer` |
| Alcance | 16 m | 12 m |
| Fuerza | × 1 | × 0,5 |

Son `OmniLight3D` sin sombra, atenuación 1, creadas al montar: **9 como mucho**.

### 3.2 Dónde y cuánto

- **Posición**: sobre la franja, en la `s` de su nave: a 1,34 m de alto y 0,4 m por dentro de la cara de la barrera. Al estar en la barrera de verdad, **la cercanía sale sola**: cuanto más te arrimas, más luz; en el centro de la pista (20 m), nada; en los saltos se pierde con la altura.
- **Energía** = `HullLipEnergy` × fuerza × la del labio (`Track.BarrierLipLight` × TrackLights^1,5). `HullLipEnergy` = **10** (20 con el `BarrierLipLight` 2 de hoy, en n1), ajustada con capturas: con 15, de noche y pegado a la barrera, HAMMER se velaba. Brillo (`LightSpecular`) a **0,25**: sin sombra, la luz cruza la nave y con el entero salían destellos en las toberas del lado contrario.
- **Color**: el azul del labio, y su naranja en curvas (`CurveOrangeSpans`, solo la barrera exterior) y en las crestas, con el mismo fundido que la franja.
- **Cambio de lado en los rivales**: solo cerca del centro, donde la luz ya vale 0. No puede saltar.
- **Rivales lejanos**: × 1 hasta 90 m de tu nave y 0 a 120 m.
- En un circuito **sin barrera del kit**, ninguna.

Objetivo: un filo de color en el costado que da a la barrera. En los rivales, discreto. Si dos rivales van pegados, la luz de uno puede rozar al otro: se acepta.

## 4. Etapa 3 · Sombra de contacto

Un **plano oscuro por nave**, tu nave y los rivales, con su silueta (`hull_<nave>_shadow.png`; tamaño y centro, del manifiesto). Sustituye a la sección 8 de `efectos-8-luces`.

- **Dónde**: pegado a la superficie bajo la nave, 2,5 cm por encima, con la inclinación de la pista y el rumbo de la nave. Sobre un piano sube a la altura más alta que pise la sombra (`TrackVisualSurface`), para que el relieve no la corte.
- **Aspecto**: negro con transparencia, sin luz, no escribe profundidad ni da sombra. Oscurece también los reflejos del suelo mojado. Se dibuja **después** de los charcos de los postes y **antes** de llamas, humo y chispas.
- Con `h` = altura sobre la pista por encima de la de vuelo:
  - **opacidad** = 0,95 × máx(0; 1 − h / 9), × 0,75 en las ambientaciones de día;
  - **escala** = 1 + h / 5.
- Al **recolocar** la nave, acompaña su parpadeo.
- En **cabina**, la tuya no se dibuja; las de los rivales, sí. Tampoco la llevan el fantasma ni las naves del menú.
- De noche, lejos de los postes, el suelo ya está casi negro y **apenas se verá**. Es lo esperado: no se sube para compensarlo.

## 5. Etapa 4 · Cabina

La cabina se dibuja en un **mundo 3D aparte**, y ninguna luz de la pista le llega. Se ponen **4 luces espejo** fijas en ese mundo, sin sombra, que copian las de fuera colocadas en los ejes de la nave.

| Luces | Qué copian |
|---|---|
| 2 de paso | Los postes cercanos o las luces del túnel |
| 2 de labio | Las dos de tu nave (3), una por lado |

- **Postes**: entran los puntos a menos de 28 m por delante o por detrás, con peso 0 a 28 m y 1 a 10 m. Los postes van a 30 m o más, así que **nunca hacen falta más de 2** (el pórtico lleva 2 puntos). Una luz cambia de poste solo con peso 0.
- **Túnel**: una luz por lado, en la media de sus 4 luces según su energía, con la suma de sus energías. Sus luces entran unos 30 m antes de la boca y un poste puede estar a 40: para que no coincidan, el poste se funde a 0 en los 10 m anteriores a ese tramo, y al salir, al revés.
- **Energía** = la de fuera × `CockpitPass` (de partida **0,25**) × el factor de la nave: VECTOR 1, BLADE 1, HAMMER 0,6 (su cabina tiene techo y, sin sombra, la luz lo atraviesa).
- **Ajustado en la etapa 4**: el pórtico, con dos luces, lleva además × `CockpitGantry` (0,6), y el túnel usa `CockpitTunnel` (8) en vez de `CockpitPass`: sus luces caen con el cuadrado de la distancia y con 0,25 no se veían.
- Las de labio usan `CockpitLip`, de partida **0,25**, también × el factor de la nave.
- La **copia del morro** comparte ese mundo y también las recibe: tiene que verse a la vez que en la cabina.
- En la **cámara exterior** no se actualizan.

Objetivo: la luz recorre el salpicadero y los montantes al pasar, sin fogonazos. **Las pantallas y el HUD se tienen que leer igual.** A 500 km/h pasan unos dos postes por segundo en las rectas y más de cuatro en las curvas: si cansa, se baja `CockpitPass`.

## 6. Arquitectura

| Pieza | Tipo | Qué hace |
|---|---|---|
| `HullLipLights` | Pura | Posición, lado, energía y color de las luces del labio (3). Búferes fijos |
| `HullLipLightPool` | Nodo, hijo de `Track` | Las 9 `OmniLight3D` |
| `ContactShadow` | Pura | Opacidad, escala y altura (4) |
| `ContactShadows` | Nodo | Un plano por nave, creado al montar |
| `CockpitPassLights` | Pura | Qué copia cada luz de la cabina, con su peso (5) |
| `HullLightRig` | Cambio | Modo carrera: la principal hace de sol |
| `Cockpit3DView` | Cambio | Las 4 luces espejo |
| `TrackAmbience`, `RaceAmbience` | Cambio | `HullSun`, su ajuste en vivo y F11 |
| `LightPostPool`, `BarrierFlashLights` | Cambio | Capas de los cascos |

- Lo ajustable va en un grupo **«Luz sobre naves»** del Inspector. Lo validado pasa al código.
- Colores, de `Palette`. **Nada nuevo por frame que genere basura.**
- **En carrera solo cambian valores**: ni shaders, ni materiales, ni `ShadowEnabled`. El shader de la sombra se compila al montar.

## 7. Rendimiento

- **Límite: +0,5 ms** de media con todo puesto, y **ningún pico nuevo**.
- 1600 × 900, sin vsync, con el piloto y la **parrilla completa**, `n2` y `d2`, persecución y cabina, en `circuit_01` y `circuit_tunnel_test`. Con y sin, alternando por tramos de 100 m con la fase invertida, y al menos 4 tomas por caso: entre tomas iguales hay hasta 3 ms de diferencia.
- Ya medido: los postes sobre los cascos, −0,03 ms (IC 95 %: de −0,44 a +0,40).
- Si se pasa, por este orden: luces del labio solo en los 3 rivales más cercanos; quitarlas a los rivales; 1 sola luz de paso en la cabina.

## 8. Pruebas

### Automáticas (Texter)

1. `HullLipLights`: 0 en el centro de la pista; más cerca, más energía; lado correcto y sin salto al cruzar el centro; naranja solo por fuera en las curvas y a los dos lados en las crestas; bien al cruzar la meta.
2. `ContactShadow`: 0,95 en vuelo normal, 0 a 9 m, nunca negativa, × 0,75 de día; la altura sobre el piano cubre toda la sombra.
3. `CockpitPassLights`: dando una vuelta a pasos de 1 m en los 4 circuitos, nunca faltan luces y ninguna cambia de poste, ni de poste a túnel, con peso mayor que 0; en el túnel, una por lado.
4. Los 5 `.tres` con `HullSun` entre 0 y 3.
5. Las firmas de los 4 circuitos no cambian.

### Con capturas (Quax)

1. Las 5 ambientaciones × las 3 naves, entre postes y bajo un poste, con los límites de 2.4. **Tras recolocar la nave hay que esperar a que acabe el parpadeo**: sale translúcida y falsea la imagen.
2. Menú, selector, holograma y fantasma, iguales al píxel que en 0.46.3.
3. Sin errores ni avisos al cargar los 4 circuitos.

### Manual (el usuario)

1. En cada ambientación se nota de dónde viene la luz, y al girar recorre el casco.
2. De noche se nota el paso bajo cada poste y la nave no se pierde entre ellos.
3. Al arrimarte a la barrera, el costado coge su azul o su naranja. En los rivales, discreto.
4. Sombra: asienta la nave, crece y se va en los saltos, y no parpadea sobre los pianos.
5. Entrar y salir del túnel, sin saltos de luz.
6. Cabina en las tres naves: la luz pasa, no molesta y las pantallas se leen.
7. Choque contra la barrera: el destello se ve en el casco.
8. Sin tirones con la parrilla completa.

## 9. Etapas

| Etapa | Qué | Versión |
|---|---|---|
| 0 | Inventario. **Hecha** (`docs/circuito-luz-naves-inventario.md`) | — |
| 1 | Sol, postes, destello y luces propias (2) | 0.47.0 |
| 2 | Labio en tu casco y en los rivales (3) | 0.47.1 |
| 3 | Sombra de contacto (4) | 0.47.2 |
| 4 | Cabina (5) | 0.47.3 |
| 5 | Medida completa, últimos ajustes y cierre | 0.47.4 |

Cada una se valida jugando antes de empezar la siguiente.

## 10. Fuera de esta spec

- Ambiente, reflejos y luz principal de la cabina según la ambientación.
- Reflejos de la barrera y de las piezas en el casco fuera del túnel.
- Luz real de la meta, los checkpoints y el semáforo.
- Que las naves se alumbren entre sí (toberas, faros).

## 11. Al cerrar

- `docs/historial.md`, `docs/arquitectura.md` (clases de la sección 6) y `CLAUDE.md` (versión, última spec y lo pendiente de la sombra de contacto).
- `docs/efectos-8-luces.md`, sección 8: apuntar que se hizo aquí.
- Catálogo (`.md` y `.html`): «Luz sobre naves» pasa a **En el juego**. Con ella se cierra la iluminación genérica.
