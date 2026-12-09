# VECTORY — Spec: Circuito · Suelo, pianos y barrera

Versión 1.3 · 2026-12-09 · Estado: **aprobada hasta la etapa 3; la sección 15 está pendiente de definir** (v1.1: decisiones tras el inventario, al final de la sección 1; v1.2: cambios de la etapa 3, decididos por el usuario jugando, marcados con **v1.2** y resumidos en la sección 14; v1.3: cambios pedidos tras la etapa 3, en la sección 15)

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
| `floor_wipeout` | Suelo Wipeout HD | Continua | Eje | — | 8 m | líneas del suelo |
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
| Pilotos de carril | **no tiene** |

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

Sustituyen a los chevrons de líneas de `elementos-circuito` 8.

- Salen en los tramos de **`CurveWarnings`**, en la barrera **exterior** de la curva. El lado se sigue calculando solo por la curvatura (`elementos-circuito` 8.1).
- Uno cada **6 m**, desde `inicio + 8` hasta `fin − 6`.
- Cada chevron es un **`>>`** que apunta **en el sentido de la marcha**, pintado sobre la **cara interior** (x = 0,485, a 1,5 cm de la cara):
  - dos `>` centrados a **−0,45 m y +0,45 m** de `s` del chevron;
  - cada `>`: un brazo de (z −0,45; y 1,02) a (z +0,25; y 0,66) y otro de (z +0,25; y 0,66) a (z −0,45; y 0,30), de **0,13 m** de grueso.
- Geometría emisiva propia, **naranja `#FF8A2A`**, base **0,7**, con barrido (7.2).
- Si un circuito no tiene `CurveWarnings`, no salen chevrons. **No se calculan solos**.
- Color en un parámetro: si junto a los pianos naranjas carga mucho, se prueba en **cian** (nota del catálogo) y se decide en la etapa 3.

### 4.4 Tramo de cresta

Sustituye al tramo naranja de líneas de `elementos-circuito` 9.3.

- De **45 m antes a 45 m después** de cada `CrestWarnings`, en los dos lados, la **franja del labio pasa a naranja `#FF9D32`** con latido: intensidad = 2,2 × (1,2 + 0,3 · sen(2π · 0,8 · t)), es decir, de ×0,9 a ×1,5 a 0,8 Hz.
- Entra y sale con un fundido de **3 m** de `s`.
- En ese tramo **no** hay ola azul.
- Las **balizas** de la cresta (`elementos-circuito` 9.2) siguen como están, con la base bajada al labio (1,48 m, v1.1).

### 4.5 Luces reales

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

- Uniforme global nuevo **`vectory_barrier_flash`**: por lado, `s` del impacto, radio e intensidad máxima del momento.
- En la barrera de ese lado, con `I` = la intensidad del destello en esa `s`:
  - **franja**: color hacia naranja `#FF9D32` en proporción a `I` e intensidad × (1 + 2·`I`);
  - **cara interior del panel**: emisión naranja × 1,2·`I`, más fuerte abajo (donde roza la nave) y que se apaga hacia el labio;
  - **una luz real naranja** por lado en el punto del impacto, a 0,75 m de alto y 0,3 m delante de la cara: energía 5 × `I`, alcance **8 m**, sin sombras. Fuera del grupo de 4.5.
- Para las mismas naves que hoy (inventario, punto 3).

### 8.2 Chispas, humo y soplido

- **Chispas** (`efectos-1`): rebotan en la barrera **solo por debajo de 1,48 m**. Por encima del labio, siguen su camino (antes la barrera medía 3 m). Contra el suelo, ver 8.4.
- El punto de contacto (0,75 m) y lo demás de `efectos-1`, igual.
- **Soplido de muros** (`sonido-10`) y **sonidos de choque** (`sonido-8`): no cambian (la colisión está donde estaba).

### 8.3 Pianos: junta y vibración

Nuevo, pero solo visual: la nave **no sube** al pisar el piano (la física se queda).

- **Pisar** (`KerbContact`, puro, por nave): la nave está dentro de un tramo de piano y su posición lateral hacia ese lado es **≥ 16,6 m** (17,2 − 0,6).
- **Contacto suavizado** `hit` de 0 a 1: sube con τ **0,04 s** y baja con τ **0,17 s** (maqueta: 25 y 6 por segundo).
- **Junta de luz**: `I += 2,6 · hit · exp(−(ds / 7)²) · (0,7 + 0,3 · sen(60 · t))`, con `ds` la distancia en `s` a la nave que pisa. Vale para **las 8 naves**: `TrackKitUniforms` escribe el `hit` de cada una en una **segunda fila** de `vectory_ships` (pasa a 8 × 2).
- **Vibración**, solo de **tu** nave y solo en el suelo:
  - cámara: `a = hit × 0,045 m`; arriba `a · sen(83·t)` y de lado `0,6 · a · sen(61·t)`;
  - casco (visual): arriba `0,6 · a · sen(90·t)`; también en los rivales con su `hit`.
  - En **cabina**, como el resto de sacudidas, al **50 %** y con el ajuste **COCKPIT SHAKE** de SETTINGS.
  - En pausa, nada.
- Sin sonido en esta spec.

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
| **4 · Reacciones** | Destello (8.1), chispas (8.2), pianos (8.3), `TrackVisualSurface` (8.4) | Pruebas 11–15 · Manual 16–22 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 10. Arquitectura

- `art/blender/kit/`: **`track_slab.py`**, **`floor_wet.py`**, **`floor_wipeout.py`**, **`kerb_ramp.py`**, **`barrier_panels.py`**, con `kit_lib.py`. `run_kit.ps1` las lanza.
- `assets/track_kit/<id>/`: `.glb`, manifiesto y ficha de cada una.
- **`KerbPlanner`** (puro): sección 5.2.
- **`KerbContact`** (puro): pisar y `hit` por nave (8.3).
- **`TrackVisualSurface`** (puro): altura visual extra (8.4).
- **`CurveChevronLayout`** (puro): `s` y lado de los chevrons desde `CurveWarnings` (4.3). Sustituye a la disposición de chevrons de `elementos-circuito`.
- **`CrestStripeSpans`** (puro): tramos naranjas desde `CrestWarnings` (4.4).
- **`BarrierLightLayout`** (puro): qué puntos de luz enciende el grupo y con qué energía (4.5).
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
| Destello: luz real | energía 5, alcance 8 m |
| Presets de cada suelo | Sección 3.4 |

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
12. **Chispas**: una chispa a 1 m de altura contra la barrera rebota; a 1,6 m, pasa.
13. **`KerbContact`**: a 16,7 m del lado del piano, dentro del tramo → `hit` > 0,9 a los 0,1 s; al salir, < 0,25 a los 0,23 s. En el lado contrario o fuera del tramo, nada. En el aire, nada.
14. **Vibración**: con `hit` 0, 0; en cabina, la mitad; con la pausa, nada.
15. **Superficie visual**: una marca de derrape sobre el piano queda 3 cm por encima del perfil, no dentro.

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

## 13. Fuera de alcance

- Meta, checkpoints, semáforo, parrilla y balizas de cresta nuevos: una spec por pieza.
- Vibración del mando. (El sonido de los pianos entra: sección 15.2.)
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

## 15. Cambios pedidos tras la etapa 3 (v1.3, pendiente de definir)

Decididos por el usuario el 2026-12-09, después de cerrar la etapa 3. **Todavía no se implementan**: primero se definen sobre una maqueta, y esta sección se completa con los valores. El resto de la etapa 4 (8.1, 8.2, la junta y la vibración de 8.3 y 8.4) puede seguir sin esperar.

### 15.1 Chevrons holográficos y luz naranja

- Los **chevrons de curva** dejan de ser geometría emisiva pintada en la cara de la barrera (4.3): pasan a ser **holográficos**.
- En los tramos con chevrons (los de `CurveWarnings`, en la barrera exterior), **la luz de la barrera es naranja** en vez de azul.
- Siguen igual: dónde salen (tramos de `CurveWarnings`, barrera exterior, cálculo del lado), que barren en el sentido de la marcha y que no cambian la física.
- Por definir en la maqueta: forma, tamaño, altura y posición del holograma (sobre la cara o por encima de la barrera), su animación, a qué luces afecta el naranja exactamente (las de la fila de 4.5, la franja de 4.2 o las dos), color e intensidad del naranja, y la transición al entrar y salir del tramo.

### 15.2 Sonido de los pianos

- Al pisar un piano, el típico sonido de piano de carreras: un **«brrrr-rrr» sordo**, que **acaba difuminado y sordo** al salir de él.
- Va ligado a la junta de luz y a la vibración de 8.3 (el mismo `hit`), así que se define en **una sola maqueta unificada** de imagen y sonido.
- Por definir en la maqueta: la voz (frecuencia del traqueteo según la velocidad y las placas de 2,5 m, timbre, graves), el volumen en persecución y en cabina, el lado (estéreo hacia el piano que pisas), los rivales, el paso por el eco del túnel (`sonido-9`) y cómo se apaga.
- Sigue las bases de las specs de sonido (`sonido-1` a `sonido-10`): voz pura sin basura en el hilo de audio, semilla por nave y escalado de velocidades con la punta de cada nave.
