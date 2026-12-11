# VECTORY — Spec: Circuito · Pilotos de carril en el suelo Wipeout HD

Versión 1.0 · 2026-12-11 · Estado: **definido, listo para implementar**

El suelo Wipeout HD (`floor_wipeout`) no tiene pilotos de carril y el suelo A (`floor_wet`) sí. Desde esta spec los dos los llevan **iguales**: mismo sitio, mismo trazo, mismo azul y misma ola. Decisión del usuario: sin maqueta, directo a spec.

Se apoya en: `circuito-suelo-pianos-barrera` (3.2, 3.3 y 7.1) y `circuito-kit-base`. Si algo de aquí choca con esas specs, manda esta para el Wipeout HD; para el suelo A no cambia nada.

Rama: `feature/floor-wipeout-lanes`, que sale de `develop`. Versión del juego: **0.43.0 → 0.43.1** (si la actual es otra, se sube el tercer número de la que haya).

---

## 1. Qué cambia

| | Antes | Ahora |
|---|---|---|
| Pilotos de carril del Wipeout HD | **no tiene** | **azul `#245BFF`** (`KitLanePilot`), base **1,6**, ola **2**: tiras de **x = ±6,58 a ±6,76**, trazos de **5 m cada 10 m** (de `s = 10k` a `10k + 5`), a 6 mm. **Igual que el suelo A** |
| Módulo de `floor_wipeout` | 8 m | **10 m** (ver 2.1) |

Lo demás del Wipeout HD no se toca: superficie, color, rugosidad, luz del borde blanco azulado, `Wetness` 0 y `ProbeIntensity`.

## 2. Blender (Tresde): `art/blender/kit/floor_wipeout.py`

### 2.1 Módulo de 10 m

Con un módulo de 8 m no cabe un trazo de 5 m cada 10 m en la misma fase que el suelo A. Como el suelo es continuo, sin juntas ni anclajes desde la v1.2, el largo del módulo no se ve:

- `INFO["module_length"]` pasa de **8,0 a 10,0**.
- Antes de cambiarlo, **inventario** (Allan o Kody): buscar cualquier cosa que dependa de los 8 m del Wipeout HD (tests, `KitManifest`, colocación, capturas de referencia, comparaciones al píxel). Si algo depende, se avisa antes de seguir.

### 2.2 Pilotos

Se copian tal cual del suelo A (`floor_wet.py`):

- Medidas nuevas: `LANE_X = (6.58, 6.76)` y `LANE_Z = (0.0, 5.0)`. `LIGHT_TOP` = 0,006 y `LIGHT_BOTTOM` = −0,008, los del Wipeout HD (el suelo A usa −0,009; no importa, la tira queda enterrada igual).
- En `build_module`, después de la luz del borde:
  ```python
  mesh.part(light_mask, floor_uv)
  kit.box(mesh, LANE_X[0], LANE_X[1], LIGHT_BOTTOM, LIGHT_TOP, LANE_Z[0], LANE_Z[1], "M_FloorWipeoutLane",
          zs=kit.steps(LANE_Z[0], LANE_Z[1], 1.0))
  ```
- Contrato: `M_FloorWipeoutLane` en la lista `materials` de `FloorWipeoutModule` y `"seam_free": ["M_FloorWipeoutLane"]`, porque el trazo es cerrado de z = 0 a 5, como en el suelo A.
- `MASKS`: `("FloorWipeoutModule", "M_FloorWipeoutLane"): light_mask`.
- Capturas: `preview_colors` con `M_FloorWipeoutLane` en `#245BFF` y emisión 1,6, y el detalle `detail_lane` del suelo A, `("detail_lane", (5.5, 1.1, 12.0), (6.7, 0.0, 18.0), 35)`.
- Comentario de cabecera: quitar «Sin pilotos de carril.» y poner que lleva los pilotos del suelo A.
- Se regeneran `floor_wipeout.glb` y su manifiesto con `run_kit.ps1 floor_wipeout`. Dos ejecuciones tienen que dar el mismo `.glb` y el mismo manifiesto.

## 3. Godot (Kody)

- Material nuevo **`assets/track_kit/floor_wipeout/materials/M_FloorWipeoutLane.tres`**: copia de `M_FloorWetLane.tres` con `resource_name = "M_FloorWipeoutLane"` y el `base_color` de la paleta en **`KitFloorWipeout`**. Lo demás igual: `kit_emissive`, `light_energy` 1,6, `pattern` 3 (ola), `wave_amount` 2,0 y `light_color` `KitLanePilot`.
  ```
  [gd_resource type="ShaderMaterial" load_steps=2 format=3]

  [ext_resource type="Shader" path="res://shaders/track_kit/kit_emissive.gdshader" id="1_shader"]

  [resource]
  resource_name = "M_FloorWipeoutLane"
  render_priority = 0
  shader = ExtResource("1_shader")
  shader_parameter/light_energy = 1.6
  shader_parameter/pattern = 3
  shader_parameter/wave_amount = 2.0
  metadata/palette = {
  "base_color": "KitFloorWipeout",
  "light_color": "KitLanePilot"
  }
  ```
- **`floor_wipeout.tres`**: añadir el material al diccionario `Materials` (`"M_FloorWipeoutLane"`), con su `ext_resource` y `load_steps` +1.
- No hay colores nuevos en `Palette`: `KitLanePilot` y `KitFloorWipeout` ya existen.
- La ola (7.1 de `circuito-suelo-pianos-barrera`) sale sola del `pattern` 3, igual que en el suelo A.

## 4. Etapas

Una sola etapa: **Allan / Kody** inventario (2.1) → **Tresde** Blender (2) → **Kody** Godot (3) → **Texter** → **Quax**.

## 5. Pruebas

### Automáticas

- Comprobación del script de Blender: juntas de módulo con el trazo cerrado (`seam_free`), dos ejecuciones iguales.
- Tests que cuenten materiales o triángulos de `floor_wipeout`, o que lean su `moduleLength`: se actualizan, no se borran.
- **Al píxel** contra el commit anterior:
  - con el **suelo A** fijado (`FloorStyle`), los 4 circuitos tienen que salir **iguales**;
  - con el **Wipeout HD**, solo pueden cambiar los pilotos.

  Para comparar hay que fijar el suelo: la sonda carga el `TrackDefinition`, le pone `FloorStyle` y luego cambia de escena (trampa del túnel 2.0, etapa 2).
- Rendimiento: `circuit_01` con el Wipeout HD, piloto, sin vsync, 1600×900. No debe haber picos nuevos (la tira añade unos pocos triángulos por módulo).

### Manual (el usuario)

1. Carrera con el Wipeout HD (repetir hasta que salga en el sorteo, o fijarlo): se ven los pilotos azules a los dos lados del centro, trazos de 5 m con huecos de 5 m.
2. Los pilotos están en el mismo sitio que con el suelo A: alternar suelos y comparar.
3. La ola azul va 10 m por delante de tu nave en los pilotos, el borde y la franja.
4. En curvas, crestas y peraltes (TEST HILLS), los trazos siguen el suelo sin cortes ni saltos entre módulos.
5. Dentro del túnel y en la parrilla se ven igual que con el suelo A.

## 6. Al cerrar

- `circuito-suelo-pianos-barrera.md`: en 3.3, la fila «Pilotos de carril» pasa a «igual que el suelo A (spec `circuito-pilotos-wipeout`)», y en la tabla de piezas el módulo de `floor_wipeout` pasa a 10 m.
- Catálogo: la fila del suelo ya lo dice (los dos suelos con pilotos).
- Historial y CLAUDE.md, como siempre.
