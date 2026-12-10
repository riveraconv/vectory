# VECTORY — Spec: Túnel 2.0 · Wipeout blanco (kit de circuito)

Versión 2.0 · 2026-12-10 · Estado: **definido, listo para implementar**

Pieza **por tramos** del kit de circuito (`circuito-kit-base`, 2) que **sustituye al túnel de paneles** de `circuito-tunel` (1.x). El túnel pasa de tubo `unshaded` a **material con luz**, con paneles en relieve, canales de luz, luces reales, reflejos y bocas nuevas. Decidido sobre la maqueta del túnel 2.0:

| | Elegido |
|---|---|
| **Túnel** | **B · Wipeout blanco**: sección facetada, paneles blancos lacados con barniz y juntas negras, líneas de luz cian en las aristas con cometas que corren hacia delante, línea del techo que late, marco negro cada 24 m, boca blanca con filo cian y rótulo, balizas sobre la barrera que corren hacia la boca |
| **Sonido** | El de `sonido-9` (B · Catedral), sin cambios salvo el **alto del techo** (sección 7) |

Las variantes **A · Cuadernas** y **E · Galería** se quedan **guardadas en la maqueta** para más adelante. C y D, descartadas. **No se implementan.**

**Se queda** de `circuito-tunel`: la lista `Tunnels` del `TrackDefinition`, su validación (sección 2 de aquella spec) y Circuit_Tunnel-Test. **Se va**: su geometría, su `.glb`, su shader `unshaded` y su latido de franja (sección 8, limpieza).

## Referencias y orden de mando

1. **Esta spec.**
2. **Ficha «Pieza en 3D»**: `designs/pieza-tunel-wipeout.html` (medidas, sección acotada, materiales, animaciones, contrato y JSON).
3. **Maqueta**: `designs/circuito-tunel-2.html`, **variante B** (botón 2). Funciones de referencia: `mkProfile`, `panel`, `panelize`, `railBox`, `ringBand`, `buildPortal`, `apprPiece`, `bendInto`, `glowT`, `placeLights` y `VARS[1]`. La nave, la ciudad, el óvalo de la maqueta y su espejo del suelo **no** son parte de la spec.

Si algo no cuadra entre ellas, **se avisa antes de seguir** y, mientras tanto, vale lo de más arriba.

> **Colores de luz: los del juego.** Los tonos de luz de la maqueta y la ficha (cian de las líneas, de la boca y de las balizas; color de las luces reales) están ajustados a ojo y **probablemente no son los del juego**. En Godot salen de `Palette` y se igualan a lo que ya hay en pista: **la luz de borde del suelo A**, la franja y la fila de luces de la barrera B. Si hace falta un color que `Palette` no tiene, **se avisa antes de añadirlo**. Los colores de superficie (blanco lacado, negro de canales…) sí son los de la ficha.

Se aplican las **reglas fijas del catálogo** (lo viejo se quita, la física se queda, a medida de la física actual, calidad máxima, pieza reutilizable) y todo lo de `CLAUDE.md` (sin basura por frame, nada de cambiar de shader en plena carrera, firmas intocables, archivos del usuario).

Rama: **`feature/circuit-tunnel-wipeout`**, desde la última integrada (0.42.0, con `circuito-cresta`). Versión: la siguiente **minor**, en el commit de la última etapa.

---

## 0. Reparto por subagentes

El agente principal reparte, valida con el usuario y apunta en `CLAUDE.md` y `docs/historial.md`. Los subagentes no editan specs, maquetas ni `CLAUDE.md`, y **nadie hace commits**.

| Etapa | Quién | Entrega | Después |
|---|---|---|---|
| **0 · Inventario** | **Allan** (solo lee) | Informe corto, sección 1 | El principal lo revisa con el usuario. Sin commit |
| **1 · Blender** | **Tresde** | `tunnel_wipeout.py`, `.glb`, manifiesto, texturas y capturas (sección 3) | El usuario valida las capturas. Commit `feat:` |
| **2 · Montaje** | **Kody** → **Texter** → **Quax** | Ficha, colocación automática, balizas, rótulo, sondas, lo viejo sin construir (sección 4) | Pruebas 1–9 · Manual 4–8 · Commit `feat:` |
| **3 · Materiales y luz** | **Kody** → **Texter** → **Quax** | Materiales, patrones de luz, luces reales, ambiente (sección 5) | Pruebas 10–14 · Manual 9–16 · Commit `feat:` |
| **4 · Sonido y limpieza** | **Kody** → **Texter** → **Quax** | Alto del techo en `sonido-9`, quitar el túnel viejo (secciones 7 y 8) | Pruebas 15–17 · Manual 17–20 · Commit `feat:` con la subida de versión |

- **Tresde** trabaja con el Blender MCP, pero el resultado tiene que ser **un script determinista** del kit (`art/blender/kit/tunnel_wipeout.py` sobre `kit_lib.py`), como todas las piezas: lo construye y lo prueba por pasos en el Blender abierto y, al final, lo lanza con `run_kit.ps1 tunnel_wipeout` para la exportación buena y la comprobación de determinismo.
- **Kody** no toca Blender. Si en la etapa 2 o 3 hace falta cambiar la pieza, devuelve qué y lo hace Tresde.
- **Texter** pasa `dotnet build` y `dotnet test`, añade las pruebas de la sección 10 que falten y revisa contra esta spec.
- **Quax** arranca Circuit_Tunnel-Test en segundo plano, mira el log (errores, avisos, recursos que no cargan) y, en la etapa 3, saca las capturas y los tiempos con las sondas de `docs/arquitectura.md`.
- No se empieza una etapa sin validar la anterior.

---

## 1. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada:

1. **Túnel de paneles hoy**: `TunnelBuilder`, `TunnelBender` (sobre `TrackBender`), `tunnel_panels.gdshader`, `TunnelBeat`, `assets/tunnels/`, `art/blender/tunnel_panels.py`, `Palette.TunnelShell`, `TunnelFrame`, `TunnelEdge` y lo demás de `Palette` que sea del túnel. Quién llama a cada cosa y desde dónde (`Track`, `TrackElements`). Dónde viven los datos `Tunnels` y su validación (se quedan).
2. **Colocación por tramos del kit**: cómo coloca hoy `TrackKitBuilder` una pieza de tipo Tramos con tapas, y si `KitAutoPlace` se puede ampliar con una fuente **`Tunnels`** (tramos = la lista `Tunnels`), como se hizo con meta, checkpoints, puestos y crestas.
3. **`TrackLightPool` y `BarrierLightLayout`**: cómo se eligen hoy los 8 puntos (solo la fila de la barrera, por lado), el fundido, la capa `RealLitLayer` y cómo pinta la fila de la barrera las luces que no son reales (`1 − w`). Qué haría falta para que, dentro de un túnel, el grupo pase a las luces del túnel (sección 5.3).
4. **`TrackRenderProfile`**: dónde caen las ReflectionProbes de 250 m en Circuit_Tunnel-Test (¿alguna dentro del túnel?), su caja y su modo.
5. **`kit_emissive`**: qué patrones tiene (pulso, ola, parpadeo, 6, 7…) y cuáles sirven para las cometas, el latido, la seguidilla y la respiración de la sección 5.2.
6. **`Palette`**: el cian de la luz de borde del suelo A, el azul de la franja y el de la fila de luces de la barrera B, con su nombre. Son los colores contra los que se igualan los del túnel.
7. **`sonido-9`**: dónde está el alto del techo (`H` = 11 en `TunnelFx` o en `Main`), si se puede leer de la pieza y qué valores tienen hoy los graves y el eco (historial: +12 dB y 2×).
8. **Luz ambiente en carrera** (`ShipHull3D.SetUpWorldReflections`): qué valores pone y si se pueden cambiar con la carrera en marcha sin cambiar de shader (sección 5.4).
9. **Lo que mira el túnel desde fuera**: si el radar, el minimapa, los rivales, la visión túnel (`efectos-9`) u otros sistemas leen la geometría del túnel o solo la lista `Tunnels`.
10. **Tiempos de referencia** en Circuit_Tunnel-Test, dentro y fuera del túnel, en cabina y en persecución, sin vsync: media, p99, peor frame y frames de más de 16,7 ms.

**Si algo es dudoso, se pregunta antes de seguir.**

## 2. La pieza `tunnel_wipeout`

### 2.1 Objetos

| Objeto | Tipo | Anclaje | Largo | Qué es |
|---|---|---|---|---|
| `TunnelWipeoutModule` | Tramos (módulo) | Eje (`R` 20, margen 2) | **`M` = 24 m** | Tres tramos de 8 m de paneles, con su **marco** en z = 0 y **una placa de sector** |
| `TunnelWipeoutCapIn` | Tapa de entrada | Eje | 3,5 m | Boca de entrada con el rótulo |
| `TunnelWipeoutCapOut` | Tapa de salida | Eje | 3,5 m | Boca de salida, sin rótulo |
| `TunnelWipeoutBeacon` | Puntual | **Borde** | — | Baliza de aproximación sobre el labio de la barrera |
| `L_TunnelLight_*` | Punto de luz | — | — | 6 por módulo (sección 3.5, paso 8) |

- **Módulo de 24 m** (no de 8 como en la ficha): así el marco cada 24 m va dentro del módulo y las tapas de registro no se repiten cada 8 m. La **placa de sector** va una vez por módulo (cada ~24 m, no cada 32 como dice la ficha). Manda esto.
- Reparto como el kit (`circuito-kit-base` 2.1): `n = max(1, round(Lt / 24))`, `Lm = Lt / n`. Con el túnel de Circuit_Tunnel-Test (400 m): **17 módulos de 23,53 m**.
- **Escala lateral**: con `R` = 20 y margen 2 la escala es 1 en la pista de 40 m. Si un circuito tiene otro ancho, el túnel escala como dice el kit.
- **Sin colisión.** La barrera sigue siendo el límite también dentro (kit 2.5).

### 2.2 Sección

Facetada. Mitad derecha, en (x, y), del suelo al centro del techo; la izquierda es su espejo:

`(22; 0) → (22; 4,5) → (18,5; 12,5) → (8; 14,8) → (0; 14,8)`

| Cara | De → a | Largo | Paneles por fila (n = round(útil / 3)) |
|---|---|---|---|
| Pared | (22; 0) → (22; 4,5) | 4,500 | 1 × 4,28 m (útil 4,28: sin margen abajo, 0,22 arriba) |
| Inclinada | (22; 4,5) → (18,5; 12,5) | 8,732 | 3 × 2,764 m (útil 8,292) |
| Techo | (18,5; 12,5) → (8; 14,8) | 10,749 | 3 × 3,436 m (útil 10,309) |
| Centro | (8; 14,8) → (0; 14,8) | 8,000 | 3 × 2,520 m (útil 7,56) |

- Perímetro del perfil: **63,962 m**. Ancho interior 44 m a ras de suelo, alto **14,8 m** en el centro.
- `a` = metros recorridos por el perfil desde el suelo derecho (0) hasta el izquierdo (63,962). Las **aristas** (cambios de cara) están en a = 4,5; 13,232; 23,981; **31,981 (centro)**; 39,981; 50,730; 59,462.
- **Normal hacia dentro**: perpendicular a la cara, la que mira hacia (0; 0,45 · 14,8). En las aristas, la media de las dos caras.
- **Margen en las aristas**: los paneles dejan **0,22 m** libres a cada lado de cada arista (incluido el centro del techo) para el canal de luz. No hay margen en el suelo.

## 3. Etapa 1 · Blender (Tresde)

### 3.1 Archivos

| Archivo | Qué es | ¿Git? |
|---|---|---|
| `art/blender/kit/tunnel_wipeout.py` | Construye las piezas sobre `kit_lib.py`, genera las texturas, exporta y comprueba | Sí |
| `assets/track_kit/tunnel_wipeout/tunnel_wipeout.glb` | Módulo, tapas y baliza | Sí |
| `assets/track_kit/tunnel_wipeout/tunnel_wipeout.manifest.json` | Manifiesto del kit (3.6) | Sí |
| `assets/track_kit/textures/tunnel_panel_trim_{color,normal,rough}.png` | Trim sheet de paneles (3.4), generada por código | Sí |
| `art/blender/out/kit/tunnel_wipeout/` | `.blend` y capturas | No |

```
run_kit.ps1 tunnel_wipeout
```

- Como todas las piezas del kit: sin ventana en la exportación buena, todo en el script, **determinista** (mismo `.glb`, o las mismas cifras del manifiesto, en dos ejecuciones).
- Durante el trabajo, Tresde puede construir y mirar por pasos en el Blender abierto por MCP, pero **lo que vale es el script**.
- Ejes del kit (`circuito-kit-base` 3.2) y las **trampas del historial** («Kit de circuito base: etapas 0 y 1»): ejes zurdos, capturas reflejadas, UV del bisel recalculadas desde la posición, la raíz no puede llamarse como una pieza puntual.

### 3.2 Materiales (solo nombre en Blender)

| Material | Superficie |
|---|---|
| `M_TunnelPanel` | Cara, bisel y cantos de los paneles |
| `M_TunnelPanelSector` | La placa de sector |
| `M_TunnelGap` | Forro de detrás de las juntas y repisa |
| `M_TunnelChannel` | Canales de luz y marco (negro) |
| `M_TunnelLine` | Líneas de luz de las 6 aristas |
| `M_TunnelLineCenter` | Línea del centro del techo y línea del marco |
| `M_TunnelOuter` | Piel exterior |
| `M_TunnelMouth` | Collar de las bocas y caja del rótulo |
| `M_TunnelMouthEdge` | Filo de luz de las bocas |
| `M_TunnelSign` | Cara del rótulo |
| `M_TunnelBeacon` | Baliza |

### 3.3 Máscaras de color de vértice (canales del kit)

- **R** (desgaste): 1 en los **biseles** de los paneles, 0 en la cara.
- **G** (suciedad): en la **pared**, de 1 a ras de suelo a 0 a 0,6 m de alto; 0 en el resto. En los cantos de las juntas, 0,5.
- **B** (luz): 1 en todas las superficies emisivas (`M_TunnelLine*`, `M_TunnelMouthEdge`, `M_TunnelBeacon`, `M_TunnelSign`); 0 en el resto.
- **A** (de la pieza): **tono del panel**, entre 0,92 y 1, uno por panel (semilla fija). En lo que no es panel, 1.

### 3.4 Trim sheet de paneles

Generada por código, determinista, **1024 × 1024**, en 2 × 2 celdas (como `atlasTex` de la maqueta, a doble resolución):

| Celda | Uso | Contenido |
|---|---|---|
| 0 (abajo izquierda) | Panel liso | Grano fino y suciedad suave hacia los bordes |
| 1 (abajo derecha) | **No se usa en B** (rejilla) | Se genera igual para que la hoja sirva a A más adelante |
| 2 (arriba izquierda) | Tapa de registro | Ranura rectangular al 16 % del borde y 4 tornillos en las esquinas |
| 3 (arriba derecha) | Placa de sector | `T1 ›››` pintado en naranja, a lo largo de z (se lee en el sentido de la marcha en la pared derecha) |

- Salen **color**, **normal** y **rugosidad** (`tunnel_panel_trim_*.png`). La UV de cada panel va a su celda con un margen del 2 %.
- El texto de la celda 3 es **fijo** («T1 ›››»): es decoración, no dice el número del túnel (lo dice el rótulo de la boca).

### 3.5 Pasos del módulo (en este orden)

Coordenadas del módulo: x lateral, y altura, z de 0 a 24.

1. **Forro** (`M_TunnelGap`): el perfil entero a distancia 0, con filas cada 8/3 m en z y columnas en los puntos del perfil (cada ≤ 0,35 m en las caras, siempre con un punto en cada arista).
2. **Repisa** (`M_TunnelGap`): de x = 21,05 a 22 (y de −22 a −21,05), a y = 0, de la trasera de la barrera a la pared.
3. **Paneles** (`M_TunnelPanel`), por cara y por lado según la tabla de 2.2, en **9 filas** de 2,667 m a lo largo de z. Cada panel:
   - junta de **4,5 cm** (2,25 cm por cada lado del hueco);
   - cara a **6 cm** del forro, con **bisel de 2,5 cm** hasta 3,5 cm del forro, y canto recto hasta el forro;
   - la cara sigue la sección (en la pared es plana; en las caras planas también);
   - **weighted normals** en el bisel (`kit_lib`);
   - **tapas de registro**: el **8 %** de los paneles (semilla fija 23), con la celda 2; los demás, celda 0.
4. **Placa de sector** (`M_TunnelPanelSector`): el panel de la **pared derecha**, fila 5 (z de 10,667 a 13,333), con la celda 3 en lugar de un panel normal. Una por módulo.
5. **Canales de luz**, en las **7 aristas** (6 laterales y el centro del techo), a lo largo de todo el módulo:
   - canal (`M_TunnelChannel`): caja de **44 cm** de ancho (por el perfil) y **7 cm** de relieve sobre el forro, con caras de los lados;
   - línea (`M_TunnelLine`, el centro `M_TunnelLineCenter`): cara de **16 cm** (8 cm la del centro) a **9 cm** del forro, 2 cm por encima del canal.
6. **Marco** (en z de 0 a 0,6): anillo `M_TunnelChannel` de **16 cm** de relieve por todo el perfil, con caras delante y detrás; sobre él, línea `M_TunnelLineCenter` de **12 cm** (z de 0,24 a 0,36) a 17 cm del forro, de a = 1,5 a a = 62,462 (no baja hasta el suelo).
7. **Piel exterior** (`M_TunnelOuter`): el perfil a **0,6 m hacia fuera**, lisa, con la normal hacia fuera. Sin tapas en los extremos (el módulo es continuo).
8. **Puntos de luz** `L_TunnelLight_R0..2` y `L_TunnelLight_L0..2`: en la arista alta de cada lado (18,5; 12,5) metidos **0,4 m** hacia dentro por la normal de la arista, es decir en **(±18,246; 12,191)**, a **z = 4, 12 y 20** (mitad de cada tramo de 8 m). Propiedades: `palette = TunnelLight`, energía y alcance de partida en la sección 5.3.

### 3.6 Bocas

**`TunnelWipeoutCapIn`** (z de 0 a 3,5; la boca mira hacia **−z**, a quien llega):

- **Collar** (`M_TunnelMouth`): superficie interior (el perfil a 0), cara frontal en z = 0 del perfil a 0 hasta el perfil a **1,4 m hacia fuera**, superficie exterior a 1,4 m hacia fuera de z = 0 a 3,5, y cara trasera en z = 3,5 de 1,4 a 0,6 m hacia fuera (cierra con la piel del módulo).
- **Filo** (`M_TunnelMouthEdge`): banda en la cara frontal del **6 al 13 %** del collar (de 8,4 a 18,2 cm desde el borde interior), **3 cm por delante** de la cara.
- **Rótulo**: caja `M_TunnelMouth` de x −8,6 a 8,6, y de **16,3 a 19,6**, z de 0,25 a 1,1, sobre el collar; cara `M_TunnelSign` de 16,8 × 3,1 m en **z = 0,24**, con UV de 0 a 1 (la textura la pone Godot, sección 4.4).

**`TunnelWipeoutCapOut`**: igual sin rótulo, con la boca mirando a **+z** (cara frontal en z = 3,5).

- Biseles de 1 cm con weighted normals en las aristas vivas del collar y de la caja.

### 3.7 Baliza

**`TunnelWipeoutBeacon`** (anclaje Borde, lado derecho; el izquierdo lo refleja el kit): caja de x **0,62 a 0,98** desde el borde (20,62 a 20,98 del eje), y de **2,97 a 3,14** (sobre el labio de la barrera, 2,96), z de −0,6 a 0,6, toda `M_TunnelBeacon`, con bisel de 1 cm.

### 3.8 Contrato, manifiesto y límites

- El script **falla con un mensaje claro** si falta un objeto, un material o un `L_TunnelLight_*`.
- Manifiesto del kit (`circuito-kit-base` 3.5), con: tipo Tramos, anclaje Eje, `R` 20, margen 2, `M` 24, tapas de 3,5 m, la sección (los 5 puntos, perímetro y aristas), triángulos y caja por objeto, materiales y los 6 puntos de luz.
- **Juntas del módulo**: la fila z = 0 y la z = 24 coinciden por material (comprobación de `kit_lib`); el marco y la placa van con `seam_free`.
- **Límites**: módulo ≤ **40.000** triángulos; cada tapa ≤ **6.000**; baliza ≤ 200. Si no cabe, se avisa con la cifra antes de simplificar.

### 3.9 Capturas

En `art/blender/out/kit/tunnel_wipeout/`, con un material de colores provisional para distinguir superficies (como el kit):

1. **Persecución**, **cabina** y **pie de pista** del kit (3.6 de `circuito-kit-base`), con 3 módulos seguidos y las dos bocas.
2. **Boca** desde 20 m fuera de `TunnelWipeoutCapIn`, a 2 m de alto.
3. **Media sección**: el módulo cortado por x = 0, visto desde la izquierda, para ver el perfil, el relieve de los paneles y los canales.
4. **Detalle** de un panel con tapa de registro y de la placa de sector, y de una arista con su canal.
5. **Máscaras** en emisión (R, G, B y A).

Tresde las mira antes de entregar y las pone al lado de la maqueta (variante B) en las mismas vistas.

## 4. Etapa 2 · Montaje (Kody)

### 4.1 Ficha

`assets/track_kit/tunnel_wipeout/tunnel_wipeout.tres` (`TrackPieceDef`): `Id = tunnel_wipeout`, tipo Tramos, `Object = TunnelWipeoutModule` con sus tapas, materiales provisionales (los finales en la etapa 3) y **`Replaces = tunnel_panels`** (clave nueva: el túnel de `circuito-tunel`). Y una segunda ficha `tunnel_wipeout_beacon` (puntual, Borde, `Ambos`) sobre el mismo `.glb`, como se hizo con `kit_probe`.

### 4.2 Colocación automática

- **`KitAutoPlace.Tunnels`**: los tramos de la pieza son la lista **`Tunnels`** del `TrackDefinition`, ya validada (validación de `circuito-tunel` 2, sin cambios). No se declara en `Pieces`.
- Con `Replaces = tunnel_panels`, **no se construye el túnel viejo** (`TunnelBuilder`). Se borra en la etapa 4.
- `circuit_01`, TEST OVAL y TEST HILLS no tienen túneles: **no cambian** (comprobado al píxel, `CLAUDE.md`). Las firmas no cambian.

### 4.3 Balizas de aproximación

Clase pura **`TunnelBeaconLayout`**:

- Por cada túnel (inicio `a`), **10 balizas por lado**, en **`s = a − 3,5 − 6 − 10·j`**, j = 0…9. Con el túnel de Circuit_Tunnel-Test (821): de 811,5 a 721,5.
- No se pone una baliza que caería **dentro de otro túnel**, que **cruza la meta** o que queda a menos de **2 m** de un pórtico de checkpoint (aviso en consola).
- Se colocan con la ficha `tunnel_wipeout_beacon` (puntuales, alineadas a la pista, `Ambos`). `MultiMesh` si el kit ya lo hace para puntuales repetidas.

### 4.4 Rótulo

Clase pura **`TunnelSignModel`**: por cada túnel, por orden de `s`, el texto grande **`VECTORY  T{n}`** (n desde 1) y el pequeño **`{L} M`**, con `L` = largo del túnel redondeado a 10 m (Circuit_Tunnel-Test: «VECTORY  T1», «400 M»).

- En Godot (`TunnelSigns`), **una textura por túnel, dibujada una vez al montar** (como los carteles fijos de `KitScreens`, sin repintar): fondo `#03050A`, marco de 6 px y texto grande en Orbitron, en el cian del túnel; el pequeño en Rajdhani, en el gris azulado de los textos secundarios del HUD. 1024 × 192, como la maqueta (`signTex`).
- Va en la cara `M_TunnelSign` de la boca de entrada de ese túnel.

### 4.5 Sondas de reflejo dentro del túnel

Clase pura **`TunnelProbeLayout`**:

- Una **ReflectionProbe** por cada **trozo de 100 m** del túnel (los trozos del kit, `circuito-kit-base` 2.4), en el centro del trozo, a **6 m** de alto sobre el eje, alineada al marco de la pista en esa `s`.
- Caja de **46 × 17 × (largo del trozo + 4)** m, **interior** (sin cielo), box projection, actualización **una vez** al montar.
- Las sondas de 250 m de `TrackRenderProfile` cuyo centro caiga **dentro de un túnel o a menos de 20 m de una boca** no se ponen (verían el túnel desde dentro sin ser de interior).
- Circuit_Tunnel-Test: 4 sondas, en 871, 971, 1.071 y 1.171 (según dónde empiecen los trozos).

### 4.6 Lo provisional de esta etapa

- Materiales provisionales del kit (`kit_provisional`) hasta la etapa 3.
- Sin luces reales del túnel (la fila de la barrera sigue como hoy).
- Sin cambios en el sonido.

## 5. Etapa 3 · Materiales y luz (Kody)

### 5.1 Materiales

Con la biblioteca del kit (`circuito-kit-base` 4.1). Colores con el metadato `palette` (nombres nuevos en `Palette` si no existen, avisando antes):

| Material | Kit | Color | Valores |
|---|---|---|---|
| `M_TunnelPanel` | `KitPaint` con barniz | `#EEF1F5` (`TunnelPanel`) | trim sheet (color, normal, rugosidad); rugosidad 0,42 × mapa; metal 0,02; barniz 0,9 con rugosidad 0,12; A = tono; R = desgaste; G = suciedad |
| `M_TunnelPanelSector` | `KitPaint` con barniz | `#C9CED6` (`TunnelPanelSector`) | celda 3; rugosidad 0,8 × mapa; metal 0,2; barniz 0,9 |
| `M_TunnelGap` | `KitMetal` | `#06080B` | rugosidad 0,9; metal 0,2 |
| `M_TunnelChannel` | `KitMetal` | `#07080A` (`TunnelChannel`) | rugosidad 0,4; metal 0,8 |
| `M_TunnelOuter` | `KitMetal` | `#C4C9D1` (`TunnelOuter`) | rugosidad 0,6; metal 0,5 |
| `M_TunnelMouth` | `KitMetal` | `#DFE3E8` (`TunnelMouth`) | rugosidad 0,5; metal 0,6 |
| `M_TunnelLine` | `KitEmissive` | **cian del juego** (inventario 6) | cometas (5.2) |
| `M_TunnelLineCenter` | `KitEmissive` | **cian del juego** | latido (5.2) |
| `M_TunnelMouthEdge` | `KitEmissive` | **cian del juego** | respiración (5.2) |
| `M_TunnelBeacon` | `KitEmissive` | **cian del juego** | seguidilla (5.2) |
| `M_TunnelSign` | `KitEmissive` con textura | la del rótulo (4.4) | × 2,2 |

- La rejilla de la celda 1 no se usa: si la trim sheet trae su normal, no importa.
- Si con SSR y MSAA los biseles blancos dan **puntos brillantes** (pasó con el suelo y la barrera, historial), se aplica lo mismo que allí (antialiasing especular, detalle que se apaga lejos).

### 5.2 Luces animadas

En `KitEmissive`, con `s` = `UV2.x` (absoluta) y `vectory_time` (se congela en pausa). Con `e(x) = exp(−x²)`:

| Luz | Patrón | Fórmula |
|---|---|---|
| **Cometas** (`M_TunnelLine`) | Pulsos que corren hacia delante, uno cada 150 m, a 190 m/s, unos 9 m de largo | `p = e((fract((s − 190·t) / 150) − 0,5) / 0,03)`; `I = 1,3 + 3,2·p` |
| **Latido** (`M_TunnelLineCenter`) | El de `circuito-tunel` 4.3, que avanza a 250 m/s | `f = fract((t − s / 250) · 1,1)`; `beat = e(f / 0,05) + 0,6·e((f − 0,2) / 0,05) + e((f − 1) / 0,05)`; `I = 1,6 + 0,4·beat` |
| **Respiración** (`M_TunnelMouthEdge`) | Lenta | `I = 1,6 + 0,25 · (0,5 + 0,5·sin(2,5·t + 0,15·s))` |
| **Seguidilla** (`M_TunnelBeacon`) | Corre hacia la boca | `p = e((fract(1,4·t − s / 90) − 0,5) / 0,07)`; `I = 0,5 + 3,5·p` |

- **Color** = `C · I`, mezclado hacia blanco en el pico: `mix(C·I, C·0,4 + 0,6, clamp(A·p / 6, 0, 0,4))`, con `A` la amplitud del patrón (3,2; 0,4; 0,25; 3,5). Como la ola de la barrera.
- Si `kit_emissive` ya tiene un patrón que da lo mismo, se usa; si no, se añaden como patrones nuevos del mismo shader (**sin shaders nuevos**). El latido sale de `TunnelBeat` (puro, ya probado), no se vuelve a escribir.
- **Intensidades**: la carrera **no tiene tonemap** (historial del túnel de paneles: a 1,5 el naranja se recortaba). Las cifras de la tabla son las de la maqueta (con ACES): se parte de ellas y se ajustan **a ojo hasta que se parezca a la maqueta**, sin que el cian se queme en blanco. Se apuntan los valores finales.

### 5.3 Luces reales dentro del túnel

Clase pura **`TunnelLightLayout`**, que usa `TrackLightPool`:

- Cuando **tu nave** está de **`a − 40` a `b + 25`** de un túnel (inicio `a`, fin `b`), las **8 luces del grupo pasan a los puntos `L_TunnelLight_*`** del túnel: **4 posiciones** a lo largo × **2 lados**.
- Posiciones: con `d = s_tuya − a`, `j0 = floor(d / 8) − 1`; las posiciones son `ls = (j0 + k) · 8 + 4` para k = 0…3, dentro de [0, `Lt`]. Una posición fuera del túnel no se enciende.
- Energía de cada una: `E · w · (1 + 0,3 · beat(ls))`, con `w = max(0, 1 − ((ls − d − 8) / 19,2)²)` y `beat` el de 5.2 en esa `s`. Con la nave en d = 100: posiciones 92, 100, 108 y 116, con w 0,306; 0,826; 1 y 0,826.
- **Alcance 30 m**, caída cuadrática, **sin sombras**. Energía de partida **`E` = 6** (las cifras de la maqueta, 420, son de three.js y no valen): se ajusta a ojo hasta que la pista, las paredes y la nave queden alumbradas como en la maqueta, y se apunta.
- Color: `Palette.TunnelLight` = el cian de las líneas mezclado con blanco (en la maqueta `#A8F0FF`). Se enseña al usuario antes de dejarlo.
- **Alumbran** paredes, suelo, pianos, barrera y naves (capa de pista y la de las naves). Al revés que las de la barrera B, **sí** alumbran la barrera.
- Al entrar y salir del tramo, el grupo cambia de la fila de la barrera a las del túnel con el **fundido de siempre** (0,25 s), sin saltos.
- Dentro del túnel, **la fila de la barrera sigue encendida pero toda pintada** (las reales están en el túnel): en su `1 − w`, `w` = 0 en ese tramo.
- Los rivales no mueven el grupo (como hoy).

### 5.4 Ambiente dentro del túnel

Dentro, el cielo no se ve: la luz ambiente y los reflejos del cielo tienen que bajar.

- Con `u` = cuánto está **la cámara** dentro de un túnel (la misma rampa `inside` de `sonido-9` 3.1, sobre la `s` de la cámara; en las cámaras de persecución y cabina, la de tu nave):
  - luz ambiente × (1 − 0,9·`u`);
  - reflejos del cielo (energía del cielo en el entorno) × (1 − 0,8·`u`).
- Solo se cambian **valores** del entorno, nunca un shader (regla de `CLAUDE.md`). Si en el inventario (punto 8) esto no se puede hacer sin tocar el casco de la nave o sin un pico, **se pregunta** antes.

### 5.5 Lo demás

- **Niebla**: la carrera no tiene; nada.
- **Luz de las naves** (`efectos-8-luces`): el túnel va en la capa de pista y la recibe (laterales, freno, toberas, faros). Si sobre las paredes blancas **queman**, se avisa antes de bajar nada.
- **Pausa**: todo se congela (`vectory_time`).

## 6. Lo que no cambia

- Física, colisión, barreras, vueltas, sectores, firmas, récords y fantasmas.
- La lista `Tunnels`, su validación y Circuit_Tunnel-Test (túnel de 821 a 1.221, 2 checkpoints fuera).
- La visión túnel de velocidad (`efectos-9`) no tiene nada que ver con esta pieza.

## 7. Etapa 4 · Sonido (Kody)

`sonido-9` sigue igual (B · Catedral, con los ajustes del usuario: graves +12 dB y eco 2×), con un solo cambio: **el alto del techo**.

- `H` pasa de 11 m a **14,8 m**, el alto de la sección nueva: eco del techo **`dc = 2 · 14,8 / 343 = 0,0863 s`** (antes 0,0641).
- `H` se lee de la pieza (el alto de la sección en el manifiesto, `apex`), no de una constante, para que un túnel futuro con otra sección suene a su alto. `W` (medio ancho + 2) sigue igual: 22 m, `dl` 0,1370 s y `dr` 0,1195 s.
- Ver `sonido-9-tuneles.md` v1.3.

## 8. Etapa 4 · Limpieza (Kody, con permiso)

Regla 1 del catálogo: lo viejo se quita. **Se pregunta al usuario antes de borrar.**

- Se borran: `TunnelBuilder`, `tunnel_panels.gdshader`, `assets/tunnels/` (`.glb` y manifiesto), `art/blender/tunnel_panels.py`, y los colores de `Palette` que solo usaba el túnel viejo (`TunnelShell`, `TunnelFrame`, `TunnelEdge`…), con sus pruebas.
- Se quedan: `TunnelData` (o donde viva la validación de `Tunnels`), `TunnelBeat`, `TunnelBender` si lo usa alguien más (si no, se borra también) y todo lo de `sonido-9`.
- El agente principal cambia en `CLAUDE.md` (Estilo visual) «los túneles son sólidos (paneles de Blender, sin texturas ni luces: color y brillo del shader)» por «los túneles son piezas del kit (`tunnel_wipeout`), con PBR como el resto». Y en el documento maestro, si sigue diciendo «salvo naves, cabinas y túneles», pasa a «salvo naves, cabinas y piezas del kit de circuito».

## 9. Arquitectura

- `art/blender/kit/tunnel_wipeout.py` (sobre `kit_lib.py`).
- `assets/track_kit/tunnel_wipeout/`: `.glb`, manifiesto, fichas `tunnel_wipeout` y `tunnel_wipeout_beacon`, materiales.
- **Puros**: `TunnelBeaconLayout` (4.3), `TunnelSignModel` (4.4), `TunnelProbeLayout` (4.5), `TunnelLightLayout` (5.3), `TunnelAmbient` (la rampa de 5.4). `KitAutoPlace.Tunnels`.
- **Godot**: `TunnelSigns` (texturas del rótulo), los cambios en `TrackLightPool`, `TrackRenderProfile` y en quien pone la luz ambiente. **Sin reglas dentro.**

## 10. Parámetros en el Inspector

| Parámetro | Valor |
|---|---|
| Energía de las luces del túnel | 6 (a ajustar) |
| Alcance de las luces del túnel | 30 m |
| Tramo de luces del túnel | de `a − 40` a `b + 25` |
| Balizas: número, separación, distancia a la boca | 10, 10 m, 6 m |
| Sondas: separación, alto, caja | 100 m, 6 m, 46 × 17 m |
| Ambiente dentro: luz, cielo | × (1 − 0,9·u), × (1 − 0,8·u) |
| Intensidades de los patrones | Tabla de 5.2 (a ajustar) |

## 11. Pruebas

### Unitarias (Texter)

1. **Reparto**: túnel de 400 m con `M` = 24 → 17 módulos de 23,529 m; de 480 → 20 de 24; de 30 → 1 de 30. Tapa de entrada en `a − 3,5`, de salida en `b`.
2. **Sin huecos**: en la curva de 150 m, la fila z = 24 del módulo k y la z = 0 del k + 1 coinciden (< 1 mm) por material.
3. **Anclaje y escala**: con medio ancho 20, el vértice (22; 0) del perfil queda a 22 m del eje; con medio ancho 25, a 27 m (escala (25 + 2) / 22).
4. **Balizas**: túnel en 821 → 10 por lado de 811,5 a 721,5; una que cae dentro de otro túnel o cruza la meta no sale (con aviso).
5. **Rótulo**: túneles en 821 (400 m) y en 2.000 (247 m) → «VECTORY  T1» / «400 M» y «VECTORY  T2» / «250 M».
6. **Sondas**: túnel de 400 m → 4 sondas en el centro de sus trozos; una sonda de 250 m que cae dentro o a menos de 20 m de una boca no se pone.
7. **`Replaces`**: con la pieza, `TunnelBuilder` no construye nada; sin túneles, nada cambia.
8. **Firmas**: las de los 4 circuitos no cambian.
9. **Manifiesto**: están los 4 objetos, los 11 materiales y los 6 `L_TunnelLight_*`; perímetro 63,962 (± 0,01), alto 14,8, `M` 24.
10. **Cometas**: con `s − 190·t` = 75 (fract 0,5), `p` = 1 e `I` = 4,5; con fract 0, `p` ≈ 0.
11. **Latido**: las pruebas de `TunnelBeat` siguen pasando (f = 0 → ≈ 1; 0,2 → ≈ 0,6; 0,5 → ≈ 0).
12. **Seguidilla**: con `1,4·t − s / 90` de fract 0,5, `I` = 4.
13. **`TunnelLightLayout`**: nave en d = 100 → posiciones 92, 100, 108, 116 por lado, w ≈ 0,306; 0,826; 1; 0,826. Nave en d = −50 (fuera del tramo) → el grupo es el de la barrera. Nave en d = −10 → posiciones −20, −12, −4 y 4: solo se enciende la de 4 (w ≈ 0,902), en los dos lados.
14. **Ambiente**: `u` = 0 fuera, 1 dentro, con la rampa de `sonido-9` 3.1; luz ambiente × 0,1 y cielo × 0,2 con `u` = 1.
15. **Sonido**: con la pieza, `dc` = 0,0863 s (± 0,0001); sin túneles, el sonido sale idéntico (prueba 8 de `sonido-9`).
16. **Sin basura**: `TunnelLightLayout` y `TunnelAmbient` no reservan memoria por frame.
17. **Limpieza**: tras borrar el túnel viejo, compila y pasan todas las pruebas.

### Comprobación del script de Blender (Tresde)

- Falla si falta un objeto, un material o un punto de luz.
- Dos ejecuciones seguidas → mismo `.glb` (o mismas cifras del manifiesto) y mismas texturas.
- Juntas del módulo por material (< 1e-4 m).

### En ejecución (Quax)

- Circuit_Tunnel-Test carga sin errores ni avisos nuevos en el log (recursos, materiales, `Palette`, fichas).
- `circuit_01`, TEST OVAL y TEST HILLS, sin avisos nuevos.
- Etapa 3: capturas con la sonda en las vistas de la maqueta (persecución, cabina, boca, dentro fija) y tiempos dentro y fuera del túnel (sección 1, punto 10).

### Manual (el usuario)

**Etapa 1 · Blender**

1. `run_kit.ps1 tunnel_wipeout` termina sin errores, con `.glb`, manifiesto, texturas, `.blend` y capturas.
2. Capturas al lado de la maqueta (variante B): sección facetada, paneles con relieve y juntas, tapas de registro, placa de sector, canales en las aristas, marco, bocas con collar, filo y rótulo, balizas.
3. Media sección y detalles: bisel de los paneles, canales y máscaras en su sitio.

**Etapa 2 · Montaje**

4. Circuit_Tunnel-Test: el túnel nuevo de 821 a 1.221, con sus bocas, sin huecos en la recta ni (probando a alargarlo, temporal) en la curva 2. Ya no está el túnel de paneles.
5. Rótulo «VECTORY  T1 · 400 M» en la boca de entrada.
6. Balizas sobre la barrera antes de la boca, en los dos lados.
7. La barrera sigue siendo el límite dentro del túnel: rozarla.
8. `circuit_01`, TEST OVAL y TEST HILLS, iguales que antes.

**Etapa 3 · Materiales y luz**

9. El túnel en persecución, cabina, boca y desde fuera, **al lado de la maqueta (variante B)**: paneles blancos lacados, juntas negras, canales con sus líneas.
10. Cometas que te adelantan, línea del techo que late y avanza, filo de la boca que respira, balizas que corren hacia la boca.
11. **Colores**: el cian del túnel casa con el borde del suelo y con la barrera; no hay tonos sueltos.
12. Luces reales: alumbran la pista, las paredes, la barrera y la nave al pasar; sin saltos al entrar, al salir ni al recolocarse.
13. Reflejos: las paredes reflejan las líneas y tus faros; el suelo mojado, el techo.
14. Al entrar, el ambiente baja (no se ve el cielo reflejado dentro); al salir, vuelve sin salto.
15. Luces de la nave sobre las paredes blancas, sin quemar.
16. Pausa: todo congelado. Rendimiento: tiempos antes y después, dentro y fuera del túnel, en cabina y persecución (peor frame y frames lentos).

**Etapa 4 · Sonido y limpieza**

17. Dentro del túnel, el eco suena igual de grande o un poco más (techo más alto); golpes de boca como antes.
18. En cabina, lo mismo más apagado.
19. Tras la limpieza: Circuit_Tunnel-Test igual que en la etapa 3; los demás circuitos, iguales.
20. Rendimiento, igual que en la etapa 3.

## 12. Fuera de alcance

- Las variantes **A · Cuadernas** y **E · Galería** (guardadas en la maqueta) y C y D (descartadas).
- Túneles en `circuit_01`, TEST OVAL o TEST HILLS.
- Colisión con el techo o las paredes.
- Cambiar el sonido del túnel más allá del alto del techo.
- Un rótulo que cambie durante la carrera.
- Puente y demás piezas del catálogo.
