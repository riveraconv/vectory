# VECTORY — Spec: Naves 12 · Choques espectaculares

Versión 1.0 · 2026-12-30 · Estado: **cerrada (0.52.3)**. El umbral del siniestro quedó en **220 km/h**, no en 180 (decisión del usuario); lo demás que se aparta, en `docs/historial.md`

> **En nivel 3 de daños, tu nave se destruye** con un golpe fuerte o un siniestro (`docs/naves-13-destruccion.md`, 2, desde la 0.53.2): ahí no hay trompo, siniestro ni puntos. Cambia lo que dicen 6 y 7.

Bloque E de la **mejora de la nave**. Hoy un golpe aparta la nave y le quita velocidad, pero entre naves no la gira, y contra el muro el morro **salta en un solo paso**. Desde esta spec, cada golpe **gira la nave según dónde le den**, el casco **acusa el peso**, los golpes fuertes acaban en **trompo** y, muy de vez en cuando, hay un **siniestro**: salto, vuelta de campana y caída de panza.

- **Maqueta**: `designs/naves-choques.html` («VECTORY · Choques espectaculares»), aprobada, con lo elegido puesto. Diez pruebas y conducción libre. Con **T** se compara HOY y NUEVO.
- **Funciones de referencia**: `blow`, `rot`, `hitWallN`, `spinStep`, `glide`, `resp`, `ride`, `camera`, `kick`, `kickStep`, `marks`, `skid`, `hitFx`, `boom`, `whoosh`; los valores, en `NW`.
- **Orden de mando**: **1) esta spec, 2) la maqueta**. Si algo no cuadra, el agente avisa antes de seguir. La conducción, el circuito, los guiones de las pruebas y las luces de ambiente de la maqueta son aproximados y **no** son parte de la spec.
- **Se apoya en**: `naves-9-colision`, `naves-8-movimiento`, `rivales-3-contacto`, `rivales-4-personalidades`, `danos`, `efectos-1-choques`, `efectos-2-derrape`, `sonido-8-choques` y sus apartados del historial.
- **Va justo después de cerrar `naves-9-colision`**, antes que `naves-10` y `naves-11`. Rama `feature/crash-reactions`, desde `develop`. Versión: la siguiente **minor** en la etapa 1; el tercer número sube en las siguientes.
- **Sin Blender.**

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Trompo | **Solo con golpes fuertes** |
| Siniestro | **Sí, muy raro** |
| Trozos de casco | **No** |
| Luz y lo demás | Sí |
| Recolocación | **Ninguna.** La nave se puede quedar mirando hacia **cualquier dirección** |
| Maqueta | Aprobada con sus valores |

### 0.2 Propuestas de esta spec (el usuario las puede cambiar)

- En cabina, el trompo **se ve desde dentro**. En el siniestro, la cámara sale fuera.
- El trompo deja **marcas incandescentes** en la pista.
- **Daño del siniestro**: 6 puntos (7). No está en la maqueta.
- El trompo y el siniestro **cortan el boost en marcha**. Un golpe que no acaba en trompo, no, como hoy.
- El soplo de aire del trompo (10.2): su volumen se ajusta de oído en el juego.

### 0.3 Lo que cambia de specs anteriores

- `rivales-3-contacto` 3.3 y 14: el choque **sí** gira el morro, y el trompo corta el boost.
- `barreras-y-colisiones` 4 y `naves-9-colision` 4.1: en medios y fuertes de lado, el morro ya no pasa a −`a`/2, y cambian el rebote y la pérdida. El «de frente» gana una condición (4.2).
- `barreras-y-colisiones` 6: la sacudida de los golpes pasa a ser un golpe de cámara con dirección (9.2).

### 0.4 Lo que no cambia

Umbrales de nivel (30 y 90 km/h), papeles, esperas de 0,3 s, tolerancia de 0,1 s, desenganche, contornos y piezas, empujón y pérdidas **entre naves**, corrección de 1 s, roces, atravesables al terminar, arañazos y hollín (`HullWear`). **Todas las naves pesan y giran igual.** Sin destellos a pantalla completa.

## 1. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. **Orden del paso**: dónde se aplica el giro de un golpe de muro (`AfterMove`) y de uno entre naves (`ApplyShipContact`) para que cuente una sola vez y antes del paso siguiente.
2. **Velocidad del motor**: `ShipDynamics.Speed` nunca es negativa y el agarre lleva la velocidad real hacia el morro. Confirmar que el trompo cabe como estado propio (5) sin tocar la conducción normal ni el derrape. `LimitSlip` no puede actuar en trompo ni al recuperar el agarre de un golpe: recortaría el ángulo a 60°.
3. **Quién da por hecho que la nave mira hacia delante**: `BarrierCollision`, `WallExit`, `EngineLimit`, `ClearLine`, `Slipstream`, `AutopilotDriver`, vueltas y checkpoints, sentido contrario, radar, `ApplyTrackSurface`.
4. **Despegue forzado**: cómo levantar una nave con `ShipVertical` a una velocidad dada (6), y qué efectos de salto y aterrizaje salen hoy solos y hay que callar en el siniestro.
5. **Fantasma**: qué graba (`Player.ShipRotation`, `SteadyRoll`, altura) y si una vuelta de campana entera se ve bien al reproducirla.
6. **Cámara exterior**: quién más usa el rumbo de `ChaseCamera`, y cómo salir de la cabina y volver sin cambiar la cámara elegida por el jugador.
7. **Luces**: si `BarrierFlashLights` sirve de base para una luz que siga al punto de contacto. Cuántas hacen falta sin crear ninguna en carrera.
8. **Marcas del derrape**: si el sistema de `efectos-2` admite otra emisión con otra vida y otro color.
9. **Medidas de partida**, para comparar: `BalanceRunner` completo, y 64 carreras simuladas de `circuit_01` (golpes medios y fuertes, contra el muro y entre naves, atascos y carreras acabadas). Además, **cuántos golpes pasan de 180 km/h y no son de frente**: es la frecuencia del siniestro.

## 2. Reglas comunes

- `a` = ángulo del morro contra el muro. `v` = velocidad real. `cl` = velocidad de choque: la perpendicular al muro o la de cierre entre naves.
- Ejes de la nave: **x** a la derecha y **f** hacia el morro. **Giro positivo, a la izquierda**, como en el juego. **La maqueta lo usa positivo a la derecha**: ojo al traducir.
- `ω` = giro que deja el golpe, en rad/s, aparte del timón. **Gira el morro sin tocar la velocidad real.**
- Todo vale para tu nave y los rivales, en RACE y en TIME TRIAL. La pausa lo congela. `PlaceAt`, RESTART y F10 lo ponen a cero.
- Mismos resultados a cualquier fps y con el mismo orden de entradas.

## 3. El giro del golpe (Kody)

### 3.1 Momento

En cada golpe **medio o fuerte que cuenta**, y en cada nave que lo recibe:

- `r` = (x; f) del **punto de contacto**: contra el muro, el punto del casco que toca (`BarrierTouch`); entre naves, `ContactPoint`.
- `F` = impulso recibido, en m/s: lo que cambia su velocidad por la normal, más el **rozamiento** del golpe (3.2).
- `Δω` = −(f·Fx − x·Ff) / **5,5** × (1 − `front`), con `front` de 4.2 (entre naves, 0). El 5,5 es la inercia, en m², igual para todas.
- **Tope suave**: `Δω` = tope × tanh(`Δω` / tope).

| | Tope |
|---|---|
| Medio | 3,1 rad/s |
| Fuerte | 6,8 rad/s a 90 km/h de choque → 9,2 a 180 |
| Siniestro | 10 rad/s, y nunca menos de 8 |

- **Suma**: `ω` nuevo = `ω` anterior × 0,3 (0,6 si ya iba en trompo) + `Δω`, sin pasar del tope. En siniestro, solo `Δω`.

### 3.2 Rozamiento del golpe

Solo cuenta para el giro; la velocidad la llevan las pérdidas de siempre.

- **Muro**: contra la marcha a lo largo del muro, el 22 % del impulso, sin pasar de esa velocidad.
- **Entre naves**: por la tangente, la mitad de la velocidad relativa en esa dirección, con tope del 18 % del impulso. Signo contrario en cada nave.

### 3.3 Qué pasa después

| Golpe | Resultado |
|---|---|
| **Medio** | La nave **se cruza**. Nunca es trompo |
| **Fuerte**, con \|`ω`\| > 3 rad/s | **Trompo** (5) |
| **Fuerte**, con menos | Se cruza |
| Desde 180 km/h y `front` < 0,3 | **Siniestro** (6) |

**Cruzada**: el timón sigue funcionando.

- `ω` se frena × e^(−4,5·t). Girando **contra** `ω`, 8,5 en vez de 4,5: el contravolante se nota.
- **Agarre lateral** × `gk`: baja a **0,3** en un medio y a **0,12** en un fuerte, y sube 1 por cada **1,1 s** hasta 1. Mientras `gk` < 1 no hay tope de deslizamiento.
- En la maqueta, un medio cruza unos **15 a 30°** y el fuerte de lado contra el muro, **6 o 7° por paso** de 1/60 s como mucho. Hoy da 28° de golpe.

## 4. Contra el muro (Kody)

### 4.1 De lado

| | Hoy | Desde esta spec |
|---|---|---|
| Rebote, medio / fuerte | 0,4 / 0,5 | **0,14 / 0,175** |
| Pérdida a lo largo, medio / fuerte | 20 % / 45 % | **12 % / 30 %** |
| Morro | Pasa a −`a`/2 en un paso | **No se toca**: lo gira `ω` |

- Pierde menos en el golpe porque lo demás lo pierde girando y raspando.
- **Roce**: el 30 % de enderezado al entrar se reparte con τ **0,1 s** en lugar de saltar. El resto, igual.
- En trompo o con `gk` < 0,5, el roce quita **30 km/h por segundo**, sin el 4 % de entrada, dé donde dé el casco.

### 4.2 De frente

`front` = smoothstep entre 35° y 70° del **menor** de dos ángulos: el del morro contra el muro y el de **la velocidad** contra el muro.

Sin esto, una nave que gira pegada al muro y le da de lado cuenta como frontal, pierde el 90 % y se queda clavada.

El golpe de frente de `naves-9` 4.1 (rebote 0,08; pérdidas 75 % y 90 %) y la salida de 4.2 **no cambian**. `WallExit` no actúa durante el trompo.

## 5. Trompo (Kody)

La nave resbala casi sin agarre mientras gira.

- **Mandos**: gas, freno, derrape y boost no hacen nada. **A y D** suman ±2,4 rad/s² a `ω`: ayudan a pararlo o lo alargan.
- **Giro**: `ω` pierde 3,2 + 0,5·|`ω`| rad/s por segundo. Tocando el muro, además × e^(−1,2·t). En el aire, el frenado y los mandos al 30 %.
- **Velocidad**: conserva su dirección y pierde 10 + 9·s m/s por segundo, con s = parte de la velocidad que va de lado (0 a 1). En el aire, 1,5.
- **Motor**: su velocidad es la real hacia el morro, nunca menos de 0.
- **Boost**: se corta el impulso en marcha. La carga gastada no vuelve; la recarga sigue.
- **Fin**: |`ω`| < 1 rad/s o cambio de sentido, en el suelo. Entonces `ω` = 0 y `gk` = **0,05**.
- **Corrección de 1 s**: activa durante todo el trompo y 1 s después.

**Cómo acaba**: mirando hacia donde caiga, **sin ninguna ayuda** que la enderece. Desde ahí:

- Con gas, sale hacia donde mira el morro, mientras recupera el agarre.
- Si va hacia atrás respecto al morro, esa velocidad se pierde: con gas a 42 m/s por segundo y sin él, a 16.
- En sentido contrario se conduce como siempre: el jugador se da la vuelta él.

En la maqueta, un trompo dura entre 0,6 y 2,1 s y gira de 70° a algo más de una vuelta.

## 6. Siniestro (Kody)

**Cuándo**: golpe fuerte a **180 km/h de choque o más**, con `front` < 0,3 y sin otro siniestro en curso. Contra el muro o entre naves; entre naves, **las dos**.

1. **Salto**: despega a **9,3 m/s** hacia arriba con la gravedad del juego (14 m/s²). Sube unos 3,1 m y tarda 1,33 s en caer.
2. **Vuelta de campana**: una vuelta entera sobre su eje largo durante ese salto, hacia el lado contrario al golpe, con curva smoothstep. Además cabecea ±0,16 rad. Es **solo del casco dibujado**.
3. **Trompo** a la vez: las reglas de 5, con `ω` entre 8 y 10.
4. **Caída**: pierde un 14 % de velocidad, bota a **3,7 m/s** y vuelve a caer con otro 14 %. Después sigue el trompo en el suelo hasta que acabe.

- **No elimina** y no recoloca. Cuesta tiempo y daño.
- En el aire **no se atraviesa la barrera**, y otras naves pasan por debajo si hay más de 1,5 m de diferencia, como hoy.
- No suma el aterrizaje normal (efectos, sonido ni pérdida): lleva lo suyo (8 y 10).
- La **altura mínima** del casco de `naves-8` 3.9 sigue mandando, contando la altura del vuelo.
- **Muy raro**: ver 12. El umbral es un parámetro (`WreckSpeed`).

## 7. Daño

| Golpe | Muro | Embiste | Recibe | Mutuo |
|---|---|---|---|---|
| Medio | 1 | 1 | 0 | 1 |
| Fuerte, con o sin trompo | 3 | 3 | 1 | 3 |
| **Siniestro** | **6** | **6** | **3** | **6** |

- Sustituye a los puntos del fuerte, no se suman. Con 6 puntos, una nave sana pasa a daño 2.
- Solo en RACE. Arañazos: el siniestro cuenta como un fuerte.

## 8. Peso del casco (Kody)

Solo en el casco dibujado. `RideMotion` gana **`AddImpulse(altura, cabeceo, inclinación)`**, con **tres muelles propios** que se suman al resultado: así no los recortan los topes de `naves-8`. `naves-10` usará el mismo.

| Eje | Impulso | Muelle ω / ζ |
|---|---|---|
| Inclinación: **el lado golpeado se levanta** | \|Fx\| × 0,17 rad/s, tope 4,6 | 9 / 0,28 |
| Cabeceo: si el golpe frena, **morro abajo**; si empuja, arriba | \|Ff\| × 0,09 rad/s, tope 2,6 | 9 / 0,32 |
| Altura: salta | 1,8 m/s medio · 3,6 fuerte · 0 siniestro | 6,5 / 0,36 |

- **Ladeo al resbalar**: con trompo o `gk` < 1, en el suelo, 13° × velocidad de lado / 55 m/s (tope 13°), con τ 0,12 s. Se levanta el lado hacia el que resbala.
- Durante el trompo no actúan el latigazo ni el ladeo por giro.
- La altura mínima de 0,45 m sigue mandando.
- Subpasos como los demás muelles de `RideMotion`.

## 9. Cámaras (Kody)

### 9.1 Trompo y siniestro

**Persecución**

- En trompo **mira hacia donde va la nave**, no hacia el morro (τ 0,3 s). Por debajo de 6 m/s, se queda donde está.
- Al acabar vuelve detrás del morro poco a poco: el retraso baja de 0,55 s al de siempre en 1,7 s. Tras un golpe sin trompo, igual, pero empezando a media vuelta de ese recorrido.
- **Siniestro**: se aleja un 50 % y sube 0,12 rad. Entra con τ 0,3 s y sale con 0,7.
- Nunca atraviesa la barrera ni la pista.

**Cabina**

- **Trompo, dentro**: la cabeza se adelanta al giro, 0,05 × `ω`, tope ±0,5 rad, τ 0,1 s. Se aplica a las dos cámaras, la del mundo y la de la cabina 3D.
- Del peso del casco llega el 45 % del cabeceo (tope 0,06 rad) y el 30 % de la inclinación (tope 0,07).
- **Siniestro**: corta a la cámara de persecución y vuelve a la cabina **0,7 s** después de que acabe. No cambia la cámara elegida.
- Opción **`CockpitSpinOutside`** en el Inspector, apagada: el trompo también se ve desde fuera, con 0,5 s de vuelta. Es el plan B si en el juego marea.

### 9.2 Golpe de cámara

Sustituye a la sacudida de 25 Hz **solo en los golpes de tu nave**. La del aterrizaje, el piano y la vibración se quedan.

- Un muelle por eje del mundo (ω 24, ζ 0,3) que recibe un impulso **contra el golpe**, hacia donde iba la nave, más un 25 % hacia arriba.

| | Medio | Fuerte | Siniestro |
|---|---|---|---|
| Impulso | 10,8 m/s | 27 m/s | 41,4 m/s |
| Giro sobre la vista (ω 20, ζ 0,3) | 0,7 rad/s | 1,5 rad/s | 1,5 rad/s |

- **En cabina**, el 10 % del desplazamiento y la mitad del giro; la cabina 3D se mueve el 35 % de eso.
- Cada caída del siniestro da **9 m/s** hacia abajo.
- **COCKPIT SHAKE** regula lo de cabina, también lo de 9.1 que viene del casco. A 0, nada. El giro de la cabeza no.

## 10. Efectos y sonido (Kody)

### 10.1 Efectos

Chispas, destello, onda y humo de `efectos-1` se quedan como están en medios y fuertes. Se añade:

| Qué | Detalle |
|---|---|
| **Luz del golpe** | Naranja cálido `#FF9A3C`, en el punto de contacto y separada 1,7 m de él, sin sombra, alcance 34 m, se apaga con τ 0,12 s. Fuerza relativa: medio 1,3, fuerte 2,5, siniestro 3,6. **Contra el muro, × 0,45**: con más, la barrera se quema en blanco. Alumbra pista, barrera y cascos |
| **Siniestro, al golpear** | 420 chispas de hasta 20 m/s, destello de 6 m y 0,34 s, y 22 bocanadas de humo |
| **Siniestro, en el aire** | 45 bocanadas por segundo que se quedan atrás |
| **Siniestro, al caer** | Chispas bajo la panza durante 0,45 s: 900 por segundo, bajando a 0 |
| **Raspar en trompo contra el muro** | 420 chispas por segundo en lugar de 140 |
| **Marcas del trompo** | Dos, a ±0,72 × semiancho y 2 m por detrás del centro, de 15 cm de ancho, pegadas a la superficie. Al rojo vivo al nacer, se enfrían en medio segundo y se apagan en **6 s**. Salen en trompo, o cruzada con `gk` < 0,75 y más de 9 m/s de lado. En el aire se cortan |

- La luz la llevan tu nave y los rivales, con un grupo **fijo** creado al montar la carrera. Sustituye a la de `BarrierFlashLights` en medios y fuertes; en roces, la de hoy.
- El valor de energía en Godot se ajusta **con la maqueta al lado**. El criterio es que el golpe se note en la pista sin quemar la barrera ni blanquear la pantalla.
- **PARTICLES** como en `efectos-1`: 25 / 50 / 100 % de chispas y humo. Luz y marcas no cambian.

### 10.2 Sonido

- **Golpes**: los de `sonido-8`, sin tocar. El siniestro usa el fuerte de su tipo, a velocidad × 0,86 y volumen × 1,35.
- **Cada caída del siniestro**: el aterrizaje fuerte de `sonido-7`, a 0,9 de volumen (rivales, 0,5).
- **Aire del trompo** (nuevo): sopla cuando la nave va de lado. `q` = parte de la velocidad que va de lado; `s` = mín(1; `v` / 60 m/s); `k` = 1 en trompo o siniestro, 0,35 cruzada con `gk` < 0,8.
  - Ruido blanco por paso banda de 320 + 900·`q`·mín(1; `v`/80) Hz (Q 0,8), ganancia `k`·`s`·(0,08 + 0,5·`q`²), τ 0,03 s.
  - Ruido marrón por paso bajo de 240 Hz, ganancia 0,5·`k`·`s`·`q`, τ 0,04 s.
  - Volumen aparte (`SpinAirVolume`): **se ajusta de oído del usuario** en la etapa 4.
- Todo pasa por la distancia, el lado, el filtro de cabina, el túnel y la pausa. En rivales, el aire solo suena en los 3 más cercanos.

## 11. Los rivales (Kody)

La física es la misma. Lo nuevo es que **sepan salir**:

- **En trompo o siniestro**: sueltan todo. Se cortan el duelo, el error de conducción y el boost.
- **Mirando hacia atrás**: hoy el piloto apunta con el seno del ángulo, así que cerca de 180° casi no gira, y sigue acelerando. Con el punto de mira a más de **75°** del morro, gira **a fondo** hacia el lado más corto. A 180°, hacia el centro de la pista. Mantiene el lado hasta bajar de 75°.
- **Velocidad mientras se da la vuelta**: entre 36 y 60 km/h. Parado no puede girar.
- Contra el muro usa la salida de `naves-9` 4.2.
- **Los demás**: una nave en trompo es tráfico lento. No la siguen ni la esperan: `ClearLine` la esquiva con su velocidad real **a lo largo de la pista**, que puede ser 0 o negativa.
- El piloto de F7 usa la misma recuperación.
- Conduciendo normal, las órdenes son **idénticas** a las de antes.

## 12. Equilibrio y frecuencia

- Al cerrar las etapas 1, 2 y 3: `BalanceRunner` y las 64 carreras, comparadas con el inventario. **VECTOR gana S4 por muy poco**: si algo se mueve, se avisa con los datos y **no se toca ningún número** de las naves.
- **Todas las carreras acaban**, y ningún rival pasa más de 3 s seguidos atascado ni más de **8 s** en volver a ir hacia delante.
- **Siniestro muy raro**: objetivo, **como mucho 1 cada 10 carreras** contando a los 7 rivales. Si sale más, se avisa con los datos antes de subir el umbral.
- **Trompos** por carrera: se apuntan. No hay objetivo, decide el usuario jugando.
- **TIME TRIAL**: los récords no se borran. Un golpe de lado cuesta ahora distinto; se apunta cuánto.
- **Rendimiento**: 8 naves juntas en la salida, con golpes. Objetivo, **+0,2 ms** por frame como mucho y **ningún pico nuevo**, tampoco en el primer golpe de la primera carrera. Los shaders se precalientan al cargar.
- Sin basura por paso, y sin crear luces ni cambiar de shader en carrera.

## 13. Arquitectura

| Pieza | Tipo | Qué hace |
|---|---|---|
| `CrashSettings` | Datos | Todos los valores de 3 a 6 |
| `CrashImpulse` | Datos | Punto, impulso en ejes de la nave, `cl`, nivel y `front` |
| `CrashSpin` | Pura | Momento, topes y qué toca: cruzada, trompo o siniestro (3) |
| `SpinState` | Pura | `ω`, `gk`, trompo y siniestro de una nave (3.3, 5, 6) |
| `BarrierCollision`, `ContactResponse` | Puras | Dan el `CrashImpulse`. Dejan de girar el morro en golpes |
| `ShipDynamics` | Pura | El paso de trompo y el agarre `gk` |
| `ShipVertical` | Pura | `Launch(velocidad)` |
| `RideMotion` | Pura | `AddImpulse`, ladeo al resbalar y vuelta de campana |
| `CrashCamera` | Pura | 9.1 y 9.2 |
| `CrashLightPool`, `SpinMarks` | Nodos | 10.1 |
| `SpinAirVoice` | Pura | 10.2 |
| `SpinRecovery` | Pura, en `Autopilot/` | 11 |

- **Ningún `if` por nombre de nave.** Una nave nueva no necesita nada: todo sale de su contorno.
- Grupo **«Choques»** en el Inspector del `Player`, que usan también los rivales y el simulador: `CrashSpinAmount`, `CrashWeight`, `CrashCameraKick`, `CrashLight` (100 % cada uno), `WallBounce` (35 % de los rebotes 0,4 y 0,5) y `WreckSpeed` (180 km/h). Los validados pasan al código.
- **F9**: interruptor **`CRASH`**. Apagado, los golpes son los de `naves-9`, para comparar; no se guarda. Columnas `SPN` (trompos) y `WRK` (siniestros) por nave.
- **Depuración**: una tecla libre fuerza sobre tu nave un trompo y, con Mayúsculas, un siniestro. Solo en `OS.IsDebugBuild()`. El inventario dice cuál.

## 14. Pruebas

### Automáticas (Texter)

**Giro**
1. Golpe en la esquina trasera derecha empujando a la izquierda: el morro gira a la **derecha**. En la delantera derecha, a la izquierda. Con el impulso por el centro, no gira (± 0,05 rad/s).
2. Espejo: el mismo golpe por el otro lado da el mismo giro con signo contrario.
3. Medio con el impulso y el brazo máximos: nunca trompo y |`ω`| ≤ 3,1.
4. `ω` gira el morro sin cambiar la velocidad real (± 0,01 m/s).
5. Contravolante: la cruzada acaba con menos ángulo que sin tocar nada.

**Muro**
6. De lado a 114 km/h de choque: el morro no cambia más de **10°** en ningún paso de 1/60 s. Rebote de 0,175.
7. **Girando junto al muro**, con el morro a 80° y la velocidad casi paralela: `front` < 0,1 y no pierde el 90 %.
8. De frente, las pruebas 9 a 13 de `naves-9` siguen pasando.

**Trompo**
9. Todo trompo acaba en menos de **4 s**, en las tres naves, de 90 a 180 km/h de choque.
10. Al acabar mirando hacia atrás, con gas: velocidad siempre finita, y a los 2 s va hacia donde mira el morro.
11. El rumbo final es el que deja el giro: ninguna regla lo endereza.
12. Con el boost en marcha, el trompo lo corta. Una cruzada, no.
13. Con gas a fondo durante el trompo, la velocidad del motor no sube.

**Siniestro**
14. A 179 km/h, no. A 180, sí. A 300 de frente, no.
15. Sube 3,1 m (± 0,1), da **una** vuelta exacta y acaba derecho (± 1°). Dos caídas.
16. En el aire no atraviesa la barrera. Otra nave pasa por debajo sin contacto.
17. Daño de la tabla de 7, sin sumar también el del fuerte.

**Resto**
18. La punta más baja del casco no baja de **0,25 m** en ningún golpe.
19. Mismos resultados a 60, 144 y 240 fps en cámara y casco (± 0,5° y ± 2 cm).
20. **Rival colocado a 180°, a 90° y contra el muro**: va hacia delante en menos de 8 s.
21. Sin contactos (ni golpes ni roces), física y órdenes de la IA **idénticas** a las de antes, bit a bit.
22. Con `CRASH` apagado, todo como en `naves-9`.
23. `delta` 0: no cambia nada. RESTART en pleno siniestro: nave limpia.
24. COCKPIT SHAKE a 0: sin golpe de cámara en cabina.
25. `The_definitions_pass_the_mandatory_rules_in_circuit_01` pasa.

### Manual (Quax y el usuario)

1. Las diez pruebas de la maqueta, repetidas en el juego, con la maqueta al lado.
2. Muro de lado, medio: se cruza, raspa y **se corrige con contravolante**. No es frustrante.
3. Muro de lado, fuerte: trompo. Se entiende qué ha pasado y se sale con gas.
4. Quedarse mirando hacia atrás y darse la vuelta, en recta, en curva y en el túnel.
5. Un rival te da en la esquina: medio y fuerte. Dárselo tú a él: se recupera solo.
6. **Trompo en cabina, tres seguidos: ¿marea?** Si sí, `CockpitSpinOutside`.
7. Siniestro con la tecla: persecución, cabina, orbital (F4), en peralte, en cresta y **dentro del túnel**: la cámara no atraviesa nada.
8. Salida con los 8 y primera curva: golpes, pero no un atasco.
9. Las tres naves: el mismo golpe se ve distinto por la forma, no por el peso.
10. Luz de los golpes en las 5 ambientaciones: se nota y no quema.
11. Marcas del trompo en recta, piano y peralte: pegadas a la pista.
12. Una carrera entera normal: los choques **sorprenden, no cansan**.
13. TIME TRIAL: trompo con el fantasma grabando. Al reproducirlo se ve bien.
14. Pausa en pleno trompo y en pleno siniestro. PARTICLES en LOW.
15. Sonido: el aire del trompo acompaña y no tapa el golpe.

## 15. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** | Sección 1. Informe, sin commit | Allan |
| **1 · Giro y peso** | 2, 3, 4 y 8. Los fuertes solo cruzan | Kody → Texter → Quax |
| **2 · Trompo** | 5, 11 y la cámara de trompo de 9.1 | Kody → Texter → Quax |
| **3 · Espectáculo** | 9.2 y lo de 10.1 que no es del siniestro | Kody → Texter → Quax |
| **4 · Siniestro, sonido y cierre** | 6, 7, 10.2, lo que queda de 9 y 10, medidas y valores definitivos | Kody → Texter → Quax |

El trompo y la recuperación de los rivales van **en la misma etapa**: sin ella, un rival cruzado puede no volver nunca. El siniestro va el último para poder quitarlo sin tocar lo demás.

## 16. Fuera de esta spec

- Trozos de casco y piezas sueltas (descartado).
- Recolocación o ayuda para enderezarse (descartado).
- Eliminación, abandono o reparación.
- Masa o inercia distinta por nave.
- Marcha atrás.
- Colisión con la inclinación del casco o en 3D completa.
- Repetición o cámara lenta de los choques: la de la maqueta es solo para mirar.
- **Velocidad** (bloque D): si sube, hay que revisar los 90 y 180 km/h y los topes de 3.1, en proporción a la punta.

## 17. Al cerrar

- `docs/historial.md`: valores finales, lo que se aparta de la spec, la frecuencia medida de trompos y siniestros, y las trampas.
- `docs/arquitectura.md`: las clases de 13.
- `rivales-3-contacto` 3.3 y 14, `barreras-y-colisiones` 4 y 6, y `naves-9-colision` 4.1: una nota de que los cambia esta spec.
- `naves-10-rastro` 10: `AddImpulse` ya existe.
- `CLAUDE.md`: versión y última spec.
