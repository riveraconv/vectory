# VECTORY — Spec: Amber City 1 · Prueba del trazado

Versión 1.0 · 2027-01-01 · Estado: **definido, listo para implementar paso a paso**

Primer circuito propio del juego. Esta spec monta **solo lo necesario para conducirlo**, para ajustar sobre él la velocidad y el giro de las naves y retocar curvas, peraltes y salto. La ciudad y todo lo demás van en otra spec.

> **PUERTA: el trazado lo valida el usuario, y solo él.** Que compile, que pasen los tests y que el piloto dé la vuelta no lo valida. El agente **no empieza el circuito definitivo**, ni prepara nada para él, hasta que el usuario le diga que el trazado está bien.

- **Archivo del circuito**: `amber_city_layout.tres`, en `VECTORY components\Tracks`. Va a `circuits/`. Sale del editor de circuitos y está en el formato de `TrackDefinition`. **No se ha abierto en Godot**: se comprueba en la etapa 1.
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
| Longitud | 6.906 m |
| Recta más larga | 2.216 m, que cruza la meta |
| Alturas respecto a la meta | De 0 a −102 m |
| Pendiente / peralte máximos | 6,5° / 25° (avisos del juego: 15° / 35°) |
| Cruce | Pasa por abajo en s ≈ 1.407 y por encima en s ≈ 3.744, con **39,7 m** entre las dos |
| Salto | Labio en s ≈ 5.700, entre las curvas 8 y 9 |

`Id` propio a propósito: los récords y fantasmas de la prueba no se mezclan con los del definitivo, que será `amber_city`.

### 1.1 Curvas

Velocidad a la que la nave sigue la curva **por el centro** con la tecla mantenida, sin contar peralte, agarre ni derrape. Solo orienta: por la trazada se pasa más rápido.

| Curva | s (m) | Lado | Radio | Hoy (74 °/s) | Con 45 °/s |
|---|---|---|---|---|---|
| 1 | 1.916–2.188 | Dcha. | 245 m | A fondo | A fondo |
| 2 | 2.332–2.720 | Dcha. | 246 m | A fondo | A fondo |
| 3 | 2.848–3.175 | Dcha. | 227 m | A fondo | A fondo |
| 4 | 4.055–4.315 | Izda. | 144 m | A fondo | 406 km/h |
| 5 | 4.435–4.607 | Dcha. | 101 m | A fondo | 285 km/h |
| 6 | 4.791–4.971 | Izda. | 98 m | A fondo | 274 km/h |
| 7 | 5.119–5.267 | Dcha. | 92 m | A fondo | 257 km/h |
| 8 | 5.507–5.619 | Izda. | 106 m | A fondo | 296 km/h |
| 9 | 6.031–6.263 | Izda. | 160 m | A fondo | 450 km/h |
| 10 | 6.363–6.607 | Izda. | 168 m | A fondo | 472 km/h |

**Con las naves de hoy no hace falta frenar en ninguna curva.** Es lo esperado y es justo lo que se ajusta en la etapa 2. En la simulación del editor, la vuelta sale en unos 64 s hoy y unos 55 s con la propuesta de 4.

### 1.2 Crestas

| s (m) | Despega desde | Nota |
|---|---|---|
| 4.522 | ~415 km/h | Solo con boost |
| 5.266 | ~367 km/h | Justo a la salida de la curva 7: **mirar si molesta** |
| 5.700 | ~252 km/h | El salto, con señal. Unos 190 m de largo y 1,7 m de alto con las naves de hoy |

Calculado con las fórmulas de `TrackProfile` y gravedad 6 m/s². Los dos primeros no están buscados: si molestan, se suavizan en la etapa 3.

## 2. El problema del cruce

Es lo único de la prueba que pide cambiar código. Visto en el repo (0.55.3):

### 2.1 La pista equivocada

`TrackFrame.NearestIndex(x, z)` busca la muestra más cercana **en planta**, sin la altura. De ahí salen `SurfaceUnder`, `Closest` y la detección de checkpoints y meta. En el cruce, una nave que no vaya por el centro se asigna a la otra pista: saltaría 40 m de altura y 2.300 m de vuelta.

Comprobado con los datos del circuito: falla entre s 1.384 y 1.434 y entre 3.721 y 3.769, **desde 1 m fuera del centro**. En el resto de la vuelta, nunca.

**Arreglo propuesto**: que la búsqueda cuente también la altura, comparando `dx² + dz² + dy²` con la altura de cada muestra. En la misma comprobación, 0 fallos en las dos pistas, con la nave a 2 y a 8 m de altura.

- **Solo en circuitos que se pisan a sí mismos.** Se detecta una vez al montar el `TrackFrame`. En los demás, el camino de hoy, **idéntico al bit**: así no cambian récords, fantasmas, equilibrio ni la firma.
- Sin coste de más por frame ni basura.
- Los tres que llaman a `NearestIndex` directamente tienen que pasar la altura: `RivalCar` (al crearse y en `Move`) y `Track.NearestIndex`, que usa `RaceSession`.
- Otra forma válida es buscar cerca de la última posición de la nave. Si Allan la prefiere, lo dice con motivo antes de la etapa 1.

### 2.2 Choques entre pistas

`ShipContactSolver` compara la altura de cada nave **sobre su propia pista**. En el cruce, una nave arriba y otra abajo tienen la misma y **chocarían entre ellas**.

**Arreglo**: no hay contacto si sus distancias sobre la vuelta (por el camino corto, pasando por meta) se llevan más de **100 m**. Vale para el rectángulo y para el contorno del casco. La altura sobre la pista sigue como está, por los peraltes.

### 2.3 Haces de la pista alta

Los haces de anclaje (`AnchorField`) cuelgan 160 m: **tres de ellos** (los dos de s 3.735 y el izquierdo de s 3.780) atravesarían la pista de abajo. En este circuito, los que caigan sobre otro tramo más bajo no se dibujan.

### 2.4 Lo que parece estar bien

Se comprueba, no se toca: el radar ya oculta naves con más de 15 m de diferencia; el rebufo y los rivales van por distancia sobre la vuelta; la chatarra parte de su posición anterior.

## 3. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. **Cruce**: confirmar 2 y buscar cualquier otro sitio que use solo la planta (faros, luces de la pista, sonido, minimapa, fantasma, efectos).
2. **Longitud**: el circuito es 1,6 veces `circuit_01`. Topes fijos en losa, barreras, farolas, pianos, luces o shaders que se queden cortos.
3. **Carga**: cuánto tardan la pista y `PilotCache` (trazada y calibrado) con 1.901 muestras.
4. **Salida**: hay recta de sobra detrás de la meta, pero la parrilla y la meta están en pendiente. Ver si algo supone llano.
5. **Panel F9**: cómo meter el bloque de 4 sin tocar el ajuste por nave.
6. **Tests que enumeran los circuitos** y habrá que poner al día.
7. **Medida de referencia**: peor frame y frames lentos en `circuit_01`, para comparar.

## 4. Ajuste de las naves, en el panel

Hoy F9 solo cambia BLADE y HAMMER respecto a VECTOR, y como mucho un 20 %. Hace falta mover **las tres a la vez**.

**Bloque `GLOBAL`** en F9, encima del ajuste por nave. Cada fila multiplica el valor de VECTOR, y BLADE y HAMMER lo heredan por sus multiplicadores:

| Fila | Rango | `TODAY` | `FAST` (propuesta) | VECTOR queda en |
|---|---|---|---|---|
| TOP SPEED | 80–160 % | 100 % | 125 % | 495 km/h |
| ACCELERATION | 80–230 % | 100 % | 156 % | 39 m/s² |
| BRAKE | 30–230 % | 100 % | 62 % | 28 m/s²: 200–0 en 2,0 s |
| TURN | 40–160 % | 100 % | 60 % | 45 °/s |
| GRIP | 50–160 % | 100 % | 125 % | 6,25 |
| COAST DRAG | 40–160 % | 100 % | 70 % | 3,5 m/s²: pierde menos al soltar W |
| BOOST | 50–200 % | 100 % | 125 % | +125 km/h |

- Dos botones, **`TODAY`** y **`FAST`**, ponen la columna entera. Después se retoca fila a fila.
- `FAST` es la idea del usuario de girar manteniendo la tecla y que la frenada importe, con números de Claude **sin probar**. El 70 % de COAST DRAG es a ojo.
- Se aplica al momento. Dura hasta cerrar el juego, también con RESTART, y no se guarda en disco.
- **F11** vuelca también estos valores. **F12** vuelve a `TODAY`.
- **Solo tu nave.** Los rivales siguen con lo de hoy: su piloto se calcula con esos valores. El piloto (F7) también, así que solo vale con `TODAY`. El ajuste se prueba en **TIME TRIAL**.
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

## 6. Qué mira el usuario al conducir

1. El cruce, por arriba y por abajo, por el centro y pegado a cada barrera.
2. El salto: si se queda corto, largo o bien, y si se cae bien colocado para la curva 9.
3. La cresta de la salida de la curva 7: si la nave vuela sin querer.
4. Curvas 4 a 7: si enlazan bien y si piden frenar donde toca.
5. Curvas 1 a 3: si se hacen largas o aburridas.
6. La recta de 2,2 km: si sobra.
7. Las tres naves, y una vuelta en cabina.

## 7. Pruebas

### Automáticas (Texter)

1. El circuito carga: 6.906 m (± 2), 5 checkpoints, 10 curvas y sin avisos de validación.
2. **Cruce**: en s 1.350–1.470 y 3.690–3.800, con lateral de −17 a 17 m y altura de 2 y 8 m sobre su pista, `SurfaceUnder` y `NearestIndex` dan siempre la pista correcta.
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
