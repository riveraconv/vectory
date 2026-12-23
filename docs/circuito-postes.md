# VECTORY — Spec: Circuito · Postes de luz

Versión 1.1 (tras el inventario, ver 0.4) · 2026-12-22 · Estado: **cerrada** (0.46.3; todas las etapas hechas y validadas)

Segunda de las tres specs de la **iluminación genérica** del catálogo. La primera (`circuito-luz-ambiente`) y su capa de atmósfera (`circuito-atmosfera`) están cerradas en 0.45.5. La tercera, `circuito-luz-naves`, va después y se apoya en esta.

Monta **cuatro postes de luz** en el kit de circuito. Cada circuito lleva **un solo tipo**, que se coloca solo: en el exterior de las curvas, alternando lados en las rectas, y nunca en túneles ni junto a saltos. Los más cercanos dan luz real; los demás, pintada.

| Id | Poste | Objeto |
|---|---|---|
| `post_mast` | **A · Mástil voladizo** (por defecto) | `PostMast` |
| `post_gantry` | **B · Pórtico de luz** | `PostGantry` |
| `post_halo` | **C · Columna halo** | `PostHalo` |
| `post_ledarm` | **E · Brazo LED** | `PostLedArm` |

- **Ficha «Pieza en 3D»**: `designs/pieza-postes.html`, puesta al día con esta spec.
- **Maqueta 6**: `designs/circuito-postes.html`. Funciones de referencia: `buildPost`, `layout`, `lookPosts`, `updatePostLights`, `beamMat`. La variante D (torre de focos) está **descartada**.
- **Orden de mando**: **1) esta spec, 2) la ficha, 3) la maqueta**. Si algo no cuadra, el agente avisa antes de seguir y, mientras, vale lo de más arriba.
- **Se apoya en**: `circuito-kit-base`, `circuito-suelo-pianos-barrera`, `circuito-meta-salida` (puntuales verticales y `kit_lib`), `circuito-luz-ambiente`, `circuito-atmosfera` y sus apartados del historial.
- **Rama**: `feature/track-posts`, desde `develop`. Versión: **0.46.0** en la etapa 2 (la 1 no cambia el juego), y sube el tercer número en las siguientes.

---

## 0. Decisiones

### 0.1 Del usuario (no se discuten en la implementación)

| Tema | Decisión |
|---|---|
| Tipos | A, B, C y E quedan preparados. **Uno por circuito**, A por defecto |
| Prueba | **Un tipo en cada circuito**, para probar los cuatro jugando: `circuit_01` A, TEST OVAL C, TEST HILLS E y Circuit_Tunnel-Test B (el reparto concreto es propuesta) |
| Reparto | Sin cargar el escenario. Curvas cada ~30 m por fuera; rectas cada ~60 m alternando lados; el pórtico, cada ~120 m |
| Dónde no | Dentro de un túnel, a menos de 40 m de sus bocas y cerca de saltos grandes |
| Haz | **Sutil, bastante translúcido y que no moleste** |
| E | Columna sobre la barrera y un solo brazo inclinado; la luz sale del propio brazo, sin luminarias |

### 0.2 Correcciones a la ficha del 11 de diciembre

La ficha se hizo con una barrera y una losa simplificadas. Con las piezas reales (`barrier_panels`: espalda en x = 1,05; `track_slab`: canto en x = 1,60, medido desde el borde de la pista) no cabía. Se cambia:

| Qué | Antes | Ahora | Por qué |
|---|---|---|---|
| Base de A | x = 1,55, placa de 1,30 m | eje en **x = 1,75** sobre una **ménsula** (3.3) | La placa se metía 15 cm en la barrera y colgaba 60 cm de la losa |
| Base de C | x = 1,55 | eje en **x = 1,75**, con ménsula | La columna inclinada atravesaba el labio de la barrera |
| Base de E | x = 0,67, placa de 0,90 m de ancho | eje en **x = 0,78**, placa de **0,50 m** | El labio solo mide 52 cm (de 0,53 a 1,05): la placa volaba sobre la pista |
| Anillo azul de A | y = 3,0 | **y = 3,4** | A 3,0 lo tapaba el labio (2,96) |
| Luces reales de B | 4 por pórtico | **2 por pórtico**, más abiertas | Con 4, el grupo de 6 no llega ni a dos pórticos |
| Zona de salto | 60 m | 70 m antes y 260 después, en los cuatro tipos | En TEST HILLS se despega hasta 75 m antes de la cima y, sin boost, se aterriza hasta 243 m después |
| Peralte | — | Altura en el borde real, base inclinada con la pista y poste vertical; B, solo en pista plana | Ver 3.3 y 4.3 |
| Colores | Los de la maqueta | Los de `Palette` del kit | Regla 7 del catálogo |

### 0.3 Propuestas de esta spec (el usuario las puede cambiar)

- **`PostExclusions`** en el `TrackDefinition`: tramos sin postes puestos a mano, por si uno queda mal en un circuito concreto.
- **Los postes no suenan** ni tienen colisión.

### 0.4 Cambios de la v1.1 (inventario, aceptados por el usuario)

1. **La base va aparte y se inclina con la pista** en A, C y E; el poste sigue vertical (3.1, 3.3, 3.7 y 4.3). Con una sola pieza vertical, a 25° la placa de E quedaba unos 6 cm en el aire y la ménsula de A y C no casaba con el canto.
2. **B, solo en pista plana** (≤ 0,1°): con 6°, un lado flotaba unos 2,3 m y el otro se hundía lo mismo.
3. **Cresta: 260 m después para todos.** Con boost se puede volar hasta unos 390 m: pegado al borde aún se podría atravesar un brazo. Se acepta; los postes no tienen colisión.
4. **Radio de B:** no va por debajo de **140 m**, medido en su `s` y a ±10 m. Las curvas de 150 m de los circuitos bajan a 125 en algún punto por el muestreo.
5. **Cifras de 4.6 recalculadas** con el código del repo.
6. Notas técnicas en 3.8, 4.1, 4.5, 5.1, 5.3 y 6.

**Referencia de rendimiento** (RACE, 1600 × 900, sin vsync, editor abierto, suelo A, 20 s por vista): media de 5,6 a 7,8 ms en persecución y de 6,7 a 8,4 en cabina; p99 de 8,7 a 12,6; de 0 a 5 frames de más de 16,7 ms; GPU de la vista principal, 2,2–2,5 ms. Con mucho ruido entre tomas: el coste se mide con y sin postes en la misma sesión (sección 8). No medir con `--audio-driver Dummy`: mete picos falsos de ~17 ms unas 12 veces por segundo.

## 1. Etapa 0 · Inventario (Allan) · hecha

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1**.

1. **Luces y sombras**: capas de la barrera, el resto del kit, los cascos y los rivales. Confirmar en 4.7.2 `ShadowCasterMask` y `ShadowOpacity` en `SpotLight3D`. Según la documentación, lo que queda fuera de `LightCullMask` **sigue dando sombra**.
2. **Sombras posicionales**: tamaño y reparto del atlas (`project.godot`), y si hoy hay alguna luz posicional con sombra en carrera.
3. **`KerbPlanner.Curves`**: que se puede llamar al montar, con el lado de cada curva, y qué da en los 4 circuitos (comparar con 4.6).
4. **Vuelo en TEST HILLS**: dónde aterriza y la altura máxima sobre la pista, con el piloto y a la velocidad máxima. Si se pasa de los márgenes de 4.4, se propone otra cifra.
5. **Manifiesto y `TrackKitBuilder.AddPoint`**: qué hace falta para los datos de foco (3.8) y para montar con `MultiMesh` (4.5).
6. **Sondas de reflejo**: cuándo se capturan, para que los postes estén ya puestos.
7. **Medida de referencia**: sección 8.

## 2. Bases comunes

### 2.1 Coordenadas

Las del kit: **x** lateral, **y** altura, **z** en el sentido de la marcha. En A, C y E (anclaje **Borde**, lado derecho) x = 0 es el borde de la pista, a 20 m del eje, **x positiva es hacia fuera** y negativa hacia la pista. El lado izquierdo es el espejo. En B (anclaje **Eje**) x = 0 es el eje.

### 2.2 Medidas que mandan

| Referencia | Valor |
|---|---|
| Barrera | cara en x = 0,50, labio de 0,53 a 1,05 a y = 2,96, espalda en x = 1,05 |
| Losa | canto en x = 1,60, de y = 0 a −1,50; línea naranja de −0,55 a −0,70 |
| Gálibo sobre la pista | nada por debajo de **y = 9,5** entre las dos barreras, salvo C (el halo, a 9,1, sobre el borde) y el arranque del brazo de E |

Los postes son **verticales**: solo giran en planta. Las **bases** de A, C y E siguen la superficie de la pista (peralte y pendiente).

## 3. Etapa 1 · Blender (Tresde)

### 3.1 Archivos

| Archivo | Qué es | ¿Git? |
|---|---|---|
| `art/blender/kit/light_posts.py` | Los cuatro postes, sobre `kit_lib.py` | Sí |
| `assets/track_kit/light_posts/light_posts.glb` | Los siete objetos: `PostMast`, `PostHalo` y `PostLedArm` con sus bases `PostMastBase`, `PostHaloBase` y `PostLedArmBase`, y `PostGantry` entero | Sí |
| `assets/track_kit/light_posts/light_posts.manifest.json` | Manifiesto | Sí |
| `art/blender/out/kit/light_posts/` | `.blend` y capturas | No |

- Se lanza con `run_kit.ps1 light_posts`. **Lo que vale es el script**, y dos ejecuciones dan el mismo `.glb`.
- **Un solo `.glb`**: las piezas puntuales no usan el anclaje del manifiesto, el lateral lo pone quien coloca.
- **Poste y base comparten origen y ejes** (los de 2.1): en llano, juntos, dan la pieza completa. Los `L_*` van con el poste.
- Trampas del historial que tocan aquí: la raíz no puede llamarse como una pieza puntual; las UV de las partes biseladas se recalculan desde la posición (`joined_object`); los pernos van en una malla **sin bisel**.

### 3.2 Acabado común

- **Biseles** con weighted normals: 3 cm en las piezas grandes, 1,5 cm en perfiles y 0,8 cm en lo pequeño.
- **Cilindros** de 24 lados o más (32 en el halo). Que de cerca, en «pie de pista», no se vean facetas.
- **Nada de cajas lisas**: juntas, tapas de registro, pernos, cordón de soldadura y paso de cables, según cada pieza. La maqueta decide la silueta; el acabado sale de aquí.
- **Máscaras de color de vértice**: **R** desgaste (aristas, pernos, primer metro), **G** suciedad (de 0,6 en la base a 0,1 a 3 m), **B** luz (1 en lo emisivo, 0 en lo demás), **A** libre (1).

| Material | Superficie |
|---|---|
| `M_PostPaint` | Brazos, columnas claras, viga y carcasas |
| `M_PostMetal` | Mástil de A, ménsulas, placas, radios y remates |
| `M_PostLens` | Difusores, tiras, halo y lentes |
| `M_PostAccent` | Filos y anillo azules |

### 3.3 Ménsula (A, B y C)

En A y C es la base aparte (`PostMastBase`, `PostHaloBase`); en B forma parte del pórtico.

Detrás de la barrera solo quedan 55 cm de losa, así que el poste se cuelga del canto. En `M_PostMetal`, con el eje del poste en x = `Xp`:

1. **Plataforma**: de x = 1,10 a `Xp` + 0,65, de y = −0,02 a 0,10, y 1,30 m en z. Apoya en la losa hasta x = 1,60 y vuela el resto.
2. **Placa de anclaje** pegada al canto: x de 1,60 a 1,65, y de −0,02 a −1,35, 1,10 m en z, con **6 pernos** en dos columnas.
3. **Dos cartelas** triangulares en z = ±0,35, de 4 cm: del borde de fuera de la plataforma al pie de la placa, con un aligeramiento redondo de Ø 0,28.
4. **Placa base** del poste: 0,90 × 0,06 × 0,90 m, con **8 pernos** y 4 rigidizadores.
5. **Paso de cables**: tubo de Ø 6 cm del pie del poste al canto.
6. **Vaso** (solo A y C): cilindro de Ø 0,64 bajo la plataforma, de y = −0,02 a −0,25, que recoge el pie del poste.

**Unión poste–base** (A y C): el pie del poste baja hasta **y = −0,05**, por dentro de la placa base y del vaso, y la placa lleva un collarín de 4 cm de alto alrededor. Con la base inclinada **25°** respecto al poste no se ve hueco, ni asoma el pie por debajo.

La placa tapa un metro de la línea naranja de la losa. Es aposta: el poste se ve anclado.

### 3.4 A · Mástil voladizo (`PostMast`) · ≤ 4.500 triángulos

`Xp` = **1,75**.

1. **Mástil** (`M_PostMetal`): troncocónico, Ø 0,48 → 0,26, de y = 0,16 a 13,10, con el pie prolongado hasta −0,05 (3.3). Tapa de registro de 0,16 × 0,50 m a y = 1,2, mirando hacia fuera, y dos anillos de unión a y = 4,5 y 9,0.
2. **Anillo azul** (`M_PostAccent`): toro de r 0,27 y tubo 0,05 a **y = 3,40**, en un collarín de 14 cm de alto.
3. **Brazo** (`M_PostPaint`): 6,80 m, de x = +1,85 a −4,95, centro a y = 13,05, subiendo 3° hacia la pista. Sección que se afina de 0,34 × 0,36 a 0,20 × 0,30, con un nervio longitudinal hundido a cada lado.
4. **Nudo**: abrazadera con 4 pernos y **tornapunta** de 1,2 m a 45° por debajo.
5. **Luminaria**, centrada en x = **−4,65**, y = 12,95: carcasa (`M_PostPaint`) de 2,50 × 0,20 × 0,80 colgada del brazo con dos soportes, y 5 aletas de disipación arriba.
6. **Difusor** (`M_PostLens`): 2,30 × 0,62 m, hundido 1 cm en un marco de 4 cm, mirando abajo, a y = 12,84.
7. **Filo azul** (`M_PostAccent`): 3 × 4 cm a lo largo de los dos cantos largos (z = ±0,41).
8. **`L_mast`** en (−4,65; 12,75; 0).

### 3.5 B · Pórtico de luz (`PostGantry`) · ≤ 14.000 triángulos

Anclaje Eje. Un solo objeto que cruza la pista.

1. **Dos ménsulas** con `Xp` = 1,85, es decir, con las columnas en x = **±21,85** desde el eje.
2. **Columnas** (`M_PostPaint`): 0,55 × 0,75 m, de y = 0,16 a 11,55, con aristas achaflanadas de 6 cm y una junta cada 2,8 m.
3. **Filo azul** (`M_PostAccent`): 6 cm de ancho y de y = **3,2** a 10,2, hundido en la cara de cada columna que mira a la pista.
4. **Viga** (`M_PostPaint`): cajón de 44,6 × 0,90 × 1,30 a y = 11,30, con panelado cada 2,75 m, tapas en los extremos y **cartela** de 1,2 m en cada encuentro con la columna.
5. **Cajón inferior** (`M_PostMetal`): 44,6 × 0,25 × 0,60 a y = 10,78.
6. **Tira continua** (`M_PostLens`): 41,0 × 0,32 m a y = 10,64, en un canal con bordes de 3 cm.
7. **Cuatro luminarias** (`M_PostMetal`, con difusor `M_PostLens`) en x = ±4,35 y ±13,85: carcasa de 1,60 × 0,28 × 1,00 y difusor de 1,40 × 0,80 a y = 10,35.
8. **`L_gantry_1` y `L_gantry_2`** en (±9,10; 10,25; 0): una por cada dos luminarias. Los charcos pintados siguen siendo cuatro.

### 3.6 C · Columna halo (`PostHalo`) · ≤ 5.000 triángulos

`Xp` = **1,75**.

1. **Zócalo** (`M_PostMetal`): Ø 0,40 × 0,50 m, vertical, con el pie prolongado hasta y = −0,05 (3.3) y el corte de arriba a la inclinación de la columna. Una **brida** inclinada y alargada recoge la columna, que a esa altura va 7 cm hacia la pista.
2. **Columna** (`M_PostPaint`): Ø 0,30 → 0,18, 9,0 m, inclinada **8°** hacia la pista, con una ranura vertical de 2 cm en la cara de fuera. A la altura del labio pasa por x = 1,33, a 13 cm de la barrera.
3. **Cabeza** (`M_PostMetal`): disco de Ø 1,10 × 0,16 en (0,47; 9,11), con el canto redondeado y 12 aletas por arriba. Va inclinada con la columna.
4. **Halo** (`M_PostLens`): toro de r 0,95 y tubo 0,07 alrededor de la cabeza, con una cuna metálica por fuera de un tercio del tubo.
5. **Tres radios** (`M_PostMetal`) de la cabeza al halo, de perfil fino.
6. **Lente** (`M_PostLens`): Ø 0,96 por debajo de la cabeza, ligeramente cóncava.
7. **`L_halo`** en (0,46; 8,95; 0).

### 3.7 E · Brazo LED (`PostLedArm`) · ≤ 4.000 triángulos

Va sobre el labio de la barrera, con el eje en **x = 0,78**. Su y = 0 es la de la pista, como las demás.

1. **Placa** (`M_PostMetal`): 0,50 × 0,12 × 0,90 m sobre el labio, de y = 2,94 a 3,06, con 6 pernos y un **estribo** por la espalda de la barrera hasta y = 2,30. Es la base aparte (`PostLedArmBase`): se inclina con la barrera.
2. **Columna** (`M_PostPaint`): Ø 0,40 → 0,30, de y = 3,06 a 8,25, con el pie prolongado hasta 2,90 por dentro de la placa y anillo de unión a y = 5,6. La placa lleva un collarín de 4 cm; a 25° no se ve hueco.
3. **Rótula**: cilindro de Ø 0,44 × 0,40 con el eje en z y tapa atornillada a los dos lados. Sustituye a la esfera de la maqueta.
4. **Brazo** (`M_PostPaint`): 6,60 m desde (0,78; 8,25), a **54,4°** de la vertical hacia la pista; la punta queda en (−4,59; 12,09). Se afina de **0,44 a 0,32 m**, con **0,40** de grueso, incluido el bisel de 5 cm (validado: con 0,34–0,22 × 0,30 no cabían la tira y los dos filos).
5. **Tira LED** (`M_PostLens`): 6,30 × 0,20 m por la cara de abajo, en un canal de 1,5 cm.
6. **Filo azul** (`M_PostAccent`): 5 cm a cada lado de la tira.
7. **Punta** (`M_PostLens`): tapa de Ø 0,20 encendida.
8. **`L_ledarm`** en (−2,10; 9,95; 0), a media tira.

Pórtico, luminaria y brazo no llevan texto ni marcas.

### 3.8 Manifiesto y límites

- Cada `L_*` guarda, además de energía, alcance y color de `Palette`, **`spot_angle`** y **`direction`**. Son campos **opcionales**: sin ellos, un `L_*` sigue siendo como hasta ahora. `kit_lib.write_manifest` hoy no los escribe: hay que añadirlos, sin cambiar los manifiestos de las demás piezas.
- Los colores `KitPost*` (5.1) aún no están en `Palette`: van en `pending_colors` hasta la etapa 3.

| Punto | Ángulo (medio) | Dirección (x, y, z), sin normalizar | Alcance |
|---|---|---|---|
| `L_mast` | 52° | (−2; −12,75; 0) | 70 m |
| `L_gantry_1`, `_2` | 60° | (0; −1; 0) | 70 m |
| `L_halo` | 52° | (−2; −8,95; 0) | 70 m |
| `L_ledarm` | 60° | (−2; −9,95; 0) | 70 m |

- Los **límites de triángulos** cuentan poste y base juntos. Suben respecto a la ficha para que el acabado sea de primera. Si no cabe, se avisa con la cifra antes de simplificar.
- Comprobaciones del script: contrato completo; en A y C, **ningún vértice entre x = 0,50 y 1,05 por debajo de y = 2,96**; nada por debajo del gálibo de 2.2 (las dos, en llano); los siete objetos, con el origen común.

### 3.9 Capturas

Persecución, cabina y pie de pista del kit, con barrera y losa puestas, y de cada poste: entero, base con la ménsula (o la placa sobre el labio), cabeza desde abajo y máscaras. De A, C y E, además, la unión de la base a **25°**. Tresde las compara con la ficha antes de entregar. **El usuario las valida**.

## 4. Etapa 2 · Montaje (Kody)

### 4.1 Datos del circuito

En `TrackDefinition`, solo visual y **fuera de la firma**:

| Campo | Valor por defecto | Qué hace |
|---|---|---|
| `PostStyle` | `Mast` | `None`, `Mast`, `Gantry`, `Halo`, `LedArm` |
| `PostExclusions` | vacío | Tramos (inicio, fin) sin postes. Pueden cruzar la meta |

- Los `.tres` de los cuatro circuitos llevan su `PostStyle` puesto: `circuit_01` `Mast`, `test_oval` `Halo`, `test_hills` `LedArm` y `circuit_tunnel_test` `Gantry`.
- `Track.ForcePostStyle` en el Inspector, solo de depuración, como `ForceAmbience`.
- Cuatro fichas `TrackPieceDef` en `assets/track_kit/light_posts/`, con `KitAutoPlace.LightPosts` y `Replaces` vacío. Solo se monta la del tipo elegido. Con `RealLights = false`, y los postes fuera de `KitPlacements`.
- Sus `L_*` **no pueden entrar en la fila de la barrera** (trampa conocida de `BarrierLightLayout`): van en una lista propia, como las del túnel.

### 4.2 Reparto (`LightPostLayout`, puro)

**A, C y E**

1. Curvas: las de `KerbPlanner.Curves` con sus valores de siempre (radio ≤ 600 m, 40 m o más). Lo demás es recta.
2. **Curva** de largo `L`: `n = max(1, suelo(L / 30))`. Los postes, en `inicio + (i + 0,5) · L / n`, en el lado de **fuera**.
3. **Recta** de largo `L`: ninguno si `L` < 60; si no, `n = suelo(L / 60)` y el mismo centrado. Alternan derecha e izquierda con un contador que sigue de una recta a otra, empezando por la derecha en la primera recta después de la meta. La recta que cruza la meta cuenta como la última.
4. Se quitan los que caen en una zona prohibida (4.4). **No se mueven** y el contador no cambia.

Así nunca hay dos a menos de 30 m, que es lo que hace que las luces reales alcancen (6.1).

**B**

1. `n = redondeo(vuelta / 120)`, en `(i + 0,5) · vuelta / n`.
2. Si cae en zona prohibida, busca hueco a ±5, ±10… hasta ±40 m, primero hacia delante. Si no lo hay, no se pone.
3. Nunca a menos de **80 m** del pórtico vecino, tampoco al cerrar la vuelta.

### 4.3 Colocación y peralte

- `TrackBender.PointFrame` en vertical parte de la altura **del eje**. En un peralte de 25°, el borde está 9 m por encima, así que el poste quedaría enterrado. Hay que darle el punto real: `p = Frame.PointAt(s, lateral, 0)`, y de ahí `Height = p.Y − P(s).Y` y el lateral **en planta**.
- **La base** (A, C y E) va con el marco completo de la pista en esa `s` (tangente, normal y lado), así que casa con la losa y con la barrera. El poste, vertical, pasa por el mismo punto: en A y C, `PointAt(s, 21,75, 0)`.
- En E, el punto es el del labio: `PointAt(s, 20,78, 2,96)` menos 2,96 en vertical.
- B parte del eje y es de una pieza: solo va en pista **plana de lado a lado (≤ 0,1°)**, medida en su `s` y a ±10 m.
- B tampoco va donde el **radio** baja de **140 m**, medido igual.

### 4.4 Zonas prohibidas

| Zona | A, C y E | B |
|---|---|---|
| Túneles y bocas | 40 m | 40 m |
| Meta y checkpoints | 12 m | 40 m (para no tapar los carteles) |
| Cresta (`CrestWarnings`) | de −70 a +260 m | de −70 a +260 m |
| `PostExclusions` | sí | sí |

### 4.5 Construcción

- **`MultiMesh`**, no un `MeshInstance3D` por poste: con el montaje de las puntuales, `circuit_01` serían más de 350 llamadas de dibujo.
- Un `MultiMesh` por **lado y trozo de 400 m** de `s` (poste y base, uno cada uno), para que se descarten los que no se ven. El lado izquierdo usa la malla reflejada, no una escala negativa.
- Los postes no dependen de `s` en el material: `detail_on_uv = true`.
- Van en una **capa propia** más la 13 (la de las sondas), no en la 1 ni la 2: si las comparten, no se pueden quitar de la sombra de sus propios focos (5.3). **Dan sombra con el sol**. Se montan antes de capturar las sondas de reflejo.
- Al montar, una línea: `[Track] Light posts: Mast, 88 placed, 4 skipped`.

### 4.6 Cuántos salen

Calculado fuera del juego con el código y los datos del repo (v1.1). Si el montaje da otra cifra, se busca por qué antes de seguir:

| Circuito | A, C o E | en curva / en recta | Quitados | B |
|---|---|---|---|---|
| `circuit_01` | **88** | 52 / 36 | 4 (meta y checkpoints) | 31 de 35 |
| TEST OVAL | **36** | 24 / 12 | 2 | 9 de 13 |
| TEST HILLS | **44** | 32 / 12 | 6 (4, por la cresta) | 10 de 18 |
| Circuit_Tunnel-Test | **41** | 31 / 10 | 9 (7, por el túnel) | 15 de 18 |

## 5. Etapa 3 · Materiales y luz real (Kody)

### 5.1 Materiales

| Material | Shader | Color (`Palette`) | Valores |
|---|---|---|---|
| `M_PostPaint` | `kit_paint` | `KitPanelLight` | rugosidad 0,42 · barniz 0,6 |
| `M_PostMetal` | `kit_metal` | `KitGraphite` | metal 0,85 · rugosidad 0,32 |
| `M_PostLens` | `kit_emissive`, patrón nuevo **12** | el del tipo | `anim_base` 0,6 · `anim_amp` 3,6 · `track_lights_exempt` |
| `M_PostAccent` | `kit_emissive`, patrón 0 | `KitBarrierGlow` | intensidad 3, con `vectory_track_lights` como la barrera |

- Colores nuevos en `Palette`: `KitPostMast` `#E4EEFF`, `KitPostGantry` `#C8F6FF`, `KitPostHalo` `#B4CCFF`, `KitPostLedArm` `#B8F0FF`. La lente, la luz real, el charco y el haz usan **el mismo**.
- **Patrón 12**: `I = anim_base + anim_amp · vectory_posts.x`. El **halo** de C no se apaga de día: mínimo 1,0 (vale también para su lente, que comparte material). En `kit_emissive`, su rama va **antes** de `pattern >= 8`, que es la del túnel.

### 5.2 Por ambientación

Dos campos nuevos en `TrackAmbience`, en «Luces», y un global `vectory_posts` (x luz, y haz) que pone `RaceAmbience` al montar y deja a 0 al salir:

| | n1 noche | n2 lluvia | d1 bruma | d2 día limpio | d3 atardecer |
|---|---|---|---|---|---|
| `PostLight` | 1,00 | 1,10 | 0,35 | 0,08 | 0,65 |
| `PostBeam` | 0,05 | 0,10 | 0,06 | 0 | 0,04 |

Van aparte de `TrackLights` (que de día se queda en 0,35–0,70): un poste a pleno sol tiene que verse casi apagado.

`PostBeam` ya lleva los valores bajados tras la etapa 4 (los de la maqueta, 0,35 / 0,80 / 0,25 / 0 / 0,15, daban el cante). **Los demás son los de la maqueta 6, hecha antes de la atmósfera.** Con la exposición más baja y la viñeta de 0.45 lo normal es que se queden cortos o largos. Se añaden al grupo de **ajuste en vivo** de `RaceAmbience` y a la línea de F11, y los finales los decide el usuario **jugando**.

### 5.3 Luces reales (`LightPostPool` y `LightPostLights`, puro)

**6 `SpotLight3D` fijas**, creadas al montar. En carrera solo cambian valores.

- Con `d = s del poste − s de tu nave` (con vuelta), el **peso** es:
  `w(d) = smoothstep(−30, −15, d) · (1 − smoothstep(95, 135, d))`
- La ventana mide 165 m y los postes van a 30 m o más: **nunca hay más de 6**. En B, 3 pórticos a 2 luces. Cada luz entra y sale con `w = 0`, así que no hay saltos.
- Energía: `E · PostLight · w`. Alcance y ángulo, los de 3.8. `E` **se calibra en el juego** (5.4): las candelas de three.js no se pueden pasar tal cual.
- **Sombra** en 2 de las 6. Las luces con sombra van a los postes con `|d| < 30`, y su `ShadowOpacity` sube con `1 − smoothstep(15, 30, |d|)`. Un poste pasa de una luz sin sombra a otra con ella cuando la opacidad es 0. **Nunca se cambia `ShadowEnabled` en carrera** (cambia el shader).
- **Qué alumbran**: todas las piezas del kit, **también la barrera**, porque el foco le llega desde arriba. **No** los cascos ni las cabinas: eso es `circuito-luz-naves`.
- **Quién da sombra**: las naves y las piezas, no el propio poste ni los de alrededor (`ShadowCasterMask`; los postes, en su capa propia, 4.5).
- La sombra de **tu nave** solo se ve en persecución: en cabina el casco está oculto. Las de los rivales, en las dos.
- Una luz con energía 0 sigue costando, y su sombra también: las que no se usan van con `Visible = false`.

### 5.4 Calibrado

1. Noche (`n1`), suelo A, A · Mástil, nave parada bajo un poste. `E` de forma que el centro del charco quede entre **1,5 y 2 veces** más claro que el suelo junto a una luz de la barrera. El poste manda, pero la barrera se sigue leyendo.
2. Con el suelo Wipeout HD, más claro, no se puede quemar.
3. `n2`: el suelo mojado refleja la luminaria. Es lo más vistoso; que no deslumbre en cabina.
4. `d2`: con la luz casi a 0, los postes se notan por su **sombra**.
5. Los otros tres tipos se igualan a A **por luminancia en el suelo**, no por energía.

## 6. Etapa 4 · Luz pintada y haz (Kody)

### 6.1 Charcos de luz

Los postes que no tienen luz real la llevan pintada. **Una malla por circuito** (`LightPostPools`), hecha al montar.

- Un parche por punto de luz visible (uno en A, C y E; cuatro en B): elipse de **19,5 m** a lo ancho por **15 m** a lo largo (en B, 17 × 13), centrada 2 m hacia la pista desde la luz.
- Rejilla de 12 × 10 que **sigue la pista** (crestas y peraltes) y la altura de los pianos (`Track.VisualSurface`), 2 cm por encima. Se recorta en ±20,4 m: no se sube a la barrera.
- Shader `post_pool`, en suma, sin escribir profundidad:
  - caída radial de `dotDecal`: 1 en el centro, 0,55 al 35 %, 0,15 al 70 % y 0 en el borde;
  - `color · 0,32 · PostLight · (1 − w(d))`, con la **misma `w`** calculada en el shader (`vectory_player` da la `s` de tu nave; la del poste va en UV2);
  - se apaga con `vectory_fog` y la **niebla de altura**, con el mismo `fog_keep` que los demás.
- Charcos y haces van en la capa 14, que las sondas no capturan. Los dos shaders llevan su copia de `fog_keep`, y la ventana de `w` entra por uniformes, los mismos valores que en C#.
- En B, los cuatro charcos no se mueven hacia la pista: van centrados bajo su luminaria.
- El 0,32 se ajusta para que el paso de pintada a real **no se note**.

### 6.2 Haz

`MultiMesh` de conos abiertos (`post_beam`), de la luz a la pista: 7,5 m de radio abajo y 40 lados. En B, uno por luminaria.

- Fórmula de `beamMat`: `color · v^1,6 · PostBeam · |N·V|² · 0,45`, con `v` de 1 arriba a 0 en el suelo. Al llegar a 0 abajo, no marca un borde en la pista.
- **Que no moleste**:
  - se apaga cerca de la cámara, `smoothstep(6, 18, distancia)`: al atravesarlo, **no hay fogonazo**, tampoco en cabina;
  - tope de **0,25** de brillo en suma. Si dos se cruzan, el fondo se sigue viendo;
  - con `vectory_fog`, y sin parpadeo ni movimiento.
- Con `PostBeam` a 0 (`d2`) el nodo se oculta **al montar**, no en carrera.
- No depende de PARTICLES.

## 7. Arquitectura

| Pieza | Tipo | Qué hace |
|---|---|---|
| `LightPostLayout` + `LightPostSettings` + `LightPostSpot` | Pura | Reparto y zonas prohibidas (4.2 y 4.4) |
| `LightPostLights` | Pura | Peso, reparto de las 6 luces y opacidad de la sombra (5.3). Búferes fijos |
| `LightPosts` | Nodo, hijo de `Track` | `MultiMesh`, charcos y haces. Nada por frame |
| `LightPostPaint` | Pura | Charcos y haces: puntos de luz, malla y conos (6) |
| `LightPostPool` | Nodo | Las 6 `SpotLight3D` |

Grupo **«Postes de luz»** en el Inspector de `Track`: separaciones, márgenes de 4.4, `E` por tipo, ventana de `w`, fuerza del charco y tope del haz. Los valores validados pasan al código.

## 8. Rendimiento

- **Cómo se mide**: 1600 × 900, sin vsync, con el piloto, en persecución y cabina, `n2` y `d2`, en `circuit_01` y Circuit_Tunnel-Test. Bloques alternos con y sin postes, repetidos en orden inverso y cruzados por tramo (trampa del historial).
- **Objetivo**: **+0,6 ms** de media como mucho, y **ningún pico nuevo**.
- Lo que más puede costar son las 2 sombras y los haces superpuestos. Si se pasa, se propone por este orden: menos resolución de sombra, sombra solo en 1 luz, haces solo hasta 250 m. **No se recortan los postes ni su acabado.**
- Primera carrera tras arrancar: comprobar que no se compilan shaders al encontrar el primer poste.

## 9. Pruebas

### Automáticas (Texter)

1. Reparto en los 4 circuitos: cifras de 4.6, separación ≥ 30 m (B, ≥ 80 m), y lo mismo en dos cálculos.
2. En curva, siempre por fuera (derechas e izquierdas); en recta, alternando también al saltar uno quitado.
3. Zonas prohibidas: túnel, meta, checkpoints, cresta y `PostExclusions`, con casos que cruzan la meta.
4. B: nunca con más de 0,1° ni donde el radio baja de 140 m; busca hueco en el orden dicho y, si no hay, no se pone.
5. Altura en peralte: en TEST HILLS a 25°, el pie del poste cae en `PointAt(s, 20 + Xp, 0)` (E, en el labio) y la base lleva la normal de la pista (± 1 cm).
6. `w(d)`: 0 en −30 y 135, 1 entre −15 y 95, y bien al cruzar la meta.
7. Las 6 luces, dando una vuelta entera a pasos de 1 m: nunca hacen falta más de 6, ningún punto cambia de luz con peso mayor que 0 salvo al pasar a la de sombra, y ahí la opacidad es 0.
8. `PostStyle = None`: nada montado. La **firma** de los 4 circuitos no cambia.
9. Los 5 `.tres`: `PostLight` entre 0 y 1,5, y `PostBeam` entre 0 y 1.
10. El manifiesto con y sin datos de foco; las piezas de antes se leen igual.

### Manual (Quax y el usuario)

1. Los cuatro tipos, cada uno en su circuito: bien anclados, sin meterse en la barrera ni flotar. En el peralte de TEST HILLS, también.
2. En curva se leen como una guía por fuera; en recta no cargan.
3. Nada en el túnel ni en sus bocas. En el salto de TEST HILLS no se atraviesa ninguno.
4. Marcador de meta, semáforo y carteles, sin tapar.
5. De noche, a 500 km/h: la luz pasa por la pista y la barrera con ritmo, sin saltos ni parpadeos, y el cambio de pintada a real no se ve.
6. En persecución, la sombra de tu nave barre el suelo al pasar bajo un poste y aparece y desaparece suave.
7. Las 5 ambientaciones, en persecución y cabina: valores de 5.2 a gusto del usuario.
8. Haz: se ve de lejos con niebla y lluvia, no molesta y no da fogonazo al cruzarlo.
9. Los dos suelos; en mojado, reflejos sin deslumbrar.
10. Con BLOOM a 0, sin glow.
11. En pausa no cambia nada. Menú y selectores, igual que antes.
12. Récords y fantasmas de `circuit_01`, intactos.
13. Con `ForcePostStyle = None`, la imagen es la de 0.45.5.

## 10. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** (hecha) | Sección 1. Informe, sin commit | Allan |
| **1 · Blender** (hecha) | Sección 3. Se valida con capturas | Tresde → Texter (contrato) |
| **2 · Montaje** (hecha) | Sección 4, con materiales provisionales. **0.46.0** | Kody → Texter → Quax |
| **3 · Materiales y luz real** (hecha) | Sección 5 y primera medida. **0.46.1** | Kody → Texter → Quax |
| **4 · Luz pintada y haz** (hecha) | Sección 6, medida final y valores definitivos. **0.46.2**. El cierre, tras la prueba 10.1 | Kody → Texter → Quax |

### 10.1 Barrera sin «bombillas»

Hecha. Pedida por el usuario (2026-12-22): con los postes veía demasiadas luces. Probada con un interruptor y **decidida (2026-12-23): las redondas se quitan del todo**. Como sin ellas todo quedaba bastante oscuro, **alumbra el labio**.

- **Quitado**: `L_BarrierGlow` (también de la pieza), sus luces reales, su brillo pintado, el parpadeo y el difuminado por velocidad. `TrackLightPool` solo lleva ya las luces del túnel.
- **Se queda** el labio con sus reacciones, los chevrones, las luces del túnel y el destello de los choques.
- **Luz del labio** (`kit_lip_glow`, global `vectory_lip_light`): pintada por los shaders, sin luces reales. Un tubo continuo en la franja que alumbra el panel, el borde del suelo y los pianos hasta 16 m. Sigue la ola de la franja y su naranja, en las curvas y en las crestas. `Track.BarrierLipLight` × TrackLights^1,5.
- **Intensidad**: `BarrierLipLight` = **2**, elegida por el usuario jugando entre 0, 0,5, 1, 2 y 4. **0.46.3**.

## 11. Fuera de esta spec

- La luz de los postes sobre **cascos y cabinas**, y la **sombra de contacto**: `circuito-luz-naves`.
- Niebla volumétrica.
- Sonido al pasar junto a un poste.
- Postes que se rompen o reaccionan a los choques.
- D · Torre de focos.

## 12. Al cerrar

- Antes, la prueba de la barrera sin «bombillas» (10.1), decidida.
- `docs/historial.md`: valores finales, lo que se aparta de la spec y las trampas.
- `docs/arquitectura.md`: las clases de la sección 7, el patrón 12, `vectory_posts` y los dos shaders.
- `CLAUDE.md`: versión y última spec.
- Catálogo (`docs/catalogo-circuito.md` y `designs/catalogo-circuito.html`): «Postes de luz» pasa a **En el juego**.
