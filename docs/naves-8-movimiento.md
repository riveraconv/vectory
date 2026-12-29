# VECTORY — Spec: Naves 8 · Movimiento en pista

Versión 1.1 · 2026-12-29 · Estado: **definido, listo para implementar paso a paso**

**Cambios en v1.1**: el morro hacia dentro y la deriva hacia fuera **se apagan junto al muro** (3.3), y se añade su prueba (8). Sin eso, el casco dibujado se metía en la barrera cerca de medio metro al girar pegado a ella, y hasta 1 m en derrape.

Segunda spec de la **mejora de la nave** (idle → **movimiento** → colisiones → velocidad → choques). Hoy, en marcha, la nave solo se ladea al girar. Desde esta spec, el casco **reacciona a todo lo que hace la nave**: se tumba con golpe y rebote, da un latigazo al cambiar de lado, cabecea al acelerar y frenar, pega un tirón con el boost, lleva la cola suelta en el derrape, no para quieto a tope y tiene suspensión en crestas, valles y aterrizajes. La cámara exterior y la cabina acompañan.

- **Maqueta**: `designs/naves-movimiento.html` («VECTORY · Movimiento en pista»), con lo elegido puesto. Se conduce (W S A D, Espacio, Shift), con **T** se compara HOY y NUEVO y con **C** se cambia de cámara. Lleva los cascos y las cabinas reales.
- **Funciones de referencia**: `ride`, `spr`, `camera`, `renderCab`; los datos por nave, en `RP`.
- **Orden de mando**: **1) esta spec, 2) la maqueta**. Si algo no cuadra, el agente avisa antes de seguir. La conducción, el circuito, el salto, las luces y las pantallas de la maqueta son aproximados y **no** son parte de la spec.
- **Se apoya en**: `naves-7-idle`, `conduccion-avanzada` (7), `camara`, `pista-3d` (3.4 y 3.5), `cabinas-3d-*`, `efectos-3-aterrizaje` y sus apartados del historial.
- **Va después de cerrar `naves-7-idle`.** Rama `feature/ship-ride-motion`, desde `develop`. Versión **0.50.0** en la etapa 1; el tercer número sube en las siguientes.
- **Sin Blender y sin sonido nuevo.**

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Qué se mueve | Todo lo de la sección 3, con carácter por nave, también en los rivales |
| Inclinación | **25° al girar** y **33° en derrape**. Los 40° y 50° del principio eran demasiado: la nave casi se ponía de lado |
| Cámara exterior | Con vida (4.1). **En derrape, como hoy** |
| Cabina | Cabeceo y tirón del boost, al **200 %** de la maqueta (4.2). El ladeo de la vista **se queda como está** |
| Resto | Rebote, cabeceo, boost, vida a tope, suspensión y cámara, al 100 % de la maqueta |
| Descartado | Alerones y flaps móviles |

### 0.2 Propuestas de esta spec (el usuario las puede cambiar)

- La inclinación, contando el rebote, nunca pasa del **14 %** por encima de su máximo.
- **COCKPIT SHAKE** de SETTINGS regula también lo nuevo de cabina. A 0 lo quita.
- El fantasma graba el movimiento nuevo, sin el idle ni los temblores (5.2).
- Los faros alumbran como si el casco no se moviera (5.3).

### 0.3 Lo que no cambia

**Nada de física.** El movimiento va **solo en el casco dibujado** (`_ship`). Posición, rumbo, altura de vuelo, colisiones, IA, equilibrio, récords y tiempos no se tocan. El máximo de 25° al girar es el mismo que hoy (`BankMaxNormal`); cambia cómo se llega.

## 1. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. **Cómo quedó el idle**: dónde se suma (`_Process`, sobre la pose del paso de física), qué clase junta la pose y cómo se le suma esta. Las dos conviven (2.3).
2. **60 Hz contra la pantalla**: qué se mueve en `_PhysicsProcess` y qué en `_Process`. Proponer dónde calcular los muelles para que se vean suaves a 144 Hz.
3. **Quién lee la inclinación de hoy**: `ShipBank`, `CockpitBank`, `CockpitCameraMotion`, `Player.ShipRotation` (fantasma), estelas, toberas, luces y sonido.
4. **Quién cuelga de `_ship`** y cambia con ±12° de cabeceo, ±38° de inclinación, 1,1 m adelante y ±0,8 m de altura: focos de los faros y sus manchas, sombra de contacto, humo de daños, retro, cono de vapor, luces de freno.
5. **Aceleración longitudinal**: si ya hay un dato por paso o se saca de la velocidad (2.2).
6. **Curvatura vertical de la pista** en el punto de la nave: si se puede leer (`pista-3d`) o se saca de la velocidad vertical de la superficie.
7. **Impactos** (`BarrierCollision`, `ShipContactSolver`): si ya hay algo que mueva el casco al chocar.
8. **Medida de referencia**: sección 7.

## 2. Reglas comunes

### 2.1 Convenio

- Signos del juego: `g` = `Dynamics.Steer`, de −1 a 1, **positivo a la izquierda**. Inclinación, guiñada y cabeceo positivos: a la izquierda, a la izquierda y **morro arriba**. X a la derecha, Z hacia atrás. **La maqueta usa el giro positivo a la derecha**: ojo al traducir.
- Orden de giro del casco, **YXZ**.
- `v` = km/h reales. `u` = `v` / punta de la nave, con tope 1,25. `S(a; b)` = smoothstep de `v` entre esos km/h.
- `dr` = derrape, de 0 a 1, suavizado con τ 0,16 s.
- `seno(f)` = sin(2π·f·t + fase). La fase sale del número de participante: no hay dos naves a la vez.

### 2.2 Muelle

Todo lo que tiene peso usa el mismo muelle: `vel += ((objetivo − x)·ω² − 2·ζ·ω·vel)·dt`, `x += vel·dt`. Con **subpasos de 1/120 s como mucho**, para que el resultado no dependa de los fps.

- `a` = aceleración longitudinal en m/s², suavizada con τ 0,07 s. **Con el boost activo, `a` = 0**: manda 3.5.
- Todo usa el tiempo de la carrera: la **pausa** lo congela. **Recolocar** y cambiar de nave lo ponen a cero sin salto.

### 2.3 Con el idle

Se suman. El idle ya se apaga entre 40 y 140 km/h y la vida a tope (3.7) entra entre 130 y 380. El vapor, los thrusters y su carga siguen saliendo solo del idle.

## 3. Movimiento del casco (Kody)

### 3.1 Ficha de cada nave: `RideProfile`

Datos puros en el perfil visual, como `IdleProfile`. **Ningún `if` por nombre de nave.** Una nave nueva sin ficha usa la columna «Por defecto».

| Campo | VECTOR | BLADE | HAMMER | Por defecto |
|---|---|---|---|---|
| Carácter | Nerviosa | Seca y precisa | Mucha inercia | — |
| `BankScale` | 1 | 0,92 | 1 | 1 |
| Inclinación `ω` / `ζ` | 10 / 0,50 | 15 / 0,74 | 6,2 / 0,46 | 10 / 0,6 |
| Cabeceo `ω` / `ζ` | 9 / 0,50 | 13 / 0,75 | 5,8 / 0,48 | 9 / 0,6 |
| Morro arriba con gas | 4,6° | 3,2° | 5,6° | 4,5° |
| Morro abajo al frenar | 7,5° | 5,2° | 9° | 7° |
| `YawIn` | 4° | 5° | 3° | 4° |
| `SlideOut` | 0,32 m | 0,16 m | 0,55 m | 0,3 m |
| `Life` | 1 | 0,5 | 0,8 | 0,8 |
| `Suspension` | 1 | 0,7 | 1,4 | 1 |
| `BoostKick` | 1 | 0,85 | 1,25 | 1 |
| `Whip` | 1 | 0,6 | 1,35 | 1 |

Máximos efectivos: 25° / 33° en VECTOR y HAMMER; 23° / 30,4° en BLADE.

### 3.2 Inclinación al girar

- **Giro con respuesta**: `ge` = signo(`g`) × |`g`|^0,65 × smoothstep de |`g`| entre 0 y 0,08. Con giros suaves (los rivales giran así) también se tumba. A fondo no cambia nada.
- **Velocidad**: `f` = (1 − e^(−3,4·`u`)) / (1 − e^(−3,4)), con tope 1. A media velocidad ya da el 85 %; hoy, el 50 %.
- **Máximo** = mezcla(25°; 33°; `dr`) × `BankScale`.
- **Junto al muro**: × (0,55 + 0,45 × smoothstep del hueco entre casco y barrera, de 0,2 a 3 m).
- Objetivo = `ge` × máximo × `f` × muro, con el muelle de inclinación.
- **Tope duro**: máximo × 1,14, para la suma con 3.6 y 3.7. Al llegar, la velocidad del muelle × 0,3.

### 3.3 Morro y deriva

- **Morro hacia dentro**: guiñada hacia `g` × (`YawIn` + 7° × `dr`) × smoothstep de `v` entre 14 y 108 km/h. Muelle `ω` = 1,25 × el de inclinación, `ζ` 0,62. Llega antes que la inclinación: primero apunta y luego se tumba.
- **Deriva hacia fuera**: el casco se va `SlideOut` × |`g`| × (1 + `dr`) hacia el **exterior** de la curva, por S(29; 216). Muelle `ω` = 0,8 × el de inclinación, con su `ζ`.
- **Junto al muro** (v1.1): las dos se multiplican por `m` = smoothstep del hueco entre casco y barrera, de **0,2 a 3 m**. `m` multiplica la **salida** de los dos muelles, no su objetivo, para que no llegue tarde. Pegada al muro, `m` = 0 y el casco dibujado va donde está la colisión. El hueco es el mismo de 3.2, contra la barrera más cercana.
- **En derrape**, `m` multiplica también el vaivén de guiñada de 3.6.

### 3.4 Latigazo

Cuando la **tecla o la orden de giro** (no `g`) pasa al lado contrario con más del 30 %, la nave está inclinada más de **11,5°** hacia el lado viejo y va a más de **90 km/h**:

- impulso de inclinación de **2,2 rad/s × `Whip`** hacia el lado nuevo;
- saltito: **1,15 m/s × `Whip`** hacia arriba en el muelle de 3.8;
- como mucho, uno cada **0,5 s**.

### 3.5 Cabeceo, gas, freno y boost

- **Gas**: morro arriba, `a`/25 × su ángulo. **Freno**: morro abajo, |`a`|/46 × su ángulo. Con el muelle de cabeceo.
- **Avance**: el casco se adelanta `a`/25 × 0,22 m con gas y se retrasa |`a`|/46 × 0,35 m al frenar, con el mismo muelle.
- **En el aire** se suma 1,2 × el ángulo entre la caída y la velocidad (± 11,5°) más 1,1°. La orientación con la pista de `pista-3d` 3.5 no cambia.

**Tirón del boost**, desde que arranca el impulso, todo × `BoostKick`:

| Fase | Altura | Cabeceo | Avance |
|---|---|---|---|
| **Se agacha**, 0 a 0,11 s (cuarto de seno) | baja a −0,16 m | −2,4° | se echa atrás 0,22 m |
| **Sale**, `e` = tiempo desde 0,11 s | −0,16·e^(−e/0,12) | −2,4·e^(−e/0,06) + 6,2·`s`·`q` | atrás 0,22·e^(−e/0,07); adelante 1,35·`s`·`q` |

con `s` = 1 − e^(−e/0,07) y `q` = e^(−e/0,55).

- **Temblor mientras dura** (entra y sale con τ 0,12 s): altura 1,1 cm × seno(23) + 0,7 cm × seno(31); inclinación 0,32° × seno(19) + 0,2° × seno(27).
- El impulso físico **no espera**: la nave ya acelera mientras el casco se agacha.
- Si se cancela frenando, el tirón se corta: lo que quede se va a 0 con τ 0,1 s.

### 3.6 Derrape

Con `dr`, además de más inclinación y más morro hacia dentro:

- inclinación ± 2,6° × seno(1,35) + 1,3° × seno(2,9);
- guiñada ± 1,8° × seno(1,05) + 0,8° × seno(2,3).

### 3.7 Vida a tope

`k` = `Life` × S(130; 380). En el aire y en curva también.

| Eje | Valor × `k` |
|---|---|
| Altura | 7,5 cm × seno(0,83) + 3,5 cm × seno(1,71) + 0,6 cm × seno(16,7) |
| Lateral | 7 cm × seno(0,47) + 3 cm × seno(1,13) |
| Inclinación | 1,1° × seno(0,61) + 0,5° × seno(1,37) + 0,12° × seno(14,3) |
| Cabeceo | 0,45° × seno(0,83) + 0,2° × seno(1,9) |

### 3.8 Suspensión

- `as` = aceleración vertical de la superficie bajo la nave = curvatura del perfil × velocidad², en m/s². Positiva en un valle. En el aire, −6.
- Altura hacia limitar(−0,013 × `as` × `Suspension`; **−0,5; +0,35 m**), con muelle `ω` 7,5 y `ζ` 0,42: **el valle la comprime y la cresta la estira**.
- Cabeceo directo de −0,0011 rad × `as` × `Suspension`, ± 2,9°.
- **Aterrizaje**, con velocidad de caída `c` desde 0,3 m/s: impulso hacia abajo de 0,75 × `c` (máximo 5,5 m/s) y de cabeceo de −0,16 × `c` rad/s (máximo 1,6), × `Suspension`. **Sustituye a `LandingCompression`** en el casco. La sacudida de cámara, el sonido y los efectos del aterrizaje no cambian.
- Tope: **−0,75 m**, con rebote × 0,2.
- La vibración del **piano** (`KerbShake.Hull`) se queda como está y se suma.

### 3.9 Suma y altura mínima

- **Cabeceo total**, suavizado a un máximo de **± 12°**: 12° × tanh(total / 12°).
- **La punta más baja del casco nunca baja de 0,45 m sobre la pista.** Si hace falta, la nave **sube**: hacia arriba con τ 0,035 s, de vuelta con τ 0,16 s.
- Para saber cuál es la punta más baja, cada casco lleva una lista corta de **puntos extremos** (20 a 30): para inclinaciones de −60° a 60° cada 6° y cabeceos de −10°, −4°, 0°, 4° y 10°, el vértice más bajo del `.glb`, sin repetir. Se calcula **una vez, con una herramienta o una prueba**, y se guarda como dato. Tiene que salir de los cascos de ahora, **con las bocas de sustentación**.
- En cada paso solo se recorren esos puntos.

## 4. Cámaras (Kody)

### 4.1 Persecución

Se suma a lo de hoy en `ChaseCamera`: el retraso al girar, la distancia y el FOV con la velocidad, la sacudida y la vibración **se quedan**. `n` = 1 − `dr`: **en derrape, todo lo nuevo de esta tabla se apaga y queda como hoy**, salvo el salto.

| Efecto | Valor | Suavizado |
|---|---|---|
| Se retrasa con gas | + `a`/25 × 1,5 m × `n` | τ 0,28 s |
| Se acerca al frenar | − |`a`|/46 × 1,7 m × `n` | τ 0,28 s |
| Se abre en la curva | 1,5 m hacia el **exterior** × |`g`| × `n` × S(36; 216) | τ 0,38 s |
| Mira hacia dentro | el punto de mira, 2,3 m hacia el **interior** × |`g`| × `n` × S(36; 216) | τ 0,30 s |
| Boost | + 1,1 m de empuje × `n` y + 3° de FOV, sobre los de hoy | los de hoy |
| Salto | la cámara sigue solo el **45 %** de la altura del vuelo | τ 0,20 s |

- **Nunca ladea el horizonte** más de lo que ya hace con el peralte.
- Nunca atraviesa la barrera ni baja de 0,45 m sobre la pista. Si no hay sitio, se recorta la apertura.
- Todo en el Inspector, con un `ChaseLife` general (100 %).

### 4.2 Cabina

| Efecto | Cámara del mundo | Cámara de la cabina 3D |
|---|---|---|
| **Cabeceo** `pc` = **64 %** del cabeceo de 3.9, tope **± 3°**, τ 0,07 s | + `pc` | giro + 0,45 × `pc`; altura − 0,35 m/rad × `pc` |
| **Tirón** `zc` = **32 %** del avance de 3.5, tope **± 12 cm**, τ 0,05 s | + `zc` | + 0,35 × `zc` |
| **Altura y lateral** | **35 %** de los del casco | — |

- La altura de la primera columna **sustituye** al −`drop` de hoy en `_cockpit.Position`.
- **El ladeo de la vista no cambia.** `CockpitBank` sigue saliendo de la inclinación **de antes**: `ShipBank.Target` con 25° y 20°, sin rebote ni latigazo. No se le pasa la nueva.
- El FOV, el empuje, el balanceo, el contragiro y la vibración de hoy se quedan.
- Todo lo de la tabla × **COCKPIT SHAKE**.
- El HUD de vueltas, tiempos y posición no se mueve.

## 5. Lo que depende del casco

### 5.1 Rivales

El mismo `RideMotion`, con la orden de su piloto, su velocidad y su ficha, en lugar de `_bank.Angle` en `RivalShip.ApplyTransform`. Sin versión reducida: son cuentas, no dibujo.

### 5.2 Fantasma

- Graba la rotación de la nave dibujada (`Player.ShipRotation`). Se le da la de esta spec **sin idle, sin temblor del boost y sin los senos de más de 10 Hz**.
- El **formato no cambia** y los fantasmas viejos se ven como siempre. La altura y el avance del casco no se graban.

### 5.3 Efectos

- **Faros**: sus focos reales y las manchas del suelo usan la pose del cuerpo, **sin** este movimiento. Si no, al frenar el haz caería al suelo y daría tirones.
- **Estelas, toberas, humo, retro y halos** siguen al casco: es lo que más viste.
- **Sombra de contacto**: como con el idle, solo en horizontal.
- **Atravesable, menú, selector, holograma y naves de prueba**: el menú y el selector, sin movimiento. Las de prueba, sin él.

## 6. Arquitectura

| Pieza | Tipo | Qué hace |
|---|---|---|
| `RideProfile` | Datos | Ficha de la nave (3.1) |
| `RideInput` | Datos | Lo que entra: giro, orden, velocidad, `a`, derrape, boost, `as`, vuelo, caída, hueco al muro |
| `RideMotion` | Pura | Todo lo de la sección 3. `Update`, `Reset`. Da una `RidePose` |
| `RidePose` | Datos | x, y, z, inclinación, cabeceo, guiñada. Con y sin temblor (5.2) |
| `Spring` | Pura | El muelle de 2.2, si no hay ya uno |
| `HullClearance` | Pura | Puntos extremos y altura mínima (3.9) |
| `ChaseCameraLife` | Pura | 4.1 |
| `CockpitRide` | Pura | 4.2 |

- `Player` y `RivalShip` solo juntan los datos y aplican la pose.
- `ShipBank` se queda **solo** para la cabina. `LandingCompression` se retira si nadie más la usa.
- Grupo **«Ride»** en el Inspector del `Player`, que usan también los rivales: `RideAmount` (100 %), inclinación al girar (25°) y en derrape (33°), y rebote, cabeceo, boost, vida y suspensión (100 % cada uno). Los valores validados pasan al código.
- `RideAmount` a **0** deja el juego como hoy, para comparar.
- Sin basura por frame.

## 7. Rendimiento

- Se mide con 8 naves en carrera, en persecución y cabina, a 1600 × 900, sin vsync, encendiendo y apagando `RideAmount` en la misma carrera.
- **Objetivo**: **+0,1 ms** de media como mucho y ningún pico nuevo.

## 8. Pruebas

### Automáticas (Texter)

Los márgenes salen de medir la maqueta con estos valores.

1. **Girar a fondo a tope**: VECTOR y HAMMER se asientan en 25° ± 2°; BLADE, en 23° ± 2°. El pico no pasa de 28,5° y 26,3°.
2. **Derrape**: el pico no pasa de 37,7° (VECTOR, HAMMER) ni de 34,7° (BLADE).
3. A media velocidad, el objetivo es el **85 %** (± 1) del máximo.
4. BLADE rebota menos que VECTOR, y HAMMER tarda más en llegar que las dos.
5. **Latigazo**: salta al cambiar de lado con más de 11,5° y 90 km/h; no salta por debajo, ni dos veces en 0,5 s.
6. **Gas a fondo desde parado**: morro arriba entre 3° y 6,5°. **Frenada a fondo desde la punta**: morro abajo entre 5° y 9,5°, y HAMMER > VECTOR > BLADE.
7. **Boost**: primero baja y luego avanza entre 0,7 y 1,2 m; en 3 s vuelve a menos de 5 cm.
8. **Altura mínima**: en 60 s con órdenes al azar, la punta más baja no baja de **0,35 m** en ninguna nave.
9. Cabeceo total siempre dentro de ± 12°. Valores siempre finitos.
10. **Mismos resultados a 60, 144 y 240 fps** (± 0,5° y ± 2 cm).
11. `delta` 0: no cambia nada. `Reset`: sin saltos.
12. **Cámara**: en derrape completo, la persecución es la de hoy, salvo el salto. Con `ChaseLife` 0, idéntica.
13. **Cabina**: cabeceo dentro de ± 3° y tirón de ± 12 cm. COCKPIT SHAKE a 0: nada nuevo. `CockpitBank` da **lo mismo que antes** con las mismas órdenes.
14. **La física no cambia**: el simulador de equilibrio da los mismos tiempos.
15. Con `RideAmount` 0, la pose es la de hoy.
16. Una nave **de prueba** sin ficha usa los valores por defecto.
17. Fantasma: mismo formato, y uno viejo se carga igual.
18. **Junto al muro** (v1.1): con un hueco de 0,2 m o menos, la guiñada de 3.3 y 3.6 y la deriva valen 0, girando a fondo y en derrape. Con 3 m o más, valen lo de siempre.

### Manual (Quax y el usuario)

1. Curvas enlazadas a tope, A y D a toques y mantenidas: se tumba con golpe y da el latigazo. **No se pone de lado.**
2. La misma curva con las tres naves: se nota cuál es cuál.
3. Frenada fuerte desde la punta, en persecución, orbital (F4) y cabina.
4. Boost parado, a media velocidad y a tope. Boost cancelado con S.
5. Derrape largo: cola suelta, y la cámara como siempre.
6. Recta larga a tope: viva, sin que parezca un fallo ni un temblor.
7. Cresta, valle y peralte en los circuitos de prueba. Aterrizaje fuerte: hunde y rebota sin tocar el suelo.
8. Pegado a la barrera por los dos lados, girando hacia ella: el ala no se mete en el muro más que hoy.
9. **Tres vueltas seguidas en cabina: que no maree.** Después, con COCKPIT SHAKE a 0.
10. De noche con las largas: el haz no da tirones al frenar.
11. Parrilla y GO: del idle al movimiento, sin salto. Frenar hasta parar: vuelve el idle.
12. 7 rivales delante, en curva y en frenada.
13. Dentro del túnel: la cámara no atraviesa nada.
14. Pausa, recolocación, F10 y TIME TRIAL con un fantasma viejo y uno nuevo.

## 9. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** | Sección 1. Informe, sin commit | Allan |
| **1 · Inclinación** | 2, 3.1 a 3.4, 3.6 y 3.9, en tu nave. Faros (5.3). **0.50.0** | Kody → Texter → Quax |
| **2 · Peso** | 3.5, 3.7 y 3.8 | Kody → Texter → Quax |
| **3 · Cámaras** | Sección 4 | Kody → Texter → Quax |
| **4 · Rivales y cierre** | 5.1, 5.2, medida y valores definitivos | Kody → Texter → Quax |

Entre las etapas 1 y 3, la cámara y la cabina se ven como hoy: la altura de cabina sigue con el −`drop`.

## 10. Fuera de esta spec

- **Colisión ajustada al casco**: es la siguiente. Inclinada 25°, VECTOR queda unos 25 cm más estrecha por lado; la colisión sigue sin saberlo.
- **Velocidad, giro y frenada** (los grados por segundo): bloque D. Si suben, hay que revisar los 25 y 46 m/s² de 3.5 y los umbrales de velocidad.
- **Choques**: que un golpe mueva el casco. `RideMotion` queda listo para recibir impulsos, pero no se añaden.
- Que el daño cambie el movimiento en marcha.
- Alerones y flaps móviles (descartados).
- Rastro según la ambientación y color de la estela según la pintura.

## 11. Al cerrar

- `docs/historial.md`: valores finales, lo que se aparta de la spec y las trampas.
- `docs/arquitectura.md`: las clases de la sección 6 y una línea en «Cómo añadir una nave nueva» con `RideProfile` y los puntos extremos.
- `CLAUDE.md`: versión y última spec.
