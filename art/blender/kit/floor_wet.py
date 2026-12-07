# Suelo A · Composite mojado (spec docs/circuito-suelo-pianos-barrera.md, 3.1 y 3.2).
#
# Uso: art/blender/kit/run_kit.ps1 floor_wet
#
# FloorWetModule (continua, anclaje Eje, módulo de 10 m): medio suelo, de x = 0 a 21,6 (pasa bajo la barrera hasta el
# canto de la losa); se coloca en los dos lados. Paneles de 5 m a lo ancho y 10 m a lo largo con las juntas hundidas
# como geometría (2,4 cm de fondo, bisel de 5 cm a cada lado, 8 mm de hondo; fondo con la máscara G al máximo). Encima,
# a 6 mm: la luz enrasada del borde (de 19,82 a 19,98 m del eje, con anclaje Borde) y los pilotos de carril (de 6,58 a
# 6,76 m, un trazo de 5 m cada 10 m). El grano, las manchas y los charcos son del material (etapa 3).
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

INFO = {
    "id": "floor_wet",
    "anchor": "axis",
    "module_length": 10.0,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
    "surface_anchors": {"M_FloorWetEdge": "edge"},
}
M = INFO["module_length"]

CONTRACT = {
    "piece": "FloorWet",
    "objects": {
        "FloorWetModule": {"role": "module", "kind": "continuous",
                           "materials": ["M_FloorWetPanel", "M_FloorWetEdge", "M_FloorWetLane"],
                           "seam_free": ["M_FloorWetLane"]},   # trazo cerrado de z = 0 a 5
    },
    "lights": {},
    "fx": {},
}

# ---------- Medidas (m) ----------

WIDTH = 21.6                       # hasta el canto de la losa
JOINTS_X = (0.0, 5.0, 10.0, 15.0, 20.0)
JOINTS_Z = (0.0, M)                # una junta por módulo, mitad en cada extremo
HALF = 0.012                       # fondo de 2,4 cm
BEVEL = 0.05
DEPTH = 0.008
LIGHT_TOP = 0.006                  # luces a 6 mm por encima del suelo
LIGHT_BOTTOM = -0.009              # y metidas por debajo del fondo de las juntas: sin rendija por debajo
EDGE_X = (-0.18, -0.02)            # luz del borde, desde el borde (anclaje Borde): de 19,82 a 19,98 del eje
LANE_X = (6.58, 6.76)              # pilotos de carril
LANE_Z = (0.0, 5.0)                # un trazo de 5 m cada 10 m


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def joint_distance(p):
    dx = min(abs(p[0] - j) for j in JOINTS_X)
    dz = min(abs(p[2] - j) for j in JOINTS_Z)
    return min(dx, dz)


def panel_mask(p):
    return (0.0, 1.0 if joint_distance(p) <= HALF + BEVEL + 1e-6 else 0.0, 0.0, 0.0)


def light_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def floor_uv(p):
    return (p[0], p[2])


# ---------- Pieza ----------

def build_module(edge_offset=0.0):
    mesh = kit.PieceMesh(CONTRACT["objects"]["FloorWetModule"]["materials"])
    kit.floor_panels(mesh, WIDTH, M, JOINTS_X, JOINTS_Z, HALF, BEVEL, DEPTH, "M_FloorWetPanel", panel_mask, floor_uv)
    zs = kit.steps(0.0, M, 1.0)
    mesh.part(light_mask, floor_uv)
    kit.box(mesh, EDGE_X[0] + edge_offset, EDGE_X[1] + edge_offset, LIGHT_BOTTOM, LIGHT_TOP, 0.0, M,
            "M_FloorWetEdge", open_z0=True, open_z1=True, zs=zs)
    mesh.part(light_mask, floor_uv)
    kit.box(mesh, LANE_X[0], LANE_X[1], LIGHT_BOTTOM, LIGHT_TOP, LANE_Z[0], LANE_Z[1], "M_FloorWetLane",
            zs=kit.steps(LANE_Z[0], LANE_Z[1], 1.0))
    return mesh


def build(mats, root, collection):
    module = kit.mesh_object("FloorWetModule", build_module(), mats, root, collection, weighted=True)
    # Solo para las capturas: el mismo módulo con la luz del borde ya en su sitio (la del .glb va desde el borde). Fuera
    # de la raíz: no se exporta
    preview = kit.mesh_object("FloorWetPreview", build_module(kit.TRACK_HALF_WIDTH), mats, None, collection,
                              weighted=True)
    return {"FloorWetModule": module, "FloorWetPreview": preview}


MASKS = {
    ("FloorWetModule", "M_FloorWetPanel"): panel_mask,
    ("FloorWetModule", "M_FloorWetEdge"): light_mask,
    ("FloorWetModule", "M_FloorWetLane"): light_mask,
}


# ---------- Capturas ----------

def preview_colors(mats):
    kit.preview_color(mats["M_FloorWetPanel"], kit.hex_linear("#0C0F14"), roughness=0.36, metallic=0.3)
    kit.preview_color(mats["M_FloorWetEdge"], kit.hex_linear("#36E7FF"), emission=2.4)
    kit.preview_color(mats["M_FloorWetLane"], kit.hex_linear("#245BFF"), emission=1.6)


def preview_set(objs):
    obj = objs["FloorWetPreview"]
    return kit.preview_run(obj, M, 0.0, False) + kit.preview_run(obj, M, 0.0, True), []


def previews(scene, out, objs, mats):
    details = [
        ("detail_joints", (8.0, 1.1, 16.5), (10.0, 0.0, 20.0), 35),
        ("detail_edge", (17.5, 1.0, 26.0), (19.9, 0.0, 30.0), 35),
    ]
    masks = [("masks_floor", (6.0, 3.0, 12.0), (10.0, 0.0, 22.0), 50)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, floor="floor_wet", details=details,
                                 mask_shots=masks, mask_materials=list(mats.values()))


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
