# Losa de la pista: canto y bajos (spec docs/circuito-suelo-pianos-barrera.md, 3.5). Igual con los dos suelos.
#
# Uso: art/blender/kit/run_kit.ps1 track_slab
#
# TrackSlabModule (continua, anclaje Eje, módulo de 10 m): medio perfil, de x = 0 hacia fuera; se coloca en los dos
# lados (el izquierdo es su reflejo), así la losa se cierra por debajo en el eje. Perfil (x, y):
# (21,6; 0) → (21,6; −1,5) → (18,6; −2,1) → (0; −2,1), con la línea de luz naranja en la cara de fuera, enrasada, de
# y = −0,55 a −0,70. Sin haces de anclaje (esperan a escenografia, v1.1).
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

INFO = {
    "id": "track_slab",
    "anchor": "axis",
    "module_length": 10.0,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
}
M = INFO["module_length"]

CONTRACT = {
    "piece": "TrackSlab",
    "objects": {
        "TrackSlabModule": {"role": "module", "kind": "continuous",
                            "materials": ["M_TrackSlabBody", "M_TrackSlabLight"]},
    },
    "lights": {},
    "fx": {},
}

# ---------- Medidas (m) ----------

OUTER = 21.6               # canto: 0,55 m por fuera de la barrera
EDGE_BOTTOM = -1.5         # arista de abajo del canto
UNDER_X = 18.6             # donde el bajo deja de subir
BOTTOM = -2.1
LIGHT_Y = (-0.70, -0.55)   # línea de luz en la cara de fuera
WEAR_DEPTH = 0.15          # desgaste (R) en la arista de arriba
BEVEL = 0.02


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def body_mask(p):
    return (kit.clamp01(1.0 + p[1] / WEAR_DEPTH), 0.0, 0.0, 0.0)


def light_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def slab_uv(p):
    return (p[2], p[0] - p[1])


INFO["uv_from_position"] = {"TrackSlabModule": slab_uv}


# ---------- Pieza ----------

def build_module():
    mesh = kit.PieceMesh(CONTRACT["objects"]["TrackSlabModule"]["materials"])
    zs = kit.steps(0.0, M, 1.0)
    # Recorrido con la normal hacia fuera (a la derecha del avance): bajo, canto y cara de fuera de abajo arriba
    lower = [(0.0, BOTTOM), (UNDER_X, BOTTOM), (OUTER, EDGE_BOTTOM), (OUTER, LIGHT_Y[0])]
    upper = [(OUTER, LIGHT_Y[1]), (OUTER, -WEAR_DEPTH), (OUTER, 0.0)]
    mesh.part(body_mask, slab_uv)
    kit.extrude(mesh, lower, zs, "M_TrackSlabBody")
    mesh.part(body_mask, slab_uv)
    kit.extrude(mesh, upper, zs, "M_TrackSlabBody")
    mesh.part(light_mask, slab_uv)
    kit.extrude(mesh, [(OUTER, LIGHT_Y[0]), (OUTER, LIGHT_Y[1])], zs, "M_TrackSlabLight")
    return mesh


def build(mats, root, collection):
    module = kit.mesh_object("TrackSlabModule", build_module(), mats, root, collection, bevel=BEVEL)
    return {"TrackSlabModule": module}


MASKS = {
    ("TrackSlabModule", "M_TrackSlabBody"): body_mask,
    ("TrackSlabModule", "M_TrackSlabLight"): light_mask,
}


# ---------- Capturas ----------

def preview_colors(mats):
    kit.preview_color(mats["M_TrackSlabBody"], kit.hex_linear("#0B0D11"), roughness=0.55, metallic=0.7)
    kit.preview_color(mats["M_TrackSlabLight"], kit.hex_linear("#FF9D32"), emission=1.4)


def preview_set(objs):
    obj = objs["TrackSlabModule"]
    return kit.preview_run(obj, M, 0.0, False) + kit.preview_run(obj, M, 0.0, True), []


def previews(scene, out, objs, mats):
    details = [
        ("detail_edge", (24.5, 0.6, 14.0), (21.6, -1.0, 22.0), 40),
        ("detail_under", (26.0, -5.0, 10.0), (15.0, -2.0, 30.0), 55),
    ]
    masks = [("masks_edge", (25.0, 0.2, 12.0), (21.6, -0.8, 24.0), 45)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, details=details, mask_shots=masks,
                                 mask_materials=list(mats.values()))


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
