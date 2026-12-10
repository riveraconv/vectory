# Meta · E Torre voladiza y Semáforo · A F1 clásico (spec docs/circuito-meta-salida.md, 3 y 4; fichas
# designs/pieza-meta.html y designs/pieza-semaforo.html): las dos piezas puntuales de la meta, en el mismo .glb.
#
# Uso: art/blender/kit/run_kit.ps1 start_finish_tower
#   Con --drop <objeto o material> quita esa parte antes de comprobar el contrato (para ver que el script falla).
#
# StartFinishTower (puntual, vertical, en s = 0 y centrada en el eje): torre clara de 6 × 34 × 6 m a la derecha (x de
# 27 a 33, y de −14 a 20) con paneles de 2 × 2 m de juntas hundidas, ventanal de control, rejillas, escalerilla,
# bandeja de cables, remate y baliza naranja; brazo en celosía de 50 m en voladizo (planos en z = ±1,7, cordón superior
# a y = 15,6 e inferior y(x) = 11 + 2,4 · (27 − x) / 50) con cartelas, pasarela de rejilla con barandilla y punta
# naranja en su carcasa; franjas cian (esquinas, cara de la pista y bajo el brazo); y el marcador de 17 × 5 m (centro
# y = 8,3; spec 1.5) con pantalla por las dos caras, colgado del cordón inferior.
# StartLights (puntual, mismo origen): el semáforo de 11,2 × 2,6 m colgado del brazo, con 5 columnas de 2 luces por
# cara (lente, reflector, aro y visera de medio tubo).
#
# Coordenadas del kit: x lateral (+ a la derecha de la marcha), y altura, z avance: la cara de llegada es −z (la spec y
# las fichas miden con z hacia atrás; aquí va con el signo cambiado).
# Luces incrustadas (M_TowerLight): máscara B = 1, A = 0 cian / 1 naranja; UV = (brillo, ola) de cada franja.
# Lámparas del semáforo (M_LightsLamp, una sola superficie): B = 1 y A = columna / 4 (0; 0,25 … 1), para encenderlas
# por columnas. Pantalla (M_BoardScreen): UV de 0 a 1, u de izquierda a derecha y v de arriba abajo, vista desde
# delante de cada cara.
import math
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import kit_lib as kit  # noqa: E402

INFO = {
    "id": "start_finish_tower",
    "anchor": "axis",
    "module_length": None,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
}

TOWER_MATERIALS = ["M_TowerPanel", "M_TowerStructure", "M_TowerTrim", "M_TowerGlass", "M_TowerGrate",
                   "M_TowerLight", "M_BoardScreen"]
LIGHTS_MATERIALS = ["M_LightsHousing", "M_LightsTrim", "M_LightsReflector", "M_LightsLamp"]

CONTRACT = {
    "piece": "StartFinishTower",
    "objects": {
        "StartFinishTower": {"role": "point", "kind": "point", "material_prefixes": ["M_Tower", "M_Board"],
                             "materials": TOWER_MATERIALS},
        "StartLights": {"role": "point", "kind": "point", "own_name": True, "material_prefixes": ["M_Lights"],
                        "materials": LIGHTS_MATERIALS},
    },
    "lights": {"L_beacon": "StartFinishTower", "L_tip": "StartFinishTower", "L_towerface": "StartFinishTower",
               "L_lights": "StartLights"},
    "fx": {"FX_cross_center": "StartFinishTower"},
}

# ---------- Medidas (m) ----------

TOWER_X = (27.0, 33.0)
TOWER_Z = (-3.0, 3.0)
TOWER_Y = (-14.0, 20.0)
CORNER_R = 0.03                     # canto redondeado de la torre (bisel de 3 cm)
JOINT_HALF, JOINT_BEVEL, JOINT_DEPTH = 0.0075, 0.005, 0.01   # juntas de 1,5 cm, hundidas 1 cm
CAP = (26.7, 33.3, 20.0, 20.8)      # remate 6,6 × 0,8 × 6,6
PLINTH = (0.5, 20.8, 21.0)          # zócalo de 1 × 0,2 × 1 m
BEACON = (0.5, 20.8, 22.0)          # baliza Ø 1 m, centro y = 21,4
WINDOW = (15.4, 17.0)               # ventanal de 1,6 m, 3 m por debajo del remate
MULLION = 1.3
ARM_X = (27.0, -23.0)
ARM_TIP = -22.88                    # los cordones acaban en la placa de atrás de la carcasa de la punta
PLANE_Z = 1.7
TOP_Y = 15.6
CHORD, CHORD_WALL = 0.55, 0.012
POST, POST_WALL = 0.3, 0.012
DIAG, DIAG_WALL = 0.25, 0.01
GUSSET = (0.9, 0.015)
WALK = (15.89, 16.01)               # pasarela: marco de 0,12 m (la chapa de la spec), rejilla arriba
BOARD = (3.0, 20.0, 5.8, 10.8, 0.3)  # marcador: x, y y medio grueso (centro y = 8,3; spec 1.5)
SCREEN = (3.4, 19.6, 6.1, 10.5)     # pantalla de 16,2 × 4,4 m
BOARD_HANG_X = (4.5, 18.5)
HANG_Z = 0.22                       # pares de tirantes a los lados de la franja del brazo
LIGHTS_X = -9.0                     # semáforo: centro (−9; 10,3)
LIGHTS_BOX = (11.2, 2.6, 0.35)
LIGHTS_HANG_X = (-13.0, -5.0)
LAMP_Y = (10.85, 9.75)
LAMP_SPACING = 2.1
BOTTOM_TIES = (18.5, 17.0, 7.0, 4.5, -3.0, -5.0, -13.0)   # travesaños bajos: cada 10 m y los de los tirantes

BIG_BEVEL, PROFILE_BEVEL, SMALL_BEVEL = 0.03, 0.015, 0.008   # 2.5


def bot(x):
    return 11.0 + 2.4 * (27.0 - x) / 50.0


def post_x():
    return [ARM_X[0] - 5.0 * k for k in range(1, 10)]          # montantes de 22 a −18


# ---------- Máscaras (R desgaste, G suciedad, B luz incrustada, A libre) ----------

def low_dirt(y, top=3.0):
    return kit.clamp01(1.0 - y / top)


def joint_near(v, joints):
    return min(abs(v - j) for j in joints) < JOINT_HALF + JOINT_BEVEL + 1e-4


H_JOINTS = [y for y in range(-12, 20, 2)]
X_JOINTS = (29.0, 31.0)
Z_JOINTS = (-1.0, 1.0)


def panel_mask(p):
    x, y, z = p
    corner = min(abs(x - TOWER_X[0]), abs(x - TOWER_X[1])) < 0.12 and min(abs(z - TOWER_Z[0]), abs(z - TOWER_Z[1])) < 0.12
    joint = joint_near(y, H_JOINTS) or (abs(abs(z) - 3.0) < 0.01 and joint_near(x, X_JOINTS)) \
        or (min(abs(x - TOWER_X[0]), abs(x - TOWER_X[1])) < 0.01 and joint_near(z, Z_JOINTS))
    return (0.55 if corner else 0.15, max(low_dirt(y), 0.5 if joint else 0.1), 0.0, 0.0)


def structure_mask(p):
    return (0.2, 0.15, 0.0, 0.0)


def trim_mask(p):
    return (0.3, max(0.25, low_dirt(p[1])), 0.0, 0.0)


def hand_mask(p):            # escalerilla y pasamanos: zonas de paso de manos
    return (0.8, max(0.2, low_dirt(p[1])), 0.0, 0.0)


def glass_mask(p):
    return (0.05, 0.05, 0.0, 0.0)


def cyan_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def orange_mask(p):
    return (0.0, 0.0, 1.0, 1.0)


def screen_mask(p):
    return (0.0, 0.0, 1.0, 0.0)


def column_of(x):
    return min(4, max(0, int(round((x - LIGHTS_X) / LAMP_SPACING)) + 2))


def lamp_mask(p):
    return (0.0, 0.0, 1.0, column_of(p[0]) / 4.0)


def planar_uv(p):
    return (p[0] + p[2], p[1])


def light_uv(brightness, wave):
    return lambda p: (brightness, wave)


# ---------- Torre ----------

# Anillo de la torre en (x, z), en sentido antihorario visto desde arriba: esquinas redondeadas (3 puntos) y los
# cuatro puntos de cada junta vertical. Devuelve los puntos, su normal hacia fuera y si son fondo de junta
def tower_ring():
    (x0, x1), (z0, z1), r = TOWER_X, TOWER_Z, CORNER_R
    e = JOINT_HALF + JOINT_BEVEL

    def joints(a, b, js, fixed, along_x, normal):
        pts = []
        for j in (js if a < b else list(reversed(js))):
            for d, deep in ((-e, False), (-JOINT_HALF, True), (JOINT_HALF, True), (e, False)):
                v = j + (d if a < b else -d)
                pts.append(((v, fixed) if along_x else (fixed, v), normal, deep))
        return pts

    def arc(cx, cz, a0):
        return [((cx + r * math.cos(math.radians(a0 + 45 * k)), cz + r * math.sin(math.radians(a0 + 45 * k))),
                 (math.cos(math.radians(a0 + 45 * k)), math.sin(math.radians(a0 + 45 * k))), False) for k in range(3)]

    ring = []
    ring += arc(x1 - r, z0 + r, -90)
    ring += joints(z0 + r, z1 - r, Z_JOINTS, x1, False, (1.0, 0.0))
    ring += arc(x1 - r, z1 - r, 0)
    ring += joints(x1 - r, x0 + r, X_JOINTS, z1, True, (0.0, 1.0))
    ring += arc(x0 + r, z1 - r, 90)
    ring += joints(z1 - r, z0 + r, Z_JOINTS, x0, False, (-1.0, 0.0))
    ring += arc(x0 + r, z0 + r, 180)
    ring += joints(x0 + r, x1 - r, X_JOINTS, z0, True, (0.0, -1.0))
    return ring


def tower_rows():
    e = JOINT_HALF + JOINT_BEVEL
    rows = [TOWER_Y[0], TOWER_Y[1]]
    for j in H_JOINTS:
        rows += [j - e, j - JOINT_HALF, j + JOINT_HALF, j + e]
    return kit.uniq(rows)


def build_tower_shaft(m):
    mesh = kit.PieceMesh(m)
    mesh.part(panel_mask, planar_uv)
    ring = tower_ring()
    rows = tower_rows()

    def depth(i, y):
        deep_h = any(abs(y - j) <= JOINT_HALF + 1e-6 for j in H_JOINTS)
        return JOINT_DEPTH if (ring[i][2] or deep_h) else 0.0

    def at(i, y):
        (x, z), (nx, nz), _ = ring[i]
        d = depth(i, y)
        return (x - nx * d, y, z - nz * d)

    n = len(ring)
    for k in range(len(rows) - 1):
        y0, y1 = rows[k], rows[k + 1]
        for i in range(n):
            j = (i + 1) % n
            out = (ring[i][1][0] + ring[j][1][0], 0.0, ring[i][1][1] + ring[j][1][1])
            kit.oriented_face(mesh, [at(i, y0), at(j, y0), at(j, y1), at(i, y1)], "M_TowerPanel", out)
    return mesh


def light_strip(mesh, face, axis_lo, axis_hi, y0, y1, brightness, wave, mask):
    # Franja vertical en una cara de la torre: face = ("x", 27, −1) o ("z", ±3, ±1) (eje, valor, normal); axis_lo/hi,
    # el ancho en el otro eje. La luz sobresale 2 cm y dos labios de Trim 3 cm: queda hundida 1 cm en su ranura
    axis, value, n = face

    def put(a0, a1, out0, out1, material):
        o0, o1 = sorted((value + n * out0, value + n * out1))
        if axis == "x":
            kit.box(mesh, o0, o1, y0, y1, a0, a1, material)
        else:
            kit.box(mesh, a0, a1, y0, y1, o0, o1, material)

    mesh.part(mask, light_uv(brightness, wave))
    put(axis_lo, axis_hi, 0.0, 0.02, "M_TowerLight")
    mesh.part(trim_mask, planar_uv)
    put(axis_lo - 0.03, axis_lo, 0.0, 0.03, "M_TowerTrim")
    mesh.part(trim_mask, planar_uv)
    put(axis_hi, axis_hi + 0.03, 0.0, 0.03, "M_TowerTrim")


def build_tower_free(m):
    mesh = kit.PieceMesh(m)
    (x0, x1), (z0, z1) = TOWER_X, TOWER_Z
    wy0, wy1 = WINDOW
    # Ventanal: cristal en las caras de la pista (x = 27) y de la llegada (z = −3), con parteluces y carriles
    mesh.part(glass_mask, planar_uv)
    kit.box(mesh, x0 - 0.05, x0 - 0.005, wy0, wy1, z0 + 0.2, z1 - 0.2, "M_TowerGlass")
    mesh.part(glass_mask, planar_uv)
    kit.box(mesh, x0 + 0.2, x1 - 0.2, wy0, wy1, z0 - 0.05, z0 - 0.005, "M_TowerGlass")
    # Franjas cian: esquinas (cortadas por el ventanal en la cara de llegada), cara de la pista y bajo el brazo
    for zf in (-1.0, 1.0):
        for xc in (27.5, 32.5):
            spans = [(-7.0, 19.0)] if zf > 0 else [(-7.0, wy0 - 0.15), (wy1 + 0.15, 19.0)]
            for ya, yb in spans:
                light_strip(mesh, ("z", zf * 3.0, zf), xc - 0.125, xc + 0.125, ya, yb, 1.5, 1.5, cyan_mask)
    for ya, yb in ((-2.0, wy0 - 0.15), (wy1 + 0.15, 18.0)):
        light_strip(mesh, ("x", x0, -1.0), -0.2, 0.2, ya, yb, 1.8, 2.0, cyan_mask)
    # Bandeja de cables junto a la franja de la cara de la pista: canal en U y tres cables
    mesh.part(trim_mask, planar_uv)
    kit.box(mesh, x0 - 0.04, x0, -1.0, wy0 - 0.2, -0.96, -0.54, "M_TowerTrim")
    for zc in (-0.96, -0.57):
        kit.box(mesh, x0 - 0.15, x0 - 0.04, -1.0, wy0 - 0.2, zc, zc + 0.03, "M_TowerTrim")
    mesh.part(structure_mask, planar_uv)
    for zc in (-0.85, -0.75, -0.65):
        kit.rod(mesh, (x0 - 0.09, -1.0, zc), (x0 - 0.09, wy0 - 0.2, zc), 0.03, "M_TowerStructure")
    # Escalerilla por la cara de atrás (x = 33) hasta por encima del remate
    mesh.part(hand_mask, planar_uv)
    kit.ladder(mesh, x1, -1.6, -2.0, 21.0, 1.0, "M_TowerTrim", "M_TowerTrim")
    # Tornillos del zócalo de la baliza; la baliza
    mesh.part(trim_mask, planar_uv)
    for dx, dz in ((-0.38, -0.38), (0.38, -0.38), (-0.38, 0.38), (0.38, 0.38)):
        kit.bolt(mesh, (30.0 + dx, PLINTH[2], dz), (0.0, 1.0, 0.0), "M_TowerTrim", 0.035, 0.025)
    mesh.part(orange_mask, light_uv(2.6, 0.0))
    kit.cylinder(mesh, BEACON[0], BEACON[1], BEACON[2], 16, "M_TowerLight", cx=30.0, cz=0.0, cap_bottom=False)
    return mesh


def build_tower_small(m, free):
    mesh = kit.PieceMesh(m)
    (x0, x1), (z0, z1) = TOWER_X, TOWER_Z
    wy0, wy1 = WINDOW
    # Parteluces y carriles del ventanal
    mesh.part(trim_mask, planar_uv)
    for k in range(-2, 3):
        kit.box(mesh, x0 - 0.08, x0 - 0.03, wy0 - 0.01, wy1 + 0.01, k * MULLION - 0.04, k * MULLION + 0.04,
                "M_TowerTrim")
        kit.box(mesh, 30.0 + k * MULLION - 0.04, 30.0 + k * MULLION + 0.04, wy0 - 0.01, wy1 + 0.01, z0 - 0.08,
                z0 - 0.03, "M_TowerTrim")
    for y in (wy0 - 0.03, wy1 + 0.03):
        kit.box(mesh, x0 - 0.09, x0, y - 0.03, y + 0.03, z0 + 0.15, z1 - 0.15, "M_TowerTrim")
        kit.box(mesh, x0 + 0.15, x1 - 0.15, y - 0.03, y + 0.03, z0 - 0.09, z0, "M_TowerTrim")
    # Rejillas de ventilación en la cara de atrás: marco y 8 lamas
    for yc in (1.0, 5.0, 9.0):
        mesh.part(trim_mask, planar_uv)
        kit.box(mesh, x1, x1 + 0.06, yc - 0.6, yc + 0.6, 1.2 - 0.9, 1.2 + 0.9, "M_TowerTrim")
        for i in range(8):
            y = yc - 0.49 + i * 0.14
            mesh.part(trim_mask, planar_uv)
            kit.box(mesh, x1 + 0.06, x1 + 0.1, y - 0.025, y + 0.025, 1.2 - 0.8, 1.2 + 0.8, "M_TowerStructure")
    # Zócalo de la baliza
    mesh.part(trim_mask, planar_uv)
    kit.box(mesh, 30.0 - PLINTH[0], 30.0 + PLINTH[0], PLINTH[1], PLINTH[2], -PLINTH[0], PLINTH[0], "M_TowerStructure")
    # Placas de anclaje del brazo en la cara de la torre: una por cordón (1,1 × 1,1 m, por encima del cristal del
    # ventanal en los de arriba), con 4 pernos cada una
    for y in (TOP_Y, bot(x0)):
        for zc in (-PLANE_Z, PLANE_Z):
            mesh.part(trim_mask, planar_uv)
            kit.box(mesh, x0 - 0.09, x0 - 0.05, y - 0.55, y + 0.55, zc - 0.55, zc + 0.55, "M_TowerTrim")
            for dy, dz in ((-0.42, -0.42), (0.42, -0.42), (-0.42, 0.42), (0.42, 0.42)):
                kit.bolt(free, (x0 - 0.09, y + dy, zc + dz), (-1.0, 0.0, 0.0), "M_TowerTrim", 0.04, 0.03)
            mesh.part(trim_mask, planar_uv)
            kit.box(mesh, x0 - 0.05, x0, y - 0.3, y + 0.3, zc - 0.3, zc + 0.3, "M_TowerTrim")
    return mesh


def build_tower_big(m):
    mesh = kit.PieceMesh(m)
    mesh.part(trim_mask, planar_uv)
    kit.box(mesh, CAP[0], CAP[1], CAP[2], CAP[3], -3.3, 3.3, "M_TowerTrim")
    return mesh


# ---------- Brazo ----------

def build_arm_profiles(m):
    mesh = kit.PieceMesh(m)
    x0, x1 = ARM_X[0], ARM_TIP
    h = CHORD / 2
    for z in (-PLANE_Z, PLANE_Z):
        mesh.part(structure_mask, planar_uv)
        kit.hollow_tube(mesh, (x0, TOP_Y, z), (x1, TOP_Y, z), CHORD, CHORD, CHORD_WALL, "M_TowerStructure",
                        up=(0.0, 1.0, 0.0))
        mesh.part(structure_mask, planar_uv)
        kit.hollow_tube(mesh, (x0, bot(x0), z), (x1, bot(x1), z), CHORD, CHORD, CHORD_WALL, "M_TowerStructure",
                        up=(0.0, 1.0, 0.0))
        for x in post_x():
            mesh.part(trim_mask, planar_uv)
            kit.hollow_tube(mesh, (x, bot(x) + h, z), (x, TOP_Y - h, z), POST, POST, POST_WALL, "M_TowerTrim")
        nodes = [x0] + post_x() + [x1]
        for k in range(len(nodes) - 1):
            a, b = nodes[k], nodes[k + 1]
            ya, yb = (TOP_Y - h, bot(b) + h) if k % 2 == 0 else (bot(a) + h, TOP_Y - h)
            mesh.part(trim_mask, planar_uv)
            kit.hollow_tube(mesh, (a, ya, z), (b, yb, z), DIAG, DIAG, DIAG_WALL, "M_TowerTrim", up=(0.0, 0.0, 1.0))
    # Travesaños entre los planos: arriba cada 5 m; abajo cada 10 m y donde cuelgan el marcador y el semáforo
    inner = PLANE_Z - h
    for x in post_x():
        mesh.part(trim_mask, planar_uv)
        kit.hollow_tube(mesh, (x, TOP_Y, -inner), (x, TOP_Y, inner), POST, POST, POST_WALL, "M_TowerTrim")
    for x in BOTTOM_TIES:
        mesh.part(trim_mask, planar_uv)
        kit.hollow_tube(mesh, (x, bot(x), -inner), (x, bot(x), inner), DIAG, DIAG, DIAG_WALL, "M_TowerTrim")
    return mesh


def strip_frame():
    a = (ARM_X[0], bot(ARM_X[0]) - 0.32, 0.0)
    b = (ARM_TIP, bot(ARM_TIP) - 0.32, 0.0)
    return kit.segment_frame(a, b, up=(0.0, 1.0, 0.0))


def build_arm_small(m, free):
    mesh = kit.PieceMesh(m)
    h = CHORD / 2
    nodes = [ARM_X[0] - 5.0 * k for k in range(1, 11)]
    for z in (-PLANE_Z, PLANE_Z):
        side = 1.0 if z > 0 else -1.0
        face = z + side * h
        for x in nodes:
            xc = max(x, ARM_TIP + 0.12 + GUSSET[0] / 2)
            for y in (TOP_Y, bot(xc)):
                mesh.part(trim_mask, planar_uv)
                kit.gusset(mesh, xc, y, face, side, GUSSET[0], GUSSET[1], "M_TowerTrim", "M_TowerTrim", free)
        # Cartela grande triangular en el encuentro con la torre, con pernos
        mesh.part(trim_mask, planar_uv)
        kit.prism(mesh, [(27.0, TOP_Y), (27.0, TOP_Y - 4.3), (23.4, TOP_Y)], face, face + side * 0.03,
                  "M_TowerStructure")
        for px, py in ((26.6, 15.2), (26.6, 13.4), (26.6, 11.8), (25.2, 15.2), (23.8, 15.2)):
            kit.bolt(free, (px, py, face + side * 0.03), (0.0, 0.0, side), "M_TowerTrim", 0.04, 0.03)
    # Pasarela: marco de 0,12 m a los dos lados y travesaños cada 5 m bajo la rejilla
    mesh.part(trim_mask, planar_uv)
    for z in (-1.6, 1.6):
        kit.box(mesh, ARM_X[1], ARM_X[0], WALK[0], WALK[1], z - 0.025, z + 0.025, "M_TowerTrim")
    for x in post_x():
        mesh.part(trim_mask, planar_uv)
        kit.box(mesh, x - 0.025, x + 0.025, WALK[0], WALK[1] - 0.01, -1.575, 1.575, "M_TowerTrim")
    # Carcasa de la punta: placas de arriba, de abajo y de atrás (abierta hacia la punta y los lados)
    mesh.part(structure_mask, planar_uv)
    kit.box(mesh, -23.9, ARM_TIP, 16.0, 16.12, -2.1, 2.1, "M_TowerStructure")
    mesh.part(structure_mask, planar_uv)
    kit.box(mesh, -23.9, ARM_TIP, 11.08, 11.2, -2.1, 2.1, "M_TowerStructure")
    mesh.part(structure_mask, planar_uv)
    kit.box(mesh, -23.0, ARM_TIP, 11.2, 16.0, -2.1, 2.1, "M_TowerStructure")
    # Canal de la franja bajo el brazo: tapa y dos labios (la luz queda 2 cm dentro), y colgadores a los travesaños
    fm, length = strip_frame()
    pm = kit.Placed(mesh, fm)
    mesh.part(trim_mask, planar_uv)
    kit.box(pm, -0.12, 0.12, 0.04, 0.07, 0.0, length, "M_TowerTrim")
    for xa, xb in ((-0.12, -0.09), (0.09, 0.12)):
        mesh.part(trim_mask, planar_uv)
        kit.box(pm, xa, xb, -0.06, 0.04, 0.0, length, "M_TowerTrim")
    for x in BOTTOM_TIES:
        if abs(x - 18.5) < 1e-6 or abs(x - 4.5) < 1e-6 or abs(x + 5.0) < 1e-6:
            continue                     # en estos cuelgan los tirantes, a los lados de la franja
        y0 = bot(x) - 0.32 + 0.07
        mesh.part(trim_mask, planar_uv)
        kit.box(mesh, x - 0.03, x + 0.03, y0, bot(x) - DIAG / 2, -0.03, 0.03, "M_TowerTrim")
    return mesh


def build_arm_free(m):
    mesh = kit.PieceMesh(m)
    # Rejilla de la pasarela y barandillas
    kit.grate_plane(mesh, ARM_X[1], ARM_X[0], -1.575, 1.575, WALK[1] - 0.005, "M_TowerGrate", trim_mask)
    for z in (-1.6, 1.6):
        mesh.part(hand_mask, planar_uv)
        kit.railing(mesh, -22.5, 26.5, WALK[1], z, "M_TowerTrim")
    # Luz naranja de la punta, en su carcasa
    mesh.part(orange_mask, light_uv(2.2, 0.0))
    kit.box(mesh, -23.8, -23.0, 11.2, 16.0, -2.0, 2.0, "M_TowerLight")
    # Franja cian bajo el brazo (0,18 × 0,08 m, con ola 3)
    fm, length = strip_frame()
    mesh.part(cyan_mask, light_uv(1.5, 3.0))
    kit.box(kit.Placed(mesh, fm), -0.09, 0.09, -0.04, 0.04, 0.0, length, "M_TowerLight")
    return mesh


# ---------- Marcador ----------

def build_board_big(m):
    mesh = kit.PieceMesh(m)
    x0, x1, y0, y1, hz = BOARD
    mesh.part(structure_mask, planar_uv)
    kit.box(mesh, x0, x1, y0, y1, -hz, hz, "M_TowerStructure")
    return mesh


def build_board_small(m):
    mesh = kit.PieceMesh(m)
    x0, x1, y0, y1, hz = BOARD
    sx0, sx1, sy0, sy1 = SCREEN
    # Marco de aluminio por las dos caras, 3 cm por delante de la caja (la pantalla queda dentro)
    for zf in (-1.0, 1.0):
        za, zb = sorted((zf * hz, zf * (hz + 0.03)))
        mesh.part(trim_mask, planar_uv)
        for bx0, bx1, by0, by1 in ((x0 + 0.05, x1 - 0.05, sy1, y1 - 0.05), (x0 + 0.05, x1 - 0.05, y0 + 0.05, sy0),
                                   (x0 + 0.05, sx0, sy0, sy1), (sx1, x1 - 0.05, sy0, sy1)):
            kit.box(mesh, bx0, bx1, by0, by1, za, zb, "M_TowerTrim")
    # Aletas de refrigeración arriba (0,12 m: no tocan la franja del brazo)
    x = 4.0
    while x <= 19.0 + 1e-6:
        mesh.part(trim_mask, planar_uv)
        kit.box(mesh, x - 0.025, x + 0.025, y1, y1 + 0.12, -0.225, 0.225, "M_TowerTrim")
        x += 1.15
    return mesh


def build_board_free(m):
    mesh = kit.PieceMesh(m)
    x0, x1, y0, y1, hz = BOARD
    sx0, sx1, sy0, sy1 = SCREEN
    w, hgt = sx1 - sx0, sy1 - sy0
    for zf in (-1.0, 1.0):
        z = zf * (hz + 0.0005)
        mesh.part(screen_mask, (lambda p, zf=zf: (((p[0] - sx0) / w) if zf < 0 else ((sx1 - p[0]) / w),
                                                  (sy1 - p[1]) / hgt)))
        kit.oriented_face(mesh, [(sx0, sy0, z), (sx1, sy0, z), (sx1, sy1, z), (sx0, sy1, z)], "M_BoardScreen",
                          (0.0, 0.0, zf))
    # Tirantes: pares de cables tensores a los lados de la franja, de lo alto de la caja al travesaño
    mesh.part(trim_mask, planar_uv)
    for x in BOARD_HANG_X:
        for z in (-HANG_Z, HANG_Z):
            kit.tension_cable(mesh, (x, y1, z), (x, bot(x) - DIAG / 2, z), "M_TowerTrim")
    return mesh


# ---------- Semáforo ----------

def lamp_x(i):
    return LIGHTS_X + (i - 2) * LAMP_SPACING


def build_lights_big(m):
    mesh = kit.PieceMesh(m)
    w, h, hz = LIGHTS_BOX
    mesh.part(structure_mask, planar_uv)
    kit.box(mesh, LIGHTS_X - w / 2, LIGHTS_X + w / 2, 10.3 - h / 2, 10.3 + h / 2, -hz, hz, "M_LightsHousing")
    return mesh


def visor(mesh, x, y, zf):
    # Medio tubo de Ø 1 m (pared 6 cm) sobre la luz, de la placa hacia fuera, con los extremos en bisel: 0,45 m arriba
    # y 0,3 m en los lados
    zb = zf * 0.41
    n = 12
    ro, ri = 0.5, 0.44
    for k in range(n):
        a0, a1 = math.pi * k / n, math.pi * (k + 1) / n

        def tip(a):
            return zf * (0.41 + 0.3 + 0.15 * math.sin(a))

        po = [(x + ro * math.cos(a), y + ro * math.sin(a)) for a in (a0, a1)]
        pi_ = [(x + ri * math.cos(a), y + ri * math.sin(a)) for a in (a0, a1)]
        ta, tb = tip(a0), tip(a1)
        mid = (a0 + a1) / 2
        out = (math.cos(mid), math.sin(mid), 0.0)
        kit.oriented_face(mesh, [(po[0][0], po[0][1], zb), (po[1][0], po[1][1], zb), (po[1][0], po[1][1], tb),
                                 (po[0][0], po[0][1], ta)], "M_LightsHousing", out)
        kit.oriented_face(mesh, [(pi_[0][0], pi_[0][1], zb), (pi_[1][0], pi_[1][1], zb), (pi_[1][0], pi_[1][1], tb),
                                 (pi_[0][0], pi_[0][1], ta)], "M_LightsHousing", (-out[0], -out[1], 0.0))
        kit.oriented_face(mesh, [(po[0][0], po[0][1], ta), (po[1][0], po[1][1], tb), (pi_[1][0], pi_[1][1], tb),
                                 (pi_[0][0], pi_[0][1], ta)], "M_LightsHousing", (0.0, 0.0, zf))
    for a in (0.0, math.pi):
        t = zf * (0.41 + 0.3)
        kit.oriented_face(mesh, [(x + ro * math.cos(a), y, zb), (x + ri * math.cos(a), y, zb),
                                 (x + ri * math.cos(a), y, t), (x + ro * math.cos(a), y, t)], "M_LightsHousing",
                          (0.0, -1.0, 0.0))


def build_lights_small(m):
    mesh = kit.PieceMesh(m)
    w, h, hz = LIGHTS_BOX
    # Aletas de refrigeración arriba (22, cada 0,5 m)
    for i in range(22):
        x = LIGHTS_X - 5.25 + i * 0.5
        mesh.part(trim_mask, planar_uv)
        kit.box(mesh, x - 0.025, x + 0.025, 10.3 + h / 2, 10.3 + h / 2 + 0.25, -0.3, 0.3, "M_LightsTrim")
    # Tapas de registro atornilladas en los laterales
    for sx in (-1.0, 1.0):
        x = LIGHTS_X + sx * w / 2
        mesh.part(trim_mask, planar_uv)
        xa, xb = sorted((x, x + sx * 0.04))
        kit.box(mesh, xa, xb, 10.3 - 0.85, 10.3 + 0.85, -0.25, 0.25, "M_LightsTrim")
    # Placas grafito de cada columna, cantos de separación y viseras, por las dos caras
    for zf in (-1.0, 1.0):
        za, zb = sorted((zf * hz, zf * (hz + 0.06)))
        for i in range(5):
            x = lamp_x(i)
            mesh.part(trim_mask, planar_uv)
            kit.box(mesh, x - 0.85, x + 0.85, 10.3 - 1.15, 10.3 + 1.15, za, zb, "M_LightsTrim")
            if i < 4:
                mesh.part(trim_mask, planar_uv)
                zc0, zc1 = sorted((zf * hz, zf * (hz + 0.075)))
                kit.box(mesh, x + 1.05 - 0.02, x + 1.05 + 0.02, 10.3 - 1.15, 10.3 + 1.15, zc0, zc1, "M_LightsTrim")
            for y in LAMP_Y:
                mesh.part(structure_mask, planar_uv)
                visor(mesh, x, y + 0.0, zf)
    return mesh


def build_lights_free(m, bolts_only=False):
    mesh = kit.PieceMesh(m)
    w, h, hz = LIGHTS_BOX
    for sx in (-1.0, 1.0):
        x = LIGHTS_X + sx * (w / 2 + 0.04)
        mesh.part(trim_mask, planar_uv)
        for dy, dz in ((-0.7, -0.18), (-0.7, 0.18), (0.7, -0.18), (0.7, 0.18)):
            kit.bolt(mesh, (x, 10.3 + dy, dz), (sx, 0.0, 0.0), "M_LightsTrim", 0.025, 0.015)
    seg = 24
    face = hz + 0.06                     # cara de las placas
    for zf in (-1.0, 1.0):
        for i in range(5):
            x = lamp_x(i)
            for y in LAMP_Y:
                ring = [(math.cos(2 * math.pi * k / seg), math.sin(2 * math.pi * k / seg)) for k in range(seg)]
                # Reflector cónico: de r 0,32 en la placa a r 0,44 a 8 cm, mirando hacia dentro
                mesh.part(trim_mask, planar_uv)
                for k in range(seg):
                    c0, c1 = ring[k], ring[(k + 1) % seg]
                    pts = [(x + 0.32 * c0[0], y + 0.32 * c0[1], zf * face), (x + 0.32 * c1[0], y + 0.32 * c1[1], zf * face),
                           (x + 0.44 * c1[0], y + 0.44 * c1[1], zf * (face + 0.08)),
                           (x + 0.44 * c0[0], y + 0.44 * c0[1], zf * (face + 0.08))]
                    mid = ((c0[0] + c1[0]) / 2, (c0[1] + c1[1]) / 2)
                    kit.oriented_face(mesh, pts, "M_LightsReflector", (-mid[0], -mid[1], zf * 0.5))
                # Fondo del reflector (detrás de la lente)
                kit.oriented_face(mesh, [(x + 0.32 * c[0], y + 0.32 * c[1], zf * face) for c in ring],
                                  "M_LightsReflector", (0.0, 0.0, zf))
                # Lente en casquete, abombada 4 cm, de r 0,40 a 4 cm de la placa
                mesh.part(lamp_mask, lambda p: (0.5 + (p[0] - x) / 0.8, 0.5 - (p[1] - y) / 0.8))
                rings = [(0.40, 0.0), (0.31, 0.017), (0.19, 0.032), (0.0, 0.04)]
                base = face + 0.04
                for (r0, d0), (r1, d1) in zip(rings, rings[1:]):
                    for k in range(seg):
                        c0, c1 = ring[k], ring[(k + 1) % seg]
                        pts = [(x + r0 * c0[0], y + r0 * c0[1], zf * (base + d0)),
                               (x + r0 * c1[0], y + r0 * c1[1], zf * (base + d0)),
                               (x + r1 * c1[0], y + r1 * c1[1], zf * (base + d1)),
                               (x + r1 * c0[0], y + r1 * c0[1], zf * (base + d1))]
                        if r1 == 0.0:
                            pts = pts[:3]
                        kit.oriented_face(mesh, pts, "M_LightsLamp", (0.0, 0.0, zf))
                # Aro de remate: corona plana de r 0,40 a 0,47 a 8 cm de la placa, con su canto
                mesh.part(trim_mask, planar_uv)
                zr0, zr1 = zf * (face + 0.08), zf * (face + 0.1)
                for k in range(seg):
                    c0, c1 = ring[k], ring[(k + 1) % seg]
                    kit.oriented_face(mesh, [(x + 0.40 * c0[0], y + 0.40 * c0[1], zr1), (x + 0.40 * c1[0], y + 0.40 * c1[1], zr1),
                                             (x + 0.47 * c1[0], y + 0.47 * c1[1], zr1), (x + 0.47 * c0[0], y + 0.47 * c0[1], zr1)],
                                      "M_LightsTrim", (0.0, 0.0, zf))
                    mid = ((c0[0] + c1[0]) / 2, (c0[1] + c1[1]) / 2)
                    kit.oriented_face(mesh, [(x + 0.47 * c0[0], y + 0.47 * c0[1], zr0), (x + 0.47 * c1[0], y + 0.47 * c1[1], zr0),
                                             (x + 0.47 * c1[0], y + 0.47 * c1[1], zr1), (x + 0.47 * c0[0], y + 0.47 * c0[1], zr1)],
                                      "M_LightsTrim", (mid[0], mid[1], 0.0))
                    kit.oriented_face(mesh, [(x + 0.40 * c0[0], y + 0.40 * c0[1], zr0), (x + 0.40 * c1[0], y + 0.40 * c1[1], zr0),
                                             (x + 0.40 * c1[0], y + 0.40 * c1[1], zr1), (x + 0.40 * c0[0], y + 0.40 * c0[1], zr1)],
                                      "M_LightsTrim", (-mid[0], -mid[1], 0.0))
    # Tirantes: pares de cables tensores hasta el travesaño; cable de alimentación por detrás
    top = 10.3 + LIGHTS_BOX[1] / 2
    mesh.part(trim_mask, planar_uv)
    for x in LIGHTS_HANG_X:
        for z in (-HANG_Z, HANG_Z):
            kit.tension_cable(mesh, (x, top, z), (x, bot(x) - DIAG / 2, z), "M_LightsTrim")
    mesh.part(structure_mask, planar_uv)
    kit.rod(mesh, (-7.5, top, 0.25), (-7.5, bot(-7.5) - CHORD / 2, 0.25), 0.04, "M_LightsHousing")
    return mesh


def build(mats, root, collection):
    tf = kit.PieceMesh(TOWER_MATERIALS)
    tower = kit.joined_object("StartFinishTower", [
        (build_tower_shaft(TOWER_MATERIALS), 0.0, 1),
        (build_tower_big(TOWER_MATERIALS), BIG_BEVEL, 3, planar_uv),
        (build_board_big(TOWER_MATERIALS), BIG_BEVEL, 3, planar_uv),
        (build_arm_profiles(TOWER_MATERIALS), PROFILE_BEVEL, 2, planar_uv),
        (build_tower_small(TOWER_MATERIALS, tf), SMALL_BEVEL, 1, planar_uv),
        (build_arm_small(TOWER_MATERIALS, tf), SMALL_BEVEL, 1, planar_uv),
        (build_board_small(TOWER_MATERIALS), SMALL_BEVEL, 1, planar_uv),
        (build_tower_free(TOWER_MATERIALS), 0.0, 1),
        (build_arm_free(TOWER_MATERIALS), 0.0, 1),
        (build_board_free(TOWER_MATERIALS), 0.0, 1),
        (tf, 0.0, 1),
    ], mats, root, collection)
    lights = kit.joined_object("StartLights", [
        (build_lights_big(LIGHTS_MATERIALS), 0.08, 3, planar_uv),
        (build_lights_small(LIGHTS_MATERIALS), SMALL_BEVEL, 1, planar_uv),
        (build_lights_free(LIGHTS_MATERIALS), 0.0, 1),
    ], mats, root, collection)
    kit.point("L_beacon", tower, collection, (30.0, BEACON[2] + 0.6, 0.0), color="Orange", energy=6.0, range=25.0)
    kit.point("L_tip", tower, collection, (-24.3, 13.6, 0.0), color="Orange", energy=6.0, range=20.0)
    kit.point("L_towerface", tower, collection, (TOWER_X[0] - 0.6, 8.0, 0.0), color="Cyan", energy=4.0, range=18.0)
    kit.point("FX_cross_center", tower, collection, (0.0, (TOP_Y + bot(0.0)) / 2, 0.0))
    kit.point("L_lights", lights, collection, (LIGHTS_X, 10.3, -1.2), color="StartLightsRed", energy=4.0, range=14.0)
    return {"StartFinishTower": tower, "StartLights": lights}


# Lo que tiene que llegar a Godot en la máscara (se comprueba sobre el .glb)
MASKS = {
    ("StartFinishTower", "M_BoardScreen"): screen_mask,
    ("StartLights", "M_LightsLamp"): lamp_mask,
}


# ---------- Capturas ----------

AT = 60.0       # la línea de meta, a 60 m del principio del tramo de las capturas


def preview_colors(mats):
    kit.preview_color(mats["M_TowerPanel"], kit.hex_linear("#B4B9C2"), roughness=0.55, metallic=0.12)
    kit.preview_color(mats["M_TowerStructure"], kit.hex_linear("#1A1E26"), roughness=0.34, metallic=0.85)
    kit.preview_color(mats["M_TowerTrim"], kit.hex_linear("#2A2D33"), roughness=0.45, metallic=0.6)
    kit.preview_color(mats["M_TowerGlass"], kit.hex_linear("#0A1119"), roughness=0.05, metallic=0.3)
    glass = next(n for n in mats["M_TowerGlass"].node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    glass.inputs["Emission Color"].default_value = (*kit.hex_linear("#0B2A3A"), 1.0)
    glass.inputs["Emission Strength"].default_value = 0.7
    kit.preview_grate(mats["M_TowerGrate"], kit.hex_linear("#353A42"))
    # Luces: cian o naranja por la máscara A
    tree = mats["M_TowerLight"].node_tree
    tree.nodes.clear()
    out = tree.nodes.new("ShaderNodeOutputMaterial")
    attr = tree.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "Mask"
    mix = tree.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.inputs["A"].default_value = (*kit.hex_linear("#36E7FF"), 1.0)
    mix.inputs["B"].default_value = (*kit.hex_linear("#FF9D32"), 1.0)
    tree.links.new(attr.outputs["Alpha"], mix.inputs["Factor"])
    em = tree.nodes.new("ShaderNodeEmission")
    em.inputs["Strength"].default_value = 1.4     # sin saturar: que se vean el cian y el naranja
    tree.links.new(mix.outputs["Result"], em.inputs["Color"])
    tree.links.new(em.outputs["Emission"], out.inputs["Surface"])
    kit.preview_screen(mats["M_BoardScreen"], 1.5)
    kit.preview_color(mats["M_LightsHousing"], kit.hex_linear("#1A1E26"), roughness=0.34, metallic=0.85)
    kit.preview_color(mats["M_LightsTrim"], kit.hex_linear("#2A2D33"), roughness=0.45, metallic=0.6)
    kit.preview_color(mats["M_LightsReflector"], kit.hex_linear("#3B4049"), roughness=0.32, metallic=0.9)
    # Semáforo con tres columnas encendidas (× 4,5) y dos apagadas (× 0,05), por la máscara A
    tree = mats["M_LightsLamp"].node_tree
    tree.nodes.clear()
    out = tree.nodes.new("ShaderNodeOutputMaterial")
    attr = tree.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "Mask"
    lit = tree.nodes.new("ShaderNodeMath")
    lit.operation = "LESS_THAN"
    lit.inputs[1].default_value = 0.6
    tree.links.new(attr.outputs["Alpha"], lit.inputs[0])
    gain = tree.nodes.new("ShaderNodeMapRange")
    gain.inputs["To Min"].default_value = 0.03
    gain.inputs["To Max"].default_value = 1.6     # encendida (× 4,5 en el juego, con glow)
    tree.links.new(lit.outputs[0], gain.inputs["Value"])
    em = tree.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (*kit.hex_linear("#FF2A14"), 1.0)
    tree.links.new(gain.outputs["Result"], em.inputs["Strength"])
    tree.links.new(em.outputs["Emission"], out.inputs["Surface"])


def preview_set(objs):
    placements = [(objs["StartFinishTower"], 0.0, 0.0, AT, False), (objs["StartLights"], 0.0, 0.0, AT, False)]
    lights = [((30.0, 22.6, AT), kit.hex_linear("#FF9D32"), 800.0),
              ((-24.3, 13.6, AT), kit.hex_linear("#FF9D32"), 800.0),
              ((26.4, 8.0, AT), kit.hex_linear("#36E7FF"), 500.0),
              ((LIGHTS_X, 10.3, AT - 1.2), kit.hex_linear("#FF2A14"), 200.0),
              ((-6.0, 10.0, AT - 5.0), (1.0, 1.0, 1.0), 400.0),       # para ver nudos, semáforo y punta de cerca
              ((36.0, 12.0, AT - 6.0), (1.0, 1.0, 1.0), 600.0)]       # y la cara de atrás de la torre
    return placements, lights


def previews(scene, out, objs, mats):
    details = [
        # Vistas del banco de las fichas (meta y semáforo): cámaras con z hacia atrás, aquí con el signo cambiado
        ("bench", (-38.0, 22.0, AT - 62.0), (4.0, 11.0, AT), 50),
        ("bench_lights", (-14.0, 11.0, AT - 16.0), (LIGHTS_X, 10.3, AT), 50),
        ("detail_node", (-6.6, 11.7, AT - 4.2), (-8.0, bot(-8.0), AT - 1.95), 30),
        ("detail_lights", (-7.4, 10.7, AT - 2.8), (-9.4, 10.3, AT - 0.4), 40),
        ("detail_top", (22.0, 24.5, AT - 9.0), (30.0, 20.5, AT), 40),
        ("detail_window", (21.0, 17.5, AT - 8.0), (28.0, 16.0, AT - 2.0), 45),
        ("detail_back", (39.0, 10.0, AT - 7.0), (33.2, 8.0, AT - 0.5), 50),
        ("detail_tip", (-29.0, 12.0, AT - 8.0), (-23.4, 13.6, AT), 45),
        ("detail_board", (8.0, 9.0, AT - 9.0), (12.0, 10.6, AT), 50),
    ]
    masks = [("masks_tower", (-38.0, 22.0, AT - 62.0), (4.0, 11.0, AT), 50)]
    return kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, details=details, mask_shots=masks,
                                 mask_materials=list(mats.values()))


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS)
