# VECTORY — Spec: Meta, semáforo, parrilla y checkpoints (kit de circuito)

Versión 1.5 · 2026-12-10 · Estado: **definido, listo para implementar**

Cambios de la 1.5: el **marcador baja 1,1 m** (centro y = 8,3): con y = 9,4 su parte de arriba se metía entre los planos de la celosía y lo atravesaba la franja del brazo (decisión del usuario). Los tirantes del marcador y del semáforo pasan a ser **pares** a z = ±0,22, a los lados de la franja, hasta un travesaño del cordón inferior en su x; las aletas del marcador, de 0,12 m de alto. Maqueta y fichas, corregidas igual.

Cambios de la 1.4: queda un solo **orden de mando** (antes la spec decía que mandaba la maqueta y las fichas, que mandaba la spec): **1) esta spec, 2) las fichas «Pieza en 3D», 3) la maqueta**.

Cambios de la 1.3: fichas «Pieza en 3D» de las cuatro piezas (una por pieza, con el acabado de Blender, medidas, alzado, materiales, animaciones, contrato y JSON) y cuatro materiales más que salieron al hacerlas: `M_TowerGlass`, `M_TowerGrate`, `M_LightsReflector` y `M_GantryGrate` (en 3.7, 4.5 y 6.6).

Cambios de la 1.2: las etapas siguen **la misma cadena de trabajo que `circuito-suelo-pianos-barrera`**: inventario → Blender (todas las piezas) → montaje → materiales y luz → reacciones y sonido (sección 11).

Cambios de la 1.1: el modelado en Blender, que en la 1.0 solo se nombraba, pasa a estar detallado: lo común en 2.5 y lo de cada pieza en su apartado «Blender» (3.7, 4.5, 5.5 y 6.6). La maqueta es de cajas y planos para decidir forma, medidas, luz y sonido; **el acabado sale de Blender**, como pide la regla 4 del catálogo.

Cuatro piezas **puntuales** del kit de circuito (`circuito-kit-base`, 2: tipo Puntual), cada una con su sonido. Sustituyen a los visuales de líneas de la spec `elementos-circuito` (meta 3, checkpoints 4, parrilla 5 y semáforo 6). Decidido sobre la **maqueta 2 del catálogo** («VECTORY · Meta y salida»):

| Pieza | Elegido | Sonido |
|---|---|---|
| **Meta** | **E · Torre voladiza**: torre de control a la derecha y brazo en celosía que cruza la pista en voladizo, con marcador colgado | **S2 · Arpegio largo** al cruzar + **soplo al pasar** |
| **Semáforo** | **A · F1 clásico**, colgado del brazo, **con la cuenta en el marcador** de la meta | **1 · Pitidos** |
| **Parrilla** | **F · Campo de fuerza**: barrera holográfica azul delante del morro de cada nave, **sin número** | **3 · Pulso** |
| **Checkpoints** | **J · Pórtico de autopista**: celosía con tres carteles (nombre del circuito, mejora o empeora en el sector, vuelta) | **3 · Telemetría** |

Maqueta de referencia: **`designs/circuito-meta-salida.html`**. Fichas «Pieza en 3D» (inventario por pieza): **`designs/pieza-meta.html`**, **`designs/pieza-semaforo.html`**, **`designs/pieza-parrilla.html`** y **`designs/pieza-checkpoint.html`**: el acabado de Blender que se ve en ellas es el que pide esta spec, y su JSON sirve al agente. Funciones de referencia: `METAS[4]`, `SEMS[0]`, `GRIDS[5]` (con `fieldMat`), `CPV[4]`, `drawScreens`, `drawCP`, `fitText`, `cpUpd`, `sectorCross`, `SND[2]`, `playWhoosh`, `SEMSND[0]`, `GRIDSND[2]`, `CPSND[2]`. **Solo entran las elegidas**: el resto de variantes de la maqueta no se implementa. El motor de la maqueta es una aproximación para tener referencia y **no forma parte de la spec**. 

**Orden de mando**: **1) esta spec**, **2) las fichas «Pieza en 3D»** (acabado de Blender y JSON), **3) la maqueta** (comportamiento, tiempos y sonidos que la spec no diga). Si algo no cuadra entre ellas, el agente **avisa antes de seguir** y, mientras tanto, vale lo de más arriba.

Se aplican las **reglas fijas del catálogo**: lo viejo se quita (solo lo visual), la física y la lógica se quedan, a medida de la física actual (pista de 40 m, barrera a 20,5 m), calidad máxima y pieza reutilizable (script de Blender → `.glb` + manifiesto + ficha). Todo lo demás del documento maestro sigue valiendo: flujo por etapas, SOLID, pruebas y commits tras validación.

Rama: **`feature/circuit-start-finish`**, desde la última integrada (con `circuito-kit-base` y `circuito-suelo-pianos-barrera`). Versión: la siguiente **minor**, en el commit de la última etapa.

---

## 1. Etapa 0 · Inventario

Informe corto, sin cambiar nada:

1. Qué hay hoy de **meta, checkpoints, parrilla y semáforo** (líneas de `elementos-circuito` o anteriores): métodos de `Track`, nombres que usaría `Replaces`, y qué eventos da la lógica de carrera (cruce de meta y de checkpoint por nave, tiempo de sector, diferencia, estado de la previa y GO).
2. Estado del **kit** (`TrackKitBuilder`, colocación de puntuales, `TrackKitUniforms`, `vectory_ships`, `vectory_time`, materiales `Kit*`).
3. **Sonido de efectos**: cómo suenan hoy choques, aterrizaje y muros (síntesis en C#, reverb, salida). Los sonidos de esta spec se hacen igual.
4. **Nombre del circuito** que se enseña al jugador (selector de circuito) y **apodo de los rivales** (`rivales-4`).
5. Cómo pinta hoy el HUD la **cuenta atrás** y el **tiempo de sector**.

Si algo es dudoso, se pregunta antes de seguir.

## 2. Bases comunes

### 2.1 Coordenadas

Como en el kit: **x** lateral (+x a la derecha de la marcha), **y** altura sobre la pista, **z** a lo largo de `s`. En esta spec, por comodidad con la maqueta, las medidas van con **z positiva hacia atrás** (el lado por el que llega la nave): `z = +4` es 4 m antes de la línea. Al pasar a Blender se respeta el contrato de ejes del kit (z de avance) y se invierte el signo.

Las cuatro piezas son **verticales** (solo giran en planta, kit 2.3): la torre, los pilares y los carteles no se inclinan con el peralte. Si alguna cae en un peralte o una pendiente fuerte y queda mal (pilares que se meten en la pista o carteles que tocan el suelo), **se avisa** antes de cambiar el diseño.

### 2.2 Materiales

Instancias de la biblioteca del kit:

| Nombre en la spec | Material | Valores |
|---|---|---|
| **Oscuro** | `KitMetal` | `#1A1E26`, metálico 0,85, rugosidad 0,34 |
| **Claro** | `KitPaint` | `#B4B9C2`, metálico 0,12, rugosidad 0,55 (el panel de la barrera B) |
| **Grafito** | `KitMetal` | `#2A2D33`, metálico 0,6, rugosidad 0,45 |
| **Luz** | `KitEmissive` | color de `Palette` × brillo (> 1 entra en el glow) |
| **Pantalla** | `KitEmissive` sin luz, con textura | textura de `SubViewport` o `ImageTexture` dibujada por código, brillo 1,4–1,5 |

Biseles y weighted normals como en el kit.

### 2.3 Destello y ola

- **Destello** de una pieza: `f = (1 − t / d)²` durante `d` segundos desde el disparo (0 después). Si se dispara de nuevo a mitad, empieza otra vez.
- **Ola que sigue a la nave** (franjas marcadas «con ola»): el brillo suma `ola · exp(−((s − sNave − 4) / 7)²)`, con la `s` del vértice (UV2.x del kit) y la del jugador (`vectory_ships`).
- Todo con el reloj de carrera (`vectory_time`): **se congela en pausa**.

### 2.4 Sonidos

- Síntesis en C#, con el mismo método que los efectos que ya hay (inventario 3). Los valores son los de la maqueta (Web Audio).
- **Reverb**: respuesta de ruido de 2,6 s que cae con `(1 − x)³`, en estéreo, compartida. Cada sonido manda una parte (columna «rev»).
- **Limitador** a la salida de efectos: umbral −14 dB, rodilla 6 dB, relación 8:1, ataque 3 ms, suelta 0,2 s. Si ya hay uno, se usa ese.
- Envolvente «env»: de 0 a `pico` en `ataque` (lineal) y caída exponencial hasta −80 dB en `caída`.
- Van en el grupo **EFFECTS** (AUDIO de SETTINGS sigue en COMING SOON). Suenan para **tu nave**; las de los rivales no suenan, salvo que se diga.
- Con la cámara exterior lejos (si existe), se atenúan con la distancia; en cabina y persecución, al 100 %.

### 2.5 Blender: lo común

Las cuatro piezas se modelan con `kit_lib.py` (`circuito-kit-base`, 3), igual que la barrera y los pianos: script determinista por pieza, sin ventana, que deja `.glb`, manifiesto, `.blend` y capturas. **Mandan las medidas de esta spec** (posición, tamaño, alturas, separaciones; salen de la maqueta); lo que añade Blender es el acabado y el detalle de 2.5 y de las fichas, sin cambiar la silueta.

- **Biseles con weighted normals** en todas las aristas vivas: 3 cm en estructura grande (torre, columnas, cajas de carteles), 1,5 cm en perfiles de celosía y cordones, 0,8 cm en piezas pequeñas (viseras, tirantes, emisores).
- **Perfiles de verdad**, no cajas macizas: cordones y columnas como **tubo rectangular hueco** (pared de 1,2 cm, se ve el hueco en los extremos) o **perfil en H** donde se diga; diagonales y montantes, tubo rectangular más fino.
- **Nudos**: en cada unión de la celosía, **cartela** (placa de 1,5 cm recortada) con **4 tornillos** de cabeza hexagonal. En las uniones con columnas y torre, placa de anclaje con 6–8 pernos.
- **Paneles** de las superficies grandes con **juntas hundidas** de 1,5 cm cada 2 m (trim sheet común del kit si ya existe; si no, geometría) y tornillería en las esquinas.
- **Máscaras por color de vértice** (kit 3.4): **R** desgaste en cantos, bordes de paneles y zonas de paso de manos (escalerillas, puertas); **G** suciedad y humedad en la parte baja de torre y columnas, bajo las cartelas y en las juntas; **B** las zonas emisivas.
- **Luz incrustada**: todas las franjas, líneas y luces de la spec son **geometría propia** (hundida 1 cm en su ranura, con su difusor) con material `M_*Light` emisivo, no pegatinas. Las pantallas son un plano emisivo **hundido 3 cm dentro de su marco** biselado.
- **Puntos de luz** `L_*` (kit 4.4) donde se indica en cada pieza, con color de la paleta y energía; y puntos `FX_*` para efectos futuros.
- **Presupuesto** orientativo de triángulos (manifiesto): meta con semáforo ≤ 60.000; emisor de parrilla ≤ 1.500; pórtico de checkpoint ≤ 35.000. Si se pasa, se avisa; Godot genera los LOD al importar.
- **Capturas** de persecución, cabina y pie de pista (kit 3.6) con materiales provisionales, **en las mismas vistas que la maqueta** para compararlas, más una **de cerca** de un nudo de la celosía para revisar biseles y tornillos. El agente las mira antes de cerrar la etapa 1 y el usuario las ve en la validación.

## 3. Meta · E Torre voladiza

Pieza `start_finish_tower`. Sustituye a la meta de líneas (pórtico doble) y a cualquier marca de meta en el suelo. **Nada en el suelo.** La lógica de vueltas no cambia: sigue contando por `s`.

### 3.1 Torre

A la **derecha** de la pista, por fuera de la barrera:

- Cuerpo **Claro** de 6 × 34 × 6 m, centrado en x = 30, de y = −14 a 20 (baja hasta perderse bajo la losa, como si colgara de la megaciudad).
- Remate **Grafito** de 6,6 × 0,8 × 6,6 m en lo alto (centro y = 20,4) y **baliza naranja**: cilindro de r 0,5 m y 1,2 m de alto, centro y = 21,4, brillo 2,6.
- Franjas de **luz cian**: 4 verticales de 0,25 × 26 × 0,05 m en las esquinas (x = 27,5 y 32,5, en las caras z = ±3,02, centro y = 6), brillo 1,5, **con ola 1,5**; y una en la cara que da a la pista (x = 27,02) de 0,4 × 20 m, centro y = 8, brillo 1,8, **con ola 2**.

### 3.2 Brazo en voladizo

Celosía de **x = 27** (la torre) a **x = −23** (50 m), sin apoyo al otro lado:

- Dos planos de celosía en z = ±1,7.
- **Cordón superior** horizontal a y = 15,6. **Cordón inferior** que sube hacia la punta: `y(x) = 11 + 2,4 · (27 − x) / 50` (11 m en la torre, 13,4 m en la punta). Cordones **Oscuro**, sección 0,55 m.
- **Montantes** cada 5 m y **diagonales** alternas entre ellos, **Grafito**, de 0,3 y 0,25 m. Travesaños entre los dos planos cada 5 m arriba, y una chapa **Grafito** de 50 × 0,12 × 3,2 m encima (y = 15,95).
- **Franja cian bajo el brazo**, por todo el cordón inferior, centrada, 0,32 m por debajo: 0,18 × 0,08 m, brillo 1,5, **con ola 3** (se ve la luz acompañar a la nave al pasar por debajo).
- **Punta naranja**: bloque de luz de 0,8 × 4,8 × 4 m en x = −23,4, centro y = 13,6, brillo 2,2.

### 3.3 Marcador

- Caja **Oscuro** de 17 × 5 × 0,6 m, centro (11,5; 8,3; 0), colgada del cordón inferior con dos pares de tirantes **Grafito** en x = 4,5 y 18,5 (a z = ±0,22, a los lados de la franja del brazo), cada par hasta un travesaño del cordón inferior en esa x.
- **Pantalla por las dos caras** de 16,2 × 4,4 m (textura de 512 × 139 px o proporcional), brillo 1,5.
- Contenido en carrera (para el **jugador**):
  - arriba a la izquierda `LAP n/3` en cian (vueltas del circuito, no siempre 3) y arriba a la derecha tu **posición** (`P1`…`P8`) en naranja;
  - debajo, `LAST` y `BEST` en azul grisáceo con sus tiempos a la derecha (formato del HUD); `LAST` en naranja durante 4 s tras cruzar la meta, en blanco el resto;
  - fondo con rayado vertical cian muy tenue (8 %), como la maqueta.
- Durante la previa, la **cuenta atrás** (sección 4.3).
- En el destello, velo blanco cálido encima (85 % · f) y brillo 1,5 + 2,5 · f.

### 3.4 Destello

Al cruzar la meta **cualquier nave**: destello de **0,6 s** (2.3) en toda la luz de la pieza: color × (1 + 2,5 · f) y mezcla hacia blanco cálido (1; 0,94; 0,86) al 70 % · f. Las pantallas, como en 3.3.

### 3.5 Sonido de cruce: S2 · Arpegio largo

Solo al cruzar **tu nave**. **El primer cruce tras la salida no suena** (no cuenta como vuelta terminada); el destello sí. Desde la vuelta 2, en cada cruce, también en la última.

Bus × 0,55, rev 0,45:

- **Pad**: acorde de La menor con 9.ª (220; 261,63; 329,63; 392; 493,88 Hz), dos sierras por nota desafinadas −10 y +10 cents → paso bajo 1.200 Hz (Q 1) → env ataque 0,15 s, pico 0,05, caída 1,6 s. Dura 1,9 s.
- **Arpegio**: 8 notas (440; 523,25; 659,25; 783,99; 880; 1.046,5; 1.318,5; 1.760 Hz), una cada **55 ms**. Cada una: cuadrada → paso bajo de 4.000 a 600 Hz en 0,12 s (exponencial, Q 3) → env ataque 3 ms, pico `0,055 − 0,002 · i`, caída 0,13 s.
- **Eco de lado a lado** del arpegio: dos retardos de **0,165 s** en serie (izquierda → derecha, panorama −0,8 y +0,8) con realimentación **0,42**, mezcla 0,3.
- **Grave**: seno de 110 Hz, env ataque 5 ms, pico 0,3, caída 0,4 s.

### 3.6 Soplo al pasar

Al pasar **tu nave** bajo la meta, en cabina y persecución, siempre (también en la primera pasada), 50 ms antes del arpegio:

- ruido → paso banda (Q 0,9) de 600 a 2.200 Hz en 0,22 s y a 450 Hz en 0,7 s (exponencial) → env ataque 0,2 s, pico 0,5, caída 0,55 s. Bus × 0,9, rev 0,25.

### 3.7 Blender

Script `art/blender/kit/start_finish_tower.py`, objeto puntual **`StartFinishTower`** (con el semáforo como objeto aparte en el mismo `.glb`, 4.5). Materiales: `M_TowerPanel` (Claro), `M_TowerStructure` (Oscuro), `M_TowerTrim` (Grafito), `M_TowerLight` (luces cian y naranja, por color de vértice B y un atributo de color), `M_BoardScreen` (pantalla), **`M_TowerGlass`** (ventanal: `KitComposite` brillante `#0A1119`, rugosidad 0,05, barniz, emisión interior `#0B2A3A` × 0,7) y **`M_TowerGrate`** (rejilla de la pasarela: `KitMetal` `#353A42` con recorte alpha, celda de 25 cm).

- **Torre**: paneles de 2 × 2 m con juntas hundidas; **ventanal de control** corrido en lo alto (franja de 1,6 m de cristal oscuro, 3 m por debajo del remate, en las caras que miran a la pista y a la llegada) con luz interior tenue; **rejillas de ventilación** en la cara exterior; una **escalerilla** con quitamiedos por la cara trasera hasta el remate; **bandeja de cables** que sube por la cara interior junto a la franja cian. El remate, con borde biselado y la baliza sobre un pequeño zócalo con 4 pernos.
- **Brazo**: cordones como **tubo rectangular hueco**; montantes y diagonales en tubo fino; cartelas con tornillos en cada nudo; en el encuentro con la torre, **cartela grande triangular** a cada lado y placa de anclaje con pernos; la chapa de arriba con **rejilla** (pasarela de mantenimiento) en lugar de chapa lisa, con **barandilla** fina a los dos lados. La punta, con la luz naranja dentro de una **carcasa** biselada abierta hacia delante.
- **Marcador**: marco de aluminio biselado alrededor de la pantalla, **tirantes como cables tensores** con horquilla y tensor en cada extremo, y caja trasera con aletas de refrigeración de 0,12 m en la parte de arriba (no tocan la franja del brazo).
- **Puntos**: `L_beacon` (naranja, en la baliza), `L_tip` (naranja, en la punta del brazo), `L_towerface` (cian, a media altura en la cara que da a la pista). `FX_cross_center` en el centro del brazo sobre el eje.

## 4. Semáforo · A F1 clásico + cuenta en el marcador

Pieza `start_lights_f1`, colgada del brazo de la meta (va con ella: si un circuito no tiene la meta E, no hay semáforo). Sustituye al semáforo de octógonos de `elementos-circuito` 6. La **secuencia y los tiempos de `carrera` 4.1 no cambian**: una luz por segundo, las 5 a los 5 s y apagado a los 6 s, sin retardo aleatorio.

### 4.1 Aspecto

- Caja **Oscuro** de 11,2 × 2,6 × 0,7 m, centro (−9; 10,3; 0), a la izquierda del marcador. Dos pares de tirantes **Grafito** en x = −13 y −5 (a z = ±0,22), cada par hasta un travesaño del cordón inferior en esa x.
- **5 columnas** cada 2,1 m (x = −9 + (i − 2) · 2,1). En cada una, una placa **Grafito** de 1,7 × 2,3 × 0,06 m en la cara y **2 luces redondas** de 0,4 m de radio (y = 10,85 y 9,75), **por las dos caras**, cada una con una **visera** **Oscuro** de 0,95 × 0,06 × 0,45 m encima.
- Color: **rojo `#FF2A14`**. Apagada × 0,05; encendida × 4,5. Es la única pieza del juego en rojo, por decisión del usuario (excepción a la paleta, como las luces de freno).

### 4.2 Secuencia

- La luz `n` enciende **su columna entera** (las dos luces, las dos caras) en el segundo `n` (1–5).
- En el **GO** (6 s) se apagan todas **a la vez, sin destello**. Se quedan apagadas el resto de la carrera.
- En TIME TRIAL (salida lanzada) se quedan apagadas siempre.

### 4.3 Cuenta en el marcador

Durante la previa, el marcador de la meta (3.3) deja su contenido normal y enseña:

- antes de la primera luz: `READY` en azul grisáceo, grande;
- con `n` luces: el número **`6 − n`** (5, 4, 3, 2, 1) en **naranja**, enorme (80 % del alto);
- en el GO: el marcador se llena de **cian** (brillo 0,25 + 0,75 · g, con `g` un destello de **0,7 s**) con `GO` en oscuro encima; al acabar el destello vuelve al contenido de carrera.

El número y el GO del HUD (`carrera` 4.4 / `elementos-circuito` 6.2) **se mantienen**. Si una vez probado sobran, se quitan en otra spec.

### 4.4 Sonido: 1 · Pitidos

Bus × 0,8, rev 0,15, todo por un paso bajo de 3.000 Hz:

- **Cada luz**: cuadrada de **880 Hz**, env ataque 4 ms, pico 0,12, caída 0,11 s.
- **GO**: cuadrada de **1.760 Hz**, env ataque 4 ms, pico 0,14, caída 0,55 s.

### 4.5 Blender

En el mismo `start_finish_tower.py`, objeto **`StartLights`**. Materiales: `M_LightsHousing` (Oscuro), `M_LightsTrim` (Grafito), **`M_LightsReflector`** (reflector cónico: `KitMetal` `#3B4049`, metálico 0,9, rugosidad 0,32), `M_LightsLamp` (rojo emisivo, una superficie por columna para poder encenderlas por separado: `M_LightsLamp1`…`5`, o una sola con un atributo de columna en el color de vértice A).

- **Carcasa** con las esquinas redondeadas (radio 8 cm) y **aletas de refrigeración** en la parte de arriba y detrás; tapas de registro atornilladas en los laterales.
- **Cada luz**: **lente** en forma de casquete (abombada 4 cm) dentro de un **reflector** cónico y un aro de remate biselado; bajo la lente, el emisor. La **visera**, como medio tubo (no una placa plana), con los extremos cortados en bisel.
- Las placas grafito de cada columna, con un fino canto de separación entre columnas.
- **Tirantes**: dos cables tensores con horquilla hasta el cordón inferior y un **cable de alimentación** que baja del brazo a la carcasa por detrás.
- **Puntos**: `L_lights` (rojo, centrado delante de la carcasa), que solo se enciende con alguna luz encendida (opcional; si no compensa, nada).

## 5. Parrilla · F Campo de fuerza

Pieza `grid_force_field`, una por puesto. Sustituye a los marcos de luz con número de `elementos-circuito` 5. La **disposición de `carrera` 3.1 no cambia**: 8 puestos, impares a la izquierda y pares a la derecha a un 25 % del ancho del eje (±10 m), a 12, 20, 28… 68 m detrás de la meta.

### 5.1 Aspecto

Delante del morro de cada puesto:

- **Campo**: placa vertical de **5 × 2,2 m y 7 cm de grueso**, de y = 0,05 a 2,25, centrada en el lateral del puesto, **4,4 m por delante del centro del puesto** (unos 20 cm delante del morro de la nave). **Sin número.**
- **Emisor** a ras de suelo, debajo: caja **Grafito** de 5,3 × 0,06 × 0,25 m y, encima, una línea de luz **azul** de 5,1 × 0,06 m, brillo 2,2.

### 5.2 Material del campo

Shader propio (aditivo, sin escribir profundidad, por las dos caras), con `uv` de 0 a 1 en la cara:

- Color **azul de la paleta `#245BFF`** × 1,5.
- **Canto**: `edge = 1 − smoothstep(0; 0,035; min(ex; 2,27 · ey))`, con `ex = 1 − |2u − 1|` y `ey = 1 − |2v − 1|`.
- **Celdas**: rejilla de 22 × 10 con las filas desplazadas media celda; línea `smoothstep(0,43; 0,5; max(|fract − 0,5|))`.
- **Barrido**: banda horizontal que sube, `exp(−((v − fract(0,4 · t)) / 0,025)²)`.
- **Onda**: `0,5 + 0,5 · sen(38u − 5t + 2 · sen(11v + 1,3t))`.
- Opacidad: `0,06 + 0,12 · celdas + 0,05 · onda + 0,25 · barrido + 0,9 · canto`, × brillo × parpadeo `(0,92 + 0,08 · sen(41t + 7v))`. Hacia blanco (0,8; 0,9; 1) en el canto (20 %).
- Brillo: **1** en los rivales, **1,35** en **tu puesto**.

### 5.3 En el GO

- Primeros **0,08 s**: brillo × 2,3.
- **Se deshace de arriba abajo en 0,35 s**: con `k = min(1; t / 0,35)`, solo se ve donde `v < 1 − k`, y en el corte una línea brillante `2,5 · exp(−((v − (1 − k)) / 0,02)²)` que tira a blanco (60 %).
- Después, **oculto** y ya no vuelve en toda la carrera. La línea del emisor se apaga en **0,6 s**; la caja del emisor se queda.
- Todos los puestos a la vez. En TIME TRIAL no hay campos.

Los campos **no tienen colisión** (kit 2.5): en la previa las naves no se mueven.

### 5.4 Sonido: 3 · Pulso

Solo el de **tu puesto**:

- **Al colocarte** (al empezar la previa, con tu nave en el puesto): zumbido que **late** y se queda durante toda la cuenta. Sierra de **90 Hz** → paso banda 500 Hz (Q 1,5) → sube a 0,12 en 0,3 s y se mantiene → modulación de volumen `0,5 + 0,45 · sen(2π · 6 Hz · t)`. Bus × 0,7, rev 0,25.
- **En el GO**: el zumbido se va (τ 0,05 s) y el campo **implosiona**: ruido → paso banda (Q 0,8) de 300 a 1.800 Hz en 0,12 s → env ataque 0,12 s, pico 0,3, caída 0,15 s («aspira»); y desde +0,12 s, seno de 85 a 34 Hz en 0,33 s (exponencial), env ataque 4 ms, pico 0,6, caída 0,35 s («fump»). Bus × 0,7, rev 0,3.
- En pausa, el zumbido se para y vuelve al quitarla. Si se sale al menú o se reinicia en la previa, se corta sin el «fump».

### 5.5 Blender

Script `art/blender/kit/grid_force_field.py`, objeto puntual **`GridEmitter`** (solo el emisor; el campo es una malla de Godot con el shader de 5.2). Materiales: `M_EmitterBody` (Grafito), `M_EmitterLight` (azul emisivo).

- Cuerpo de 5,3 × 0,06 × 0,25 m con las aristas superiores biseladas (para que la nave «no tropiece» visualmente), **ranura** central de 5,1 m donde va la línea de luz hundida 1 cm bajo un difusor, **dos tapas** atornilladas en los extremos y una **rejilla** fina a cada lado de la ranura.
- Desgaste (R) en las aristas por el paso de naves; suciedad (G) en los extremos.
- Sin puntos de luz.

## 6. Checkpoints · J Pórtico de autopista

Pieza `checkpoint_gantry`, una por checkpoint (el número sigue siendo configurable). Sustituye al pórtico rectangular de `elementos-circuito` 4. La lógica de sectores no cambia.

### 6.1 Aspecto

- **Columnas** **Grafito** de 1,2 × 20 × 1,2 m en x = ±23, de y = −6,5 a 13,5.
- **Celosía** en dos planos (z = ±1,1): cordones **Oscuro** de 0,35 m a y = 13,2 y 11,4, de columna a columna; diagonales **Grafito** de 0,14 m cada 2,75 m; travesaños entre planos cada 5,5 m a y = 11,4.
- **Línea de luz cian** a lo largo de la cara de llegada: 46 × 0,08 × 0,06 m, y = 11,25, brillo 1.
- **Tres carteles** colgados (y = 9,6), cada uno una caja **Oscuro** de (ancho + 0,4) × 3,2 × 0,4 m con dos tirantes en ±ancho/3 y **pantalla por las dos caras** de ancho × 2,8 m, brillo 1,4, con el fondo oscuro y rayado cian tenue de la maqueta:

| Cartel | x | Ancho | Contenido |
|---|---|---|---|
| Izquierda | −14,5 | 11 m | **Nombre del circuito** (6.2) |
| Centro | 0 | 14 m | **Paso por el checkpoint** (6.3) |
| Derecha | 14,5 | 11 m | **`LAP n`** (6.4) |

### 6.2 Nombre del circuito

- El que se enseña en el selector de circuito, en mayúsculas, **naranja**, en la fuente del HUD, centrado.
- **Se ajusta al hueco**: empieza a la altura máxima (≈ 53 % del alto del cartel) y baja de tamaño hasta que cabe en el 92 % del ancho; si al llegar al 55 % del tamaño aún no cabe, **se estrecha** en horizontal lo justo para que quepa entero. Nunca se corta ni pasa a dos líneas.
- Se dibuja una vez al montar el circuito.

### 6.3 Paso por el checkpoint

- En reposo: `CHECKPOINT n` en cian al 60 %.
- Al cruzar **cualquier nave**, durante **2 s** (aparece en 0,1 s y se desvanece en los últimos 0,3 s; si cruza otra, la sustituye):
  - arriba a la izquierda, **quién es**: `YOU` en blanco o el apodo del rival en magenta;
  - debajo, `S<n>` (el sector que acaba de cerrar) en naranja;
  - grande, a la derecha, la **diferencia con su mejor tiempo en ese sector**: `−0.214` en **cian** con `BETTER` encima si mejora, `+0.164` en **naranja** con `WORSE` si empeora (en la misma carrera, como la lógica que ya hay);
  - si esa nave aún no tiene mejor tiempo en ese sector, en su lugar **su tiempo** del sector, en su color.
- El texto grande se ajusta al hueco como el nombre.
- **Destello** de **0,45 s** al cruzar cualquier nave: luz × (1 + 3f) y hacia blanco al 40 % · f; pantallas 1,4 + 2,2 · f.
- El HUD sigue enseñando tu tiempo de sector como ahora (`elementos-circuito` 4.3).

### 6.4 Vuelta

`LAP n` en cian, grande y ajustado al hueco, con **la vuelta en la que está el jugador** (1 hasta el total). Se redibuja solo cuando cambia.

### 6.5 Sonido: 3 · Telemetría

Solo al cruzar **tu nave**, en todos los cruces (también el primero):

- **7 pitidos** de cuadrada, uno cada **28 ms**, cada uno a una frecuencia al azar entre **1.000 y 3.200 Hz** (generador con semilla propia), env ataque 2 ms, pico 0,06, caída 0,02 s, todos por un paso banda de 2.000 Hz (Q 1,2).
- A los **0,22 s**, un **clic**: ruido → paso alto 3.000 Hz → env ataque 1 ms, pico 0,3, caída 0,015 s.
- Bus × 0,5, rev 0,15.

### 6.6 Blender

Script `art/blender/kit/checkpoint_gantry.py`, objeto puntual **`CheckpointGantry`**. Materiales: `M_GantryStructure` (Oscuro), `M_GantryTrim` (Grafito), **`M_GantryGrate`** (rejilla de la pasarela, como `M_TowerGrate`), `M_GantryLight` (cian), `M_GantryScreenL`, `M_GantryScreenC`, `M_GantryScreenR` (las tres pantallas por separado, porque llevan contenidos distintos).

- **Columnas** en **perfil en H** con placa base de 1,6 × 1,6 m y 8 pernos (aunque quede bajo la losa, se ve desde pie de pista y desde lejos), y **escalerilla** en una de ellas.
- **Celosía** como pórtico de autopista: cordones en tubo rectangular hueco, diagonales y travesaños en tubo fino, cartelas con tornillos en cada nudo; arriba, **pasarela** de rejilla con **barandilla** a lo largo de toda la celosía.
- **Carteles**: caja con marco biselado y la pantalla hundida, **visera** fina corrida sobre cada uno, tirantes como cables tensores, y en cada cartel **dos focos** pequeños montados en la pasarela que lo apuntan desde arriba (geometría; su luz, emisiva).
- La línea cian, en una ranura del cordón inferior por la cara de llegada.
- **Puntos**: `L_gantry` (cian, centrado bajo la celosía). `FX_cross_center` en el centro de la línea.

## 7. Colocación y datos

- Las cuatro piezas **se colocan solas** con los datos que ya tiene cada circuito: la meta en `s = 0`, el semáforo con la meta, un campo por puesto de parrilla y un pórtico por checkpoint. **No hace falta declararlas en `Pieces`.** Van en **todos los circuitos** (`circuit_01`, los de prueba y Circuit_Tunnel-Test).
- Sus fichas (`TrackPieceDef`) llevan los `Replaces` de los visuales viejos que sustituyen (inventario 1).
- **Validación** (aviso en consola, sin colgar): un checkpoint o la meta dentro de un túnel o a menos de 10 m de su boca; la torre de meta sobre otra pieza puntual. Se coloca igual y se avisa.
- Diseñadas para la pista de **40 m**. Si algún circuito tiene otro ancho, se avisa (no se escalan).
- **Firma del trazado, récords y fantasmas no cambian.**

## 8. Arquitectura

- Scripts de Blender en `art/blender/kit/` (2.5, 3.7, 4.5, 5.5 y 6.6): `start_finish_tower.py` (meta y semáforo), `grid_force_field.py` (emisor) y `checkpoint_gantry.py`, con sus fichas `.tres` en `assets/track_kit/<pieza>/`.
- Shader del campo: `shaders/track_kit/force_field.gdshader`.
- **Pantallas** (marcador de meta y carteles del checkpoint): una clase que dibuja cada una en su textura, con la lógica de qué enseñar en una clase pura (`StartFinishBoardModel`, `CheckpointBoardModel`) que se puede probar sin Godot. El ajuste de texto (6.2) en una función pura que devuelve tamaño y escala horizontal.
- **Animaciones** (destellos, ola, secuencia del semáforo, cuenta, deshacer del campo) como funciones puras de tiempo, como en `elementos-circuito` 11.
- **Sonidos**: una clase por sonido o un catálogo de efectos, como lo que ya hay.
- Las piezas **escuchan** los eventos de la lógica de carrera; no contienen reglas de carrera.

## 9. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| Meta: duración del destello | 0,6 s |
| Meta: tiempo en naranja de `LAST` | 4 s |
| Meta: ola de las franjas (brazo / cara / esquinas) | 3 / 2 / 1,5 |
| Semáforo: brillo apagada / encendida | 0,05 / 4,5 |
| Cuenta: duración del GO en el marcador | 0,7 s |
| Campo: distancia del centro del puesto | 4,4 m |
| Campo: brillo rivales / tuyo | 1 / 1,35 |
| Campo: tiempo en deshacerse | 0,35 s |
| Campo: apagado de la línea del emisor | 0,6 s |
| Checkpoint: duración del destello | 0,45 s |
| Checkpoint: tiempo visible del paso | 2 s |
| Volumen de cada sonido (arpegio, soplo, pitidos, pulso, telemetría) | 100 % |

## 10. Pruebas

### Unitarias

1. **Cordón del brazo**: `y(27) = 11` y `y(−23) = 13,4`.
2. **Semáforo**: a 0,5 s, 0 columnas; a 3,5 s, 3; a 5,9 s, 5; a 6 s y después, 0. Sin destello en el GO.
3. **Cuenta**: con 0 luces `READY`, con `n` luces `6 − n`, en el GO `GO` y a los 0,7 s el contenido normal.
4. **Destellos**: meta 1 en t = 0 y 0 en t ≥ 0,6; checkpoint 0 en t ≥ 0,45; volver a disparar lo reinicia.
5. **Campo**: corte `1 − k` con `k` de 0 a 1 en 0,35 s; oculto después; brillo × 2,3 hasta 0,08 s; tu puesto a 1,35.
6. **Arpegio**: no suena en el primer cruce tras la salida; sí en los siguientes.
7. **Paso por el checkpoint**: diferencia negativa → `BETTER` y cian; positiva → `WORSE` y naranja; sin mejor previo → el tiempo. Rival → apodo en magenta.
8. **Ajuste de texto**: un nombre corto sale al tamaño máximo sin estrechar; uno de 40 caracteres baja al 55 % y se estrecha hasta caber; nunca se pasa del ancho.
9. **`LAP n`**: sigue la vuelta del jugador.
10. **Firmas** de todos los circuitos, sin cambios. Las pruebas existentes siguen pasando.

### Comprobación de los scripts de Blender

- Cada script falla si falta un objeto, un material o un punto `L_*` del contrato.
- Dos ejecuciones seguidas dan el mismo `.glb` (o las mismas cifras del manifiesto).

### Manual (el usuario)

**Etapa 1 · Blender**

1. `run_kit.ps1` termina las 4 piezas (`start_finish_tower`, con el semáforo; `grid_force_field`; `checkpoint_gantry`) sin errores, con `.glb`, manifiesto, ficha, `.blend` y capturas.
2. En las capturas, comparadas con la maqueta en las mismas vistas: la silueta y las medidas iguales; biseles, tornillos, cartelas, pasarelas con barandilla, ventanal y escalerilla de la torre, lentes y viseras del semáforo, ranura del emisor y focos de los carteles.
3. En los `.blend`: weighted normals y colores de vértice en sus canales (desgaste, suciedad, luz).

**Etapa 2 · Montaje**

4. `circuit_01`, TEST OVAL, TEST HILLS y Circuit_Tunnel-Test: torre de meta con su brazo y el semáforo colgado, un emisor delante de cada puesto de la parrilla y un pórtico en cada checkpoint, todos en su sitio y rectos (verticales) aunque haya peralte. Ya no hay meta, checkpoints, parrilla ni semáforo de líneas, ni nada pintado en el suelo de la meta.
5. Nada se mete en la pista ni choca con la barrera nueva; desde pie de pista y desde lejos, las bases y columnas bajan bajo la losa.
6. Las vueltas, los sectores y la salida funcionan igual; firmas, récords y fantasmas, sin cambios.

**Etapa 3 · Materiales y luz**

7. Materiales con luz real y reflejos sobre los dos suelos (forzar `FloorStyle`): la torre clara, la celosía oscura, las franjas cian y naranjas con su glow. Comparar con la maqueta en persecución, cabina y pie de pista.
8. La franja del brazo y las de la torre acompañan a la nave al pasar (ola).
9. Pantallas nítidas, sin que el glow emborrone los números: el marcador de meta con `LAP`, posición, `LAST` y `BEST`; los carteles del checkpoint con el nombre del circuito (probar uno largo), `CHECKPOINT n` en reposo y `LAP n`.
10. Campos de fuerza azules con canto, celdas, onda y barrido; el tuyo algo más brillante; sin número.
11. Semáforo rojo apagado, con sus lentes y viseras.
12. Pausa: olas, barridos, onda del campo y pantallas, congelados.

**Etapa 4 · Reacciones y sonido**

13. Meta: destello al cruzar cualquier nave; arpegio desde la vuelta 2 (no en la salida); soplo al pasar.
14. Salida: el zumbido del campo late durante la cuenta; las columnas del semáforo se encienden con los pitidos y el marcador hace `READY`, 5-4-3-2-1 y `GO`; en el GO las luces se apagan sin destello, el campo hace «fump» y se deshace de arriba abajo y no vuelve. En TIME TRIAL, semáforo apagado y sin campos.
15. Checkpoints: destello al cruzar cualquier nave; el cartel del centro con `YOU` o el apodo del rival, el sector y `BETTER`/`WORSE` con la diferencia (o el tiempo, la primera vez); telemetría al cruzar tú.
16. Rendimiento: FPS antes y después en la recta de meta con las 8 naves en parrilla y en los sitios del inventario de las specs del kit.

## 11. Etapas

La misma cadena que `circuito-suelo-pianos-barrera`:

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Blender** | Las 4 piezas (2.5, 3.7, 4.5, 5.5, 6.6): scripts, `.glb`, manifiestos, fichas y capturas | Comprobación de scripts · Manual 1–3 · Commit `feat:` |
| **2 · Montaje** | Colocación automática en los 4 circuitos (sección 7), `Replaces`, malla del campo de fuerza (sin shader), validación | Pruebas 1 y 10 · Manual 4–6 · Commit `feat:` |
| **3 · Materiales y luz** | Materiales del kit (2.2), luces y olas (2.3), shader del campo (5.2), pantallas y su contenido en reposo (3.3, 6.2, 6.4), ajuste de texto | Pruebas 8–9 · Manual 7–12 · Commit `feat:` |
| **4 · Reacciones y sonido** | Destellos (3.4, 6.3), semáforo y cuenta (4.2, 4.3), GO del campo (5.3), paso por el checkpoint (6.3) y los cinco sonidos (3.5, 3.6, 4.4, 5.4, 6.5) | Pruebas 2–7 · Manual 13–16 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 12. Fuera de alcance

- Las demás variantes de la maqueta (meta A–D, semáforos B–E, parrillas A–E, checkpoints F–I y el holograma, el resto de sonidos).
- El motor de la maqueta.
- Luces reales propias de estas piezas: de momento solo emisivo (se puede añadir algún `L_*` más adelante).
- Rivales que se oigan al cruzar meta o checkpoints.
- Grupo AUDIO de SETTINGS.
