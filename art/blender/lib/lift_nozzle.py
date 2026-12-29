# Bocas de sustentación de la panza (spec docs/naves-7-idle.md, 2). Una sola boca modelada a radio 1 que usan los tres
# hull_<nave>.py y los cascos que vengan: cada casco pasa sus materiales y remates (Style) y su lista de bocas (Mouth),
# de 2 a 8. Aquí no hay nada propio de ninguna nave.
#
# Salen tres piezas con todas las bocas juntas, Lift_Housing (faldones, collares, pared de la ranura y álabes), Lift_Bell
# (campanas, nervios y tornillos) y Lift_Inner (fondo de las ranuras), y una por boca, Lift_<XX>_Glow (garganta). Juntas
# porque cada pieza suelta cuesta en Godot, más aún si la nave se mueve (historial, idle etapa 2). El desgaste, el hollín y el metal azulado van en el color
# por vértice (COLOR_0), que multiplica la textura del casco: así no hacen falta texturas nuevas.
#
# La piel del casco es continua: se le abre un hueco debajo del collar (open_hull), que lo tapa.
# Las cabinas no llevan bocas: build() se llama solo desde el main() de cada casco, nunca desde build_hull().
#
# Ejes del casco: morro en −z, y arriba. La boca mira hacia −y.
import math
import os

import numpy as np
from mathutils.geometry import delaunay_2d_cdt

from . import blender_io as io
from . import geometry as g
from . import lamps

SEGMENTS = 64
MIN_MOUTHS, MAX_MOUTHS = 2, 8
TRIANGLE_LIMIT = 5000
SHARED = ("Housing", "Bell", "Inner")
LIGHT_KIND = "lift"
GLOW_K = 0.01          # garganta en reposo: apagada
DIRECTION = (0.0, -1.0, 0.0)

# Medidas en unidades de r (tabla 2.1)
R_COLLAR = 1.72
R_SLOT_OUT, R_SLOT_IN, R_SLOT = 1.36, 1.12, 1.24
R_BOLTS = 1.54
Y_SLOT = 0.20
Y_LIP = -0.18
Y_THROAT, Y_GLOW = 0.40, 0.39
VANES, VANE_THICK = 16, 0.035
BOLTS = 8
BOLT_OUT = 0.025
RIBS = 12
R_HOLE = 1.62          # hueco de la piel: entre la ranura y el borde del collar
EMBED = 0.02           # metros del faldón metidos en la piel
JOINTS = (0, 16, 32, 48)   # columnas con junta (entre tornillos)
JOINT_HALF = 0.018         # semiancho de la junta, en radianes
JOINT_DEPTH = 0.022

# Perfiles (radio, altura), de fuera adentro. Los tramos cortos son biseles: sus normales las mandan las caras grandes.
COLLAR = [(1.72, 0.0), (1.65, -0.090), (1.632, -0.101), (1.618, -0.1025), (1.610, -0.088), (1.602, -0.1045),
          (1.435, -0.1195), (1.415, -0.116), (1.364, -0.066), (1.36, -0.050), (1.36, Y_SLOT)]
COLLAR_JOINTED = range(1, 9)   # puntos que se hunden en las juntas
BELL = [(1.12, Y_SLOT), (1.12, -0.085), (1.114, -0.105), (1.070, -0.171), (1.045, Y_LIP), (1.022, -0.171),
        (1.009, -0.146), (0.996, -0.171), (0.978, Y_LIP), (0.957, -0.168), (0.930, -0.110), (0.868, 0.0), (0.78, 0.14),
        (0.675, 0.243), (0.55, 0.34), (0.42, Y_THROAT)]
# Color por punto de la campana (RGB lineal, de 0 a 1): azul en el labio de dentro, luego morado y paja hacia la garganta
HEAT = [(1.0, 1.0, 1.0)] * 4 + [(0.95, 0.86, 0.72), (0.80, 0.62, 0.60), (0.30, 0.30, 0.40), (0.42, 0.52, 1.0),
                                (0.26, 0.44, 1.0), (0.30, 0.40, 1.0), (0.62, 0.42, 0.92), (0.98, 0.66, 0.48),
                                (0.80, 0.70, 0.60), (0.58, 0.54, 0.52), (0.38, 0.36, 0.35), (0.22, 0.21, 0.21)]


class Mouth:
    # tag: FL, FR, RL, RR…; (x, y, z): centro, con y = asiento; skirt: alto del faldón sin contar lo metido en la piel
    def __init__(self, tag, x, y, z, r, skirt):
        self.tag, self.x, self.y, self.z, self.r, self.skirt = tag, x, y, z, r, skirt

    def name(self, part):
        return f"Lift_{self.tag}_{part}"

    @property
    def point(self):
        return (self.x, self.y + Y_LIP * self.r, self.z)


class Style:
    # housing, bell: materiales del casco que se reutilizan (con sus texturas y su repetición de UV); glow: color
    def __init__(self, housing, bell, housing_repeat, bell_repeat, glow, bolt_radius=0.055, bolt_out=BOLT_OUT,
                 soot=0.75, wear=0.0):
        self.housing, self.bell = housing, bell
        self.housing_repeat, self.bell_repeat = housing_repeat, bell_repeat
        self.glow = glow
        self.bolt_radius, self.bolt_out = bolt_radius, bolt_out
        self.soot, self.wear = soot, wear


class ColorSoup(g.Soup):
    def __init__(self, positions=(), normals=(), uvs=(), colors=()):
        super().__init__(list(positions), list(normals), list(uvs))
        self.colors = list(colors)   # RGB lineal por esquina; lo lee blender_io.mesh_object


# Parejas simétricas: filas (letra, x, y, z, faldón) → bocas <letra>L (x negativa) y <letra>R
def pairs(r, rows):
    return [Mouth(row + side, k * x, y, z, r, skirt) for row, x, y, z, skirt in rows for side, k in lamps.sides()]


# ---------- Contrato con Godot ----------

def piece_names(mouths):
    return [f"Lift_{part}" for part in SHARED] + [m.name("Glow") for m in mouths]


def light_types(mouths):
    return {m.name("Glow"): (LIGHT_KIND, None) for m in mouths}


# Vacíos con el formato de los de lamps: nombre → (matriz, dirección)
def empties(mouths):
    return {m.name("Point"): (lamps.facing(m.point, DIRECTION), DIRECTION) for m in mouths}


# Lista "lift" del manifiesto
def manifest(mouths):
    return [{"name": f"Lift_{m.tag}", "position": [round(c, 4) for c in m.point], "r": m.r,
             "slotRadius": round(R_SLOT * m.r, 4)} for m in mouths]


# ---------- Materiales ----------

# Copia de un material del casco (mismas texturas) con el color por vértice multiplicando su color
def _tinted(source, name):
    mat = source.copy()
    mat.name = name
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    base = next(n for n in nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"]
    mix = nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 1.0
    sockets = [s for s in mix.inputs if s.type == "RGBA"]
    if base.links:
        links.new(base.links[0].from_socket, sockets[0])
    else:
        sockets[0].default_value = base.default_value
    color = nodes.new("ShaderNodeVertexColor")
    color.layer_name = io.COLOR_LAYER
    links.new(color.outputs["Color"], sockets[1])
    links.new(next(s for s in mix.outputs if s.type == "RGBA"), base)
    return mat


# ---------- Mallas ----------

def _mix(a, b, t):
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def _shade(c, k):
    return tuple(x * k for x in c)


def _smooth(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


# Columnas: 64 lados, con las dos vecinas de cada junta arrimadas a ella (la junta no cuesta triángulos)
def _angles():
    step = 2 * math.pi / SEGMENTS
    out = [i * step for i in range(SEGMENTS)]
    for j in JOINTS:
        out[(j - 1) % SEGMENTS] = (j * step - JOINT_HALF) % (2 * math.pi)
        out[(j + 1) % SEGMENTS] = j * step + JOINT_HALF
    return out


ANGLES = _angles()


def _tri(out, corners):
    # corners: (posición, normal, uv, color). El orden se ajusta a las normales
    a, b, c = corners
    n = g._cross(g._sub(b[0], a[0]), g._sub(c[0], a[0]))
    if g._length(n) < 1e-14:
        return
    if g._dot(n, g._add(a[1], g._add(b[1], c[1]))) < 0:
        b, c = c, b
    for p, normal, uv, color in (a, b, c):
        out.positions.append(p)
        out.normals.append(normal)
        out.uvs.append(uv)
        out.colors.append(color)


def _quad(out, a, b, c, d):
    _tri(out, (a, b, c))
    _tri(out, (a, c, d))


# Cara plana de 3 o 4 esquinas con UV en metros por su eje dominante
def _face(out, points, colors, r):
    n = g._normalize(g._cross(g._sub(points[1], points[0]), g._sub(points[2], points[0])))
    return [(p, n, _planar(p, n, r), c) for p, c in zip(points, colors)]


def _planar(p, n, r):
    ax, ay, az = abs(n[0]), abs(n[1]), abs(n[2])
    if ax >= ay and ax >= az:
        return (p[2] * r, p[1] * r)
    return (p[0] * r, p[2] * r) if ay >= az else (p[0] * r, p[1] * r)


# Normales de un perfil por tramo y extremo, pesadas por la longitud (weighted normals): los biseles se suavizan con la
# cara grande de al lado, que sigue plana; por encima de split grados la arista queda viva
def _profile_normals(profile, split=62.0):
    seg, length = [], []
    for (r0, y0), (r1, y1) in zip(profile, profile[1:]):
        l = math.hypot(r1 - r0, y1 - y0)
        seg.append((-(y1 - y0) / l, (r1 - r0) / l))
        length.append(l)
    limit = math.cos(math.radians(split))
    out = []
    for i in range(len(seg)):
        ends = []
        for j in (i - 1, i + 1):
            n = seg[i]
            if 0 <= j < len(seg) and seg[i][0] * seg[j][0] + seg[i][1] * seg[j][1] > limit:
                wi, wj = length[i] ** 2, length[j] ** 2
                n = (n[0] * wi + seg[j][0] * wj, n[1] * wi + seg[j][1] * wj)
                l = math.hypot(*n)
                n = (n[0] / l, n[1] / l)
            ends.append(n)
        out.append(tuple(ends))
    return out


# Vueltas enteras de la textura alrededor de un círculo de radio R (metros): sin costura visible
def _around(radius, repeat):
    turns = max(1, round(2 * math.pi * radius * repeat))
    return turns / repeat


# Torno de un perfil alrededor de y. color(j, ángulo) → RGB. jointed: puntos que se hunden en las juntas
def _lathe(out, profile, r, repeat, color, jointed=()):
    normals = _profile_normals(profile)
    around = _around(profile[len(profile) // 2][0] * r, repeat)
    v = [0.0]
    for (r0, y0), (r1, y1) in zip(profile, profile[1:]):
        v.append(v[-1] + math.hypot(r1 - r0, y1 - y0) * r)
    jointed = set(jointed)
    mean = [g._normalize((normals[max(0, j - 1)][1][0] + normals[min(j, len(normals) - 1)][0][0],
                          normals[max(0, j - 1)][1][1] + normals[min(j, len(normals) - 1)][0][1], 0.0))
            for j in range(len(profile))]

    def corner(i, j, normal):
        a = ANGLES[i % SEGMENTS]
        turn = a / (2 * math.pi) + (1.0 if i == SEGMENTS else 0.0)
        c, s = math.cos(a), math.sin(a)
        pr, py = profile[j]
        tint = color(j, a)
        if j in jointed and i % SEGMENTS in JOINTS:
            pr -= mean[j][0] * JOINT_DEPTH
            py -= mean[j][1] * JOINT_DEPTH
            tint = _shade(tint, 0.08)
        return ((pr * c, py, pr * s), (normal[0] * c, normal[1], normal[0] * s), (turn * around, v[j]), tint)

    for j in range(len(profile) - 1):
        n0, n1 = normals[j]
        for i in range(SEGMENTS):
            _quad(out, corner(i, j, n0), corner(i + 1, j, n0), corner(i + 1, j + 1, n1), corner(i, j + 1, n1))


# Hollín del collar: más hacia la popa (+z), con vetas
def _soot(style, a, k=1.0):
    aft = _smooth(-0.35, 1.0, math.sin(a))
    streak = 0.78 + 0.22 * math.sin(a * 11.0 + 1.3) * math.sin(a * 5.0)
    return 1.0 - style.soot * k * min(1.0, aft * streak + 0.10)


# Desgaste: roces irregulares alrededor del collar
def _wear(style, a, j):
    if style.wear <= 0:
        return 1.0
    n = 0.5 + 0.5 * math.sin(a * 7.0 + j * 1.7) * math.sin(a * 13.0 + j * 0.9 + 0.6)
    return 1.0 - style.wear * n


def _housing_soup(style, m, skirt):
    out = ColorSoup()
    # más oscuro al fondo de la ranura
    depth = {len(COLLAR) - 1: 0.16, len(COLLAR) - 2: 0.75}

    def tint(j, a):
        k = _soot(style, a) * _wear(style, a, j) * depth.get(j, 1.0) * (0.35 if j == 4 else 1.0)
        return (k, k * 0.985, k * 0.96)

    _skirt(out, style, m, skirt)
    _lathe(out, COLLAR, m.r, style.housing_repeat, tint, COLLAR_JOINTED)
    # álabes de la ranura, con el canto de abajo biselado
    h, b = VANE_THICK / 2, 0.010
    section = [(-h, Y_SLOT, 0.18), (-h, b * 1.4, 0.75), (-h + b, 0.0, 0.95), (h - b, 0.0, 0.95), (h, b * 1.4, 0.75),
               (h, Y_SLOT, 0.18)]
    for i in range(VANES):
        a = (i + 0.5) / VANES * 2 * math.pi
        c, s = math.cos(a), math.sin(a)

        def at(rad, w, y):
            return (rad * c - w * s, y, rad * s + w * c)

        for (w0, y0, k0), (w1, y1, k1) in zip(section, section[1:]):
            points = [at(R_SLOT_IN - 0.005, w0, y0), at(R_SLOT_OUT + 0.005, w0, y0), at(R_SLOT_OUT + 0.005, w1, y1),
                      at(R_SLOT_IN - 0.005, w1, y1)]
            # normal hacia fuera del álabe
            mid = at(R_SLOT, 0.0, 0.12)
            corners = _face(out, points, [(k0,) * 3, (k0,) * 3, (k1,) * 3, (k1,) * 3], m.r)
            n = corners[0][1]
            if g._dot(n, g._sub(points[0], mid)) < 0:
                corners = [(p, g._scale(n, -1.0), uv, col) for p, _, uv, col in corners]
            _quad(out, *corners)
    return out


# Faldón: rejilla ya calculada en unidades de la boca (del borde del collar a la piel), con normales suaves
def _skirt(out, style, m, rows):
    count = len(rows)
    normal = [[None] * SEGMENTS for _ in range(count)]
    for j in range(count):
        for i in range(SEGMENTS):
            du = g._sub(rows[j][(i + 1) % SEGMENTS], rows[j][i - 1])
            dv = g._sub(rows[min(count - 1, j + 1)][i], rows[max(0, j - 1)][i])
            n = g._cross(dv, du)
            radial = (math.cos(ANGLES[i]), -0.4, math.sin(ANGLES[i]))
            if g._length(n) < 1e-9:
                n = radial
            if g._dot(n, radial) < 0:
                n = g._scale(n, -1.0)
            normal[j][i] = g._normalize(n)
    around = _around(R_COLLAR * m.r, style.housing_repeat)
    along = [[0.0] * SEGMENTS for _ in range(count)]
    for j in range(1, count):
        for i in range(SEGMENTS):
            along[j][i] = along[j - 1][i] + g._length(g._sub(rows[j][i], rows[j - 1][i])) * m.r

    def corner(i, j):
        q = i % SEGMENTS
        a = ANGLES[q]
        turn = a / (2 * math.pi) + (1.0 if i == SEGMENTS else 0.0)
        # el hollín se va perdiendo hacia la piel, para que el carenado case con la panza
        k = _soot(style, a, 1.0 - _smooth(0.0, 1.0, j / max(1, count - 2)))
        return (rows[j][q], normal[j][q], (turn * around, along[j][q]), (k, k * 0.985, k * 0.96))

    for j in range(count - 1):
        for i in range(SEGMENTS):
            _quad(out, corner(i, j), corner(i + 1, j), corner(i + 1, j + 1), corner(i, j + 1))


def _bell_soup(style, m):
    out = ColorSoup()

    def tint(j, a):
        k = 0.20 if j == 0 else 1.0
        # el azulado no es igual en todo el borde
        wave = 0.85 + 0.15 * math.sin(a * 3.0 + 0.7)
        return _shade(_mix((1.0, 1.0, 1.0), HEAT[j], wave) if j < len(BELL) - 3 else HEAT[j], k)

    _lathe(out, BELL, m.r, style.bell_repeat, tint)
    _ribs(out, m)
    _bolts(out, style, m)
    return out


# Nervios de refuerzo por dentro de la campana, pegados a su contorno
def _ribs(out, m):
    line = BELL[10:15]
    heights = (0.004, 0.036, 0.042, 0.036, 0.004)
    half = 0.016
    normals = _profile_normals(BELL)
    for i in range(RIBS):
        a = (i + 0.5) / RIBS * 2 * math.pi
        c, s = math.cos(a), math.sin(a)

        def at(rad, y, w):
            return (rad * c - w * s, y, rad * s + w * c)

        base, crown = [], []
        for q, (rad, y) in enumerate(line):
            n = normals[10 + q][0]
            base.append((rad - n[0] * 0.01, y - n[1] * 0.01))
            crown.append((rad + n[0] * heights[q], y + n[1] * heights[q]))
        for q in range(len(line) - 1):
            t0, t1 = HEAT[10 + q], HEAT[11 + q]
            strips = ((base, -half, crown, -half * 0.6), (crown, -half * 0.6, crown, half * 0.6),
                      (crown, half * 0.6, base, half))
            for side, (p, wp, u, wu) in zip((-1, 0, 1), strips):
                points = [at(*p[q], wp), at(*p[q + 1], wp), at(*u[q + 1], wu), at(*u[q], wu)]
                corners = _face(out, points, [t0, t1, t1, t0], m.r)
                n = corners[0][1]
                want = (-s * side, 0.0, c * side) if side else (-c, -0.5, -s)
                if g._dot(n, want) < 0:
                    corners = [(pt, g._scale(n, -1.0), uv, col) for pt, _, uv, col in corners]
                _quad(out, *corners)


# Tornillos hexagonales del collar, con arista biselada
def _bolts(out, style, m):
    (r0, y0), (r1, y1) = COLLAR[5], COLLAR[6]
    seat = y0 + (y1 - y0) * (R_BOLTS - r0) / (r1 - r0)
    rad, h = style.bolt_radius, style.bolt_out
    rings = [(rad, seat + 0.012), (rad, seat - h * 0.6), (rad * 0.84, seat - h)]
    for i in range(BOLTS):
        a = (i + 0.5) / BOLTS * 2 * math.pi
        cx, cz = R_BOLTS * math.cos(a), R_BOLTS * math.sin(a)
        k = _soot(style, a, 0.7)
        turn = a + i * 0.5   # cada uno con su giro

        def at(q, ring):
            t = turn + q / 6 * 2 * math.pi
            return (cx + ring[0] * math.cos(t), ring[1], cz + ring[0] * math.sin(t))

        for low, high, shade in ((0, 1, 0.7), (1, 2, 1.0)):
            for q in range(6):
                points = [at(q, rings[low]), at(q + 1, rings[low]), at(q + 1, rings[high]), at(q, rings[high])]
                corners = _face(out, points, [(k * shade,) * 3] * 2 + [(k,) * 3] * 2, m.r)
                n = corners[0][1]
                if g._dot(n, g._sub(points[0], (cx, seat, cz))) < 0:
                    corners = [(p, g._scale(n, -1.0), uv, col) for p, _, uv, col in corners]
                _quad(out, *corners)
        top = [at(q, rings[2]) for q in range(6)]
        down = (0.0, -1.0, 0.0)
        for q in range(1, 5):
            _tri(out, [(p, down, (p[0] * m.r, p[2] * m.r), (k,) * 3) for p in (top[0], top[q], top[q + 1])])


def _inner_soup(m):
    out = ColorSoup()
    _lathe(out, [(R_SLOT_OUT, Y_SLOT), (R_SLOT_IN, Y_SLOT)], m.r, 1.0, lambda j, a: (1.0, 1.0, 1.0))
    out.colors = []   # material liso: sin color por vértice
    return out


def _glow_soup():
    # tapa de la garganta, justo donde la campana tiene ese radio
    (r0, y0), (r1, y1) = BELL[-2], BELL[-1]
    rad = r0 + (r1 - r0) * (Y_GLOW - y0) / (y1 - y0)
    ring = [(rad * math.cos(a), Y_GLOW, rad * math.sin(a)) for a in ANGLES]
    out = ColorSoup()
    for i in range(1, SEGMENTS - 1):
        _tri(out, [(p, DIRECTION, (p[0] / rad * 0.5 + 0.5, p[2] / rad * 0.5 + 0.5), (1.0,) * 3)
                   for p in (ring[0], ring[i], ring[i + 1])])
    out.colors = []   # material de luz liso: sin color por vértice
    return out


# ---------- La piel del casco ----------

# Triángulos de unas piezas en coordenadas del casco: matriz (n, 3, 3)
def _world(pieces):
    tris = [np.zeros((0, 3, 3))]
    for p in pieces:
        if p.soup.positions:
            m = np.asarray(p.matrix)
            tris.append((np.array(p.soup.positions) @ m[:3, :3].T + m[:3, 3]).reshape(-1, 3, 3))
    return np.concatenate(tris)


# Alturas de las superficies que corta la vertical de (x, z), de abajo arriba
def _heights(tris, x, z):
    a, b, c = tris[:, 0], tris[:, 1], tris[:, 2]
    d = (b[:, 0] - a[:, 0]) * (c[:, 2] - a[:, 2]) - (b[:, 2] - a[:, 2]) * (c[:, 0] - a[:, 0])
    ok = np.abs(d) > 1e-14
    a, b, c, d = a[ok], b[ok], c[ok], d[ok]
    u = ((x - a[:, 0]) * (c[:, 2] - a[:, 2]) - (z - a[:, 2]) * (c[:, 0] - a[:, 0])) / d
    v = ((b[:, 0] - a[:, 0]) * (z - a[:, 2]) - (b[:, 2] - a[:, 2]) * (x - a[:, 0])) / d
    hit = (u >= -1e-7) & (v >= -1e-7) & (u + v <= 1 + 1e-7)
    return np.sort((a[:, 1] + u * (b[:, 1] - a[:, 1]) + v * (c[:, 1] - a[:, 1]))[hit])


# Los triángulos cerca de una boca (en planta), para no recorrer el casco entero
def _near(tris, m, radius):
    lo, hi = tris.min(axis=1), tris.max(axis=1)
    keep = ((lo[:, 0] < m.x + radius) & (hi[:, 0] > m.x - radius) & (lo[:, 2] < m.z + radius) & (hi[:, 2] > m.z - radius))
    return tris[keep]


# Rejilla del faldón en unidades de la boca. De cada punto del borde del collar sale una curva que sube hasta dar con la
# piel: empieza vertical y se tiende hacia la popa (carenado), más cuanto más tiene que subir. Así el lado alto se funde
# con la panza en vez de quedar un tubo cortado, y donde el collar toca la piel no sobresale nada.
ROWS = (0.0, 0.3, 0.6, 0.84, 1.05)   # la última pasa un poco de la piel: la junta sale limpia
FAIRING, FAIRING_FRONT = 2.4, 0.35   # metros hacia la popa y hacia el morro por metro de alto


def _skirt_rows(m, skin, all_tris):
    skin = _near(skin, m, 8 * m.r)
    around = _near(all_tris, m, 8 * m.r)
    rim = R_COLLAR * m.r

    def height(x, z):
        hits = _heights(skin, m.x + x, m.z + z)
        return None if not len(hits) else float(hits[0]) - m.y

    edge = [(rim * math.cos(a), rim * math.sin(a)) for a in ANGLES]
    lift = [height(x, z) for x, z in edge]
    if any(h is None for h in lift):
        raise RuntimeError(f"Lift_{m.tag}: el collar se sale de la piel del casco")
    if min(lift) < -0.003:
        raise RuntimeError(f"Lift_{m.tag}: la piel baja del asiento {-min(lift):.4f} m")
    if max(lift) > m.skirt + EMBED:
        raise RuntimeError(f"Lift_{m.tag}: el faldón tiene que subir {max(lift):.4f} m, más de lo previsto")
    lift = [max(1e-4, h) for h in lift]

    def curve(i, u, aft):
        # u: metros subidos. Devuelve (x, y, z) respecto al centro de la boca
        s = math.sin(ANGLES[i])
        sweep = aft * _smooth(-0.55, 0.65, s) - FAIRING_FRONT * _smooth(0.2, 0.95, -s)
        return (edge[i][0], u, edge[i][1] + sweep * u * (0.30 + 0.70 * u / lift[i]))

    def landing(i, aft):
        # lo que hay que subir hasta la piel, o None si la curva se sale del casco
        step = lift[i] / 40
        low, high = 0.0, step
        while True:
            x, y, z = curve(i, high, aft)
            h = height(x, z)
            if h is None or high > 3 * lift[i] + 0.01:
                return None
            if y >= h:
                break
            low, high = high, high + step
        for _ in range(24):
            middle = (low + high) / 2
            x, y, z = curve(i, middle, aft)
            low, high = (low, middle) if y >= height(x, z) else (middle, high)
        return high

    # si el casco se acaba, la carena se acorta entera, para no perder la forma
    aft = FAIRING
    while True:
        land = [landing(i, aft) for i in range(SEGMENTS)]
        if all(u is not None for u in land):
            ends = [curve(i, u, aft) for i, u in enumerate(land)]
            if all(height(x, z + 0.04) is not None for x, _, z in ends):
                break
        aft -= 0.1
        if aft < 0:
            raise RuntimeError(f"Lift_{m.tag}: el faldón no llega a la piel del casco")
    rows = [[tuple(c / m.r for c in curve(i, u * t, aft)) for i, u in enumerate(land)] for t in ROWS]
    # lo que se mete en la piel, sin asomar por la cara de arriba
    last = []
    for x, y, z in [tuple(c * m.r for c in p) for p in rows[-1]]:
        above = [h - m.y - y for h in _heights(around, m.x + x, m.z + z) if h - m.y - y > 0.003]
        last.append((x / m.r, (y + min([EMBED] + [h - 0.005 for h in above])) / m.r, z / m.r))
    rows.append(last)
    return rows, _hull2d([(m.x + x, m.z + z) for x, _, z in ends], 0.985, (m.x, m.z)), max(lift), aft


# Envolvente convexa de unos puntos (x, z), encogida un poco hacia su centro, en el sentido de _circle
def _hull2d(points, scale, centre):
    pts = sorted({(centre[0] + (x - centre[0]) * scale, centre[1] + (z - centre[1]) * scale) for x, z in points})

    def half(seq):
        out = []
        for p in seq:
            while len(out) > 1 and ((out[-1][0] - out[-2][0]) * (p[1] - out[-2][1])
                                    - (out[-1][1] - out[-2][1]) * (p[0] - out[-2][0])) <= 1e-9:
                out.pop()
            out.append(p)
        return out[:-1]

    return half(pts) + half(reversed(pts))


def _circle(m, radius, count):
    # polígono inscrito en el círculo de ese radio, en sentido x → z
    return [(m.x + radius * m.r * math.cos(i / count * 2 * math.pi), m.z + radius * m.r * math.sin(i / count * 2 * math.pi))
            for i in range(count)]


# Parte de un triángulo (coordenadas del casco) dentro del prisma vertical de un polígono convexo: baricéntricas
def _inside(tri, polygon):
    ring = [((1.0, 0.0, 0.0), tri[0]), ((0.0, 1.0, 0.0), tri[1]), ((0.0, 0.0, 1.0), tri[2])]
    for (x0, z0), (x1, z1) in zip(polygon, polygon[1:] + polygon[:1]):
        def side(p):
            return (x1 - x0) * (p[2] - z0) - (z1 - z0) * (p[0] - x0)
        out = []
        for i, (b, p) in enumerate(ring):
            b2, p2 = ring[(i + 1) % len(ring)]
            s, s2 = side(p), side(p2)
            if s >= 0:
                out.append((b, p))
            if (s >= 0) != (s2 >= 0):
                t = s / (s - s2)
                out.append((_mix(b, b2, t), _mix(p, p2, t)))
        ring = out
        if len(ring) < 3:
            return []
    return ring


# Quita de una pieza lo que cae dentro del prisma de un polígono convexo y por debajo de top. Los triángulos que no lo
# tocan quedan igual; los que lo cruzan se vuelven a triangular en su plano, con normales y UV interpoladas.
def _cut(piece, polygon, top):
    soup, matrix = piece.soup, piece.matrix
    xs, zs = [p[0] for p in polygon], [p[1] for p in polygon]
    box = (min(xs), max(xs), min(zs), max(zs))
    out = g.Soup([], [], [])
    changed = False
    for i in range(0, len(soup.positions), 3):
        index = (i, i + 1, i + 2)
        tri = [g.transform_point(matrix, soup.positions[j]) for j in index]
        ring = []
        if (min(p[0] for p in tri) < box[1] and max(p[0] for p in tri) > box[0]
                and min(p[2] for p in tri) < box[3] and max(p[2] for p in tri) > box[2]
                and sum(p[1] for p in tri) / 3 < top):
            ring = _inside(tri, polygon)
        pieces = [((1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.0, 1.0))]
        if ring:
            rest = _outside(tri, [b for b, _ in ring])
            if rest is not None:
                pieces, changed = rest, True
        for corners in pieces:
            for b in corners:
                if 1.0 in b:
                    j = index[b.index(1.0)]
                    out.positions.append(soup.positions[j])
                    out.normals.append(soup.normals[j])
                    out.uvs.append(soup.uvs[j])
                    continue
                for target, source in ((out.positions, soup.positions), (out.normals, soup.normals), (out.uvs, soup.uvs)):
                    values = [source[j] for j in index]
                    v = tuple(sum(w * val[c] for w, val in zip(b, values)) for c in range(len(values[0])))
                    target.append(g._normalize(v) if target is out.normals else v)
    if changed:
        piece.soup = out
    return changed


# Triángulos (baricéntricas) de lo que queda de un triángulo al quitarle un polígono convexo interior. None: no lo toca
def _outside(tri, ring):
    e1 = g._sub(tri[1], tri[0])
    normal = g._cross(e1, g._sub(tri[2], tri[0]))
    if g._length(normal) < 1e-14:
        return None
    ux = g._normalize(e1)
    uy = g._normalize(g._cross(normal, ux))

    def flat(b):
        p = tuple(sum(w * v[c] for w, v in zip(b, tri)) - tri[0][c] for c in range(3))
        return (g._dot(p, ux), g._dot(p, uy))

    bary = [(1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.0, 1.0)]
    order = []
    for b in ring:
        b = tuple(0.0 if abs(w) < 1e-9 else w for w in b)   # justo en el lado del triángulo
        same = next((i for i, o in enumerate(bary) if max(abs(x - y) for x, y in zip(o, b)) < 1e-7), None)
        if same is None:
            same = len(bary)
            bary.append(b)
        if same not in order:
            order.append(same)
    pts = [flat(b) for b in bary]
    area = sum(pts[a][0] * pts[b][1] - pts[b][0] * pts[a][1] for a, b in zip(order, order[1:] + order[:1])) / 2
    whole = g._length(normal) / 2
    if len(order) < 3 or abs(area) < 1e-10:
        return None
    if abs(area) > whole * (1 - 1e-7):
        return []
    edges = [(a, b) for a, b in zip(order, order[1:] + order[:1])]
    # los lados del triángulo, partidos por los puntos del polígono que caen en ellos
    for a, b in ((0, 1), (1, 2), (2, 0)):
        third = 3 - a - b
        chain = sorted((i for i in range(3, len(bary)) if bary[i][third] == 0.0), key=lambda i: bary[i][b])
        chain = [a] + chain + [b]
        edges += list(zip(chain, chain[1:]))
    verts, _, faces, origin, _, _ = delaunay_2d_cdt(pts, edges, [], 0, 1e-9)
    if any(not o for o in origin):
        raise RuntimeError("El hueco de la piel no se ha podido triangular")
    centre = [pts[i] for i in order]
    if area < 0:
        centre.reverse()
    out = []
    for face in faces:
        mx = sum(verts[i][0] for i in face) / 3
        my = sum(verts[i][1] for i in face) / 3
        if all((b[0] - a[0]) * (my - a[1]) - (b[1] - a[1]) * (mx - a[0]) >= 0
               for a, b in zip(centre, centre[1:] + centre[:1])):
            continue
        corners = [bary[min(origin[i])] for i in face]
        # mismo sentido que el triángulo de partida
        p = [flat(b) for b in corners]
        twice = (p[1][0] - p[0][0]) * (p[2][1] - p[0][1]) - (p[1][1] - p[0][1]) * (p[2][0] - p[0][0])
        if abs(twice) < whole * 1e-7:   # lascas sin área pegadas a un lado
            continue
        if twice < 0:
            corners.reverse()
        out.append(tuple(corners))
    return out


# Nada del casco puede quedar dentro de la boca, del labio a la garganta
def _check_clear(pieces, m):
    polygon = _circle(m, R_SLOT_OUT, 32)
    low, high = m.y + Y_LIP * m.r, m.y + Y_THROAT * m.r
    clearance = float("inf")
    throat = _circle(m, BELL[-2][0], 16)
    for piece in pieces:
        for tri in _near(_world([piece]), m, 2 * m.r):
            ring = _inside([tuple(p) for p in tri], polygon)
            if not ring:
                continue
            ys = [p[1] for _, p in ring]
            if min(ys) < high and max(ys) > low:
                raise RuntimeError(f"Lift_{m.tag}: {piece.name or piece.zone} queda dentro de la boca "
                                   f"(y {min(ys):.4f} a {max(ys):.4f})")
            above = [p[1] for _, p in _inside([tuple(p) for p in tri], throat)]
            if above and min(above) >= high:
                clearance = min(clearance, min(above) - high)
    return clearance


# ---------- Entrada ----------

# Añade las bocas al casco ya construido (después de build_hull): abre la piel y crea sus piezas en la zona "Lift".
# skins: piezas a las que se les abre hueco bajo el collar (la piel y lo que la cruce). overlays: piezas pegadas por
# encima de la piel (libreas), que se cortan donde empieza el faldón. emissive: las luces vivas del casco.
def build(builder, style, mouths, skins, overlays, emissive):
    if not MIN_MOUTHS <= len(mouths) <= MAX_MOUTHS:
        raise RuntimeError(f"Un casco lleva de {MIN_MOUTHS} a {MAX_MOUTHS} bocas, no {len(mouths)}")
    hull = list(builder.pieces)
    named = [p for p in hull if p.name in skins]
    missing = [n for n in list(skins) + list(overlays) if not any(p.name == n for p in hull)]
    if missing:
        raise RuntimeError("Piezas de la piel que no están en el casco: " + ", ".join(missing))
    all_tris = _world(hull)
    skin = _world(named)
    housing = _tinted(style.housing, "M_LiftHousing")
    bell = _tinted(style.bell, "M_LiftBell")
    inner = io.material("M_LiftInner", base=io.hex_color(0x070708), metallic=0.1, roughness=0.9)
    report = []
    shared = {part: ColorSoup() for part in SHARED}
    for m in mouths:
        rows, footprint, tall, aft = _skirt_rows(m, skin, all_tris)
        top = m.y + max(m.skirt + 0.03, 0.45 * m.r)
        for p in named:
            _cut(p, _circle(m, R_HOLE, 16), top)
        for p in hull:
            if p.name in overlays:
                _cut(p, footprint, top)
        clearance = _check_clear(hull, m)
        glow = m.name("Glow")
        emissive[glow] = (style.glow, GLOW_K)
        glow_material = io.material(f"M_Emissive_{glow}", base=(0, 0, 0, 1), roughness=0.4,
                                    emission=io.hex_color(style.glow), emission_strength=GLOW_K)
        matrix = g.translation((m.x, m.y, m.z))
        count = 0
        for part, soup, material in (("Housing", _housing_soup(style, m, rows), housing),
                                     ("Bell", _bell_soup(style, m), bell),
                                     ("Inner", _inner_soup(m), inner),
                                     ("Glow", _glow_soup(), glow_material)):
            # la repetición de la textura del casco, ya en las UV: mesh_object no conoce estos materiales
            repeat = {"Housing": style.housing_repeat, "Bell": style.bell_repeat}.get(part, 1.0)
            soup.positions = [g._scale(p, m.r) for p in soup.positions]
            soup.uvs = [(u * repeat, v * repeat) for u, v in soup.uvs]
            if part == "Glow":
                builder.add(soup, material, matrix, m.name(part), True, "Lift")
            else:
                joined = shared[part]
                joined.positions += [(x + m.x, y + m.y, z + m.z) for x, y, z in soup.positions]
                joined.normals += soup.normals
                joined.uvs += soup.uvs
                joined.colors += getattr(soup, "colors", [])
            count += soup.triangles
        if count > TRIANGLE_LIMIT:
            raise RuntimeError(f"Lift_{m.tag}: {count} triángulos, más de {TRIANGLE_LIMIT}")
        report.append((m.tag, count, clearance, tall, aft))
    # Sin sombra propia: van dentro de la silueta del casco
    for part, material in (("Housing", housing), ("Bell", bell), ("Inner", inner)):
        builder.add(shared[part], material, None, f"Lift_{part}", True, "Lift")
    for tag, count, clearance, tall, aft in report:
        print(f"[Hull] Lift_{tag}: {count} triángulos · hueco sobre la garganta {clearance * 100:.1f} cm"
              f" · faldón {tall * 100:.1f} cm, carenado {aft:.1f}")


# ---------- Capturas (spec 2.4) ----------

# Panza entera, una boca delantera y una trasera de cerca y a ras de pista (la nave flota a 2 m), con luz por debajo
def render_previews(scene, collection, root, mouths, prefix, folder, span):
    lights = []
    for source, strength, color in (((-3.0, -6.0, -4.0), 2.2, 0xFFF4E6), ((5.0, -3.0, 3.0), 1.3, 0xBFD4FF),
                                    ((0.0, -8.0, 1.0), 0.8, 0xFFFFFF)):
        light = io.preview_light_sun(collection, root, source, (0, 0, 0), strength)
        light.data.color = io.hex_color(color)[:3]
        lights.append(light)
    front = min((m for m in mouths if m.x < 0), key=lambda m: m.z)
    rear = max((m for m in mouths if m.x < 0), key=lambda m: m.z)
    # span: z del morro y de la cola
    middle, length = (span[0] + span[1]) / 2, span[1] - span[0]
    shots = [("belly", (0.0, -length * 1.32, middle + 0.001), (0.0, 0.0, middle), 45),
             ("track", (-0.42 * length, -1.75, span[0] - 0.12 * length), (0.0, -0.15, middle - 0.08 * length), 50)]
    for name, m in (("front", front), ("rear", rear)):
        eye = (m.x - 3.0 * m.r, m.y - 6.2 * m.r, m.z - 3.4 * m.r)
        shots.append((name, eye, (m.x, m.y, m.z + 0.2 * m.r), 38))
    for name, eye, target, fov in shots:
        io.render_preview(scene, collection, root, os.path.join(folder, f"{prefix}_lift_{name}.png"), eye, target, fov,
                          1600, 1000)
    for light in lights:
        light.hide_render = True
