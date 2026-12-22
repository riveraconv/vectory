# Postes de luz del circuito (spec docs/circuito-postes.md v1.1, 2 y 3; ficha designs/pieza-postes.html): los cuatro
# tipos, piezas puntuales, en el mismo .glb.
#
# Uso: art/blender/kit/run_kit.ps1 light_posts
#   Con --drop <objeto o material> quita esa parte antes de comprobar el contrato (para ver que el script falla).
#
# PostMast + PostMastBase (A, mástil voladizo), PostHalo + PostHaloBase (C, columna halo), PostLedArm +
# PostLedArmBase (E, brazo LED) y PostGantry (B, pórtico entero, con sus ménsulas). Poste y base comparten origen y
# ejes: juntos, en llano, dan la pieza completa. En la pista el poste va vertical y la base se inclina con ella: el pie
# del poste entra en la base, que es maciza alrededor (collarín, placa, plataforma y vaso), y a 25° no queda hueco.
# Los L_* van con el poste.
#
# Coordenadas del kit: x lateral, y altura, z avance. A, C y E, lado derecho: x = 0 es el borde de la pista (20 m del
# eje) y +x hacia fuera. B: x = 0 es el eje.
# Máscara: R desgaste (cantos, pernos y primer metro), G suciedad (0,6 en el pie, 0,1 a 3 m), B luz, A = 1.
# UV en metros (detail_on_uv): caras planas, proyección por su eje; cilindros, (arco, largo).
import math
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402
import kit_lib as kit  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

PAINT, METAL, LENS, ACCENT = "M_PostPaint", "M_PostMetal", "M_PostLens", "M_PostAccent"

INFO = {
    "id": "light_posts",
    "anchor": "edge",               # A, C y E; el lateral lo pone quien coloca (B va al eje)
    "module_length": None,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 0.0,
}


def _object(materials):
    return {"role": "point", "kind": "point", "own_name": True, "material_prefixes": ["M_Post"],
            "materials": materials}


CONTRACT = {
    "piece": "LightPosts",
    "objects": {
        "PostMast": _object([PAINT, METAL, LENS, ACCENT]),
        "PostMastBase": _object([METAL]),
        "PostGantry": _object([PAINT, METAL, LENS, ACCENT]),
        "PostHalo": _object([PAINT, METAL, LENS]),
        "PostHaloBase": _object([METAL]),
        "PostLedArm": _object([PAINT, METAL, LENS, ACCENT]),
        "PostLedArmBase": _object([METAL]),
    },
    "lights": {"L_mast": "PostMast", "L_gantry_1": "PostGantry", "L_gantry_2": "PostGantry", "L_halo": "PostHalo",
               "L_ledarm": "PostLedArm"},
    "fx": {},
    "pending_colors": ["KitPostMast", "KitPostGantry", "KitPostHalo", "KitPostLedArm"],
}

# Límites de triángulos, poste y base juntos (3.4 a 3.7)
LIMITS = {("PostMast", "PostMastBase"): 4500, ("PostGantry",): 14000, ("PostHalo", "PostHaloBase"): 5000,
          ("PostLedArm", "PostLedArmBase"): 4000}

# Puntos de luz (3.8): posición, color, medio ángulo y dirección sin normalizar. La energía es provisional: se calibra en
# el juego (5.4)
LIGHT_ENERGY = 8.0
LIGHT_RANGE = 70.0
LIGHTS = {
    "L_mast": ((-4.65, 12.75, 0.0), "KitPostMast", 52.0, (-2.0, -12.75, 0.0)),
    "L_gantry_1": ((9.10, 10.25, 0.0), "KitPostGantry", 60.0, (0.0, -1.0, 0.0)),
    "L_gantry_2": ((-9.10, 10.25, 0.0), "KitPostGantry", 60.0, (0.0, -1.0, 0.0)),
    "L_halo": ((0.46, 8.95, 0.0), "KitPostHalo", 52.0, (-2.0, -8.95, 0.0)),
    "L_ledarm": ((-2.10, 9.95, 0.0), "KitPostLedArm", 60.0, (-2.0, -9.95, 0.0)),
}

# ---------- Medidas (m) ----------

BIG_BEVEL, PROFILE_BEVEL, SMALL_BEVEL = 0.03, 0.015, 0.008     # 3.2
TILT = math.radians(25.0)           # peralte máximo entre poste y base

# Ménsula (3.3)
SLAB_EDGE = 1.60
DECK = (-0.02, 0.10)                # plataforma, y
DECK_X0, DECK_OUT, DECK_HZ = 1.10, 0.65, 0.65
PLATE_BOTTOM = -1.35
BASE_TOP = 0.16                     # placa base, de 0,10 a 0,16
COLLAR = 0.04
CUP_R, CUP_BOTTOM = 0.32, -0.25
FOOT = -0.05                        # pie del poste de A y C

XP_A = 1.75
XP_B = 21.85                        # desde el eje
XP_C = 1.75
XP_E = 0.78
LIP = 2.96                          # labio de la barrera
E_PLATE = (2.94, 3.06)
E_FOOT = 2.90

MAST_R0, MAST_R1, MAST_TOP = 0.24, 0.13, 13.10
HALO_TILT = math.radians(8.0)
ARM_E = math.radians(54.4)          # desde la vertical, hacia la pista

FLAT, EDGE, JOINT = 0, 1, 2         # marca de cada cara para la máscara


# ---------- Malla con marcas y UV por cara ----------

class Mesh(kit.PieceMesh):
    def __init__(self, materials):
        super().__init__(materials)
        self.info = []              # por cara: (marca, UV por vértice o None)
        self.part(lambda p: (0.0, 0.0, 0.0, 1.0), lambda p: (0.0, 0.0))

    def face(self, points, material, uvs=None, mark=FLAT):
        n = len(self.faces)
        super().face(points, material)
        if len(self.faces) > n:
            self.info.append((mark, uvs))


# La malla con una transformación, que puede llevar reflejo (la columna izquierda de B): entonces se invierte el orden
class At:
    def __init__(self, mesh, matrix):
        self.mesh, self.matrix = mesh, matrix
        self.flip = matrix.to_3x3().determinant() < 0.0

    def part(self, mask=None, uv=None):
        self.mesh.part(mask, uv)

    def face(self, points, material, uvs=None, mark=FLAT):
        pts = [tuple(self.matrix @ Vector(p)) for p in points]
        if self.flip:
            pts.reverse()
            uvs = list(reversed(uvs)) if uvs else uvs
        self.mesh.face(pts, material, uvs, mark)


# Las cuatro mallas de un objeto, una por bisel, vistas con la misma transformación
class Set:
    def __init__(self, materials, matrix=None, meshes=None):
        self.materials = materials
        self.meshes = meshes or {k: Mesh(materials) for k in ("big", "profile", "plate", "small", "free")}
        for k, m in self.meshes.items():
            setattr(self, k, At(m, matrix) if matrix is not None else m)

    def placed(self, matrix):
        return Set(self.materials, matrix, self.meshes)


# Marco con su y local en "axis" y su x local lo más cerca posible de "hint"
def axis_frame(origin, axis, hint=(1.0, 0.0, 0.0)):
    y = Vector(axis).normalized()
    x = Vector(hint)
    x = (x - y * x.dot(y)).normalized()
    z = x.cross(y)
    m = Matrix.Identity(4)
    for r in range(3):
        m[r][0], m[r][1], m[r][2], m[r][3] = x[r], y[r], z[r], origin[r]
    return m


def oriented(mesh, points, material, toward, uvs=None, mark=FLAT):
    n = Vector((0.0, 0.0, 0.0))
    for i in range(len(points)):
        a, b = Vector(points[i]), Vector(points[(i + 1) % len(points)])
        n += a.cross(b)
    if n.dot(Vector(toward)) < 0.0:
        points = list(reversed(points))
        uvs = list(reversed(uvs)) if uvs else uvs
    mesh.face(points, material, uvs, mark)


def box(mesh, x0, x1, y0, y1, z0, z1, material):
    mesh.part()
    kit.box(mesh, x0, x1, y0, y1, z0, z1, material)


# Superficie de revolución alrededor de la y local de "frame". El perfil (r, y) se recorre subiendo por fuera (la normal
# va a su derecha). hard: tramos que empiezan con arista viva; marks: tramo → marca. Un extremo con r = 0 cierra en tapa
def lathe(mesh, frame, profile, segments, material, hard=(), marks=None):
    pm = At(mesh, frame) if frame is not None else mesh
    pm.part()
    marks = marks or {}
    ring = [(math.cos(2 * math.pi * k / segments), math.sin(2 * math.pi * k / segments)) for k in range(segments)]
    along = 0.0
    for i in range(len(profile) - 1):
        (r0, y0), (r1, y1) = profile[i], profile[i + 1]
        if i in hard:
            pm.part()
        dr, dy = r1 - r0, y1 - y0
        length = math.hypot(dr, dy)
        mark = marks.get(i, FLAT)
        if r1 < 1e-9 or r0 < 1e-9:
            r, y = (r0, y0) if r1 < 1e-9 else (r1, y1)
            oriented(pm, [(r * c, y, r * s) for c, s in ring], material, (0.0, -dr, 0.0), mark=mark)
            along += length
            continue
        rm = (r0 + r1) * 0.5
        for k in range(segments):
            (c0, s0), (c1, s1) = ring[k], ring[(k + 1) % segments]
            u0, u1 = 2 * math.pi * k / segments * rm, 2 * math.pi * (k + 1) / segments * rm
            pts = [(r0 * c0, y0, r0 * s0), (r0 * c1, y0, r0 * s1), (r1 * c1, y1, r1 * s1), (r1 * c0, y1, r1 * s0)]
            uvs = [(u0, along), (u1, along), (u1, along + length), (u0, along + length)] if abs(dy) > abs(dr) else None
            oriented(pm, pts, material, (dy * (c0 + c1), -2 * dr, dy * (s0 + s1)), uvs, mark)
        along += length


# Superficie entre filas de puntos (mismo número en todas). Cada fila va en sentido antihorario vista desde la punta del
# avance, así la normal sale hacia fuera. closed une el último punto con el primero; skip(fila, tramo) deja sin cara;
# marks: fila → marca; soft_from: tramos que empiezan parte (arista viva a lo largo)
def loft(mesh, rows, material, closed=True, cap0=False, cap1=False, skip=None, marks=None, hard=()):
    mesh.part()
    n = len(rows[0])
    segs = n if closed else n - 1
    marks = marks or {}
    groups, start = [], 0
    for h in sorted(set(hard) | {segs}):
        if h > start:
            groups.append(range(start, h))
        start = h
    for group in groups:
        mesh.part()
        for r in range(len(rows) - 1):
            for i in group:
                if skip is not None and skip(r, i):
                    continue
                j = (i + 1) % n
                mesh.face([rows[r][i], rows[r][j], rows[r + 1][j], rows[r + 1][i]], material, mark=marks.get(r, FLAT))
    if cap0:
        mesh.part()
        mesh.face(list(reversed(rows[0])), material)
    if cap1:
        mesh.part()
        mesh.face(list(rows[-1]), material)


# Rectángulo de semilados hx × hy con las esquinas redondeadas (n tramos), en sentido antihorario desde el lado +x. Con
# groove = (semiancho, hondo), un nervio hundido a lo largo en los lados ±x
def rrect(hx, hy, radius, n, groove=None, inset=0.0):
    hx, hy = hx - inset, hy - inset
    side = []
    if groove:
        w, d = groove
        side = [(hx, -w - d), (hx - d, -w), (hx - d, w), (hx, w + d)]

    def arc(cx, cy, a0):
        return [(cx + radius * math.cos(math.radians(a0 + 90.0 * k / n)),
                 cy + radius * math.sin(math.radians(a0 + 90.0 * k / n))) for k in range(n + 1)]

    out = list(side)
    out += arc(hx - radius, hy - radius, 0) + arc(-hx + radius, hy - radius, 90)
    out += [(-x, -y) for x, y in side]
    out += arc(-hx + radius, -hy + radius, 180) + arc(hx - radius, -hy + radius, 270)
    return out


# Filas (t, hundido) de una junta en V de ancho 2·half en t
def seam(t, half=0.012, depth=0.008):
    return [(t - half, 0.0), (t, depth), (t + half, 0.0)]


# Tornillo de cabeza hexagonal con aristas vivas, apoyado en "base" hacia "normal"
def bolt(mesh, base, normal, radius=0.032, height=0.024, material=METAL):
    n = Vector(normal).normalized()
    hint = (0.0, 0.0, 1.0) if abs(n.z) < 0.9 else (1.0, 0.0, 0.0)
    pm = At(mesh, axis_frame(Vector(base) - n * 0.003, n, hint))
    h = height + 0.003
    ring = [(radius * math.cos(math.pi * k / 3), radius * math.sin(math.pi * k / 3)) for k in range(6)]
    for k in range(6):
        (a, b), (c, d) = ring[k], ring[(k + 1) % 6]
        pm.part()
        oriented(pm, [(a, 0.0, b), (c, 0.0, d), (c, h, d), (a, h, b)], material, (a + c, 0.0, b + d), mark=EDGE)
    pm.part()
    oriented(pm, [(a, h, b) for a, b in ring], material, (0.0, 1.0, 0.0), mark=EDGE)


# Cordón de soldadura recto en el rincón de dos caras de normales u y v, de a a b
def weld(mesh, a, b, u, v, size=0.016, material=METAL):
    a, b, u, v = Vector(a), Vector(b), Vector(u), Vector(v)
    mid = (u + v) * (size * 0.62)
    mesh.part()
    for p, q in ((u * size, mid), (mid, v * size)):
        oriented(mesh, [tuple(a + p), tuple(b + p), tuple(b + q), tuple(a + q)], material, u + v, mark=JOINT)
    for end, out in ((a, a - b), (b, b - a)):
        mesh.part()
        oriented(mesh, [tuple(end), tuple(end + u * size), tuple(end + mid), tuple(end + v * size)], material, out,
                 mark=JOINT)


# Tubo redondo por puntos del plano xy (codos a inglete, normales suaves)
def tube(mesh, points, radius, segments, material):
    pts = [Vector(p) for p in points]
    z = Vector((0.0, 0.0, 1.0))
    rows = []
    for i, p in enumerate(pts):
        ts = []
        if i > 0:
            ts.append((p - pts[i - 1]).normalized())
        if i < len(pts) - 1:
            ts.append((pts[i + 1] - p).normalized())
        t = sum(ts, Vector((0.0, 0.0, 0.0))).normalized()
        n = z.cross(t) / t.dot(ts[0])
        rows.append([tuple(p + n * (radius * math.cos(2 * math.pi * k / segments))
                           + z * (radius * math.sin(2 * math.pi * k / segments))) for k in range(segments)])
    loft(mesh, rows, material)


# Placa del polígono convexo "poly" (x, y, antihorario) entre z0 y z1, con un aligeramiento redondo en "hole" (cx, cy, r)
def holed_plate(mesh, poly, hole, z0, z1, material, segments=16):
    cx, cy, r = hole
    outline, cuts = [], {}
    n = len(poly)
    for i in range(n):
        a, b = poly[i], poly[(i + 1) % n]
        outline.append(a)
        if (a[1] - cy) * (b[1] - cy) < 0.0:
            t = (cy - a[1]) / (b[1] - a[1])
            p = (a[0] + t * (b[0] - a[0]), cy)
            cuts["right" if p[0] > cx else "left"] = len(outline)
            outline.append(p)
    ring = [(cx + r * math.cos(2 * math.pi * k / segments), cy + r * math.sin(2 * math.pi * k / segments))
            for k in range(segments)]

    def walk(i, j):
        out = [outline[i]]
        while i != j:
            i = (i + 1) % len(outline)
            out.append(outline[i])
        return out

    half = segments // 2
    upper = walk(cuts["right"], cuts["left"]) + [ring[k] for k in range(half, -1, -1)]
    lower = walk(cuts["left"], cuts["right"]) + [ring[k % segments] for k in range(segments, half - 1, -1)]
    mesh.part()
    for z, s in ((z0, -1.0), (z1, 1.0)):
        for shape in (upper, lower):
            oriented(mesh, [(p[0], p[1], z) for p in shape], material, (0.0, 0.0, s))
    for i in range(len(outline)):
        a, b = outline[i], outline[(i + 1) % len(outline)]
        mesh.face([(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], material)
    for k in range(segments):
        a, b = ring[k], ring[(k + 1) % segments]
        mesh.face([(b[0], b[1], z0), (a[0], a[1], z0), (a[0], a[1], z1), (b[0], b[1], z1)], material)


# Marco rectangular mirando abajo: hueco (x0, x1, z0, z1), ancho de la moldura, de y1 (arriba) a y0 (abajo), y el
# difusor dentro, hundido, en y = lens
def lens_frame(s, x0, x1, z0, z1, width, y1, y0, lens, material):
    c = 0.005
    profile = [(width, y1), (width, y0 + c), (width - c, y0), (c, y0), (0.0, y0 + c), (0.0, lens)]

    def corners(o, y):
        return [(x0 - o, y, z0 - o), (x1 + o, y, z0 - o), (x1 + o, y, z1 + o), (x0 - o, y, z1 + o)]

    sides = [(0.0, 0.0, -1.0), (1.0, 0.0, 0.0), (0.0, 0.0, 1.0), (-1.0, 0.0, 0.0)]
    for k in range(4):
        s.free.part()
        for i in range(len(profile) - 1):
            (o0, ya), (o1, yb) = profile[i], profile[i + 1]
            a, b = corners(o0, ya), corners(o1, yb)
            out = Vector(sides[k]) * (ya - yb) + Vector((0.0, o1 - o0, 0.0))
            oriented(s.free, [a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]], material, out,
                     mark=EDGE if i in (1, 3) else FLAT)
    s.free.part()
    oriented(s.free, corners(0.0, lens), LENS, (0.0, -1.0, 0.0))


# Unión embridada: dos bridas con su rendija alrededor de un tubo de radio r, centradas en la y local
def flange_ring(mesh, frame, r, segments, material, grow=0.025, half=0.05, split=True):
    if not split:
        lathe(mesh, frame, [(r - 0.004, -half), (r + grow, -half + 0.012), (r + grow, half - 0.012), (r - 0.004, half)],
              segments, material, marks={0: EDGE, 2: EDGE})
        return
    lathe(mesh, frame, [(r - 0.004, -half), (r + grow, -half + 0.012), (r + grow, -0.007), (r + grow - 0.012, 0.0),
                        (r + grow, 0.007), (r + grow, half - 0.012), (r - 0.004, half)], segments, material,
          marks={0: EDGE, 2: JOINT, 3: JOINT, 5: EDGE})


# Tapa de registro sobre una superficie: marco y tapa con 4 tornillos. frame: origen en la superficie, y local hacia
# fuera, x local a lo ancho
def hatch(s, frame, width, height, sink=0.03):
    b = At(s.small, frame)
    w, h = width / 2, height / 2
    box(b, -w - 0.018, w + 0.018, -sink, 0.006, -h - 0.018, h + 0.018, METAL)
    box(b, -w, w, -0.01, 0.016, -h, h, METAL)
    for sx in (-1, 1):
        for sz in (-1, 1):
            p = frame @ Vector((sx * (w - 0.022), 0.016, sz * (h - 0.028)))
            bolt(s.free, p, frame.to_3x3() @ Vector((0.0, 1.0, 0.0)), 0.011, 0.007)


# ---------- Ménsula (3.3) ----------

# Eje del poste en xp desde el borde de la pista. foot_r: radio del pie (A y C, con collarín y vaso); None en B
def bracket(s, xp, foot_r=None):
    x1 = xp + DECK_OUT
    box(s.big, DECK_X0, x1, DECK[0], DECK[1], -DECK_HZ, DECK_HZ, METAL)
    box(s.plate, SLAB_EDGE, SLAB_EDGE + 0.05, PLATE_BOTTOM, DECK[0], -0.55, 0.55, METAL)
    px = SLAB_EDGE + 0.05
    for z in (-0.46, 0.46):
        for y in (-0.22, -0.66, -1.12):
            bolt(s.free, (px, y, z), (1.0, 0.0, 0.0), 0.04, 0.03)
    # Cartelas: del borde de fuera de la plataforma al pie de la placa
    tip = x1 - 0.03
    poly = [(px, PLATE_BOTTOM + 0.03), (px + 0.05, PLATE_BOTTOM + 0.03), (tip, DECK[0] - 0.05), (tip, DECK[0]),
            (px, DECK[0])]
    for z in (-0.35, 0.35):
        holed_plate(s.small, poly, (px + 0.26, DECK[0] - 0.29, 0.14), z - 0.02, z + 0.02, METAL)
        side = 1.0 if z > 0 else -1.0
        weld(s.free, (px, DECK[0], z + side * 0.02), (tip - 0.03, DECK[0], z + side * 0.02), (0, -1, 0), (0, 0, side))
        weld(s.free, (px, PLATE_BOTTOM + 0.04, z + side * 0.02), (px, DECK[0], z + side * 0.02), (1, 0, 0),
             (0, 0, side))
    # Placa base con 8 pernos y 4 rigidizadores
    box(s.plate, xp - 0.45, xp + 0.45, DECK[1], BASE_TOP, -0.45, 0.45, METAL)
    if foot_r is None:
        spots = [(dx, dz) for dx in (-0.39, 0.39) for dz in (-0.36, 0.0, 0.36)] + [(0.0, -0.415), (0.0, 0.415)]
        for sx in (-1, 1):
            for z in (-0.2, 0.2):
                shape = [(0.26, 0.0), (0.43, 0.0), (0.43, 0.02), (0.30, 0.26), (0.26, 0.26)]
                kit.prism(_part(s.small), [(xp + sx * a, BASE_TOP + b) for a, b in shape], z - 0.0125, z + 0.0125,
                          METAL)
        drop = [(xp, DECK[0]), (xp, -0.40), (xp - 0.08, -0.50), (px, -0.50)]
    else:
        spots = [(sx * a, sz * b) for a, b in ((0.395, 0.17), (0.17, 0.395)) for sx in (-1, 1) for sz in (-1, 1)]
        rc = collar_radius(foot_r)
        for k in range(4):
            frame = Matrix.Translation((xp, BASE_TOP, 0.0)) @ Matrix.Rotation(math.radians(45 + 90 * k), 4, "Y")
            fin(_part(At(s.free, frame)), [(0.59, 0.0), (0.59, 0.016), (rc + 0.02, 0.10), (rc - 0.012, 0.10),
                                           (rc - 0.012, 0.0)], 0.0125, 0.005)
        # Collarín: aro de 4 cm y, dentro, la junta, maciza: el poste la atraviesa a cualquier inclinación
        top = BASE_TOP + COLLAR
        lathe(s.free, Matrix.Translation((xp, 0.0, 0.0)),
              [(rc, BASE_TOP), (rc, top - 0.008), (rc - 0.008, top),
               (rc - 0.04, top), (rc - 0.048, top - 0.012), (0.0, top - 0.012)], 24, METAL, hard=(5,),
              marks={1: EDGE, 3: EDGE})
        # Vaso bajo la plataforma
        lathe(s.free, Matrix.Translation((xp, 0.0, 0.0)),
              [(0.0, CUP_BOTTOM), (CUP_R - 0.03, CUP_BOTTOM), (CUP_R, CUP_BOTTOM + 0.03), (CUP_R, DECK[0] - 0.016),
               (CUP_R + 0.016, DECK[0])], 24, METAL, hard=(1,), marks={1: EDGE, 3: JOINT})
        drop = [(xp + 0.1, CUP_BOTTOM), (xp + 0.1, -0.41), (xp + 0.03, -0.50), (px, -0.50)]
    for dx, dz in spots:
        bolt(s.free, (xp + dx, BASE_TOP, dz), (0.0, 1.0, 0.0), 0.034, 0.03)
    # Paso de cables, con un racor en cada extremo
    tube(s.free, [(x, y, 0.0) for x, y in drop], 0.03, 24, METAL)
    bolt(s.free, (drop[0][0], drop[0][1], 0.0), (0.0, -1.0, 0.0), 0.05, 0.035)
    bolt(s.free, (px, -0.50, 0.0), (1.0, 0.0, 0.0), 0.05, 0.035)


def _part(mesh):
    mesh.part()
    return mesh


# Radio del collarín: el poste inclinado 25° respecto a la base sale entero por su cara de arriba
def collar_radius(foot_r):
    return foot_r / math.cos(TILT) + (BASE_TOP + COLLAR) * math.tan(TILT) + 0.02


# ---------- A · Mástil voladizo (3.4) ----------

def mast_r(y):
    return MAST_R0 + (MAST_R1 - MAST_R0) * kit.clamp01((y - BASE_TOP) / (MAST_TOP - BASE_TOP))


def build_mast(materials):
    s = Set(materials)
    xp = XP_A
    axis = Matrix.Translation((xp, 0.0, 0.0))
    seg = 24
    lathe(s.free, axis, [(MAST_R0, FOOT), (mast_r(1.0), 1.0), (mast_r(3.0), 3.0),
                         (mast_r(MAST_TOP - 0.015), MAST_TOP - 0.015), (MAST_R1 - 0.015, MAST_TOP), (0.0, MAST_TOP)],
          seg, METAL, hard=(4,), marks={3: EDGE})
    hatch(s, axis_frame((xp + mast_r(1.2) + 0.002, 1.2, 0.0), (1, 0, 0), (0, 0, -1)), 0.16, 0.50, sink=0.06)
    for y in (4.5, 9.0):
        flange_ring(s.free, Matrix.Translation((xp, y, 0.0)), mast_r(y), seg, METAL, split=y < 5.0)
    # Anillo azul en su collarín
    r = mast_r(3.4)
    lathe(s.free, Matrix.Translation((xp, 3.40, 0.0)),
          [(r - 0.004, -0.07), (0.258, -0.058), (0.258, 0.058), (r - 0.004, 0.07)], seg, METAL,
          marks={0: EDGE, 2: EDGE})
    arc = [math.radians(-108 + 36 * k) for k in range(7)]
    lathe(s.free, Matrix.Translation((xp, 3.40, 0.0)), [(0.27 + 0.05 * math.cos(a), 0.05 * math.sin(a)) for a in arc],
          seg, ACCENT)
    # Brazo de 6,80 m, 3° hacia arriba
    c, sn = math.cos(math.radians(3.0)), math.sin(math.radians(3.0))
    centre = Vector((-1.55, 13.05, 0.0))
    d = Vector((-c, sn, 0.0))
    fm, length = kit.segment_frame(centre - d * 3.4, centre + d * 3.4, up=(0.0, 1.0, 0.0))

    def arm_half(t):
        k = t / length
        return 0.18 + (0.15 - 0.18) * k, 0.17 + (0.10 - 0.17) * k

    ts = [(0.0, 0.02), (0.02, 0.0)] + seam(1.35) + seam(3.6) + [(length - 0.02, 0.0), (length, 0.02)]
    rows = []
    for t, inset in ts:
        hx, hy = arm_half(t)
        rows.append([(x, y, t) for x, y in rrect(hx, hy, 0.03, 2, groove=(0.022, 0.012), inset=inset)])
    loft(At(s.free, fm), rows, PAINT, cap0=True, cap1=True,
         marks={0: EDGE, 2: JOINT, 3: JOINT, 5: JOINT, 6: JOINT, 8: EDGE})
    # Nudo: abrazadera (dos mejillas con 4 pernos pasantes y manguito) y tornapunta de 1,2 m a 45°
    for side in (-1.0, 1.0):
        za, zb = sorted((side * 0.176, side * 0.205))
        box(s.small, xp - 0.19, xp + 0.17, 12.60, 13.02, za, zb, METAL)
        for dx, y in ((-0.12, 12.665), (0.10, 12.95)):
            bolt(s.free, (xp + dx, y, side * 0.205), (0.0, 0.0, side), 0.026, 0.02)
    r = mast_r(12.5)
    lathe(s.free, Matrix.Translation((xp, 0.0, 0.0)), [(r - 0.004, 12.40), (0.172, 12.415), (0.172, 12.74),
                                                              (0.125, 12.755)], seg, METAL, marks={0: EDGE})
    foot = Vector((xp - mast_r(11.95) + 0.015, 11.93, 0.0))
    head = foot + Vector((-1.0, 1.0, 0.0)) * (1.2 / math.sqrt(2.0))
    fb, lb = kit.segment_frame(foot, head, up=(0.0, 0.0, 1.0))
    loft(At(s.free, fb), [[(x, y, t) for x, y in rrect(0.05, 0.06, 0.015, 2)] for t in (-0.04, lb)], METAL)
    box(s.small, xp - mast_r(11.9) - 0.012, xp - 0.05, 11.80, 12.06, -0.085, 0.085, METAL)
    pad = kit.segment_frame(centre - d * (centre.x * -1.0 + head.x + 0.13), centre - d * (centre.x * -1.0 + head.x
                                                                                          - 0.13), up=(0, 1, 0))[0]
    hy = arm_half(3.4 - (head.x - centre.x) / c)[1]
    box(At(s.small, pad), -0.085, 0.085, -hy - 0.014, -hy + 0.03, 0.0, 0.26, METAL)
    # Luminaria: carcasa, aletas, soportes, marco con el difusor y filos azules
    cx, y0, y1 = -4.65, 12.85, 13.05
    rows = []
    for x, inset in [(cx - 1.25, 0.02), (cx - 1.23, 0.0)] + seam(cx - 0.9) + seam(cx + 0.9) + [(cx + 1.23, 0.0),
                                                                                               (cx + 1.25, 0.02)]:
        rows.append([(x, (y0 + y1) / 2 + a, b) for a, b in rrect(0.10, 0.40, 0.03, 2, inset=inset)])
    loft(s.free, rows, PAINT, cap0=True, cap1=True, marks={0: EDGE, 2: JOINT, 3: JOINT, 5: JOINT, 6: JOINT, 8: EDGE})
    for k in range(5):
        x = cx - 1.10 + 0.165 * k
        frame = Matrix.Translation((x, y1 - 0.01, 0.0)) @ Matrix.Rotation(math.radians(-90.0), 4, "Y")
        fin(_part(At(s.free, frame)), [(0.33, 0.0), (0.33, 0.04), (0.30, 0.07), (-0.30, 0.07), (-0.33, 0.04),
                                       (-0.33, 0.0)], 0.011, 0.004)
    for x in (-4.62, -3.72):
        for side in (-1.0, 1.0):
            angle_clip(s.small, x, 0.07, side, 0.150, 0.250, y1 - 0.01, y1 + 0.17, 0.022, up=True)
            bolt(s.free, (x, y1 + 0.018, side * 0.212), (0, 1, 0), 0.02, 0.014)
            bolt(s.free, (x, y1 + 0.115, side * 0.172), (0, 0, side), 0.02, 0.014)
    lens_frame(s, cx - 1.15, cx + 1.15, -0.31, 0.31, 0.04, y0 + 0.004, 12.83, 12.84, METAL)
    for side in (-1.0, 1.0):
        za, zb = sorted((side * 0.39, side * 0.43))
        s.free.part()
        for face in _box_faces(cx - 1.20, cx + 1.20, 12.935, 12.965, za, zb):
            s.free.part()
            oriented(s.free, face[0], ACCENT, face[1])
    return s


# Caras de una caja sueltas (con arista viva): [(puntos, normal)]
def _box_faces(x0, x1, y0, y1, z0, z1):
    return [([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], (0, -1, 0)),
            ([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], (0, 1, 0)),
            ([(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], (0, 0, -1)),
            ([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], (0, 0, 1)),
            ([(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)], (-1, 0, 0)),
            ([(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], (1, 0, 0))]


def build_mast_base(materials):
    s = Set(materials)
    bracket(s, XP_A, MAST_R0)
    return s


# ---------- B · Pórtico de luz (3.5) ----------

COL_HX, COL_HZ, COL_CH = 0.275, 0.375, 0.06
SLOT = (3.2, 10.2, 0.03, 0.015)      # filo azul: y, semiancho y hundido
BEAM = (22.3, 11.30, 0.45, 0.65)     # medio largo, centro y, semialto y semiancho
TRAY = (10.655, 10.905, 0.30)        # cajón inferior: y y semiancho
STRIP = (20.5, 0.16, 10.64)          # tira continua: medio largo, semiancho e y
LAMP_X = (4.35, 13.85)


def build_gantry(materials):
    s = Set(materials)
    for sx in (1.0, -1.0):
        # Lado derecho en coordenadas del borde (x = 0 a 20 m del eje); el izquierdo, reflejado
        m = Matrix.Diagonal((sx, 1.0, 1.0, 1.0)) @ Matrix.Translation((kit.TRACK_HALF_WIDTH, 0.0, 0.0))
        gantry_side(s.placed(m))
    # Viga: cajón con juntas cada 2,75 m, nervio a los lados y tapas en los extremos
    bx, by, bh, bw = BEAM
    ts = [(-bx, 0.02), (-bx + 0.02, 0.0)]
    joints = [2.75 * k for k in range(-8, 9)]
    for j in joints:
        ts += seam(j, 0.014, 0.010)
    ts += [(bx - 0.02, 0.0), (bx, 0.02)]
    rows = [[(x, by - b, a) for a, b in rrect(bw, bh, 0.03, 2, groove=(0.05, 0.02), inset=i)] for x, i in ts]
    marks = {0: EDGE, len(ts) - 2: EDGE}
    for k in range(len(joints)):
        marks[2 + 3 * k] = marks[3 + 3 * k] = JOINT
    loft(s.free, rows, PAINT, cap0=True, cap1=True, marks=marks)
    for sx in (-1.0, 1.0):
        xa, xb = sorted((sx * (bx - 0.01), sx * (bx + 0.025)))
        box(s.profile, xa, xb, by - 0.37, by + 0.37, -0.57, 0.57, METAL)
        for y in (-0.29, 0.29):
            for z in (-0.48, 0.0, 0.48):
                bolt(s.free, (sx * (bx + 0.025), by + y, z), (sx, 0.0, 0.0), 0.028, 0.02)
    # Tornillos de los paneles, a los dos lados de cada junta, por las dos caras
    for j in joints:
        for side in (-1.0, 1.0):
            for dy in (-0.34, 0.34):
                bolt(s.free, (j + math.copysign(0.07, j + 0.01), by + dy, side * bw), (0.0, 0.0, side), 0.020, 0.012)
    # Cajón inferior, con bridas atornilladas a la viga
    ty0, ty1, tw = TRAY
    rows = [[(x, (ty0 + ty1) / 2 - b, a) for a, b in rrect(tw, (ty1 - ty0) / 2, 0.015, 2, inset=i)]
            for x, i in ((-bx, 0.012), (-bx + 0.012, 0.0), (bx - 0.012, 0.0), (bx, 0.012))]
    loft(s.free, rows, METAL, cap0=True, cap1=True, marks={0: EDGE, 2: EDGE})
    for k in range(-3, 4):
        x = 5.5 * k
        for side in (-1.0, 1.0):
            angle_clip(s.small, x, 0.07, side, tw - 0.004, tw + 0.11, ty0 + 0.03, by - bh + 0.01, 0.024, up=False)
            bolt(s.free, (x, by - bh - 0.014, side * (tw + 0.066)), (0.0, -1.0, 0.0), 0.02, 0.014)
            bolt(s.free, (x, 10.74, side * (tw + 0.02)), (0.0, 0.0, side), 0.02, 0.014)
    # Tira continua en su canal
    lens_frame(s, -STRIP[0], STRIP[0], -STRIP[1], STRIP[1], 0.03, ty0 + 0.004, 10.625, STRIP[2], METAL)
    # Luminarias: carcasa, aletas a los lados, colgadores y difusor
    for x in (-LAMP_X[1], -LAMP_X[0], LAMP_X[0], LAMP_X[1]):
        rows = [[(x + t, 10.50 - b, a) for a, b in rrect(0.50, 0.14, 0.03, 2, inset=i)]
                for t, i in [(-0.80, 0.02), (-0.78, 0.0)] + seam(-0.55) + seam(0.55) + [(0.78, 0.0), (0.80, 0.02)]]
        loft(s.free, rows, METAL, cap0=True, cap1=True,
             marks={0: EDGE, 2: JOINT, 3: JOINT, 5: JOINT, 6: JOINT, 8: EDGE})
        for side in (-1.0, 1.0):
            for k in range(8):
                frame = Matrix.Translation((x - 0.42 + 0.12 * k, 10.50, side * 0.49)) \
                    @ Matrix.Rotation(math.radians(-90.0 * side), 4, "Y") \
                    @ Matrix.Rotation(math.radians(-90.0), 4, "Z")
                fin(_part(At(s.free, frame)), [(0.09, 0.0), (0.075, 0.05), (-0.075, 0.05), (-0.09, 0.0)], 0.012, 0.004)
            for dx in (-0.67, 0.67):
                angle_clip(s.small, x + dx, 0.06, side, 0.40, 0.52, 10.62, by - bh + 0.01, 0.024, up=False)
                bolt(s.free, (x + dx, by - bh - 0.014, side * 0.475), (0.0, -1.0, 0.0), 0.02, 0.014)
        lens_frame(s, x - 0.70, x + 0.70, -0.40, 0.40, 0.04, 10.364, 10.338, 10.35, METAL)
    return s


def gantry_side(s):
    xp = XP_B - kit.TRACK_HALF_WIDTH
    bracket(s, xp)
    y0, y1, sw, sd = SLOT
    face = xp - COL_HX

    def section(y, d):
        # (z, x) en sentido antihorario visto desde arriba; los dos puntos ±sw son los bordes de la ranura del filo
        hz, hx, c = COL_HZ - d, COL_HX - d, COL_CH
        pts = [(-hz + c, -hx), (-sw, -hx), (sw, -hx), (hz - c, -hx), (hz, -hx + c), (hz, hx - c), (hz - c, hx),
               (-hz + c, hx), (-hz, hx - c), (-hz, -hx + c)]
        return [(xp + x, y, z) for z, x in pts]

    ts = [(BASE_TOP - 0.01, 0.0), (1.16, 0.0)] + seam(2.96) + [(y0, 0.0)] + seam(5.76) + seam(8.56) + [(y1, 0.0),
                                                                                                    (11.55, 0.0)]
    slot_rows = [k for k, (y, _) in enumerate(ts) if y0 - 1e-6 <= y <= y1 + 1e-6]
    marks = {k: JOINT for k, (y, d) in enumerate(ts[:-1]) if d > 0.0 or ts[k + 1][1] > 0.0}
    rows = [section(y, d) for y, d in ts]
    loft(s.free, rows, PAINT, skip=lambda r, i: i == 1 and r in slot_rows[:-1], marks=marks, cap1=True)
    # Ranura del filo azul: paredes, extremos y el filo, hundido
    bottom = face + sd
    for z, toward in ((-sw, 1.0), (sw, -1.0)):
        s.free.part()
        for r in slot_rows[:-1]:
            a, b = rows[r][1 if z < 0 else 2], rows[r + 1][1 if z < 0 else 2]
            oriented(s.free, [a, b, (bottom, b[1], z), (bottom, a[1], z)], METAL, (0.0, 0.0, toward))
    for y, toward in ((y0, 1.0), (y1, -1.0)):
        s.free.part()
        oriented(s.free, [(face, y, -sw), (face, y, sw), (bottom, y, sw), (bottom, y, -sw)], METAL,
                 (0.0, toward, 0.0))
    s.free.part()
    oriented(s.free, [(bottom, y0, -sw), (bottom, y0, sw), (bottom, y1, sw), (bottom, y1, -sw)], ACCENT,
             (-1.0, 0.0, 0.0))
    # Soldadura al pie, por las cuatro caras
    for a, b, n in (((-COL_HX, -0.315), (-COL_HX, 0.315), (-1, 0, 0)), ((COL_HX, -0.315), (COL_HX, 0.315), (1, 0, 0)),
                    ((-0.215, -COL_HZ), (0.215, -COL_HZ), (0, 0, -1)), ((-0.215, COL_HZ), (0.215, COL_HZ), (0, 0, 1))):
        weld(s.free, (xp + a[0], BASE_TOP, a[1]), (xp + b[0], BASE_TOP, b[1]), (0, 1, 0), n)
    hatch(s, axis_frame((xp + COL_HX, 1.35, 0.0), (1, 0, 0), (0, 0, -1)), 0.24, 0.60)
    # Cartelas de 1,2 m en el encuentro con la viga, una por cada lado del cajón inferior, con sus pletinas atornilladas
    by = BEAM[1] - BEAM[2]
    for z in (-0.34, 0.34):
        poly = [(face - 1.2, by), (face - 1.2, by - 0.05), (face - 0.05, by - 1.2), (face, by - 1.2), (face, by)]
        holed_plate(s.small, poly, (face - 0.38, by - 0.38, 0.17), z - 0.02, z + 0.02, METAL, segments=24)
    box(s.small, face - 0.02, face + 0.01, by - 1.24, by - 0.26, -0.365, -0.30, METAL)
    box(s.small, face - 0.02, face + 0.01, by - 1.24, by - 0.26, 0.30, 0.365, METAL)
    # Unión de la columna con la viga: collarín
    rows = []
    for y, grow in ((10.60, -0.004), (10.615, 0.02), (10.84, 0.02), (10.855, 0.02)):
        rows.append([p for k, p in enumerate(section(y, -grow)) if k not in (1, 2)])
    loft(s.free, rows, METAL, marks={0: EDGE})


# ---------- C · Columna halo (3.6) ----------

def halo_axis(t):
    return Vector((XP_C - t * math.sin(HALO_TILT), t * math.cos(HALO_TILT), 0.0))


HALO_DIR = halo_axis(1.0) - halo_axis(0.0)
HALO_OUT = Vector((math.cos(HALO_TILT), math.sin(HALO_TILT), 0.0))
HEAD_T = 9.11 / math.cos(HALO_TILT)          # la cabeza, a y = 9,11
HALO_T = HEAD_T + 0.05                       # el halo, 5 cm más arriba por el eje, como en la ficha


def halo_r(t):
    return 0.15 + (0.09 - 0.15) * kit.clamp01((t - 0.2) / 9.0)


def build_halo(materials):
    s = Set(materials)
    xp, seg = XP_C, 32
    # Zócalo vertical con el corte de arriba a la inclinación de la columna. El eje de la columna pasa por (1,75; 0), así
    # que a y = 0,50 va 7 cm hacia la pista respecto al del zócalo: el corte lleva una brida inclinada, alargada hacia
    # ese lado, que apoya en el zócalo y recoge el pie entero de la columna
    slope = math.tan(HALO_TILT)
    ring = [(math.sin(2 * math.pi * k / seg), math.cos(2 * math.pi * k / seg)) for k in range(seg)]   # (x, z)
    rows = [[(xp + 0.2 * x, y0 + up * slope * 0.2 * x, 0.2 * z) for x, z in ring] for y0, up in ((FOOT, 0.0), (0.48, 1.0))]
    loft(s.free, rows, METAL)
    b_axis = HALO_DIR.cross(HALO_OUT)
    top = 0.5 * math.cos(HALO_TILT)              # la cara de arriba de la brida, por el eje de la columna
    shift = 0.5 * math.sin(HALO_TILT)            # del eje de la columna al del zócalo, en la brida

    def plate(t, r):
        out = []
        for k in range(26):
            a = math.radians(-90 + (15 * k if k < 13 else 15 * (k - 1)))
            c = shift if k < 13 else 0.0
            out.append(tuple(halo_axis(t) + HALO_OUT * (c + r * math.cos(a)) + b_axis * (r * math.sin(a))))
        return out

    loft(s.free, [plate(top - 0.045, 0.212), plate(top - 0.008, 0.212), plate(top, 0.204)], METAL, cap0=True, cap1=True,
         marks={1: EDGE})
    for a, c in ((48, shift), (-48, shift), (132, 0.0), (-132, 0.0)):
        a = math.radians(a)
        bolt(s.free, halo_axis(top) + HALO_OUT * (c + 0.182 * math.cos(a)) + b_axis * (0.182 * math.sin(a)), HALO_DIR,
             0.016, 0.014)
    lathe(s.free, axis_frame(halo_axis(top), HALO_DIR), [(0.166, 0.0), (0.158, 0.014), (0.132, 0.020)], seg, METAL,
          marks={0: JOINT, 1: JOINT})
    # Columna con la ranura de 2 cm en la cara de fuera
    depth, half = 0.012, 0.01

    def at(t, a, r):
        return tuple(halo_axis(t) + HALO_OUT * (r * math.cos(a)) + b_axis * (r * math.sin(a)))

    ts = [0.45, 1.2, 3.05, HEAD_T - 0.04]
    main, walls, floor = [], [[], []], []
    for t in ts:
        r = halo_r(t)
        d = math.asin(half / r)
        main.append([at(t, d + (2 * math.pi - 2 * d) * k / 28, r) for k in range(29)])
        inner = r - depth
        di = math.asin(half / inner)
        walls[0].append([at(t, di, inner), at(t, d, r)])
        walls[1].append([at(t, -d, r), at(t, -di, inner)])
        floor.append([at(t, -di, inner), at(t, di, inner)])
    loft(s.free, main, PAINT, closed=False)
    loft(s.free, walls[0], PAINT, closed=False)
    loft(s.free, walls[1], PAINT, closed=False)
    s.free.part()
    for r in range(len(ts) - 1):
        s.free.face([floor[r][0], floor[r][1], floor[r + 1][1], floor[r + 1][0]], PAINT, mark=JOINT)
    t = 1.45
    hatch(s, axis_frame(halo_axis(t) + HALO_OUT * (halo_r(t) + 0.002), HALO_OUT, (0, 0, -1)), 0.10, 0.34, sink=0.04)
    # Cabeza: disco de canto redondeado, con el labio de la lente por debajo
    head = axis_frame(halo_axis(HEAD_T), HALO_DIR)
    lathe(s.free, head, [(0.48, -0.070), (0.488, -0.08), (0.52, -0.08), (0.541, -0.071), (0.55, -0.05), (0.55, 0.05),
                         (0.541, 0.071), (0.52, 0.08), (0.13, 0.085), (0.12, 0.115), (0.105, 0.12), (0.0, 0.12)],
          seg, METAL, hard=(8, 11), marks={0: EDGE, 9: EDGE})
    # Lente cóncava: 2 cm más alta en el centro. La columna la atraviesa con un remate
    lathe(s.free, head, [(0.09, -0.048), (0.29, -0.054), (0.48, -0.072)], seg, LENS)
    r = halo_r(HEAD_T)
    lathe(s.free, head, [(r - 0.003, -0.15), (r + 0.03, -0.085), (r + 0.03, -0.040)], seg, METAL, marks={0: EDGE})
    # 12 aletas radiales por arriba
    for k in range(12):
        fm = head @ Matrix.Rotation(2 * math.pi * k / 12, 4, "Y")
        shape = [(0.49, 0.075), (0.47, 0.13), (0.18, 0.13), (0.17, 0.075)]
        s.free.part()
        fin(At(s.free, fm), shape, 0.010, 0.004)
    # Halo y su cuna, que abraza un tercio del tubo por fuera y por arriba (por abajo se ve la luz)
    halo = axis_frame(halo_axis(HALO_T), HALO_DIR)
    major = 52
    arc = [math.radians(100 + 30 * k) for k in range(9)]
    lathe(s.free, halo, [(0.95 + 0.07 * math.cos(a), 0.07 * math.sin(a)) for a in arc], major, LENS)
    arc = [math.radians(-20 + 40 * k) for k in range(4)]
    cradle = [(0.95 + 0.084 * math.cos(a), 0.084 * math.sin(a)) for a in arc]
    ends = [(0.95 + 0.066 * math.cos(a), 0.066 * math.sin(a)) for a in (arc[0], arc[-1])]
    lathe(s.free, halo, [ends[0]] + cradle + [ends[1]], major, METAL, hard=(1, 4), marks={0: EDGE, 4: EDGE})
    # Tres radios de perfil fino
    for k in range(3):
        fm = halo @ Matrix.Rotation(2 * math.pi * k / 3, 4, "Y")
        rows = []
        for x, hy, hz in ((0.50, 0.024, 0.034), (0.62, 0.015, 0.022), (0.80, 0.013, 0.018), (0.895, 0.020, 0.028)):
            rows.append([(x, a, b) for a, b in rrect(hy, hz, 0.010, 1)])
        loft(At(s.free, fm), rows, METAL)
    return s


# Escuadra en L extruida en x (centro x, semiancho w): ala vertical pegada a z = side·z0 y ala horizontal hasta z1,
# abajo (up) o arriba
def angle_clip(mesh, x, w, side, z0, z1, y0, y1, thick, up):
    if up:
        shape = [(z0, y0), (z1, y0), (z1, y0 + thick), (z0 + thick, y0 + thick), (z0 + thick, y1), (z0, y1)]
    else:
        shape = [(z0, y0), (z0 + thick, y0), (z0 + thick, y1 - thick), (z1, y1 - thick), (z1, y1), (z0, y1)]
    pts = [(side * z, y) for z, y in shape]
    mesh.part()
    for xs, sx in ((x - w, -1.0), (x + w, 1.0)):
        oriented(mesh, [(xs, y, z) for z, y in pts], METAL, (sx, 0.0, 0.0))
    for i in range(6):
        (za, ya), (zb, yb) = shape[i], shape[(i + 1) % 6]
        # shape va en sentido antihorario en (z, y): la normal hacia fuera es (dy, −dz)
        oriented(mesh, [(x - w, ya, side * za), (x + w, ya, side * za), (x + w, yb, side * zb), (x - w, yb, side * zb)],
                 METAL, (0.0, za - zb, side * (yb - ya)))


# Aleta: polígono (x, y) de grueso 2·half en z, con los cantos de arriba y de fuera achaflanados
def fin(mesh, shape, half, c, last=0):
    # El polígono va en sentido antihorario y empieza por el pie; su último lado (y "last" más) va contra la pieza y no
    # lleva cara
    n = len(shape)
    segs = n - 1 - last
    y0 = min(p[1] for p in shape)
    xs = [p[0] for p in shape]
    mid = (min(xs) + max(xs)) / 2
    small = [(p[0] - math.copysign(c, p[0] - mid), p[1] - (c if p[1] > y0 + 1e-6 else 0.0)) for p in shape]
    for side in (-1.0, 1.0):
        oriented(mesh, [(x, y, side * half) for x, y in small], METAL, (0.0, 0.0, side))
        for i in range(segs):
            j = i + 1
            out = (shape[j][1] - shape[i][1], shape[i][0] - shape[j][0], side * 0.05)
            oriented(mesh, [(*small[i], side * half), (*small[j], side * half), (*shape[j], side * (half - c)),
                            (*shape[i], side * (half - c))], METAL, out, mark=EDGE)
    for i in range(segs):
        j = i + 1
        out = (shape[j][1] - shape[i][1], shape[i][0] - shape[j][0], 0.0)
        oriented(mesh, [(*shape[i], half - c), (*shape[j], half - c), (*shape[j], c - half), (*shape[i], c - half)],
                 METAL, out)


def build_halo_base(materials):
    s = Set(materials)
    bracket(s, XP_C, 0.20)
    return s


# ---------- E · Brazo LED (3.7) ----------

ELBOW_Y = 8.25
ARM_LEN = 6.60
LED = (0.20, 6.50, 0.10, 0.05, 0.015)     # tira: de t a t por el brazo, semiancho, filo azul a cada lado y hundido


def led_r(y):
    return 0.20 + (0.15 - 0.20) * kit.clamp01((y - E_PLATE[1]) / (ELBOW_Y - E_PLATE[1]))


# Semialto del brazo: 0,34 → 0,22 m y 5 cm de bisel por fuera a cada lado, como la extrusión de la maqueta (con él, el
# arranque iguala la rótula de Ø 0,44 × 0,40 y por debajo caben la tira y los dos filos)
def led_half(t):
    return 0.17 + (0.11 - 0.17) * t / ARM_LEN + 0.05


def build_ledarm(materials):
    s = Set(materials)
    seg = 32
    axis = Matrix.Translation((XP_E, 0.0, 0.0))
    lathe(s.free, axis, [(0.20, E_FOOT), (0.20, E_PLATE[1]), (led_r(4.06), 4.06), (led_r(5.94), 5.94),
                         (0.15, ELBOW_Y)], seg, PAINT)
    flange_ring(s.free, Matrix.Translation((XP_E, 5.6, 0.0)), led_r(5.6), seg, METAL)
    hatch(s, axis_frame((XP_E + led_r(4.3) + 0.002, 4.3, 0.0), (1, 0, 0), (0, 0, -1)), 0.15, 0.42, sink=0.05)
    # Remate de la columna bajo la rótula
    lathe(s.free, axis, [(led_r(7.93) - 0.003, 7.90), (0.178, 7.915), (0.178, 8.13)], seg, METAL, marks={0: EDGE})
    # Rótula: cilindro de eje z con una tapa atornillada a cada lado
    for side in (1.0, -1.0):
        fm = axis_frame((XP_E, ELBOW_Y, 0.0), (0.0, 0.0, side))
        lathe(s.free, fm, [(0.22, 0.0), (0.22, 0.185), (0.205, 0.20), (0.172, 0.20), (0.172, 0.212), (0.164, 0.22),
                           (0.0, 0.22)], seg, METAL, hard=(2, 3, 6), marks={1: EDGE, 4: EDGE})
        for k in range(6):
            a = math.radians(60 * k)
            p = fm @ Vector((0.13 * math.cos(a), 0.22, 0.13 * math.sin(a)))
            bolt(s.free, p, (0, 0, side), 0.018, 0.012)
        bolt(s.free, fm @ Vector((0.0, 0.22, 0.0)), (0, 0, side), 0.045, 0.018)
    # Brazo: x local hacia abajo (la cara de la tira), y local = z, avance hacia la punta
    d = Vector((-math.sin(ARM_E), math.cos(ARM_E), 0.0))
    down = Vector((-math.cos(ARM_E), -math.sin(ARM_E), 0.0))
    fm = Matrix.Identity(4)
    for r, (a, b, c, o) in enumerate(zip(down, (0.0, 0.0, 1.0), d, (XP_E, ELBOW_Y, 0.0))):
        fm[r][0], fm[r][1], fm[r][2], fm[r][3] = a, b, c, o
    arm = At(s.free, fm)
    t0, t1, lw, bw, sink = LED
    n = 4

    # Sección abierta por debajo: empieza y acaba en los bordes de la cara de la tira (que no se hunden con las juntas)
    def section(t, inset, all_in):
        h, hz, rc = led_half(t) - inset, 0.20 - inset, 0.05
        pts = []
        for cx, cz, a0 in ((h - rc, hz - rc, 0), (-h + rc, hz - rc, 90), (-h + rc, -hz + rc, 180),
                           (h - rc, -hz + rc, 270)):
            pts += [(cx + rc * math.cos(math.radians(a0 + 90.0 * k / n)),
                     cz + rc * math.sin(math.radians(a0 + 90.0 * k / n)), t) for k in range(n + 1)]
        if not all_in:
            pts[0], pts[-1] = (led_half(t), 0.15, t), (led_half(t), -0.15, t)
        return pts

    closed0 = [section(0.12, 0.02, True), section(t0, 0.008, False)]
    middle = [(t0, 0.008), (0.30, 0.0)] + seam(2.35) + seam(4.45) + [(t1, 0.0)]
    opened = [section(t, i, False) for t, i in middle]
    closed1 = [section(t1, 0.0, True), section(ARM_LEN - 0.03, 0.0, True), section(ARM_LEN - 0.01, 0.009, True),
               section(ARM_LEN, 0.028, True)]
    loft(arm, closed0, PAINT, cap0=True)
    loft(arm, opened, PAINT, closed=False, marks={2: JOINT, 3: JOINT, 5: JOINT, 6: JOINT})
    loft(arm, closed1, PAINT, cap1=True, marks={1: EDGE, 2: EDGE})
    # Cara de abajo: filo azul, pared, tira hundida, pared y filo azul
    h0, h1 = led_half(t0), led_half(t1)
    for z0, z1, dep0, dep1, mat in ((-lw - bw, -lw, 0.0, 0.0, ACCENT), (-lw, -lw, 0.0, sink, METAL),
                                    (-lw, lw, sink, sink, LENS), (lw, lw, sink, 0.0, METAL),
                                    (lw, lw + bw, 0.0, 0.0, ACCENT)):
        arm.part()
        toward = (1.0, 0.0, 0.0) if z0 != z1 else (0.0, 1.0 if z0 < 0 else -1.0, 0.0)
        oriented(arm, [(h0 - dep0, z0, t0), (h0 - dep1, z1, t0), (h1 - dep1, z1, t1), (h1 - dep0, z0, t1)], mat,
                 toward)
    for t, h, side in ((t0, h0, 1.0), (t1, h1, -1.0)):
        arm.part()
        oriented(arm, [(h, -lw, t), (h, lw, t), (h - sink, lw, t), (h - sink, -lw, t)], METAL, (0.0, 0.0, side))
    # Punta: aro y tapa encendida de Ø 0,20
    tip = axis_frame(fm @ Vector((0.0, 0.0, ARM_LEN)), d, down)
    lathe(s.free, tip, [(0.125, -0.005), (0.125, 0.014), (0.119, 0.020), (0.106, 0.020), (0.10, 0.014)], 24, METAL,
          marks={1: EDGE, 3: EDGE})
    lathe(s.free, tip, [(0.10, 0.010), (0.10, 0.028), (0.085, 0.036), (0.045, 0.041), (0.0, 0.042)], 24, LENS)
    return s


def build_ledarm_base(materials):
    s = Set(materials)
    y0, y1 = E_PLATE
    box(s.big, XP_E - 0.25, XP_E + 0.25, y0, y1, -0.45, 0.45, METAL)
    for dx in (-0.17, 0.17):
        for z in (-0.37, 0.0, 0.37):
            if z == 0.0:
                continue
            bolt(s.free, (XP_E + dx, y1, z), (0.0, 1.0, 0.0), 0.034, 0.03)
    for z in (-0.37, 0.37):
        bolt(s.free, (XP_E, y1, z), (0.0, 1.0, 0.0), 0.034, 0.03)
    # Collarín macizo, dentro del ancho de la placa
    rc = 0.245
    top = y1 + COLLAR
    lathe(s.free, Matrix.Translation((XP_E, 0.0, 0.0)),
          [(rc, y1 - 0.02), (rc, top - 0.008), (rc - 0.008, top), (rc - 0.026, top), (rc - 0.032, top - 0.012),
           (0.0, top - 0.012)], 32, METAL, hard=(5,), marks={1: EDGE, 3: EDGE})
    # Estribo por la espalda de la barrera hasta y = 2,30: pletina superior, chapa, dos nervios y 4 pernos
    back = 1.053
    box(s.profile, XP_E + 0.18, back + 0.03, y1 - 0.075, y1 - 0.022, -0.30, 0.30, METAL)
    box(s.small, back, back + 0.025, 2.30, y1 - 0.03, -0.30, 0.30, METAL)
    for z in (-0.17, 0.17):
        rib = [(back + 0.02, 2.36), (back + 0.045, 2.36), (back + 0.085, 2.92), (back + 0.085, y1 - 0.03),
               (back + 0.02, y1 - 0.03)]
        kit.prism(_part(s.small), rib, z - 0.0125, z + 0.0125, METAL)
    for z in (-0.24, 0.24):
        for y in (2.38, 2.72):
            bolt(s.free, (back + 0.025, y, z), (1.0, 0.0, 0.0), 0.03, 0.024)
    return s


# ---------- Montaje de los objetos ----------

# UV y máscara de cada esquina, desde su posición (el bisel no las interpola: salen igual en cada ejecución)
def finish(obj, marks, uvs, foot):
    me = obj.data
    uv_layer = me.uv_layers["UVMap"].data
    mask = me.color_attributes["Mask"].data
    names = [m.name for m in me.materials]
    for poly in me.polygons:
        lit = names[poly.material_index] in (LENS, ACCENT)
        mark = marks[poly.index]
        given = uvs[poly.index]
        n = poly.normal
        ax = (abs(n.x) + 2e-4, abs(n.y) + 1e-4, abs(n.z))
        axis = ax.index(max(ax))
        for k, li in enumerate(poly.loop_indices):
            p = me.vertices[me.loops[li].vertex_index].co
            if given is not None:
                u, v = given[k]
            elif axis == 0:
                u, v = p.z, p.y
            elif axis == 1:
                u, v = p.x, p.z
            else:
                u, v = p.x, p.y
            uv_layer[li].uv = (round(u, 5), round(1.0 - v, 5))
            if lit:
                mask[li].color = (0.0, 0.0, 1.0, 1.0)
                continue
            y = p.y - foot
            r = 0.12 + 0.38 * kit.clamp01(1.0 - y)
            g = 0.6 - 0.5 * kit.clamp01(y / 3.0)
            if mark == EDGE:
                r = max(r, 0.75)
            elif mark == JOINT:
                g = max(g, 0.6)
            mask[li].color = (round(r, 5), round(g, 5), 0.0, 1.0)


# Marca los biseles: caras que no están en el plano de ninguna de las de antes de biselar
def bevel_marks(me, planes):
    out = []
    for poly in me.polygons:
        n, d = poly.normal, poly.normal.dot(poly.center)
        flat = any(n.dot(m) > 0.9995 and abs(d - e) < 5e-4 for m, e in planes)
        out.append(FLAT if flat else EDGE)
    return out


BEVELS = {"big": (BIG_BEVEL, 2), "profile": (PROFILE_BEVEL, 2), "plate": (PROFILE_BEVEL, 1),
          "small": (SMALL_BEVEL, 1), "free": (0.0, 1)}


def make_object(name, s, mats, root, collection, foot=0.0):
    objs = []
    for key, mesh in s.meshes.items():
        if not mesh.faces:
            continue
        width, segments = BEVELS[key]
        obj = kit.mesh_object(f"{name}_{key}", mesh, mats, root, collection, bevel=width, bevel_segments=segments,
                              weighted=True)
        bpy.context.view_layer.update()
        planes = [(p.normal.copy(), p.normal.dot(p.center)) for p in obj.data.polygons]
        kit.bake_modifiers(obj)
        if width > 0.0:
            marks, uvs = bevel_marks(obj.data, planes), [None] * len(obj.data.polygons)
        else:
            marks, uvs = [i[0] for i in mesh.info], [i[1] for i in mesh.info]
        finish(obj, marks, uvs, foot)
        objs.append(obj)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    obj = objs[0]
    obj.name = name
    obj.data.name = name
    return obj


def build(mats, root, collection):
    builders = {"PostMast": (build_mast, 0.0), "PostMastBase": (build_mast_base, 0.0),
                "PostGantry": (build_gantry, 0.0), "PostHalo": (build_halo, 0.0),
                "PostHaloBase": (build_halo_base, 0.0), "PostLedArm": (build_ledarm, E_PLATE[0]),
                "PostLedArmBase": (build_ledarm_base, E_PLATE[0])}
    objs = {}
    for name, (fn, foot) in builders.items():
        s = fn(CONTRACT["objects"][name]["materials"])
        objs[name] = make_object(name, s, mats, root, collection, foot)
    for name, (pos, color, angle, direction) in LIGHTS.items():
        kit.point(name, objs[CONTRACT["lights"][name]], collection, pos, color=color, energy=LIGHT_ENERGY,
                  range=LIGHT_RANGE, spot_angle=angle, direction=list(direction))
    return objs


def light_mask(p):
    return (0.0, 0.0, 1.0, 1.0)


MASKS = {(name, m): light_mask for name, spec in CONTRACT["objects"].items() for m in spec["materials"]
         if m in (LENS, ACCENT)}


# ---------- Comprobaciones sobre el .glb (3.8) ----------

BARRIER_GLB = os.path.join(kit.ASSETS, "barrier_panels", "barrier_panels.glb")
SLAB_GLB = os.path.join(kit.ASSETS, "track_slab", "track_slab.glb")


def triangles(surfaces, names, offset=(0.0, 0.0, 0.0)):
    out = []
    for (name, _), srf in surfaces.items():
        if name in names:
            p, i = srf["pos"], srf["idx"]
            out += [tuple(tuple(c + o for c, o in zip(p[k], offset)) for k in i[t:t + 3]) for t in range(0, len(i), 3)]
    return out


# Poste vertical y base inclinada "angle" sobre su punto común, vistos desde muchos ángulos: ningún rayo puede dar en el
# dorso de una cara (sería un hueco) ni en el pie del poste (lo que en el eje de la base queda por debajo de "hidden")
def joint_check(surfaces, post, base, pivot, angle, hidden, context):
    pv = Vector(pivot)
    rot = Matrix.Rotation(angle, 3, "Z")

    def tilt(p):
        return rot @ (Vector(p) - pv) + pv

    groups = [(triangles(surfaces, (post,)), "poste", False), (triangles(surfaces, (base,)), "base", True)]
    groups += [(tris, "pista", True) for tris in context]
    verts, faces, owner = [], [], []
    for tris, label, tilted in groups:
        for t in tris:
            k = len(verts)
            verts += [tilt(p) if tilted else Vector(p) for p in t]
            faces.append((k, k + 1, k + 2))
            owner.append(label)
    tree = BVHTree.FromPolygons(verts, faces)
    back = Matrix.Rotation(-angle, 3, "Z")
    holes = shown = rays = 0

    # Un rayo que pasa justo por una arista se cuela entre dos triángulos: solo es un hueco si también lo ven los de al
    # lado, a 1 mm
    def is_hole(eye, target):
        for off in ((1e-3, 0, 0), (-1e-3, 0, 0), (0, 1e-3, 0), (0, -1e-3, 0), (0, 0, 1e-3), (0, 0, -1e-3)):
            ray = (target + Vector(off) - eye).normalized()
            _, _, index, _ = tree.ray_cast(eye, ray)
            if index is None or owner[index] == "pista":
                continue
            f = faces[index]
            if (verts[f[1]] - verts[f[0]]).cross(verts[f[2]] - verts[f[0]]).dot(ray) <= 0.0:
                return False
        return True

    targets = [tilt((pv.x + dx, pv.y + dy, dz)) for dx in (-0.4, -0.2, 0.0, 0.2, 0.4) for dz in (-0.4, -0.2, 0.0, 0.2,
                                                                                             0.4)
               for dy in (-0.45, -0.3, -0.15, 0.0, 0.1, 0.2, 0.3)]
    for i in range(24):
        for el in (-75, -50, -25, -8, 8, 25, 50, 75):
            a, e = 2 * math.pi * (i + 0.37) / 24, math.radians(el)
            eye = pv + Vector((math.cos(a) * math.cos(e), math.sin(e), math.sin(a) * math.cos(e))) * 3.0
            local = back @ (eye - pv) + pv
            if 0.45 < local.x < 1.08 and local.y < LIP:
                continue                     # el ojo cae dentro de la barrera
            for target in targets:
                ray = (target - eye).normalized()
                hit, _, index, _ = tree.ray_cast(eye, ray)
                if hit is None:
                    continue
                rays += 1
                f = faces[index]
                n = (verts[f[1]] - verts[f[0]]).cross(verts[f[2]] - verts[f[0]])
                if n.length < 1e-12:
                    continue
                if owner[index] != "pista" and n.normalized().dot(ray) > 1e-3 and is_hole(eye, target):
                    holes += 1
                    if os.environ.get("POSTS_DEBUG"):
                        print("HUECO", post, owner[index], [round(c, 3) for c in back @ (hit - pv) + pv],
                              [round(c, 2) for c in eye])
                if owner[index] == "poste" and (back @ (hit - pv) + pv).y < hidden - 1e-4:
                    shown += 1
    return rays, holes, shown


def checks(glb_path):
    surfaces = kit.glb_surfaces(glb_path)
    doc, _ = kit.read_glb(glb_path)
    lines, bad = [], []

    def report(ok, text):
        lines.append(("OK · " if ok else "MAL · ") + text)
        if not ok:
            bad.append(text)

    names = list(CONTRACT["objects"])
    nodes = {n["name"]: n for n in doc["nodes"] if "mesh" in n}
    moved = [n for n in names if n not in nodes or any(k in nodes[n] for k in ("translation", "rotation", "scale"))]
    report(not moved and len(nodes) == 7, f"siete objetos con el origen común ({len(nodes)} mallas; movidos: {moved})")

    def points(objs):
        return [p for (n, _), srf in surfaces.items() if n in objs for p in srf["pos"]]

    for group, limit in LIMITS.items():
        parts = [len(triangles(surfaces, (n,))) for n in group]
        report(sum(parts) <= limit, f"{' + '.join(group)}: {' + '.join(map(str, parts))} = {sum(parts)} triángulos "
                                    f"(límite {limit})")
    for group in (("PostMast", "PostMastBase"), ("PostHalo", "PostHaloBase")):
        inside = [p for p in points(group) if 0.5 <= p[0] <= 1.05 and p[1] < LIP]
        report(not inside, f"{group[0]}: {len(inside)} vértices dentro de la barrera (x 0,50–1,05, y < 2,96)")
    # Gálibo de 9,5 m entre las dos barreras (cara en x = 0,50). C: solo la cabeza, sobre el borde; E: solo el arranque
    # del brazo, hasta donde su cara de abajo pasa de 9,5
    low = min(p[1] for p in points(("PostMast", "PostMastBase")) if p[0] < 0.5)
    report(low >= 9.5, f"gálibo de A sobre la pista: {low:.3f} m")
    low = min(p[1] for p in points(("PostGantry",)) if abs(p[0]) < kit.BARRIER_FACE)
    report(low >= 9.5, f"gálibo de B sobre la pista: {low:.3f} m")
    over = [p for p in points(("PostHalo", "PostHaloBase")) if p[0] < 0.5]
    report(min(p[1] for p in over) > 8.8 and min(p[0] for p in over) > -0.7,
           f"C sobre la pista: solo la cabeza, desde y = {min(p[1] for p in over):.3f} hasta x = "
           f"{min(p[0] for p in over):.3f}")
    start = [p for p in points(("PostLedArm", "PostLedArmBase")) if p[0] < 0.5 and p[1] < 9.5]
    clear = (9.5 - ELBOW_Y + led_half(1.0)) / math.cos(ARM_E) * math.sin(ARM_E)
    report(min(p[0] for p in start) > XP_E - clear - 0.4 and min(p[1] for p in start) > 7.8,
           f"E sobre la pista: por debajo de 9,5 solo el arranque del brazo, de y = {min(p[1] for p in start):.3f}, "
           f"hasta x = {min(p[0] for p in start):.3f}")
    # Unión poste–base a 25° en los dos sentidos, con la barrera y la losa inclinadas igual
    barrier = kit.glb_surfaces(BARRIER_GLB)
    slab = kit.glb_surfaces(SLAB_GLB)
    context = [triangles(barrier, ("BarrierPanelsModule",), (0.0, 0.0, z)) for z in (-6.0, -2.0, 2.0)]
    context += [triangles(slab, ("TrackSlabModule",), (-kit.TRACK_HALF_WIDTH, 0.0, -5.0))]
    for post, base, pivot, hidden in (("PostMast", "PostMastBase", (XP_A, 0.0, 0.0), DECK[1]),
                                      ("PostHalo", "PostHaloBase", (XP_C, 0.0, 0.0), DECK[1]),
                                      ("PostLedArm", "PostLedArmBase", (XP_E, LIP, 0.0), LIP)):
        for angle in (-25.0, 0.0, 25.0):
            rays, holes, shown = joint_check(surfaces, post, base, pivot, math.radians(angle), hidden, context)
            report(holes == 0 and shown == 0, f"unión de {post} a {angle:+.0f}°: {rays} rayos, {holes} por un hueco, "
                                              f"{shown} al pie")
    if bad:
        print("\n".join(lines))
        raise RuntimeError("Postes mal: " + "; ".join(bad))
    return lines


# ---------- Capturas (3.9) ----------

AT = {"PostMast": 50.0, "PostHalo": 66.0, "PostLedArm": 82.0, "PostGantry": 106.0}     # z de cada poste
COLORS = {"PostMast": "#E4EEFF", "PostGantry": "#C8F6FF", "PostHalo": "#B4CCFF", "PostLedArm": "#B8F0FF"}   # 5.1
TILT_X, TILT_Z = 300.0, -200.0        # las uniones a 25°, lejos del tramo


def preview_colors(mats):
    kit.preview_color(mats[PAINT], kit.hex_linear("#B4B9C2"), roughness=0.42, metallic=0.1)
    kit.preview_color(mats[METAL], kit.hex_linear("#2A2D33"), roughness=0.45, metallic=0.45)
    kit.preview_color(mats[ACCENT], kit.hex_linear("#4A7DFF"), emission=2.2)
    kit.preview_color(mats[LENS], kit.hex_linear("#E4EEFF"), emission=1.6)


# Dónde va cada unión inclinada en las capturas
def tilted_at(post, sign):
    k = ("PostMast", "PostHalo", "PostLedArm").index(post) * 2 + (0 if sign > 0 else 1)
    return (TILT_X, 0.0, TILT_Z - 60.0 * k)


# Uniones a 25°: poste vertical y base, barrera y losa giradas sobre el punto común
def tilt_sets(objs):
    import importlib
    parts = {}
    for name, key in (("barrier_panels", "BarrierPanelsModule"), ("track_slab", "TrackSlabModule")):
        mod = importlib.import_module(name)
        mats = kit.make_materials(mod.CONTRACT["objects"][key]["materials"])
        # make_materials puede dar nombres con sufijo si la pieza ya está en la escena: el diccionario va por el nombre
        mod.preview_colors(mats)
        obj = mod.build(mats, objs["PostMast"].parent, bpy.context.scene.collection)[key]
        obj.hide_render = True
        parts[key] = obj
    placements, spots = [], []

    def tilted(obj, offset, pivot, angle, at):
        c = obj.copy()                       # sin enlazar a la escena: render_previews copia de aquí el giro
        c.rotation_euler = (0.0, 0.0, angle)
        loc = Vector(at) + Matrix.Rotation(angle, 3, "Z") @ (Vector(offset) - Vector(pivot))
        placements.append((c, loc.x, loc.y, loc.z, False))

    for post, base, pivot in (("PostMast", "PostMastBase", (XP_A, 0.0, 0.0)),
                              ("PostHalo", "PostHaloBase", (XP_C, 0.0, 0.0)),
                              ("PostLedArm", "PostLedArmBase", (XP_E, LIP, 0.0))):
        for sign in (1, -1):
            at = tilted_at(post, sign)
            angle = sign * TILT
            tilted(objs[base], (0.0, 0.0, 0.0), pivot, angle, at)
            for z in (-6.0, -2.0, 2.0):
                tilted(parts["BarrierPanelsModule"], (0.0, 0.0, z), pivot, angle, at)
            tilted(parts["TrackSlabModule"], (-kit.TRACK_HALF_WIDTH, 0.0, -5.0), pivot, angle, at)
            placements.append((objs[post], at[0] - pivot[0], at[1] - pivot[1], at[2] - pivot[2], False))
            spots.append(at)
    return placements, spots


def preview_set(objs):
    hw = kit.TRACK_HALF_WIDTH
    placements = [
        (objs["PostMast"], hw, 0.0, AT["PostMast"], False), (objs["PostMastBase"], hw, 0.0, AT["PostMast"], False),
        (objs["PostHalo"], hw, 0.0, AT["PostHalo"], False), (objs["PostHaloBase"], hw, 0.0, AT["PostHalo"], False),
        (objs["PostLedArm"], hw, 0.0, AT["PostLedArm"], False),
        (objs["PostLedArmBase"], hw, 0.0, AT["PostLedArm"], False),
        (objs["PostMast"], -hw, 0.0, 78.0, True), (objs["PostMastBase"], -hw, 0.0, 78.0, True),   # espejo
        (objs["PostGantry"], 0.0, 0.0, AT["PostGantry"], False),
    ]
    more, spots = tilt_sets(objs)
    white = (1.0, 1.0, 1.0)
    lights = []
    for name in ("PostMast", "PostHalo", "PostLedArm", "PostGantry"):       # relleno para ver las bases de cerca
        lights.append(((hw + 5.0, 2.5, AT[name] - 4.0), white, 900.0))
        lights.append(((hw + 4.0, -2.0, AT[name] - 3.0), white, 600.0))
        lights.append(((hw - 4.0, 7.0, AT[name] - 6.0), white, 700.0))
    for at in spots:
        lights.append(((at[0] + 4.0, at[1] + 2.5, at[2] - 4.0), white, 900.0))
        lights.append(((at[0] + 3.0, at[1] - 2.5, at[2] - 2.0), white, 900.0))
    return placements + more, lights


# Focos de las capturas, con los datos de los L_* tal como van al manifiesto
def preview_spots(scene, objs):
    root = kit.empty("PostSpotsRoot", None, scene.collection, rotation=(math.pi / 2, 0.0, 0.0))
    root.scale = (-1.0, 1.0, 1.0)
    for name, (pos, _, angle, direction) in LIGHTS.items():
        owner = CONTRACT["lights"][name]
        x = 0.0 if owner == "PostGantry" else kit.TRACK_HALF_WIDTH
        light = bpy.data.lights.new("Spot_" + name, "SPOT")
        light.energy = 9000.0
        light.color = kit.hex_linear(COLORS[owner])
        light.spot_size = math.radians(2 * angle)
        light.spot_blend = 0.55
        light.shadow_soft_size = 0.3
        obj = bpy.data.objects.new("Spot_" + name, light)
        scene.collection.objects.link(obj)
        obj.parent = root
        z = -Vector(direction).normalized()
        fx = Vector((0.0, 0.0, 1.0)).cross(z).normalized()
        fy = z.cross(fx)
        m = Matrix.Identity(4)
        for r in range(3):
            m[r][0], m[r][1], m[r][2] = fx[r], fy[r], z[r]
            m[r][3] = (pos[0] + x, pos[1], pos[2] + AT[owner])[r]
        obj.matrix_basis = m


def previews(scene, out, objs, mats):
    # La lente de cada tipo, con su color (5.1); solo en las capturas
    lenses = []
    for name, color in COLORS.items():
        lens = bpy.data.materials.new("PreviewLens" + name)
        kit.preview_color(lens, kit.hex_linear(color), emission=1.6)
        objs[name].data.materials[CONTRACT["objects"][name]["materials"].index(LENS)] = lens
        lenses.append(lens)
    scene.eevee.shadow_pool_size = "1024"
    preview_spots(scene, objs)
    a, c, e, b = (AT[k] for k in ("PostMast", "PostHalo", "PostLedArm", "PostGantry"))
    details = [
        ("mast_full", (13.0, 3.0, a - 17.0), (18.6, 6.6, a), 48),
        ("mast_base", (24.4, 1.5, a - 2.6), (21.75, -0.1, a), 45),
        ("mast_base_below", (24.2, -1.9, a - 2.2), (21.8, -0.45, a), 45),
        ("mast_ring", (23.6, 4.2, a - 2.2), (21.75, 3.0, a), 45),
        ("mast_head", (12.6, 10.6, a - 3.4), (16.0, 12.9, a), 45),
        ("mast_knot", (19.6, 11.6, a - 2.4), (21.3, 12.5, a), 45),
        ("mast_top", (13.6, 14.6, a - 2.6), (15.6, 12.95, a), 45),
        ("halo_full", (14.0, 2.6, c - 12.0), (20.6, 4.7, c), 48),
        ("halo_base", (24.2, 1.6, c - 2.4), (21.72, 0.05, c), 45),
        ("halo_head", (18.6, 7.4, c - 2.0), (20.45, 9.1, c), 45),
        ("halo_head_top", (22.4, 10.6, c - 1.8), (20.45, 9.1, c), 45),
        ("ledarm_full", (12.0, 3.4, e - 15.0), (18.4, 7.2, e), 48),
        ("ledarm_base", (22.9, 4.3, e - 1.9), (20.8, 2.95, e), 42),
        ("ledarm_head", (16.4, 7.6, e - 2.6), (18.6, 9.7, e), 50),
        ("ledarm_elbow", (19.2, 7.7, e - 1.9), (20.7, 8.25, e), 42),
        ("ledarm_tip", (14.3, 10.9, e - 1.5), (15.6, 12.0, e), 42),
        ("gantry_full", (-9.0, 4.0, b - 32.0), (3.0, 6.0, b), 52),
        ("gantry_base", (25.0, 1.9, b - 3.0), (21.85, 0.1, b), 45),
        ("gantry_head", (15.6, 8.4, b - 4.2), (19.2, 10.9, b), 55),
        ("gantry_lamp", (12.0, 9.3, b - 2.2), (13.9, 10.55, b), 48),
        ("gantry_end", (25.0, 12.6, b - 3.2), (21.9, 11.1, b), 45),
    ]
    for name, tag in (("PostMast", "mast"), ("PostHalo", "halo"), ("PostLedArm", "ledarm"), ("PostGantry", "gantry")):
        details.append((f"trackside_{tag}", (26.5, 2.4, AT[name] - 11.0), (20.6, 4.6, AT[name]), 60))
    for post, tag in (("PostMast", "mast"), ("PostHalo", "halo"), ("PostLedArm", "ledarm")):
        for sign, side in ((1, "p25"), (-1, "m25")):
            at = tilted_at(post, sign)
            details.append((f"{tag}_tilt_{side}", (at[0] + 2.1, at[1] + 1.0, at[2] - 1.9), (at[0], at[1] + 0.05, at[2]),
                            42))
    details.append(("mast_tilt_below", tuple(p + q for p, q in zip(tilted_at("PostMast", 1), (2.4, -1.9, -2.0))),
                    tilted_at("PostMast", 1), 45))
    masks = [
        ("masks_mast", (13.0, 3.0, a - 17.0), (18.6, 6.6, a), 48),
        ("masks_mast_base", (24.4, 1.5, a - 2.6), (21.75, -0.1, a), 45),
        ("masks_halo", (14.0, 2.6, c - 12.0), (20.6, 4.7, c), 48),
        ("masks_halo_base", (24.2, 1.6, c - 2.4), (21.72, 0.05, c), 45),
        ("masks_ledarm_base", (22.9, 4.3, e - 1.9), (20.8, 2.95, e), 42),
        ("masks_gantry_base", (25.0, 1.9, b - 3.0), (21.85, 0.1, b), 45),
        ("masks_ledarm", (12.0, 3.4, e - 15.0), (18.4, 7.2, e), 48),
        ("masks_gantry", (-9.0, 4.0, b - 32.0), (3.0, 6.0, b), 52),
    ]
    shots = kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, details=details, mask_shots=masks,
                                  mask_materials=[mats[m] for m in (PAINT, METAL, ACCENT)] + lenses)
    for name in COLORS:
        objs[name].data.materials[CONTRACT["objects"][name]["materials"].index(LENS)] = mats[LENS]
    return shots


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS, checks)
