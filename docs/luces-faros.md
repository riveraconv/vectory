# VECTORY — Spec: Faros (cortas, largas y apagadas)

Versión 1.0 · 2026-12-24 · Estado: **en curso** (etapa 1 hecha y validada, 0.48.0)

Los faros de las naves alumbran de verdad la pista, con un aspecto parecido al de la luz de los postes, y se pueden cambiar con un botón.

- **Se apoya en**: `efectos-8-luces` (7.4: focos y haz), `circuito-postes` (6.1: charco pintado), `sonido-9-tuneles` (rampa de los túneles) y sus apartados del historial.
- **Rama**: `feature/ship-headlights`. Versión: **0.48.0** en la etapa 1, y sube el tercer número en las siguientes.
- **Punto de partida**: los focos ya existen y alumbran las piezas del kit, pero al suelo le llega unas 100 veces menos luz que la de un poste, y casi de lado. Con 100 veces más energía apenas se ve.

## 1. Decisiones del usuario

| Tema | Decisión |
|---|---|
| Aspecto | Muy parecido a la luz de los postes en el suelo |
| Modos | **Cortas**, **largas** y **apagadas**, en todas las naves |
| De serie | Cortas de noche (`n1`, `n2`); apagadas de día (`d1`, `d2`) y al atardecer (`d3`) |
| Túneles | Se encienden aunque sea de día |
| Botón | Tecla **L**: cortas → largas → apagadas. Se puede cambiar en SETTINGS |
| Al tocar el botón | Manda lo elegido hasta el final de la carrera, también en los túneles: si las apagas tú, no se encienden solas |
| Rivales | Siempre en automático y sin largas |

## 2. Luz en el suelo (etapa 1)

- **Mancha pintada** por nave: un `Decal` de Godot que solo suma emisión, proyectado hacia abajo sobre las piezas del kit (capa 2). Se adapta solo a cuestas, peraltes y pianos. No alumbra naves, ciudad ni postes.
- **Forma de las cortas** (`HeadlightPool`, puro): dos lóbulos, uno por faro, que nacen junto al morro, se abren con la distancia y se pierden sin borde visible.
- **Medidas**, ajustadas con capturas: 36 × 75 m, empieza 2 m por detrás de los faros y su fuerza es `PoolEnergy` 0,07. Tiene que ser ancha: en persecución la nave tapa casi todo lo que hay delante.
- **Focos reales**: los mismos, con `SpotEnergyScale` 1/15 (antes 1/220) y el borde del cono más suave (`SpotEdge` 0,5). Dan la textura del suelo y los charcos cerca del morro, y alumbran la barrera y el túnel. No se añade ninguna luz.
- **Descartado**: solo con focos, aunque salgan 5 u 8 m más arriba. El suelo es tan oscuro que casi no se nota con energía 150.
- La mancha sigue al factor de los faros que ya existe: parpadea con el daño y se apaga con la nave atravesable. Se va con la altura al volar.
- Hasta la etapa 2, los faros están siempre encendidos en cortas, también de día.

## 3. Modos, botón y túneles (etapa 2)

- `HeadlightMode` (puro): modo automático según la ambientación y el túnel, y el elegido a mano.
- De día, en el túnel, la mancha se nota poco con BLADE: hay que mirarlo aquí, con un factor propio si hace falta.
- **Largas**: mancha más larga, estrecha y fuerte, focos con más energía y haz más visible.
- **Apagadas**: sin mancha, focos ni haz, y con las lentes de los faros apagadas en el casco y en la copia del morro.
- Los cambios van con un fundido corto. En los túneles, con la rampa que ya usan el sonido y la luz de ambiente.
- Con el botón, el modo se reinicia al empezar otra carrera; no se guarda.

## 4. Rendimiento y cierre (etapa 3)

- Coste con las 8 naves, alternando dentro de la misma carrera, sin tubería en la consola: menos de **+0,5 ms** y sin más frames lentos.
- Las texturas de la mancha se crean al montar: nada de crear ni cambiar texturas o shaders en carrera.

## 5. Fuera de alcance

- Sombras de los faros, deslumbramiento y que tus faros alumbren a otras naves.
- Sonido del botón e indicador en el HUD.
