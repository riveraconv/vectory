# Checkpoints · J Pórtico de autopista (spec docs/circuito-meta-salida.md, 6.1 y 6.6; ficha
# designs/pieza-checkpoint.html): uno por checkpoint, vertical, centrado en el eje de la pista.
#
# Uso: art/blender/kit/run_kit.ps1 checkpoint_gantry
#   Con --drop <objeto o material> quita esa parte antes de comprobar el contrato (para ver que el script falla).
#
# CheckpointGantry (puntual): dos columnas en H de 1,2 m en x = ±23 (de y = −6,5 a 13,5, con placa base de 8 pernos),
# celosía de dos planos (z = ±1,1) con cordones en tubo hueco a y = 13,2 y 11,4, diagonales cada 2,75 m y cartelas con
# tornillos, pasarela de rejilla con barandilla, línea de luz cian en el cordón inferior por la cara de llegada y tres
# carteles con pantalla por las dos caras (marco, visera, tirantes y dos focos cada uno). Las pantallas son tres
# materiales (M_GantryScreenL / C / R): cada una lleva su contenido. Escalerilla en la columna derecha.
#
# Coordenadas del kit: x lateral (+ a la derecha de la marcha), y altura, z avance: la cara de llegada es −z (la spec
# mide con z hacia atrás; aquí va con el signo cambiado). Pantallas: UV de 0 a 1 en la cara, u de izquierda a derecha y
# v de arriba abajo, vistas desde delante de esa cara. Luces (M_GantryLight): UV = (brillo, ola).
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402
from mathutils import Matrix  # noqa: E402

INFO = {
    "id": "checkpoint_gantry",
    "anchor": "axis",
    "module_length": None,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
}

MATERIALS = ["M_GantryStructure", "M_GantryTrim", "M_GantryGrate", "M_GantryLight", "M_GantryScreenL",
             "M_GantryScreenC", "M_GantryScreenR"]

CONTRACT = {
    "piece": "CheckpointGantry",
    "objects": {
        "CheckpointGantry": {"role": "point", "kind": "point", "material_prefixes": ["M_Gantry"],
                             "materials": MATERIALS},
    },
    "lights": {"L_gantry": "CheckpointGantry"},
    "fx": {"FX_cross_center": "CheckpointGantry"},
}

# ---------- Medidas (m) ----------

COL_X = 23.0
COL_Y = (-6.5, 13.5)
COL_W = 1.2                  # perfil en H de 1,2 m
COL_FLANGE, COL_WEB = 0.05, 0.04
BASE_PLATE = (1.6, 0.05)     # placa base de 1,6 × 1,6 m, 8 pernos
TOP_PLATE = (1.4, 0.05)
PLANE_Z = 1.1                # planos de la celosía
CHORD_Y = (11.4, 13.2)       # cordón inferior y superior
CHORD = 0.35
CHORD_WALL = 0.012
DIAG = 0.14
DIAG_WALL = 0.008
DIAG_STEP = 2.75             # 16 vanos de −22 a 22
DIAG_X0 = -22.0
TIE_STEP = 5.5               # travesaños entre planos
HEAD_Z = 1.35                # cabezal de cada columna, de z = −1,35 a 1,35
GUSSET = (0.45, 0.015)
WALK_Y = 13.4                # pasarela de rejilla (2,2 m) y barandilla de 1,1 m
WALK_X = COL_X - COL_W / 2   # entre las alas de dentro de las columnas
LINE = (11.25, 0.08, 0.06)   # línea de luz: centro y, alto y grueso
LINE_BRIGHT = 1.0
LENS_BRIGHT = 1.6
SIGN_Y = 9.6
SIGN_H, SIGN_D = 3.2, 0.4    # caja de (ancho + 0,4) × 3,2 × 0,4
SCREEN_H = 2.8
SIGNS = ((-14.5, 11.0, "M_GantryScreenL"), (0.0, 14.0, "M_GantryScreenC"), (14.5, 11.0, "M_GantryScreenR"))
FRAME = (0.14, 0.03)         # marco: ancho de la moldura y lo que sobresale (la pantalla queda 3 cm dentro)
VISOR = (0.04, 0.5, 0.25)    # visera: grueso, vuelo y caída (rad)
LAMP_Z = 1.45                # focos en el borde de la pasarela por la cara de llegada

BIG_BEVEL, PROFILE_BEVEL, SMALL_BEVEL = 0.03, 0.015, 0.008   # 2.5

TIES = [DIAG_X0 + k * TIE_STEP for k in range(9)]


# x de los dos tirantes de cada cartel (±ancho/3); si cae a menos de 30 cm de un travesaño, va a ese travesaño
def hanger_x(bx, w, s):
    x = bx + s * w / 3
    near = min(TIES, key=lambda t: abs(t - x))
    return near if abs(near - x) < 0.3 else x


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def low_dirt(y, top=3.0):
    return kit.clamp01(1.0 - y / top)


def structure_mask(p):
    return (0.2, max(0.15, low_dirt(p[1])), 0.0, 0.0)


def trim_mask(p):
    return (0.3, max(0.25, low_dirt(p[1])), 0.0, 0.0)


def hand_mask(p):            # escalerilla y pasamanos: zonas de paso de manos
    return (0.8, max(0.2, low_dirt(p[1])), 0.0, 0.0)


def light_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def planar_uv(p):
    return (p[0] + p[2], p[1])


def light_uv(brightness, wave=0.0):
    return lambda p: (brightness, wave)


# ---------- Piezas ----------

def build_big(m):
    mesh = kit.PieceMesh(m)
    # Cajas de los carteles
    for bx, w, _ in SIGNS:
        mesh.part(structure_mask, planar_uv)
        kit.box(mesh, bx - w / 2 - 0.2, bx + w / 2 + 0.2, SIGN_Y - SIGN_H / 2, SIGN_Y + SIGN_H / 2, -SIGN_D / 2,
                SIGN_D / 2, "M_GantryStructure")
    # Placas base y de remate de las columnas
    for sx in (-1.0, 1.0):
        x = sx * COL_X
        mesh.part(structure_mask, planar_uv)
        h = BASE_PLATE[0] / 2
        kit.box(mesh, x - h, x + h, COL_Y[0], COL_Y[0] + BASE_PLATE[1], -h, h, "M_GantryStructure")
        mesh.part(structure_mask, planar_uv)
        h = TOP_PLATE[0] / 2
        kit.box(mesh, x - h, x + h, COL_Y[1], COL_Y[1] + TOP_PLATE[1], -h, h, "M_GantryStructure")
    return mesh


def build_profiles(m):
    mesh = kit.PieceMesh(m)
    for sx in (-1.0, 1.0):
        x = sx * COL_X
        mesh.part(trim_mask, planar_uv)
        kit.h_beam(mesh, (x, COL_Y[0] + BASE_PLATE[1], 0.0), (x, COL_Y[1], 0.0), COL_W, COL_FLANGE, COL_WEB,
                   "M_GantryTrim")
        # Cabezal: dos vigas a lo largo de z a la altura de los cordones, donde apoyan los dos planos
        for y in CHORD_Y:
            mesh.part(structure_mask, planar_uv)
            kit.hollow_tube(mesh, (x, y, -HEAD_Z), (x, y, HEAD_Z), CHORD, CHORD, CHORD_WALL, "M_GantryStructure")
    hx = COL_X - CHORD / 2
    for z in (-PLANE_Z, PLANE_Z):
        for y in CHORD_Y:
            mesh.part(structure_mask, planar_uv)
            kit.hollow_tube(mesh, (-hx, y, z), (hx, y, z), CHORD, CHORD, CHORD_WALL, "M_GantryStructure")
        # Diagonales alternas entre las caras de los cordones
        lo, hi = CHORD_Y[0] + CHORD / 2, CHORD_Y[1] - CHORD / 2
        for k in range(16):
            x0 = DIAG_X0 + k * DIAG_STEP
            a, b = (x0, lo if k % 2 == 0 else hi, z), (x0 + DIAG_STEP, hi if k % 2 == 0 else lo, z)
            mesh.part(trim_mask, planar_uv)
            kit.hollow_tube(mesh, a, b, DIAG, DIAG, DIAG_WALL, "M_GantryTrim", up=(0.0, 0.0, 1.0))
    # Travesaños entre los dos planos, arriba y abajo, y los de los tirantes de los carteles
    hangers = [hanger_x(bx, w, s) for bx, w, _ in SIGNS for s in (-1, 1)]
    for x in TIES:
        for y in CHORD_Y:
            mesh.part(trim_mask, planar_uv)
            kit.hollow_tube(mesh, (x, y, -PLANE_Z + CHORD / 2), (x, y, PLANE_Z - CHORD / 2), DIAG, DIAG, DIAG_WALL,
                            "M_GantryTrim")
    for x in hangers:
        if x in TIES:
            continue
        mesh.part(trim_mask, planar_uv)
        kit.hollow_tube(mesh, (x, CHORD_Y[0], -PLANE_Z + CHORD / 2), (x, CHORD_Y[0], PLANE_Z - CHORD / 2), DIAG,
                        DIAG, DIAG_WALL, "M_GantryTrim")
    return mesh


def build_small(m, free):
    mesh = kit.PieceMesh(m)
    lo, hi = CHORD_Y
    # Cartelas en los nudos, por fuera de cada plano, con 4 tornillos
    for z in (-PLANE_Z, PLANE_Z):
        side = 1.0 if z > 0 else -1.0
        for k in range(17):
            x = DIAG_X0 + k * DIAG_STEP
            for y in CHORD_Y:
                mesh.part(trim_mask, planar_uv)
                kit.gusset(mesh, x, y, z + side * CHORD / 2, side, GUSSET[0], GUSSET[1], "M_GantryTrim",
                           "M_GantryTrim", free)
    # Marcos de las pantallas (3 cm por delante de la caja) y viseras inclinadas, por las dos caras
    for bx, w, _ in SIGNS:
        x0, x1 = bx - w / 2, bx + w / 2
        y0, y1 = SIGN_Y - SCREEN_H / 2, SIGN_Y + SCREEN_H / 2
        f, t = FRAME
        for zf in (-1.0, 1.0):
            z0, z1 = sorted((zf * SIGN_D / 2, zf * (SIGN_D / 2 + t)))
            mesh.part(structure_mask, planar_uv)
            for bx0, bx1, by0, by1 in ((x0 - f, x1 + f, y1, y1 + f), (x0 - f, x1 + f, y0 - f, y0),
                                       (x0 - f, x0, y0, y1), (x1, x1 + f, y0, y1)):
                kit.box(mesh, bx0, bx1, by0, by1, z0, z1, "M_GantryStructure")
            # Visera: placa de (ancho + 0,4) que sale de lo alto de la caja y cae 0,25 rad
            th, reach, tilt = VISOR
            rot = Matrix.Rotation(zf * tilt, 4, "X")
            mat = Matrix.Translation((0.0, SIGN_Y + SIGN_H / 2 + 0.06, zf * SIGN_D / 2)) @ rot
            mesh.part(trim_mask, planar_uv)
            za, zb = sorted((0.0, zf * reach))
            kit.box(kit.Placed(mesh, mat), x0 - 0.2, x1 + 0.2, -th / 2, th / 2, za, zb, "M_GantryTrim")
        # Tirantes cortos: de lo alto de la caja al travesaño, con una placa atornillada
        for s in (-1, 1):
            x = hanger_x(bx, w, s)
            mesh.part(trim_mask, planar_uv)
            kit.box(mesh, x - 0.04, x + 0.04, SIGN_Y + SIGN_H / 2, lo - DIAG / 2, -0.04, 0.04, "M_GantryTrim")
            kit.box(mesh, x - 0.1, x + 0.1, SIGN_Y + SIGN_H / 2, SIGN_Y + SIGN_H / 2 + 0.012, -0.1, 0.1,
                    "M_GantryTrim")
    # Marcos de la pasarela y focos (carcasa y soporte)
    for z in (-PLANE_Z, PLANE_Z):
        mesh.part(trim_mask, planar_uv)
        kit.box(mesh, -WALK_X, WALK_X, WALK_Y - 0.035, WALK_Y + 0.035, z - 0.025, z + 0.025, "M_GantryTrim")
    for bx, w, _ in SIGNS:
        for s in (-1, 1):
            base, axis = lamp_frame(bx + s * w / 4)
            mesh.part(structure_mask, planar_uv)
            kit.oriented_cylinder(mesh, tuple(base), tuple(axis), 0.14, 0.34, 12, "M_GantryStructure")
            mesh.part(trim_mask, planar_uv)
            kit.bar(mesh, (base.x, WALK_Y, -PLANE_Z - 0.02), tuple(base), 0.06, 0.06, "M_GantryTrim")
    return mesh


# Foco que apunta desde el borde de la pasarela (cara de llegada) al centro de su mitad de cartel
def lamp_frame(x):
    from mathutils import Vector
    base = Vector((x, WALK_Y - 0.25, -LAMP_Z))
    target = Vector((x, SIGN_Y, -SIGN_D / 2))
    return base, (target - base).normalized()


def build_parts_free(m):
    # Sin bisel: tornillos y pernos, barandillas, escalerilla, rejilla, luces y pantallas
    mesh = kit.PieceMesh(m)
    for sx in (-1.0, 1.0):
        x = sx * COL_X
        mesh.part(trim_mask, planar_uv)
        for dx, dz in ((-0.65, -0.65), (0.0, -0.65), (0.65, -0.65), (-0.65, 0.65), (0.0, 0.65), (0.65, 0.65),
                       (-0.65, 0.0), (0.65, 0.0)):
            kit.bolt(mesh, (x + dx, COL_Y[0] + BASE_PLATE[1], dz), (0.0, 1.0, 0.0), "M_GantryTrim", 0.04, 0.03)
    # Escalerilla en la columna derecha, por fuera
    mesh.part(hand_mask, planar_uv)
    kit.ladder(mesh, COL_X + COL_W / 2, 0.0, -2.0, CHORD_Y[1], 1.0, "M_GantryTrim", "M_GantryTrim")
    # Barandillas a los dos lados de la pasarela
    for z in (-PLANE_Z, PLANE_Z):
        mesh.part(hand_mask, planar_uv)
        kit.railing(mesh, -22.5, 22.5, WALK_Y + 0.035, z, "M_GantryTrim")
    kit.grate_plane(mesh, -WALK_X, WALK_X, -PLANE_Z + 0.025, PLANE_Z - 0.025, WALK_Y, "M_GantryGrate", trim_mask)
    # Línea de luz en el cordón inferior, cara de llegada: hundida 1 cm entre dos labios
    face = -(PLANE_Z + CHORD / 2)
    ly, lh, lt = LINE
    mesh.part(light_mask, light_uv(LINE_BRIGHT))
    kit.box(mesh, -COL_X + CHORD / 2, COL_X - CHORD / 2, ly - lh / 2, ly + lh / 2, face - 0.01, face + lt - 0.01,
            "M_GantryLight")
    mesh.part(trim_mask, planar_uv)
    for y0, y1 in ((ly - lh / 2 - 0.025, ly - lh / 2), (ly + lh / 2, ly + lh / 2 + 0.025)):
        kit.box(mesh, -COL_X + CHORD / 2, COL_X - CHORD / 2, y0, y1, face - 0.02, face + 0.01, "M_GantryTrim")
    # Lentes de los focos
    for bx, w, _ in SIGNS:
        for s in (-1, 1):
            base, axis = lamp_frame(bx + s * w / 4)
            mesh.part(light_mask, light_uv(LENS_BRIGHT))
            kit.oriented_cylinder(mesh, tuple(base + axis * 0.335), tuple(axis), 0.11, 0.012, 16, "M_GantryLight")
    # Pantallas por las dos caras, 3 cm dentro del marco
    for bx, w, mat in SIGNS:
        x0, x1 = bx - w / 2, bx + w / 2
        y0, y1 = SIGN_Y - SCREEN_H / 2, SIGN_Y + SCREEN_H / 2
        for zf in (-1.0, 1.0):
            z = zf * (SIGN_D / 2 + 0.0005)
            # u de izquierda a derecha visto desde delante de la cara: en la de llegada (−z) crece con x
            mesh.part(light_mask, (lambda p, x0=x0, w=w, zf=zf, y1=y1:
                                   (((p[0] - x0) / w) if zf < 0 else ((x0 + w - p[0]) / w), (y1 - p[1]) / SCREEN_H)))
            kit.oriented_face(mesh, [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], mat, (0.0, 0.0, zf))
    return mesh


def build(mats, root, collection):
    free = build_parts_free(MATERIALS)
    gantry = kit.joined_object("CheckpointGantry", [
        (build_big(MATERIALS), BIG_BEVEL, 3, planar_uv),
        (build_profiles(MATERIALS), PROFILE_BEVEL, 2, planar_uv),
        (build_small(MATERIALS, free), SMALL_BEVEL, 1, planar_uv),
        (free, 0.0, 1),
    ], mats, root, collection)
    kit.point("L_gantry", gantry, collection, (0.0, 10.9, -1.6), color="Cyan", energy=4.0, range=18.0)
    kit.point("FX_cross_center", gantry, collection, (0.0, LINE[0], -(PLANE_Z + CHORD / 2) - 0.03))
    return {"CheckpointGantry": gantry}


# Lo que tiene que llegar a Godot en la máscara (se comprueba sobre el .glb)
MASKS = {(CONTRACT["piece"], m): light_mask for m in MATERIALS[3:]}


# ---------- Capturas ----------

AT = 60.0       # el pórtico, a 60 m del principio del tramo de las capturas


def preview_colors(mats):
    kit.preview_color(mats["M_GantryStructure"], kit.hex_linear("#1A1E26"), roughness=0.34, metallic=0.85)
    kit.preview_color(mats["M_GantryTrim"], kit.hex_linear("#2A2D33"), roughness=0.45, metallic=0.6)
    kit.preview_grate(mats["M_GantryGrate"], kit.hex_linear("#353A42"))
    kit.preview_color(mats["M_GantryLight"], kit.hex_linear("#36E7FF"), emission=3.0)
    for name in ("M_GantryScreenL", "M_GantryScreenC", "M_GantryScreenR"):
        kit.preview_screen(mats[name], 1.4)


def preview_set(objs):
    lights = [((0.0, 10.9, AT - 1.6), kit.hex_linear("#36E7FF"), 400.0),
              ((-7.0, 10.0, AT - 4.0), (1.0, 1.0, 1.0), 300.0),          # para ver nudos y cartelas de cerca
              ((-27.0, -3.0, AT - 4.0), (1.0, 1.0, 1.0), 600.0)]        # y la base de la columna, bajo la losa
    return [(objs["CheckpointGantry"], 0.0, 0.0, AT, False)], lights


def previews(scene, out, objs, mats):
    details = [
        # Vista del banco de la ficha: cámara (−30; 14; 42) hacia (0; 9; 0) con z hacia atrás
        ("bench", (-30.0, 14.0, AT - 42.0), (0.0, 9.0, AT), 50),
        ("detail_node", (-6.9, 10.7, AT - 3.4), (-8.25, 11.4, AT - 1.3), 30),
        ("detail_column_base", (-28.5, -3.6, AT - 5.5), (-23.0, -6.3, AT), 45),
        ("detail_sign", (-12.0, 12.6, AT - 5.0), (-14.5, 10.6, AT - 0.3), 45),
        ("detail_ladder", (27.0, 4.0, AT - 3.5), (23.9, 3.0, AT), 45),
    ]
    masks = [("masks_gantry", (-30.0, 14.0, AT - 42.0), (0.0, 9.0, AT), 50)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, details=details, mask_shots=masks,
                                 mask_materials=[mats[m] for m in MATERIALS])


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
