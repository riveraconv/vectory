# Túnel B · Wipeout blanco (spec docs/circuito-tunel-wipeout.md, 2 y 3; ficha designs/pieza-tunel-wipeout.html).
#
# Uso: art/blender/kit/run_kit.ps1 tunnel_wipeout
#
# Sección entera (decisión del usuario): el .glb lleva las dos mitades del perfil, de (22; 0) a (−22; 0), y se coloca una
# sola vez (lado derecho, sin reflejar). Perfil de la mitad derecha (x, y):
# (22; 0) → (22; 4,5) → (18,5; 12,5) → (8; 14,8) → (0; 14,8); la izquierda es su espejo. a = metros por el perfil desde
# el suelo derecho (0) hasta el izquierdo (63,962). Desplazamientos ("off") hacia dentro, por la normal de la cara; en las
# aristas, por la bisectriz con largo de inglete (así cada cara queda a la distancia pedida).
#
# Objetos: TunnelWipeoutModule (tramos, 24 m: forro, repisa, paneles, placa de sector, canales y líneas en las 7 aristas,
# marco en z 0–0,6, piel exterior y 6 puntos L_TunnelLight_*), TunnelWipeoutCapIn y TunnelWipeoutCapOut (bocas de 3,5 m)
# y TunnelWipeoutBeacon (puntual, anclaje Borde). Genera además la trim sheet de paneles en
# assets/track_kit/textures/tunnel_panel_trim_{color,normal,rough}.png (3.4).
import json
import math
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import numpy as np  # noqa: E402

import kit_lib as kit  # noqa: E402
from lib.textures import Rng, write_png  # noqa: E402

import bpy  # noqa: E402

# ---------- Perfil (2.2) ----------

HALF = [(22.0, 0.0), (22.0, 4.5), (18.5, 12.5), (8.0, 14.8), (0.0, 14.8)]
PTS = HALF + [(-x, y) for x, y in reversed(HALF[:-1])]
NSEG = len(PTS) - 1
ARC = [0.0]
for _i in range(NSEG):
    ARC.append(ARC[-1] + math.dist(PTS[_i], PTS[_i + 1]))
PER = ARC[-1]
APEX = 14.8
EDGES = ARC[1:-1]                     # las 7 aristas (la del centro, ARC[4])
CENTER = 4


def _seg_dir(s):
    (ax, ay), (bx, by) = PTS[s], PTS[s + 1]
    length = math.hypot(bx - ax, by - ay)
    return ((bx - ax) / length, (by - ay) / length)


DIRS = [_seg_dir(s) for s in range(NSEG)]
NORMS = [(-dy, dx) for dx, dy in DIRS]          # hacia dentro: a la izquierda del avance


def miter(k):
    (ax, ay), (bx, by) = NORMS[k - 1], NORMS[k]
    mx, my = ax + bx, ay + by
    d = mx * ax + my * ay
    return (mx / d, my / d)


def mean_normal(k):
    (ax, ay), (bx, by) = NORMS[k - 1], NORMS[k]
    length = math.hypot(ax + bx, ay + by)
    return ((ax + bx) / length, (ay + by) / length)


def seg_of(a):
    for s in range(NSEG):
        if a <= ARC[s + 1] + 1e-9:
            return s
    return NSEG - 1


# Punto del perfil en a, desplazado off hacia dentro, en z. side = −1 / +1 elige la cara en una arista (0: inglete)
def P(a, off, z, side=0):
    for k in range(1, NSEG):
        if abs(a - ARC[k]) < 1e-9:
            if side == 0:
                m = miter(k)
            else:
                m = NORMS[k - 1] if side < 0 else NORMS[k]
            return (PTS[k][0] + m[0] * off, PTS[k][1] + m[1] * off, z)
    s = seg_of(a)
    t = a - ARC[s]
    (px, py), (dx, dy), (nx, ny) = PTS[s], DIRS[s], NORMS[s]
    return (px + dx * t + nx * off, py + dy * t + ny * off, z)


# a de un punto (proyección sobre el tramo más cercano del perfil)
def arc_at(x, y):
    best = None
    for s in range(NSEG):
        (ax, ay), (dx, dy) = PTS[s], DIRS[s]
        length = ARC[s + 1] - ARC[s]
        t = min(max((x - ax) * dx + (y - ay) * dy, 0.0), length)
        d = math.hypot(ax + dx * t - x, ay + dy * t - y)
        if best is None or d < best[0] - 1e-9:
            best = (d, ARC[s] + t)
    return best[1]


def columns(s, step=0.35):
    n = max(1, math.ceil((ARC[s + 1] - ARC[s]) / step - 1e-9))
    return [ARC[s] + (ARC[s + 1] - ARC[s]) * k / n for k in range(n + 1)]


def is_wall(s):
    return s in (0, NSEG - 1)


# ---------- Medidas (m) ----------

INFO = {
    "id": "tunnel_wipeout",
    "anchor": "axis",
    "module_length": 24.0,
    "reference_half_width": kit.TRACK_HALF_WIDTH,
    "margin": 2.0,
    "surface_anchors": {"M_TunnelBeacon": "edge"},
}
M = INFO["module_length"]
ROWS = 9
ZS = [M * k / ROWS for k in range(ROWS + 1)]
CAP = 3.5

PANEL_W = 3.0
TRIM = 0.22            # libre a cada lado de las aristas (canal)
GAP = 0.045 / 2        # junta de 4,5 cm
FACE = 0.06            # cara a 6 cm del forro
CHAMF = 0.025          # bisel de 2,5 cm (hasta 3,5 cm del forro)
GUARD = 0.001          # arista guarda: la máscara del bisel no se corre por la cara
HATCH_P = 0.08         # tapas de registro
SEED = 23
SECTOR_ROW = 4         # fila 5 (z de 10,667 a 13,333)
SECTOR_SEG = 1         # cara inclinada derecha, primer panel (el de abajo): por encima de la barrera (decisión del usuario)
DIRT_H = 0.6           # suciedad de la pared (G): de 1 en el suelo a 0 a 0,6 m

CH_W, CH_H = 0.44, 0.07          # canal
LINE_W, LINE_WC, LINE_H = 0.16, 0.08, 0.09
FRAME_Z, FRAME_H = 0.6, 0.16     # marco
FRAME_LINE = (0.24, 0.36, 0.17, 1.5)
SKIN = 0.6
LEDGE = 21.05

LIGHT_Z = (4.0, 12.0, 20.0)
LIGHT_IN = 0.4
LIGHT_ENERGY, LIGHT_RANGE = 6.0, 30.0

COLLAR = 1.4
EDGE_BAND = (0.06 * COLLAR, 0.13 * COLLAR, 0.03)    # de 8,4 a 18,2 cm, 3 cm por delante
SIGN_BOX = (-8.6, 8.6, 16.3, 19.6, 0.25, 1.1)
SIGN_FACE = (-8.4, 8.4, 16.4, 19.5, 0.24)
CAP_BEVEL = 0.01

BEACON = (0.62, 0.98, 2.97, 3.14, -0.6, 0.6)

LIMITS = {"TunnelWipeoutModule": 40000, "TunnelWipeoutCapIn": 6000, "TunnelWipeoutCapOut": 6000,
          "TunnelWipeoutBeacon": 200}

MODULE_MATS = ["M_TunnelPanel", "M_TunnelPanelSector", "M_TunnelGap", "M_TunnelChannel", "M_TunnelLine",
               "M_TunnelLineCenter", "M_TunnelOuter"]
CONTRACT = {
    "piece": "TunnelWipeout",
    "objects": {
        "TunnelWipeoutModule": {"role": "module", "kind": "spans", "material_prefixes": ["M_Tunnel"],
                                "materials": MODULE_MATS,
                                "seam_free": ["M_TunnelChannel", "M_TunnelPanelSector"]},
        "TunnelWipeoutCapIn": {"role": "capIn", "kind": "spans", "length": CAP, "material_prefixes": ["M_Tunnel"],
                               "materials": ["M_TunnelMouth", "M_TunnelMouthEdge", "M_TunnelSign"]},
        "TunnelWipeoutCapOut": {"role": "capOut", "kind": "spans", "length": CAP, "material_prefixes": ["M_Tunnel"],
                                "materials": ["M_TunnelMouth", "M_TunnelMouthEdge"]},
        "TunnelWipeoutBeacon": {"role": "point", "kind": "point", "own_name": True,
                                "material_prefixes": ["M_Tunnel"], "materials": ["M_TunnelBeacon"]},
    },
    "lights": {f"L_TunnelLight_{s}{k}": "TunnelWipeoutModule" for s in "RL" for k in range(3)},
    "fx": {},
    # TunnelLight lo pide la spec (3.5, paso 8) y aún no está en Palette.cs: lo añade la etapa 3, avisando antes
    "pending_colors": ["TunnelLight"],
}

INFO["manifest_extra"] = {
    "section": {
        # El .glb ya trae la sección entera (las dos mitades): se coloca una sola vez, como lado derecho, sin reflejar
        "whole": True,
        "profileRightHalf": [list(p) for p in HALF],
        "perimeter": round(PER, 3),
        "edges": [round(a, 3) for a in EDGES],
        "apex": APEX,
        "innerWidth": 44.0,
    },
}

# ---------- Máscaras (R desgaste, G suciedad, B luz, A tono del panel) ----------


def wall_dirt(p):
    return kit.clamp01(1.0 - p[1] / DIRT_H) if abs(p[0]) > 21.99 or (abs(p[0]) > LEDGE - 1e-6 and p[1] < 1e-6) \
        else 0.0


def plain_mask(p):
    return (0.0, wall_dirt(p), 0.0, 1.0)


def light_mask(p):
    return (0.0, 0.0, 1.0, 1.0)


def metric_uv(p):
    return (arc_at(p[0], p[1]), p[2])


# ---------- Trim sheet (3.4) ----------

TEX = os.path.join(kit.ASSETS, "textures")
TN = 1024
TC = TN // 2


def _vnoise(cell, seed):
    gw = max(1, int(round(TN / cell)))
    rng = Rng(seed)
    g = np.array([rng.next() for _ in range(gw * gw)], dtype=np.float64).reshape(gw, gw)
    f = np.arange(TN, dtype=np.float64) * gw / TN
    i0 = np.floor(f).astype(np.int64)
    t = f - i0
    s = t * t * (3 - 2 * t)
    i1 = (i0 + 1) % gw
    i0 = i0 % gw
    sy, sx = s[:, None], s[None, :]
    a = g[i0[:, None], i0[None, :]]
    b = g[i0[:, None], i1[None, :]]
    c = g[i1[:, None], i0[None, :]]
    d = g[i1[:, None], i1[None, :]]
    return (a + (b - a) * sx) + ((c + (d - c) * sx) - (a + (b - a) * sx)) * sy


def _fbm(cell, octaves, seed):
    out = np.zeros((TN, TN))
    amp, total = 1.0, 0.0
    for k in range(octaves):
        out += _vnoise(max(2.0, cell / 2 ** k), seed + k * 101) * amp
        total += amp
        amp *= 0.5
    return out / total


# Polígonos convexos del texto «T1 ›››» en (a lo largo de la lectura, arriba de la letra), en píxeles desde el centro de
# la celda 3. Como la maqueta (atlasTex): el texto va girado 90°, se lee hacia abajo en la imagen con la parte de arriba
# de las letras hacia la derecha (en la pared derecha: letras de pie, a lo largo de z)
def _glyphs():
    polys = []

    def rect(a0, a1, u0, u1):
        polys.append([(a0, u0), (a1, u0), (a1, u1), (a0, u1)])

    rect(-105, 15, 96, 126)           # T: barra
    rect(-62, -28, -6, 96)            # T: palo
    rect(60, 96, -6, 126)             # 1: palo
    polys.append([(60, 126), (60, 92), (28, 72), (28, 104)])   # 1: bandera
    w = 24.0
    for a0 in (-90.0, -30.0, 30.0):   # ›››: chevrons que apuntan en el sentido de la lectura
        polys.append([(a0, -64), (a0 + w, -64), (a0 + w + 40, -100), (a0 + 40, -100)])
        polys.append([(a0 + 40, -100), (a0 + w + 40, -100), (a0 + w, -136), (a0, -136)])
    return polys


def _text_alpha():
    ss = 4
    k = (np.arange(TC * ss, dtype=np.float64) + 0.5) / ss - TC / 2     # coordenadas de submuestra desde el centro
    py, px = np.meshgrid(k, k, indexing="ij")
    along, up = py, px                # imagen: fila hacia abajo = a lo largo; columna hacia la derecha = arriba
    inside = np.zeros_like(along, dtype=bool)
    for poly in _glyphs():
        n = len(poly)
        area = sum(poly[i][0] * poly[(i + 1) % n][1] - poly[(i + 1) % n][0] * poly[i][1] for i in range(n))
        sgn = 1.0 if area > 0 else -1.0
        hit = np.ones_like(inside)
        for i in range(n):
            (x0, y0), (x1, y1) = poly[i], poly[(i + 1) % n]
            hit &= sgn * ((x1 - x0) * (up - y0) - (y1 - y0) * (along - x0)) >= 0.0
        inside |= hit
    return inside.reshape(TC, ss, TC, ss).mean(axis=(1, 3))


def make_trim():
    g1 = _fbm(8, 3, 301)
    big = _fbm(128, 3, 302)
    dr = _fbm(40, 4, 303)
    py, px = np.mgrid[0:TN, 0:TN]
    right = px >= TC
    top = py < TC
    cell = np.where(top, np.where(right, 3, 2), np.where(right, 1, 0))
    lu = (px % TC) / TC
    lv = 1.0 - (py % TC) / TC
    e = np.minimum(np.minimum(lu, 1 - lu), np.minimum(lv, 1 - lv))
    ht = (g1 - 0.5) * 0.25
    # 1: rejilla (no se usa en B)
    c1 = cell == 1
    f = (lu * 13) % 1
    slots = (lu > 0.16) & (lu < 0.84) & (lv > 0.1) & (lv < 0.9)
    ht += np.where(c1 & slots, np.where(f < 0.5, -1.0, np.where(f < 0.6, -0.4, 0.0)), 0.0)
    ht += np.where(c1 & (np.abs(e - 0.1) < 0.008), -0.8, 0.0)
    # 2: tapa de registro (ranura al 16 % y 4 tornillos)
    c2 = cell == 2
    ein = np.minimum(np.minimum(lu - 0.16, 0.84 - lu), np.minimum(lv - 0.16, 0.84 - lv))
    ht += np.where(c2 & (ein > -0.012) & (ein < 0.012), -1.0, 0.0)
    ht += np.where(c2 & (ein > 0.012), 0.15, 0.0)
    br = 14.0
    for bx in (0.08, 0.92):
        for by in (0.08, 0.92):
            r = np.hypot((lu - bx) * TC, (lv - by) * TC)
            ht += np.where(c2 & (r < br), 0.9 * np.sqrt(np.clip(1 - (r / br) ** 2, 0, 1)), 0.0)
    # 3: placa de sector, «T1 ›››» en naranja
    paint = np.zeros((TN, TN))
    paint[0:TC, TC:TN] = _text_alpha()
    grime = np.clip((dr - 0.45) * 2.5, 0, 1) * 0.6 + np.where(e < 0.06, (1 - e / 0.06) * 0.4, 0.0)
    v = (0.78 + (big - 0.5) * 0.3) * (1 - 0.45 * grime)
    color = np.stack([v * (1 - paint) + 1.0 * paint, v * (1 - paint) + 0.55 * paint, v * (1 - paint) + 0.15 * paint],
                     axis=-1)
    rough = 0.62 + (g1 - 0.5) * 0.2 + grime * 0.3 - paint * 0.2

    def h(dx, dy):
        return np.roll(np.roll(ht, -dy, axis=0), -dx, axis=1)

    sx = (h(1, -1) + 2 * h(1, 0) + h(1, 1)) - (h(-1, -1) + 2 * h(-1, 0) + h(-1, 1))
    sy = (h(-1, 1) + 2 * h(0, 1) + h(1, 1)) - (h(-1, -1) + 2 * h(0, -1) + h(1, -1))
    strength = 2.4
    nx, ny, nz = -sx * strength, -sy * strength, np.ones_like(sx)
    length = np.sqrt(nx * nx + ny * ny + nz * nz)
    normal = np.stack([nx / length, -ny / length, nz / length], axis=-1) * 0.5 + 0.5

    def u8(a):
        return np.rint(np.clip(a, 0.0, 1.0) * 255.0).astype(np.uint8)

    paths = {}
    for name, data in (("color", u8(color)), ("normal", u8(normal)), ("rough", u8(np.stack([rough] * 3, axis=-1)))):
        path = os.path.join(TEX, f"tunnel_panel_trim_{name}.png")
        write_png(path, np.ascontiguousarray(data))
        paths[name] = path
    return paths


# UV de un panel en su celda (margen del 2 %), en el convenio de Godot (v hacia abajo en la imagen): celda 0 abajo a la
# izquierda, 1 abajo a la derecha, 2 arriba a la izquierda, 3 arriba a la derecha
def cell_uv(cell, fu, fv):
    cx, cy = cell % 2, cell // 2
    u = (cx + 0.02 + 0.96 * kit.clamp01(fu)) * 0.5
    v = (cy + 0.02 + 0.96 * kit.clamp01(fv)) * 0.5
    return (u, 1.0 - v)


# ---------- Módulo ----------

HATCHES = []        # (a, z) del centro de cada tapa de registro (para las capturas de detalle)


def panel(mesh, s, a0, a1, za, zb, cell, tone, material):
    (px, py), (dx, dy), (nx, ny) = PTS[s], DIRS[s], NORMS[s]
    A0, A1, Z0, Z1 = a0 + GAP, a1 - GAP, za + GAP, zb - GAP
    b0, b1, y0, y1 = A0 + CHAMF, A1 - CHAMF, Z0 + CHAMF, Z1 - CHAMF
    low = FACE - CHAMF

    def local(p):
        rx, ry = p[0] - px, p[1] - py
        return ARC[s] + rx * dx + ry * dy, rx * nx + ry * ny

    def uv(p):
        a, _ = local(p)
        return cell_uv(cell, (a - A0) / (A1 - A0), (p[2] - Z0) / (Z1 - Z0))

    def mask(p):
        a, off = local(p)
        edge = off < FACE - 1e-6 or a < b0 + 1e-6 or a > b1 - 1e-6 or p[2] < y0 + 1e-6 or p[2] > y1 - 1e-6
        g = kit.clamp01(1.0 - p[1] / DIRT_H) if is_wall(s) else 0.0
        return (1.0 if edge else 0.0, g, 0.0, tone)

    def canto_mask(p):
        g = kit.clamp01(1.0 - p[1] / DIRT_H) if is_wall(s) else 0.0
        return (0.0, max(g, 0.5), 0.0, tone)

    def Q(a, off, z):
        return P(a, off, z) if ARC[s] + 1e-9 < a < ARC[s + 1] - 1e-9 else \
            (px + dx * (a - ARC[s]) + nx * off, py + dy * (a - ARC[s]) + ny * off, z)

    ag = [b0, b0 + GUARD, b1 - GUARD, b1]
    if is_wall(s):
        a_dirt = DIRT_H if s == 0 else PER - DIRT_H
        if b0 + GUARD < a_dirt < b1 - GUARD:
            ag.append(a_dirt)
    ag = kit.uniq(ag)
    zg = [y0, y0 + GUARD, y1 - GUARD, y1]
    inward = (nx, ny, 0.0)

    def map_a(a):
        return A0 if a <= b0 + 1e-9 else A1 if a >= b1 - 1e-9 else a

    def map_z(z):
        return Z0 if z <= y0 + 1e-9 else Z1 if z >= y1 - 1e-9 else z

    mesh.part(mask, uv)
    for i in range(len(ag) - 1):
        for j in range(len(zg) - 1):
            kit.oriented_face(mesh, [Q(ag[i], FACE, zg[j]), Q(ag[i + 1], FACE, zg[j]), Q(ag[i + 1], FACE, zg[j + 1]),
                                     Q(ag[i], FACE, zg[j + 1])], material, inward)
    # Biseles: a lo largo (en a = b0 y b1) y de través (en z = y0 y y1), con inglete en las esquinas
    for b, sgn in ((b0, -1.0), (b1, 1.0)):
        out = (nx + sgn * dx, ny + sgn * dy, 0.0)
        for j in range(len(zg) - 1):
            kit.oriented_face(mesh, [Q(b, FACE, zg[j]), Q(b, FACE, zg[j + 1]), Q(map_a(b), low, map_z(zg[j + 1])),
                                     Q(map_a(b), low, map_z(zg[j]))], material, out)
    for zz, sgn in ((y0, -1.0), (y1, 1.0)):
        out = (nx, ny, sgn)
        for i in range(len(ag) - 1):
            kit.oriented_face(mesh, [Q(ag[i], FACE, zz), Q(ag[i + 1], FACE, zz), Q(map_a(ag[i + 1]), low, map_z(zz)),
                                     Q(map_a(ag[i]), low, map_z(zz))], material, out)
    # Cantos rectos hasta el forro (otra parte: arista viva con el bisel y su propia máscara)
    mesh.part(canto_mask, uv)
    edge_a = [map_a(a) for a in ag]
    edge_z = [map_z(z) for z in zg]
    for b, sgn in ((A0, -1.0), (A1, 1.0)):
        for j in range(len(edge_z) - 1):
            kit.oriented_face(mesh, [Q(b, low, edge_z[j]), Q(b, low, edge_z[j + 1]), Q(b, 0.0, edge_z[j + 1]),
                                     Q(b, 0.0, edge_z[j])], material, (sgn * dx, sgn * dy, 0.0))
    for zz, sgn in ((Z0, -1.0), (Z1, 1.0)):
        for i in range(len(edge_a) - 1):
            kit.oriented_face(mesh, [Q(edge_a[i], low, zz), Q(edge_a[i + 1], low, zz), Q(edge_a[i + 1], 0.0, zz),
                                     Q(edge_a[i], 0.0, zz)], material, (0.0, 0.0, sgn))


def strip(mesh, a_list, off, z0, z1, material, toward_sign=1.0, rows=None, split=False):
    # Banda del perfil a "off", de z0 a z1, por los a de a_list; normal hacia dentro (toward_sign 1) o fuera (−1).
    # split: una parte por cara del perfil (aristas vivas)
    zs = rows or [z0, z1]
    prev_seg = None
    for i in range(len(a_list) - 1):
        a, b = a_list[i], a_list[i + 1]
        s = seg_of((a + b) * 0.5)
        if split and s != prev_seg:
            mesh.part()
            prev_seg = s
        n = NORMS[s]
        for r in range(len(zs) - 1):
            kit.oriented_face(mesh, [P(a, off, zs[r]), P(b, off, zs[r]), P(b, off, zs[r + 1]), P(a, off, zs[r + 1])],
                              material, (toward_sign * n[0], toward_sign * n[1], 0.0))


def a_between(a0, a1, extra=()):
    return kit.uniq([a0, a1] + [a for a in ARC if a0 < a < a1] + [a for a in extra if a0 < a < a1])


def build_module():
    mesh = kit.PieceMesh(MODULE_MATS)
    # 1. Forro: columnas cada ≤ 0,35 m (y en cada arista), filas cada 8/3 m; una parte por cara
    for s in range(NSEG):
        cols = columns(s)
        if is_wall(s):
            cols = kit.uniq(cols + [DIRT_H if s == 0 else PER - DIRT_H])
        mesh.part(plain_mask, metric_uv)
        for i in range(len(cols) - 1):
            for r in range(ROWS):
                n = NORMS[s]
                kit.oriented_face(mesh, [P(cols[i], 0.0, ZS[r], 1), P(cols[i + 1], 0.0, ZS[r], -1),
                                         P(cols[i + 1], 0.0, ZS[r + 1], -1), P(cols[i], 0.0, ZS[r + 1], 1)],
                                  "M_TunnelGap", (n[0], n[1], 0.0))
    # 2. Repisa, de la trasera de la barrera a la pared, a ras de suelo
    for x0, x1 in ((LEDGE, 22.0), (-22.0, -LEDGE)):
        mesh.part(lambda p: (0.0, 1.0, 0.0, 1.0), lambda p: (p[0], p[2]))
        for r in range(ROWS):
            kit.oriented_face(mesh, [(x0, 0.0, ZS[r]), (x1, 0.0, ZS[r]), (x1, 0.0, ZS[r + 1]), (x0, 0.0, ZS[r + 1])],
                              "M_TunnelGap", (0.0, 1.0, 0.0))
    # 3 y 4. Paneles y placa de sector (semilla fija: 8 % de tapas de registro y un tono por panel)
    rng = Rng(SEED)
    HATCHES.clear()
    for s in range(NSEG):
        a0, a1 = ARC[s], ARC[s + 1]
        if a0 > 0.01:
            a0 += TRIM
        if a1 < PER - 0.01:
            a1 -= TRIM
        n = max(1, int(round((a1 - a0) / PANEL_W)))
        for i in range(n):
            pa, pb = a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n
            for j in range(ROWS):
                cell = 2 if rng.next() < HATCH_P else 0
                tone = 0.92 + 0.08 * rng.next()
                material = "M_TunnelPanel"
                if s == SECTOR_SEG and i == 0 and j == SECTOR_ROW:
                    cell, material = 3, "M_TunnelPanelSector"
                elif cell == 2:
                    HATCHES.append(((pa + pb) * 0.5, (ZS[j] + ZS[j + 1]) * 0.5))
                panel(mesh, s, pa, pb, ZS[j], ZS[j + 1], cell, tone, material)
    # 5. Canales de luz y líneas en las 7 aristas
    for k in range(1, NSEG):
        c = ARC[k]
        w = (LINE_WC if k == CENTER else LINE_W) / 2
        line_mat = "M_TunnelLineCenter" if k == CENTER else "M_TunnelLine"
        for half, off0, off1, material, mask in ((CH_W / 2, 0.0, CH_H, "M_TunnelChannel", plain_mask),
                                                 (w, CH_H, LINE_H, line_mat, light_mask)):
            mesh.part(mask, metric_uv)
            strip(mesh, [c - half, c, c + half], off1, 0.0, M, material, rows=ZS)
            mesh.part(mask, metric_uv)
            for a, sgn, s in ((c - half, -1.0, k - 1), (c + half, 1.0, k)):
                d = DIRS[s]
                for r in range(ROWS):
                    kit.oriented_face(mesh, [P(a, off0, ZS[r]), P(a, off1, ZS[r]), P(a, off1, ZS[r + 1]),
                                             P(a, off0, ZS[r + 1])], material, (sgn * d[0], sgn * d[1], 0.0))
    # 6. Marco (z de 0 a 0,6): anillo negro de 16 cm de relieve y su línea de 12 cm a 17 cm, de a = 1,5 a 62,462
    ring = a_between(0.0, PER)
    for s in range(NSEG):
        mesh.part(plain_mask, metric_uv)
        strip(mesh, [ARC[s], ARC[s + 1]], FRAME_H, 0.0, FRAME_Z, "M_TunnelChannel")
    for zz, sgn in ((0.0, -1.0), (FRAME_Z, 1.0)):
        for s in range(NSEG):
            mesh.part(plain_mask, metric_uv)
            kit.oriented_face(mesh, [P(ARC[s], 0.0, zz), P(ARC[s + 1], 0.0, zz), P(ARC[s + 1], FRAME_H, zz),
                                     P(ARC[s], FRAME_H, zz)], "M_TunnelChannel", (0.0, 0.0, sgn))
    for a, sgn, s in ((0.0, -1.0, 0), (PER, 1.0, NSEG - 1)):
        mesh.part(plain_mask, metric_uv)
        d = DIRS[s]
        kit.oriented_face(mesh, [P(a, 0.0, 0.0), P(a, FRAME_H, 0.0), P(a, FRAME_H, FRAME_Z), P(a, 0.0, FRAME_Z)],
                          "M_TunnelChannel", (sgn * d[0], sgn * d[1], 0.0))
    lz0, lz1, loff, la = FRAME_LINE
    line_a = a_between(la, PER - la)
    mesh.part(light_mask, metric_uv)
    strip(mesh, line_a, loff, lz0, lz1, "M_TunnelLineCenter")
    for zz, sgn in ((lz0, -1.0), (lz1, 1.0)):
        for i in range(len(line_a) - 1):
            kit.oriented_face(mesh, [P(line_a[i], FRAME_H, zz), P(line_a[i + 1], FRAME_H, zz),
                                     P(line_a[i + 1], loff, zz), P(line_a[i], loff, zz)], "M_TunnelLineCenter",
                              (0.0, 0.0, sgn))
    for a, sgn, s in ((la, -1.0, 0), (PER - la, 1.0, NSEG - 1)):
        d = DIRS[s]
        kit.oriented_face(mesh, [P(a, FRAME_H, lz0), P(a, loff, lz0), P(a, loff, lz1), P(a, FRAME_H, lz1)],
                          "M_TunnelLineCenter", (sgn * d[0], sgn * d[1], 0.0))
    # 7. Piel exterior, 0,6 m hacia fuera, normal hacia fuera; una parte por cara
    for s in range(NSEG):
        mesh.part(lambda p: (0.0, 0.0, 0.0, 1.0), metric_uv)
        strip(mesh, columns(s), -SKIN, 0.0, M, "M_TunnelOuter", toward_sign=-1.0, rows=ZS)
    return mesh


def light_points():
    out = []
    for side, k in (("R", 2), ("L", NSEG - 2)):
        n = mean_normal(k)
        x, y = PTS[k][0] + n[0] * LIGHT_IN, PTS[k][1] + n[1] * LIGHT_IN
        for i, z in enumerate(LIGHT_Z):
            out.append((f"L_TunnelLight_{side}{i}", (round(x, 4), round(y, 4), z)))
    return out


# ---------- Bocas ----------

def cap_uv(cap_in):
    def uv(p):
        x, y, z = p
        zz = z if cap_in else CAP - z
        if cap_in and abs(zz - SIGN_FACE[4]) < 0.004 and SIGN_FACE[2] - 1e-4 <= y <= SIGN_FACE[3] + 1e-4:
            return ((x - SIGN_FACE[0]) / (SIGN_FACE[1] - SIGN_FACE[0]), (SIGN_FACE[3] - y) / (SIGN_FACE[3] - SIGN_FACE[2]))
        if y > SIGN_BOX[2] - 0.02 and abs(x) < SIGN_BOX[1] + 0.02 and zz < SIGN_BOX[5] + 0.02 and zz > SIGN_BOX[4] - 0.02:
            return (x, y)
        return (arc_at(x, y), zz)
    return uv


def build_cap(cap_in):
    mats = CONTRACT["objects"]["TunnelWipeoutCapIn" if cap_in else "TunnelWipeoutCapOut"]["materials"]
    mesh = kit.PieceMesh(mats)
    sz = 1.0 if cap_in else -1.0           # la boca mira a −z (entrada) o a +z (salida)

    def Z(z):
        return z if cap_in else CAP - z

    def F(a, off, z):
        x, y, _ = P(a, off, 0.0)
        return (x, y, Z(z))

    ring = list(ARC)
    rows = [0.0, CAP / 2, CAP]
    mesh.part(lambda p: (0.0, 0.0, 0.0, 1.0), cap_uv(cap_in))
    # Collar: superficie interior, cara frontal, superficie exterior y cara trasera (cierra con la piel del módulo)
    for i in range(NSEG):
        a, b = ring[i], ring[i + 1]
        n = NORMS[i]
        for r in range(len(rows) - 1):
            kit.oriented_face(mesh, [F(a, 0.0, rows[r]), F(b, 0.0, rows[r]), F(b, 0.0, rows[r + 1]),
                                     F(a, 0.0, rows[r + 1])], "M_TunnelMouth", (n[0], n[1], 0.0))
            kit.oriented_face(mesh, [F(a, -COLLAR, rows[r]), F(b, -COLLAR, rows[r]), F(b, -COLLAR, rows[r + 1]),
                                     F(a, -COLLAR, rows[r + 1])], "M_TunnelMouth", (-n[0], -n[1], 0.0))
        kit.oriented_face(mesh, [F(a, 0.0, 0.0), F(b, 0.0, 0.0), F(b, -COLLAR, 0.0), F(a, -COLLAR, 0.0)],
                          "M_TunnelMouth", (0.0, 0.0, -sz))
        kit.oriented_face(mesh, [F(a, -SKIN, CAP), F(b, -SKIN, CAP), F(b, -COLLAR, CAP), F(a, -COLLAR, CAP)],
                          "M_TunnelMouth", (0.0, 0.0, sz))
    # Filo de luz: banda del 6 al 13 % del collar, 3 cm por delante de la cara frontal
    e0, e1, ez = EDGE_BAND
    mesh.part(light_mask, cap_uv(cap_in))
    for i in range(NSEG):
        a, b = ring[i], ring[i + 1]
        n = NORMS[i]
        kit.oriented_face(mesh, [F(a, -e0, -ez), F(b, -e0, -ez), F(b, -e1, -ez), F(a, -e1, -ez)],
                          "M_TunnelMouthEdge", (0.0, 0.0, -sz))
        kit.oriented_face(mesh, [F(a, -e0, -ez), F(b, -e0, -ez), F(b, -e0, 0.0), F(a, -e0, 0.0)],
                          "M_TunnelMouthEdge", (n[0], n[1], 0.0))
        kit.oriented_face(mesh, [F(a, -e1, -ez), F(b, -e1, -ez), F(b, -e1, 0.0), F(a, -e1, 0.0)],
                          "M_TunnelMouthEdge", (-n[0], -n[1], 0.0))
    if cap_in:
        x0, x1, y0, y1, z0, z1 = SIGN_BOX
        mesh.part(lambda p: (0.0, 0.0, 0.0, 1.0), cap_uv(cap_in))
        kit.box(mesh, x0, x1, y0, y1, z0, z1, "M_TunnelMouth")
        sx0, sx1, sy0, sy1, sz0 = SIGN_FACE
        mesh.part(light_mask, cap_uv(cap_in))
        kit.oriented_face(mesh, [(sx0, sy0, sz0), (sx1, sy0, sz0), (sx1, sy1, sz0), (sx0, sy1, sz0)], "M_TunnelSign",
                          (0.0, 0.0, -1.0))
    return mesh


def build_beacon():
    mesh = kit.PieceMesh(["M_TunnelBeacon"])
    mesh.part(light_mask, lambda p: (p[0], p[2]))
    kit.box(mesh, *BEACON, "M_TunnelBeacon")
    return mesh


INFO["uv_from_position"] = {"TunnelWipeoutCapIn": cap_uv(True), "TunnelWipeoutCapOut": cap_uv(False),
                            "TunnelWipeoutBeacon": lambda p: (p[0], p[2])}

TRIM_PATHS = {}


def build(mats, root, collection):
    TRIM_PATHS.update(make_trim())
    # Sin bisel de Blender (el de los paneles está modelado): solo weighted normals
    module = kit.mesh_object("TunnelWipeoutModule", build_module(), mats, root, collection, weighted=True)
    for name, pos in light_points():
        kit.point(name, module, collection, pos, color="TunnelLight", energy=LIGHT_ENERGY, range=LIGHT_RANGE)
    cap_in = kit.mesh_object("TunnelWipeoutCapIn", build_cap(True), mats, root, collection, bevel=CAP_BEVEL,
                             bevel_angle=10.0)
    cap_out = kit.mesh_object("TunnelWipeoutCapOut", build_cap(False), mats, root, collection, bevel=CAP_BEVEL,
                              bevel_angle=10.0)
    beacon = kit.mesh_object("TunnelWipeoutBeacon", build_beacon(), mats, root, collection, bevel=CAP_BEVEL)
    return {"TunnelWipeoutModule": module, "TunnelWipeoutCapIn": cap_in, "TunnelWipeoutCapOut": cap_out,
            "TunnelWipeoutBeacon": beacon}


MASKS = {
    ("TunnelWipeoutModule", "M_TunnelLine"): light_mask,
    ("TunnelWipeoutModule", "M_TunnelLineCenter"): light_mask,
    ("TunnelWipeoutCapIn", "M_TunnelMouthEdge"): light_mask,
    ("TunnelWipeoutCapIn", "M_TunnelSign"): light_mask,
    ("TunnelWipeoutBeacon", "M_TunnelBeacon"): light_mask,
}


# ---------- Comprobaciones propias (3.8 y 11) ----------

SEAM_TOL = 1e-4


def _match(src, dst):
    worst = 0.0
    for p, n in src:
        best = None
        for q, w in dst:
            d = math.dist(p, (q[0], q[1], p[2]))
            if d < 1e-3:
                e = max(d, math.dist(n, w))
                best = e if best is None else min(best, e)
        if best is None:
            return None
        worst = max(worst, best)
    return worst


def checks(glb_path):
    lines = []
    bad = []
    surfaces = kit.glb_surfaces(glb_path)
    for mat in MODULE_MATS:
        s = surfaces[("TunnelWipeoutModule", mat)]
        first = [(p, n) for p, n in zip(s["pos"], s["nor"]) if abs(p[2]) < kit.TOL]
        last = [(p, n) for p, n in zip(s["pos"], s["nor"]) if abs(p[2] - M) < kit.TOL]
        if not first and not last:
            lines.append(f"junta {mat}: no cruza la junta")
            continue
        # El marco solo tiene cara en z = 0: en el canal se comprueba que cada vértice de z = M tiene pareja en z = 0
        errs = [_match(last, first)] if mat == "M_TunnelChannel" else [_match(first, last), _match(last, first)]
        if any(e is None for e in errs):
            bad.append(f"junta {mat}: las filas de z = 0 y z = {M} no casan")
            continue
        err = max(errs)
        lines.append(f"junta {mat}: error {err:.2e} ({len(first)}/{len(last)} vértices)")
        if err >= SEAM_TOL:
            bad.append(f"junta {mat}: error {err:.2e} ≥ {SEAM_TOL}")
    manifest_path = os.path.join(os.path.dirname(glb_path), "tunnel_wipeout.manifest.json")
    with open(manifest_path, encoding="utf-8") as f:
        manifest = json.load(f)
    for o in manifest["objects"]:
        limit = LIMITS[o["name"]]
        lines.append(f"{o['name']}: {o['triangles']} de {limit} triángulos")
        if o["triangles"] > limit:
            bad.append(f"{o['name']} tiene {o['triangles']} triángulos (límite {limit}): hay que simplificar")
    if abs(manifest["section"]["perimeter"] - 63.962) > 0.01:
        bad.append(f"perímetro {manifest['section']['perimeter']}")
    for name in TRIM_PATHS.values():
        lines.append(f"textura {os.path.basename(name)} sha256 {kit.sha256(name)}")
    if bad:
        raise RuntimeError("Túnel mal: " + "; ".join(bad))
    return lines


# ---------- Capturas (3.9) ----------

AT = 30.0            # inicio del túnel en las capturas: boca de entrada de 26,5 a 30, 3 módulos y boca de salida
MODS = 3
CUT_Z = 300.0        # media sección, apartada del resto
EXTRA = {}


def _trim_material(mat, color, roughness, metallic):
    kit.preview_color(mat, color, roughness=roughness, metallic=metallic)
    tree = mat.node_tree
    bsdf = next(n for n in tree.nodes if n.type == "BSDF_PRINCIPLED")
    img = bpy.data.images.load(TRIM_PATHS["color"], check_existing=True)
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = img
    uv = tree.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "UVMap"
    tree.links.new(uv.outputs["UV"], tex.inputs["Vector"])
    mix = tree.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 1.0
    mix.inputs["A"].default_value = (*color, 1.0)
    tree.links.new(tex.outputs["Color"], mix.inputs["B"])
    tree.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
    nimg = bpy.data.images.load(TRIM_PATHS["normal"], check_existing=True)
    nimg.colorspace_settings.is_data = True
    ntex = tree.nodes.new("ShaderNodeTexImage")
    ntex.image = nimg
    tree.links.new(uv.outputs["UV"], ntex.inputs["Vector"])
    nmap = tree.nodes.new("ShaderNodeNormalMap")
    nmap.uv_map = "UVMap"
    tree.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
    tree.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])


def preview_colors(mats):
    cyan = kit.hex_linear("#36E7FF")
    _trim_material(mats["M_TunnelPanel"], kit.hex_linear("#EEF1F5"), 0.3, 0.02)
    _trim_material(mats["M_TunnelPanelSector"], kit.hex_linear("#C9CED6"), 0.6, 0.2)
    kit.preview_color(mats["M_TunnelGap"], kit.hex_linear("#06080B"), roughness=0.9, metallic=0.2)
    kit.preview_color(mats["M_TunnelChannel"], kit.hex_linear("#07080A"), roughness=0.4, metallic=0.8)
    kit.preview_color(mats["M_TunnelLine"], cyan, emission=3.0)
    kit.preview_color(mats["M_TunnelLineCenter"], cyan, emission=3.0)
    kit.preview_color(mats["M_TunnelOuter"], kit.hex_linear("#C4C9D1"), roughness=0.6, metallic=0.5)
    kit.preview_color(mats["M_TunnelMouth"], kit.hex_linear("#DFE3E8"), roughness=0.5, metallic=0.6)
    kit.preview_color(mats["M_TunnelMouthEdge"], cyan, emission=3.0)
    kit.preview_screen(mats["M_TunnelSign"], 2.0)
    kit.preview_color(mats["M_TunnelBeacon"], cyan, emission=3.0)


def preview_set(objs):
    hw = kit.TRACK_HALF_WIDTH
    out = [(objs["TunnelWipeoutCapIn"], 0.0, 0.0, AT - CAP, False)]
    for k in range(MODS):
        out.append((objs["TunnelWipeoutModule"], 0.0, 0.0, AT + k * M, False))
    out.append((objs["TunnelWipeoutCapOut"], 0.0, 0.0, AT + MODS * M, False))
    for j in range(10):
        z = AT - CAP - 6.0 - 10.0 * j
        if z < -20.0:
            break
        out.append((objs["TunnelWipeoutBeacon"], hw, 0.0, z, False))
        out.append((objs["TunnelWipeoutBeacon"], -hw, 0.0, z, True))
    if "cut" in EXTRA:
        out.append((EXTRA["cut"], 0.0, 0.0, CUT_Z, False))
    color = kit.hex_linear("#A8F0FF")
    lights = []
    for k in range(MODS):
        for name, pos in light_points():
            lights.append(((pos[0], pos[1], AT + k * M + pos[2]), color, 400.0))
    for z in (4.0, 12.0, 20.0):
        lights.append(((-6.0, 9.0, CUT_Z + z), (1.0, 1.0, 1.0), 1500.0))
    return out, lights


# Copia del módulo cortada por x = 0 (se queda la mitad derecha), solo para la captura de media sección
def make_cut(module):
    import bmesh
    me = module.data.copy()
    bm = bmesh.new()
    bm.from_mesh(me)
    geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
    bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(0.0, 0.0, 0.0), plane_no=(1.0, 0.0, 0.0), clear_inner=True)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new("TunnelWipeoutHalf", me)
    bpy.context.scene.collection.objects.link(obj)
    obj.hide_render = True
    return obj


def channel_material(mat, channel):
    tree = mat.node_tree
    tree.nodes.clear()
    out = tree.nodes.new("ShaderNodeOutputMaterial")
    attr = tree.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "Mask"
    em = tree.nodes.new("ShaderNodeEmission")
    if channel == "a":
        tree.links.new(attr.outputs["Alpha"], em.inputs["Color"])
    else:
        sep = tree.nodes.new("ShaderNodeSeparateColor")
        tree.links.new(attr.outputs["Color"], sep.inputs["Color"])
        tree.links.new(sep.outputs["RGB".index(channel.upper())], em.inputs["Color"])
    tree.links.new(em.outputs["Emission"], out.inputs["Surface"])


def previews(scene, out, objs, mats):
    EXTRA["cut"] = make_cut(objs["TunnelWipeoutModule"])
    sector_z = AT + (ZS[SECTOR_ROW] + ZS[SECTOR_ROW + 1]) * 0.5
    s_a0 = ARC[SECTOR_SEG] + TRIM
    s_a1 = ARC[SECTOR_SEG + 1] - TRIM
    sp = P(s_a0 + (s_a1 - s_a0) / (2 * max(1, int(round((s_a1 - s_a0) / PANEL_W)))), 0.0, 0.0)
    sn = NORMS[SECTOR_SEG]
    ha, hz = HATCHES[0]
    hp = P(ha, 0.0, 0.0)
    hn = NORMS[seg_of(ha)]
    hzw = AT + hz
    k2 = P(ARC[2], 0.0, 0.0)
    n2 = mean_normal(2)
    details = [
        ("mouth", (0.0, 2.0, AT - CAP - 20.0), (0.0, 7.0, AT), 60),
        ("half_section", (-14.0, 7.0, CUT_Z + 12.0), (12.0, 7.0, CUT_Z + 12.0), 70),
        ("half_section_oblique", (-12.0, 4.0, CUT_Z - 14.0), (12.0, 8.0, CUT_Z + 10.0), 60),
        ("chase_inside", (kit.TRACK_HALF_WIDTH * 2 / 3, 3.05, AT + 40.0), (kit.TRACK_HALF_WIDTH * 2 / 3, 1.0, AT + 76.0), 70),
        ("detail_sector", (sp[0] + sn[0] * 4.0, sp[1] + sn[1] * 4.0, sector_z - 2.0), (sp[0], sp[1], sector_z), 50),
        ("sector_from_track", (kit.TRACK_HALF_WIDTH * 2 / 3, 1.2, sector_z - 22.0), (sp[0], sp[1], sector_z), 30),
        ("detail_hatch", (hp[0] + hn[0] * 4.0, hp[1] + hn[1] * 4.0, hzw - 2.0), (hp[0], hp[1], hzw), 50),
        ("detail_edge", (k2[0] + n2[0] * 2.5, k2[1] + n2[1] * 2.5, AT + 30.0), (k2[0], k2[1], AT + 34.0), 45),
        ("detail_panel_bevel", (19.5, 3.0, AT + 21.5), (22.0, 4.2, AT + 24.0), 30),
        ("detail_mouth_sign", (-6.0, 12.0, AT - CAP - 14.0), (0.0, 16.5, AT - CAP), 45),
    ]
    paths = kit.assembly_previews(scene, out, sys.modules[__name__], objs, mats, details=details)
    # Máscaras en emisión, un canal por captura (R desgaste, G suciedad, B luz, A tono)
    collection = bpy.data.collections["Preview"]
    cam_root = bpy.data.objects["PreviewCameras"]
    eye, target = (-12.0, 3.0, AT + 14.0), (22.0, 4.0, AT + 40.0)
    for ch in "rgba":
        for mat in mats.values():
            channel_material(mat, ch)
        path = os.path.join(out, "previews", f"tunnel_wipeout_masks_{ch}.png")
        kit._camera_shot(scene, collection, cam_root, path, (-eye[0], eye[1], eye[2]),
                         (-target[0], target[1], target[2]), 70)
        paths.append(path)
    return paths


if __name__ == "__main__":
    kit.run_piece(INFO, CONTRACT, build, previews, MASKS, checks)
