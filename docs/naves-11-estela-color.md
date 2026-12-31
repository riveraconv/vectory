# VECTORY — Spec: Naves 11 · Color de la estela según la pintura

Versión 1.0 · 2026-12-30 · Estado: **cerrada en la 0.54.0, sin la etapa 2**

La estela de cada nave deja de ser siempre cian y pasa a ir **acorde a la pintura que lleva**. Vale para tu nave y para los rivales. El jugador no elige el color: sale de la pintura.

**La estela en sí no cambia.** Forma, largo, ancho, brillo general, pulsos y cuándo se ve son los de hoy en el juego. Lo único que se añade es repartir el brillo entre colores (4.1) y, de día, un poco de cuerpo (5).

- **Maqueta**: `designs/naves-estela-color.html` («VECTORY · Color de la estela»). Con **Q / E** se cambia de pintura y con **T** se compara con el cian de hoy.
- **Funciones de referencia**: `PAINTS` (campo `t`), `pair`, `even`, `warm` y `ribM` (el shader, con el cuerpo de la etapa 2).
- **Orden de mando**: **1) `docs/historial.md` y el código de hoy en la forma de la estela, 2) esta spec en el color, 3) la maqueta**. La conducción, el circuito, las luces y el glow de la maqueta son aproximados.
- **Se apoya en**: `efectos-7-estelas` (`WingTrailFx.cs`, `WingTrails.cs`), los tres catálogos de pinturas y `selector-pinturas`.
- **Va después de cerrar `naves-9-colision`.** No depende de `naves-10-rastro`: puede ir antes o después. Rama `feature/trail-paint-colors`, desde `develop`. Versión: la siguiente **minor** en la etapa 1; el tercer número sube en la 2.
- **Sin Blender.**

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Color | Sale de la pintura. No se elige |
| Reparto | El de la sección 3 |
| Marcas | Con marcas o sin ellas, la misma estela |
| Boost | **Azul eléctrico** en las 20 pinturas de estela cálida (naranja, ámbar o amarilla). **Naranja** en las otras 40 |
| PAINT | No cambia: no se muestra el color de la estela |
| Forma de la estela | **Como la de ahora**: lisa, sin vórtice ni ondulaciones |

### 0.2 Vistas en la maqueta

El usuario dio por buena la maqueta con estos valores puestos:

- El tono exacto de cada pintura.
- La mezcla al color del boost, al **100 %** (hoy, 60 %).
- El brillo igualado entre colores, al **55 %**.
- El **cuerpo de día**, al **60 %** (etapa 2).

Después se corrigió la estela de la maqueta para que fuera la del juego: más fina, más corta y con menos brillo que la que vio al principio. Por eso los dos últimos **se confirman con el usuario en el juego**.

### 0.3 Lo que no cambia

- **De la estela**: carga, muestras, vida (`LifeScale` 0,5), ancho (`WidthScale` 0,8), visibilidad, intensidad, `Brightness` 0,7 y pulsos. **Sin vórtice**.
- **Llama de las toberas**, luces, halos y luz en pista: siguen con sus colores.
- **Física**, IA, equilibrio, récords y fantasma.
- **Quién lleva estela**: tú y los rivales. Ni el fantasma, ni el menú, ni el holograma, ni las naves de prueba.

## 1. Cómo está hoy (leído en el repo, 0.51.1)

- `WingTrailPalette.For(shipId, paint)` ya recibe la nave y la pintura, pero devuelve siempre `WingTrailColors.CyanOrange`.
- **Rivales** (`RivalShip`): ya le pasan su `PaintIndex`. Con cambiar el proveedor, funcionan.
- **Tu nave** (`Player._Ready`): le pasa **−1**. La pintura guardada llega después, por `Main.ApplySavedPaints` → `Player.SetHullPaint`. Hace falta poder **cambiar los colores con la estela ya montada**.
- `paint` es la combinación, de 0 a 39: 0–19 sin marcas y 20–39 con ellas.
- El shader no convierte los colores: los números llegan tal cual a `ALBEDO`.

## 2. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. Que lo de la sección 1 sigue siendo así cuando se empiece.
2. Todos los sitios por los que cambia la pintura o la nave de una nave ya montada: `ApplySavedPaints`, F5, F10 y RESTART.
3. **Mezcla del cuerpo de día** (5): si `blend_premul_alpha` de Godot 4.7 sirve para tener en un solo shader la suma de hoy y el cuerpo, y qué hay que poner para que con el cuerpo a 0 salga **el mismo píxel** que con `blend_add`. Comprobarlo con una captura, no solo en la documentación.
4. Orden de dibujo de la estela frente a la lluvia, el vapor y las marcas si deja de ser solo suma.
5. De dónde se lee, una vez al montar la carrera, si la ambientación es de día.

## 3. Colores por pintura

Son datos de cada pintura y van en su catálogo. El índice es el de la pintura (combinación módulo 20).

### 3.1 VECTOR

| Índice | `id` | Estela | Boost |
|---|---|---|---|
| 0 | `graphite_red` | `#FF2D2D` | Naranja |
| 1 | `piano_cyan` | `#36E7FF` | Naranja |
| 2 | `black_chrome` | `#FF9D32` | Azul |
| 3 | `stealth_matte` | `#FF2D2D` | Naranja |
| 4 | `pearl_white` | `#FF2D2D` | Naranja |
| 5 | `liquid_silver` | `#3D7BFF` | Naranja |
| 6 | `titanium` | `#FFB000` | Azul |
| 7 | `racing_red` | `#FF2A1E` | Naranja |
| 8 | `lava` | `#FF9D32` | Azul |
| 9 | `amber` | `#FF7A1A` | Azul |
| 10 | `taxi` | `#FF2D2D` | Naranja |
| 11 | `gold` | `#FFC23D` | Azul |
| 12 | `acid_green` | `#9DFF1F` | Naranja |
| 13 | `british_green` | `#3DFF8A` | Naranja |
| 14 | `cobalt` | `#36E7FF` | Naranja |
| 15 | `midnight` | `#4A62FF` | Naranja |
| 16 | `ice` | `#36E7FF` | Naranja |
| 17 | `violet` | `#FF43D0` | Naranja |
| 18 | `neon_pink` | `#36E7FF` | Naranja |
| 19 | `chameleon` | `#FF43D0` | Naranja |

15 usan el color de acento de la pintura. Llevan otro tono `racing_red`, `amber`, `gold` y `acid_green` (su acento es blanco o crema) y `midnight` (el suyo salía casi blanco y se confundía con las líneas de la pista). **El acento del casco no se toca.**

### 3.2 BLADE

| Índice | `id` | Estela | Boost |
|---|---|---|---|
| 0 | `woodland` | `#8CFF4A` | Naranja |
| 1 | `desert` | `#FFB84D` | Azul |
| 2 | `arctic` | `#DCEBFF` | Naranja |
| 3 | `urban` | `#FF3A2A` | Naranja |
| 4 | `night` | `#3D7BFF` | Naranja |
| 5 | `jungle` | `#3DFF5A` | Naranja |
| 6 | `tundra` | `#E6F2E6` | Naranja |
| 7 | `naval_split` | `#4FA3FF` | Naranja |
| 8 | `autumn` | `#FF8A1F` | Azul |
| 9 | `ash` | `#FF3A2A` | Naranja |
| 10 | `olive` | `#A8FF3D` | Naranja |
| 11 | `sand` | `#FFC561` | Azul |
| 12 | `field_grey` | `#7DFFA0` | Naranja |
| 13 | `ops_black` | `#FF2020` | Naranja |
| 14 | `nato_green` | `#5BFF5B` | Naranja |
| 15 | `earth` | `#FF9A3D` | Azul |
| 16 | `navy_grey` | `#58A0FF` | Naranja |
| 17 | `winter_white` | `#E2EEFF` | Naranja |
| 18 | `slate_blue` | `#4F86FF` | Naranja |
| 19 | `khaki` | `#FFD36A` | Azul |

### 3.3 HAMMER

| Índice | `id` | Estela | Boost |
|---|---|---|---|
| 0 | `site_yellow` | `#FFC21F` | Azul |
| 1 | `bright_yellow` | `#FFE01F` | Azul |
| 2 | `orange` | `#FF7A14` | Azul |
| 3 | `terracotta` | `#FF5F1F` | Azul |
| 4 | `tractor_green` | `#35FF4A` | Naranja |
| 5 | `crane_red` | `#FF2A1E` | Naranja |
| 6 | `fleet_white` | `#E8F1FF` | Naranja |
| 7 | `site_blue` | `#2F7BFF` | Naranja |
| 8 | `plant_grey` | `#CFE0F5` | Naranja |
| 9 | `coal_black` | `#FF6A14` | Azul |
| 10 | `khaki` | `#FFD06A` | Azul |
| 11 | `safety_green` | `#C6FF1F` | Naranja |
| 12 | `cream` | `#FFD98A` | Azul |
| 13 | `maroon` | `#FF1F3A` | Naranja |
| 14 | `petrol_blue` | `#1FE0D0` | Naranja |
| 15 | `yellow_black` | `#FFC21F` | Azul |
| 16 | `orange_white` | `#FF7A14` | Azul |
| 17 | `white_red` | `#FF2A1E` | Naranja |
| 18 | `green_white` | `#35FF4A` | Naranja |
| 19 | `grey_orange` | `#FF7A14` | Azul |

### 3.4 Boost

- **Naranja**: `#FF9D32`.
- **Azul** eléctrico: `#2E7BFF`.

La columna Boost **manda** y se guarda como dato. No se calcula a partir del tono.

## 4. Etapa 1 · El color (Kody)

### 4.1 De la pintura a la pareja

`WingTrailPalette.For(shipId, paint)`:

1. Pintura = `paint` módulo 20 en el catálogo de esa nave. Con −1, la pintura **por defecto** de la nave.
2. Color normal = el de la tabla. Color de boost = el naranja o el azul.
3. **A lineal**: cada canal, de sRGB a lineal. Hoy los números se pasan sin convertir. Sin este paso, los colores salen lavados.
4. **Brillo igualado**: el color lineal se multiplica por

   `k` = limitar((0,6516 / `Y`)^0,55; 0,6; 3,4), con `Y` = 0,2126·R + 0,7152·G + 0,0722·B

   0,6516 es la `Y` de `#36E7FF`. Con la misma intensidad, un rojo da casi tres veces menos luz que el cian. Los canales pueden pasar de 1.

Valores de comprobación (± 0,005):

| Color | `k` | R; G; B que llegan al shader |
|---|---|---|
| `#36E7FF` | 1,000 | 0,037; 0,799; 1,000 |
| `#FF2D2D` | 1,759 | 1,759; 0,046; 0,046 |
| `#FFC21F` | 1,047 | 1,047; 0,565; 0,014 |
| `#8CFF4A` | 0,908 | 0,238; 0,908; 0,062 |
| `#E2EEFF` | 0,867 | 0,659; 0,741; 0,867 |
| `#FF9D32` (boost) | 1,217 | 1,217; 0,410; 0,039 |
| `#2E7BFF` (boost) | 1,818 | 0,050; 0,360; 1,818 |

El cian nuevo es **más intenso y azulado** que el de hoy, que se pasaba sin convertir. Es a propósito.

### 4.2 Mezcla del boost

`BoostMix` pasa de 0,6 a **1**. Con 0,6, del cian al naranja sale un tono casi blanco, y en las otras parejas el boost queda a medias.

### 4.3 Cambiar la pintura con la estela puesta

- `WingTrails` gana `SetColors(WingTrailColors)` y `Spaceship`, el paso hasta ella.
- `Player.SetHullPaint` cambia también la estela **si el estilo es el de la nave que se ve**.
- **F10** (otra nave): la pareja de la nave nueva con su pintura. La estela se borra, como hoy.
- **F5** (otra pintura): cambia toda la estela al momento.
- La pareja se calcula **una vez** al cambiar, no en cada frame.

## 5. Etapa 2 · Cuerpo de día (Kody)

> **No se hace** (decisión del usuario): el color de la etapa 1 se ve bien de día.

La estela suma luz. De noche va perfecto, pero sobre un suelo o un cielo claros el color se lava. De día, además de sumar, **tapa un poco lo que tiene detrás**.

- Opacidad por píxel = limitar(`cuerpo` × `a` × mín(1; intensidad × `Brightness`) × e^(−3·`v`²) × 1,25; 0; 1), con `a` el apagado a lo largo que ya hay.
- Resultado = color de hoy + fondo × (1 − opacidad).
- `cuerpo` = **0,6** en HAZE, DAY y SUNSET, y **0** en NIGHT y RAIN.
- **Un solo shader** para todas las ambientaciones. El valor se pone al montar la carrera y no cambia en marcha.
- **Con el cuerpo a 0 tiene que salir exactamente lo de hoy**, comprobado al píxel. Si no se puede, se avisa antes de seguir.

Si en el juego el color ya se lee bien de día sin esto, **la etapa se puede quitar**: se enseña al usuario con el cuerpo a 0 y a 0,6, y decide.

## 6. Interacción con otros sistemas

- **Rivales**: pareja según su pintura al azar. Una nueva en cada carrera, como la pintura.
- **Cabina**: tu estela sigue sin verse. Las de los rivales, sí, con su color.
- **HAMMER con boost**: llama naranja y estela azul en sus 10 pinturas cálidas. Es lo que se ve en la maqueta.
- **Minimapa, radar y clasificación**: no usan estos colores.
- **SETTINGS**: no depende de ningún ajuste.

## 7. Inspector

Grupo **Estelas** del `Player`, que usan también los rivales:

| Parámetro | Valor |
|---|---|
| `TrailBoostMix` | 1 (hoy, 0,6) |
| `TrailColorEvenness` | 0,55 |
| `TrailDayBody` | 0,6 (etapa 2) |

Los demás siguen igual. Los valores validados pasan al código.

## 8. Arquitectura

| Pieza | Tipo | Cambio |
|---|---|---|
| `HullPaint`, `MilitaryPaint` e `IndustrialPaint` | Datos | Ganan el color de estela y si su boost es azul |
| `HullPaints` | Pura | Da esos dos datos para (estilo, índice) |
| `WingTrailPalette` | Pura | 4.1. Los dos colores de boost van aquí, como los de hoy |
| `WingTrailSettings` | Datos | `BoostMix` 1, brillo igualado y cuerpo |
| `WingTrails`, `Spaceship`, `Player` | Nodos | 4.3 |
| Shader de `WingTrails` | — | Solo en la etapa 2 |

Sin basura por frame y sin cambiar de shader en carrera.

## 9. Pruebas

### Automáticas (Texter)

1. Las 60 pinturas tienen color de estela, y son los de la sección 3.
2. Boost azul en 5 de VECTOR, 5 de BLADE y 10 de HAMMER. Naranja en las otras 40.
3. La misma pareja con el índice `i` y con `i` + 20.
4. Con −1, la pareja de la pintura por defecto: `graphite_red`, `woodland` y `site_yellow`.
5. Los valores de 4.1.
6. `k` entre 0,85 y 2,07 en las 60. Todos los canales, finitos y no negativos.
7. Con `bt` = 0, el color normal. Con `bt` = 1, el de boost entero.
8. **La forma no cambia**: con las mismas muestras, `WingTrailRibbon.Build` da las mismas posiciones, anchos, intensidades y distancias que antes, y solo cambia el color. En giro fuerte, los centros son las posiciones de la punta, sin desplazar.
9. Etapa 2: cuerpo 0 en NIGHT y RAIN, y 0,6 en las otras tres. La opacidad nunca pasa de 1.

La prueba 9 de `WingTrailFxTests` (cian y naranja para todas) y la 5 (mezcla del 60 %) **se cambian por estas**. El resto sigue pasando.

### Manual (Quax y el usuario)

**Etapa 1**
1. Cada nave con una pintura de cada familia, de noche, junto a la maqueta.
2. Boost con una fría, una roja, una blanca y una cálida: el cambio se nota siempre y vuelve suave.
3. Curva fuerte y derrape: **lisa, igual que hoy**.
4. RACE: cada rival, con el color de su pintura. RESTART: otras pinturas y otros colores.
5. PAINT → otra pintura → START: sale con su color desde el primer momento.
6. F5 y F10: el color cambia bien.
7. Cabina, fantasma y holograma, como antes.
8. Con RAIN, las estelas blancas no se confunden con las líneas de la pista.

**Etapa 2**
9. HAZE, DAY y SUNSET con los dos suelos, con el cuerpo a 0 y a 0,6. Roja, amarilla, azul y blanca. Decide el usuario.
10. NIGHT y RAIN: al píxel, igual que en la etapa 1.
11. Ocho naves en la primera recta: sin frames lentos nuevos.

## 10. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** | Sección 2. Informe, sin commit | Allan |
| **1 · El color** | 3, 4, 6 y 7 | Kody → Texter → Quax |
| **2 · Cuerpo de día** | 5 | Kody → Texter → Quax |

## 11. Fuera de esta spec

- Elegir el color de la estela o enseñarlo en PAINT.
- Cambiar la forma, el largo o el brillo de la estela.
- Que la llama, las luces o las partículas sigan el color de la estela.
- Campeonato: cuando llegue, cada rival conserva pintura y, con ella, estela.

## 12. Al cerrar

- `docs/historial.md`: valores finales, lo que se aparta de la spec y las trampas.
- `docs/arquitectura.md`: `WingTrailPalette` ya no da siempre cian y naranja. En cómo añadir una nave o una pintura, su color de estela y su boost.
- `efectos-7-estelas` 7: una nota de que el color lo define esta spec.
- `CLAUDE.md`: versión y última spec.
