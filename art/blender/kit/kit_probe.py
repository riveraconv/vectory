# Pieza de calibración del kit de circuito (spec docs/circuito-kit-base.md, 6). Solo para los circuitos de prueba:
# comprueba toda la cadena Blender → Godot (anclaje Borde, espejo, cierre de vuelta, puntuales, luces).
#
# Uso: art/blender/kit/run_kit.ps1 kit_probe
#   o: blender -b --factory-startup --python-exit-code 1 --python art/blender/kit/kit_probe.py -- --out <carpeta>
#   Con --drop <objeto o material> quita esa parte antes de comprobar el contrato (para ver que el script falla).
#
# KitProbeModule (continua, anclaje Borde, módulo de 4 m): tira fina pegada a la cara interior de la barrera
# (x = +0,5 desde el borde) de y = 0 a 1,48, adelantada 2 cm hacia la pista; marca emisiva cada 1 m y una más larga
# en cada junta de módulo, partida en dos mitades (una en cada extremo del módulo).
# KitProbe (puntual): poste de 3 m con un aro emisivo y el punto de luz L_probe arriba.
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

INFO = {
    "id": "kit_probe",
    "anchor": "edge",
    "module_length": 4.0,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
}
M = INFO["module_length"]

CONTRACT = {
    "piece": "KitProbe",
    "objects": {
        "KitProbeModule": {"role": "module", "kind": "continuous",
                           "materials": ["M_KitProbePanel", "M_KitProbeMark"]},
        "KitProbe": {"role": "point", "kind": "point",
                     "materials": ["M_KitProbeBase", "M_KitProbePost", "M_KitProbeRing"]},
    },
    "lights": {"L_probe": "KitProbe"},
    "fx": {},
}

# ---------- Medidas (m) ----------

FACE = 0.5 - 0.02          # cara de la tira: 2 cm por delante de la barrera (x = 0,5 desde el borde)
THICK = 0.02               # grosor de la tira
TOP = kit.BARRIER_HEIGHT   # 1,48: altura de la barrera B
MARK_DEPTH = 0.01          # las marcas sobresalen 1 cm de la tira
MARK_HALF = 0.03           # marcas de 6 cm de ancho
MARK_Y = (0.35, 1.05)      # marca de cada metro
JOINT_Y = (0.12, 1.36)     # marca de junta, más larga
JOINT_HALF = 0.04          # cada mitad de la marca de junta
STRIP_BEVEL = 0.004

POST_RADIUS = 0.09
POST_TOP = 3.0
BASE_HALF = 0.25
BASE_TOP = 0.06
RING_RADIUS = 0.13
RING_Y = (2.55, 2.67)
POST_BEVEL = 0.01
LIGHT_Y = 3.1


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def panel_mask(p):
    return (kit.clamp01((p[1] - 1.30) / 0.18), kit.clamp01(1.0 - p[1] / 0.45), 0.0, 0.0)


def mark_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def base_mask(p):
    return (0.5, 1.0, 0.0, 0.0)


def post_mask(p):
    return (kit.clamp01((p[1] - 2.75) / 0.25), kit.clamp01(1.0 - p[1] / 0.6), 0.0, 0.0)


def planar_uv(p):
    return (p[2], p[1])


def post_uv(p):
    return (p[0] + p[2], p[1])


# ---------- Piezas ----------

def build_module():
    mesh = kit.PieceMesh(CONTRACT["objects"]["KitProbeModule"]["materials"])
    ys = kit.steps(0.0, TOP, 0.185)
    zs = kit.steps(0.0, M, 0.25)
    # Perfil cerrado: cara hacia la pista (−x) de arriba abajo, canto inferior, cara trasera de abajo arriba y canto
    # superior. Con este sentido las normales quedan hacia fuera
    profile = [(FACE, y) for y in reversed(ys)] + [(FACE + THICK, y) for y in ys]
    mesh.part(panel_mask, planar_uv)
    kit.extrude(mesh, profile, zs, "M_KitProbePanel", closed=True)
    x0, x1 = FACE - MARK_DEPTH, FACE
    for zc in (0.5, 1.5, 2.5, 3.5):
        mesh.part(mark_mask, planar_uv)
        kit.box(mesh, x0, x1, MARK_Y[0], MARK_Y[1], zc - MARK_HALF, zc + MARK_HALF, "M_KitProbeMark")
    # Marca de junta: la mitad de z = 0 y la de z = M, sin tapa en la junta (las dos mitades se tocan al doblar)
    mesh.part(mark_mask, planar_uv)
    kit.box(mesh, x0, x1, JOINT_Y[0], JOINT_Y[1], 0.0, JOINT_HALF, "M_KitProbeMark", open_z0=True)
    mesh.part(mark_mask, planar_uv)
    kit.box(mesh, x0, x1, JOINT_Y[0], JOINT_Y[1], M - JOINT_HALF, M, "M_KitProbeMark", open_z1=True)
    return mesh


def build_post():
    mesh = kit.PieceMesh(CONTRACT["objects"]["KitProbe"]["materials"])
    mesh.part(base_mask, post_uv)
    kit.box(mesh, -BASE_HALF, BASE_HALF, 0.0, BASE_TOP, -BASE_HALF, BASE_HALF, "M_KitProbeBase")
    mesh.part(post_mask, post_uv)
    kit.cylinder(mesh, POST_RADIUS, BASE_TOP, POST_TOP, 32, "M_KitProbePost", cap_bottom=False)
    mesh.part(mark_mask, post_uv)
    kit.cylinder(mesh, RING_RADIUS, RING_Y[0], RING_Y[1], 32, "M_KitProbeRing")
    return mesh


def build(mats, root, collection):
    module = kit.mesh_object("KitProbeModule", build_module(), mats, root, collection, bevel=STRIP_BEVEL)
    post = kit.mesh_object("KitProbe", build_post(), mats, root, collection, bevel=POST_BEVEL)
    kit.point("L_probe", post, collection, (0.0, LIGHT_Y, 0.0), color="Cyan", energy=1.0, range=8.0)
    return {"KitProbeModule": module, "KitProbe": post}


# Lo que tiene que llegar a Godot en la máscara (se comprueba sobre el .glb)
MASKS = {
    ("KitProbeModule", "M_KitProbePanel"): panel_mask,
    ("KitProbeModule", "M_KitProbeMark"): mark_mask,
    ("KitProbe", "M_KitProbeBase"): base_mask,
    ("KitProbe", "M_KitProbePost"): post_mask,
    ("KitProbe", "M_KitProbeRing"): mark_mask,
}


# ---------- Capturas ----------

def previews(scene, out, objs, mats):
    kit.preview_color(mats["M_KitProbePanel"], (0.50, 0.52, 0.56), roughness=0.45)
    kit.preview_color(mats["M_KitProbeMark"], (0.03, 0.75, 1.0), emission=4.0)
    kit.preview_color(mats["M_KitProbeBase"], (0.08, 0.085, 0.10), roughness=0.7)
    kit.preview_color(mats["M_KitProbePost"], (0.62, 0.64, 0.68), roughness=0.3, metallic=1.0)
    kit.preview_color(mats["M_KitProbeRing"], (0.03, 0.75, 1.0), emission=5.0)

    hw = kit.TRACK_HALF_WIDTH
    placements = []
    z = -20.0
    while z < 120.0:
        placements.append((objs["KitProbeModule"], hw, 0.0, z, False))    # derecha: x' = 20 + x
        placements.append((objs["KitProbeModule"], -hw, 0.0, z, True))    # izquierda, reflejada: x' = −20 − x
        z += M
    posts = (20.0, 60.0)
    for zp in posts:
        placements.append((objs["KitProbe"], 22.0, 0.0, zp, False))
    lights = [((22.0, LIGHT_Y, zp), (0.04, 0.8, 1.0), 300.0) for zp in posts]
    # De cerca, para ver biseles y weighted normals: remate del poste con el aro, base y canto de la tira
    details = [
        ("detail_post_top", (21.45, 3.25, 19.35), (22.0, 2.75, 20.0), 32),
        ("detail_post_base", (21.2, 0.45, 19.2), (22.0, 0.05, 20.0), 40),
        ("detail_strip", (19.6, 1.75, 18.6), (20.48, 1.3, 20.6), 35),
    ]
    masks = [
        ("masks_post", (21.4, 1.9, 17.4), (22.0, 1.5, 20.0), 70),
        ("masks_strip", (18.4, 1.0, 17.0), (20.5, 0.75, 22.0), 50),
    ]
    return kit.render_previews(scene, out, INFO["id"], list(objs.values()), placements, lights,
                               details=details, mask_shots=masks, mask_materials=list(mats.values()))


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
