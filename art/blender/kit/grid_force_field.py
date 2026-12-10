# Parrilla · F Campo de fuerza (spec docs/circuito-meta-salida.md, 5.5; ficha designs/pieza-parrilla.html): el emisor
# a ras de suelo delante de cada puesto. El campo es una malla de Godot con el shader force_field (5.2): no está aquí.
#
# Uso: art/blender/kit/run_kit.ps1 grid_force_field
#   Con --drop <objeto o material> quita esa parte antes de comprobar el contrato (para ver que el script falla).
#
# GridEmitter (puntual, vertical): cuerpo grafito de 5,3 × 0,06 × 0,25 m centrado en el origen, con las aristas de
# arriba achaflanadas y biseladas; ranura central de 5,12 m con la línea de luz azul (5,1 × 0,06 m) hundida 1 cm bajo
# el canto, como difusor; una tapa atornillada en cada extremo (0,12 × 0,075 × 0,27 m, 2 tornillos) y una rejilla de
# lamas cada 10 cm a cada lado de la ranura. Sin puntos de luz.
#
# Coordenadas del kit: x lateral, y altura, z avance (la cara de llegada es −z). Medidas de la spec.
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

INFO = {
    "id": "grid_force_field",
    "anchor": "axis",
    "module_length": None,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
}

CONTRACT = {
    "piece": "GridEmitter",
    "objects": {
        "GridEmitter": {"role": "point", "kind": "point", "material_prefixes": ["M_Emitter"],
                        "materials": ["M_EmitterBody", "M_EmitterLight"]},
    },
    "lights": {},
    "fx": {},
}

# ---------- Medidas (m) ----------

HALF_LENGTH = 2.65          # cuerpo de 5,3 m
HALF_DEPTH = 0.125          # 0,25 m a lo largo de la pista
TOP = 0.06
CHAMFER = 0.015             # aristas de arriba achaflanadas (la nave «no tropieza»)
SLOT_HALF = 0.03            # ranura de 6 cm: la línea de luz
SLOT_DEPTH = 0.01           # hundida 1 cm
LIGHT_HALF_LENGTH = 2.55    # línea de 5,1 m
SLOT_HALF_LENGTH = 2.56     # ranura de 5,12 m
CAP_X = 2.62                # tapas: centro, 0,12 × 0,075 × 0,27 m
CAP_HALF = (0.06, 0.0375, 0.135)
CAP_BOLTS = (-0.07, 0.07)   # dos tornillos por tapa, a lo largo de z
LOUVRE_Z = 0.07             # rejillas a ±7 cm del centro, lamas de 3 × 5 cm cada 10 cm
LOUVRE_HALF = (0.015, 0.025)
LOUVRE_STEP = 0.1
LOUVRE_RISE = 0.003

BODY_BEVEL = 0.008          # piezas pequeñas (2.5)


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def body_mask(p):
    # Desgaste en los cantos de arriba (paso de naves) y suciedad hacia los extremos
    edge = kit.clamp01((abs(p[2]) - (HALF_DEPTH - 0.03)) / 0.03) * kit.clamp01(p[1] / TOP)
    return (0.25 + 0.6 * edge, kit.clamp01((abs(p[0]) - 2.2) / 0.4), 0.0, 0.0)


def cap_mask(p):
    return (0.5, 0.8, 0.0, 0.0)


def light_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def body_uv(p):
    return (p[0], p[2])


# ---------- Pieza ----------

def build_body(materials):
    mesh = kit.PieceMesh(materials)
    mesh.part(body_mask, body_uv)
    # Perfil en (z, y) recorrido de +z a −z por arriba, con la ranura en medio: extruido a lo largo de x
    right = [(HALF_DEPTH, 0.0), (HALF_DEPTH, TOP - CHAMFER), (HALF_DEPTH - CHAMFER, TOP), (SLOT_HALF, TOP),
             (SLOT_HALF, TOP - SLOT_DEPTH)]
    left = [(-z, y) for z, y in reversed(right)]
    m, _ = kit.segment_frame((-HALF_LENGTH, 0.0, 0.0), (HALF_LENGTH, 0.0, 0.0), up=(0.0, 1.0, 0.0))
    pm = kit.Placed(mesh, m)
    # En el marco del tramo, la x local es −z: el perfil se pasa a (−z, y)
    for path in (right, left):
        prof = [(-z, y) for z, y in path]
        for a, b in zip(prof, prof[1:]):
            if abs(a[0] - b[0]) < 1e-9 and abs(abs(a[0]) - SLOT_HALF) < 1e-9:
                out = (-a[0], 0.0, 0.0)          # pared de la ranura: mira hacia dentro de la ranura
            else:
                out = ((a[0] + b[0]) * 0.5, (a[1] + b[1]) * 0.5 - TOP * 0.4, 0.0)
            kit.oriented_face(pm, [(a[0], a[1], 0.0), (b[0], b[1], 0.0), (b[0], b[1], 2 * HALF_LENGTH),
                                   (a[0], a[1], 2 * HALF_LENGTH)], "M_EmitterBody", out)
    # Fondo de la ranura fuera de la línea de luz (los extremos, bajo las tapas)
    for x0, x1 in ((-CAP_X, -LIGHT_HALF_LENGTH), (LIGHT_HALF_LENGTH, CAP_X)):
        kit.oriented_face(mesh, [(x0, TOP - SLOT_DEPTH, -SLOT_HALF), (x1, TOP - SLOT_DEPTH, -SLOT_HALF),
                                 (x1, TOP - SLOT_DEPTH, SLOT_HALF), (x0, TOP - SLOT_DEPTH, SLOT_HALF)],
                          "M_EmitterBody", (0.0, 1.0, 0.0))
    # Tapas atornilladas en los extremos
    mesh.part(cap_mask, body_uv)
    for sx in (-1.0, 1.0):
        x = sx * CAP_X
        kit.box(mesh, x - CAP_HALF[0], x + CAP_HALF[0], 0.0, 2 * CAP_HALF[1], -CAP_HALF[2], CAP_HALF[2],
                "M_EmitterBody")
    return mesh


def build_light(materials):
    mesh = kit.PieceMesh(materials)
    mesh.part(light_mask, lambda p: (p[0] / (2 * LIGHT_HALF_LENGTH) + 0.5, p[2] / (2 * SLOT_HALF) + 0.5))
    y = TOP - SLOT_DEPTH
    kit.oriented_face(mesh, [(-LIGHT_HALF_LENGTH, y, -SLOT_HALF), (LIGHT_HALF_LENGTH, y, -SLOT_HALF),
                             (LIGHT_HALF_LENGTH, y, SLOT_HALF), (-LIGHT_HALF_LENGTH, y, SLOT_HALF)],
                      "M_EmitterLight", (0.0, 1.0, 0.0))
    return mesh


def build_small(materials):
    mesh = kit.PieceMesh(materials)
    mesh.part(cap_mask, body_uv)
    for sx in (-1.0, 1.0):
        for dz in CAP_BOLTS:
            kit.bolt(mesh, (sx * CAP_X, 2 * CAP_HALF[1], dz), (0.0, 1.0, 0.0), "M_EmitterBody", radius=0.018,
                     height=0.012)
    # Lamas: solo la cara de arriba y los dos lados largos (las puntas de 3 mm no se ven)
    mesh.part(body_mask, body_uv)
    n = int(round((2 * 2.35) / LOUVRE_STEP))
    for sz in (-1.0, 1.0):
        zc = sz * LOUVRE_Z
        for k in range(n + 1):
            xc = -2.35 + k * LOUVRE_STEP
            x0, x1 = xc - LOUVRE_HALF[0], xc + LOUVRE_HALF[0]
            z0, z1 = zc - LOUVRE_HALF[1], zc + LOUVRE_HALF[1]
            y0, y1 = TOP, TOP + LOUVRE_RISE
            kit.oriented_face(mesh, [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], "M_EmitterBody",
                              (0.0, 1.0, 0.0))
            for x, toward in ((x0, -1.0), (x1, 1.0)):
                kit.oriented_face(mesh, [(x, y0, z0), (x, y0, z1), (x, y1, z1), (x, y1, z0)], "M_EmitterBody",
                                  (toward, 0.0, 0.0))
    return mesh


def build(mats, root, collection):
    materials = CONTRACT["objects"]["GridEmitter"]["materials"]
    emitter = kit.joined_object("GridEmitter", [
        (build_body(materials), BODY_BEVEL, 2, body_uv),
        (build_light(materials), 0.0, 1),
        (build_small(materials), 0.0, 1),
    ], mats, root, collection)
    return {"GridEmitter": emitter}


# Lo que tiene que llegar a Godot en la máscara (se comprueba sobre el .glb)
MASKS = {
    ("GridEmitter", "M_EmitterLight"): light_mask,
}


# ---------- Capturas ----------

LINE_Z = 90.0      # la línea de meta en las capturas: los puestos quedan detrás (z menor)


def slots():
    # carrera 3.1: impares a la izquierda (−10), pares a la derecha (+10), a 12, 20 … 68 m de la meta
    return [((-10.0 if n % 2 else 10.0), LINE_Z - (12.0 + 8.0 * (n - 1))) for n in range(1, 9)]


def preview_colors(mats):
    kit.preview_color(mats["M_EmitterBody"], kit.hex_linear("#2A2D33"), roughness=0.45, metallic=0.6)
    kit.preview_color(mats["M_EmitterLight"], kit.hex_linear("#245BFF"), emission=2.2 * 3.0)


_FIELD = []


# El campo de fuerza solo en las capturas (en el juego es una malla de Godot): placa azul tenue de 5 × 2,2 m
def _field_object():
    if _FIELD:
        return _FIELD[0]
    import bpy
    mat = bpy.data.materials.new("PreviewField")
    kit.preview_color(mat, kit.hex_linear("#245BFF"), emission=1.2)
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Alpha"].default_value = 0.22
    mat.use_backface_culling = False
    if hasattr(mat, "surface_render_method"):
        mat.surface_render_method = "BLENDED"
    mesh = kit.PieceMesh(["PreviewField"])
    kit.box(mesh, -2.5, 2.5, 0.05, 2.25, -0.035, 0.035, "PreviewField")
    obj = kit.mesh_object("PreviewField", mesh, {"PreviewField": mat}, None, bpy.context.scene.collection)
    obj.hide_render = True
    _FIELD.append(obj)
    return obj


def preview_set(objs):
    placements, lights = [], []
    field = _field_object()
    for x, zc in slots():
        z = zc + 4.4
        placements.append((objs["GridEmitter"], x, 0.0, z, False))
        placements.append((field, x, 0.0, z, False))
        lights.append(((x, 0.4, z), kit.hex_linear("#245BFF"), 25.0))
    return placements, lights


def previews(scene, out, objs, mats):
    slot1 = slots()[0]
    ez = slot1[1] + 4.4
    details = [
        # Vista del banco de la ficha (puestos 1 y 2)
        ("bench", (-15.0, 4.2, LINE_Z - 26.0), (-9.0, 1.1, LINE_Z - 8.0), 50),
        ("detail_cap", (slot1[0] + 3.3, 0.42, ez - 0.75), (slot1[0] + 2.55, 0.03, ez), 32),
        ("detail_slot", (slot1[0] - 0.4, 0.35, ez - 0.55), (slot1[0] + 0.2, 0.05, ez), 30),
    ]
    masks = [("masks_emitter", (slot1[0] + 1.5, 0.9, ez - 1.6), (slot1[0] + 0.5, 0.03, ez), 40)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, details=details, mask_shots=masks,
                                 mask_materials=[mats["M_EmitterBody"], mats["M_EmitterLight"]])


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
