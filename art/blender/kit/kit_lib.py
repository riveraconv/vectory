# Kit de circuito: lo común a todas las piezas (spec docs/circuito-kit-base.md, 3). Cada pieza tiene su script en esta
# carpeta (p. ej. kit_probe.py) que construye sus objetos con estas herramientas y llama a run_piece().
#
# Coordenadas de las piezas (3.2): x lateral (+x a la derecha de la marcha), y altura sobre la pista, z avance a lo
# largo de s (de 0 a M en un módulo). Con anclaje Borde, x = 0 es el borde de la pista y +x hacia fuera. La raíz va
# girada +90° en X, como el túnel: quien lea el .glb tiene que aplicar la transformación de los nodos.
#
# Qué deja: assets/track_kit/<pieza>/<pieza>.glb y <pieza>.manifest.json, y en la carpeta de salida (fuera de Git) el
# .blend y las capturas. La ficha .tres la crea Godot en la etapa 2.
import datetime
import hashlib
import json
import math
import os
import re
import struct
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

KIT = os.path.dirname(os.path.abspath(__file__))
BLENDER_DIR = os.path.dirname(KIT)
REPO = os.path.dirname(os.path.dirname(BLENDER_DIR))
if BLENDER_DIR not in sys.path:
    sys.path.insert(0, BLENDER_DIR)

from lib import geometry as g  # noqa: E402
from lib.textures import strip_png_text  # noqa: E402

ASSETS = os.path.join(REPO, "assets", "track_kit")
PALETTE = os.path.join(REPO, "scripts", "Core", "Palette.cs")

TRACK_HALF_WIDTH = 20.0     # pista de 40 m (regla 3 del catálogo)
BARRIER_FACE = 20.5         # cara interior de la barrera, desde el eje
BARRIER_HEIGHT = 1.48       # barrera B del catálogo (solo para las capturas)
TOL = 1e-4

ROLES = ("module", "capIn", "capOut", "point")
KINDS = ("continuous", "spans", "point")
ANCHORS = ("axis", "edge")


# ---------- Construcción de mallas ----------

# Malla de una pieza en sus coordenadas. Las caras se agrupan en partes: dentro de una parte los vértices se sueldan por
# posición (así el bisel ve aristas compartidas); entre partes, no, para que dos piezas que se tocan no se fundan.
# Cada vértice lleva su máscara (R desgaste, G suciedad, B luz incrustada, A libre; 3.4) y su UV.
class PieceMesh:
    def __init__(self, materials):
        self.materials = list(materials)   # nombres M_* en el orden de las ranuras
        self.verts = []
        self.masks = []
        self.uvs = []
        self.faces = []                    # (índices, ranura)
        self._index = {}
        self._part = 0
        self._mask = lambda p: (0.0, 0.0, 0.0, 0.0)
        self._uv = lambda p: (p[2], p[1])

    # Empieza una parte nueva: mask(p) → (r, g, b, a) y uv(p) → (u, v), con p = (x, y, z)
    def part(self, mask=None, uv=None):
        self._part += 1
        if mask is not None:
            self._mask = mask
        if uv is not None:
            self._uv = uv

    def vertex(self, p):
        key = (self._part, round(p[0], 6), round(p[1], 6), round(p[2], 6))
        v = self._index.get(key)
        if v is None:
            v = self._index[key] = len(self.verts)
            self.verts.append((float(p[0]), float(p[1]), float(p[2])))
            self.masks.append(tuple(float(c) for c in self._mask(p)))
            self.uvs.append(tuple(float(c) for c in self._uv(p)))
        return v

    # Cara con sus vértices en orden: la normal sale por la regla de la mano derecha
    def face(self, points, material):
        if material not in self.materials:
            raise RuntimeError(f"Material {material} sin ranura en la malla")
        idx = [self.vertex(p) for p in points]
        if len(set(idx)) == len(idx):
            self.faces.append((idx, self.materials.index(material)))


# Extrusión de un perfil (x, y) a lo largo de z. Cada tramo del perfil da una cara con la normal a la derecha del avance
# del perfil (de p0 a p1, la normal es (dy, −dx)). Con closed, el último punto se une con el primero.
def extrude(mesh, profile, zs, material, closed=False):
    n = len(profile)
    segs = n if closed else n - 1
    for r in range(len(zs) - 1):
        z0, z1 = zs[r], zs[r + 1]
        for i in range(segs):
            a, b = profile[i], profile[(i + 1) % n]
            mesh.face([(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], material)


# Caja con las caras hacia fuera. open_z0 / open_z1 dejan sin tapa la cara de z0 o la de z1 (juntas de módulo)
def box(mesh, x0, x1, y0, y1, z0, z1, material, open_z0=False, open_z1=False, zs=None):
    profile = [(x0, y0), (x0, y1), (x1, y1), (x1, y0)]
    # Este orden da las normales hacia dentro: se recorre al revés
    extrude(mesh, list(reversed(profile)), zs or [z0, z1], material, closed=True)
    if not open_z0:
        mesh.face([(x0, y0, z0), (x0, y1, z0), (x1, y1, z0), (x1, y0, z0)], material)
    if not open_z1:
        mesh.face([(x1, y0, z1), (x1, y1, z1), (x0, y1, z1), (x0, y0, z1)], material)


# Cilindro vertical (eje y) centrado en (cx, cz), con tapas opcionales
def cylinder(mesh, radius, y0, y1, segments, material, cx=0.0, cz=0.0, cap_bottom=True, cap_top=True):
    ring = [(cx + radius * math.sin(2 * math.pi * k / segments), cz + radius * math.cos(2 * math.pi * k / segments))
            for k in range(segments)]
    for k in range(segments):
        a, b = ring[k], ring[(k + 1) % segments]
        mesh.face([(a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1])], material)
    if cap_bottom:
        mesh.face([(p[0], y0, p[1]) for p in reversed(ring)], material)
    if cap_top:
        mesh.face([(p[0], y1, p[1]) for p in ring], material)


def steps(a, b, step):
    n = max(1, int(round((b - a) / step)))
    return [a + (b - a) * k / n for k in range(n + 1)]


# Valores ordenados y sin repetir (a 1e-6)
def uniq(values):
    out = []
    for v in sorted(values):
        if not out or v - out[-1] > 1e-6:
            out.append(v)
    return out


# Franja de una malla de altura (y = height(x, z)) entre las filas z0 y z1, con columnas xs, normal hacia +y.
# skip(x0, x1) → True deja sin cara la celda de x0 a x1 (huecos que rellena otra geometría)
def height_band(mesh, xs, z0, z1, height, material, skip=None):
    for i in range(len(xs) - 1):
        x0, x1 = xs[i], xs[i + 1]
        if skip is not None and skip(x0, x1):
            continue
        mesh.face([(x0, height(x0, z0), z0), (x0, height(x0, z1), z1), (x1, height(x1, z1), z1),
                   (x1, height(x1, z0), z0)], material)


# Profundidad de una ranura con bisel a distancia d de su centro: 1 en el fondo (d ≤ half), baja en línea recta en el
# bisel (de half a half + bevel) y 0 fuera
def groove(d, half, bevel):
    d = abs(d)
    if d <= half + 1e-9:
        return 1.0
    if d < half + bevel:
        return 1.0 - (d - half) / bevel
    return 0.0


# Normal hacia fuera de cada punto de un perfil (x, y) recorrido con la normal a su derecha ((dy, −dx), como extrude),
# como inglete: desplazar el punto d · m mueve cada tramo vecino d en su normal (así una ranura no abre los cantos)
def profile_miters(profile):
    def normal(a, b):
        dx, dy = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dy)
        return (dy / length, -dx / length)

    out = []
    n = len(profile)
    for i in range(n):
        ns = []
        if i > 0:
            ns.append(normal(profile[i - 1], profile[i]))
        if i < n - 1:
            ns.append(normal(profile[i], profile[i + 1]))
        if len(ns) == 1:
            out.append(ns[0])
            continue
        (ax, ay), (bx, by) = ns
        mx, my = ax + bx, ay + by
        k = mx * ax + my * ay
        out.append((mx / k, my / k) if abs(k) > 1e-9 else (ax, ay))
    return out


# Cilindro de eje cualquiera: centro de la base, eje unitario, radio y alto, con tapa arriba (sin la de abajo)
def oriented_cylinder(mesh, base, axis, radius, height, segments, material):
    ax = Vector(axis).normalized()
    ref = Vector((0.0, 0.0, 1.0)) if abs(ax.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    u = ax.cross(ref).normalized()
    v = ax.cross(u)
    b = Vector(base)
    ring = [u * (radius * math.cos(2 * math.pi * k / segments)) + v * (radius * math.sin(2 * math.pi * k / segments))
            for k in range(segments)]
    top = ax * height
    for k in range(segments):
        p, q = ring[k], ring[(k + 1) % segments]
        mesh.face([tuple(b + p), tuple(b + p + top), tuple(b + q + top), tuple(b + q)], material)
    mesh.face([tuple(b + p + top) for p in ring], material)


# Suelo de paneles (spec circuito-suelo-pianos-barrera, 3.1): medio suelo de x = 0 a width, módulo de 0 a length, con
# las juntas hundidas como geometría (ranura de fondo 2·half, bisel de "bevel" a cada lado, "depth" de hondo) en las x
# de joints_x y las z de joints_z (las de z = 0 y z = length, mitad en cada extremo, para que la vuelta cierre).
# Filas cada 1 m (para doblar en curva). Junto al borde de cada bisel va una arista guarda a 1 mm, para que la máscara
# de la junta (G) no se corra por el panel. anchors: lista de (cx, cz) con un hueco redondo (radio, hondo) en una celda
# cuadrada de semilado anchor_cell; su pared y su fondo van con anchor_material, en otra parte.
# Suelo continuo, sin juntas: plano en y = 0, en celdas de col_step × row_step m (para doblarlo con la pista y que las
# luces tengan vértices donde apoyarse)
def floor_flat(mesh, width, length, material, mask, uv, col_step=2.0, row_step=1.0):
    cols = steps(0.0, width, col_step)
    rows = steps(0.0, length, row_step)
    mesh.part(mask, uv)
    for k in range(len(rows) - 1):
        height_band(mesh, cols, rows[k], rows[k + 1], lambda x, z: 0.0, material)


def floor_panels(mesh, width, length, joints_x, joints_z, half, bevel, depth, material, panel_mask, uv,
                 anchors=(), anchor_radius=0.0, anchor_depth=0.0, anchor_cell=0.0, anchor_material=None,
                 anchor_mask=None, segments=16):
    guard = 0.001
    edge = half + bevel

    def gdist(v, joints):
        return min(abs(v - j) for j in joints) if joints else 1e9

    def height(x, z):
        return -depth * max(groove(gdist(x, joints_x), half, bevel), groove(gdist(z, joints_z), half, bevel))

    def breaks(joints, lo, hi):
        out = [lo, hi]
        for j in joints:
            for d in (half, edge, edge + guard):
                for v in (j - d, j + d):
                    if lo <= v <= hi:
                        out.append(v)
        return out

    cols = uniq(breaks(joints_x, 0.0, width))
    rows = breaks(joints_z, 0.0, length) + [float(k) for k in range(1, int(length))]
    anchor_rows = {}
    for cx, cz in anchors:
        rows += [cz - anchor_cell, cz + anchor_cell]
        anchor_rows.setdefault(round(cz - anchor_cell, 6), []).append(cx)
    rows = uniq(rows)

    holes = []
    mesh.part(panel_mask, uv)
    for k in range(len(rows) - 1):
        z0, z1 = rows[k], rows[k + 1]
        xs_here = anchor_rows.get(round(z0, 6))
        if not xs_here or abs((z1 - z0) - 2 * anchor_cell) > 1e-6:
            height_band(mesh, cols, z0, z1, height, material)
            continue
        cells = [(cx - anchor_cell, cx + anchor_cell) for cx in xs_here]
        xs = uniq(cols + [v for c in cells for v in c])
        height_band(mesh, xs, z0, z1, height, material,
                    skip=lambda a, b: any(abs(a - c0) < 1e-6 and abs(b - c1) < 1e-6 for c0, c1 in cells))
        # Celda del anclaje: del cuadrado (sus 4 esquinas, sin más vértices en los lados) al círculo, plano en y = 0
        for cx in xs_here:
            cz = (z0 + z1) * 0.5
            corners = [(cx + anchor_cell, cz + anchor_cell), (cx - anchor_cell, cz + anchor_cell),
                       (cx - anchor_cell, cz - anchor_cell), (cx + anchor_cell, cz - anchor_cell)]
            ring = [(cx + anchor_radius * math.cos(2 * math.pi * i / segments),
                     cz + anchor_radius * math.sin(2 * math.pi * i / segments)) for i in range(segments)]
            q = segments // 4
            for c in range(4):
                corner = corners[c]
                # El cuarto de círculo que mira a esa esquina (la esquina c está a 45° + 90°·c: de 90°·c a 90°·(c + 1))
                start = c * q
                for i in range(q):
                    a, b = ring[(start + i) % segments], ring[(start + i + 1) % segments]
                    oriented_face(mesh, [(corner[0], 0.0, corner[1]), (a[0], 0.0, a[1]), (b[0], 0.0, b[1])],
                                  material, (0, 1, 0))
                nxt = corners[(c + 1) % 4]
                p = ring[(start + q) % segments]
                oriented_face(mesh, [(corner[0], 0.0, corner[1]), (p[0], 0.0, p[1]), (nxt[0], 0.0, nxt[1])],
                              material, (0, 1, 0))
            holes.append((cx, cz, ring))
    # Pared y fondo de los huecos, en otra parte (sin soldar al panel: arista viva en el borde del hueco)
    for cx, cz, ring in holes:
        mesh.part(anchor_mask, uv)
        for i in range(segments):
            a, b = ring[i], ring[(i + 1) % segments]
            mid = ((a[0] + b[0]) * 0.5, (a[1] + b[1]) * 0.5)
            oriented_face(mesh, [(a[0], 0.0, a[1]), (b[0], 0.0, b[1]), (b[0], -anchor_depth, b[1]),
                                 (a[0], -anchor_depth, a[1])], anchor_material, (cx - mid[0], 0.0, cz - mid[1]))
        oriented_face(mesh, [(p[0], -anchor_depth, p[1]) for p in ring], anchor_material, (0, 1, 0))
    return rows, cols


# Cara plana con la normal hacia "toward" (se le da la vuelta al orden si hace falta)
def oriented_face(mesh, points, material, toward):
    nx = ny = nz = 0.0
    n = len(points)
    for i in range(n):
        a, b = points[i], points[(i + 1) % n]
        nx += (a[1] - b[1]) * (a[2] + b[2])
        ny += (a[2] - b[2]) * (a[0] + b[0])
        nz += (a[0] - b[0]) * (a[1] + b[1])
    if nx * toward[0] + ny * toward[1] + nz * toward[2] < 0.0:
        points = list(reversed(points))
    mesh.face(points, material)


# "#RRGGBB" en sRGB → color lineal de Blender (solo capturas)
def hex_linear(hex_color):
    def lin(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    v = int(hex_color.lstrip("#"), 16)
    return tuple(lin(((v >> s) & 0xFF) / 255.0) for s in (16, 8, 0))


def clamp01(v):
    return 0.0 if v < 0.0 else 1.0 if v > 1.0 else v


# ---------- Estructuras: perfiles, celosías y herrajes (spec circuito-meta-salida, 2.5) ----------

# Malla con una transformación: los ayudantes (box, cylinder, extrude, oriented_face…) construyen en coordenadas locales
# y las caras llegan a la malla ya colocadas. Solo giros y traslaciones (sin reflejo): las normales siguen valiendo.
class Placed:
    def __init__(self, mesh, matrix):
        self.mesh = mesh
        self.matrix = matrix

    def part(self, mask=None, uv=None):
        self.mesh.part(mask, uv)

    def face(self, points, material):
        self.mesh.face([tuple(self.matrix @ Vector(p)) for p in points], material)


# Marco de un tramo de a a b: z local a lo largo del tramo (de 0 a su largo), y local lo más cerca posible de "up"
# (por defecto arriba; en tramos verticales, +z). Devuelve (matriz, largo)
def segment_frame(a, b, up=None):
    a, b = Vector(a), Vector(b)
    d = b - a
    length = d.length
    z = d / length
    if up is None:
        up = (0.0, 0.0, 1.0) if abs(z.y) > 0.9 else (0.0, 1.0, 0.0)
    x = Vector(up).cross(z).normalized()
    y = z.cross(x)
    m = Matrix.Identity(4)
    for r in range(3):
        m[r][0], m[r][1], m[r][2], m[r][3] = x[r], y[r], z[r], a[r]
    return m, length


# Prisma recto de un polígono convexo (x, y) entre z0 y z1, con las caras hacia fuera
def prism(mesh, poly, z0, z1, material, caps=True):
    cx = sum(p[0] for p in poly) / len(poly)
    cy = sum(p[1] for p in poly) / len(poly)
    n = len(poly)
    for i in range(n):
        a, b = poly[i], poly[(i + 1) % n]
        out = ((a[0] + b[0]) * 0.5 - cx, (a[1] + b[1]) * 0.5 - cy, 0.0)
        oriented_face(mesh, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], material, out)
    if caps:
        oriented_face(mesh, [(p[0], p[1], z0) for p in poly], material, (0.0, 0.0, z0 - z1))
        oriented_face(mesh, [(p[0], p[1], z1) for p in poly], material, (0.0, 0.0, z1 - z0))


# Barra maciza de sección w × h (w en x local, h en y local) de a a b
def bar(mesh, a, b, w, h, material, up=None):
    m, length = segment_frame(a, b, up)
    box(Placed(mesh, m), -w / 2, w / 2, -h / 2, h / 2, 0.0, length, material)


# Tubo rectangular hueco de a a b: fuera w × h, pared "wall"; se ve el hueco en los extremos
def hollow_tube(mesh, a, b, w, h, wall, material, up=None):
    m, length = segment_frame(a, b, up)
    pm = Placed(mesh, m)
    x0, x1, y0, y1 = -w / 2, w / 2, -h / 2, h / 2
    i0, i1, j0, j1 = x0 + wall, x1 - wall, y0 + wall, y1 - wall
    outer = [(x0, y0), (x0, y1), (x1, y1), (x1, y0)]
    inner = [(i0, j0), (i0, j1), (i1, j1), (i1, j0)]
    extrude(pm, list(reversed(outer)), [0.0, length], material, closed=True)
    extrude(pm, inner, [0.0, length], material, closed=True)
    for z, toward in ((0.0, (0.0, 0.0, -1.0)), (length, (0.0, 0.0, 1.0))):
        for k in range(4):
            oriented_face(pm, [(outer[k][0], outer[k][1], z), (outer[(k + 1) % 4][0], outer[(k + 1) % 4][1], z),
                               (inner[(k + 1) % 4][0], inner[(k + 1) % 4][1], z), (inner[k][0], inner[k][1], z)],
                          material, toward)


# Perfil en H de a a b: alas de W × t perpendiculares a la x local y alma de grueso "web"
def h_beam(mesh, a, b, width, flange, web, material, up=None):
    m, length = segment_frame(a, b, up)
    pm = Placed(mesh, m)
    h, f, w = width / 2, flange, web / 2
    poly = [(-h, -h), (-h + f, -h), (-h + f, -w), (h - f, -w), (h - f, -h), (h, -h), (h, h), (h - f, h), (h - f, w),
            (-h + f, w), (-h + f, h), (-h, h)]
    extrude(pm, list(reversed(poly)), [0.0, length], material, closed=True)
    oriented_face(pm, [(p[0], p[1], 0.0) for p in poly], material, (0.0, 0.0, -1.0))
    oriented_face(pm, [(p[0], p[1], length) for p in poly], material, (0.0, 0.0, 1.0))


# Barra redonda de a a b (6 lados: cables, varillas, tornillos alargados)
def rod(mesh, a, b, radius, material, segments=6, caps=True):
    m, length = segment_frame(a, b)
    ring = [(radius * math.cos(2 * math.pi * k / segments), radius * math.sin(2 * math.pi * k / segments))
            for k in range(segments)]
    prism(Placed(mesh, m), ring, 0.0, length, material, caps=caps)


# Tornillo de cabeza hexagonal apoyado en "base", hacia "normal"
def bolt(mesh, base, normal, material, radius=0.028, height=0.02):
    n = Vector(normal).normalized()
    oriented_cylinder(mesh, tuple(Vector(base) - n * 0.002), tuple(n), radius, height + 0.002, 6, material)


# Cartela: placa recortada (esquinas achaflanadas) de lado "size" en el plano z = zc, de grueso "thick" hacia el lado
# de "side" (±1), con 4 tornillos por fuera (en bolt_mesh, si se da: los tornillos no se biselan)
def gusset(mesh, xc, yc, zc, side, size, thick, material, bolt_material, bolt_mesh=None):
    h, c = size / 2, size * 0.18
    poly = [(xc - h + c, yc - h), (xc + h - c, yc - h), (xc + h, yc - h + c), (xc + h, yc + h - c),
            (xc + h - c, yc + h), (xc - h + c, yc + h), (xc - h, yc + h - c), (xc - h, yc - h + c)]
    prism(mesh, poly, zc, zc + side * thick, material)
    for dx, dy in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        bolt(bolt_mesh or mesh, (xc + dx * size * 0.3, yc + dy * size * 0.3, zc + side * thick), (0.0, 0.0, side),
             bolt_material)


# Cable tensor de a a b: cable fino, tensor en el centro y horquilla en cada extremo
def tension_cable(mesh, a, b, material):
    m, length = segment_frame(a, b)
    pm = Placed(mesh, m)
    rod(mesh, a, b, 0.02, material)
    mid = length / 2
    turn = min(0.35, 0.4 * length) / 2       # en tramos cortos, tensor y horquillas más cortos
    fork = min(0.14, 0.2 * length)
    ring = [(0.05 * math.cos(2 * math.pi * k / 8), 0.05 * math.sin(2 * math.pi * k / 8)) for k in range(8)]
    prism(pm, ring, mid - turn, mid + turn, material)
    for z0, z1 in ((0.0, fork), (length - fork, length)):
        box(pm, -0.05, 0.05, -0.03, 0.03, z0, z1, material)


# Barandilla a lo largo de x (de x0 a x1) sobre y, en z: postes cada 2,5 m, pasamanos, barra media y rodapié
def railing(mesh, x0, x1, y, z, material):
    n = max(1, int(round((x1 - x0) / 2.5)))
    for k in range(n + 1):
        x = x0 + (x1 - x0) * k / n
        rod(mesh, (x, y, z), (x, y + 1.1, z), 0.025, material)
    rod(mesh, (x0, y + 1.1, z), (x1, y + 1.1, z), 0.03, material)
    rod(mesh, (x0, y + 0.55, z), (x1, y + 0.55, z), 0.02, material)
    box(mesh, x0, x1, y, y + 0.12, z - 0.006, z + 0.006, material)


# Escalerilla vertical delante de una cara de normal ±x (out): largueros a ±0,25 m de z, peldaños cada 30 cm, ménsulas
# hasta la cara cada 3 m y quitamiedos (aros y tres flejes) desde 2,5 m por encima de y0
def ladder(mesh, face_x, z, y0, y1, out, material, rung_material):
    x = face_x + out * 0.35
    for dz in (-0.25, 0.25):
        box(mesh, x - 0.025, x + 0.025, y0, y1, z + dz - 0.03, z + dz + 0.03, material)
        for yb in steps(y0 + 0.5, y1 - 0.5, 3.0):
            bar(mesh, (face_x, yb, z + dz), (x, yb, z + dz), 0.04, 0.06, material)
    y = y0 + 0.15
    while y < y1 - 0.05:
        rod(mesh, (x, y, z - 0.25), (x, y, z + 0.25), 0.016, rung_material)
        y += 0.3
    hoops = []
    y = y0 + 2.5
    while y < y1 - 0.3:
        hoops.append(y)
        y += 1.2
    for yh in hoops:
        pts = [(x + out * 0.4 * math.cos(a), yh, z + 0.4 * math.sin(a))
               for a in [math.radians(-90 + 22.5 * k) for k in range(9)]]
        for p, q in zip(pts, pts[1:]):
            bar(mesh, p, q, 0.012, 0.04, material, up=(0.0, 1.0, 0.0))
        for dz in (-0.25, 0.25):
            bar(mesh, (x, yh, z + dz), (x, yh, z + 0.4 * (1 if dz > 0 else -1)), 0.012, 0.04, material,
                up=(0.0, 1.0, 0.0))
    if len(hoops) > 1:
        for a in (-45.0, 0.0, 45.0):
            r = math.radians(a)
            p = (x + out * 0.4 * math.cos(r), 0.0, z + 0.4 * math.sin(r))
            box(mesh, p[0] - 0.006, p[0] + 0.006, hoops[0], hoops[-1], p[2] - 0.02, p[2] + 0.02, material)


# Rejilla de pasarela: un plano con la normal hacia +y y la UV en metros (u = x, v = z); el material recorta las celdas
# con alpha (spec circuito-meta-salida, 3.7: celda de 25 cm)
def grate_plane(mesh, x0, x1, z0, z1, y, material, mask):
    mesh.part(mask, lambda p: (p[0], p[2]))
    oriented_face(mesh, [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], material, (0.0, 1.0, 0.0))


# ---------- Objetos de Blender ----------

def clear_file():
    for scene in list(bpy.data.scenes)[1:]:
        bpy.data.scenes.remove(scene)
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images,
                  bpy.data.worlds):
        for item in list(block):
            block.remove(item)


def empty(name, parent, collection, location=(0.0, 0.0, 0.0), rotation=None):
    obj = bpy.data.objects.new(name, None)
    collection.objects.link(obj)
    obj.parent = parent
    obj.location = location
    if rotation is not None:
        obj.rotation_euler = rotation
    return obj


def make_materials(names):
    mats = {}
    for name in names:
        mat = bpy.data.materials.new(name)
        mat.use_backface_culling = True    # una sola cara: Godot las sustituye por los materiales del kit
        mats[name] = mat
    return mats


# Objeto de malla con su máscara (atributo de color "Mask", por esquina, en float sin conversión), su UV y, si se pide,
# bisel en las aristas vivas y weighted normals (3.4). Los modificadores se aplican al exportar.
# El exportador de glTF da la vuelta a la v (v → 1 − v): se guarda 1 − v para que en Godot llegue v.
def mesh_object(name, mesh_data, mats, parent, collection, bevel=0.0, bevel_segments=3, bevel_angle=30.0,
                weighted=False):
    me = bpy.data.meshes.new(name)
    me.from_pydata(mesh_data.verts, [], [f for f, _ in mesh_data.faces])
    for m in mesh_data.materials:
        me.materials.append(mats[m])
    me.polygons.foreach_set("material_index", [s for _, s in mesh_data.faces])
    me.polygons.foreach_set("use_smooth", [True] * len(mesh_data.faces))
    uv, col = [], []
    for f, _ in mesh_data.faces:
        for v in f:
            u = mesh_data.uvs[v]
            uv += [u[0], 1.0 - u[1]]
            col += list(mesh_data.masks[v])
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", uv)
    attr = me.color_attributes.new(name="Mask", type="FLOAT_COLOR", domain="CORNER")
    attr.data.foreach_set("color", col)
    me.color_attributes.active_color = attr
    me.update()
    obj = bpy.data.objects.new(name, me)
    collection.objects.link(obj)
    obj.parent = parent
    if bevel > 0.0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = bevel_segments
        mod.limit_method = "ANGLE"
        mod.angle_limit = math.radians(bevel_angle)
        mod.use_clamp_overlap = True
        mod.harden_normals = False
    # weighted: weighted normals sin bisel (p. ej. un suelo con las ranuras ya modeladas)
    if bevel > 0.0 or weighted:
        wn = obj.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
        wn.mode = "FACE_AREA"
        wn.weight = 50
        wn.keep_sharp = True
    return obj


# Un objeto con biseles distintos por partes (spec circuito-meta-salida, 2.5: 3 cm en estructura grande, 1,5 cm en
# perfiles, 0,8 cm en piezas pequeñas): cada (malla, bisel, segmentos) va en un objeto con su bisel y sus weighted
# normals, se aplica (bake_modifiers) y se juntan todos en uno, con el nombre del contrato. Cada parte puede llevar un
# cuarto valor, uv(p): su UV se vuelve a calcular desde la posición tras el bisel (si no, sus últimos bits cambian de
# una ejecución a otra; ver bake_modifiers)
def joined_object(name, parts, mats, parent, collection):
    objs = []
    for k, part in enumerate(parts):
        mesh_data, bevel, segments = part[:3]
        if not mesh_data.faces:
            continue
        obj = mesh_object(f"{name}_part{k}", mesh_data, mats, parent, collection, bevel=bevel,
                          bevel_segments=segments, weighted=True)
        objs.append((obj, part[3] if len(part) > 3 else None))
    bpy.context.view_layer.update()
    for obj, uv_fn in objs:
        bake_modifiers(obj, uv_fn)
    objs = [obj for obj, _ in objs]
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    obj = objs[0]
    obj.name = name
    obj.data.name = name
    return obj


# Punto de luz (L_*) o de efectos (FX_*): vacío hijo del objeto al que pertenece, con sus datos como propiedades
def point(name, owner, collection, location, **props):
    obj = empty(name, owner, collection, location)
    for k, v in props.items():
        obj[k] = v
    return obj


# ---------- Contrato (3.3) ----------

def palette_names():
    with open(PALETTE, encoding="utf-8") as f:
        return set(re.findall(r"public static readonly Color (\w+)\s*=", f.read()))


# contract = {"piece": "KitProbe", "objects": {nombre: {"role", "kind", "materials"}}, "lights": {nombre: dueño},
#             "fx": {nombre: dueño}}
def check_contract(contract, root):
    prefix = contract["piece"]
    objs = {o.name: o for o in root.children_recursive}
    bad = []
    for name, spec in contract["objects"].items():
        role = spec["role"]
        if role not in ROLES:
            bad.append(f"{name}: papel {role} desconocido")
        want = {"module": prefix + "Module", "capIn": prefix + "CapIn", "capOut": prefix + "CapOut",
                "point": prefix}.get(role)
        # own_name: otro objeto puntual en el mismo .glb, con su propio nombre (p. ej. StartLights junto a
        # StartFinishTower; spec circuito-meta-salida, 4.5)
        if spec.get("own_name"):
            want = name if role == "point" and re.fullmatch(r"[A-Z][A-Za-z0-9]*", name) else "<Nombre> puntual"
        if name != want:
            bad.append(f"{name}: con papel {role} tiene que llamarse {want}")
        # material_prefixes: prefijos de material propios de la pieza (p. ej. M_Tower y M_Board en la meta; spec
        # circuito-meta-salida, 3.7); sin ellos, M_<Pieza>
        prefixes = spec.get("material_prefixes", ["M_" + prefix])
        obj = objs.get(name)
        if obj is None or obj.type != "MESH":
            bad.append(f"falta el objeto {name}")
            continue
        have = [m.name for m in obj.data.materials if m is not None]
        used = {obj.data.materials[p.material_index].name for p in obj.data.polygons
                if obj.data.materials[p.material_index] is not None}
        for m in spec["materials"]:
            if not any(m.startswith(p) for p in prefixes):
                bad.append(f"{name}/{m}: los materiales van como {' o '.join(p + '<Superficie>' for p in prefixes)}")
            if m not in have or m not in used:
                bad.append(f"falta el material {name}/{m}")
        if obj.data.color_attributes.get("Mask") is None:
            bad.append(f"{name}: sin máscara de color de vértice")
    colors = palette_names()
    # pending_colors: colores que la spec de la pieza pide y que Palette.cs aún no tiene (los añade la etapa de Godot,
    # avisando antes); se aceptan con un aviso en consola
    for name in contract.get("pending_colors", []):
        if name not in colors:
            print(f"[Kit:{prefix}] aviso: el color {name} aún no está en Palette.cs (pendiente de la etapa de Godot)")
            colors.add(name)
    for name, owner in contract.get("lights", {}).items():
        obj = objs.get(name)
        if not name.startswith("L_") or obj is None or obj.type != "EMPTY" or obj.parent is None \
                or obj.parent.name != owner:
            bad.append(f"falta el punto de luz {name} en {owner}")
            continue
        for prop in ("color", "energy", "range"):
            if prop not in obj:
                bad.append(f"{name}: falta la propiedad {prop}")
        if "color" in obj and obj["color"] not in colors:
            bad.append(f"{name}: el color {obj['color']} no está en Palette.cs")
    for name, owner in contract.get("fx", {}).items():
        obj = objs.get(name)
        if not name.startswith("FX_") or obj is None or obj.type != "EMPTY" or obj.parent is None \
                or obj.parent.name != owner:
            bad.append(f"falta el punto de efectos {name} en {owner}")
    if bad:
        raise RuntimeError("Contrato del kit mal: " + "; ".join(bad))


# ---------- Malla evaluada (con bisel y normales) ----------

def evaluated(obj):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = obj.evaluated_get(dg)
    me = ev.to_mesh()
    me.calc_loop_triangles()
    tris = {}
    for t in me.loop_triangles:
        tris[t.material_index] = tris.get(t.material_index, 0) + 1
    low = [min(v.co[k] for v in me.vertices) for k in range(3)]
    high = [max(v.co[k] for v in me.vertices) for k in range(3)]
    total = len(me.loop_triangles)
    ev.to_mesh_clear()
    return total, tris, low, high


def r4(v):
    return [round(c + 0.0, 4) for c in v]


# Aplica bisel y weighted normals a la malla y redondea las UV a 1e-6. El bisel interpola las UV con varios hilos y su
# último bit cambia de una ejecución a otra; así el .glb sale igual byte a byte (3.1). Posiciones, normales y máscaras
# ya salen exactas.
# uv_fn(p) → (u, v): si la UV es función de la posición, se vuelve a calcular en cada esquina tras el bisel (la
# posición sí sale exacta; el redondeo no basta cuando un valor cae justo en el borde del redondeo)
def bake_modifiers(obj, uv_fn=None):
    if not obj.modifiers:
        return
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(obj.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    for layer in me.uv_layers:
        uv = [0.0] * (len(layer.data) * 2)
        if uv_fn is not None:
            for k, loop in enumerate(me.loops):
                u, v = uv_fn(tuple(me.vertices[loop.vertex_index].co))
                uv[2 * k], uv[2 * k + 1] = u, 1.0 - v
        else:
            layer.data.foreach_get("uv", uv)
        layer.data.foreach_set("uv", [round(c, 6) + 0.0 for c in uv])
    old = obj.data
    obj.modifiers.clear()
    obj.data = me
    me.name = old.name
    bpy.data.meshes.remove(old)
    me.name = obj.name


# ---------- Lectura del .glb: lo que va a leer Godot ----------

def read_glb(path):
    with open(path, "rb") as f:
        data = f.read()
    magic, _, _ = struct.unpack_from("<III", data, 0)
    if magic != 0x46546C67:
        raise RuntimeError(f"{path} no es un GLB")
    length, _ = struct.unpack_from("<II", data, 12)
    doc = json.loads(data[20:20 + length])
    off = 20 + length
    blen, _ = struct.unpack_from("<II", data, off)
    return doc, data[off + 8:off + 8 + blen]


def _accessor(doc, binary, index):
    acc = doc["accessors"][index]
    view = doc["bufferViews"][acc["bufferView"]]
    size = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[acc["type"]]
    fmt, width, scale = {5126: ("f", 4, None), 5123: ("H", 2, 65535.0), 5121: ("B", 1, 255.0),
                         5125: ("I", 4, None)}[acc["componentType"]]
    stride = view.get("byteStride", width * size)
    start = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
    out = []
    for k in range(acc["count"]):
        v = struct.unpack_from(f"<{size}{fmt}", binary, start + k * stride)
        if scale is not None and acc.get("normalized", False):
            v = tuple(c / scale for c in v)
        out.append(v)
    return out


def _node_matrix(node):
    t = Vector(node.get("translation", (0, 0, 0)))
    r = node.get("rotation", (0, 0, 0, 1))
    s = node.get("scale", (1, 1, 1))
    m = Quaternion((r[3], r[0], r[1], r[2])).to_matrix().to_4x4()
    return Matrix.Translation(t) @ m @ Matrix.Diagonal((s[0], s[1], s[2], 1.0))


# Por (objeto, material): posiciones y normales (con la transformación de sus nodos), UV, máscara e índices
def glb_surfaces(path):
    doc, binary = read_glb(path)
    parents = {}
    for i, node in enumerate(doc["nodes"]):
        for c in node.get("children", []):
            parents[c] = i
    out = {}
    for i, node in enumerate(doc["nodes"]):
        if "mesh" not in node:
            continue
        m, j = Matrix.Identity(4), i
        while j is not None:
            m = _node_matrix(doc["nodes"][j]) @ m
            j = parents.get(j)
        rot = m.to_3x3()
        for prim in doc["meshes"][node["mesh"]]["primitives"]:
            a = prim["attributes"]
            mat = doc["materials"][prim["material"]]["name"]
            pos = [tuple(m @ Vector(p)) for p in _accessor(doc, binary, a["POSITION"])]
            nor = [tuple((rot @ Vector(n)).normalized()) for n in _accessor(doc, binary, a["NORMAL"])] \
                if "NORMAL" in a else None
            uv = _accessor(doc, binary, a["TEXCOORD_0"]) if "TEXCOORD_0" in a else None
            col = _accessor(doc, binary, a["COLOR_0"]) if "COLOR_0" in a else None
            idx = [k[0] for k in _accessor(doc, binary, prim["indices"])] if "indices" in prim else None
            out[(node["name"], mat)] = {"pos": pos, "nor": nor, "uv": uv, "col": col, "idx": idx}
    return out


# Lo que tiene que cumplir el .glb: cada superficie del contrato, con normales, UV y máscara (en float, tal cual); y en
# los módulos, la fila de z = 0 igual que la de z = M (posición y normal), para que la vuelta cierre sin hueco ni
# costura de luz (2.1).
def check_glb(path, contract, module_length):
    surfaces = glb_surfaces(path)
    bad = []
    seams = []

    def check_seam(label, s):
        gap = seam_error(s, module_length)
        seams.append((label, gap))
        if gap is None:
            bad.append(f"{label}: las filas de z = 0 y z = {module_length} no casan")
        elif gap > 1e-3:
            bad.append(f"{label}: junta de módulo con error {gap:.5f}")

    for name, spec in contract["objects"].items():
        # seam_groups: materiales que se reparten la junta de módulo (p. ej. las placas del piano: la de z = 0 de un
        # color y la de z = M del otro); se comprueban juntos
        # seam_free: materiales que no cruzan la junta de módulo (p. ej. un trazo cerrado que empieza en z = 0)
        grouped = [m for group in spec.get("seam_groups", []) for m in group] + list(spec.get("seam_free", []))
        for mat in spec["materials"]:
            s = surfaces.get((name, mat))
            if s is None:
                bad.append(f"falta {name}/{mat} en el GLB")
                continue
            for key, label in (("nor", "normales"), ("uv", "UV"), ("col", "máscara")):
                if s[key] is None:
                    bad.append(f"{name}/{mat} sin {label}")
            if s["col"] is not None and any(len(c) != 4 for c in s["col"]):
                bad.append(f"{name}/{mat}: la máscara no es RGBA")
            if spec["role"] == "module" and s["nor"] is not None and mat not in grouped:
                check_seam(f"{name}/{mat}", s)
        if spec["role"] == "module":
            for group in spec.get("seam_groups", []):
                parts = [surfaces.get((name, m)) for m in group]
                if any(p is None or p["nor"] is None for p in parts):
                    continue
                merged = {"pos": [q for p in parts for q in p["pos"]], "nor": [q for p in parts for q in p["nor"]]}
                check_seam(f"{name}/{'+'.join(group)}", merged)
    if bad:
        raise RuntimeError("GLB mal: " + "; ".join(bad))
    return surfaces, seams


# Error máximo entre la fila de z = 0 y la de z = M (posición en m y normal, lo que sea mayor). None si no casan.
def seam_error(surface, length):
    first = [(p, n) for p, n in zip(surface["pos"], surface["nor"]) if abs(p[2]) < TOL]
    last = [(p, n) for p, n in zip(surface["pos"], surface["nor"]) if abs(p[2] - length) < TOL]
    if not first and not last:
        return 0.0
    if not first or not last:
        return None
    worst = 0.0
    for p, n in first:
        best = None
        for q, w in last:
            d = math.hypot(p[0] - q[0], p[1] - q[1])
            if d < 1e-3:
                e = max(d, math.dist(n, w))
                best = e if best is None else min(best, e)
        if best is None:
            return None
        worst = max(worst, best)
    return worst


def check_masks(path, contract, masks):
    # masks: {(objeto, material): función p → rgba esperada}. Comprueba que la máscara llega a Godot sin convertir.
    # Tolerancia 0,05: el bisel interpola el color por la malla, no por la posición, así que en los cantos un degradado
    # se corre hasta (pendiente × ancho del bisel); con un error de sRGB/lineal saldría bastante más
    surfaces = glb_surfaces(path)
    bad = []
    for key, fn in masks.items():
        s = surfaces[key]
        for p, c in zip(s["pos"], s["col"]):
            want = fn(p)
            if max(abs(a - b) for a, b in zip(c, want)) > 0.05:
                bad.append(f"{key[0]}/{key[1]}: máscara {r4(c)} en {r4(p)}, se esperaba {r4(want)}")
                break
    if bad:
        raise RuntimeError("Máscara mal: " + "; ".join(bad))


# ---------- Manifiesto (3.5) ----------

def write_manifest(path, info, contract, objs, root):
    objects = []
    for name, spec in contract["objects"].items():
        obj = objs[name]
        total, tris, low, high = evaluated(obj)
        surfaces = [{"material": m, "triangles": tris.get(k, 0)} for k, m in enumerate(spec["materials"])]
        entry = {"name": name, "role": spec["role"], "kind": spec["kind"], "triangles": total,
                 "surfaces": surfaces, "box": {"min": r4(low), "max": r4(high)}}
        if spec["role"] in ("capIn", "capOut"):
            entry["length"] = spec["length"]
        objects.append(entry)
    all_objs = {o.name: o for o in root.children_recursive}
    lights = []
    for name, owner in contract.get("lights", {}).items():
        o = all_objs[name]
        entry = {"name": name, "object": owner, "position": r4(o.location), "color": o["color"],
                 "energy": round(float(o["energy"]), 4), "range": round(float(o["range"]), 4)}
        # every = n: el punto solo vale en uno de cada n módulos (spec circuito-suelo-pianos-barrera, 4.5)
        if "every" in o:
            entry["every"] = int(o["every"])
        # Foco (spec circuito-postes, 3.8), opcionales: medio ángulo del cono en grados y dirección en los ejes de la
        # pieza, sin normalizar. Sin ellos, el punto es una luz omni como hasta ahora
        if "spot_angle" in o:
            entry["spot_angle"] = round(float(o["spot_angle"]), 4)
        if "direction" in o:
            entry["direction"] = r4(o["direction"])
        lights.append(entry)
    fx = []
    for name, owner in contract.get("fx", {}).items():
        o = all_objs[name]
        data = {k: o[k] for k in o.keys() if not k.startswith("_")}
        fx.append({"name": name, "object": owner, "position": r4(o.location), "data": data})
    materials = []
    for spec in contract["objects"].values():
        for m in spec["materials"]:
            if m not in materials:
                materials.append(m)
    manifest = {
        "blender": bpy.app.version_string,
        "exported": datetime.date.today().isoformat(),
        "piece": info["id"],
        "anchor": info["anchor"],
        "referenceHalfWidth": info.get("reference_half_width", TRACK_HALF_WIDTH),
        "margin": info.get("margin", 0.0),
        # Superficies con otro anclaje que el de la pieza (p. ej. la luz de borde del suelo, Borde en un suelo de Eje)
        "surfaceAnchors": dict(info.get("surface_anchors", {})),
        "moduleLength": info.get("module_length"),
        "masks": {"r": "wear", "g": "dirt", "b": "light", "a": "free"},
        "materials": materials,
        "objects": objects,
        "lights": lights,
        "fx": fx,
    }
    # manifest_extra: datos propios de la pieza que el kit de Godot no lee todavía (p. ej. la sección del túnel)
    manifest.update(info.get("manifest_extra", {}))
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
        f.write("\n")
    return manifest


# ---------- Exportación ----------

def export_glb(path, root):
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = root
    root.select_set(True)
    for child in root.children_recursive:
        child.select_set(True)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_apply=True,
        export_normals=True,
        export_tangents=False,           # Godot las calcula tras doblar (2.3)
        export_vertex_color="NAME",
        export_vertex_color_name="Mask",
        export_all_vertex_colors=False,
        export_materials="EXPORT",
        export_extras=True,              # las propiedades de los puntos L_* y FX_*
        export_cameras=False,
        export_lights=False,
        export_animations=False,
    )


# ---------- Capturas (3.6) ----------

def preview_color(mat, color, emission=0.0, roughness=0.6, metallic=0.0):
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if emission > 0.0:
        bsdf.inputs["Emission Color"].default_value = (*color, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission


# Rejilla de las capturas: el color y las celdas recortadas (barras de "bar" m cada "cell" m sobre la UV en metros),
# vista por las dos caras
def preview_grate(mat, color, cell=0.25, bar_width=0.05, roughness=0.45, metallic=0.75):
    preview_color(mat, color, roughness=roughness, metallic=metallic)
    tree = mat.node_tree
    bsdf = next(n for n in tree.nodes if n.type == "BSDF_PRINCIPLED")
    uv = tree.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "UVMap"
    sep = tree.nodes.new("ShaderNodeSeparateXYZ")
    tree.links.new(uv.outputs["UV"], sep.inputs["Vector"])
    hits = []
    for axis in ("X", "Y"):
        scale = tree.nodes.new("ShaderNodeMath")
        scale.operation = "MULTIPLY"
        scale.inputs[1].default_value = 1.0 / cell
        tree.links.new(sep.outputs[axis], scale.inputs[0])
        frac = tree.nodes.new("ShaderNodeMath")
        frac.operation = "FRACT"
        tree.links.new(scale.outputs[0], frac.inputs[0])
        less = tree.nodes.new("ShaderNodeMath")
        less.operation = "LESS_THAN"
        less.inputs[1].default_value = bar_width / cell
        tree.links.new(frac.outputs[0], less.inputs[0])
        hits.append(less)
    both = tree.nodes.new("ShaderNodeMath")
    both.operation = "MAXIMUM"
    tree.links.new(hits[0].outputs[0], both.inputs[0])
    tree.links.new(hits[1].outputs[0], both.inputs[1])
    tree.links.new(both.outputs[0], bsdf.inputs["Alpha"])
    mat.use_backface_culling = False
    if hasattr(mat, "surface_render_method"):
        mat.surface_render_method = "DITHERED"


# Pantalla de las capturas: fondo oscuro con rayado vertical cian tenue (sin contenido: lo dibuja Godot)
def preview_screen(mat, emission=1.5):
    tree = mat.node_tree
    tree.nodes.clear()
    out = tree.nodes.new("ShaderNodeOutputMaterial")
    uv = tree.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "UVMap"
    sep = tree.nodes.new("ShaderNodeSeparateXYZ")
    tree.links.new(uv.outputs["UV"], sep.inputs["Vector"])
    wave = tree.nodes.new("ShaderNodeMath")
    wave.operation = "MULTIPLY"
    wave.inputs[1].default_value = 128.0
    tree.links.new(sep.outputs["X"], wave.inputs[0])
    frac = tree.nodes.new("ShaderNodeMath")
    frac.operation = "FRACT"
    tree.links.new(wave.outputs[0], frac.inputs[0])
    line = tree.nodes.new("ShaderNodeMath")
    line.operation = "LESS_THAN"
    line.inputs[1].default_value = 0.25
    tree.links.new(frac.outputs[0], line.inputs[0])
    mix = tree.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.inputs["A"].default_value = (0.004, 0.006, 0.012, 1.0)
    mix.inputs["B"].default_value = (0.004, 0.06, 0.08, 1.0)
    tree.links.new(line.outputs[0], mix.inputs["Factor"])
    em = tree.nodes.new("ShaderNodeEmission")
    em.inputs["Strength"].default_value = emission
    tree.links.new(mix.outputs["Result"], em.inputs["Color"])
    tree.links.new(em.outputs["Emission"], out.inputs["Surface"])


def _flat_material(name, color, emission=0.0):
    mat = bpy.data.materials.new(name)
    preview_color(mat, color, emission, 0.9)
    return mat


def _preview_quad(name, corners, mat, collection, parent):
    me = bpy.data.meshes.new(name)
    me.from_pydata(corners, [], [[0, 1, 2, 3]])
    me.materials.append(mat)
    obj = bpy.data.objects.new(name, me)
    collection.objects.link(obj)
    obj.parent = parent
    return obj


def _camera_shot(scene, collection, root, path, eye, target, fov):
    cam = bpy.data.cameras.new("PreviewCamera")
    cam.sensor_fit = "VERTICAL"
    cam.angle_y = math.radians(fov)
    cam.clip_start = 0.05
    cam.clip_end = 1000.0
    obj = bpy.data.objects.new("PreviewCamera", cam)
    collection.objects.link(obj)
    obj.parent = root
    # La cámara mira hacia su −Z: lookAt con el objetivo y el ojo cambiados
    m = g.look_at(tuple(eye), tuple(2 * e - t for e, t in zip(eye, target)))
    obj.matrix_basis = Matrix([list(r) for r in m])
    scene.camera = obj
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.dither_intensity = 0.0
    for prop in scene.render.bl_rna.properties:
        if prop.identifier.startswith("use_stamp"):
            setattr(scene.render, prop.identifier, False)
    scene.render.filepath = path
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True, scene=scene.name)
    strip_png_text(path)
    bpy.data.objects.remove(obj)
    bpy.data.cameras.remove(cam)


# Un tramo recto de pista de 40 m con el kit colocado: suelo oscuro, bordes de luz, barrera provisional gris (solo
# captura) y una nave provisional en el carril derecho. Tres vistas: persecución (6 m detrás y 2,5 m arriba de la nave),
# cabina (1,2 m de altura) y pie de pista (fuera de la barrera derecha).
# placements: lista de (objeto, x, y, z, espejo); las piezas Borde del lado izquierdo van con espejo.
# lights: lista de (posición, color, vatios) para las luces de los puntos L_*.
def render_previews(scene, out, piece_name, hide, placements, lights, length=120.0, details=(), mask_shots=(),
                    mask_materials=(), provisional=True):
    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    world = bpy.data.worlds.new("PreviewWorld")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.012, 0.016, 0.03, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    scene.world = world

    collection = bpy.data.collections.new("Preview")
    scene.collection.children.link(collection)
    # Los ejes del kit (x derecha, y arriba, z adelante) son zurdos y Blender es diestro: sin más, +x saldría a la
    # izquierda de la imagen. La escena va reflejada en x y las cámaras cuelgan de otra raíz sin reflejar, con su x
    # cambiada de signo, para que la captura se vea como en el juego
    root = empty("PreviewRoot", None, collection, rotation=(math.pi / 2, 0.0, 0.0))
    root.scale = (-1.0, 1.0, 1.0)
    cam_root = empty("PreviewCameras", None, collection, rotation=(math.pi / 2, 0.0, 0.0))
    for obj in hide:
        obj.hide_render = True

    hw, z0, z1 = TRACK_HALF_WIDTH, -20.0, length
    floor = _flat_material("PreviewFloor", (0.02, 0.022, 0.03))
    edge = _flat_material("PreviewEdge", (0.03, 0.75, 1.0), 2.0)
    wall = _flat_material("PreviewWall", (0.32, 0.34, 0.38))
    ship = _flat_material("PreviewShip", (0.85, 0.08, 0.55), 0.6)
    # provisional = False: el suelo, los bordes y la barrera los ponen las piezas reales (placements)
    if provisional:
        _preview_quad("PreviewFloor", [(-hw - 8, 0, z0), (hw + 8, 0, z0), (hw + 8, 0, z1), (-hw - 8, 0, z1)][::-1],
                      floor, collection, root)
    for side in ((-1, 1) if provisional else ()):
        x = side * hw
        _preview_quad(f"PreviewEdge{side}", [(x - 0.06, 0.005, z0), (x + 0.06, 0.005, z0), (x + 0.06, 0.005, z1),
                                             (x - 0.06, 0.005, z1)][::-1], edge, collection, root)
        wm = PieceMesh(["PreviewWall"])
        xa, xb = sorted((side * BARRIER_FACE, side * (BARRIER_FACE + 0.3)))
        box(wm, xa, xb, 0.0, BARRIER_HEIGHT, z0, z1, "PreviewWall")
        mesh_object(f"PreviewWall{side}", wm, {"PreviewWall": wall}, root, collection)

    lane = hw * 2 / 3          # centro del carril derecho (las líneas de carril van a ±hw/3)
    ship_z = 32.0
    sm = PieceMesh(["PreviewShip"])
    box(sm, lane - 1.1, lane + 1.1, 0.3, 0.8, ship_z - 2.5, ship_z + 2.5, "PreviewShip")
    mesh_object("PreviewShip", sm, {"PreviewShip": ship}, root, collection)

    for k, (obj, x, y, z, mirror) in enumerate(placements):
        c = obj.copy()
        c.name = f"{obj.name}_Preview{k}"
        collection.objects.link(c)
        c.parent = root
        c.location = (x, y, z)
        c.scale = (-1.0 if mirror else 1.0, 1.0, 1.0)
        c.hide_render = False
    for k, (pos, color, watts) in enumerate(lights):
        light = bpy.data.lights.new(f"PreviewLamp{k}", "POINT")
        light.color = color
        light.energy = watts
        light.shadow_soft_size = 0.05
        lo = bpy.data.objects.new(f"PreviewLamp{k}", light)
        collection.objects.link(lo)
        lo.parent = root
        lo.location = pos
    # Sol suave desde delante, arriba y a la izquierda: saca la forma de biseles y cantos
    sun = bpy.data.lights.new("PreviewSun", "SUN")
    sun.energy = 1.5
    sun.angle = math.radians(3.0)
    so = bpy.data.objects.new("PreviewSun", sun)
    collection.objects.link(so)
    so.parent = cam_root
    so.matrix_basis = Matrix([list(r) for r in g.look_at((0.0, 0.0, 0.0), (-0.5, 1.0, -0.6))])
    for k, z in enumerate((0.0, 40.0, 80.0)):
        light = bpy.data.lights.new(f"PreviewFill{k}", "POINT")
        light.energy = 6000.0
        light.shadow_soft_size = 2.0
        lo = bpy.data.objects.new(f"PreviewFill{k}", light)
        collection.objects.link(lo)
        lo.parent = root
        lo.location = (0.0, 14.0, z)

    folder = os.path.join(out, "previews")
    shots = [
        ("chase", (lane, 0.55 + 2.5, ship_z - 6.0), (lane, 1.0, ship_z + 30.0), 70),
        ("cockpit", (lane, 1.2, ship_z + 1.5), (lane, 1.0, ship_z + 50.0), 75),
        ("trackside", (hw + 5.0, 2.4, 10.0), (0.0, 0.7, 45.0), 60),
    ]
    paths = []
    # details: planos de cerca para ver biseles y weighted normals (tag, ojo, objetivo, fov)
    def flip(p):
        return (-p[0], p[1], p[2])

    for tag, eye, target, fov in list(shots) + list(details):
        path = os.path.join(folder, f"{piece_name}_{tag}.png")
        _camera_shot(scene, collection, cam_root, path, flip(eye), flip(target), fov)
        paths.append(path)
    # mask_shots: los mismos planos con la máscara de color de vértice como emisión (R desgaste, G suciedad, B luz)
    if mask_shots:
        for mat in mask_materials:
            show_mask(mat)
        for tag, eye, target, fov in mask_shots:
            path = os.path.join(folder, f"{piece_name}_{tag}.png")
            _camera_shot(scene, collection, cam_root, path, flip(eye), flip(target), fov)
            paths.append(path)
    return paths


# Capturas del conjunto (spec circuito-suelo-pianos-barrera): la pieza de este script y sus compañeras (losa, el suelo
# que se diga, pianos y barrera) en el tramo recto de las capturas, para compararlo con la maqueta. Cada script de pieza
# tiene preview_colors(mats) y preview_set(objs) → (colocaciones, luces). Las compañeras se construyen después de
# exportar (no entran en el .glb).
SET_PIECES = ("track_slab", "floor_wet", "kerb_ramp", "barrier_panels")


def assembly_previews(scene, out, piece_module, objs, mats, floor="floor_wet", details=(), mask_shots=(),
                      mask_materials=()):
    import importlib
    names = [floor if n == "floor_wet" else n for n in SET_PIECES]
    if piece_module.INFO["id"] not in names:
        names.append(piece_module.INFO["id"])
    placements, lights, hide = [], [], []
    collection = scene.collection
    for name in names:
        if name == piece_module.INFO["id"]:
            mod, o, m = piece_module, objs, mats
        else:
            mod = importlib.import_module(name)
            wanted = []
            for spec in mod.CONTRACT["objects"].values():
                wanted += [x for x in spec["materials"] if x not in wanted]
            m = make_materials(wanted)
            r = empty(mod.CONTRACT["piece"] + "Root", None, collection, rotation=(math.pi / 2, 0.0, 0.0))
            o = mod.build(m, r, collection)
        mod.preview_colors(m)
        p, l = mod.preview_set(o)
        placements += p
        lights += l
        hide += list(o.values())
    return render_previews(scene, out, piece_module.INFO["id"], hide, placements, lights, details=details,
                           mask_shots=mask_shots, mask_materials=mask_materials, provisional=False)


# Colocaciones de un módulo continuo a lo largo de las capturas (de z = −20 a 120): (objeto, x, 0, z, espejo)
def preview_run(obj, module_length, x, mirror, z0=-20.0, z1=120.0):
    out = []
    z = z0
    while z < z1:
        out.append((obj, x, 0.0, z, mirror))
        z += module_length
    return out


# Cambia un material por la máscara "Mask" en emisión pura (solo para las capturas, después de exportar)
def show_mask(mat):
    tree = mat.node_tree
    tree.nodes.clear()
    out = tree.nodes.new("ShaderNodeOutputMaterial")
    attr = tree.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "Mask"
    em = tree.nodes.new("ShaderNodeEmission")
    em.inputs["Strength"].default_value = 1.0
    tree.links.new(attr.outputs["Color"], em.inputs["Color"])
    tree.links.new(em.outputs["Emission"], out.inputs["Surface"])


# ---------- Arranque ----------

def parse_args():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = None
    drop = []
    k = 0
    while k < len(args):
        if args[k] == "--out" and k + 1 < len(args):
            out = args[k + 1]
            k += 2
        elif args[k] == "--drop" and k + 1 < len(args):
            drop.append(args[k + 1])
            k += 2
        else:
            k += 1
    return out, drop


# Quita un objeto o un material antes de comprobar el contrato: solo para probar que el script falla (9, Blender)
def apply_drop(names):
    for name in names:
        obj = bpy.data.objects.get(name)
        if obj is not None:
            bpy.data.objects.remove(obj)
            continue
        mat = bpy.data.materials.get(name)
        if mat is not None:
            bpy.data.materials.remove(mat)
            continue
        raise RuntimeError(f"--drop {name}: no hay objeto ni material con ese nombre")


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


# Lo que hace cada pieza, en orden. build(mats, root, collection) → {nombre: objeto}; previews(scene, out, objs) →
# rutas de las capturas; masks: comprobación de máscaras sobre el .glb (opcional).
# info = {"id", "anchor", "module_length", "reference_half_width", "margin", "surface_anchors" (opcional: material →
# anclaje, para las superficies que no van con el de la pieza), "uv_from_position" (opcional: objeto → uv(p), ver
# bake_modifiers)}
def run_piece(info, contract, build, previews, masks=None, checks=None):
    out, drop = parse_args()
    piece_id = info["id"]
    if info["anchor"] not in ANCHORS:
        raise RuntimeError(f"Anclaje {info['anchor']} desconocido")
    all_materials = [m for spec in contract["objects"].values() for m in spec["materials"]]
    for mat, anchor in info.get("surface_anchors", {}).items():
        if anchor not in ANCHORS or mat not in all_materials:
            raise RuntimeError(f"surface_anchors: {mat} → {anchor} no vale")
    for spec in contract["objects"].values():
        if spec["kind"] not in KINDS:
            raise RuntimeError(f"Tipo {spec['kind']} desconocido")
    out = out if out and os.path.isabs(out) else os.path.join(REPO, out or os.path.join("art", "blender", "out",
                                                                                       "kit", piece_id))
    os.makedirs(out, exist_ok=True)
    folder = os.path.join(ASSETS, piece_id)
    glb_path = os.path.join(folder, f"{piece_id}.glb")
    manifest_path = os.path.join(folder, f"{piece_id}.manifest.json")

    clear_file()
    scene = bpy.context.scene
    collection = scene.collection
    materials = []
    for spec in contract["objects"].values():
        materials += [m for m in spec["materials"] if m not in materials]
    mats = make_materials(materials)
    # Raíz girada +90° en X: un punto de la pieza (x, y, z) queda en Blender en (x, −z, y) y vuelve a ser (x, y, z)
    # en glTF. Se llama <Pieza>Root: <Pieza> es el nombre de la pieza puntual
    root = empty(contract["piece"] + "Root", None, collection, rotation=(math.pi / 2, 0.0, 0.0))
    objs = build(mats, root, collection)
    bpy.context.view_layer.update()

    apply_drop(drop)
    for name in list(objs):
        obj = bpy.data.objects.get(name)
        if obj is not None:
            objs[name] = obj
            bake_modifiers(obj, info.get("uv_from_position", {}).get(name))
    check_contract(contract, root)
    os.makedirs(folder, exist_ok=True)
    manifest = write_manifest(manifest_path, info, contract, objs, root)
    export_glb(glb_path, root)
    _, seams = check_glb(glb_path, contract, info.get("module_length") or 0.0)
    if masks:
        check_masks(glb_path, contract, masks)
    # checks(glb_path) → líneas para la consola: comprobaciones propias de la pieza (fallan con RuntimeError)
    extra = checks(glb_path) if checks else []

    shots = previews(scene, out, objs, mats)
    blend = os.path.join(out, f"{piece_id}.blend")
    for old in (blend, blend + "1"):
        if os.path.exists(old):
            os.remove(old)       # sin la copia .blend1 que deja Blender al sobrescribir
    bpy.ops.wm.save_as_mainfile(filepath=blend)

    tag = f"[Kit:{piece_id}]"
    print(f"{tag} Blender {bpy.app.version_string}")
    for o in manifest["objects"]:
        print(f"{tag} {o['name']} ({o['role']}, {o['kind']}): {o['triangles']} triángulos · caja "
              f"{o['box']['min']} → {o['box']['max']}")
    for name, gap in seams:
        print(f"{tag} junta de módulo {name}: error {gap:.6f}")
    for light in manifest["lights"]:
        print(f"{tag} luz {light['name']} en {light['object']} {light['position']}: {light['color']}, "
              f"{light['energy']}, alcance {light['range']} m")
    for line in extra:
        print(f"{tag} {line}")
    for path in shots:
        print(f"{tag} captura {path}")
    print(f"{tag} GLB {os.path.getsize(glb_path)} bytes · sha256 {sha256(glb_path)}")
