# VECTORY — Spec: Amber City 1 · Prueba del trazado

Versión 1.2 · 2027-01-02 · Estado: **cerrada (0.56.2), trazado validado el 2027-01-02**; lo que se aparta, en `docs/historial.md`

**Cambios de la 1.2**: trazado nuevo (versión 2) para las naves de 600 km/h. Cambian la sección 1, los metros del cruce (2.1 y 7) y lo que mira el usuario (6). Detalle en **5.2**. Lo hecho en las etapas 1 y 2 no cambia.

**Cambios de la 1.1**: botón `FAST` a 600 km/h y fila `SLOPE`. La fila no se hizo y **ya no hace falta**: el usuario eligió los valores con la pendiente al 30 %.

Primer circuito propio del juego. Esta spec monta **solo lo necesario para conducirlo**, para ajustar sobre él la velocidad y el giro de las naves y retocar curvas, peraltes y salto. La ciudad y todo lo demás van en otra spec.

> **PUERTA: el trazado lo valida el usuario, y solo él.** Que compile, que pasen los tests y que el piloto dé la vuelta no lo valida. El agente **no empieza el circuito definitivo**, ni prepara nada para él, hasta que el usuario le diga que el trazado está bien.

- **Archivo del circuito**: `amber_city_layout.tres`, en `VECTORY components\Tracks`. Va a `circuits/`. Sale del editor de circuitos y está en el formato de `TrackDefinition`. **No se ha abierto en Godot**: se comprueba al copiarlo.
- **Orden de mando**: **1) el usuario, 2) esta spec, 3) el `.tres`**. Si algo no cuadra, el agente avisa antes de seguir.
- **Se apoya en**: `pista-3d`, `elementos-circuito`, `rivales-3-contacto`, `naves-2-tecnico` (panel F9), `naves-9-colision` y sus apartados del historial.
- **Rama**: `feature/amber-city-layout`, desde `develop`. Versión: la siguiente **minor** en la etapa 1; el tercer número sube en las siguientes.
- **Sin Blender y sin piezas nuevas.**

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Orden | Primero la prueba del trazado, con lo justo. El definitivo, cuando él la valide |
| Motivo | Lo más probable es que se retoquen velocidad, giro y otros valores de las naves |
| Trazado | El de Amber City del editor |
| Naves | **Un solo rendimiento para todo el juego.** No se adapta a cada circuito: son los circuitos los que se diseñan para él |
| Nombre | En el juego no aparece ningún nombre real de circuito |

### 0.2 Propuestas de esta spec (el usuario las puede cambiar)

- Las farolas **sí** entran: se colocan solas con `PostStyle` y sin ellas se pierde la referencia de velocidad, que es lo que se va a juzgar.
- Ambientación fija: `DAY` (`d2`), la que mejor deja ver el trazado.
- Vueltas libres también en RACE (`EndlessRace`), como TEST HILLS.
- El ajuste de naves se hace con el panel F9, **sin tocar los valores del juego** (4).

### 0.3 Qué lleva y qué no

| Lleva (todo existe ya) | No lleva |
|---|---|
| Eje, alturas y peraltes | Turbinas, torres, gradas, pantallas |
| Losa, suelo, pianos y barreras | Ciudad propia: queda la genérica de siempre |
| Meta, parrilla y 5 checkpoints | Ambientaciones propias (ocaso, ceniza) |
| Chevrones de curva, señal de cresta y farolas | Nada de Blender ni sonidos nuevos |

## 1. El circuito

| Dato | Valor |
|---|---|
| `Id` / `DisplayName` | `amber_city_layout` / `Amber City`, con etiqueta TEST |
| Longitud | 7.827 m |
| Recta más larga | 1.244 m, de la S a la curva 4 |
| Alturas respecto a la meta | De 0 a −102 m |
| Pendiente / peralte máximos | 5,7° / 25° (avisos del juego: 15° / 35°) |
| Cruce | Pasa por abajo en s ≈ 1.816 y por encima en s ≈ 4.151, con **39,6 m** entre las dos |
| Salto | Labio en s ≈ 6.106, entre las curvas 11 y 12 |
| Farolas | Mástil (`PostStyle = 1`), decisión del usuario |

`Id` propio a propósito: los récords y fantasmas de la prueba no se mezclan con los del definitivo, que será `amber_city`.

### 1.1 Curvas

Velocidad a la que la nave sigue la curva **por el centro** con la tecla mantenida, sin contar peralte, agarre ni derrape. Solo orienta: por la trazada se pasa más rápido.

Con los valores elegidos en la etapa 2 (602 km/h, 67 °/s):

| Curva | s (m) | Lado | Radio | Velocidad | |
|---|---|---|---|---|---|
| 1 | 472–568 | Izda. | 208 m | A fondo | S, entrada |
| 2 | 668–880 | Dcha. | 206 m | A fondo | S, centro |
| 3 | 980–1.076 | Izda. | 207 m | A fondo | S, salida |
| 4 | 2.320–2.596 | Dcha. | 245 m | A fondo |  |
| 5 | 2.740–3.128 | Dcha. | 246 m | A fondo |  |
| 6 | 3.256–3.584 | Dcha. | 227 m | A fondo |  |
| 7 | 4.463–4.723 | Izda. | 144 m | A fondo | La Escalera |
| 8 | 4.843–5.015 | Dcha. | 101 m | 427 km/h | La Escalera |
| 9 | 5.199–5.379 | Izda. | 98 m | 411 km/h | La Escalera |
| 10 | 5.527–5.675 | Dcha. | 92 m | 386 km/h | La Escalera |
| 11 | 5.915–6.011 | Izda. | 102 m | 429 km/h |  |
| 12 | 6.791–7.095 | Izda. | 169 m | A fondo | Tras el salto |
| 13 | 7.295–7.523 | Izda. | 174 m | A fondo |  |

Simulado (aproximado): vuelta de unos **50 s**. La S se pasa a fondo. Entre la salida de la última curva y la S hay unos 6 s, y otros 7 desde la S hasta la curva 4.

### 1.2 Crestas

| s (m) | Qué pasa |
|---|---|
| 6.106 | **El salto**, con señal. Con los valores nuevos: unos 430 m, 2,9 s y 5,5 m de alto. Cae hacia s 6.505, a unos 290 m de la curva 12. Con boost, unos 480 m, y quedan 240 |

Es la única cresta con vuelo. La subida del cruce termina ahora en una loma larga y la nave llega pegada al suelo a la frenada de la curva 8.

Calculado con las fórmulas de `TrackProfile`, gravedad 6 m/s² y la pendiente al 30 %.

## 2. El problema del cruce

Es lo único de la prueba que pide cambiar código. Visto en el repo (0.55.3):

### 2.1 La pista equivocada

`TrackFrame.NearestIndex(x, z)` busca la muestra más cercana **en planta**, sin la altura. De ahí salen `SurfaceUnder`, `Closest` y la detección de checkpoints y meta. En el cruce, una nave que no vaya por el centro se asigna a la otra pista: saltaría 40 m de altura y 2.300 m de vuelta.

Comprobado con los datos del circuito: falla en unos 25 m a cada lado del cruce, arriba y abajo, **desde 1 m fuera del centro**. En el resto de la vuelta, nunca.

**Arreglo propuesto**: que la búsqueda cuente también la altura, comparando `dx² + dz² + dy²` con la altura de cada muestra. En la misma comprobación, 0 fallos en las dos pistas, con la nave a 2 y a 8 m de altura.

- **Solo en circuitos que se pisan a sí mismos.** Se detecta una vez al montar el `TrackFrame`. En los demás, el camino de hoy, **idéntico al bit**: así no cambian récords, fantasmas, equilibrio ni la firma.
- Sin coste de más por frame ni basura.
- Los tres que llaman a `NearestIndex` directamente tienen que pasar la altura: `RivalCar` (al crearse y en `Move`) y `Track.NearestIndex`, que usa `RaceSession`.
- Otra forma válida es buscar cerca de la última posición de la nave. Si Allan la prefiere, lo dice con motivo antes de la etapa 1.

### 2.2 Choques entre pistas

`ShipContactSolver` compara la altura de cada nave **sobre su propia pista**. En el cruce, una nave arriba y otra abajo tienen la misma y **chocarían entre ellas**.

**Arreglo**: no hay contacto si sus distancias sobre la vuelta (por el camino corto, pasando por meta) se llevan más de **100 m**. Vale para el rectángulo y para el contorno del casco. La altura sobre la pista sigue como está, por los peraltes.

### 2.3 Haces de la pista alta

Los haces de anclaje (`AnchorField`) cuelgan 160 m: los del cruce atravesarían la pista de abajo. En este circuito, los que caigan sobre otro tramo más bajo no se dibujan.

### 2.4 Lo que parece estar bien

Se comprueba, no se toca: el radar ya oculta naves con más de 15 m de diferencia; el rebufo y los rivales van por distancia sobre la vuelta; la chatarra parte de su posición anterior.

## 3. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. **Cruce**: confirmar 2 y buscar cualquier otro sitio que use solo la planta (faros, luces de la pista, sonido, minimapa, fantasma, efectos).
2. **Longitud**: el circuito es 1,8 veces `circuit_01`. Topes fijos en losa, barreras, farolas, pianos, luces o shaders que se queden cortos.
3. **Carga**: cuánto tardan la pista y `PilotCache` (trazada y calibrado) con unas 2.000 muestras.
4. **Salida**: hay recta de sobra detrás de la meta, pero la parrilla y la meta están en pendiente. Ver si algo supone llano.
5. **Panel F9**: cómo meter el bloque de 4 sin tocar el ajuste por nave.
6. **Tests que enumeran los circuitos** y habrá que poner al día.
7. **Medida de referencia**: peor frame y frames lentos en `circuit_01`, para comparar.

## 4. Ajuste de las naves, en el panel

Hoy F9 solo cambia BLADE y HAMMER respecto a VECTOR, y como mucho un 20 %. Hace falta mover **las tres a la vez**.

**Bloque `GLOBAL`** en F9, encima del ajuste por nave. Cada fila multiplica el valor de VECTOR, y BLADE y HAMMER lo heredan por sus multiplicadores:

| Fila | Rango | `TODAY` | `FAST` (propuesta) | VECTOR queda en |
|---|---|---|---|---|
| TOP SPEED | 80–200 % | 100 % | 152 % | 602 km/h |
| ACCELERATION | 80–400 % | 100 % | 230 % | 57 m/s² |
| BRAKE | 30–230 % | 100 % | 100 % | 45 m/s² |
| TURN | 40–160 % | 100 % | 90 % | 67 °/s |
| GRIP | 50–200 % | 100 % | 150 % | 7,5 |
| COAST DRAG | 40–160 % | 100 % | 70 % | 3,5 m/s²: pierde menos al soltar W |
| BOOST | 50–200 % | 100 % | 150 % | +150 km/h |
| ~~SLOPE~~ (no se hace) | 0–40 % | 30 % | 10 % | `SlopeEffectAmount`: lo que pierde subiendo 10° y gana bajando. Valor directo, no multiplica |

- Filas en pasos del 1 %.
- Dos botones, **`TODAY`** y **`FAST`**, ponen la columna entera. Después se retoca fila a fila.
- `FAST` son los valores que eligió el usuario en la etapa 2.
- Se aplica al momento. Dura hasta cerrar el juego, también con RESTART, y no se guarda en disco.
- **F11** vuelca también estos valores. **F12** vuelve a `TODAY`.
- **Solo tu nave.** Los rivales siguen con lo de hoy: su piloto se calcula con esos valores. El piloto (F7) también, así que solo vale con `TODAY`. El ajuste se prueba en **TIME TRIAL**, en **Amber City, Circuit 01 y Test Hills**: tiene que ir bien en los tres. La curva más cerrada de Circuit 01 (28 m) no cuenta: está hecha para las naves de antes.
- Con `GLOBAL` en `TODAY`, la conducción es **idéntica al bit** a la de ahora.
- **Con `GLOBAL` cambiado no se guardan récords ni fantasmas**, en ningún circuito. Los del usuario son reales y no se pueden ensuciar. Lo de BLADE y HAMMER sigue como hoy.
- Solo en compilaciones de depuración, como el resto del panel.

Al elegir valores **no se cambian los del juego**. Se apuntan, y pasan en su propia spec (8).

## 5. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** | Sección 3. Informe, sin commit | Allan |
| **1 · Se puede conducir** | `.tres`, `CircuitCatalog` (detrás de los de prueba) y los arreglos de 2 | Kody → Texter → Quax |
| **2 · Ajuste de las naves** | El bloque `GLOBAL` de 4. **El usuario prueba y elige valores** | Kody → Texter → Quax |
| **3 · Retoques** | Lo que pida el usuario en curvas, peraltes, alturas y salto. Se repite las veces que haga falta | Kody → Texter → Quax |
| **4 · Validación y cierre** | El usuario valida. Sección 9 | El usuario |

### 5.1 Cómo se hacen los retoques

- **Alturas, peraltes, salto y señales**: el agente puede cambiar las claves del `.tres` y decir cuáles. Lo cambiado se apunta para llevarlo luego al editor.
- **Forma del trazado** (mover curvas, abrir o cerrar radios): en el editor de circuitos, con el usuario y Claude. Sale un `.tres` nuevo en `Tracks`, que sustituye al anterior.
- El agente **no cambia el trazado por su cuenta**. Si ve algo raro, lo cuenta.
- Después de cada retoque se vuelven a pasar los tests del cruce.

### 5.2 Trazado versión 2 (2027-01-02, pedido por el usuario)

`amber_city_layout.tres` nuevo en `VECTORY components\Tracks`. **Sustituye al de `circuits/`**, con el mismo `Id`. Los récords y el fantasma de la versión 1 dejan de valer por la firma; al usuario le da igual.

| Cambio | Por qué |
|---|---|
| **S rápida** en la recta de meta (s 472–1.076) | La recta se hacía larga. Se pasa a fondo |
| **Loma suave** al final de la subida del cruce | La nave iba despegada hasta la frenada |
| **Salto más marcado y 680 m de recta para caer** | A 600 km/h se caía dentro de la curva |
| Las dos últimas curvas, más abiertas y más lejos | Hacer sitio a lo anterior |

**La numeración de las curvas cambia**: la S son la 1, la 2 y la 3. La antigua 1 es ahora la 4, y así hasta el final.

**El agente**: copiar el `.tres`, actualizar los números de los tests, pasar las pruebas de 7 y avisar al usuario para que conduzca. Nada más.

## 6. Qué mira el usuario al conducir

Con los valores elegidos puestos en `GLOBAL`:

1. **La S**: si sale a fondo manteniendo la tecla y si se disfruta o estorba.
2. **El salto**: si vuela lo que tiene que volar y si da tiempo a colocarse para la curva 12. También con boost.
3. **La subida del cruce y la curva 8**: si ahora se puede frenar sin que la nave flote.
4. La Escalera (curvas 7 a 10): si enlazan bien y piden frenar donde toca.
5. El cruce, por arriba y por abajo, pegado a cada barrera.
6. Las dos últimas curvas y la salida a meta.
7. Las tres naves, y una vuelta en cabina.

## 7. Pruebas

### Automáticas (Texter)

1. El circuito carga: 7.827 m (± 2), 5 checkpoints, 13 curvas y sin avisos de validación.
2. **Cruce**: en s 1.755–1.875 y 4.095–4.210, con lateral de −17 a 17 m y altura de 2 y 8 m sobre su pista, `SurfaceUnder` y `NearestIndex` dan siempre la pista correcta.
3. Recorriendo la vuelta entera a 17, 0 y −17 m del centro, la distancia avanza sin saltos.
4. `circuit_01`, `test_oval`, `test_hills` y el del túnel: no se detectan como pisados, y sus firmas y los resultados de `SurfaceUnder` son idénticos.
5. Contacto: dos naves en el mismo punto en planta, una en cada pista, no chocan. Juntas en la misma pista, sí. A los dos lados de la meta, también.
6. Una vuelta da 5 checkpoints y 1 meta, en orden.
7. Ningún haz atraviesa la pista de abajo.
8. `GLOBAL` en `TODAY`: mismos valores de las tres naves, al bit. En `FAST`, los de la tabla de 4.
9. Con `GLOBAL` cambiado no se guarda ni récord ni fantasma. Al volver a `TODAY`, tampoco vale la vuelta ya empezada.
10. Todos los de antes siguen pasando, también el equilibrio de `circuit_01`.

### En el juego (Quax)

Antes, apartar `records.json`, `ghosts` y `settings.json`, como dice `CLAUDE.md`.

1. El piloto (F7) da 3 vueltas con cada nave, sin trabarse, y cuenta bien cada una.
2. RACE con los 7 rivales, 3 vueltas: todos pasan el cruce por su pista, la clasificación no da saltos y nadie choca con quien va por la otra.
3. Capturas del cruce desde arriba y desde abajo, y del minimapa en el cruce.
4. Destruir la nave encima del cruce: la chatarra se queda en la pista de arriba.
5. Fantasma en TIME TRIAL: pasa el cruce bien.
6. **Rendimiento**: peor frame y frames lentos como en `circuit_01`, sin picos nuevos. Tiempo de carga, medido.

## 8. Fuera de esta spec

- **El circuito definitivo**: ciudad, turbinas, gradas, ambientaciones propias y lo demás. Spec aparte, tras la validación.
- **Pasar al juego los valores elegidos en la etapa 2.** Afecta a rivales, equilibrio (VECTOR gana S4 por 0,033 s), umbrales de golpe y de derrape, sonido (escalado con 396 km/h), boost y los circuitos actuales. Lleva su propia spec, **antes del definitivo**. Con ella hecha, el usuario da otra vuelta de comprobación.
- Ajustar la dificultad de los rivales en este circuito.
- Lluvia bajo el puente o eco al pasar por debajo.

## 9. Al cerrar

Solo cuando el usuario haya validado:

- `docs/historial.md`: retoques del trazado, trampas del cruce y los **valores de nave elegidos** (el volcado de F11).
- `docs/arquitectura.md`: cómo se trata un circuito que se pisa a sí mismo y el bloque `GLOBAL`.
- `CLAUDE.md`: versión, última spec y «trazado de Amber City validado el (fecha)».
- Avisar al usuario de que lleve al chat de Claude el `.tres` final y el volcado de F11: con eso se hacen las dos specs siguientes.
