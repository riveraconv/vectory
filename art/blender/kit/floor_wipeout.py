# Suelo Wipeout HD (spec docs/circuito-suelo-pianos-barrera.md, 3.1 y 3.3; suelo B de la maqueta).
#
# Uso: art/blender/kit/run_kit.ps1 floor_wipeout
#
# FloorWipeoutModule (continua, anclaje Eje, módulo de 8 m): medio suelo, de x = 0 a 21,6; se coloca en los dos lados.
# Paneles de 4 × 4 m con juntas más finas (2 cm de fondo, bisel de 3 cm, 6,4 mm de hondo: el 0,8 de la maqueta) y un
# anclaje en cada esquina de panel, a 0,14 m de las dos juntas: hueco redondo de 6 cm de radio y 5 mm de hondo. Luz
# enrasada del borde (de 19,82 a 19,98 m, anclaje Borde). Sin pilotos de carril.
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

INFO = {
    "id": "floor_wipeout",
    "anchor": "axis",
    "module_length": 8.0,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
    "surface_anchors": {"M_FloorWipeoutEdge": "edge"},
}
M = INFO["module_length"]

CONTRACT = {
    "piece": "FloorWipeout",
    "objects": {
        "FloorWipeoutModule": {"role": "module", "kind": "continuous",
                               "materials": ["M_FloorWipeoutPanel", "M_FloorWipeoutAnchor", "M_FloorWipeoutEdge"]},
    },
    "lights": {},
    "fx": {},
}

# ---------- Medidas (m) ----------

WIDTH = 21.6
JOINTS_X = (0.0, 4.0, 8.0, 12.0, 16.0, 20.0)
JOINTS_Z = (0.0, 4.0, M)
HALF = 0.01                        # fondo de 2 cm
BEVEL = 0.03
DEPTH = 0.0064
ANCHOR_OFFSET = 0.14               # desde las dos juntas
ANCHOR_RADIUS = 0.06
ANCHOR_DEPTH = 0.005
ANCHOR_CELL = 0.09                 # semilado de la celda que rodea el hueco
LIGHT_TOP = 0.006
LIGHT_BOTTOM = -0.008
EDGE_X = (-0.18, -0.02)            # luz del borde, desde el borde: de 19,82 a 19,98 del eje
EDGE_AXIS = (19.82, 19.98)


def anchor_centers():
    xs = []
    for j in JOINTS_X:
        for x in (j - ANCHOR_OFFSET, j + ANCHOR_OFFSET):
            # Dentro del medio suelo y sin pisar la luz del borde (que lo taparía)
            if ANCHOR_CELL <= x <= WIDTH - ANCHOR_CELL and not (EDGE_AXIS[0] - ANCHOR_CELL < x < EDGE_AXIS[1]
                                                                 + ANCHOR_CELL):
                xs.append(x)
    zs = [z for j in JOINTS_Z for z in (j - ANCHOR_OFFSET, j + ANCHOR_OFFSET) if 0.0 < z < M]
    return [(x, z) for z in zs for x in xs]


ANCHORS = anchor_centers()


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def joint_distance(p):
    dx = min(abs(p[0] - j) for j in JOINTS_X)
    dz = min(abs(p[2] - j) for j in JOINTS_Z)
    return min(dx, dz)


def panel_mask(p):
    return (0.0, 1.0 if joint_distance(p) <= HALF + BEVEL + 1e-6 else 0.0, 0.0, 0.0)


def anchor_mask(p):
    return (0.0, 0.6, 0.0, 0.0)


def light_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def floor_uv(p):
    return (p[0], p[2])


# ---------- Pieza ----------

def build_module(edge_offset=0.0):
    mesh = kit.PieceMesh(CONTRACT["objects"]["FloorWipeoutModule"]["materials"])
    kit.floor_panels(mesh, WIDTH, M, JOINTS_X, JOINTS_Z, HALF, BEVEL, DEPTH, "M_FloorWipeoutPanel", panel_mask,
                     floor_uv, anchors=ANCHORS, anchor_radius=ANCHOR_RADIUS, anchor_depth=ANCHOR_DEPTH,
                     anchor_cell=ANCHOR_CELL, anchor_material="M_FloorWipeoutAnchor", anchor_mask=anchor_mask)
    mesh.part(light_mask, floor_uv)
    kit.box(mesh, EDGE_X[0] + edge_offset, EDGE_X[1] + edge_offset, LIGHT_BOTTOM, LIGHT_TOP, 0.0, M,
            "M_FloorWipeoutEdge", open_z0=True, open_z1=True, zs=kit.steps(0.0, M, 1.0))
    return mesh


def build(mats, root, collection):
    module = kit.mesh_object("FloorWipeoutModule", build_module(), mats, root, collection, weighted=True)
    # Solo para las capturas, fuera de la raíz: la luz del borde ya en su sitio
    preview = kit.mesh_object("FloorWipeoutPreview", build_module(kit.TRACK_HALF_WIDTH), mats, None, collection,
                              weighted=True)
    return {"FloorWipeoutModule": module, "FloorWipeoutPreview": preview}


MASKS = {
    ("FloorWipeoutModule", "M_FloorWipeoutPanel"): panel_mask,
    ("FloorWipeoutModule", "M_FloorWipeoutAnchor"): anchor_mask,
    ("FloorWipeoutModule", "M_FloorWipeoutEdge"): light_mask,
}


# ---------- Capturas ----------

def preview_colors(mats):
    kit.preview_color(mats["M_FloorWipeoutPanel"], kit.hex_linear("#3D424D"), roughness=0.46, metallic=0.15)
    kit.preview_color(mats["M_FloorWipeoutAnchor"], kit.hex_linear("#2A2E36"), roughness=0.31, metallic=0.15)
    kit.preview_color(mats["M_FloorWipeoutEdge"], kit.hex_linear("#CFE4FF"), emission=1.7)


def preview_set(objs):
    obj = objs["FloorWipeoutPreview"]
    return kit.preview_run(obj, M, 0.0, False, z0=-24.0) + kit.preview_run(obj, M, 0.0, True, z0=-24.0), []


def previews(scene, out, objs, mats):
    details = [
        ("detail_anchors", (6.9, 0.7, 14.6), (8.0, 0.0, 16.0), 35),
        ("detail_edge", (17.5, 1.0, 26.0), (19.9, 0.0, 30.0), 35),
    ]
    masks = [("masks_floor", (6.0, 3.0, 12.0), (10.0, 0.0, 22.0), 50)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, floor="floor_wipeout",
                                 details=details, mask_shots=masks, mask_materials=list(mats.values()))


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
