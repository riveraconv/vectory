# VECTORY — Spec: Kit de circuito · Base (Blender → Godot)

Versión 1.1 · 2026-12-07 · Estado: **aprobada**

Cambios de la 1.1 (revisión con el agente): catálogo en `designs/catalogo-circuito.html`; escala del anclaje Eje con semiancho de referencia del manifiesto; `Replaces` por lado; ficha `.tres` en la etapa 2; niebla volumétrica montada pero apagada hasta `escenografia`; aviso de luz ambiente y tonemap; postes fuera de la barrera; tira de calibración separada de las líneas viejas.

Primera spec del catálogo de circuito (`designs/catalogo-circuito.html`, orden de specs, punto 1). **No añade ninguna pieza visible al juego**: monta la cadena con la que se harán todas: cómo se construyen las piezas en Blender, cómo las coloca y dobla Godot por la pista, la biblioteca de materiales PBR comunes, el perfil de render y cómo se declaran en el `TrackDefinition` de cada circuito. Se comprueba con una **pieza de calibración** que solo sale en los circuitos de prueba.

El modelo es el túnel (`circuito-tunel`): script de Blender determinista → `.glb` + manifiesto → Godot lee los vértices y los dobla con el marco local de `pista-3d`. Lo que allí era propio del túnel aquí pasa a ser **común**.

Las piezas de verdad van después: **suelo + pianos + barrera** en la spec 2 y el resto, una spec por pieza.

Se aplican las **reglas fijas del catálogo** (lo viejo se quita, la física se queda, a medida de la física actual, calidad máxima, pieza reutilizable). Lo demás del documento maestro sigue valiendo: flujo por etapas, SOLID, pruebas y commits tras validación.

Rama: **`feature/track-kit-base`**, desde la última integrada. Versión: la siguiente **minor**, en el commit de la última etapa.

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. **Túnel**: si `circuito-tunel` ya está implementado y en qué estado (`TunnelData`, `TunnelBender`, `TunnelBuilder`, `.gdshader`, `art/blender/tunnel_panels.py`). Qué se puede generalizar tal cual.
2. **Blender**: versión, ruta y lanzador usados por cabinas y túnel.
3. **Marco local** de `pista-3d`: cómo se pide P, T, N y B en una `s`, su precisión entre muestras y cuánto cuesta pedirlo muchas veces (cientos de miles de vértices).
4. **`Track`**: cómo genera hoy cada visual de líneas (suelo, bordes, carriles, transversales, barreras, superficie opaca de `escenografia`, meta, checkpoints, parrilla, chevrons, cresta, semáforo), en qué métodos, y si es `[Tool]`.
5. **`TrackDefinition`**: campos actuales (incluido `Tunnels`) y cómo se guardan los `.tres`.
6. **`WorldEnvironment` de carrera**: glow, niebla ámbar, tonemap, exposición, y qué de SSR, SSAO, SSIL, niebla volumétrica y ReflectionProbes está activo. Método de render (Forward+).
7. **Reloj de carrera y pausa**: de dónde sale el `time` que se congela en pausa (el túnel ya lo usa).
8. **FPS de referencia** en `circuit_01` y en Circuit_Tunnel-Test (dentro y fuera del túnel), en cabina y en persecución, a la resolución habitual.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Tipos de pieza

Toda pieza del kit es de uno de estos tres tipos:

| Tipo | Qué es | Ejemplos | Cómo se coloca |
|---|---|---|---|
| **Continua** | Cubre la vuelta entera | Suelo, barrera | Módulo repetido y doblado de `s = 0` a `L`, cerrando la vuelta |
| **Por tramos** | Cubre uno o varios tramos (`inicio`, `fin`) | Pianos, túnel, puente, paneles de frenada | Módulo repetido y doblado en el tramo, con tapas opcionales de entrada y salida |
| **Puntual** | Un objeto rígido en una `s` | Meta, semáforo, checkpoints, señal de cresta, balizas, torres | Se coloca entero con el marco en esa `s`, **sin doblar** |

### 2.1 Reparto de módulos (continuas y por tramos)

Generaliza `circuito-tunel` 4.1. Con largo de módulo nominal `M` (del manifiesto) y largo a cubrir `Lt`:

- **`n = max(1, round(Lt / M))`**, **`Lm = Lt / n`**; la `z` de cada vértice se escala por `Lm / M`.
- Módulo `k` desde `s0 = inicio + k · Lm`.
- **Continua**: `inicio = 0`, `Lt = L` (largo de la vuelta). El último módulo acaba en `s = L ≡ 0`: la vuelta cierra sin hueco.
- **Por tramos**: tapa de entrada (si la hay) desde `s0 = inicio − largo de la tapa`; tapa de salida desde `s0 = fin`.

### 2.2 Anclaje lateral

Cómo se lee la `x` de la pieza:

| Anclaje | `x` en el mundo | Para |
|---|---|---|
| **Eje** | `x · escala`, con `escala = (medio ancho + margen) / (R + margen)` | Piezas de lado a lado (suelo, túnel) |
| **Borde** | `±(medio ancho) + x`, **sin escalar** | Piezas pegadas al borde (pianos, barrera, balizas) |

- `R` es el **semiancho de referencia** con el que se modeló la pieza y `margen` su margen; los dos van en el manifiesto (por defecto `R = 20`, `margen = 0`). El túnel, modelado a 12 m de semiancho de pista con la pared 2 m más allá, usa `R = 12` y `margen = 2`, así que su escala sigue siendo `(medio ancho + 2) / 14`, como hoy. Las normales se escalan con la inversa.
- Con la pista de 40 m y `R = 20` la escala es 1 y los dos anclajes dan lo mismo; el anclaje **Borde** garantiza que la barrera siga a 20,5 m del eje aunque un circuito futuro tenga otro ancho, y que no se separe de su colisión.
- **Lado**: `Derecho`, `Izquierdo` o `Ambos`. Las piezas se modelan **para el lado derecho** (+x). Para el izquierdo se refleja `x → −x` y se **invierte el orden de los triángulos** y la `x` de las normales, para que no salgan del revés.

### 2.3 Doblar

Igual que `circuito-tunel` 4.2, en una clase común:

**`mundo = P(s) + B(s) · x' + N(s) · y`**, con `s = s0 + z` y `x'` la `x` tras el anclaje.

- Las normales se giran con el mismo marco. Después de doblar se **calculan las tangentes** (hacen falta para los mapas de normales de los materiales PBR).
- **Puntuales**: se colocan con el transform del marco en su `s` (origen `P(s) + B·x + N·y`, base B, N, T), sin doblar vértices. Una pieza puntual se puede pedir **alineada a la pista** (sigue el peralte) o **vertical** (solo gira en planta; para torres y postes).

### 2.4 Mallas y trozos

- Las piezas continuas y por tramos se juntan **por material** en `ArrayMesh`, cortadas en **trozos de 100 m de `s`** (parámetro), cada uno con su caja, para que Godot descarte lo que no se ve. El túnel de 400 m pasa a ser 4 trozos por material.
- Las puntuales son instancias de escena (o `MultiMesh` si una pieza se repite mucho, p. ej. balizas).
- Todo se construye **al montar el circuito** (y en la vista previa del editor si `Track` es `[Tool]`). **Nada por frame**, salvo uniformes.
- **UV** (canal 0): la de la pieza, tal como sale de Blender (trim sheet o lo que use su material).
- **UV2**: la escribe el doblado: **`x = s`** (absoluta en la vuelta, en metros) y **`y = x'`** (lateral en metros, tras el anclaje). El túnel mantiene su `UV2 = (s − a, u)` como caso propio, para no cambiar su sombreado.

### 2.5 Sin física

Las piezas del kit **no llevan colisión**. Colisión, barreras, vueltas, sectores y salida siguen como están (regla 2 del catálogo). Si una pieza necesitara mover una colisión, su spec lo avisa antes.

## 3. Etapa 1 · Blender

### 3.1 Estructura

```
art/blender/kit/
  kit_lib.py            común: perfil, extrusión, biseles, normales, máscaras, exportación, manifiesto, capturas
  kit_probe.py          pieza de calibración (sección 6)
  <pieza>.py            una por pieza, en sus specs
  run_kit.ps1           lanza una pieza o todas
assets/track_kit/<pieza>/
  <pieza>.glb
  <pieza>.manifest.json
  <pieza>.tres          ficha de la pieza (sección 5.1; se crea en la etapa 2)
art/blender/out/kit/<pieza>/   .blend y capturas (no van a Git)
```

```
blender -b --factory-startup --python art/blender/kit/<pieza>.py -- --out <carpeta>
```

Como cabinas y túnel: sin ventana, todo en el script, `.blend` regenerado y **determinista** (misma entrada → mismo `.glb`, o al menos las mismas cifras del manifiesto).

Si `circuito-tunel` ya está hecho, `tunnel_panels.py` **se queda donde está** y no se toca; solo pasa a usar `kit_lib.py` cuando se repase el túnel.

### 3.2 Ejes

Los de `circuito-tunel` 3.3: **x** lateral (+x a la derecha de la marcha), **y** altura sobre la pista, **z** avance a lo largo de `s`, de 0 a `M` en un módulo. Raíz girada **+90° en X**. Para piezas con anclaje **Borde**, `x = 0` es el **borde de la pista** y +x hacia fuera.

### 3.3 Contrato de nombres

| Objeto | Tipo |
|---|---|
| `<Pieza>Module` | Continua o por tramos (obligatorio) |
| `<Pieza>CapIn`, `<Pieza>CapOut` | Tapas de un tramo (opcionales) |
| `<Pieza>` | Puntual |
| `L_<nombre>` (vacío) | **Punto de luz** (sección 4.4): posición, color de la paleta y energía como propiedades personalizadas |
| `FX_<nombre>` (vacío) | Punto de enganche de efectos (chispas, destellos…), para las specs de cada pieza |

- Materiales: **`M_<Pieza><Superficie>`** (p. ej. `M_BarrierPanel`, `M_BarrierStripe`). En Blender solo llevan nombre; Godot los sustituye según la ficha de la pieza (5.1).
- Si falta un objeto o material del contrato, el script **falla con un mensaje claro**.

### 3.4 Calidad (regla 4 del catálogo)

`kit_lib.py` da hechas estas herramientas, para que todas las piezas salgan igual de bien:

- **Biseles** en las aristas vivas (radio por pieza) con **weighted normals**: aristas que cogen luz sin facetas.
- **Máscaras por color de vértice** (canales fijos para todo el kit):

| Canal | Significado |
|---|---|
| **R** | Desgaste (pintura comida, metal visto) |
| **G** | Suciedad / humedad acumulada (juntas, bajos) |
| **B** | Máscara de luz incrustada (qué zona es emisiva) |
| **A** | Libre, para cada pieza |

- **Trim sheets**: si una pieza las usa, su script las **genera por código** (deterministas) y las hornea a PNG en `assets/track_kit/textures/`. Una trim sheet común del kit (paneles, juntas, tornillos, rejillas) se puede crear en la spec 2 si la necesitan suelo y barrera a la vez.
- **Luz incrustada en la geometría**: las franjas y juntas de luz son geometría propia con material emisivo, no pegatinas.

### 3.5 Manifiesto

Por pieza: versión de Blender, fecha, tipo (continua / tramos / puntual), anclaje, semiancho de referencia `R` y margen (2.2), largo de módulo `M` y de las tapas, triángulos y caja por objeto, materiales encontrados, puntos `L_*` y `FX_*` con sus datos.

### 3.6 Capturas

Por pieza, en su carpeta de `out/`: **persecución** (6 m detrás y 2,5 m arriba de una nave en el carril derecho), **cabina** (1,2 m de altura) y **pie de pista** (desde fuera de la barrera), como pide la regla 5 del catálogo. Con un material de colores provisional para distinguir superficies. El agente las mira antes de cerrar la etapa.

## 4. Etapa 3 · Materiales y render

### 4.1 Biblioteca de materiales

Shaders **con luz** (no `unshaded`, al contrario que el túnel), en `shaders/track_kit/`, con una parte común `kit_common.gdshaderinc`:

| Material | Para | Base |
|---|---|---|
| `KitPaint` | Paneles lacados (barrera, estructuras) | Dieléctrico, rugosidad media, desgaste (R) que deja ver `KitMetal` |
| `KitMetal` | Perfiles, tornillos, estructura | Metálico, rugosidad por desgaste |
| `KitComposite` | Suelo y placas | Dieléctrico oscuro; humedad (G) baja la rugosidad y oscurece |
| `KitRubber` | Grafito, gomas, juntas sordas | Rugosidad alta |
| `KitEmissive` | Luz incrustada | Color de `Palette` × intensidad (> 1 entra en el glow), con patrón animable |

Cada pieza **instancia** estos materiales con sus valores (color, rugosidad, intensidad…) en su ficha; no crea shaders nuevos salvo que su spec lo justifique.

Lo común de `kit_common.gdshaderinc`:

- Lectura de las máscaras de color de vértice (3.4).
- **Detalle procedural** de rugosidad y normal (ruido estable en `UV2`, sin texturas obligatorias), para que nada se vea plano de cerca.
- **Humedad**: un factor global (0–1) que baja la rugosidad y oscurece la base en las zonas G. Lo usa el suelo mojado de la spec 2.
- **Patrones de luz** sobre `s` (`UV2.x`): pulso que viaja, ola que sigue a una `s` dada, parpadeo. Las fórmulas exactas las pone la spec de cada pieza.

### 4.2 Uniformes globales

Para que todas las piezas compartan reloj y sepan dónde están las naves sin tocar sus materiales uno a uno:

| Uniforme global | Contenido |
|---|---|
| `vectory_time` | Reloj de carrera; **se congela en pausa** (el mismo que el túnel) |
| `vectory_wetness` | Humedad global (0–1) |
| `vectory_ships` | Textura de 8 × 1 (RGBA float): por nave, `s`, lateral, velocidad y si es el jugador |

- Los actualiza un nodo **`TrackKitUniforms`** cada frame, leyendo de la lógica de carrera. Sin reglas dentro.
- Con esto saldrán en sus specs la ola de luz de la barrera que sigue a la nave y la junta del piano que se enciende al pisarlo.
- **Si Godot no permite una textura como uniforme global en este proyecto, se avisa** antes de buscar otra vía.

### 4.3 Perfil de render

Un recurso **`TrackRenderProfile`** que `Track` aplica al `WorldEnvironment` de carrera, con cada opción activable por separado (Inspector ahora, SETTINGS más adelante):

| Opción | Valor inicial |
|---|---|
| SSR | Sí |
| SSAO | Sí |
| SSIL | Sí |
| Niebla volumétrica | **Montada pero apagada**: `escenografia` no está implementada y no hay niebla ámbar ni ciudad con las que igualarla. Se enciende y se ajusta con `escenografia` |
| Glow | El actual |
| ReflectionProbes | Una cada **250 m** de `s`, a 6 m de altura sobre el eje, caja de 60 × 30 × 260 m, actualización **una vez** al montar |

- Cuando llegue `escenografia`, su niebla ámbar **no cambia de aspecto** al hacerse volumétrica: se ajusta para que se vea como dice su spec.
- **Luz ambiente y tonemap**: hoy la carrera no tiene ninguna de las dos (solo fondo de color y glow). Los materiales con luz necesitan algo de luz ambiente y, probablemente, tonemap. Se comprueba al píxel cómo quedan las líneas actuales y **se avisa al usuario antes de dejarlo puesto**.
- Las líneas y elementos actuales que no sustituye ninguna pieza **deben verse igual** con el perfil activado. Si alguno cambia (más oscuro, más glow…), se avisa.

### 4.4 Luces reales

Regla 4 del catálogo: **unas pocas `OmniLight3D` que se recolocan cerca de la nave**.

- **`TrackLightPool`**: un grupo fijo de **6** luces (parámetro), sin sombras por defecto.
- Al montar el circuito se juntan todos los puntos `L_*` de las piezas colocadas, ordenados por `s`.
- Cada frame (o cada pocos, parámetro) se asignan las luces a los puntos **más cercanos por delante y por detrás del jugador**, con fundido de energía al entrar y salir para que no salten.
- Semáforo y meta pueden tener **luces propias fijas**, fuera del grupo; lo dirá su spec.

## 5. Datos en el circuito

### 5.1 Ficha de pieza

Un recurso **`TrackPieceDef`** (`assets/track_kit/<pieza>/<pieza>.tres`):

| Campo | Qué es |
|---|---|
| `Id` | Nombre único (p. ej. `barrier_panels`) |
| `Glb`, `Manifest` | Rutas |
| `Kind` | Continua / Tramos / Puntual |
| `Anchor` | Eje / Borde |
| `Materials` | Por cada `M_*` del `.glb`, el material del kit con sus valores (4.1) |
| `Replaces` | Qué visuales viejos de líneas sustituye (p. ej. `track_surface`). Los que tienen lado van por separado (`barrier_lines_right`, `barrier_lines_left`) y solo se quitan si la colocación cubre ese lado |

Un **`TrackKitRegistry`** carga las fichas de `assets/track_kit/` por `Id`. Si una ficha apunta a algo que no existe, aviso en consola y la pieza no se pone.

### 5.2 `TrackDefinition`

Gana estos campos, exportados en el Inspector:

| Campo | Contenido |
|---|---|
| **`Pieces`** | Lista de colocaciones: `PieceId`, `Side` (Derecho / Izquierdo / Ambos), y según el tipo, `Spans` (pares inicio–fin en m de `s`) o `At` (`s`, lateral, altura, alineada / vertical) |
| **`FloorStyle`** | `WetComposite`, `WipeoutHD` o **`Random`** (por defecto `Random`) |

- Lista vacía = **ningún cambio**: `circuit_01`, `test_oval`, `test_hills` y Circuit_Tunnel-Test siguen igual y **su firma no cambia** (las piezas no entran en la firma: son solo visuales).
- `Tunnels` se queda como está. Por dentro, el túnel se monta con la misma cadena (5.4).
- **Validación** al cargar (aviso en consola, sin colgar): `PieceId` desconocido; tramos con inicio ≥ fin, solapados o que cruzan la meta (se ignora ese tramo); tipo de colocación que no casa con el tipo de la pieza; una `s` fuera de la vuelta.

### 5.3 Suelo aleatorio por carrera

Decidido el 2026-12-07: el suelo **A · Composite mojado** y el **Wipeout HD** quedan bien los dos, así que no hay uno fijo.

- Con **`FloorStyle = Random`** se sortea **una vez al montar la carrera** (RACE y TIME TRIAL) y ese suelo se queda **en toda la pista hasta el final**. **No se mezcla por tramos.**
- Un circuito puede fijar `WetComposite` o `WipeoutHD` si se quiere que tenga siempre el mismo.
- **Solo es visual**: agarre, física, firma, récords y fantasmas no cambian.
- Pianos A y barrera B **son los mismos con los dos suelos**. Cada suelo trae su **preset de ambiente** (humedad global, intensidad de reflejos, ajuste de glow) para que el conjunto case con los dos. La comprobación de que casan es parte de la spec 2.
- Esta spec deja hecho el **mecanismo**: el campo, el sorteo (clase pura `FloorStyleResolver`, con semilla inyectable para las pruebas) y el preset de ambiente. Los dos suelos de verdad se hacen en la spec 2, a partir de la maqueta 1 del catálogo.

### 5.4 Quitar lo viejo

Regla 1 del catálogo, como mecanismo común:

- Al montar, `Track` junta los `Replaces` de todas las piezas colocadas (los de lado, solo en los lados que cubre cada colocación) y **no construye** esos visuales de líneas. Todo lo demás (colisión, lógica, eventos, efectos) sigue igual.
- En esta spec ninguna pieza real lo usa todavía; se prueba con la pieza de calibración (sección 6).

## 6. Pieza de calibración: `kit_probe`

Pieza sencilla para comprobar toda la cadena. **Solo en circuitos de prueba.**

- **`KitProbeModule`** (continua, anclaje **Borde**, módulo de 4 m): una tira fina pegada a la **cara interior de la barrera** (x = +0,5 desde el borde, de y = 0 a 1,48, la altura de la barrera B del catálogo), adelantada **2 cm hacia la pista** para que no se solape con las líneas viejas donde se quedan, con una marca emisiva cada **1 m** y una marca más larga en cada junta de módulo. Material `KitPaint` + `KitEmissive`.
- **`KitProbe`** (puntual): un poste de 3 m con un aro emisivo, con un `L_probe` arriba.
- Se coloca en **Circuit_Tunnel-Test**: tira continua en `Ambos` lados y un poste en la meta y otro en `s = 1.021` (mitad del túnel), los dos **fuera de la barrera**, a 22 m del eje por la derecha; la ficha lleva `Replaces = barrier_lines_right` (sin `barrier_lines_left`) para comprobar que se quitan las líneas viejas de la barrera de un lado y no del otro.

Si sale bien, la tira tiene que verse **pegada a la barrera real** (que sigue con su colisión) en recta, en curva y en los dos lados, sin huecos en la vuelta ni en la meta.

## 7. Arquitectura

- **`TrackKitLayout`** (puro): reparto de módulos (2.1), tramos, tapas, validación (5.2).
- **`TrackBender`** (puro, `System.Numerics`): generaliza `TunnelBender` con anclaje, lado y espejo (2.2–2.3). Si el túnel ya está hecho, **`TunnelBender` pasa a usar `TrackBender`** sin cambiar sus resultados: sus pruebas tienen que seguir pasando igual.
- **`TrackChunker`** (puro): corta en trozos de 100 m por material (2.4).
- **`FloorStyleResolver`** (puro): sorteo del suelo (5.3).
- **`KitManifestReader`** (puro), como el de cabinas y túnel.
- **`TrackKitRegistry`** (Godot): carga de fichas.
- **`TrackKitBuilder`** (Godot): carga `.glb`, saca superficies por material, llama a `TrackBender` y `TrackChunker`, monta `ArrayMesh` e instancias. Lo llama `Track`. **Sin reglas dentro.**
- **`TrackKitUniforms`**, **`TrackLightPool`**, **`TrackRenderProfile`** (Godot): sección 4.
- `shaders/track_kit/`: `kit_common.gdshaderinc` y los cinco materiales.

## 8. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| Largo de trozo | 100 m |
| Luces en el grupo | 6 |
| Reasignación de luces | cada 3 frames |
| Fundido de luces | 0,25 s |
| Separación de ReflectionProbes | 250 m |
| Opciones del perfil de render | Sección 4.3 |

## 9. Pruebas

### Unitarias

1. **Reparto**: continua de 2.142 m con módulo de 4 → 536 módulos de 3,9963 m, el último acaba en `L`. Tramo de 30 m con módulo de 8 → 4 de 7,5. Tapas en `inicio − largo` y en `fin`.
2. **Cierre de vuelta**: la fila `z = M` del último módulo y la `z = 0` del primero coinciden (< 1 mm).
3. **Anclaje**: con medio ancho 20, `(0,5, 0, 0)` en **Borde** derecho queda en `P + B · 20,5`; en izquierdo, en `P − B · 20,5`. Con medio ancho 25, Borde sigue a 0,5 m del borde y Eje escala.
4. **Espejo**: una pieza reflejada al lado izquierdo tiene las normales hacia dentro de la pista y los triángulos en el orden correcto.
5. **Sin huecos en curva**: radio 150 m, módulos seguidos coinciden (< 1 mm) en los dos lados.
6. **UV2**: `x = s` absoluta, `y = x'`.
7. **Trozos**: 2.142 m en trozos de 100 → 22 trozos; ningún triángulo queda fuera de su caja.
8. **Validación**: id desconocido, tramos mal, solapes, cruce de meta y tipo que no casa → aviso y se ignora.
9. **Suelo aleatorio**: con `Random` salen los dos estilos (1.000 sorteos, cada uno entre el 40 y el 60 %); con un estilo fijo siempre sale ese; el estilo no cambia durante una carrera.
10. **Firmas**: `circuit_01`, `test_oval`, `test_hills` y Circuit_Tunnel-Test no cambian.
11. **Túnel** (si está hecho): sus pruebas 3–6 de `circuito-tunel` pasan igual usando `TrackBender`.

### Comprobación del script de Blender

- `kit_probe.py` falla si falta un objeto o material del contrato.
- Dos ejecuciones seguidas dan el mismo `.glb` (o las mismas cifras del manifiesto).

### Manual (el usuario)

**Etapa 1 · Blender**

1. `run_kit.ps1 kit_probe` termina sin errores y deja `.glb`, manifiesto, `.blend` y capturas.
2. En el `.blend`: biseles y weighted normals visibles en el poste, colores de vértice en sus canales.

**Etapa 2 · Godot**

3. Circuit_Tunnel-Test: la tira de calibración pegada a la barrera en los dos lados, en recta, curva y dentro del túnel, sin huecos al pasar la meta.
4. Lado derecho sin las líneas viejas de la barrera; lado izquierdo con ellas. La colisión de la barrera, igual en los dos lados.
5. Los dos postes en su sitio, rectos.
6. `circuit_01`, TEST OVAL y TEST HILLS, igual que antes.

**Etapa 3 · Materiales y render**

7. La tira y el poste con luz real: reflejos (SSR), sombreado de contacto (SSAO) y el aro del poste iluminando alrededor cuando la nave pasa cerca (grupo de luces). Las luces no saltan al recolocarse.
8. Las marcas de la tira con un pulso que avanza por `s` y se congela en pausa.
9. Con el perfil activado (niebla volumétrica apagada), el fondo y el glow, **igual que antes**.
10. Todos los elementos de líneas que siguen ahí (suelo, meta, checkpoints…) se ven como antes.
11. Rendimiento: FPS antes y después en los mismos sitios que el inventario. Si con el perfil completo bajan de forma notable, se apunta qué opción cuesta más.

## 10. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Blender** | Sección 3 y `kit_probe` (6), sin la ficha `.tres` | Comprobación del script · Manual 1–2 · Commit `feat:` |
| **2 · Godot: colocar y doblar** | Secciones 2, 5, 6 y 7 (sin lo de la sección 4) | Pruebas 1–11 · Manual 3–6 · Commit `feat:` |
| **3 · Materiales y render** | Sección 4 y 8 | Manual 7–11 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 11. Documento maestro

En la regla «solo líneas y aristas luminosas, sin superficies sólidas texturizadas», donde dice **«salvo naves, cabinas y túneles»** pasa a decir **«salvo naves, cabinas y piezas del kit de circuito»**. Las piezas del kit son sólidas, con PBR y, si hace falta, trim sheets generadas por código, siempre en la paleta del juego.

## 12. Fuera de alcance

- Las piezas de verdad: suelo (los dos estilos), pianos y barrera van en la **spec 2**; el resto, una spec por pieza.
- Quitar los visuales viejos en los circuitos normales: lo hace cada spec de pieza.
- Pasar el túnel a material con luz y a `kit_lib.py` (catálogo: «se repasará»).
- El puente (falta el material).
- Eje dibujado con `Path3D` y vista previa completa en el editor: van con la spec del circuito definitivo.
- Ajustes de calidad en SETTINGS.
- Sonido de las piezas.
