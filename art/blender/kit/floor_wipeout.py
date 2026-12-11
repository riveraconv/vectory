# Suelo Wipeout HD (spec docs/circuito-suelo-pianos-barrera.md, 3.1 y 3.3; suelo B de la maqueta).
#
# Uso: art/blender/kit/run_kit.ps1 floor_wipeout
#
# FloorWipeoutModule (continua, anclaje Eje, módulo de 10 m): medio suelo, de x = 0 a 21,6; se coloca en los dos lados.
# Carretera continua, sin juntas ni anclajes (decisión del usuario en la etapa 3: las baldosas no gustaron). Luz
# enrasada del borde (de 19,82 a 19,98 m, anclaje Borde) y los pilotos de carril del suelo A (de 6,58 a 6,76 m, un trazo
# de 5 m cada 10 m; spec docs/circuito-pilotos-wipeout.md).
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

INFO = {
    "id": "floor_wipeout",
    "anchor": "axis",
    "module_length": 10.0,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
    "surface_anchors": {"M_FloorWipeoutEdge": "edge"},
}
M = INFO["module_length"]

CONTRACT = {
    "piece": "FloorWipeout",
    "objects": {
        "FloorWipeoutModule": {"role": "module", "kind": "continuous",
                               "materials": ["M_FloorWipeoutPanel", "M_FloorWipeoutEdge", "M_FloorWipeoutLane"],
                               "seam_free": ["M_FloorWipeoutLane"]},   # trazo cerrado de z = 0 a 5
    },
    "lights": {},
    "fx": {},
}

# ---------- Medidas (m) ----------

WIDTH = 21.6
LIGHT_TOP = 0.006
LIGHT_BOTTOM = -0.008
EDGE_X = (-0.18, -0.02)            # luz del borde, desde el borde: de 19,82 a 19,98 del eje
LANE_X = (6.58, 6.76)              # pilotos de carril, como el suelo A
LANE_Z = (0.0, 5.0)                # un trazo de 5 m cada 10 m


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def panel_mask(p):
    return (0.0, 0.0, 0.0, 0.0)    # la suciedad y el desgaste los pone el material


def light_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def floor_uv(p):
    return (p[0], p[2])


# ---------- Pieza ----------

def build_module(edge_offset=0.0):
    mesh = kit.PieceMesh(CONTRACT["objects"]["FloorWipeoutModule"]["materials"])
    kit.floor_flat(mesh, WIDTH, M, "M_FloorWipeoutPanel", panel_mask, floor_uv)
    mesh.part(light_mask, floor_uv)
    kit.box(mesh, EDGE_X[0] + edge_offset, EDGE_X[1] + edge_offset, LIGHT_BOTTOM, LIGHT_TOP, 0.0, M,
            "M_FloorWipeoutEdge", open_z0=True, open_z1=True, zs=kit.steps(0.0, M, 1.0))
    mesh.part(light_mask, floor_uv)
    kit.box(mesh, LANE_X[0], LANE_X[1], LIGHT_BOTTOM, LIGHT_TOP, LANE_Z[0], LANE_Z[1], "M_FloorWipeoutLane",
            zs=kit.steps(LANE_Z[0], LANE_Z[1], 1.0))
    return mesh


def build(mats, root, collection):
    module = kit.mesh_object("FloorWipeoutModule", build_module(), mats, root, collection, weighted=True)
    # Solo para las capturas, fuera de la raíz: la luz del borde ya en su sitio
    preview = kit.mesh_object("FloorWipeoutPreview", build_module(kit.TRACK_HALF_WIDTH), mats, None, collection,
                              weighted=True)
    return {"FloorWipeoutModule": module, "FloorWipeoutPreview": preview}


MASKS = {
    ("FloorWipeoutModule", "M_FloorWipeoutPanel"): panel_mask,
    ("FloorWipeoutModule", "M_FloorWipeoutEdge"): light_mask,
    ("FloorWipeoutModule", "M_FloorWipeoutLane"): light_mask,
}


# ---------- Capturas ----------

def preview_colors(mats):
    kit.preview_color(mats["M_FloorWipeoutPanel"], kit.hex_linear("#3D424D"), roughness=0.46, metallic=0.15)
    kit.preview_color(mats["M_FloorWipeoutEdge"], kit.hex_linear("#CFE4FF"), emission=1.7)
    kit.preview_color(mats["M_FloorWipeoutLane"], kit.hex_linear("#245BFF"), emission=1.6)


def preview_set(objs):
    obj = objs["FloorWipeoutPreview"]
    return kit.preview_run(obj, M, 0.0, False, z0=-24.0) + kit.preview_run(obj, M, 0.0, True, z0=-24.0), []


def previews(scene, out, objs, mats):
    details = [
        ("detail_lane", (5.5, 1.1, 12.0), (6.7, 0.0, 18.0), 35),
        ("detail_edge", (17.5, 1.0, 26.0), (19.9, 0.0, 30.0), 35),
    ]
    masks = [("masks_floor", (6.0, 3.0, 12.0), (10.0, 0.0, 22.0), 50)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, floor="floor_wipeout",
                                 details=details, mask_shots=masks, mask_materials=list(mats.values()))


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
