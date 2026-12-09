# Barrera B · Paneles claros (spec docs/circuito-suelo-pianos-barrera.md, 4).
#
# Uso: art/blender/kit/run_kit.ps1 barrier_panels
#
# BarrierPanelsModule (continua, anclaje Borde, módulo de 4 m, los dos lados): perfil (x desde el borde, y) con la cara
# interior en x = 0,5 (20,5 m del eje, donde está la colisión). Dos niveles (decisión del usuario en la etapa 3): el de
# abajo, de 0 a 1,42, acaba en el bisel con la franja y la junta entre niveles; el de arriba, de 1,56 a 2,96, acaba en
# otra junta igual (sin franja) y el labio:
# (0,5; 0) → (0,5; 1,25) → (0,58; 1,42) → (0,58; 1,50) → (0,5; 1,56) → (0,5; 2,66) → (0,58; 2,80) → (0,58; 2,88) →
# (0,5; 2,92) → (0,53; 2,95) → (0,95; 2,96) → (1,05; 2,88) → (1,05; 0). Sin más luces arriba. Junta en cada extremo del módulo
# (ranura de 2 cm y 8 mm de hondo con bisel, más oscura: G), 4 tornillos por junta (a 8 cm de ella, a 0,31 y 1,69 m por
# el perfil desde abajo, en cada nivel), franja azul enrasada en el bisel de la junta y el punto de luz L_BarrierGlow (uno de
# cada 6 módulos: cada 24 m).
# BarrierPanels (puntual): un chevron >> de curva, que se pinta sobre la cara interior (va a 1,5 cm de ella). Lo coloca
# la disposición de chevrons por CurveWarnings (etapa 2); por las dos caras, para servir en las dos barreras.
import math
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

INFO = {
    "id": "barrier_panels",
    "anchor": "edge",
    "module_length": 4.0,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
}
M = INFO["module_length"]

CONTRACT = {
    "piece": "BarrierPanels",
    "objects": {
        "BarrierPanelsModule": {"role": "module", "kind": "continuous",
                                "materials": ["M_BarrierPanelsPanel", "M_BarrierPanelsStripe"]},
        "BarrierPanels": {"role": "point", "kind": "point", "materials": ["M_BarrierPanelsChevron"]},
    },
    "lights": {"L_BarrierGlow": "BarrierPanelsModule"},
    "fx": {},
}

# ---------- Medidas (m) ----------

FACE = 0.5
BACK = 1.05
TOP = 2.96                         # labio del segundo nivel
# Junta entre niveles: del bisel (0,58; 1,42) sube recta hasta 1,50 y vuelve a la cara en 1,56
JOINT_LOW, JOINT_HIGH = (0.58, 1.50), (FACE, 1.56)
# Junta de arriba: bisel de la cara, fondo y vuelta a la cara bajo el labio
UPPER_JOINT = [(FACE, 2.66), (0.58, 2.80), (0.58, 2.88), (FACE, 2.92), (0.53, 2.95)]   # y canto redondeado al labio
# Bisel de la cara al labio, de (0,5; 1,25) a (0,58; 1,42), y la franja dentro de él entre y = 1,30 y 1,38
BEVEL_FROM, BEVEL_TO = (FACE, 1.25), (0.58, 1.42)


def on_bevel(y):
    t = (y - BEVEL_FROM[1]) / (BEVEL_TO[1] - BEVEL_FROM[1])
    return (BEVEL_FROM[0] + t * (BEVEL_TO[0] - BEVEL_FROM[0]), y)


STRIPE = (on_bevel(1.30), on_bevel(1.38))
DIRT = 0.15                        # suciedad (G) en los 15 cm de abajo
WEAR_FROM, WEAR_SPAN = 2.90, 0.06  # desgaste (R) del labio: de 0 en y = 2,90 a 1 en 2,96
LEVEL_JOINTS = ((1.40, 1.58), (2.78, 2.90))   # suciedad (G) en las juntas
# Perfil de abajo arriba por la cara, el labio y la espalda (y = 0,15 y 1,25 en la espalda: guardas de las máscaras)
PROFILE = [(FACE, 0.0), (FACE, DIRT), (FACE, 1.25), STRIPE[0], STRIPE[1], BEVEL_TO, JOINT_LOW, JOINT_HIGH,
           *UPPER_JOINT, (0.95, TOP), (BACK, 2.88), (BACK, 2.73), (BACK, DIRT), (BACK, 0.0)]
# Recorrido con la normal hacia fuera (a la derecha del avance): de la espalda abajo a la cara abajo
WALK = list(reversed(PROFILE))
STRIPE_SEG = WALK.index(STRIPE[1])          # tramo de la franja: de STRIPE[1] a STRIPE[0]

JOINT_HALF = 0.01                  # ranura de 2 cm
JOINT_BEVEL = 0.015
JOINT_DEPTH = 0.008
GUARD = 0.001
ROW = 0.5
BOLT_RADIUS = 0.04
BOLT_HEIGHT = 0.01
BOLT_SINK = 0.003
BOLT_FROM_JOINT = 0.08
BOLT_ARC = (0.31, 1.13, 1.82, 2.55)   # por el perfil, desde abajo: dos por nivel
BEVEL = 0.008

LIGHT = (0.4, 1.34, 2.0)           # L_BarrierGlow
LIGHT_EVERY = 6                    # una cada 24 m por lado (decisión del usuario en la etapa 3: eran 12 m)

CHEVRON_X = 0.005                  # semigrueso de la placa del chevron
CHEVRON_CENTERS = (-0.45, 0.45)    # los dos > de cada chevron, en z
CHEVRON_ARMS = (((-0.45, 1.02), (0.25, 0.66)), ((0.25, 0.66), (-0.45, 0.30)))   # (z, y)
CHEVRON_HALF = 0.13                # medio grueso de cada brazo (la maqueta: ± 0,13)


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def joint_distance(z):
    return min(z, M - z)


def in_joint(p):
    return joint_distance(p[2]) <= JOINT_HALF + JOINT_BEVEL + 1e-6


def panel_mask(p):
    joint = in_joint(p)
    r = max(kit.clamp01((p[1] - WEAR_FROM) / WEAR_SPAN), 0.6 if joint else 0.0)
    g = max(kit.clamp01(1.0 - p[1] / DIRT), 1.0 if joint else 0.0)
    for lo, hi in LEVEL_JOINTS:
        if lo <= p[1] <= hi and p[0] < BACK - 0.01:
            g = max(g, 0.8)
    return (r, g, 0.0, 0.0)


def bolt_mask(p):
    return (0.5, 0.0, 0.0, 0.0)


def light_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


# UV: (m por el perfil desde abajo, z), como la maqueta
ARC = [0.0]
for _i in range(1, len(PROFILE)):
    ARC.append(ARC[-1] + math.dist(PROFILE[_i - 1], PROFILE[_i]))


def arc_at(x, y):
    best = None
    for i in range(len(PROFILE) - 1):
        (ax, ay), (bx, by) = PROFILE[i], PROFILE[i + 1]
        dx, dy = bx - ax, by - ay
        t = kit.clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy))
        d = math.hypot(ax + t * dx - x, ay + t * dy - y)
        if best is None or d < best[0]:
            best = (d, ARC[i] + t * math.hypot(dx, dy))
    return best[1]


def barrier_uv(p):
    return (arc_at(p[0], p[1]), p[2])


INFO["uv_from_position"] = {"BarrierPanelsModule": barrier_uv}


def point_on_profile(arc):
    for i in range(len(PROFILE) - 1):
        if ARC[i + 1] >= arc:
            t = (arc - ARC[i]) / (ARC[i + 1] - ARC[i])
            (ax, ay), (bx, by) = PROFILE[i], PROFILE[i + 1]
            n = (-(by - ay), bx - ax)            # normal hacia la pista (subiendo por la cara, a la izquierda)
            length = math.hypot(*n)
            return (ax + t * (bx - ax), ay + t * (by - ay)), (n[0] / length, n[1] / length)
    raise RuntimeError(f"{arc} m se sale del perfil")


# ---------- Pieza ----------

def build_module():
    mesh = kit.PieceMesh(CONTRACT["objects"]["BarrierPanelsModule"]["materials"])
    miters = kit.profile_miters(WALK)
    edge = JOINT_HALF + JOINT_BEVEL
    zs = kit.uniq([0.0, JOINT_HALF, edge, edge + GUARD, M - edge - GUARD, M - edge, M - JOINT_HALF, M]
                  + kit.steps(0.0, M, ROW))

    def at(i, z):
        d = JOINT_DEPTH * kit.groove(joint_distance(z), JOINT_HALF, JOINT_BEVEL)
        (x, y), (mx, my) = WALK[i], miters[i]
        return (x - mx * d, y - my * d, z)

    # Panel por la espalda y el labio, franja, y panel por la cara (tres partes: la franja con arista viva)
    for seg_from, seg_to, mask, material in ((0, STRIPE_SEG, panel_mask, "M_BarrierPanelsPanel"),
                                             (STRIPE_SEG, STRIPE_SEG + 1, light_mask, "M_BarrierPanelsStripe"),
                                             (STRIPE_SEG + 1, len(WALK) - 1, panel_mask, "M_BarrierPanelsPanel")):
        mesh.part(mask, barrier_uv)
        for r in range(len(zs) - 1):
            z0, z1 = zs[r], zs[r + 1]
            for i in range(seg_from, seg_to):
                mesh.face([at(i, z0), at(i + 1, z0), at(i + 1, z1), at(i, z1)], material)

    # Tornillos: 2 a cada lado de la junta, que está en los extremos del módulo
    for arc in BOLT_ARC:
        (x, y), (nx, ny) = point_on_profile(arc)
        for z in (BOLT_FROM_JOINT, M - BOLT_FROM_JOINT):
            mesh.part(bolt_mask, barrier_uv)
            base = (x - nx * BOLT_SINK, y - ny * BOLT_SINK, z)
            kit.oriented_cylinder(mesh, base, (nx, ny, 0.0), BOLT_RADIUS, BOLT_HEIGHT + BOLT_SINK, 16,
                                  "M_BarrierPanelsPanel")
    return mesh


def build_chevron():
    mesh = kit.PieceMesh(CONTRACT["objects"]["BarrierPanels"]["materials"])
    mesh.part(light_mask, lambda p: (p[2], p[1]))
    for zc in CHEVRON_CENTERS:
        for (za, ya), (zb, yb) in CHEVRON_ARMS:
            dz, dy = zb - za, yb - ya
            length = math.hypot(dz, dy)
            pz, py = -dy / length * CHEVRON_HALF, dz / length * CHEVRON_HALF
            quad = [(zc + za - pz, ya - py), (zc + zb - pz, yb - py), (zc + zb + pz, yb + py), (zc + za + pz, ya + py)]
            # Placa fina con sus dos caras y sus cantos
            for x, toward in ((-CHEVRON_X, (-1, 0, 0)), (CHEVRON_X, (1, 0, 0))):
                kit.oriented_face(mesh, [(x, y, z) for z, y in quad], "M_BarrierPanelsChevron", toward)
            cz = sum(q[0] for q in quad) / 4
            cy = sum(q[1] for q in quad) / 4
            for k in range(4):
                (az, ay), (bz, by) = quad[k], quad[(k + 1) % 4]
                out = ((az + bz) * 0.5 - cz, (ay + by) * 0.5 - cy)
                kit.oriented_face(mesh, [(-CHEVRON_X, ay, az), (CHEVRON_X, ay, az), (CHEVRON_X, by, bz),
                                         (-CHEVRON_X, by, bz)], "M_BarrierPanelsChevron", (0.0, out[1], out[0]))
    return mesh


def build(mats, root, collection):
    module = kit.mesh_object("BarrierPanelsModule", build_module(), mats, root, collection, bevel=BEVEL)
    chevron = kit.mesh_object("BarrierPanels", build_chevron(), mats, root, collection)
    kit.point("L_BarrierGlow", module, collection, LIGHT, color="KitBarrierGlow", energy=8.0, range=16.0,
              every=LIGHT_EVERY)
    return {"BarrierPanelsModule": module, "BarrierPanels": chevron}


MASKS = {
    ("BarrierPanelsModule", "M_BarrierPanelsStripe"): light_mask,
    ("BarrierPanels", "M_BarrierPanelsChevron"): light_mask,
}


# ---------- Capturas ----------

def preview_colors(mats):
    kit.preview_color(mats["M_BarrierPanelsPanel"], kit.hex_linear("#808794"), roughness=0.42, metallic=0.35)
    kit.preview_color(mats["M_BarrierPanelsStripe"], kit.hex_linear("#3B6CFF"), emission=2.2)
    kit.preview_color(mats["M_BarrierPanelsChevron"], kit.hex_linear("#FF8A2A"), emission=1.5)


# Barrera en los dos lados; chevrons en la izquierda de z = 30 a 90 (la exterior de una curva a la derecha); luces
# reales en los puntos L_BarrierGlow (uno de cada 6 módulos)
def preview_set(objs):
    hw = kit.TRACK_HALF_WIDTH
    module = objs["BarrierPanelsModule"]
    placements = kit.preview_run(module, M, hw, False) + kit.preview_run(module, M, -hw, True)
    z = 30.0
    while z <= 90.0:
        placements.append((objs["BarrierPanels"], -(hw + 0.485 + CHEVRON_X), 0.0, z, False))
        z += 6.0
    lights = []
    color = kit.hex_linear("#4A7DFF")
    for k, z0 in enumerate(kit.steps(-20.0, 120.0, M)[:-1]):
        if k % LIGHT_EVERY == 0:
            for side in (-1, 1):
                lights.append(((side * (hw + LIGHT[0]), LIGHT[1], z0 + LIGHT[2]), color, 60.0))
    return placements, lights


def previews(scene, out, objs, mats):
    details = [
        ("detail_lip", (19.2, 3.4, 21.6), (20.7, 2.85, 24.0), 35),
        ("detail_level_joint", (19.2, 1.9, 21.6), (20.7, 1.45, 24.0), 35),
        ("detail_joint_bolts", (19.3, 1.0, 22.6), (20.5, 0.8, 24.0), 40),
        ("detail_chevrons", (-15.0, 1.6, 40.0), (-20.5, 0.7, 50.0), 40),
    ]
    masks = [("masks_barrier", (17.5, 1.4, 18.0), (20.6, 0.7, 26.0), 45)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, details=details, mask_shots=masks,
                                 mask_materials=list(mats.values()))


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
