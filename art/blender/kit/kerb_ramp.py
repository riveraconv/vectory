# Pianos A · Rampa biselada (spec docs/circuito-suelo-pianos-barrera.md, 5.1).
#
# Uso: art/blender/kit/run_kit.ps1 kerb_ramp
#
# KerbRampModule (por tramos, anclaje Borde, módulo de 5 m = 2 placas): dentro de la pista, de 17,2 a 19,9 m del eje.
# Perfil (x desde el borde, y): (−2,8; 0) → (−2,68; 0,07) → (−0,38; 0,13) → (−0,1; 0). Placa naranja de z = 0 a 2,5 y
# grafito de 2,5 a 5; junta de luz de 0,14 m a lo largo entre placa y placa (a 6 mm, siguiendo el perfil): entera en
# z = 2,5 y en dos mitades en los extremos del módulo. Tapas de 0,5 m que bajan el perfil a 0 a lo largo de s: la de
# entrada en grafito (el tramo empieza en naranja) y la de salida en naranja (acaba en grafito), con su media junta.
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

CAP = 0.5

INFO = {
    "id": "kerb_ramp",
    "anchor": "edge",
    "module_length": 5.0,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
}
M = INFO["module_length"]

MATERIALS = ["M_KerbRampOrange", "M_KerbRampGraphite", "M_KerbRampJoint"]
CONTRACT = {
    "piece": "KerbRamp",
    "objects": {
        "KerbRampModule": {"role": "module", "kind": "spans", "materials": MATERIALS,
                           "seam_groups": [["M_KerbRampOrange", "M_KerbRampGraphite"]]},
        "KerbRampCapIn": {"role": "capIn", "kind": "spans", "length": CAP,
                          "materials": ["M_KerbRampGraphite", "M_KerbRampJoint"]},
        "KerbRampCapOut": {"role": "capOut", "kind": "spans", "length": CAP,
                           "materials": ["M_KerbRampOrange", "M_KerbRampJoint"]},
    },
    "lights": {},
    "fx": {},
}

# ---------- Medidas (m) ----------

# Recorrido de fuera hacia dentro: así la normal (a la derecha del avance) sale hacia arriba. El punto en −2,38 es la
# guarda del desgaste del bisel de dentro
PROFILE = [(-0.1, 0.0), (-0.38, 0.13), (-2.38, 0.13 + (2.0 / 2.3) * -0.06), (-2.68, 0.07), (-2.8, 0.0)]
PLATE = 2.5
JOINT_HALF = 0.07                  # junta de 0,14 m
JOINT_LIFT = 0.006
WEAR_X = (-2.38, 0.3)              # R: 0 en −2,38, 1 desde −2,68 hacia dentro
ROW = 0.5
BEVEL = 0.01
BEVEL_ANGLE = 20.0                 # los cantos del perfil doblan 26° y 29°


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def plate_mask(p):
    return (kit.clamp01((WEAR_X[0] - p[0]) / WEAR_X[1]), 0.0, 0.0, 0.0)


def joint_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def kerb_uv(p):
    return (p[0], p[2])


INFO["uv_from_position"] = {name: kerb_uv for name in CONTRACT["objects"]}


# ---------- Pieza ----------

def scaled(t):
    return [(x, y * t) for x, y in PROFILE]


# Superficie del perfil de z0 a z1, con el alto escalado por t(z) (1 en los módulos; de 0 a 1 en las tapas)
def ramp(mesh, z0, z1, material, t=lambda z: 1.0, lift=0.0, step=ROW):
    zs = kit.steps(z0, z1, step)
    for k in range(len(zs) - 1):
        a, b = zs[k], zs[k + 1]
        pa, pb = scaled(t(a)), scaled(t(b))
        for i in range(len(PROFILE) - 1):
            mesh.face([(pa[i][0], pa[i][1] + lift, a), (pa[i + 1][0], pa[i + 1][1] + lift, a),
                       (pb[i + 1][0], pb[i + 1][1] + lift, b), (pb[i][0], pb[i][1] + lift, b)], material)


# Junta de luz de z0 a z1: la cara de arriba (perfil + 6 mm) y las caras de los extremos que no son junta de módulo
def joint(mesh, z0, z1, t=lambda z: 1.0, close0=True, close1=True):
    mesh.part(joint_mask, kerb_uv)
    ramp(mesh, z0, z1, "M_KerbRampJoint", t, lift=JOINT_LIFT, step=z1 - z0)
    for z, close, toward in ((z0, close0, (0, 0, -1)), (z1, close1, (0, 0, 1))):
        if not close:
            continue
        p = scaled(t(z))
        for i in range(len(p) - 1):
            a, b = p[i], p[i + 1]
            kit.oriented_face(mesh, [(a[0], a[1], z), (b[0], b[1], z), (b[0], b[1] + JOINT_LIFT, z),
                                     (a[0], a[1] + JOINT_LIFT, z)], "M_KerbRampJoint", toward)


def build_module():
    mesh = kit.PieceMesh(MATERIALS)
    mesh.part(plate_mask, kerb_uv)
    ramp(mesh, 0.0, PLATE, "M_KerbRampOrange")
    mesh.part(plate_mask, kerb_uv)
    ramp(mesh, PLATE, M, "M_KerbRampGraphite")
    joint(mesh, 0.0, JOINT_HALF, close0=False)
    joint(mesh, PLATE - JOINT_HALF, PLATE + JOINT_HALF)
    joint(mesh, M - JOINT_HALF, M, close1=False)
    return mesh


def build_cap_in():
    def t(z):
        return z / CAP
    mesh = kit.PieceMesh(CONTRACT["objects"]["KerbRampCapIn"]["materials"])
    mesh.part(plate_mask, kerb_uv)
    ramp(mesh, 0.0, CAP, "M_KerbRampGraphite", t, step=0.1)
    joint(mesh, CAP - JOINT_HALF, CAP, t, close1=False)
    return mesh


def build_cap_out():
    def t(z):
        return 1.0 - z / CAP
    mesh = kit.PieceMesh(CONTRACT["objects"]["KerbRampCapOut"]["materials"])
    mesh.part(plate_mask, kerb_uv)
    ramp(mesh, 0.0, CAP, "M_KerbRampOrange", t, step=0.1)
    joint(mesh, 0.0, JOINT_HALF, t, close0=False)
    return mesh


def build(mats, root, collection):
    def obj(name, data):
        return kit.mesh_object(name, data, mats, root, collection, bevel=BEVEL, bevel_angle=BEVEL_ANGLE)
    return {"KerbRampModule": obj("KerbRampModule", build_module()),
            "KerbRampCapIn": obj("KerbRampCapIn", build_cap_in()),
            "KerbRampCapOut": obj("KerbRampCapOut", build_cap_out())}


MASKS = {
    ("KerbRampModule", "M_KerbRampOrange"): plate_mask,
    ("KerbRampModule", "M_KerbRampGraphite"): plate_mask,
    ("KerbRampModule", "M_KerbRampJoint"): joint_mask,
    ("KerbRampCapIn", "M_KerbRampGraphite"): plate_mask,
    ("KerbRampCapIn", "M_KerbRampJoint"): joint_mask,
    ("KerbRampCapOut", "M_KerbRampOrange"): plate_mask,
    ("KerbRampCapOut", "M_KerbRampJoint"): joint_mask,
}


# ---------- Capturas ----------

def preview_colors(mats):
    kit.preview_color(mats["M_KerbRampOrange"], kit.hex_linear("#FF6A10"), roughness=0.3, metallic=0.05)
    kit.preview_color(mats["M_KerbRampGraphite"], kit.hex_linear("#1B1E24"), roughness=0.35, metallic=0.5)
    kit.preview_color(mats["M_KerbRampJoint"], kit.hex_linear("#FF9D32"), emission=0.9)


# Tramo de piano del lado derecho de z = 20 a 70 (10 módulos) con sus tapas, y uno del izquierdo de 85 a 110
def preview_set(objs):
    hw = kit.TRACK_HALF_WIDTH
    out = []
    for side, a, b in ((1, 20.0, 70.0), (-1, 85.0, 110.0)):
        x, mirror = side * hw, side < 0
        out.append((objs["KerbRampCapIn"], x, 0.0, a - CAP, mirror))
        z = a
        while z < b - 1e-6:
            out.append((objs["KerbRampModule"], x, 0.0, z, mirror))
            z += M
        out.append((objs["KerbRampCapOut"], x, 0.0, b, mirror))
    return out, []


def previews(scene, out, objs, mats):
    details = [
        ("detail_kerb", (15.2, 0.9, 17.0), (18.6, 0.05, 22.0), 40),
        ("detail_kerb_joint", (17.2, 0.5, 28.6), (18.8, 0.08, 30.0), 30),
    ]
    masks = [("masks_kerb", (15.0, 1.6, 14.0), (18.6, 0.0, 24.0), 45)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, details=details, mask_shots=masks,
                                 mask_materials=list(mats.values()))


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
