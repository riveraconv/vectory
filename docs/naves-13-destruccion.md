# VECTORY — Spec: Naves 13 · Destrucción de la nave y daño 3

Versión 1.2 · 2026-12-31 · Estado: **cerrada** (etapas 1 a 5, de la 0.53.0 a la 0.53.4; la 5, los rivales, en 17, la añadió el usuario); el usuario cambió las llamas (3.1 y 7) y el humo de tu nave (3.2), en el historial

Dos cosas que comparten efectos:

1. **Daño 3 nuevo**: el fuego, el humo, las brasas y los chispazos del nivel 3 pasan a ser los de la chatarra de la maqueta. Los de `efectos-4` se quedan cortos.
2. **Destrucción**: con un golpe fuerte **estando ya en nivel 3**, la nave queda hecha chatarra, da tumbos, se arrastra, se queda ardiendo y **se acaba la carrera**.

- **Maqueta**: `designs/naves-destruccion.html` («VECTORY · Destrucción de la nave»). Cuatro choques, «Ver la chatarra», «Conducir libre» y «Nivel 3 en marcha». https://claude.ai/artifact/PdH4hR23SZenV9kHtxpViC
- **Funciones de referencia**: `WK`, `warpP`, `wing`, `hurt`, `bendGeo`, `guts`, `burnt` (chatarra) · `destroy`, `wreckStep`, `hitP`, `RB` (caída) · `fireFx`, `soot`, `stepSoot`, `boomS`, `groove` (efectos) · `mkDead`, `sndDead`, `sndFire` (sonido) · `menu` (aviso).
- **Orden de mando**: **1) esta spec, 2) la maqueta**. Si algo no cuadra, el agente avisa antes de seguir. La pista, la conducción, los guiones de las pruebas y las luces de ambiente son aproximados y **no** son parte de la spec. La maqueta tampoco enseña el daño en las pantallas de cabina ni los arañazos.
- **Se apoya en**: `naves-12-choques`, `naves-9-colision`, `danos`, `efectos-1-choques`, `efectos-4-humo-danos`, `cascos-3d-1/2/3`, `pausa-y-resultados`, `rivales-2-clasificacion`, `sonido-7` y `sonido-8`, y sus apartados del historial.
- **Va después de cerrar `naves-12-choques`**. La etapa 1 (daño 3) **no depende de ella** y se puede adelantar.
- Rama `feature/ship-destruction`, desde `develop`. Versión: la siguiente **minor** en la etapa 1; el tercer número sube en las siguientes.
- **Con Blender**: tres cascos rotos (Tresde, etapa 2).

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Cuándo | Golpe **fuerte** en nivel 3 de daños |
| Si el golpe te lo da un rival | **También** te destruye |
| Diferencia con el siniestro | Son cosas distintas: del siniestro sales y sigues; la destrucción es el final |
| Puntos en nivel 3 | **No se suman.** Se pasa directamente a eliminado |
| Señal en el HUD | **Ninguna** |
| Destrozo | **B · Chatarra**: retorcida, con las tripas a la vista y media nave quemada |
| Final | **Humo y fuego**, sin explosión |
| Sonido | Sí |
| Aviso | Parecido al menú de pausa, con RESTART RACE y BACK TO MAIN MENU |
| Rivales | Que se destruyan **también, con el mismo sistema** y dentro de esta spec (17; antes era una segunda parte) |
| Daño 3 | Con los efectos de la chatarra |
| Valores de la maqueta | Validados. **Fuego al 70 %**; el resto, al 100 % y el aviso a los 1,2 s |

### 0.2 Propuestas de esta spec (el usuario las puede cambiar)

- El golpe que te **sube** a nivel 3 no te destruye, ni ningún otro durante **1 s**. Sin ese margen, el rebote contra el muro te podría matar sin haber visto el nivel 3.
- Un **siniestro** en nivel 3 también destruye. Por debajo sigue costando los 6 puntos de `naves-12`.
- El aviso va **abajo**, no centrado como la pausa: en el centro tapa la nave. Sale **1,2 s** después de pararse.
- La carrera no guarda **ningún récord**, como al abandonarla.
- Durante los tumbos, la cámara se pone a tres cuartos.
- Los rivales **atraviesan** la chatarra. Con la de un rival, tú también (17.3).

### 0.3 Lo que cambia de specs anteriores

- `danos` 1 y 9: ya hay destrucción.
- `efectos-4-humo-danos`: el **nivel 3** de 1, 4, 5 y 6 se sustituye por la sección 3. El nivel 2 **no cambia**.
- `naves-12-choques` 6 y 7: en nivel 3, el siniestro destruye en vez de sumar.
- `sonido`: suena el fuego del daño 3 (9).

### 0.4 Lo que no cambia

Umbrales de golpe y de nivel, consecuencias del nivel 3 (punta, giro y boost bloqueado), indicador del HUD, quemaduras, parpadeo de luces, `HullWear`. Sin trozos sueltos, sin recolocación y sin destellos a pantalla completa. En TIME TRIAL no hay daño, así que no hay nada de esto.

## 1. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. **Humo de daños**: qué sistema dibuja hoy el humo, el fuego y las brasas, su tope de bocanadas y cómo se separan los niveles 2 y 3.
2. **Dónde se decide el daño** en `naves-12`: el punto en que se sabe el nivel del golpe y el nivel de daño **antes** de sumar.
3. **Estado de carrera**: cómo añadir «destruida» sin pasar por `Finished` (que clasifica, guarda récords y abre resultados). Quién lee ese estado.
4. **Quién usa la nave del jugador** y puede fallar si deja de conducirse: `RaceTracker`, clasificación, rebufo, `ClearLine`, radar, minimapa, música y motores, visión túnel.
5. **Pausa**: qué se reutiliza de la franja, la lista de opciones y `SceneChanger`.
6. **Atributos por vértice**: si el importador de Godot conserva las UV 3 y 4 del `.glb` (`CUSTOM0`) y el color de vértice. De eso depende 4.3.
7. **Caras al revés**: en los `.glb` de los cascos hay chapas con las caras y las normales **hacia dentro** (la de arriba de BLADE y el fuselaje de VECTOR, entre otras). Confirmarlo en Blender y decir si en el juego se nota. **No se corrige aquí**: se informa.
8. **Carga**: cuánto cuesta tener cargado el casco roto de la nave del jugador, y precalentar sus shaders.
9. **Medidas de partida**: 64 carreras simuladas de `circuit_01`. Cuántas veces llega cada nave a nivel 3 y cuántas recibiría después un golpe fuerte. Es el dato para la segunda parte.

## 2. Cuándo se destruye (Kody)

Regla pura, con el nivel de daño **antes** del golpe:

- Modo RACE, carrera en marcha (ni previa ni terminada), nave del jugador.
- Nivel **3** desde hace **1 s o más**.
- Golpe **fuerte** que cuenta: contra el muro (de lado o de frente) o entre naves, **sea cual sea tu papel** (embistes, recibes o mutuo). También un siniestro.

Si se cumple: **destruida**, y el golpe no suma puntos ni pasa por el trompo ni por el siniestro de `naves-12`. Si no se cumple, todo como siempre.

- El aterrizaje, el roce y los golpes medios **no** destruyen nunca.
- Solo ocurre **una vez** por carrera.
- El nivel que se enseña en el HUD y en la cabina sigue siendo 3.

## 3. El daño 3 nuevo (Kody)

Para **todas las naves**, rivales incluidos. Sustituye al humo, el fuego y las brasas de nivel 3 de `efectos-4`. Focos: los mismos tres (`Smoke`, `Smoke_2`, `Smoke_3`).

`sp` = velocidad de la nave en m/s. **Los valores de fuego de esta spec ya llevan el 70 % aplicado**: no hay que volver a multiplicarlos.

### 3.1 Llamas

- **5 láminas** que miran a la cámara: 2 en `Smoke`, 2 en `Smoke_2` y 1 en `Smoke_3`.
- Tamaño `z` = (0,72 + 0,18 × mín(1; `sp`/60)) × (1,1 / 0,95 / 0,8 según el foco) × (1 / 0,7 según la lámina). Ancho 1,05·`z` y alto 2,05·`z` × (0,86 + 0,14 × sen), en metros.
- **De pie en el mundo**, inclinadas hacia atrás con la velocidad: arriba = normal − velocidad × mín(0,032; 0,7/`sp`). Con tope de unos **35°**: sin él, en marcha se tumban y desde la cámara de persecución **desaparecen**.
- La segunda lámina va 0,5·`z` a un lado y 0,24·`z` hacia atrás. Todas nacen 12 cm por debajo del foco.
- **Shader**: lenguas de ruido que suben, aditivo. Copiar el de la maqueta (`flames`). Rojo oscuro (1; 0,13; 0,015) → naranja (1; 0,42; 0,06) → amarillo (1; 0,80; 0,38) en la base.
- Intensidad 0,62 de noche y 1,05 de día.

### 3.2 Humo

| | En marcha (> 6 m/s) | Parada |
|---|---|---|
| Bocanadas por segundo (HIGH) | **85** | 44 |
| Radio al nacer | (0,62 + 0,12 × mín(1; `sp`/60)) × 0,8–1,2 m | 0,62 × 0,8–1,2 m |
| Vida | 1,5–2,4 s | 3,2–5,2 s |
| Opacidad | 0,74 | 0,62 |
| Gris (lineal) | 0,06 | 0,06 |

- Crece × (1 + 3,6·`u`^0,62), con `u` = edad / vida. Entra en 0,1 s y se va con (1 − `u`)^1,35.
- **Acompaña a la nave**: nace con su velocidad menos el retraso de `efectos-4` (6 %, entre 1,5 y 7 m/s) y se frena 0,75 por segundo parada, bajando a **0,08** desde 30 m/s. Con 0,75 en marcha se queda atrás y no se ve.
- Sube de 1,7 a 2,8 m/s y tiende a 1,5.
- **Naranja al nacer**: se mezcla con (1,35; 0,42; 0,10), peso 0,29, y se va en 0,42 s. Además lo ilumina el fuego de cerca.
- Se desvanece a menos de 2,6 m de la cámara, para no tapar la vista.

### 3.3 Brasas, chispazos, luz y calor

| Qué | Detalle |
|---|---|
| **Brasas** | 27 por segundo, de 5,5 cm, vida 0,8–2,5 s. Llevan el 85 % de la velocidad de la nave, suben a 1,6–4,2 m/s y culebrean |
| **Chispazos** | Cada 0,35–1,45 s, de 14 a 35 chispas de `efectos-1` desde un foco al azar, hasta unos 5 m/s respecto a la nave, con un golpe de luz corto (0,35 de la del golpe medio) |
| **Luz del fuego** | `#FF7A24`, 1,15 m por encima del centro de los focos, alcance 26 m, sin sombra, parpadeando ±22 %. De día, al 60 % |
| **Aire caliente** | Dos planos de distorsión sobre el fuego. Muy leve: con más, la barrera se deforma |

- La luz la llevan **tu nave y las 2 más cercanas** en nivel 3, con un grupo **fijo** de 3 creado al montar la carrera. Su energía en Godot se ajusta con la maqueta al lado.
- El aire caliente, solo en tu nave.

### 3.4 Cabina, calidad y topes

- **Cabina**: los focos quedan detrás, así que se ve poco. No tiene que tapar la pista. Si molesta, se avisa.
- **PARTICLES**: humo, brasas y chispazos al 25 / 50 / 100 %. Llamas y luz no cambian.
- **Tope de bocanadas**: de 300 a **1500**. Las naves a más de 80 m sacan la mitad; a más de 200 m, nada de brasas ni chispazos.
- Pausa, recolocación, RESTART y TIME TRIAL: como en `efectos-4` 7.

## 4. Los cascos rotos (Tresde)

Tres modelos: `hull_vector_wreck.glb`, `hull_blade_wreck.glb` y `hull_hammer_wreck.glb`. **Uno por nave**, el mismo dé por donde dé el golpe, y **de una pieza**.

### 4.1 Cadena

Igual que los cascos sanos: Blender sin ventana, un script determinista por nave (`art/blender/hull_<nave>_wreck.py`) que **parte del casco sano ya construido**, lo dobla, le pone tripas y exporta el `.glb` y su manifiesto. Lo común va a `art/blender/lib/wreck.py`. **Los `.glb` sanos no cambian.**

### 4.2 Doblar el casco

Mismos ejes que los cascos (X derecha, Y arriba, morro a −Z). El lado roto es el **derecho**. Pasos, en este orden:

1. **Orientar las caras hacia fuera**, pieza suelta a pieza suelta (`outward`). Si no, la chapa se ve por dentro y sale negra.
2. **Partir los triángulos** hasta que ninguna arista pase de **13 cm** en la chapa exterior y 24 cm en el resto (`dense`). Sin esto no se dobla: se quiebra.
3. **Arrugar** (`warpP`): pliegues de 7 a 17 cm, medianos y abolladuras finas, con más fuerza en el morro, el ala derecha y el techo (`hurt`).
4. **Hundir el techo**, **plegar las alas**, **aplastar el morro** y **girar el espinazo**, con la tabla de abajo.
5. **Normales**: se calculan doblando también dos tangentes de cada vértice (`bendGeo`), para conservar las aristas vivas del casco.

El ruido (`h3`, `n3`, `fold`) se copia **tal cual**, para que salga la misma chatarra que en la maqueta.

| | VECTOR | BLADE | HAMMER |
|---|---|---|---|
| **Morro**: empieza en z / largo | −1,7 / 2,3 | −2,0 / 3,2 | −2,2 / 1,6 |
| Morro: encoge / de lado / de alto | 40 % / 0,62 / −0,05 m | 36 % / 1,15 / 0,35 m | 46 % / 0,5 / 0,12 m |
| **Ala derecha**: bisagra x / ángulo | 1,05 / 62° | 0,62 / 68° | 1,05 / 50° (canard) |
| Segundo pliegue: a / ángulo / hacia atrás | 0,95 m / −58° / 0,5 | 0,55 m / −50° / 0,4 | 0,8 m / −52° / 0,75 |
| **Ala izquierda**: bisagra / ángulo | 1,5 / −20° | 0,75 / −24° | 1,25 / −17° |
| Segundo pliegue: a / ángulo / hacia atrás | 0,7 m / 16° / 0,25 | 0,5 m / 20° / 0,3 | 0,7 m / 22° / 0,35 |
| Zona de las alas en z | Todas | Desde −1,6 | Hasta −0,6 |
| **Espinazo**: z / guiñada / alabeo | 0,35 / 10° / 13° | 0,3 / −11° / 14° | 0,3 / 9° / 12° |
| **Techo**: desde y / se hunde | 0,42 / 42 % | 0,42 / 45 % | 0,62 / 50 % |
| Fuerza de las arrugas | 1 | 0,85 | 1 |

### 4.3 Desgarros, quemado y tripas

**Desgarros**: cinco por nave, como centro (x; y; z) y radio, en el casco sano:

| Nave | Desgarros |
|---|---|
| VECTOR | (1,05; 0,05; 0,9) 1,1 · (0,1; 0,2; −2,5) 1,1 · (0,55; 0,3; 1,5) 0,75 · (−1,3; 0,1; 1,7) 0,7 · (−0,25; 0,25; −0,9) 0,45 |
| BLADE | (0,62; 0,05; 0,7) 0,95 · (0,1; 0,1; −2,9) 1 · (0,35; 0,25; 1,5) 0,7 · (−0,75; 0,1; 1,5) 0,6 · (−0,2; 0,2; −1,3) 0,5 |
| HAMMER | (1,2; 0,1; −2,1) 1 · (0,2; 0,35; −2,7) 0,9 · (0,75; 0,5; 1,4) 0,9 · (−1,4; 0,1; −2,1) 0,7 · (−0,4; 0,9; 0,7) 0,6 |

- El agujero **no se corta en la malla**: lo recorta el shader con ruido, con el borde irregular.
- Para eso cada vértice guarda su **posición en el casco sano** (UV 3 y 4) y el **peso del desgarro** (color de vértice, rojo). Si el inventario dice que Godot no lo conserva, se busca otra vía **antes** de modelar.

**Esqueleto**: bajo la pintura, una copia de la chapa 5,5 cm hacia dentro que el shader recorta en cuadernas y larguerillos. Se ve por los agujeros.

**Tripas** (`guts`), dobladas igual que el casco: 13 conductos, 6 cables sueltos por desgarro, 9 cajas, 7 cuadernas en el morro y 6 larguerillos en la raíz del ala rota. Acero, cobre, goma y chapa oscura.

**Manifiesto**: triángulos, caja, los **4 focos del fuego ya doblados** y los **puntos extremos** (5.2).

| | VECTOR | BLADE | HAMMER |
|---|---|---|---|
| Triángulos en la maqueta | 105 000 | 107 000 | 162 000 |
| Focos del fuego, en el casco sano | (0,95; 0,2; 2,2) (0,25; 0,35; 0,3) (−0,8; 0,2; 2,6) (0,2; 0,15; −2,1) | (0,6; 0,2; 2,3) (0,1; 0,3; 0,5) (−0,55; 0,2; 2,7) (0,15; 0,1; −2,3) | (0,85; 0,45; 2,1) (0,1; 0,95; 0,9) (−0,8; 0,45; 2,3) (0,3; 0,4; −1,9) |

- La maqueta parte del casco ya unido por materiales. Objetivo: **≤ 130 000** triángulos y las piezas **unidas por material** (≤ 40 mallas).
- **Capturas** de cada nave desde tres cuartos, detrás y arriba, al lado de «Ver la chatarra». El usuario valida mirándolas.

### 4.4 Material quemado (Kody)

Un shader sobre los materiales del casco, **con la pintura que llevas**. Traducir `burnt`:

- **Hollín** casi negro en más o menos la mitad, sobre todo en popa y morro, con ceniza a trozos y un cerco de óxido.
- **Rayones** de metal vivo, finos y a lo largo.
- **Bordes de los desgarros** en metal quemado y, a trozos, al rojo. Se enfrían en unos segundos hasta quedar en un 42 %.
- **Sin vetas de lava** por el casco: se probaron y se comían la pintura.
- El barniz desaparece donde hay hollín. Las caras de dentro, casi negras.
- **Cristales** agrietados y a medio romper. **Luces**, apagadas.
- Valen todas las pinturas, con marcas o sin ellas.

## 5. La caída (Kody)

### 5.1 Arranque

En el mismo paso del golpe:

- Se cambia el casco sano por el roto, tapado por el fogonazo (7).
- Se apagan motor, toberas, luces, estelas, rastro e idle. **Los mandos dejan de responder.**
- Velocidad: la que queda tras el golpe de `naves-12`, más, hacia arriba, **4,2 m/s** (hasta 6,4 con el choque a 180 km/h) u **8,6** si era siniestro.
- **De frente** (`front` > 0,5): además, 7 m/s hacia atrás, y la nave cabecea de morro a 4,2 rad/s: la popa se levanta.
- **De lado**: giro del golpe × 0,75; vuelta hacia el lado contrario al golpe a 3,4–4,4 rad/s (5,2 en siniestro) y cabeceo de 0,9–1,7.

### 5.2 Sólido rígido

Clase pura, **sin el motor de física de Godot**: tiene que dar lo mismo a cualquier fps y poder probarse.

- Pasos fijos de **1/240 s**. Orientación con cuaternión, masa 1.
- Choca con los **puntos extremos** de la chatarra: entre 39 y 77 por nave, los más salidos en 110 direcciones. Van en el manifiesto.
- **Suelo**: el plano de la pista en su `s`, con peralte y pendiente. **Muro**: los bordes de la barrera, sin límite de altura: **nunca sale de la pista**.

| Parámetro | Valor |
|---|---|
| Gravedad | 14 m/s² |
| Inercia: cabeceo / guiñada / alabeo | 3,6 / 6,2 / 2,6 m² |
| Rebote (desde 2,5 m/s) | 0,22 |
| Rozamiento con suelo / muro | 0,6 / 0,3 |
| Arrastre tocando el suelo | 11 m/s² |
| Par que la endereza | 15 rad/s², al 20 % por encima de 50 m/s y completo por debajo de 10 |
| Frenado del giro en el suelo | 0,9 /s; 3,2 por debajo de 9 m/s |
| Topes | 10 rad/s de giro y 7,5 m/s hacia arriba tras los primeros 0,3 s |

- **Acaba siempre de panza**: el par la endereza sin que parezca una ayuda.
- **Parada**: por debajo de 0,7 m/s y 0,6 rad/s durante medio segundo. A los 9 s se frena a la fuerza.
- En la maqueta, 18 choques: **de 2 a 7 s**, de 9 a 360 m de recorrido y 4,8 m de altura como mucho.

## 6. Cámara (Kody)

- **Desde cualquier vista**, corta a la exterior. Desde cabina, en el mismo frame.
- Se pone a **tres cuartos** (0,95 rad) desde el lado de la pista, con el muro detrás. Se acerca un 30 % y cierra el FOV 12°. Entra con τ 0,45 s.
- Mira hacia donde va la chatarra. Si cruza la pista, cambia de lado poco a poco (τ 0,7 s).
- Al pararse, gira despacio alrededor (0,10 rad/s).
- Con el aviso, baja la vista 0,27 rad: la nave queda en la mitad de arriba.
- **Nunca atraviesa** la barrera, la pista ni el túnel.
- El golpe de cámara es el de `naves-12` 9.2. Cada golpe contra el suelo da de 4 a 17 m/s hacia abajo.

## 7. Efectos de la destrucción (Kody)

| Momento | Qué |
|---|---|
| **Al romperse** | El fogonazo y la onda del siniestro, 520 chispas de hasta 17 m/s, 20 bocanadas oscuras y luz de 3,2 |
| **Cada golpe contra suelo o muro** | 60 a 380 chispas, 5 a 14 bocanadas de polvo y luz de 0,5 a 1,8. Como mucho uno cada 0,13 s |
| **Arrastre** | 60 a 1100 chispas por segundo según la velocidad, **desde el punto que toca**. Junto al muro, luz muy baja: con más, la barrera se quema en blanco |
| **Surcos** | Hasta dos a la vez, de 4 a 10 cm. Al rojo al nacer (las marcas de `naves-12`) y una cicatriz negra que dura 90 s |
| **Fuego y humo** | Los de la sección 3, con los **4 focos** de la chatarra y 7 láminas (2, 2, 2 y 1). Crecen desde la mitad en unos 2 s |
| **Al pararse** | Mancha quemada debajo, de unos 9 m, que aparece en 2 s |

Humo de la chatarra: 30 bocanadas por segundo moviéndose y 44 parada, vida 3,2–5,2 s, y suelta el 45 % de la velocidad de la nave al nacer. Brasas: 18 por segundo.

## 8. Fin de carrera y aviso (Kody)

### 8.1 Estado «destruida»

- La carrera **termina para ti** en el momento del golpe: se paran tu cronómetro y tus vueltas.
- **Sin puesto, sin pantalla de resultados y sin récords**, ni de vuelta: como una carrera abandonada (`time-trial` 4.2).
- Los rivales **siguen corriendo** y atraviesan la chatarra. No cuenta para el rebufo ni para `ClearLine`.
- El HUD de carrera se va en 0,3 s. **No sale ningún texto** hasta el aviso.
- **ESC** antes del aviso abre la pausa de siempre, sin confirmaciones. Con el aviso puesto, no hace nada.

### 8.2 Aviso

La **franja de la pausa** (`pausa-y-resultados` 3.2), con el mismo componente:

- Sale **1,2 s** después de pararse la chatarra, con un fundido de 0,45 s. **La escena no se congela**: el fuego sigue detrás.
- 260 px de alto, pegada abajo con un margen del 5 %. Atenuado de pantalla del 45 %.
- Izquierda: **`SHIP DESTROYED`** en dos líneas, Orbitron Black de 44 px, **rojo `#FF4D5E`** con halo. Debajo, `RACE OVER`, Share Tech Mono de 16 px.
- Separador y opciones como en la pausa: **RESTART RACE** (seleccionada) y **BACK TO MAIN MENU**. Sin confirmación.
- W/S, flechas, Enter, Espacio y ratón. Una tecla que ya estuviera pulsada al salir **no** elige nada.

## 9. Sonido (Kody)

Generados por script, como los demás. Recetas en `mkDead`.

| Sonido | Qué es |
|---|---|
| **Rotura** (3,2 s) | El fuerte de la barrera y el choque de coches de `sonido-8`, encadenados y cada vez más graves, con un fondo grave corto. Volumen 1,05, encima del golpe normal |
| **Golpes de la caída** | El aterrizaje de `sonido-7` contra el suelo y el medio de barrera contra el muro, a tono 0,72–1,02 y volumen 0,35–1,1 según la fuerza |
| **Arrastre de chapa** (bucle) | Ruido áspero a tirones, **sin tono**. Volumen y brillo suben con la velocidad; tono 0,62–1,12 |
| **Motor que se muere** (3,4 s) | Baja de vueltas a trompicones hasta ahogarse. Sustituye a todas las capas del motor |
| **Fuego** (bucle) | Fondo grave que respira y crepitar blando. **También en daño 3**, a 0,18; en la chatarra, de 0,24 a 0,59 en 3 s |
| **Metal enfriándose** | Un crujido muy bajo cada 1,4–4,6 s, con la nave parada |

- Pasan por distancia, túnel y pausa. Con el aviso, el fuego baja al 75 %.
- En rivales con daño 3, el fuego solo en los 3 más cercanos.
- **Se ajusta de oído del usuario** en la etapa 4. Lo que no quiere: que suene a botella, a caja de caramelos ni a madera.

## 10. Arquitectura

| Pieza | Tipo | Qué hace |
|---|---|---|
| `DestructionRule` | Pura | Sección 2 |
| `DestructionSettings`, `SevereDamageSettings` | Datos | Valores de 5 a 8 y de 3 |
| `WreckBody` | Pura | Sólido rígido (5.2). Avisa de golpes, contacto y parada |
| `DestroyedHull` (antes `WreckVisual`) | Nodo | Casco roto, material quemado y cambio de casco |
| `SevereDamageFx` | Pura + nodo que dibuja | Sección 3. La usan el daño 3 y la chatarra |
| `WreckFx`, `WreckCamera` | Pura + nodo | 6 y 7 |
| `DestroyedMenu` | Nodo + lógica pura | 8.2, con la franja y la lista de la pausa |
| Estado de carrera | Pura | Gana «destruida» |

- **Ningún `if` por nombre de nave.** Todo sale del manifiesto y del perfil visual. Una nave nueva necesita su casco roto; **si no lo tiene**, se queda con el sano apagado y ardiendo, y se avisa en consola.
- Grupo **«Destrucción»** en el Inspector: tumbos, fuego, humo, golpe de cámara (100 % cada uno; el 100 % del fuego es el 70 % del deslizador de la maqueta), espera del aviso (1,2 s) y margen tras subir a 3 (1 s).
- **Depuración**, solo en `OS.IsDebugBuild()`: una tecla pone tu nave en nivel 3 y, con Mayúsculas, la destruye. El inventario dice cuál.

## 11. Rendimiento

- 8 naves, tres en nivel 3: **+0,4 ms** por frame como mucho en HIGH. Las ocho en nivel 3: se mide y se apunta.
- **Sin tirón** en el golpe: el casco roto de tu nave y sus shaders se cargan y precalientan al montar la carrera.
- Sin basura por paso y sin crear luces en carrera.

## 12. Pruebas

### Automáticas (Texter)

**Regla**
1. Nivel 3 y fuerte contra el muro: destruida. De frente, también. Medio, roce o aterrizaje: no.
2. Nivel 2 y fuerte que sube a 3: **no**. Otro fuerte a los 0,9 s: no. A los 1,1 s: sí.
3. Embistes, recibes o mutuo: los tres destruyen en nivel 3.
4. Siniestro en nivel 3: destruida, sin sumar puntos. En nivel 2: siniestro normal, 6 puntos.
5. TIME TRIAL, previa y carrera terminada: nunca. Un rival en nivel 3: nunca (desde la etapa 5, sí: 17.9).

**Caída**
6. Las tres naves, muro, frente, alcance y siniestro: se para en menos de **10 s**, de panza (inclinación < 35°) y dentro de la pista.
7. Ningún punto queda a más de 5 cm bajo la pista al pararse.
8. Mismo resultado a 60, 144 y 240 fps (± 1 cm). Espejo: el mismo golpe por el otro lado acaba también de panza.
9. En peralte, en pendiente y en cresta: valores siempre finitos.
10. `delta` 0: no cambia nada.

**Fin**
11. Destruida: sin puesto, sin récords, `records.json` intacto, y los rivales siguen.
12. El aviso sale 1,2 s después de parar, con RESTART RACE seleccionada. Una tecla mantenida no elige.
13. RESTART: nave sana, nivel 0, sin fuego ni surcos. Tres seguidos, sin nodos de más.

**Daño 3**
14. En HIGH: 85 bocanadas en 1 s en marcha y 44 parada (± 2), a 30 y 60 fps. LOW: una cuarta parte.
15. Nivel 2: idéntico a `efectos-4`. Niveles 0 y 1: nada.
16. A 100 m/s, las llamas no se inclinan más de 36°.
17. No pasa de 1500 bocanadas con las ocho naves en nivel 3.

**Blender**
18. El script falla si falta el esqueleto, un foco o los puntos extremos. Dos ejecuciones dan el mismo `.glb`. **Los cascos sanos no cambian.**
19. Todas las piezas con las caras hacia fuera.
20. Veinte puntos del casco doblados en Python dan lo mismo que `warpP` en la maqueta (± 1 mm).

### Manual (Quax y el usuario)

1. **Daño 3 en marcha** con las tres naves, al lado de «Nivel 3 en marcha»: se ve bien a 300 km/h y no tapa la pista.
2. Daño 3 desde cabina, de día, de noche y con lluvia. Detrás de un rival en nivel 3.
3. Las tres chatarras paradas, al lado de «Ver la chatarra», con cuatro pinturas distintas.
4. Los cuatro choques de la maqueta, repetidos en el juego.
5. Destruirse **en el túnel**, en peralte y en la cresta: la cámara no atraviesa nada.
6. Desde cabina: el corte a fuera se entiende.
7. Sonido de principio a fin, con altavoces y con cascos.
8. El aviso con teclado y con ratón. RESTART y vuelta al menú.
9. Pausa en mitad de los tumbos.
10. Una carrera entera normal: llegar a nivel 3 **avisa** y da tensión. La destrucción no parece injusta.

## 13. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** | Sección 1. Informe, sin commit | Allan |
| **1 · Daño 3 nuevo** | Sección 3 y el fuego de 9 | Kody → Texter → Quax |
| **2 · Cascos rotos** | 4. Primero VECTOR; con el visto bueno, BLADE y HAMMER | Tresde → Kody (4.4) → Quax |
| **3 · Destrucción** | 2, 5, 6 y 8 | Kody → Texter → Quax |
| **4 · Espectáculo y cierre** | 7, lo que queda de 9, 11 y valores definitivos | Kody → Texter → Quax |
| **5 · Rivales** | 17 | Kody → Texter → Quax |

## 14. Cómo queda en números

- Desde cero, hacen falta **cuatro golpes fuertes**: tres para llegar a nivel 3 y el que te destruye. Con un siniestro por medio, tres.
- Si jugando sale demasiado o demasiado poco, se avisa con los datos y **no se toca** ningún umbral sin el usuario.

## 15. Al cerrar

- `docs/historial.md`: valores finales, lo que se aparta de la spec, las medidas y las trampas.
- `docs/arquitectura.md`: las clases de 10.
- `danos` 1 y 9, `efectos-4-humo-danos` 1, 4, 5 y 6, y `naves-12-choques` 6 y 7: una nota de que los cambia esta spec.
- `CLAUDE.md`: versión y última spec.

## 16. Fuera de esta spec

- Restos como obstáculo: la chatarra se atraviesa, la tuya y la de los rivales.
- Trozos sueltos y explosión (descartados).
- Casco roto distinto según por dónde venga el golpe.
- Repetición o cámara lenta: la de la maqueta es solo para mirar.
- Reparación.
- Corregir las caras al revés de los cascos sanos: si el inventario ve que se nota, va aparte.

## 17. Etapa 5 · Los rivales también se destruyen (Kody)

Pedida por el usuario el 2026-12-31: «mismo sistema». Lo que no se dice aquí es igual que en tu nave (2, 4, 5, 7 y 9). Lo de esta sección que no sea «mismo sistema» es propuesta y el usuario lo puede cambiar.

### 17.1 Cuándo

- La regla de 2, una por rival, con **su** nivel de daño y **su** carrera: en marcha, nivel 3 desde hace 1 s o más y un golpe fuerte que cuente, contra el muro o entre naves, sea cual sea su papel. También un siniestro. El golpe no suma puntos ni pasa por el trompo ni el siniestro.
- Si dos naves en nivel 3 chocan fuerte, caen las dos.
- Un rival que ya ha llegado a meta no se destruye. Si tú has terminado o estás destruido, los demás siguen con la misma regla.
- No se toca ningún umbral. En las 64 carreras del inventario caería un rival cada **16 carreras**; contigo empujando serán más. Se vuelve a medir y se apunta.

### 17.2 La caída

El mismo sólido rígido, con los puntos extremos de su casco roto, y siempre dentro de la pista. Su piloto deja de conducir. Tu cámara no cambia: **no hay aviso ni texto**; solo la línea de consola.

### 17.3 Los restos

- Se quedan donde paran, ardiendo, **hasta el final de la carrera**. Siguen ahí en las vueltas siguientes.
- **Se atraviesan**: ni tú ni los rivales chocáis con ellos, y no dan rebufo, ni cuentan para la trazada clara, ni para los avisos.
- Salen del radar y del minimapa.

### 17.4 Clasificación

- Un destruido queda **fuera**: detrás de todos los que siguen en carrera. Entre destruidos, delante el que cayó más tarde.
- En el panel del HUD y en los resultados, en lugar del intervalo o del tiempo pone **`OUT`**. Sin tiempo estimado.
- Si cae después de llegar tú, su fila pasa también a `OUT` y baja al final. **Tu puesto ya fijado no cambia.**

### 17.5 Cómo se ve

- Su casco roto con **su pintura**, el calor de los bordes y todas sus luces, toberas y estelas apagadas.
- Los mismos efectos de 7: rotura, golpes, arrastre, surcos, mancha y fuego. Valen los mismos ajustes del Inspector.
- Los topes comunes no suben sin medir. Si falta sitio, manda lo que esté más cerca de la cámara, y tu chatarra siempre va primero.

### 17.6 Cómo suena

Las recetas de 9, desde fuera: con distancia, túnel, pausa y el filtro de cabina si vas dentro (`CabinFilter`). Rotura y golpes, en todos. Arrastre, fuego y metal, solo en los **3** más cercanos. El motor se le muere como a ti.

### 17.7 Rendimiento

- Los cascos rotos de las naves de la parrilla se cargan con la carrera, **una vez por modelo**, y se precalientan. Se mide lo que alarga la carga y la memoria que gasta.
- **Sin tirón** al romperse un rival: el peor frame, no peor que el de tu nave.
- Sana, una nave no cuesta más por frame que ahora. Con 3 restos ardiendo a la vista se mide y se apunta.

### 17.8 Depuración

**Ctrl + F2** destruye al rival más cercano (solo con `OS.IsDebugBuild()`, en RACE y en carrera).

### 17.9 Pruebas

1. Las de la regla (12, 1 a 4) con un rival. Terminado o en la previa: nunca. Dos en nivel 3: los dos.
2. Destruido: no choca, no da rebufo, no tapa la trazada de nadie y no se le recoloca ni cuenta como atascado.
3. Clasificación: va detrás de los que corren; dos destruidos, por orden de caída; `OUT` en panel y resultados; tu puesto final no cambia si cae después.
4. 64 carreras simuladas: cuántos caen y de qué nave. Todos acaban la carrera o destruidos, ninguno se queda a medias.
5. **Sin nadie destruido, la carrera es idéntica** a la de la 0.53.3, al bit.
6. Sin basura por paso. RESTART y volver al menú: sin restos ni sonidos colgados, sin nodos de más.
