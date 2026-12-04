# VECTORY — Spec: Túnel · Paneles (Blender → Godot) y Circuit_Tunnel-Test

Versión 1.0 · 2026-12-04 · Estado: **definido, listo para implementar**

Primer túnel del juego: un **tubo cerrado y opaco** hecho de **paneles**, con las juntas en azul tenue y una **franja ancha en el centro del techo que late**, con el latido avanzando por el túnel. Variante **C · Paneles** de la maqueta.

Se hace **como las cabinas**: un **script de Python para Blender** construye las piezas (módulo de tubo y bocas) y las exporta a `.glb`, y Godot las **coloca y dobla** a lo largo de la pista con el marco local, así que siguen curvas y peraltes sin huecos. Además se crea el circuito de pruebas **Circuit_Tunnel-Test**.

**Sustituye** a la sección 7 de `elementos-circuito` (la celosía octogonal con pulsos), que no se llegó a hacer y queda **descartada**. De esa sección solo se mantiene el formato de datos y la validación (sección 2).

## Maqueta de referencia

**`designs/circuito-tunel.html`** («VECTORY · Túnel 3D»), versión final.

- **Va a Blender**: `buildModule(2)` (variante C) con `shell`, `ring`, `rail` y la pieza `outer`, y `buildMouth`. El perfil (`PR`, `NR`, `UU`) y la clase `Piece`.
- **Va a Godot**: `bend` (doblar las piezas por el marco de la pista) y el sombreado del material (`GL`, `glow` en modo 2, `beatC` y el `fragmentShader` de `mat`).
- **No va a ningún sitio**: la pista, la planta del óvalo, la nave, la ciudad, las cámaras y las variantes A y B.

Es JavaScript puro, pensado para pasarlo **casi línea a línea**. **Si algo no cuadra entre la spec y la maqueta, manda la maqueta** y se avisa.

Rama: **`feature/tunnel-panels`**, desde la última integrada. Versión: la siguiente **minor**, en el commit de la última etapa.

---

## 1. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. **Blender**: versión y ruta (lo que ya se usó para las cabinas: `art/blender/run.ps1` o similar).
2. Qué hay hoy de **túneles** en el código: nada, o restos de `elementos-circuito` (datos, validación, geometría). Se apunta qué se reutiliza y qué se quita.
3. El **marco local** de `pista-3d`: cómo se pide la posición, T, N y B en una `s` cualquiera, y su precisión entre muestras.
4. Cómo genera hoy `Track` sus mallas, si es `[Tool]` y cuándo se regenera.
5. **Glow y niebla** del `WorldEnvironment` de la carrera, y si la niebla afecta a materiales `unshaded`.
6. Cómo están hechos `test_oval` y `test_hills` (formato, ancho, checkpoints, `IsTest`, catálogo), para hacer el circuito nuevo igual.
7. Carpetas de `art/blender/` y `assets/` usadas por las cabinas.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. Datos del túnel

Lo de `elementos-circuito` 7.1, sin cambios:

- `TrackDefinition` gana una lista opcional **`Tunnels`**, exportada en el Inspector: pares (**inicio**, **fin**) en metros de `s` desde la meta.
- Lista vacía = sin túneles. `circuit_01`, `test_oval` y `test_hills` **no llevan túneles** y su firma no cambia.
- Validación al cargar (aviso en consola, sin colgar): inicio ≥ fin, solapes o un túnel que cruza la meta → se ignora ese túnel. Un túnel de menos de **40 m** → aviso. Una cresta de despegue dentro de un túnel o a menos de **50 m** de su entrada → aviso.
- Son **solo geometría**: sin colisión propia, sin cambios en la física. Las barreras siguen siendo el límite lateral también dentro.

## 3. Etapa 1 · Las piezas en Blender

### 3.1 Cómo se usa Blender

Igual que las cabinas (`cabinas-3d-1-vector`, 3.1): sin ventana, todo en el script, `.blend` regenerado y script **determinista**.

```
blender -b --factory-startup --python art/blender/tunnel_panels.py -- --out <carpeta>
```

### 3.2 Archivos

| Archivo | Qué es | ¿Va a Git? |
|---|---|---|
| `art/blender/tunnel_panels.py` | Construye las piezas, exporta y guarda todo | Sí |
| `assets/…/tunnel_panels.glb` | Las tres piezas | Sí |
| `assets/…/tunnel_panels.manifest.json` | Nombres, recuentos y medidas (3.6) | Sí |
| `art/blender/out/tunnel_panels.blend` | Escena, para mirarla | No |
| `art/blender/out/previews/*.png` | Capturas | No |

### 3.3 Ejes y coordenadas locales

Las piezas **no se colocan con un transform**: Godot lee sus vértices y los dobla (sección 4.2). Por eso sus coordenadas tienen un significado fijo:

- **x**: lateral, metros, **+x a la derecha** de la marcha.
- **y**: altura sobre la pista, metros.
- **z**: avance a lo largo de `s`, metros, de **0 a 8** en el módulo.

En Blender se construye **con las coordenadas de la maqueta** dentro de un objeto raíz girado **+90° en X**, como las cabinas. Así `(x, y, z)` de la maqueta sale igual en Godot. Comprobación antes de exportar: en Godot, el techo del módulo en el centro queda en `y` = 11 y la pared derecha a ras de suelo en `x` = 14.

### 3.4 Perfil

Superelipse achatada, **`|x/W|³ + |y/H|³ = 1`**, con **W = 14 m** (pista de 24 m + 2 m por lado) y **H = 11 m**:

- **41 puntos**, con `a = π · i / 40` (i = 0…40): `x = W · signo(cos a) · |cos a|^(2/3)`, `y = H · (sin a)^(2/3)`. Del suelo derecho (i = 0) al suelo izquierdo (i = 40).
- **`u`**: longitud de arco acumulada / perímetro total, de 0 (suelo derecho) a 1 (suelo izquierdo). Perímetro ≈ **42,239 m**.
- **Normal hacia dentro** de cada punto: perpendicular a la tangente (de su anterior a su siguiente), la que apunta hacia `(0, 0,45 · H)`.

Todas las piezas guardan en su **UV**: `UV.x = u` (como en la maqueta: la de su punto del perfil, o la `u` fija del carril) y **`UV.y = y / 11`** (altura relativa, para el degradado del sombreado).

### 3.5 Piezas

**`TunnelModule`** (8 m, filas en z = 0, 2, 4, 6, 8):

| Superficie | Material | Cómo se hace (maqueta) |
|---|---|---|
| Tubo | `M_TunnelShell` | `shell`: los 41 puntos del perfil × las 5 filas |
| Repisas de suelo | `M_TunnelShell` | De x = 12 a 14 y de −14 a −12, a y = 0,01 (`u` 0 y 1) |
| Juntas en anillo | `M_TunnelSeam` | `ring` de z 0 a 0,1 y de 4 a 4,1, metidas 0,03 m |
| Juntas a lo largo | `M_TunnelSeam` | `rail` en `u` = 1/6, 2/6, 4/6 y 5/6, ancho 0,1, metidas 0,03 |
| Franja del techo | `M_TunnelStrip` | `rail` en `u` = 0,5, ancho **1,4 m**, metida 0,06 |
| Piel exterior | `M_TunnelOuter` | `ring` metido **−0,35** (hacia fuera), de 0 a 2, 2 a 4, 4 a 6 y 6 a 8 |

**`TunnelMouthIn`** y **`TunnelMouthOut`** (`buildMouth`, 1,6 m de fondo):

- **Marco** (`M_TunnelFrame`): cara frontal y trasera (anillo entre el perfil sacado **1,2 m** hacia fuera y metido **0,6 m** hacia dentro), y sus superficies interior y exterior.
- **Borde** (`M_TunnelEdge`): dos anillos en la cara frontal, entre 0,35 y 0,65 m hacia dentro y entre −1,1 y −0,8 m (hacia fuera), separados **0,02 m** de la cara.
- `In`: la cara frontal en **z = 0** (mira a quien llega). `Out`: en **z = 1,6** (mira a quien sale).

Caras por los dos lados, sombreado plano, sin texturas. Los materiales solo llevan **nombre**: Godot los sustituye por el sombreado de la sección 4.3. Se exportan **sin cámaras, luces ni animaciones**.

### 3.6 Contrato y manifiesto

- Godot busca por nombre: **`TunnelModule`**, **`TunnelMouthIn`**, **`TunnelMouthOut`** y, dentro, las superficies por material (`M_TunnelShell`, `M_TunnelSeam`, `M_TunnelStrip`, `M_TunnelOuter`, `M_TunnelFrame`, `M_TunnelEdge`). Si falta algo, el script **falla con un mensaje claro**.
- El manifiesto apunta: versión de Blender, fecha, W, H, perímetro, longitud del módulo (8) y de la boca (1,6), triángulos por pieza y caja de cada pieza.

### 3.7 Capturas

En `art/blender/out/previews/`: **dentro** (desde el centro del módulo a 1,5 m de altura, mirando a lo largo, FOV 70°), **boca** (desde 20 m fuera de `TunnelMouthIn`) y **tres cuartos** (el módulo desde fuera). Con un material de colores provisional para distinguir piezas. El agente las mira antes de cerrar la etapa.

## 4. Etapa 2 · El túnel en Godot

### 4.1 Reparto de módulos

Para un túnel de `a` a `b` (largo `Lt = b − a`):

- **`n = max(1, round(Lt / 8))`** módulos, de largo **`Lm = Lt / n`**. La `z` de cada vértice del módulo se escala por `Lm / 8`.
- Módulo `k` (0…n−1) desde `s0 = a + k · Lm`.
- **`TunnelMouthIn`** desde `s0 = a − 1,6`; **`TunnelMouthOut`** desde `s0 = b`.
- Si el medio ancho de la pista no es 12 m, la `x` se escala por `(medio ancho + 2) / 14`.

### 4.2 Doblar

Por cada vértice `(x, y, z)` de una pieza colocada en `s0`, con `s = s0 + z` y el **marco local** de la pista en `s` (posición `P`, derecha `B`, normal `N`):

**`mundo = P(s) + B(s) · x + N(s) · y`**

Así el túnel sigue curvas, pendientes y peraltes, y los módulos seguidos comparten borde sin huecos. Las normales se giran con el mismo marco.

- Cada túnel es **una malla por material** (`ArrayMesh`), juntando todos sus módulos y bocas.
- En **`UV2`** se guarda **`(s − a, u)`**: la distancia desde la entrada y la `u` del perfil. La `UV` original (u, y/11) se conserva.
- Se construye al montar el circuito (y en la vista previa del editor si `Track` es `[Tool]`). **Nada por frame**, salvo el tiempo del sombreado.

### 4.3 Sombreado

Un `ShaderMaterial` **spatial, `unshaded`, sin culling**, con estos uniformes: `time` (avanza con la carrera y **se congela en pausa**), `kind` (qué pieza), `perimeter` (42,239) y `module_len` (`Lm`). Sin luces: lo pone todo el sombreado, como la maqueta. Los colores de la maqueta; si `Palette` tiene equivalentes muy cercanos, se usan los de `Palette` y se avisa:

`CY = (0,21, 0,9, 1)`, `BL = (0,14, 0,36, 1)`, `OR = (1, 0,55, 0,15)`, `WH = (0,85, 1, 1)`.

Con `s = UV2.x`, `u = UV2.y`, `h = clamp(UV.y, 0, 1)` y `e(x) = exp(−x²)`:

- **Latido**: `f = fract((time − s / 250) · 1,1)`; **`beat = e(f / 0,05) + 0,6 · e((f − 0,2) / 0,05) + e((f − 1) / 0,05)`**. El latido avanza por el túnel a 250 m/s.
- **Brillo del tubo**: `du = |u − 0,5| · perimeter`; **`g = (0,4 + 1,6 · beat) · exp(−du² / 3) · 0,13`**.

| `kind` | Pieza | Color |
|---|---|---|
| Tubo | `M_TunnelShell` | `(0,03, 0,045, 0,08) · (0,55 + 0,45·h) + CY · g` |
| Marco de boca | `M_TunnelFrame` | `(0,06, 0,085, 0,14) · (0,55 + 0,45·h) + CY · g` |
| Juntas | `M_TunnelSeam` | `BL · 0,75` |
| Franja del techo | `M_TunnelStrip` | `mix(CY, WH, clamp(beat, 0, 1)) · (0,4 + 1,6 · beat)` |
| Borde de boca | `M_TunnelEdge` | `OR · (1,5 + 0,2 · sin(3 · time))` |
| Piel exterior | `M_TunnelOuter` | `(0,022, 0,032, 0,055) · (0,6 + 0,4·h) + BL · 0,55 · e(d / 0,12)`, con `d = |mod(s + Lm/2, Lm) − Lm/2|` (una línea en cada junta de módulo) |

- Los valores mayores que 1 son a propósito: entran en el **glow** del `WorldEnvironment`, como el bloom de la maqueta.
- La **niebla** la pone Godot (la maqueta la hace a mano y no se copia). Si la niebla no afecta a `unshaded`, se avisa.

### 4.4 Documento maestro

En la regla «solo líneas y aristas luminosas, sin superficies sólidas texturizadas», donde dice **«salvo naves y cabinas»**, pasa a decir **«salvo naves, cabinas y túneles»**. El túnel es sólido pero **sin texturas**: todo es color y luz del sombreado, en la paleta del juego.

## 5. Circuit_Tunnel-Test

Un circuito de pruebas, plano, con **un túnel largo en la recta opuesta a la meta**, según el dibujo del usuario.

- Nuevo `TrackDefinition` en **`res://circuits/circuit_tunnel_test.tres`**, con `Id = "circuit_tunnel_test"`, **`DisplayName = "Circuit_Tunnel-Test"`** e `IsTest = true`. En el catálogo, **detrás de `test_hills`**, oculto por `IncludeTestCircuits` como los otros.
- Óvalo **plano**, en **sentido horario**: rectas de **600 m** y curvas de 180° de radio **150 m** (≈ **2.142 m**). **Meta** en la mitad de la recta 1, con su parrilla de 8. **3 checkpoints**, como en `test_oval`. Ancho, barreras y suelo, los de siempre.

| Tramo | `s` |
|---|---|
| Recta 1, segunda mitad | 0–300 m |
| Curva 1 | 300–771 m |
| Recta 2 | 771–1.371 m |
| Curva 2 | 1.371–1.842 m |
| Recta 1, primera mitad | 1.842–2.142 m |

- **Túnel**: **de 821 a 1.221** (400 m, 50 módulos de 8 m): empieza 50 m después de salir de la curva 1 y acaba 150 m antes de la curva 2.

## 6. Arquitectura

- **`TunnelData`** (puro): validación (sección 2) y reparto de módulos y bocas (4.1).
- **`TunnelBender`** (puro, `System.Numerics`): recibe los vértices de una pieza, su `s0`, `Lm`, la escala lateral y un muestreador del marco local, y devuelve posiciones, normales, UV y UV2. Sin nodos de Godot, para probarlo.
- **`TunnelBuilder`** (Godot): carga el `.glb`, saca las superficies por material, llama a `TunnelBender` y monta las `ArrayMesh` con el material. Lo llama `Track`. **Sin reglas dentro.**
- **`tunnel_panels.gdshader`**: el sombreado de 4.3, con `kind` por material.
- **Lector del manifiesto** (puro), como el de las cabinas.

## 7. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| Velocidad del latido (m/s) | 250 |
| Frecuencia del latido | 1,1 |
| Brillo del tubo (factor de `g`) | 0,13 |
| Brillo de la franja (máximo) | 2,0 (0,4 + 1,6) |

Los colores y las demás constantes van **con nombre** en el sombreado.

## 8. Pruebas

### Unitarias

1. **Manifiesto**: están las tres piezas y los seis materiales; W 14, H 11, perímetro 42,239 (± 0,01).
2. **Validación**: inicio > fin, solapes y cruce de meta se ignoran con aviso; menos de 40 m, aviso; cresta dentro o a menos de 50 m de la entrada, aviso.
3. **Reparto**: 400 m → 50 módulos de 8 m; 403 m → 50 de 8,06 m; 30 m → 4 de 7,5 m. Bocas en `a − 1,6` y en `b`.
4. **Doblar en recta**: el vértice `(14, 0, 0)` del módulo 0 queda en `P(a) + B(a) · 14`; `(0, 11, 8)` en `P(a + 8) + N · 11`.
5. **Sin huecos**: en una curva de radio 150 m, la fila `z = 8` del módulo `k` y la fila `z = 0` del `k + 1` coinciden (< 1 mm).
6. **UV2**: `s` de 0 en la entrada a `Lt` en la salida; `u` igual que en la pieza.
7. **Latido**: `beat` con `f` = 0 vale ≈ 1, con `f` = 0,2 ≈ 0,6, con `f` = 0,5 ≈ 0 y con `f` = 0,99 ≈ 0,96.
8. **Circuito**: Circuit_Tunnel-Test mide ≈ 2.142 m (± 5), sentido horario, 2 curvas; su túnel pasa la validación sin avisos.
9. **Firmas**: `circuit_01`, `test_oval` y `test_hills` no cambian.

### Comprobación del script de Blender

- Falla si falta una pieza o un material del contrato.
- Dos ejecuciones seguidas dan el mismo `.glb` (o, si cambia la fecha interna, las mismas cifras del manifiesto).

### Manual (el usuario)

**Etapa 1 · Blender**

1. El script termina sin errores y deja `.glb`, manifiesto, `.blend` y capturas.
2. Las capturas al lado de la maqueta: el mismo tubo achatado, las juntas, la franja del techo, la piel exterior y las bocas.
3. Abrir el `.blend`: sin piezas sueltas ni agujeros.

**Etapa 2 · Godot**

4. SELECT CIRCUIT: **Circuit_Tunnel-Test** con la etiqueta `TEST`, después de TEST HILLS (≈ 2.1 KM, 2 curvas).
5. RACE y TIME TRIAL completos en el circuito.
6. El túnel en persecución y en cabina, a 300 km/h y con boost: **como en la maqueta**. Juntas azules, franja que late y el latido avanzando, bocas con el borde naranja.
7. Desde la cámara exterior o el editor: el tubo oscuro con una línea en cada junta.
8. **Curva** (opcional, temporal): poner el fin del túnel en 1.450 para que entre en la curva 2, comprobar que no hay huecos ni pliegues, y volver a dejarlo en 1.221.
9. Pausa: el latido se congela.
10. Rendimiento: los FPS en el túnel no bajan de forma notable (apuntar antes y después).
11. `circuit_01`, TEST OVAL y TEST HILLS, igual que antes.

## 9. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 1 | Informe corto. Sin commit |
| **1 · Blender** | Sección 3 | Comprobación del script · Manual 1–3 · Commit `feat:` |
| **2 · Godot** | Secciones 2, 4, 5, 6 y 7 | Pruebas 1–9 · Manual 4–11 · Commit `feat:` con la subida de versión |

No se empieza una etapa sin validar la anterior. En la etapa 1, el usuario valida mirando las capturas. Al cerrar cada una, su apartado corto en `docs/historial.md`.

## 10. Fuera de alcance

- Las variantes A (franjas que corren) y B (carriles de luz) de la maqueta.
- La sección 7 de `elementos-circuito` (celosía octogonal con pulsos): descartada.
- Colisión con el techo o las paredes del túnel.
- Luz del túnel sobre las naves o dentro de la cabina.
- Sonido dentro del túnel: es la spec **`sonido-9-tuneles`**, que va **después** de esta.
- Túneles en `circuit_01`, `test_oval` o `test_hills`.
- La miniatura del selector no muestra túneles.
