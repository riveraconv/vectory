# VECTORY — Spec: Circuito · Suelo, pianos y barrera

Versión 1.8 · 2026-12-11 · Estado: **cerrada** (todas las etapas hechas y validadas) (v1.1: decisiones tras el inventario, al final de la sección 1; v1.2: cambios de la etapa 3, decididos por el usuario jugando, marcados con **v1.2** y resumidos en la sección 14; v1.3: cambios pedidos tras la etapa 3; v1.4: la sección 15 definida en la maqueta, etapas 5 y 6; v1.5: cambios de la etapa 4, marcados con **v1.5** y resumidos en la sección 16; v1.6: cambios de la etapa 5, en la sección 17; v1.7: cambios de la etapa 6, en la sección 18; v1.8: el Wipeout HD lleva los pilotos del suelo A y módulo de 10 m, spec `circuito-pilotos-wipeout`)

Segunda spec del catálogo de circuito (`docs/catalogo-circuito.md`, orden de specs, punto 2). Monta las **tres primeras piezas reales** del kit con lo elegido en la maqueta 1:

- **Suelo**, en sus dos estilos, sorteados por carrera: **A · Composite mojado** y **Wipeout HD** (el suelo B de la maqueta, «satinado limpio»). Con la **losa** de debajo (canto y bajos), que es igual para los dos.
- **Pianos A · Rampa biselada**, en las curvas, dentro de la pista.
- **Barrera B · Paneles claros**, con su franja azul, su ola de luz, sus luces reales y los **chevrons de curva**.

Lo viejo de líneas que hacen estas piezas **se quita**, y las reacciones con la nave **se trasladan** a las piezas nuevas (sección 8). Física, colisión, lógica de carrera, firmas, récords y fantasmas **no cambian**.

Se monta con la cadena de la spec 1 (`circuito-kit-base`): script de Blender → `.glb` + manifiesto + ficha → `TrackKitBuilder` dobla por la pista → materiales del kit → `TrackDefinition.Pieces`. **Esta spec necesita la spec 1 terminada.**

Se aplican las **reglas fijas del catálogo**. Lo demás del documento maestro sigue valiendo: flujo por etapas, SOLID, pruebas y commits tras validación.

## Maqueta de referencia

**`designs/circuito-suelo-pianos-barrera.html`** («VECTORY · Suelo, pianos y barrera», maqueta 1 del catálogo). Se decidió con **SUELO A**, **PIANOS A** y **BARRERA B**; el **SUELO B** también vale porque es el Wipeout HD del sorteo. El resto de variantes (suelo C, pianos B y C, barreras A y C) queda descartado.

- De la maqueta salen: perfiles, medidas, colores, rugosidades, el ruido de los charcos, las fórmulas de las luces (`glowMat`), los chevrons, la junta del piano, la vibración y el grupo de luces reales (`POOL`).
- **No** son parte de esta spec: el óvalo de la maqueta (rectas de 420 m, curvas de 120 m), la trazada automática, la nave, la ciudad, el cielo y el **reflejo plano** del suelo (`addMirror`): en la maqueta es un truco; en Godot los reflejos salen de SSR y ReflectionProbes (perfil de render de la spec 1).
- **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Decidido el 2026-12-07, antes de esta spec:

1. Los **chevrons de la barrera B sustituyen** a los chevrons de líneas (`elementos-circuito` 8) y salen en los tramos de `CurveWarnings`. La pieza «chevrons» del catálogo queda hecha con esta spec.
2. Los **pianos se calculan** por la curvatura (como en la maqueta) y cada circuito los puede **fijar a mano**.
3. En la **señal de cresta**, el tramo de barrera naranja pasa a ser la **franja del labio en naranja** con latido. Las balizas siguen de líneas hasta su spec.
4. Las tres piezas se montan en **todos los circuitos**: `circuit_01`, TEST OVAL, TEST HILLS y Circuit_Tunnel-Test.

Rama: **`feature/track-kit-floor-barrier`**, desde la última integrada (con `feature/track-kit-base` dentro). Versión: la siguiente **minor**, en el commit de la última etapa.

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. **Spec 1**: que está toda integrada (`TrackBender`, `TrackKitBuilder`, materiales del kit, `TrackKitUniforms`, `TrackLightPool`, `TrackRenderProfile`, `FloorStyleResolver`, `kit_probe`). Si falta algo, se para aquí.
2. **Visuales viejos**: qué `Replaces` hacen falta y con qué nombre, para: líneas del suelo (bordes, carriles, central, transversales), superficie opaca y canto de `escenografia`, barrera de líneas (con su destello), chevrons de curva y tramo naranja de la cresta. Y que las **balizas** de la cresta se pueden dejar sin el tramo de barrera.
3. **Destello naranja de la barrera** (`barreras-y-colisiones` 5): cómo se dibuja hoy, de dónde lee el punto, el nivel y el lado, y si sale para **todas las naves** o solo para la tuya.
4. **Todo lo que se pega al suelo** y cómo saca hoy la altura de la superficie: marcas y brillo del derrape (`efectos-2`), efectos del aterrizaje (`efectos-3`), rebote de las chispas en el suelo y en la barrera (`efectos-1`), sombra y brillo de levitación, marcos de la parrilla.
5. **Capas visuales** de `efectos-8-luces` (7.2): en qué capa está hoy el suelo para recibir la luz de las naves (laterales, trasera, toberas y faros).
6. **Curvas de cada circuito**: radio mínimo y tramos de `s` donde la curvatura pasa de 1/600 m⁻¹ (para comprobar el cálculo de pianos, sección 5.2). Y qué `CurveWarnings` y `CrestWarnings` tiene cada circuito.
7. **Haces de anclaje** (`escenografia` 4): de qué punto del canto cuelgan hoy.
8. **FPS de referencia** tras la spec 1, en los sitios de su inventario.

**Si algo es dudoso, se pregunta antes de seguir.**

Decidido tras el inventario (2026-12-07, v1.1):

1. `escenografia` sigue sin implementar: no hay superficie opaca, canto ni **haces de anclaje** que sustituir. La losa se hace sin haces; lo de los haces (3.5, 8.5) espera a `escenografia`.
2. Las **balizas de cresta** se apoyaban en la barrera de líneas de 3 m: su base baja al labio de la barrera nueva (**1,48 m**). Nada más de ellas cambia.
3. Con la regla de 1/600 m⁻¹ la curva 1 de Circuit_Tunnel-Test sale de **≈ 291 a 782** (la curvatura sube poco a poco por el spline), no de 300 a 771. Se queda la regla; la prueba 1 usa lo medido.
4. Al juntar huecos de menos de 10 m, **solo se juntan tramos que giran al mismo lado** (en `circuit_01` hay una S en 2721–2727).

## 2. Piezas

| Id | Pieza | Tipo | Anclaje | Lado | Módulo `M` | `Replaces` |
|---|---|---|---|---|---|---|
| `track_slab` | Losa: canto y bajos | Continua | Eje | — | 10 m | superficie opaca y canto de `escenografia` |
| `floor_wet` | Suelo A · Composite mojado | Continua | Eje | — | 10 m | líneas del suelo |
| `floor_wipeout` | Suelo Wipeout HD | Continua | Eje | — | 10 m (spec `circuito-pilotos-wipeout`; antes 8 m) | líneas del suelo |
| `kerb_ramp` | Pianos A · Rampa biselada | Por tramos | Borde | Por tramo | 5 m (2 placas) | — |
| `barrier_panels` | Barrera B · Paneles claros | Continua | Borde | Ambos | 4 m | barrera de líneas, chevrons, tramo naranja de cresta |

- Con `FloorStyle` (spec 1, 5.3) se monta **uno** de los dos suelos por carrera. La losa, los pianos y la barrera son **los mismos** con los dos.
- Medidas en metros. En las piezas de anclaje **Eje**, `x` desde el eje; en las de **Borde**, `x` desde el borde de la pista (20 m) hacia fuera, como dice la spec 1 (3.2). Para la pista de 40 m: borde = 20, cara interior de la barrera = 20,5.

## 3. Suelo

### 3.1 Común a los dos

- Superficie de lado a lado de **x = −21,6 a +21,6**: pasa por debajo de la barrera y sale 0,55 m por fuera de ella, hasta el canto de la losa.
- Subdivisión del módulo: una fila cada **1 m** de `z` (para que doble bien en curva) y columnas cada ~2 m.
- **v1.2: carretera continua, sin juntas ni baldosas** (las baldosas no gustaron). La suciedad y el desgaste los pone el material; las máscaras del panel van a 0.
- **Luz enrasada del borde**: tira emisiva de **x = ±19,82 a ±19,98**, a **6 mm** por encima del suelo (geometría propia, máscara **B**).
- El resto del detalle (grano, manchas, charcos) es **procedural** en el material, sobre `UV2` (spec 1, 4.1), para que no se repita y no haga falta textura. Si el agente ve que una trim sheet sale mejor, lo propone antes.
- Material del panel: **`KitComposite`**. De la luz: **`KitEmissive`**.

### 3.2 Suelo A · Composite mojado (`floor_wet`)

| Qué | Valor (maqueta) |
|---|---|
| Paneles | **v1.2: sin paneles** (superficie continua) |
| Color base | **v1.2: `#161A21`** (desgaste `#252B35`), un par de tonos más claro que `#0C0F14` × (0,85 + 0,35 · (manchas − 0,5) − 0,12 · charco) |
| Rugosidad | **v1.2: 0,5** ± 0,22 de grano (antes 0,36 ± 0,06); en los charcos, **0,05**; charcos al 75 % |
| Metal | 0,3 |
| Charcos | ruido fbm de celda **~1,9 m** y 4 octavas; `charco = clamp((ruido − 0,52) · 7, 0, 1)` |
| Normal | grano fino de amplitud **0,4** (v1.2; antes 0,18), celda ~16 cm |
| Luz del borde | **cian `#36E7FF`**, base **2,4**, ola **1,5** (sección 7.1) |
| Pilotos de carril | **azul `#245BFF`**, base **1,6**, ola **2**: tiras de **x = ±6,58 a ±6,76**, trazos de **5 m cada 10 m** (de `s = 10k` a `10k + 5`), a 6 mm |

- Los charcos tienen que reflejar **la ciudad, la barrera, sus luces y los faros**: rugosidad casi 0, sin ruido de normal y algo más oscuros que el panel.
- La humedad global `vectory_wetness` (spec 1, 4.2) multiplica los charcos: a 0 no hay charcos.

### 3.3 Suelo Wipeout HD (`floor_wipeout`)

| Qué | Valor (maqueta, suelo B) |
|---|---|
| Paneles | **v1.2: sin paneles** (superficie continua) |
| Anclajes | **v1.2: sin anclajes** (iban en las esquinas de los paneles; se quita su material) |
| Color base | `#3D424D` (sRGB 0,24; 0,26; 0,30) × (0,9 + 0,18 · (manchas − 0,5)) |
| Rugosidad | **v1.2: 0,55** ± 0,2 (antes 0,46 ± 0,04) |
| Metal | 0,15 |
| Normal | grano fino, amplitud **0,3** (v1.2; antes 0,06) |
| Luz del borde | **blanco azulado `#CFE4FF`**, base **1,7**, ola **1** |
| Pilotos de carril | igual que el suelo A (spec `circuito-pilotos-wipeout`) |

- Reflejo suave y difuso: sin charcos.

### 3.4 Preset de ambiente por suelo

El mecanismo es de la spec 1 (5.3). Valores:

| | Suelo A | Wipeout HD |
|---|---|---|
| `vectory_wetness` | **1** | **0** |
| Fuerza del reflejo (SSR / probes sobre el suelo) | alta (maqueta: 1,25, F0 0,09) | media (maqueta: 0,5, F0 0,05) |
| Luz del entorno sobre el suelo | 0,5 | 0,7 |
| Glow | el del perfil | el del perfil |

- Las cifras de la maqueta son de su truco de espejo: en Godot se ajusta a ojo **hasta que se parezca** y se apuntan los valores finales en la ficha de cada suelo.
- Comprobación obligatoria (etapa 3): pianos y barrera **casan con los dos suelos**.

### 3.5 Losa (`track_slab`)

Igual con los dos suelos. Perfil de un lado (se refleja al otro), en (x, y):

`(21,6; 0) → (21,6; −1,5) → (18,6; −2,1) → (0; −2,1)`

- Material **`KitMetal`**: `#0B0D11`, rugosidad 0,55, metal 0,7, con desgaste (R) en la arista de arriba.
- **Línea de luz en el canto**: tira emisiva en la cara de fuera, de **y = −0,55 a −0,70**, naranja **`#FF9D32`** base **1,4**, sin ola. **Sustituye a la línea azul** del canto de `escenografia`: así está en la maqueta.
- Cerrada por debajo: desde abajo se ve la losa, no a través de la pista.
- **Haces de anclaje** (`escenografia` 4): no existen todavía (v1.1). Cuando se hagan, colgarán de la **arista de abajo del canto** (x = ±21,6, y = −1,5).

## 4. Barrera (`barrier_panels`)

### 4.1 Forma

Perfil, en (x desde el borde, y), con la cara interior en **x = 0,5** (20,5 m del eje, donde está la colisión):

`(0,5; 0) → (0,5; 1,25) → (0,58; 1,42) → (0,95; 1,48) → (1,05; 1,40) → (1,05; 0)`

**v1.2: dos niveles.** El de abajo acaba en el bisel con la franja y una junta entre niveles; el de arriba, en otra junta igual (sin franja) bajo el labio:

`(0,5; 0) → (0,5; 1,25) → (0,58; 1,42) → (0,58; 1,50) → (0,5; 1,56) → (0,5; 2,66) → (0,58; 2,80) → (0,58; 2,88) → (0,5; 2,92) → (0,53; 2,95) → (0,95; 2,96) → (1,05; 2,88) → (1,05; 0)`

- Alto **2,96 m** (v1.2; antes 1,48), con **labio superior** biselado. Weighted normals en las aristas del labio. Las balizas de cresta arrancan en el labio nuevo (`Track.KitBarrierHeight` = 2,96). La colisión no cambia.
- **Juntas cada 4 m** (una por módulo): ranura de 2 cm y 8 mm de hondo con bisel, más oscura (× 0,5).
- **Tornillos**: 2 por junta, lado de la junta **y nivel** (v1.2), como geometría (cabeza baja de **4 cm** de radio y 1 cm de alto), a **8 cm** de la junta y a **0,31, 1,13, 1,82 y 2,55 m** medidos por el perfil desde abajo.
- **v1.2**: el detalle procedural va sobre (s, altura) de la cara (antes se estiraba en vertical y parecía un telón), la suciedad se rompe en manchas, pintura mate (rugosidad 0,5, metal 0,1).
- Material **`KitPaint`**: gris claro **`#808794`** (sRGB 0,50; 0,53; 0,58), rugosidad 0,42 ± 0,05, metal 0,35. Desgaste (R) en el labio y en los cantos de las juntas; suciedad (G) en los 15 cm de abajo.

### 4.2 Franja azul del labio

- Tira emisiva en el bisel entre la cara y el labio: de **(0,54; 1,30) a (0,575; 1,38)**, enrasada. **v1.2**: con los dos niveles queda en la junta entre ellos; arriba no hay franja.
- **Azul `#3B6CFF`**, base **2,2**, ola **1,6** (sección 7.1).
- En la cresta, naranja con latido (4.4).

### 4.3 Chevrons de curva

Sustituyen a los chevrons de líneas de `elementos-circuito` 8. **v1.4: pasan a ser hologramas (15.1)**; lo de abajo vale para dónde salen y el barrido.

- Salen en los tramos de **`CurveWarnings`**, en la barrera **exterior** de la curva. El lado se sigue calculando solo por la curvatura (`elementos-circuito` 8.1).
- Uno cada **6 m**, desde `inicio + 8` hasta `fin − 6`.
- Cada chevron es un **`>>`** que apunta **en el sentido de la marcha**, pintado sobre la **cara interior** (x = 0,485, a 1,5 cm de la cara):
  - dos `>` centrados a **−0,45 m y +0,45 m** de `s` del chevron;
  - cada `>`: un brazo de (z −0,45; y 1,02) a (z +0,25; y 0,66) y otro de (z +0,25; y 0,66) a (z −0,45; y 0,30), de **0,13 m** de grueso.
- Geometría emisiva propia, **naranja `#FF8A2A`**, base **0,7**, con barrido (7.2).
- Si un circuito no tiene `CurveWarnings`, no salen chevrons. **No se calculan solos**. **v1.6**: los cuatro circuitos llevan ya sus avisos de curva fijos (sección 17).
- Color en un parámetro: si junto a los pianos naranjas carga mucho, se prueba en **cian** (nota del catálogo) y se decide en la etapa 3.

### 4.4 Tramo de cresta

Sustituye al tramo naranja de líneas de `elementos-circuito` 9.3.

- De **45 m antes a 45 m después** de cada `CrestWarnings`, en los dos lados, la **franja del labio pasa a naranja `#FF9D32`** con latido: intensidad = 2,2 × (1,2 + 0,3 · sen(2π · 0,8 · t)), es decir, de ×0,9 a ×1,5 a 0,8 Hz.
- Entra y sale con un fundido de **3 m** de `s`.
- En ese tramo **no** hay ola azul.
- Las **balizas** de la cresta (`elementos-circuito` 9.2) siguen como están, con la base en el labio (1,48 m en v1.1; **2,96 m** desde v1.2).

### 4.5 Luces reales

> **Quitadas el 2026-12-23** (`circuito-postes` 10.1): ya no hay luces redondas en la barrera, ni reales ni pintadas, ni su parpadeo ni su difuminado. La luz la da la franja del labio (`kit_lip_glow`, `Track.BarrierLipLight`). Lo que sigue, y lo que se dice de la «fila de luces» en el resto de la spec, queda como historia.

- La pieza lleva un punto **`L_BarrierGlow`** en (x 0,4; y 1,34; z 2), con color **`#4A7DFF`**, energía **8** (v1.2; antes 6) y alcance **16 m**, y la propiedad nueva **`every`**: solo vale en uno de cada n módulos. **v1.2: `every = 6`, cada 24 m por lado, enfrentadas** (antes `every = 3`, cada 12 m).
- `TrackLightPool` sube a **8 luces** y su reparto pasa a ser el de la maqueta, **por lado**: el punto de luz del tramo de 12 m en el que está la nave, el **anterior** y los **dos siguientes**, cuatro por lado.
- Energía de cada una: `E × max(0, 1 − dd²) × (1 + 0,6 · exp(−((ls − s − 10) / 26)²)) × parpadeo`, con `dd = |ls − s| / (2 × separación)` (v1.2: con 2,6 una luz entraba a 0,44 y saltaba), `ls` la `s` del punto y `s` la de tu nave. Así entran y salen sin saltos y no hace falta otro fundido.
- Sin sombras. En las capas de pista (8.6).
- **v1.2, todas las luces de la fila encendidas en toda la vuelta**: las reales junto a la nave y las demás **pintadas** por los shaders (`kit_barrier_glow`, con `1 − w`), con el mismo empuje. Las pintadas brillan × 1,5 (`Track.KitPaintedGlow`).
- **v1.2, parpadeo propio de cada luz**: periodo 1,6 s, encendida el 72 %, fundidos de 0,18 s, apagada a 0; el desfase de cada una sale de su número (paso áureo) y el lado izquierdo va media vuelta desplazado.
- **v1.2, las reales no alumbran la barrera** (solo suelo y pianos: capa `TrackKitBuilder.RealLitLayer`). En su cara todas son pintadas, con la mancha **alargada en horizontal y aplastada en alto** (`glow_shape` = (1,3; 3), brillo 0,7): la luz real subía y bajaba por toda la pared como una columna.
- **v1.2, difuminado con la velocidad**: de 70 a 110 m/s las reales se apagan (`w × (1 − blur)`) y las pintadas las sustituyen, con una **estela solo hacia atrás** (contra la marcha) de hasta 2 veces su largo; nítidas por delante (`Track.KitBlurFrom`, `KitBlurTo`, `KitBlurStretch`).

## 5. Pianos (`kerb_ramp`)

### 5.1 Forma

- **Dentro de la pista**, de **17,2 a 19,9 m** del eje. Perfil en (x desde el borde, y):

  `(−2,8; 0) → (−2,68; 0,07) → (−0,38; 0,13) → (−0,1; 0)`

  Sube hacia fuera hasta **13 cm** y cae en bisel en los dos lados.
- **Placas de 2,5 m** alternas: **naranja `#FF6A10`** (rugosidad 0,35, metal 0,05, barniz 1 con rugosidad 0,12) y **grafito `#1B1E24`** (rugosidad 0,4, metal 0,5, barniz 1 con rugosidad 0,15). `KitPaint` con barniz (`CLEARCOAT`). Desgaste (R) en el bisel de dentro, donde pisan.
- **Junta de luz** entre placa y placa: tira de **0,14 m** a lo largo, que sigue el perfil, a 6 mm por encima. **Naranja `#FF9D32`**, base **0,9**; se enciende al pisarla (8.3).
- **Tapas** de entrada y salida de **0,5 m** que bajan el perfil a 0 a lo largo de `s`, para que no haya un escalón de cara a la nave.
- Con el reparto de módulos de la spec 1 (2.1), las placas se estiran un poco para que el tramo acabe en placa entera.

### 5.2 Dónde van: `KerbPlanner`

Clase pura que propone los tramos a partir del eje:

1. **Curvas**: tramos donde |curvatura| ≥ **1/600 m⁻¹** (radio ≤ 600 m) durante al menos **40 m**. Huecos de menos de 10 m se juntan **si los dos tramos giran al mismo lado** (v1.1). El sentido del giro da el lado de dentro.
2. Por curva, de `a` a `a + n` (largo `n`), como en la maqueta:
   - **Vértice, lado de dentro**: de `a + 0,28 · n` a `a + 0,72 · n`.
   - **Salida, lado de fuera**: de `a + 0,8 · n` a `a + n + 60`.
3. Un piano de menos de **10 m** no se pone. Uno que cruzaría la meta se corta en la meta (la validación de la spec 1 no deja tramos que la crucen).

En el `TrackDefinition`, la colocación de `kerb_ramp` en `Pieces`:

- **Sin `Spans`** → se usan los del `KerbPlanner`.
- **Con `Spans`** (cada uno con su lado) → se usan esos, a mano, y el planificador no cuenta.

En la etapa 2 se apuntan en `docs/historial.md` los tramos que salen en cada circuito, para poder retocarlos.

## 6. Montaje en los circuitos

Los cuatro circuitos ganan en `Pieces`:

| Pieza | Colocación |
|---|---|
| `track_slab` | Continua |
| Suelo | Según `FloorStyle` (`Random` por defecto) |
| `kerb_ramp` | Sin `Spans` (calculados) |
| `barrier_panels` | Continua, `Ambos` |

- **Firmas, récords y fantasmas no cambian** (las piezas no entran en la firma).
- Circuit_Tunnel-Test: el piano de salida de la curva 1 acaba en ≈ 842 m y el túnel empieza en 821: entra ≈ 21 m en la boca (v1.1). Se deja así salvo que quede mal; entonces se acorta a mano.
- La **pieza de calibración** `kit_probe` se quita de Circuit_Tunnel-Test.

## 7. Luces animadas

Todas en `KitEmissive`, con `s` = `UV2.x` del vértice y el reloj `vectory_time` (se congela en pausa).

### 7.1 Ola que sigue a tu nave

Para la luz del borde, los pilotos de carril y la franja de la barrera:

- `ds` = `s − s_tuya`, envuelta a ±media vuelta.
- **Intensidad** `I = base + ola · exp(−((ds − 10) / 26)²)`: el pico va **10 m por delante** de tu nave.
- **Color** = `C · I`, mezclado hacia blanco: `mix(C·I, C·0,4 + 0,6, clamp((I − base) / 6, 0, 0,5))`.
- Solo sigue a **tu** nave (lo dice la maqueta). Los rivales no hacen ola.
- Base y ola de cada luz en las tablas de 3 y 4.

### 7.2 Barrido de los chevrons

- `f = fract(2,2 · t − s / 45)`.
- `I = 0,7 + 2,2 · exp(−((f − 0,5) / 0,07)²)`, con la mezcla hacia blanco de 7.1.
- Barre **en el sentido de la marcha**, unas 2,2 veces por segundo. No depende de la nave.

### 7.3 Niebla y glow

La niebla y el glow son los del juego. Lo que pasa de 1 entra en el glow, como el resto.

## 8. Lo que se traslada

Regla 2 del catálogo: lo que reacciona a la nave se **adapta** a las piezas nuevas. **Las reglas de cada sistema no cambian.**

### 8.1 Destello naranja de la barrera

`barreras-y-colisiones` 5: radios, intensidades, duraciones, un destello por lado y congelado en pausa, **igual**. Se usa la misma clase pura; cambia solo cómo se pinta:

- Uniforme global nuevo **`vectory_barrier_flash`**: por lado, `s` del impacto, radio e intensidad máxima del momento. **v1.5**: son dos, `vectory_barrier_flash_left` y `_right` (no caben en un `vec4`), con el más fuerte de cada lado de las 8 naves.
- En la barrera de ese lado, con `I` = la intensidad del destello en esa `s`:
  - **franja**: color hacia naranja `#FF9D32` en proporción a `I` e intensidad × (1 + 2·`I`);
  - **cara interior del panel**: emisión naranja × 1,2·`I`, más fuerte abajo (donde roza la nave) y que se apaga hacia el labio;
  - **una luz real naranja** por lado en el punto del impacto, a 0,75 m de alto y 0,3 m delante de la cara: energía 5 × `I`, alcance **8 m**, sin sombras. Fuera del grupo de 4.5.
  - **v1.5** (con lo de arriba no se veía: la barrera ya va muy iluminada y subir el brillo solo la volvía blanca): el panel **se tiñe de naranja** en proporción a `I` (`flash_tint` 1), se apaga ahí su brillo azul pintado y emite × **2** (no 1,2); franja × (1 + **1** · `I`); luz real de energía **6** a **2 m** de la cara (a 0,3 m quemaba un punto blanco).
- Para las mismas naves que hoy (inventario, punto 3).

### 8.2 Chispas, humo y soplido

- **Chispas** (`efectos-1`): rebotan en la barrera **solo por debajo de 1,48 m**. Por encima del labio, siguen su camino (antes la barrera medía 3 m). Contra el suelo, ver 8.4. **v1.5**: por debajo de **2,96 m** (el labio de la barrera de dos niveles); las que ya caen por detrás de ella (más de 0,55 m) no vuelven dentro.
- El punto de contacto (0,75 m) y lo demás de `efectos-1`, igual.
- **Soplido de muros** (`sonido-10`) y **sonidos de choque** (`sonido-8`): no cambian (la colisión está donde estaba).

### 8.3 Pianos: junta y vibración

Nuevo, pero solo visual: la nave **no sube** al pisar el piano (la física se queda).

- **Pisar** (`KerbContact`, puro, por nave): la nave está dentro de un tramo de piano y su posición lateral hacia ese lado es **≥ 16,6 m** (17,2 − 0,6).
- **Contacto suavizado** `hit` de 0 a 1: sube con τ **0,04 s** y baja con τ **0,17 s** (maqueta: 25 y 6 por segundo).
- **Junta de luz**: `I += 2,6 · hit · exp(−(ds / 7)²) · (0,7 + 0,3 · sen(60 · t))` (**v1.5: 8 y 10 m**, `kerb_gain` y `kerb_width` del material; con 2,6 y 7 no se veía y en persecución quedaba bajo la nave), con `ds` la distancia en `s` a la nave que pisa. Vale para **las 8 naves**: `TrackKitUniforms` escribe el `hit` de cada una en una **segunda fila** de `vectory_ships` (pasa a 8 × 2).
- **Vibración**, solo de **tu** nave y solo en el suelo:
  - cámara: `a = hit × 0,045 m`; arriba `a · sen(83·t)` y de lado `0,6 · a · sen(61·t)`;
  - casco (visual): arriba `0,6 · a · sen(90·t)`; también en los rivales con su `hit`.
  - En **cabina**, como el resto de sacudidas, al **50 %** y con el ajuste **COCKPIT SHAKE** de SETTINGS.
  - En pausa, nada.
- Sonido: sección 15.2 (v1.4).

### 8.4 Lo que va pegado al suelo

Los pianos levantan el suelo **hasta 13 cm**. Para que nada se hunda en ellos, una clase pura **`TrackVisualSurface`** da la altura visual extra en (`s`, `d`): 0 fuera de los pianos y el perfil de 5.1 (con las tapas) dentro.

La usan, sumándola a la altura de la superficie que ya usan:

- marcas y brillo del derrape (`efectos-2`);
- efectos del aterrizaje (`efectos-3`);
- rebote de las chispas en el suelo (`efectos-1`);
- sombra y brillo de levitación de la nave.

La física y la altura de vuelo **no** la usan.

### 8.5 Escenografía

- La superficie opaca y el canto de `escenografia` 2 los sustituyen el suelo y la losa.
- Haces de anclaje: esperan a `escenografia` (v1.1). Rejilla, ciudad, neblina y polvo: igual.

### 8.6 Luz de las naves sobre la pista

- `efectos-8-luces` 7.2: el suelo recibía la luz de las naves con un material emisivo de apaño. Ahora el **suelo, la losa, los pianos y la barrera** van en la **capa de pista** y reciben de verdad la luz lateral, la trasera, la de las toberas y los faros.
- Lo de `efectos-8-luces` de que el casco no se queme sigue valiendo. Si con los paneles claros de la barrera las luces de nave queman, **se avisa** antes de bajar nada.

### 8.7 Lo que se queda de líneas

Meta, checkpoints, semáforo, parrilla y balizas de cresta siguen como están hasta su spec. Si alguno queda mal con las piezas nuevas (p. ej. los marcos de parrilla sobre el suelo mojado), **se avisa** y se apunta para su spec.

## 9. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Blender** | Las 5 piezas (secciones 2–5): scripts, `.glb`, manifiestos, fichas y capturas | Comprobación de scripts · Manual 1–3 · Commit `feat:` |
| **2 · Montaje** | `KerbPlanner`, colocación en los 4 circuitos, `Replaces`, chevrons por `CurveWarnings`, tramos de cresta (sin animar), `kit_probe` fuera | Pruebas 1–7 · Manual 4–8 · Commit `feat:` |
| **3 · Materiales y luz** | Materiales finales, presets por suelo, luces animadas (7), grupo de luces (4.5), capa de pista (8.6) | Pruebas 8–10 · Manual 9–15 · Commit `feat:` |
| **4 · Reacciones** | Destello (8.1), chispas (8.2), pianos (8.3), `TrackVisualSurface` (8.4) | Pruebas 11–15 · Manual 16–22 · Commit `feat:` |
| **5 · Hologramas y luz naranja** | 15.1, con un inventario corto antes (de dónde salen hoy los chevrons pintados y cómo se pasa el lado a la franja y a la fila) | Pruebas 16–19 · Manual 23–27 · Commit `feat:` |
| **6 · Sonido de los pianos** | 15.2: tu nave y luego los rivales | Pruebas 20–27 · Manual 28–34 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 10. Arquitectura

- `art/blender/kit/`: **`track_slab.py`**, **`floor_wet.py`**, **`floor_wipeout.py`**, **`kerb_ramp.py`**, **`barrier_panels.py`**, con `kit_lib.py`. `run_kit.ps1` las lanza.
- `assets/track_kit/<id>/`: `.glb`, manifiesto y ficha de cada una.
- **`KerbPlanner`** (puro): sección 5.2.
- **`KerbContact`** (puro): pisar y `hit` por nave (8.3).
- **`TrackVisualSurface`** (puro): altura visual extra (8.4).
- **`CurveChevronLayout`** (puro): `s` y lado de los chevrons desde `CurveWarnings` (4.3). Sustituye a la disposición de chevrons de `elementos-circuito`.
- **`CrestStripeSpans`** (puro): tramos naranjas desde `CrestWarnings` (4.4).
- **`BarrierLightLayout`** (puro): qué puntos de luz enciende el grupo y con qué energía (4.5); v1.4, también su color (15.1.4).
- **`CurveOrangeSpans`** (puro, v1.4): tramos naranjas desde `CurveWarnings` y el factor `o` en (`s`, lado) (15.1.4).
- **`HoloChevronMesh`** (v1.4): malla de los paneles desde `CurveChevronLayout` (15.1.2), sin reglas dentro; shader `kit_holo_chevron` (15.1.3).
- **`KerbRumbleVoice`** (puro, en `scripts/Audio/`, sin Godot, v1.4): `KerbRumbleVoice(fs, seed)`, `Update(v, top, hit, cabS, fac, volume, pan)`, `Mix(output)` (mono, y `Pan` para tu nave), `Reset()`. Valores de 15.2.2 como constantes.
- Lo de Godot (`TrackKitBuilder`, `TrackKitUniforms`, `TrackLightPool`, materiales) **sin reglas dentro**.
- Los sistemas de efectos solo cambian de dónde leen la altura del suelo (8.4) y el límite de rebote (8.2).

## 11. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| Luces en el grupo | 8 |
| Separación de las luces de barrera | 12 m (`every = 3`) |
| Curvatura mínima para piano | 1/600 m⁻¹, 40 m |
| Reparto del piano (vértice / salida) | 0,28–0,72 / 0,8 → +60 m |
| Piano mínimo | 10 m |
| Lateral para pisar el piano | 16,6 m |
| `hit` subida / bajada | τ 0,04 s / 0,17 s |
| Vibración del piano | 0,045 m |
| Chevrons: separación / color | 6 m / naranja (alternativa cian) |
| Cresta: medio tramo / fundido | 45 m / 3 m |
| Destello: luz real | energía 6, alcance 8 m, a 2 m de la cara (v1.5) |
| Presets de cada suelo | Sección 3.4 |
| Holograma: tamaño / filas (alto, separación) | 1,2 / baja 1,00 m y 1,50 m · alta 2,25 m y 1,50 m (v1.4) |
| Holograma: color / intensidad / barrido | `#FF8A2A` / 1,2 / 2,2 por s |
| Holograma: líneas / parpadeo / interferencias / marco | 0,50 / 0,20 / 0,08 / 0,14 |
| Naranja de curva: qué / color / intensidad / fundido | fila y franja / `#FF9D32` / 1,0 / 3 m |
| `KerbVolumeChase` / `KerbVolumeCabin` | 3,0 / 4,0 (**v1.7**; antes 0,45 / 0,60) |
| `KerbStereo` | 0,55 |
| `KerbCabinBody` (lowshelf 90 Hz) | 4 dB |
| `KerbMinSpeed` / `KerbFullSpeed` (km/h de VECTOR) | 20 / 180 |
| Rivales: piano (`rivales.rkerb`) | 100 % |

Colores, perfiles y bases e intensidades de las luces van **con nombre** en las fichas y shaders.

## 12. Pruebas

### Unitarias

1. **`KerbPlanner`** con Circuit_Tunnel-Test (con 1/600 m⁻¹, curva 1 de ≈ 291 a 782 m y curva 2 de ≈ 1.362 a 1.853 m, sentido horario; medido en el inventario, v1.1): pianos de dentro (lado **derecho**) de ≈ 428,5 a 644,5 y de ≈ 1.499,5 a 1.715,5; de fuera (lado **izquierdo**) de ≈ 683,8 a 842 y de ≈ 1.754,8 a 1.913 (± 2 m por el cálculo de la curvatura). Una S (curvas de sentido contrario a menos de 10 m) da dos tramos, no uno.
2. **`KerbPlanner`**: en una recta, nada; con `Spans` a mano, se usan esos; un tramo que cruza la meta se corta; uno de menos de 10 m no sale.
3. **Perfil del piano** (`TrackVisualSurface`): 0 a 17,2 m del eje; 0,13 a 19,62 m; 0 a 19,9 m; 0 fuera de los tramos; en la tapa, la mitad a mitad de la tapa.
4. **Chevrons**: tramo de `CurveWarnings` de 300 a 400 en una curva a la derecha → en la barrera **izquierda**, en 308, 314, … hasta 392 (el último antes de 394). Sin `CurveWarnings`, ninguno.
5. **Cresta**: `CrestWarnings` en 1.000 → tramo naranja de 955 a 1.045 en los dos lados.
6. **`Replaces`**: con las piezas, no se construyen las líneas del suelo, la superficie de `escenografia`, la barrera de líneas, los chevrons ni el tramo de cresta. Meta, checkpoints, parrilla, semáforo y balizas, sí.
7. **Física y firmas**: el límite de la barrera sigue en medio ancho + 0,5 (20,5 m); las firmas de los 4 circuitos no cambian; las pruebas de colisión de `barreras-y-colisiones` pasan igual.
8. **Ola**: con `ds` = 10, `I` = base + ola; con `ds` = 36 o −16, base + ola · e⁻¹. Envuelta: con tu nave en 2.140 y una luz en 8 (vuelta de 2.142), `ds` = 10.
9. **Barrido**: con `f` = 0,5, `I` = 2,9; con `f` = 0, `I` ≈ 0,7.
10. **Luces de barrera**: con la nave en `s` = 100, por lado se encienden las de 84, 96, 108 y 120; energía 0 a `dd` = 1; más energía cerca de `s` + 10.
11. **Destello**: mismas pruebas 12 y 13 de `barreras-y-colisiones` con la clase de siempre; la luz real vale 5 × `I`.
12. **Chispas**: una chispa a 1 m de altura contra la barrera rebota; a 3,1 m, pasa (v1.5: el labio está a 2,96).
13. **`KerbContact`**: a 16,7 m del lado del piano, dentro del tramo → `hit` > 0,9 a los 0,1 s; al salir, < 0,25 a los 0,23 s. En el lado contrario o fuera del tramo, nada. En el aire, nada.
14. **Vibración**: con `hit` 0, 0; en cabina, la mitad; con la pausa, nada.
15. **Superficie visual**: una marca de derrape sobre el piano queda 3 cm por encima del perfil, no dentro.
16. **Paneles** (v1.4): con el tramo de la prueba 4, un panel por chevron y fila (15 + 15), a 19 m del eje en el lado izquierdo y con centro a 1,00 y 2,25 m; sin `CurveWarnings`, ninguno.
17. **`CurveOrangeSpans`**: tramo de 300 a 400 a la izquierda (`F` 3) → `o` = 0 en 299 y 401, 0,5 en 301,5 y 398,5, 1 en 350; en el lado derecho, 0. Envuelto: un tramo que cruza la meta funciona igual.
18. **Color de la fila**: una luz en `s` = 350 del lado exterior sale `#FF9D32`; la de enfrente, `#4A7DFF`.
19. **Barrido del holograma**: con `f` = 0,5, `I` = 3,48 (2,9 × 1,2); con `f` = 0, ≈ 0,84.
20. **Ritmo**: a 300 km/h, 33,3 golpes por segundo (± 1 en 3 s); con `fac` 1,1, un 10 % más.
21. **Silencio**: con `hit` 0 desde el principio, salida 0 y la voz no se calcula; por debajo de 20 km/h (VECTOR), 0.
22. **Pico**: a 150, 300 y 496 km/h con `hit` 1 y `vol` 1, durante 2 s y 20 semillas, sin NaN y por debajo de 2,0 (en la maqueta, ≈ 1,3 a 150, 1,7 a 300 y 1,8 a 496 km/h; con `vol` 0,45, por debajo de 0,85).
23. **Caída**: tras `hit` de 1 a 0 (τ 0,17 s), el valor eficaz a los 0,5 s es menos de 1/10 del de dentro.
24. **Lado**: `pan` +0,55 → `R` > `L`; −0,55, al revés.
25. **Cabina**: con `cabS` 1, el volumen 4,0 (**v1.7**) y +4 dB por debajo de 90 Hz.
26. **Semilla**: misma semilla, mismo búfer; VECTOR tuya, 353361.
27. **Sin basura**: `Mix` no reserva memoria.

### Comprobación de los scripts de Blender

- Cada script falla si falta un objeto, un material o el `L_BarrierGlow` del contrato.
- Dos ejecuciones seguidas dan el mismo `.glb` (o las mismas cifras del manifiesto).

### Manual (el usuario)

**Etapa 1 · Blender**

1. `run_kit.ps1` termina las 5 piezas sin errores, con `.glb`, manifiesto, ficha, `.blend` y capturas.
2. En las capturas: juntas hundidas con bisel en los dos suelos, anclajes en las esquinas del Wipeout HD, labio y tornillos de la barrera, chevrons y franja, rampa y juntas del piano. Comparar con la maqueta en las mismas vistas.
3. En los `.blend`: weighted normals en el labio y en el piano; colores de vértice en sus canales.

**Etapa 2 · Montaje**

4. `circuit_01`, TEST OVAL, TEST HILLS y Circuit_Tunnel-Test: suelo, losa, barrera y pianos en toda la vuelta, sin huecos al pasar la meta. Ya no hay líneas de suelo ni barrera de líneas.
5. La barrera está **pegada a donde choca la nave**: rozarla en recta, en curva, en el peralte de TEST HILLS y dentro del túnel.
6. Pianos en el vértice de dentro y a la salida por fuera de cada curva. Los tramos apuntados en `docs/historial.md`.
7. Chevrons en las curvas con `CurveWarnings`, en la barrera de fuera. Tramo de cresta en TEST HILLS, con sus balizas de siempre.
8. Desde abajo (cámara exterior en una cresta o en un cruce), la losa tapa la pista y los haces cuelgan del canto.

**Etapa 3 · Materiales y luz**

9. Suelo A: charcos que reflejan la ciudad, la barrera y los faros; juntas que cogen la luz. Comparar con la maqueta (SUELO A, PIANOS A, BARRERA B) en persecución, cabina y pie de pista.
10. Wipeout HD (forzar `FloorStyle`): reflejo suave, sin charcos, borde blanco azulado. Pianos y barrera **casan igual de bien** con los dos.
11. `Random`: en varias carreras salen los dos suelos, y el mismo toda la carrera.
12. Ola azul que va 10 m por delante de tu nave en la franja, el borde y los pilotos. Luces reales azules en la barrera junto a la nave, sin saltos al recolocarse.
13. Chevrons barriendo en el sentido de la marcha. Decidir si se quedan en naranja o pasan a cian junto a los pianos.
14. Luz de las naves (laterales, freno, toberas, faros) sobre el suelo, los pianos y la barrera. El casco no se quema.
15. Pausa: ola, barrido, latido de la cresta y luces, congelados.

**Etapa 4 · Reacciones**

16. Rozar y chocar contra la barrera: destello naranja en la franja y la cara del panel, con su luz naranja, de los mismos tamaños y tiempos que antes.
17. Chispas: rebotan en la barrera por abajo y se escapan por encima del labio.
18. Pisar un piano: las juntas se encienden bajo la nave y vibra suave (más en persecución que en cabina; COCKPIT SHAKE la quita en cabina). Los rivales que lo pisan también encienden las juntas.
19. Derrapar sobre un piano: las marcas van pegadas al piano, sin hundirse. La sombra y el brillo de levitación, igual.
20. Aterrizar de la cresta sobre un piano (si se puede): los efectos encima del piano.
21. Soplido de muros y sonidos de choque como antes.
22. Rendimiento: FPS antes y después en los sitios del inventario, con los 8 en la salida y dentro del túnel. Si bajan de forma notable, se apunta qué pieza u opción cuesta más.

**Etapa 5 · Hologramas y luz naranja (v1.4)**

23. Curvas con `CurveWarnings`: dos filas de `>` gruesos de holograma a 1,5 m de la barrera exterior, barriendo en el sentido de la marcha; ya no hay chevrons pintados en la cara.
24. Líneas de barrido, parpadeo y una interferencia leve, como en la maqueta (B · Cortina flotante, `>` grueso). Atravesarlos a la salida de la curva no llena la pantalla.
25. En el tramo, la fila de luces (reales y pintadas) y la franja de la barrera exterior en naranja, con su parpadeo y su ola; fundido corto al entrar y salir; la barrera de dentro, azul.
26. En los charcos del suelo A se reflejan los hologramas y las luces naranjas. Cresta de TEST HILLS como antes.
27. Pausa: hologramas congelados. FPS como en la etapa 4.

**Etapa 6 · Sonido de los pianos (v1.4)**

28. Persecución: pisar un piano suena «brrrr-rrr» sordo por el lado del piano; al salir se apaga solo, sin corte.
29. A 150, 300 y 396 km/h el traqueteo va más rápido con la velocidad; por debajo de 20 km/h no suena.
30. Cabina: más apagado por el filtro de cabina, pero con más cuerpo.
31. RACE: un rival que pisa un piano delante de ti se oye desde fuera, con su Doppler y su lado, y enciende las juntas.
32. `Circuit_Tunnel-Test`: el piano que entra en la boca del túnel suena con eco.
33. BLADE y HAMMER: igual, con sus puntas.
34. Comparar con la maqueta. Si suena distinto, **es un fallo de traducción**: revisar Q, frecuencias, envolventes y suavizados antes de tocar volúmenes. Rendimiento como antes.

## 13. Fuera de alcance

- Meta, checkpoints, semáforo, parrilla y balizas de cresta nuevos: una spec por pieza.
- Vibración del mando. (El sonido de los pianos entra: sección 15.2.)
- Las propuestas A, C y D de holograma y las formas `>>`, `>>>` y flecha (se quedan en la maqueta).
- Un sonido de piano distinto por nave o por tipo de piano (solo hay pianos A).
- Que la nave suba o rebote al pisar el piano.
- Pasar el túnel a material con luz (catálogo: «se repasará»).
- Puente, paneles de frenada, balizas de vértice, escapatorias, estructura bajo la pista y piezas de ambiente.
- Marcas o arañazos que se queden en la barrera o en los pianos.
- Lluvia o humedad que cambie durante la carrera.
- Ajustes de calidad en SETTINGS.

## 14. Cambios de la etapa 3 (v1.2)

Decididos por el usuario jugando; están también en su sitio de arriba, marcados **v1.2**:

- **Suelos continuos**: sin juntas en los dos; el Wipeout HD, también sin anclajes. Más claros y rugosos (3.2, 3.3).
- **Barrera a dos niveles**, de 2,96 m, con una junta entre niveles (la franja) y otra bajo el labio; detalle sobre la cara y pintura mate (4.1, 4.2).
- **Luces de la barrera** cada 24 m por lado, enfrentadas, energía 8; todas encendidas (reales cerca, pintadas lejos) con parpadeo propio; en la cara de la barrera solo pintadas, alargadas en horizontal; difuminado con estela hacia atrás a alta velocidad (4.5).
- **Antialiasing**: MSAA 3D 4× en el proyecto, con los reflejos de pantalla (los charcos se quedan); antialiasing especular y detalle que se apaga con la distancia en los shaders del kit, y desgaste metálico que se apaga lejos (con MSAA y SSR daba puntos blancos). La cabina 3D va sin MSAA (doblaba su coste).
- La llama de las toberas acota su coordenada: con MSAA salía una mancha blanca (NaN en el borde).

## 15. Chevrons holográficos, luz naranja y sonido de los pianos (v1.3 / v1.4)

Pedido por el usuario el 2026-12-09, tras cerrar la etapa 3, y **definido** el mismo día sobre la maqueta (v1.4). Entra en las **etapas 5 y 6** (sección 9). El resto de la etapa 4 (8.1, 8.2, la junta y la vibración de 8.3 y 8.4) puede seguir sin esperar.

Maqueta: la misma, **`designs/circuito-suelo-pianos-barrera.html`**, ya con la sección 15 (grupos «15.1» y «15.2»). Sus valores por defecto son los elegidos. Partes que cuentan:

- 15.1: **`HP`** (propuestas; la elegida es la **B**), **`HOLO0`** (valores elegidos), **`holoMat`** (el shader del holograma), **`buildHolo`** (dónde van los paneles), **`ORU`**, **`ORGLSL`** y **`orAt`** (naranja por tramo), y los cambios en `glowMat`, `KGLSL` y `poolRow`.
- 15.2: **`KerbVoice`** (la voz), **`KS0`** (valores elegidos), **`Biquad`** y **`mkRng`**, y **`audioFrame`** (cómo se le pasan los datos y cómo se mezcla).
- **No** son parte de la spec: el rival de relleno y su trazada, el motor aproximado (`Core`), el túnel aproximado (en el juego es el de `sonido-9`) y el panel de mandos.
- **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

### 15.1 Chevrons holográficos y luz naranja

#### 15.1.1 Qué cambia

- Los **chevrons de curva** dejan de ser geometría emisiva pintada en la cara (4.3): pasan a ser **paneles de holograma** paralelos a la barrera exterior, separados de ella **1,5 m** hacia la pista, en **dos filas** (frente al nivel de abajo y frente al de arriba). Propuesta elegida: **B · Cortina flotante**, con la forma **`>` grueso**.
- En los tramos de `CurveWarnings`, en la barrera **exterior**, **la fila de luces (4.5) y la franja de la junta (4.2) pasan a naranja**.
- **Igual que antes**: dónde salen (tramos de `CurveWarnings`, barrera exterior, lado calculado por la curvatura con `CurveChevronLayout`), uno cada **6 m** de `inicio + 8` a `fin − 6`, que barren **en el sentido de la marcha** con la misma fórmula, y que **no tocan la física**. La nave los atraviesa (a la salida de la curva, la trazada pasa por ellos): es lo esperado.
- La geometría de los chevrons pintados de 4.3 **se quita** (de `barrier_panels.py` o de donde se genere; lo dice el inventario de la etapa 5).

#### 15.1.2 Paneles

| Qué | Valor |
|---|---|
| Panel | rectángulo plano de **2,40 m** a lo largo × **1,08 m** de alto (base 2 × 0,9 m × tamaño **1,2**), centrado en la `s` del chevron |
| Fila baja | centro a **1,00 m** de alto; a **1,50 m** de la cara interior → **19,00 m** del eje |
| Fila alta | centro a **2,25 m** de alto; a **1,50 m** de la cara → **19,00 m** del eje |
| Orientación | paralelo a la barrera, mirando a la pista; **doblado por la pista** en 4 tramos a lo largo (como `buildHolo`) |
| Coordenadas | `UV.x` de 0 a 1 en el sentido de la marcha, `UV.y` de 0 (abajo) a 1; atributo con la `s` del chevron (la misma en todo el panel) y un **id** por panel (1, 2, 3… en el orden de `buildHolo`) |

- Se generan **por código** desde `CurveChevronLayout` (una malla por circuito con todos los paneles), sin Blender: son planos. Van con la barrera B (si un circuito no tiene `CurveWarnings`, no hay paneles).
- Con 40 m de pista y 1,5 m de separación, los paneles quedan sobre el piano exterior (17,2–19,9 m): es lo elegido.

#### 15.1.3 Shader del holograma (`kit_holo_chevron`)

Sin luz, **aditivo**, sin escribir profundidad, sin cara trasera recortada, con `vectory_time`. Es `holoMat` de la maqueta; resumen, en metros del panel base (`p = (UV − 0,5) · (2; 0,9)`):

- **Forma `>` grueso**: distancia a los dos brazos de un `>` con la punta en `x = 0,45`, que van **0,9** hacia atrás y **±0,4** de alto, menos **0,12** (grueso 0,24). Borde suave de **0,022**; halo `0,45 · exp(−d / 0,07)` por fuera.
- **Barrido**: `f = fract(2,2 · t − s / 45)`; `I = (0,7 + 2,2 · exp(−((f − 0,5) / 0,07)²)) × 1,2`.
- **Color**: **`#FF8A2A`** × `I`, mezclado hacia blanco como 7.1 (con 0,7 · 1,2 de base).
- **Líneas de barrido** (0,50): `mix(1, 0,4 + 0,6 · step(0,45, fract(13 · UV.y − 1,6 · t)), 0,5)`, más una **barra** que sube: `0,5 · 0,9 · exp(−((fract(0,7 · t + 0,13 · id) − UV.y) / 0,06)²)`.
- **Parpadeo** (0,20): `1 − 0,2 · (0,75 · step(0,9, h(⌊18 t⌋ + 1,3 · id)) + 0,25 · h(⌊55 t⌋ + 2,9 · id))`, con `h(x) = fract(sin(12,9898 · x + 0,731) · 43758,5453)`.
- **Interferencias** (0,08): bandas de 1/9 de alto que se desplazan a lo largo, separación de color rojo y azul de `0,04 · 0,08` y cortes de señal; fórmulas en `holoMat`.
- **Marco y fondo** (0,14): `0,14 · (0,18 + 1,4 · borde) · (0,6 + 0,4 · UV.y)`.
- **Distancia**: × (1 − niebla) y × `smoothstep(1, 5, d)` para que no llene la pantalla al atravesarlos.
- En pausa, congelado. Lo que pasa de 1 entra en el glow.

#### 15.1.4 Luz naranja en el tramo

- **Tramo**: cada `CurveWarnings` **entero** (`inicio` a `fin`), solo en la barrera **exterior** (el lado de los chevrons).
- **Factor** en la `s` de cada cosa: `o = smoothstep(0, F, q) · (1 − smoothstep(L − F, L, q))`, con `q = s − inicio` (envuelto a la vuelta), `L` el largo del tramo y **`F = 3 m`**; fuera del tramo, 0 (`orAt` / `ORGLSL`). Una clase pura nueva, **`CurveOrangeSpans`**, da los tramos y el factor.
- **Franja de la junta** (4.2): color `mix(#3B6CFF, #FF9D32, o)` e intensidad base y ola × `mix(1, 1,0, o)`. La **ola** (7.1) sigue, en naranja.
- **Fila de luces** (4.5), con el factor de la `s` de cada luz y su lado:
  - **reales**: color `mix(#4A7DFF, #FF9D32, o)`, energía × `mix(1, 1,0, o)`;
  - **pintadas** (`kit_barrier_glow`, en suelo, pianos y cara de la barrera): cada luz suma con **su** color, `mix(#4A7DFF, #FF9D32 × 1,0, o)`.
- Parpadeo, difuminado y estela de 4.5, **igual**.
- Si un tramo de cresta (4.4) coincide con uno de curva, **manda la cresta** (su latido) en la franja. Propuesta: si no te convence, se cambia.

### 15.2 Sonido de los pianos

#### 15.2.1 Qué es

Al pisar un piano suena un **«brrrr-rrr» sordo**: un golpe por cada placa de 2,5 m, con un cuerpo grave y un retumbo, que sigue al mismo **`hit`** de la junta y la vibración (8.3). Al salir, se apaga con el `hit`.

- Para **tu nave** (estéreo hacia el lado del piano) y para **los rivales** (desde fuera).
- **Un solo sonido para las tres naves**; cada nave con **su semilla** y los umbrales escalados con **su punta**.
- Bases de `sonido-1` a `sonido-10`: biquad RBJ con **Q lineal tal cual** y frecuencia limitada a 0,45 · fs; ruido `R() * 2 − 1` con `SynthRandom` y **semilla por nave**; **sin basura** en el hilo de audio. Velocidades de VECTOR (punta 396): `k = top / 396`, `u = min(1, v / top)`.

#### 15.2.2 La voz (`KerbRumbleVoice`)

Es `KerbVoice` de la maqueta. Por bloque recibe `v` (m/s), `hit`, `top`, `fac` (Doppler; 1 en tu nave), `vol` y `pan`. Valores elegidos:

| Qué | Valor |
|---|---|
| Ritmo de placas | `fp = v / 2,5 · fac` (33,3 Hz a 300 km/h; 44 Hz a 396) |
| Golpe por placa | al pasar de placa: `A = (1 ± 0,22) · (1 + 0,5 · (2R − 1))` (acento alterno **0,22**, irregularidad **0,50**); dos envolventes a `A` |
| Envolvente del golpe | caída de `min(5 ms, 0,5 / fp)` |
| Envolvente del cuerpo | caída de `min(12,5 ms, 0,8 / fp)` (× 2,5) |
| Golpe | ruido por paso banda a `560 · fac · (1 + 0,5 · 0,65 · u)` Hz, Q 1,2, × envolvente del golpe × **0,75** × 2,2 |
| Cuerpo | seno a `140 · fac · (1 + 0,5 · env)` Hz (cae de tono), fase a 0 en cada placa, × envolvente × **0,70** × 0,7 |
| Retumbo | ruido marrón (`b = (b + 0,02 · w) / 1,02`, × 3,5) por paso bajo de `140 · fac` Hz (Q 0,7), × `(0,5 + 0,5 · cos(2π · fase))²`, × **1,05** × 1,6 |
| Paso bajo sordo | dos paso bajo en serie (Q 0,7) a `max(120, (600 + 2600 · 0,65 · u) · fac · lift)` Hz |
| Oscurecer al salir | `lift = 1 − 0 · (1 − min(1, hit / L))` = 1 (**0**: no se oscurece) |
| Nivel `L` | sube con τ 5 ms y baja con τ **0,05 s**; con esto la caída la marca el `hit` (τ 0,17 s) |
| Velocidad | `smoothstep(20·k, 180·k, km/h)` |
| Salida | `paso bajo(golpe + cuerpo + retumbo) × L × velocidad × vol` |

- Coeficientes de los filtros cada **32 muestras**; `hit` y `pan` interpolados en el bloque.
- Al empezar a sonar (salía de silencio): fase al azar y filtros a cero. Con `hit` y `L` por debajo de 1e-4, la voz **no se calcula**.
- `vol` = **3,0** en persecución y **4,0** en cabina (**v1.7**; antes 0,45 y 0,60), mezclado con `cabS`.

#### 15.2.3 Tu nave

- **Lado**: `pan = lado del piano × 0,55` (lado: +1 derecha, −1 izquierda, en el sentido de la marcha; el último piano pisado si no hay ninguno). Reparto de potencia constante, como en `sonido-10` 4.3.
- **Dónde suena**: como el soplido de `sonido-10` (5): la voz en mono entra en el **envío del túnel** (`sonido-9`), y repartida en L y R se suma a la **salida de tu nave** antes del **filtro de cabina** y del `tanh(m · master)`.
- **Cabina**: además del filtro de cabina de siempre (en la maqueta, paso bajo a 2200 Hz), el piano lleva **+4 dB de cuerpo** (lowshelf a 90 Hz, `G = 4 dB · cabS`) por el casco.

#### 15.2.4 Rivales

- Cada rival lleva su voz, con su `hit` (8.3), su punta, su semilla y su **`fac` del Doppler** (`sonido-5`).
- Mono, en el mezclador del rival **antes** de su filtro de distancia, la cabina y la atenuación; el lado lo pone su `AudioStreamPlayer3D`. Volumen: el mismo `vol` × capa **`rivales.rkerb`** (100 %).
- Por el envío del túnel del rival, como el resto de lo suyo. A más de 400 m, nada.

#### 15.2.5 Semillas

`semilla = id de nave × 16 + puesto`, con id **VECTOR 0x5645**, **BLADE 0x424C**, **HAMMER 0x484D**; puesto **1** para tu nave y **2** para un rival (en el juego, `2 + índice del rival`, para que dos rivales con la misma nave no suenen iguales). Ej.: VECTOR tuya, 353361.

#### 15.2.6 Cuándo no suena

- Fuera del piano (`hit` 0), en el aire y por debajo de 20 km/h (escalado): nada.
- **Fantasma y naves de prueba (F6)**: nada. **TIME TRIAL**: solo tu nave.
- **Pausa**: no avanza. **F10**, **RESTART** o salir: voces a reposo. **Recolocación**: sin cortes, se apaga con el `hit`.

## 16. Cambios de la etapa 4 (v1.5)

Decididos por el usuario jugando; están también en su sitio de arriba, marcados **v1.5**:

- **Destello de la barrera** más visible por el color: el panel se tiñe de naranja y pierde ahí el brillo azul, emite × 2, la franja va a naranja sin pasarse de brillo y la luz real (energía 6) va a 2 m de la cara (8.1). Dos uniformes, uno por lado.
- **Juntas del piano** × 8 y 10 m alrededor de la nave (8.3).
- **Chispas** contra la barrera por debajo de 2,96 m (8.2, prueba 12).

## 17. Cambios de la etapa 5 (v1.6)

Decididos por el usuario:

- **Avisos de curva en los cuatro circuitos**, fijos en sus `TrackDefinition`, en las curvas fuertes (radio ≤ 200 m en `circuit_01`; las dos de TEST OVAL; las dos de TEST HILLS y Circuit_Tunnel-Test): unos 30 m antes de la curva y 250 m como mucho. Los valores, en `docs/historial.md`.
- **Holograma sin niebla**: en carrera no hay niebla de profundidad; queda el fundido cercano de 1 a 5 m (15.1.3).
- La pieza `barrier_chevron` y su material desaparecen; la barrera lleva `CurveHolograms` en su ficha.
## 18. Cambios de la etapa 6 (v1.7)

Decididos por el usuario jugando:

- **Volumen de los pianos**: 3,0 en persecución y 4,0 en cabina (15.2.2); con 0,45 y 0,60 no se oía bajo el motor y el viento. La prueba 22 sigue con `vol` 1 y 0,45.
