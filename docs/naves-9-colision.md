# VECTORY — Spec: Naves 9 · Colisión al casco

Versión 1.0 · 2026-12-29 · Estado: **definido, listo para implementar paso a paso**

Tercera spec de la **mejora de la nave** (idle → movimiento → **colisiones** → velocidad → choques). Hoy la colisión es un ancho fijo contra el muro y un rectángulo entre naves: se choca con el aire o el casco se mete en la barrera. Desde esta spec, **choca lo que se ve**. Además, el choque **de frente** deja de escupirte al medio de la pista y **desaparece la recolocación**.

- **Maqueta**: `designs/naves-colision.html` («VECTORY · Colisión al casco»), con lo elegido puesto. Siete pruebas que se repiten solas y conducción libre. Con **T** se compara HOY y NUEVO.
- **Funciones de referencia** en la maqueta: `reach`, `hitWall`, `front`, `wallOut`, `pair`, `resp`, `unhook`; los contornos, en `SH`.
- **Orden de mando**: **1) esta spec, 2) la maqueta**. Si algo no cuadra, el agente avisa antes de seguir. La conducción, el circuito, las luces, los contornos dibujados y las chispas de la maqueta son aproximados y **no** son parte de la spec.
- **Se apoya en**: `barreras-y-colisiones`, `danos`, `rivales-3-contacto`, `efectos-1-choques`, `naves-6-equilibrio`, `sonido-10-muros`, `naves-8-movimiento` y sus apartados del historial.
- **Va después de cerrar `naves-8-movimiento`** (v1.1). Rama `feature/hull-collision`, desde `develop`. Versión: la siguiente **minor** en la etapa 1; el tercer número sube en las siguientes.
- **Sin Blender y sin sonido nuevo.**

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Muro | El contorno del casco, según el rumbo de cada momento |
| Entre naves | **Piezas** que siguen el casco, no un contorno simple |
| Cola al separarse del muro | Empuja la nave hacia dentro, **sin frenarla** |
| Sonda de BLADE | **No choca** |
| Desenganche entre naves | A los **0,3 s**, a **4 m/s** |
| Choque de frente | **No te escupe al medio de la pista** |
| Recolocación | **Se quita.** Si un circuito futuro necesita algo, se verá entonces |

### 0.2 Propuestas de esta spec (el usuario las puede cambiar)

- Los valores del choque de frente (4.1) y la **salida con gas** (4.2). Sin recolocación, la nave tiene que poder salir sola del muro.
- La inclinación del casco **no cuenta** para la colisión: junto al muro son de 5 a 12 cm.
- El contador de atasco se queda **solo para medir** (5.3). No mueve la nave.

### 0.3 Lo que no cambia

Umbrales de golpe (30 y 90 km/h), daño, restitución y pérdidas fuera del choque de frente, esperas de 0,3 s, corrección de 1 s tras un fuerte, destello, sacudida, papeles (embiste, recibe, mutuo), diferencia de altura de 1,5 m entre naves, atravesables al terminar y conducción sin contacto. Todas las naves siguen pesando lo mismo.

## 1. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. **Quién usa `CollisionHalfWidth`, `CollisionFront` y `CollisionBack`** (`BarrierCollision`, `ShipShape`, `RacingLine`, `AutopilotDriver`, `ClearLine`, `Slipstream`, `WallGap`, derrape, aterrizaje, `RideMotion`) y cuáles pasan a la forma nueva según la tabla de 7.
2. **Orden del paso**: dónde está ya el rumbo definitivo cuando se resuelve la barrera (`ShipPhysics.AfterMove` y `AfterContactMove`).
3. **Todo lo que cuelga de la recolocación** (5.2). Confirmar que la lista está completa.
4. **Fuera de la pista**: confirmar que `BarrierCollision` devuelve dentro a una nave en el mismo paso, a cualquier distancia. Si hay un caso en que no, avisar antes de la etapa 2.
5. **Contacto entre pasos**: si hoy, tras separar dos naves, el paso siguiente se cuenta como roce nuevo (6.4).
6. **Medidas de partida**, para comparar al cerrar: `BalanceRunner` completo y 8 carreras de `circuit_01` con el piloto (golpes entre rivales, impactos con el muro y segundos atascados).

## 2. La forma de cada nave

### 2.1 Datos: `HullShape`

Tres listas por nave, en su perfil visual. **Ningún `if` por nombre de nave.**

| Campo | Qué es | Para qué |
|---|---|---|
| `Envelope` | Contorno envolvente (convexo) | El muro. A una pared recta solo la toca la envolvente, así que es exacto |
| `Parts` | Piezas convexas | Entre naves |
| `HalfWidth`, `Front`, `Back` | Los de hoy | La IA y lo que siga usando el ancho (7) |

Ejes: **[x; f]** en metros, x a la derecha y **f hacia el morro** (f = −z del `.glb`). Se da el lado derecho; el izquierdo es su espejo.

**Envolvente**

| Nave | Puntos (x; f) |
|---|---|
| VECTOR | (0; 4,00) (0,18; 3,71) (0,32; 3,42) (2,60; −2,20) (2,63; −2,33) (2,62; −2,70) (1,09; −3,31) |
| BLADE | (0; 5,20) (0,31; 4,05) (1,30; −0,93) (1,56; −2,74) (1,60; −3,61) |
| HAMMER | (0,29; 3,83) (2,50; 2,65) (2,50; 1,69) (1,33; −2,41) (0,74; −3,00) |

**Piezas**

| Nave | Pieza | Puntos (x; f) |
|---|---|---|
| VECTOR | Morro | (0; 4,00) (0,27; 3,54) (0,43; 3,07) (0,62; 2,35) (0,89; 0,60) |
| | Alas y cola | (0,89; 0,60) (2,56; −2,10) (2,63; −2,33) (2,62; −2,70) (1,09; −3,31) |
| BLADE | Morro | (0; 5,20) (0,24; 4,35) (0,46; 3,30) (0,52; 2,40) |
| | Cuerpo | (0,52; 2,40) (0,87; 1,13) (1,33; −1,07) (1,56; −2,74) (1,60; −3,61) |
| HAMMER | Morro | (0,29; 3,83) (0,50; 3,70) (0,54; 3,13) |
| | Canard | (0,54; 3,13) (2,49; 2,65) (2,49; 1,69) (0,81; 1,33) |
| | Cuerpo | (0,81; 1,33) (0,98; 1,03) (1,33; −2,00) (1,33; −2,41) (0,74; −3,00) |

### 2.2 De dónde salen

- De la **silueta en planta** de los `.glb` de hoy, sin `Nose_Pitot` en BLADE. Cortes de las piezas en f: VECTOR 0,60; BLADE 2,40; HAMMER 3,13 y 1,33. Simplificadas a 2 cm.
- Se guardan como dato en el perfil. Una **prueba** las compara con el casco (8). Si un casco cambia, falla y hay que regenerarlas.
- **Herramienta** `tools/make_hull_shapes.py`: lee el `.glb` y los cortes, y escribe las dos listas. Es para las naves futuras. Si pide un paquete de Python nuevo, se apunta en `CLAUDE.md`.
- **Nave sin `HullShape`**: usa el rectángulo de hoy como envolvente y como única pieza.

## 3. Contra el muro (Kody)

### 3.1 Contacto

- `a` = ángulo del morro respecto al eje, positivo hacia el muro de ese lado.
- **Alcance** hacia ese lado = máximo de `x·cos(a) + f·sin(a)` en los puntos de `Envelope`, con x hacia ese lado. **Sustituye al semiancho fijo.**
- Hay contacto si |lateral| + alcance ≥ barrera. Se mira **cada lado**, con su alcance.
- La nave se coloca justo en el límite. **Si el golpe cambia el rumbo, se vuelve a calcular el alcance** con el nuevo y se coloca otra vez, en el mismo paso.
- Igual en `AfterContactMove`, en el aire y con peralte.
- El nivel sigue saliendo de la **velocidad de la nave** contra el muro. Girar el morro o la cola pegada al muro la aparta, pero no cuenta como golpe.

### 3.2 La cola se apoya

Contacto **de cola**: nivel de roce y el morro apunta **hacia fuera del muro** más de **1°**.

- La nave se aparta lo que haga falta y se le quita la velocidad contra el muro.
- **Sin pérdidas**: ni el 4 % de entrada, ni los 20 km/h por segundo, ni enderezar el rumbo.
- El destello y las chispas del roce, como siempre.
- Con un golpe **medio o fuerte** de cola (en derrape), las reglas de siempre.

### 3.3 Punto de contacto

`BarrierTouch` da también **el punto del casco que toca** (el del máximo de 3.1). De ahí salen las chispas, el destello y el sonido, en lugar del centro de la nave.

## 4. De frente contra el muro (Kody)

Hoy, un golpe de frente gira el morro 45° hacia dentro de golpe y devuelve la mitad de la velocidad: la nave acaba en medio de la pista. En la maqueta, unos **17 m**.

### 4.1 El golpe

> **Lo cambia `docs/naves-12-choques.md`**, 4 (0.52.0): el «de frente» mira también el ángulo de la velocidad, no solo el del morro, y los golpes de lado cambian. El golpe de frente y su salida son los de aquí.

`F` = smoothstep de `a` entre **35° y 70°**. Con `F` = 0 (golpes de lado), todo como hoy. En medios y fuertes:

| | Hoy | De frente del todo (`F` = 1) |
|---|---|---|
| Rebote (restitución), medio / fuerte | 0,4 / 0,5 | **0,08** |
| Pérdida de velocidad, medio / fuerte | 20 % / 45 % | **75 % / 90 %** |
| Morro | Pasa a −`a`/2 | **Se queda como está** |

- Entre medias, mezcla lineal con `F`.
- El **motor** pierde lo mismo que la nave (`SpeedScale`).
- Daño, destello, sacudida y corrección de 1 s, los de su nivel.

### 4.2 La salida

Con **contacto**, **gas** y el morro contra el muro más de **1,5°**, el morro **resbala** por el muro hasta quedar paralelo:

- hasta **80°/s**; se suaviza en los últimos 11,5° (0,2 rad);
- **según la velocidad real**: entera hasta 60 km/h y nada desde 100. Los roces normales a velocidad de carrera no la notan;
- **lado**: el de A o D si se pulsan. Si no, hacia donde ya apunta el morro. Si está a menos de 5° de la perpendicular, el **sentido de la marcha**;
- no la reduce la corrección tras un fuerte;
- **sin gas no actúa**: la nave se queda parada contra el muro.

**Motor**: mientras haya contacto con el morro contra el muro a más de 35°, la velocidad del motor no pasa de la real hacia el morro, con un mínimo de **10 m/s** para que pueda girar. Sin esto, el motor sigue subiendo con la nave parada y sale disparada al librarse.

En la maqueta, de frente a 223 km/h, queda paralela en algo más de 1 s y a 100 km/h en unos 2 s. No se ha quedado clavada en ningún ángulo (5° a 88°) ni velocidad (18 a 400 km/h), con las tres naves.

## 5. Sin recolocación (Kody)

### 5.1 Qué se quita

La nave **nunca** se teletransporta al centro: ni por atasco, ni por fuera de pista. Vale para tu nave y para los rivales, en RACE y en TIME TRIAL.

- Sustituye a `barreras-y-colisiones` 7 y a `rivales-3-contacto` 5.2 y 5.3.
- Fuera de pista no hace falta red: la barrera devuelve la nave dentro en el mismo paso (inventario, punto 4).
- Las naves **terminadas** siguen siendo atravesables.
- La colocación en parrilla, RESTART, la salida lanzada y `PlaceAt` **no** son recolocación: se quedan.

### 5.2 Qué se limpia

| Dónde | Qué |
|---|---|
| `Main` | El uso de `RespawnDetector`, `_playerRespawns`, y del grupo **Recolocación** `OutsideTrackMargin` y `PassableAfterRespawn` |
| `Player`, `ShipPhysics` | `Respawn` y el parpadeo (`RespawnBlink` y sus dos parámetros) |
| `RivalCar`, `RivalShip`, `RivalField` | `Respawns`, el parpadeo y el tiempo atravesable |
| `PassableState` | Todo menos `Finished` |
| `TrackPlacement`, `Track` | `Respawn` y `GetRespawn` |
| Humo y fuego de daños, golpes de sonido, eco de túneles | Lo que se reiniciaba al recolocar |

Si algo de la lista lo usa también otra cosa, se queda y se avisa.

### 5.3 Contador de atasco

- `RespawnDetector` pasa a `StuckDetector`: **solo cuenta** los segundos en contacto, con el muro o con otra nave, a menos de 10 km/h. No mueve nada.
- F9: la columna `RSP` pasa a `STK` (segundos). `BalanceRunner`: una tanda con más de **3 s** seguidos atascada **no vale**, como hoy con la recolocación.

## 6. Entre naves (Kody)

### 6.1 Detección

- Dos naves chocan si **alguna pieza** de una se solapa con alguna de la otra (separación de ejes) y su diferencia de altura es menor que 1,5 m.
- Primero, el descarte de 20 m; después, el rectángulo de hoy. Solo si los rectángulos se tocan se miran las piezas: como mucho, 9 parejas.
- **Normal y profundidad**: las de la pareja de piezas con **más** solape, por su eje de **menor** solape.
- **Barrido**: el de hoy, con la medida más pequeña de **las piezas**. Sigue el tope de 8 subpasos; si a la velocidad de cierre máxima no basta, se avisa.
- **Separación**: se repite hasta que ninguna pieza se solape, **6 vueltas** como mucho, con 0,5 mm de margen. Después, la barrera otra vez.
- `ContactPoint`: el centro del solape de esas dos piezas.

### 6.2 Respuesta

La de `rivales-3-contacto` 3.3, 3.4 y 4, sin cambios: niveles, empujón, papeles, daño, roce de lado o por detrás.

### 6.3 Desenganche

Con el casco real, una punta puede quedar **trabada en el hueco** de otra nave, sobre todo tras el canard de HAMMER.

- **Cuándo cuenta** el tiempo de la pareja, todo a la vez:
  - están en contacto (con la tolerancia de 6.4);
  - la normal tiene más de un **20 %** a lo largo de la marcha (no es puro costado);
  - están desplazadas de lado más de **0,6 m**;
  - van a la misma velocidad, con menos de **3 m/s** de diferencia.
- Si deja de cumplirse, baja a 0,15 s por segundo; sin contacto, a 2 s por segundo.
- **Desde 0,3 s**, las dos resbalan **hacia fuera**, en perpendicular a la marcha media, hasta **4 m/s** cada una. Entra en 0,25 s, y en proporción al desplazamiento de lado entre 0,6 y 1,2 m.
- Es solo posición: no cambia velocidad, rumbo ni daño. Después de mover, la barrera otra vez.
- Con una nave contra el muro, resbala entera la otra.
- Ir pegado justo detrás y rozar puerta con puerta siguen igual.

### 6.4 Tolerancia del contacto

Un contacto no se da por terminado hasta **0,1 s** seguidos sin tocarse. Si no, cada separación de milímetros cuenta como roce nuevo y cobra otra vez el 4 % de entrada: en la maqueta frenaba las naves casi en seco.

## 7. Lo que depende del ancho

| Quién | Qué usa |
|---|---|
| Barrera, contacto entre naves | La forma nueva |
| `WallGap` (`sonido-10-muros`) | El **alcance** de 3.1 del lado más cercano, para que hueco 0 siga siendo el contacto |
| Hueco al muro de `RideMotion` (`naves-8` 3.2 y 3.3) | El mismo alcance |
| `RacingLine`, `AutopilotDriver`, `ClearLine`, `Slipstream` | El ancho y el largo **de hoy**. Van casi paralelos al muro y ya llevan 1 m de margen |
| Marcas del derrape, aterrizaje, parrilla | Lo de hoy |
| Fantasma y naves de prueba | Siguen sin chocar |

### Arquitectura

| Pieza | Tipo | Qué hace |
|---|---|---|
| `HullShape` | Datos | 2.1. Sustituye a `ShipShape` en el contacto |
| `HullReach` | Pura | Alcance y punto que toca (3.1) |
| `BarrierCollision` | Pura | Gana la forma, la cola (3.2) y el golpe de frente (4.1) |
| `WallExit` | Pura | La salida con gas y el tope del motor (4.2) |
| `ShipContactDetector`, `ContactPoint` | Puras | Piezas en lugar de rectángulos |
| `ContactUnhook` | Pura | Desenganche por pareja (6.3) |
| `StuckDetector` | Pura | 5.3 |

- Los valores van en el grupo **Colisiones** del `Player`, que usan también los rivales y el simulador. Los validados pasan al código.
- Interruptor de depuración **`HULL`** en F9: apagado, usa el ancho fijo y el rectángulo de hoy, para comparar. No se guarda.
- F9 dibuja también los contornos en 3D: envolvente y piezas, y el punto de contacto.
- Sin basura por paso.

## 8. Pruebas

### Automáticas (Texter)

**Forma**
1. En las tres naves, `Envelope` y el alcance de la silueta del `.glb` no difieren más de **2 cm** en ningún rumbo, de −180° a 180° cada 1°.
2. Las piezas son convexas y ninguna sale del rectángulo de hoy más de 1 cm.
3. Una nave de prueba sin `HullShape` choca como hoy.

**Muro**
4. Rumbo paralelo: mismo límite que hoy (± 1 cm).
5. Con 10° hacia el muro, el límite está **0,44 m** más cerca en VECTOR, **0,49 m** en BLADE y **0,42 m** más lejos en HAMMER (± 2 cm).
6. 60 s con órdenes al azar pegada al muro: la silueta no se mete más de **3 cm** en ningún paso.
7. Cola: girar hacia fuera a fondo no quita velocidad por contacto. Paralela y empujando contra el muro, sí.
8. Un golpe medio de cola en derrape cuenta como medio.

**De frente**
9. Con `a` ≤ 35°, el resultado es idéntico al de antes.
10. De frente (81°) a 220 km/h sin tocar nada: en los 2 s siguientes no se aleja más de **2 m** del muro.
11. Con gas: paralela (± 3°) en menos de **2 s**, sin salir a más de 60 km/h al librarse.
12. Barrido de 5° a 175°, de 0 a 400 km/h, en las tres naves, con gas: ninguna pasa más de **3 s** por debajo de 30 km/h.
13. Sin gas: se queda quieta. No cambia de sitio en 10 s.
14. A 200 km/h rozando con 6°, `WallExit` no hace nada.

**Entre naves**
15. Contacto en paralelo: aire medio por pareja menor de **0,15 m**, con desplazamientos de −6 a 6 m cada 0,25 m.
16. No hay contacto con piezas donde hoy no lo hay con rectángulos.
17. Tras resolver, ninguna pieza solapada ni nave dentro del muro.
18. Cierre a la velocidad máxima con boost contra una nave parada: contacto siempre.
19. Desenganche: VECTOR trabada tras el canard de HAMMER, empujando, se suelta en menos de **1,5 s**. Sin la regla, sigue trabada a los 3 s.
20. Pegado justo detrás 10 s, y puerta con puerta 5 s: el desenganche no actúa.
21. Roce de lado 1 s con microseparaciones: un solo 4 % de entrada.

**Resto**
22. Mismos resultados con el mismo orden de entradas. Valores siempre finitos.
23. Con `HULL` apagado, detección como la de antes de la spec.
24. `The_definitions_pass_the_mandatory_rules_in_circuit_01` pasa.

### Manual (Quax y el usuario)

1. Morro contra el muro a 10°, 20° y 30°, las tres naves, en persecución y con F4: toca donde se ve.
2. Pegado al muro y girar hacia dentro: la cola se apoya y no se nota pegajoso.
3. Derrape largo hasta dar de cola.
4. **De frente a tope**: se queda en el muro. Con W, sale solo. Con W y A o D, sale por ese lado.
5. De frente y soltar todo: se queda parada, sin recolocarse.
6. Girarse del todo y conducir en sentido contrario: nada te recoloca, y se puede dar la vuelta.
7. Puerta con puerta contra las tres naves, adelantado y retrasado.
8. Meter el morro junto a la cola de HAMMER y apretar: se suelta.
9. Salida con los 8 y primera curva: sin enganches ni tapones.
10. Parado en mitad de la pista: los rivales pasan o esperan, y no se quedan clavados.
11. En cabina: los golpes coinciden con lo que se ve del morro.
12. Dentro del túnel, en peralte y aterrizando junto al muro.
13. TIME TRIAL con fantasma: una vuelta con un choque de frente.

## 9. Equilibrio, IA y rendimiento

- Al cerrar las etapas 1, 2 y 3: `BalanceRunner` completo, comparado con el inventario. **VECTOR gana S4 por 0,033 s**: si algo se mueve, **se avisa con los datos y no se toca ningún número** de las naves.
- 8 carreras de `circuit_01` con el piloto: golpes medios y fuertes entre rivales, impactos con el muro y atascos. **Ningún rival más de 3 s atascado.** Si pasa, se avisa: ya no hay recolocación que lo tape.
- **Rendimiento**: 8 naves juntas en la salida. Objetivo, **+0,1 ms** por paso como mucho y ningún pico nuevo.

## 10. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** | Sección 1. Informe, sin commit | Allan |
| **1 · Muro** | 2, 3, lo del muro de 7 y el dibujo de F9 | Kody → Texter → Quax |
| **2 · De frente y sin recolocación** | 4 y 5 | Kody → Texter → Quax |
| **3 · Entre naves** | 6 | Kody → Texter → Quax |
| **4 · Cierre** | 9 y valores definitivos | Texter → Quax |

La recolocación **no se quita hasta que la salida de 4.2 funcione**: van en la misma etapa.

## 11. Fuera de esta spec

- **Que un golpe gire, ladee o levante la nave**, trompos y siniestro: bloque E.
- **Velocidad, giro y frenada**: bloque D. Si suben, hay que revisar los umbrales de 4.2 y el barrido de 6.1.
- Marcha atrás.
- Cualquier recolocación nueva, aunque un circuito futuro la pida.
- Colisión en 3D completa o con la inclinación.
- Que la IA use la forma nueva para afinar los huecos.
- La curvatura del muro a lo largo del casco: se trata como recto, como hoy.

## 12. Al cerrar

- `docs/historial.md`: valores finales, lo que se aparta de la spec y las trampas.
- `docs/arquitectura.md`: las clases de 7, lo que se ha quitado en 5.2 y una línea en «Cómo añadir una nave nueva» con `HullShape` y la herramienta.
- `barreras-y-colisiones` 7 y `rivales-3-contacto` 5.2 y 5.3: una nota de que los sustituye esta spec.
- `CLAUDE.md`: versión y última spec.
