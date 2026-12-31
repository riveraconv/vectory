# Lo común a los tres cascos rotos (spec docs/naves-13-destruccion.md, 4.1 a 4.3): parte del .glb del casco sano, orienta
# las caras hacia fuera, parte los triángulos, dobla la chapa, le pone esqueleto y tripas, y exporta el .glb y su
# manifiesto. Traducción de h3 … guts() de designs/naves-destruccion.html, con numpy.
#
# Todo va en ejes del juego (X derecha, Y arriba, morro a −Z) hasta crear las mallas de Blender. Lo propio de cada nave
# llega en un Table: aquí no se mira nunca de qué nave se trata.
import hashlib
import json
import math
import os
import re
import struct
import sys
from types import SimpleNamespace

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

from . import blender_io as io
from . import geometry as g

SKIN_EDGE = 0.13       # arista más larga de la chapa exterior, sin doblar (m)
OTHER_EDGE = 0.24      # la del resto
SKELETON_INSET = 0.055  # el esqueleto va esto hacia dentro de la chapa
OVERLAY_LIFT = 0.003   # separación mínima de la librea y las calcas sobre la chapa doblada
WELD = 800             # rejilla de outward(): 1/800 m
VIEW_RAYS, VIEW_SAMPLES = 60, 40   # rayos y triángulos por pieza para saber qué lado se ve
GLUED = 0.97           # parte mínima de cada calca que tiene que quedar pegada a la chapa
MAX_TRIANGLES = 130000
MAX_MESHES = 40
EXTREME_COUNT = (39, 77)   # puntos por nave (spec 5.2)
EXTREME_TEAR_LIMIT = 0.55   # un punto en zona rasgada puede no verse: no sirve de apoyo

LIGHTS = "M_WreckLights"
SKELETON = "M_WreckSkeleton"
STEEL, COPPER, RUBBER, SHEET = "M_WreckSteel", "M_WreckCopper", "M_WreckRubber", "M_WreckSheet"
# color, rugosidad y metal: los de latM y guts() de la maqueta
OWN_MATERIALS = {LIGHTS: (0x0A0A0B, 0.35, 0.0), SKELETON: (0x4B4640, 0.55, 0.9), STEEL: (0x6A625A, 0.42, 1.0),
                 COPPER: (0x7A4526, 0.5, 1.0), RUBBER: (0x15161A, 0.75, 0.2), SHEET: (0x3A3D44, 0.5, 0.9)}
GUTS_MATERIALS = [STEEL, COPPER, RUBBER, SHEET]

# Qué es chapa exterior, chapa con esqueleto, cristal y luz, según el nombre del material (rawOf de la maqueta)
SKIN_NAME = re.compile(r"^(?!.*Black).*(Paint|CarbonSatin|PlateDark)|^M_Carbon$")
SKELETON_NAME = re.compile(r"^M_Paint(Bottom|_Canard)?$")
GLASS_NAME = re.compile(r"Canopy(Iris|Armor)|CabGlass|LampGlass")
LIGHT_NAME = re.compile(r"Emissive|Beacon_")


# Cómo se rompe una nave: la tabla de la spec (4.2) y las de 4.3. Alas: bisagra x, ángulo, segundo pliegue a, ángulo,
# hacia atrás, y zona en z (desde, hasta)
# smallest: superficie mínima (m²) de las piezas que se comprueban con rayos en face_open_side().
# directions: en cuántas direcciones se busca el punto más salido (extremes).
# tuck: meter dentro del casco los conductos, cajas y cuadernas que se salen de él (tuck_guts). Los cables no se tocan.
# partly: librea que rodea un canto y no puede quedar pegada entera → parte mínima
class Table:
    def __init__(self, nose, right_wing, left_wing, spine, roof, wrinkle, tears, fire, guts, smallest=0.002, partly=None,
                 directions=110, tuck=False):
        self.nose, self.right_wing, self.left_wing = nose, right_wing, left_wing
        self.spine, self.roof, self.wrinkle = spine, roof, wrinkle
        self.tears, self.fire = tears, fire
        self.guts = guts   # semilla, semiancho y altura de las tripas
        self.smallest, self.partly, self.directions = smallest, partly or {}, directions
        self.tuck = tuck


# Malla en ejes del juego: posiciones, normales, UV 1 y 2 (o None), índices, posición sana y peso del desgarro
class Part:
    def __init__(self, name, material, positions, normals, uv1, uv2, indices, sane=None, tear=None):
        self.name, self.material = name, material
        self.p, self.n, self.uv1, self.uv2, self.i = positions, normals, uv1, uv2, indices
        self.sane, self.tear = sane, tear


# ---------- Ruido (h3, n3 y fold tal cual) ----------

def h3(x, y, z):
    x, y, z = (np.asarray(v, dtype=np.int64).astype(np.uint32) for v in (x, y, z))
    # Math.imul y los XOR dan los mismos bits con signo o sin él, y >>> es el desplazamiento sin signo
    n = x * np.uint32(374761393) ^ y * np.uint32(668265263) ^ z * np.uint32(1274126177)
    n = (n ^ (n >> np.uint32(13))) * np.uint32(1274126177)
    return (n ^ (n >> np.uint32(16))).astype(np.float64) / 4294967296.0


def n3(x, y, z):
    i, j, k = np.floor(x), np.floor(y), np.floor(z)
    u, v, w = x - i, y - j, z - k
    u, v, w = (t * t * (3 - 2 * t) for t in (u, v, w))

    def mix(a, b, t):
        return a + (b - a) * t

    return mix(mix(mix(h3(i, j, k), h3(i + 1, j, k), u), mix(h3(i, j + 1, k), h3(i + 1, j + 1, k), u), v),
               mix(mix(h3(i, j, k + 1), h3(i + 1, j, k + 1), u), mix(h3(i, j + 1, k + 1), h3(i + 1, j + 1, k + 1), u), v), w)


def fold(x, y, z):
    return 1 - 2 * np.abs(n3(x, y, z) * 2 - 1)


def step(x, a, b):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3 - 2 * t)


# ---------- Doblar (hurt, wing y warpP) ----------

def hurt(table, x, y, z):
    z0, length = table.nose[0], table.nose[1]
    hinge, back, front = table.right_wing[0], table.right_wing[5], table.right_wing[6]
    nose = step(-z, -z0 - 0.3, -z0 + length * 0.7)
    right = step(x, hinge - 0.5, hinge + 0.35) * np.where((z > back) & (z < front + 0.3), 1.0, 0.4)
    roof = step(y, table.roof[0] - 0.1, table.roof[0] + 0.3)
    return np.minimum(1.0, 0.26 + 0.74 * np.maximum(np.maximum(nose, right), roof * 0.7))


def _wing(o, wing, side):
    hinge, first, second_at, second, back, z0, z1 = wing
    zone = step(o[2], z0, z0 + 0.5) * (1 - step(o[2], z1 - 0.4, z1 + 0.4))
    d = o[0] * side - (hinge + 0.13 * np.sin(o[2] * 2.3) - 0.05 * o[2])
    hit = (zone > 0) & (d > 0)
    a = np.radians(first) * zone
    b = np.radians(first + second) * zone
    r = 0.16
    da, db = np.minimum(d, second_at), np.maximum(0.0, d - second_at)
    s, s2 = step(da, 0.0, r), step(db, 0.0, r)
    x = da * (1 - s) + da * np.cos(a) * s
    y = da * np.sin(a) * s
    nx = side * (o[0] * side - d + x + db * (np.cos(a) * (1 - s2) + np.cos(b) * s2))
    ny = o[1] + y + db * (np.sin(a) * (1 - s2) + np.sin(b) * s2)
    nz = o[2] + back * d * zone
    return [np.where(hit, nx, o[0]), np.where(hit, ny, o[1]), np.where(hit, nz, o[2])]


# De la posición en el casco sano a la del casco roto. points: (n, 3)
def warp(table, points):
    points = np.asarray(points, dtype=np.float64)
    x, y, z = points[:, 0], points[:, 1], points[:, 2]
    w = hurt(table, x, y, z) * table.wrinkle
    a = fold(x * 1.15 + 3.1, y * 1.5 + 7.7, z * 0.95 + 1.3)
    b = fold(x * 2.7 + 9.2, y * 2.7 + 2.1, z * 2.5 + 4.4)
    c = n3(x * 7 + 1, y * 7 + 5, z * 7 + 9) - 0.5
    o = [x + w * (0.10 * b + 0.07 * a + 0.03 * c), y + w * (0.17 * a + 0.075 * b + 0.035 * c),
         z + w * (0.10 * fold(x * 1.3 + 5, y * 1.3 + 1, z * 1.4 + 8) + 0.03 * c)]
    # techo hundido
    top, sink = table.roof
    high = o[1] > top
    sunk = top + (o[1] - top) * (1 - sink * step(o[1], top, top + 0.12))
    o[0] = np.where(high, o[0] - 0.14 * (y - top), o[0])
    o[1] = np.where(high, sunk, o[1])
    o = _wing(o, table.right_wing, 1)
    o = _wing(o, table.left_wing, -1)
    # morro en acordeón
    z0, length, squash, dx, dy = table.nose
    front = o[2] < z0
    t = np.minimum(1.25, (z0 - o[2]) / length)
    nz = z0 - (z0 - o[2]) * (1 - squash * np.minimum(1.0, t * 1.3)) - 0.07 * np.sin(t * 17) * t
    nx = o[0] - dx * t * t
    ny = o[1] + (dy * t * t + 0.11 * np.sin(t * 14 + nx * 2) * np.minimum(1.0, t * 2))
    nx = nx * (1 + 0.22 * np.sin(t * 3))
    o = [np.where(front, nx, o[0]), np.where(front, ny, o[1]), np.where(front, nz, o[2])]
    # espinazo partido
    at, yaw, roll = table.spine
    u = step(o[2], at - 0.35, at + 0.35)
    ya, ra = np.radians(yaw) * u, np.radians(roll) * u
    dz = o[2] - at
    px = o[0] * np.cos(ya) + dz * np.sin(ya)
    pz = at - o[0] * np.sin(ya) + dz * np.cos(ya)
    return np.stack([px * np.cos(ra) - o[1] * np.sin(ra), px * np.sin(ra) + o[1] * np.cos(ra), pz], axis=1)


def tear_weight(table, points):
    h = np.zeros(len(points))
    for x, y, z, r in table.tears:
        d = np.sqrt((points[:, 0] - x) ** 2 + ((points[:, 1] - y) * 0.8) ** 2 + (points[:, 2] - z) ** 2)
        h = np.maximum(h, 1 - d / r)
    return np.clip(h * 1.3, 0.0, 1.0) * 0.98


def _unit(v):
    length = np.linalg.norm(v, axis=1, keepdims=True)
    return v / np.where(length > 1e-12, length, 1.0)


# bendGeo: la normal sale de doblar también dos tangentes de cada vértice
def bend(table, part, inset=0.0):
    n = _unit(part.n)
    p = part.p - n * inset
    e = 0.012
    up = np.abs(n[:, 1:2]) < 0.8
    t = np.where(up, np.array([[0.0, 1.0, 0.0]]), np.array([[1.0, 0.0, 0.0]]))
    ta = _unit(np.cross(t, n))
    tb = np.cross(n, ta)
    o = warp(table, p)
    normal = _unit(np.cross(warp(table, p + ta * e) - o, warp(table, p + tb * e) - o))
    return Part(part.name, part.material, o, normal, part.uv1, part.uv2, part.i, part.p, tear_weight(table, p))


# ---------- Leer el casco sano ----------

_COMPONENT = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
_SIZE = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


# Lee un .glb sin Blender: así se parte de los mismos vértices que carga el juego. Devuelve las mallas en ejes del juego
# y, por malla, sus atributos en bruto (para comprobar lo exportado)
def read_glb(path):
    with open(path, "rb") as f:
        data = f.read()
    size = struct.unpack("<I", data[12:16])[0]
    doc = json.loads(data[20:20 + size])
    blob = data[20 + size + 8:]

    def accessor(index):
        a = doc["accessors"][index]
        view = doc["bufferViews"][a["bufferView"]]
        width, kind = _SIZE[a["type"]], _COMPONENT[a["componentType"]]
        start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        packed = width * np.dtype(kind).itemsize
        if view.get("byteStride", packed) != packed:
            raise RuntimeError(f"{path}: atributos entrelazados, no se saben leer")
        values = np.frombuffer(blob, dtype=kind, count=a["count"] * width, offset=start).reshape(-1, width)
        if a.get("normalized"):
            values = values.astype(np.float64) / np.iinfo(kind).max
        return values

    def matrix(node):
        if "matrix" in node:
            return np.array(node["matrix"]).reshape(4, 4).T
        m = np.identity(4)
        x, y, z, w = node.get("rotation", (0, 0, 0, 1))
        m[:3, :3] = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                              [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                              [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
        m[:3, :3] *= np.array(node.get("scale", (1, 1, 1)))
        m[:3, 3] = node.get("translation", (0, 0, 0))
        return m

    parts, attributes = [], []

    def visit(index, parent):
        node = doc["nodes"][index]
        world = parent @ matrix(node)
        if "mesh" in node:
            for primitive in doc["meshes"][node["mesh"]]["primitives"]:
                raw = {k: accessor(v) for k, v in primitive["attributes"].items()}
                p = raw["POSITION"].astype(np.float64) @ world[:3, :3].T + world[:3, 3]
                n = _unit(raw["NORMAL"].astype(np.float64) @ np.linalg.inv(world[:3, :3]))
                uv = [raw[k].astype(np.float64) if k in raw else None for k in ("TEXCOORD_0", "TEXCOORD_1")]
                i = accessor(primitive["indices"]).astype(np.int64).reshape(-1, 3)
                parts.append(Part(node["name"], doc["materials"][primitive["material"]]["name"], p, n, uv[0], uv[1], i))
                attributes.append(raw)
        for child in node.get("children", []):
            visit(child, world)

    for index in doc["scenes"][doc.get("scene", 0)]["nodes"]:
        visit(index, np.identity(4))
    return parts, attributes


# ---------- Caras y triángulos ----------

# Número de pieza suelta de cada vértice (los que están a menos de 1,25 mm se dan por soldados)
def components(part):
    keys = np.floor(part.p * WELD + 0.5).astype(np.int64)
    _, node = np.unique(keys, axis=0, return_inverse=True)
    node = node.reshape(-1)
    parent = list(range(int(node.max()) + 1))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b, c in node[part.i]:
        root = find(a)
        parent[find(b)] = root
        parent[find(c)] = root
    return np.array([find(i) for i in node])


# outward: cada pieza suelta se orienta hacia fuera, por el volumen con signo respecto al eje de la nave.
# Devuelve cuántos triángulos se han girado
def outward(part):
    piece = components(part)
    size = int(piece.max()) + 1
    middle = np.bincount(piece, part.p[:, 2], size) / np.maximum(1, np.bincount(piece, minlength=size))
    a, b, c = (part.p[part.i[:, k]] for k in range(3))
    owner = piece[part.i[:, 0]]
    arm = a - np.stack([np.zeros(len(a)), np.zeros(len(a)), middle[owner]], axis=1)
    volume = np.bincount(owner, np.einsum("ij,ij->i", np.cross(b - a, c - a), arm), size)
    turned = volume[owner] < 0
    part.i = np.where(turned[:, None], part.i[:, [0, 2, 1]], part.i)
    part.n = np.where(volume[piece][:, None] < 0, -part.n, part.n)
    return int(turned.sum())


# outward() falla con las piezas abiertas que no rodean el eje (tapa de popa, collares del ala, bocas de las tomas). Se
# corrigen mirando por dónde se ven: rayos desde los dos lados de cada pieza, y manda el que sale al aire libre.
# Devuelve cuántos triángulos se han girado
def face_open_side(parts, smallest):
    base = np.cumsum([0] + [len(q.p) for q in parts])
    tree = BVHTree.FromPolygons([tuple(v) for q in parts for v in q.p.tolist()],
                                [tuple(t) for q, k in zip(parts, base) for t in (q.i + k).tolist()])
    steps = np.arange(VIEW_RAYS)
    y = 1 - 2 * (steps + 0.5) / VIEW_RAYS
    ring = np.sqrt(1 - y * y)
    rays = np.stack([ring * np.cos(steps * 2.39996), y, ring * np.sin(steps * 2.39996)], axis=1)
    turned = 0
    for part in parts:
        piece = components(part)
        owner = piece[part.i[:, 0]]
        normal = _triangle_normals(part.p, part.i)
        size = np.linalg.norm(normal, axis=1)
        for k in np.unique(owner):
            own = np.nonzero(owner == k)[0]
            # láminas del casco sano con la normal al revés que su cara
            if np.einsum("ij,ij->i", normal[own], part.n[part.i[own]].mean(axis=1)).sum() < 0:
                part.n[piece == k] *= -1
            if size[own].sum() < 2 * smallest:
                continue
            seen = [0, 0]
            for t in own[np.argsort(-size[own], kind="stable")][::max(1, len(own) // VIEW_SAMPLES)][:VIEW_SAMPLES]:
                n = normal[t] / max(size[t], 1e-12)
                middle = part.p[part.i[t]].mean(axis=0)
                for ray in rays:
                    side = 1 if ray @ n > 0 else -1
                    if tree.ray_cast(Vector(middle + n * side * 0.003), Vector(ray))[0] is None:
                        seen[side < 0] += 1
            if seen[1] > 2 * seen[0] + 10:
                part.i[own] = part.i[own][:, [0, 2, 1]]
                part.n[piece == k] *= -1
                turned += len(own)
    return turned


def _bmesh_of(part):
    mesh = bmesh.new()
    keys = np.round(part.p, 6)
    _, first, where = np.unique(keys, axis=0, return_index=True, return_inverse=True)
    where = where.reshape(-1)
    verts = [mesh.verts.new(part.p[k]) for k in first]
    layer = mesh.loops.layers.uv.new("UV")
    layer2 = mesh.loops.layers.uv.new("UV2")
    for tri in part.i:
        corner = [int(where[k]) for k in tri]
        if len(set(corner)) < 3:
            continue
        try:
            face = mesh.faces.new([verts[k] for k in corner])
        except ValueError:   # el mismo triángulo dos veces
            continue
        for loop, k in zip(face.loops, tri):
            loop[layer].uv = part.uv1[k]
            if part.uv2 is not None:
                loop[layer2].uv = part.uv2[k]
    mesh.normal_update()
    return mesh


# De vuelta a Part. Normal lisa salvo en las aristas de más de angle
def _from_bmesh(mesh, part, angle):
    bmesh.ops.triangulate(mesh, faces=mesh.faces[:])
    mesh.normal_update()
    layer, layer2 = mesh.loops.layers.uv["UV"], mesh.loops.layers.uv["UV2"]
    p, n, uv1, uv2 = [], [], [], []
    limit = math.cos(angle)
    for face in mesh.faces:
        for loop in face.loops:
            around = [f for f in loop.vert.link_faces if f.normal.dot(face.normal) > limit]
            normal = sum((f.normal * f.calc_area() for f in around), Vector())
            p.append(tuple(loop.vert.co))
            n.append(tuple(normal.normalized() if normal.length > 1e-12 else face.normal))
            uv1.append(tuple(loop[layer].uv))
            uv2.append(tuple(loop[layer2].uv))
    mesh.free()
    data = np.concatenate([np.array(p), np.array(n), np.array(uv1), np.array(uv2)], axis=1)
    _, first, where = np.unique(np.round(data, 6), axis=0, return_index=True, return_inverse=True)
    data = data[first]
    return Part(part.name, part.material, data[:, :3], data[:, 3:6], data[:, 6:8],
                data[:, 8:] if part.uv2 is not None else None, where.reshape(-1, 3))


# Menos triángulos en piezas pequeñas y muy partidas (bocas de sustentación): en la chatarra no se aprecia su detalle
def lighten(part, ratio):
    mesh = _bmesh_of(part)
    data = bpy.data.meshes.new("Lighten")
    mesh.to_mesh(data)
    mesh.free()
    obj = bpy.data.objects.new("Lighten", data)
    bpy.context.scene.collection.objects.link(obj)
    modifier = obj.modifiers.new("Decimate", "DECIMATE")
    modifier.ratio = ratio
    evaluated = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh = bmesh.new()
    mesh.from_mesh(evaluated.to_mesh())
    bpy.data.objects.remove(obj)
    bpy.data.meshes.remove(data)
    return _from_bmesh(mesh, part, math.radians(40))


# Une los triángulos casi planos de la librea: conform() los vuelve a partir por la chapa
def flatten(part):
    mesh = _bmesh_of(part)
    bmesh.ops.dissolve_limit(mesh, angle_limit=math.radians(4), use_dissolve_boundaries=False, verts=mesh.verts[:],
                             edges=mesh.edges[:])
    return _from_bmesh(mesh, part, math.radians(40))


def edge_lengths(p, i):
    return np.stack([np.linalg.norm(p[i[:, a]] - p[i[:, b]], axis=1) for a, b in ((0, 1), (1, 2), (2, 0))], axis=1)


# dense: parte los triángulos hasta que ninguna arista pase de limit. Cada arista se parte una sola vez, sin grietas
def dense(part, limit):
    p, n, uv1, uv2, i = part.p, part.n, part.uv1, part.uv2, part.i
    for _ in range(12):
        long = edge_lengths(p, i) > limit
        count = long.sum(axis=1)
        if not count.any():
            break
        # gira cada triángulo para dejar las aristas largas en (a,b), o en (a,b) y (b,c)
        turn = np.zeros(len(i), dtype=np.int64)
        one, two = count == 1, count == 2
        turn[one] = np.argmax(long[one], axis=1)
        turn[two] = (np.argmin(long[two], axis=1) + 1) % 3
        order = (np.arange(3)[None, :] + turn[:, None]) % 3
        i = np.take_along_axis(i, order, axis=1)
        long = np.take_along_axis(long, order, axis=1)
        edges = np.sort(np.stack([i, np.roll(i, -1, axis=1)], axis=2), axis=2)
        cut, where = np.unique(edges[long], axis=0, return_inverse=True)
        mid = np.full(i.shape, -1, dtype=np.int64)
        mid[long] = len(p) + where.reshape(-1)
        p, n = (np.concatenate([v, (v[cut[:, 0]] + v[cut[:, 1]]) / 2]) for v in (p, n))
        uv1, uv2 = (None if v is None else np.concatenate([v, (v[cut[:, 0]] + v[cut[:, 1]]) / 2]) for v in (uv1, uv2))
        a, b, c = i.T
        m, q, r = mid.T
        three = count == 3
        pieces = [i[count == 0]]
        for mask, corners in ((one, ((a, m, c), (m, b, c))), (two, ((m, b, q), (a, m, q), (a, q, c))),
                              (three, ((a, m, r), (m, b, q), (r, q, c), (m, q, r)))):
            pieces += [np.stack([k[mask] for k in tri], axis=1) for tri in corners]
        i = np.concatenate(pieces)
    return Part(part.name, part.material, p, n, uv1, uv2, i)


def _triangle_normals(p, i):
    return np.cross(p[i[:, 1]] - p[i[:, 0]], p[i[:, 2]] - p[i[:, 0]])


# ---------- Librea y calcas ----------

# La librea y las calcas van a unos milímetros de la chapa. Dobladas por su cuenta se hundirían en los pliegues, porque
# sus triángulos no caen donde los de la chapa: aquí se recortan con los triángulos de la chapa sana y cada trozo sigue
# al suyo, así que van pegadas pase lo que pase. Devuelve la pieza doblada y qué parte de su superficie se ha pegado
def conform(table, part, skins, bent_skins):
    base = np.cumsum([0] + [len(s.p) for s in skins])
    sp = np.concatenate([s.p for s in skins])
    si = np.concatenate([s.i + k for s, k in zip(skins, base)])
    bp = np.concatenate([s.p for s in bent_skins])
    bn = np.concatenate([s.n for s in bent_skins])
    sn = _triangle_normals(sp, si)
    keep = np.linalg.norm(sn, axis=1) > 1e-10
    si, sn = si[keep], _unit(sn[keep])
    corners = sp[si]
    low, high = corners.min(axis=1), corners.max(axis=1)
    tree = BVHTree.FromPolygons([tuple(v) for v in sp], [tuple(t) for t in si.tolist()], epsilon=0.0)
    reach = 0.08
    out_p, out_n, out_uv1, out_uv2, out_s = [], [], [], [], []
    total = covered = 0.0
    for tri in part.i:
        a = part.p[tri]
        normal = np.cross(a[1] - a[0], a[2] - a[0])
        size = np.linalg.norm(normal)
        if size < 1e-10:
            continue
        normal /= size
        total += size / 2
        hit = tree.find_nearest(Vector(a.mean(axis=0)))
        if sn[hit[2]] @ normal < 0:   # boca abajo respecto a la chapa: se le da la vuelta
            tri = tri[[0, 2, 1]]
            a = a[[0, 2, 1]]
            normal = -normal
        near = np.nonzero(((low <= a.max(axis=0) + reach) & (high >= a.min(axis=0) - reach)).all(axis=1)
                          & (sn @ normal > 0.2))[0]
        u = _unit((a[1] - a[0])[None])[0]
        v = np.cross(normal, u)
        flat = np.stack([(a - a[0]) @ u, (a - a[0]) @ v], axis=1)
        own = np.linalg.inv(np.concatenate([flat.T, np.ones((1, 3))]))
        # triángulos de chapa vistos desde la calca: su sitio en el plano y su altura sobre él
        local = corners[near] - a[0]
        shapes = np.stack([local @ u, local @ v], axis=2)
        planes = np.linalg.inv(np.concatenate([shapes.transpose(0, 2, 1), np.ones((len(near), 1, 3))], axis=1))
        high_of = local @ normal
        for s, shape, under in zip(near, shapes, planes):
            polygon = _clip(flat, shape)
            if polygon is None:
                continue
            q = np.concatenate([polygon.T, np.ones((1, len(polygon)))])
            on_skin, on_own = (under @ q).T, (own @ q).T
            touch = on_skin @ corners[s]
            point = on_own @ a
            gap = (point - touch) @ sn[s]
            # con varias capas de chapa debajo, manda la más cercana
            centre = polygon.mean(axis=0)
            weights = planes @ np.array([centre[0], centre[1], 1.0])
            inside = (weights > -1e-6).all(axis=1)
            heights = np.abs(np.einsum("ij,ij->i", weights, high_of))
            own_height = abs(on_skin.mean(axis=0) @ ((corners[s] - a[0]) @ normal))
            if own_height > reach or own_height > heights[inside].min(initial=reach) + 0.0005:
                continue
            area = _area(polygon)
            covered += area
            bent_n = _unit(on_skin @ bn[si[s]])
            face = np.cross(bp[si[s][1]] - bp[si[s][0]], bp[si[s][2]] - bp[si[s][0]])
            face /= max(1e-12, np.linalg.norm(face))
            moved = on_skin @ bp[si[s]] + face * np.clip(gap, OVERLAY_LIFT, 0.02)[:, None]
            for k in range(1, len(polygon) - 1):
                for j in (0, k, k + 1):
                    out_p.append(moved[j])
                    out_n.append(bent_n[j])
                    out_s.append(point[j])
                    for source, target in ((part.uv1, out_uv1), (part.uv2, out_uv2)):
                        if source is not None:
                            target.append(on_own[j] @ source[tri])
    if not out_p:
        raise RuntimeError(f"{part.name}: no hay chapa debajo a la que pegarla")
    p = np.array(out_p)
    sane = np.array(out_s)
    result = Part(part.name, part.material, p, np.array(out_n), np.array(out_uv1) if out_uv1 else None,
                  np.array(out_uv2) if out_uv2 else None, np.arange(len(p)).reshape(-1, 3), sane, tear_weight(table, sane))
    return result, covered / total


def _area(polygon):
    x, y = polygon[:, 0], polygon[:, 1]
    return abs((x * np.roll(y, -1) - y * np.roll(x, -1)).sum()) / 2


# Recorte de un triángulo con otro, los dos en sentido antihorario (Sutherland-Hodgman). None si no se tocan
def _clip(subject, window):
    polygon = [tuple(q) for q in subject]
    for k in range(3):
        ax, ay = window[k]
        bx, by = window[(k + 1) % 3]

        def side(q):
            return (bx - ax) * (q[1] - ay) - (by - ay) * (q[0] - ax)

        out = []
        for j, q in enumerate(polygon):
            last = polygon[j - 1]
            sq, sl = side(q), side(last)
            if (sq >= 0) != (sl >= 0):
                t = sl / (sl - sq)
                out.append((last[0] + (q[0] - last[0]) * t, last[1] + (q[1] - last[1]) * t))
            if sq >= 0:
                out.append(q)
        polygon = out
        if len(polygon) < 3:
            return None
    polygon = np.array(polygon)
    return polygon if _area(polygon) > 1e-8 else None


# ---------- Tripas ----------

def _rng(seed):
    state = [seed]

    def between(a, b):
        state[0] = state[0] * 16807 % 2147483647
        return a + (b - a) * (state[0] / 2147483647)

    return between


# BoxGeometry de three.js con sus divisiones, girada y movida
def _box(size, segments, matrix):
    positions, normals, uvs, indices = [], [], [], []
    for axis in range(3):
        for sign in (-1.0, 1.0):
            ua, va = (axis + 1) % 3, (axis + 2) % 3
            start = len(positions)
            nu, nv = segments[ua], segments[va]
            for j in range(nv + 1):
                for i in range(nu + 1):
                    q = [0.0, 0.0, 0.0]
                    q[axis] = sign * size[axis] / 2
                    q[ua] = (i / nu - 0.5) * size[ua]
                    q[va] = (j / nv - 0.5) * size[va]
                    m = [0.0, 0.0, 0.0]
                    m[axis] = sign
                    positions.append(q)
                    normals.append(m)
                    uvs.append((i / nu, j / nv))
            for j in range(nv):
                for i in range(nu):
                    a = start + j * (nu + 1) + i
                    b, c, d = a + 1, a + nu + 2, a + nu + 1
                    indices += [(a, b, c), (a, c, d)] if sign > 0 else [(a, c, b), (a, d, c)]
    p = np.array(positions) @ matrix[:3, :3].T + matrix[:3, 3]
    return p, np.array(normals) @ matrix[:3, :3].T, np.array(uvs), np.array(indices)


def _from_soup(soup, scale=(1.0, 1.0, 1.0), move=(0.0, 0.0, 0.0)):
    p, n, uv = np.array(soup.positions), np.array(soup.normals), np.array(soup.uvs)
    n = _unit(n / np.array(scale))
    keys = np.concatenate([np.round(p, 9), np.round(n, 6), np.round(uv, 6)], axis=1)
    _, first, where = np.unique(keys, axis=0, return_index=True, return_inverse=True)
    return (p * np.array(scale) + np.array(move))[first], n[first], uv[first], where.reshape(-1, 3)


# guts(): 13 conductos, 6 cables sueltos por desgarro, 9 cajas, 7 cuadernas en el morro y 6 larguerillos en la raíz del
# ala rota, con el mismo azar que la maqueta. Sin doblar: se doblan luego como el casco
def guts(table):
    seed, half, level = table.guts
    r = _rng(seed)
    front = table.nose[0] - table.nose[1] * 0.55
    found = []

    def add(geometry, material):
        p, n, uv, i = geometry
        found.append(Part("Guts", material, p, n, uv, None, i))

    for k in range(13):
        x, y = r(-half, half), level + r(-0.12, 0.12)
        a, b = r(front, -0.4), r(0.4, 2.4)
        points = [(x + r(-0.07, 0.07), y + r(-0.05, 0.05), a + (b - a) * j / 6) for j in range(7)]
        add(_from_soup(g.tube(points, r(0.02, 0.055), 40, 8)), {1: COPPER, 2: SHEET}.get(k % 4, STEEL))
    for hx, hy, hz, hr in table.tears:
        for k in range(6):
            p = np.array([hx + r(-0.35, 0.35) * hr, hy, 0.0])
            p[2] = hz + r(-0.4, 0.4) * hr
            d = np.array([r(-0.5, 0.5), r(0.15, 0.55), r(-0.5, 0.5)]) * hr * 0.75
            points = [p + (0, -0.12, 0), p + d * 0.4, p + d * 0.8 + (r(-0.1, 0.1), 0.05, 0)]
            points.append(p + d + (r(-0.2, 0.2), -0.18, r(-0.2, 0.2)))
            add(_from_soup(g.tube([tuple(q) for q in points], r(0.009, 0.02), 20, 6)), RUBBER)
            found[-1].name = "Cable"
    for k in range(9):
        size = (r(0.14, 0.36), r(0.1, 0.2), r(0.18, 0.5))
        turn = g.euler_xyz((0.0, r(-0.3, 0.3), 0.0))
        move = g.translation((r(-half, half) * 0.85, level + r(-0.08, 0.1), r(front * 0.8, 2)))
        add(_box(size, (3, 3, 3), move @ turn), SHEET if k % 2 else RUBBER)
    for k in range(7):
        ring = g.torus(half * (0.55 + 0.07 * k), 0.022, 6, 20, math.pi * 1.15)
        add(_from_soup(ring, (1.0, 0.42, 1.0), (0.0, level - 0.02, front + 0.35 * k)), STEEL)
    for k in range(6):
        x, z = table.right_wing[0] - 0.25 + r(0, 0.3), table.tears[0][2] - 0.5 + k * 0.2
        length = r(0.35, 0.95)
        turn = g.euler_xyz((0.0, 0.0, r(-0.15, 0.35)))
        add(_box((length, 0.035, 0.05), (8, 1, 1), g.translation((x + length * 0.4, level - 0.06, z)) @ turn), STEEL)
    for part in found:   # los tubos y aros se cierran sobre sí mismos: la normal manda sobre el sentido
        face = _triangle_normals(part.p, part.i)
        wrong = np.einsum("ij,ij->i", face, part.n[part.i[:, 0]]) < 0
        part.i = np.where(wrong[:, None], part.i[:, [0, 2, 1]], part.i)
    return found


# La maqueta pone las tripas sin mirar la forma del casco, y en una nave plana parte de ellas queda por encima de la chapa.
# Se bajan (y se acercan al eje) hasta quedar 2 cm por debajo de la piel sana
def tuck_guts(parts, skins):
    base = np.cumsum([0] + [len(q.p) for q in skins])
    tree = BVHTree.FromPolygons([tuple(v) for q in skins for v in q.p.tolist()],
                                [tuple(t) for q, k in zip(skins, base) for t in (q.i + k).tolist()])

    def span(x, z):   # altura de la piel por arriba y por abajo
        top = tree.ray_cast(Vector((x, 9.0, z)), Vector((0.0, -1.0, 0.0)))[0]
        return None if top is None else (top.y, tree.ray_cast(Vector((x, -9.0, z)), Vector((0.0, 1.0, 0.0)))[0].y)

    for part in parts:
        if part.name == "Cable":
            continue
        limits = np.zeros((len(part.p), 2))
        for k, (x, y, z) in enumerate(part.p.tolist()):
            room = span(x, z)
            for _ in range(60):   # fuera de la planta de la nave: hacia el eje y hacia el centro hasta que haya casco
                if room is not None and room[0] - room[1] > 0.05:
                    break
                x *= 0.92
                z *= 0.995
                room = span(x, z)
            if room is None:
                raise RuntimeError("Hay tripas donde no hay casco")
            part.p[k, 0], part.p[k, 2] = x, z
            limits[k] = room
        over = np.maximum(0.0, part.p[:, 1] - (limits[:, 0] - 0.02))
        # baja lo mismo lo que está junto, para no aplastar los tubos
        near = np.linalg.norm(part.p[:, None] - part.p[None], axis=2) < 0.13
        part.p[:, 1] -= np.where(near, over[None], 0.0).max(axis=1)
        part.p[:, 1] = np.maximum(part.p[:, 1], limits[:, 1] + 0.01)


# ---------- Montaje ----------

def join(name, material, parts):
    base = np.cumsum([0] + [len(q.p) for q in parts])

    def stack(key):
        if all(getattr(q, key) is None for q in parts):
            return None
        return np.concatenate([np.zeros((len(q.p), 2)) if getattr(q, key) is None else getattr(q, key) for q in parts])

    return Part(name, material, np.concatenate([q.p for q in parts]), np.concatenate([q.n for q in parts]), stack("uv1"),
                stack("uv2"), np.concatenate([q.i + k for q, k in zip(parts, base)]),
                np.concatenate([q.sane for q in parts]), np.concatenate([q.tear for q in parts]))


class Wreck:
    def __init__(self):
        self.pieces = []       # (Part, clase): skin, part, glass, lights, overlay, livery, decal, skeleton, guts
        self.turned = 0        # triángulos girados hacia fuera
        self.reopened = 0      # y los que ha corregido después face_open_side()
        self.longest = 0.0     # arista más larga de la chapa, sin doblar
        self.coverage = {}     # parte de cada librea o calca que ha quedado pegada
        self.skins = []        # chapa sana, ya orientada y partida, y la misma doblada

    def of(self, *kinds):
        return [p for p, kind in self.pieces if kind in kinds]


# apart: piezas del casco sano que van en su propia malla (nombre → malla), porque el juego les cambia el material.
# merge: materiales que se juntan en otro casi igual (nombre → nombre), para no pasarse de mallas.
# lighter: piezas que se aligeran, con la parte de triángulos que se quedan.
# overlays: librea, calcas y chapas finas pegadas a la piel (clase overlay), como nombre de la pieza en el casco sano → nombre en el roto, y su clase
def build(table, healthy, overlays, lighter, apart, merge):
    wreck = Wreck()
    for part in healthy:
        part.material = merge.get(part.material, part.material)
    groups, lattice = {}, []
    laid = [q for q in healthy if q.name in overlays]
    body = [q for q in healthy if q.name not in overlays]
    wreck.turned = sum(outward(q) for q in body)
    wreck.reopened = face_open_side(body, table.smallest)
    for part in body:
        if part.name in lighter:
            part = lighten(part, lighter[part.name])
        skin = bool(SKIN_NAME.search(part.material))
        part = dense(part, SKIN_EDGE if skin else OTHER_EDGE)
        bent = bend(table, part)
        if skin:
            wreck.skins.append((part, bent))
            wreck.longest = max(wreck.longest, float(edge_lengths(part.p, part.i).max()))
        light = LIGHT_NAME.search(part.material)
        glass = GLASS_NAME.search(part.material)
        kind = "lights" if light else "glass" if glass else "skin" if skin else "part"
        material = LIGHTS if light else part.material
        name = apart.get(part.name, "Wreck_" + material.removeprefix("M_").removeprefix("Wreck"))
        groups.setdefault((name, material, kind), []).append(bent)
        if SKELETON_NAME.match(part.material):
            lattice.append(bend(table, part, SKELETON_INSET))
    for (name, material, kind), parts in groups.items():
        wreck.pieces.append((join(name, material, parts), kind))
    glued = {}
    for part in laid:
        name, kind = overlays[part.name]
        if kind == "livery":
            part = flatten(part)
        piece, wreck.coverage[part.name] = conform(table, part, *zip(*wreck.skins))
        glued.setdefault((name, piece.material, kind), []).append(piece)
    for (name, material, kind), parts in glued.items():
        wreck.pieces.append((join(name, material, parts), kind))
    if lattice:
        for part in lattice:
            part.uv2 = None
        wreck.pieces.append((join("Wreck_Skeleton", SKELETON, lattice), "skeleton"))
    inside = {}
    entrails = guts(table)
    if table.tuck:
        tuck_guts(entrails, [sane for sane, _ in wreck.skins])
    for part in entrails:
        inside.setdefault(part.material, []).append(bend(table, part))
    for material in GUTS_MATERIALS:
        if material in inside:
            # el casco puede tener ya su propia malla de acero, cobre o goma
            short = material.removeprefix("M_Wreck")
            taken = any(q.name == "Wreck_" + short for q, _ in wreck.pieces)
            wreck.pieces.append((join(("Wreck_Guts" if taken else "Wreck_") + short, material, inside[material]), "guts"))
    return wreck


# Puntos con los que la chatarra choca y descansa: los más salidos en muchas direcciones, sin las zonas rasgadas.
# Solo la chapa y lo que va fuera: ni tripas ni esqueleto
def extremes(wreck, directions):
    parts = wreck.of("skin", "part", "glass", "lights")
    p = np.concatenate([q.p for q in parts])
    p = p[np.concatenate([q.tear for q in parts]) < EXTREME_TEAR_LIMIT]
    chosen = []
    for k in range(directions):
        y = 1 - 2 * (k + 0.5) / directions
        a = k * 2.39996
        q = math.sqrt(1 - y * y)
        point = tuple(round(float(c), 4) for c in p[int(np.argmax(p @ np.array([q * math.cos(a), y, q * math.sin(a)])))])
        if point not in chosen:
            chosen.append(point)
    return chosen


# ---------- Comprobaciones ----------

def bounds(wreck):
    p = np.concatenate([q.p for q, _ in wreck.pieces])
    return p.min(axis=0), p.max(axis=0)


# Lo que tiene que tener la chatarra para exportarse
def check(table, wreck, fire, points):
    bad = []
    if not wreck.of("skeleton"):
        bad.append("falta el esqueleto")
    if {q.material for q in wreck.of("guts")} != set(GUTS_MATERIALS):
        bad.append("faltan tripas")
    if len(table.fire) != 4 or len(fire) != 4 or not np.isfinite(fire).all():
        bad.append(f"faltan focos del fuego: hay {len(fire)} y tienen que ser 4")
    if not EXTREME_COUNT[0] <= len(points) <= EXTREME_COUNT[1]:
        bad.append(f"faltan o sobran puntos extremos: hay {len(points)} (entre {EXTREME_COUNT[0]} y {EXTREME_COUNT[1]})")
    if wreck.longest > SKIN_EDGE + 1e-6:
        bad.append(f"aristas de {wreck.longest:.3f} m en la chapa")
    triangles = sum(len(q.i) for q, _ in wreck.pieces)
    loose = [f"{k} {v:.0%}" for k, v in wreck.coverage.items() if v < table.partly.get(k, GLUED)]
    if loose:
        bad.append("librea o calcas sin chapa debajo: " + ", ".join(loose))
    if triangles > MAX_TRIANGLES:
        bad.append(f"{triangles} triángulos (máximo {MAX_TRIANGLES})")
    if len(wreck.pieces) > MAX_MESHES:
        bad.append(f"{len(wreck.pieces)} mallas (máximo {MAX_MESHES})")
    for q, _ in wreck.pieces:
        if not (np.isfinite(q.p).all() and np.isfinite(q.n).all()):
            bad.append(f"{q.name}: valores no finitos")
    if bad:
        raise RuntimeError("Casco roto mal: " + "; ".join(bad))


# Lee el .glb exportado y comprueba que lo que recibirá el juego es lo que toca: mallas, materiales, posición sana en
# TEXCOORD_2 y 3, peso en COLOR_0, y que doblar la posición sana da la posición del vértice. Devuelve el error mayor (m)
def check_export(table, wreck, path):
    parts, attributes = read_glb(path)
    expected = {q.name: (q, kind) for q, kind in wreck.pieces}
    if {p.name for p in parts} != set(expected) or len(parts) != len(expected):
        raise RuntimeError("El .glb no lleva las mallas esperadas")
    worst = 0.0
    for part, raw in zip(parts, attributes):
        source, kind = expected[part.name]
        missing = {"NORMAL", "TEXCOORD_0", "TEXCOORD_1", "TEXCOORD_2", "TEXCOORD_3", "COLOR_0"} - set(raw)
        if missing or part.material != source.material or len(part.i) != len(source.i):
            raise RuntimeError(f"{part.name}: exportada mal ({missing}, {part.material}, {len(part.i)} triángulos)")
        sane = np.stack([raw["TEXCOORD_2"][:, 0], raw["TEXCOORD_2"][:, 1], raw["TEXCOORD_3"][:, 0]], axis=1).astype(np.float64)
        limits = np.abs(np.concatenate([part.p.min(0) - source.p.min(0), part.p.max(0) - source.p.max(0),
                                        sane.min(0) - source.sane.min(0), sane.max(0) - source.sane.max(0)])).max()
        if kind not in ("skeleton", "overlay", "livery", "decal"):
            limits = max(limits, np.abs(warp(table, sane) - part.p).max(),
                         0.1 * np.abs(tear_weight(table, sane) - raw["COLOR_0"][:, 0]).max())
        face = _unit(_triangle_normals(part.p, part.i))
        size = np.linalg.norm(_triangle_normals(part.p, part.i), axis=1)
        agree = np.einsum("ij,ij->i", face, _unit(part.n[part.i].mean(axis=1))) > 0
        share = (size * agree).sum() / size.sum()
        # los triángulos largos de lo que no es chapa se cruzan con el pliegue: sin doblar, coinciden todos
        if share < (0.8 if kind in ("part", "glass", "lights", "guts") else 0.97):
            raise RuntimeError(f"{part.name}: la normal no va con la cara en el {100 - share * 100:.1f} % de la superficie")
        worst = max(worst, float(limits))
    if worst > 0.001:
        raise RuntimeError(f"El .glb exportado se aparta {worst * 1000:.2f} mm de lo calculado")
    return worst


# ---------- Blender: materiales, mallas y exportación ----------

# Los materiales del casco sano, leídos de su .glb. Copias sin texturas para exportar (el juego ya las tiene cargadas con
# el casco sano: repetirlas serían PNG y memoria de más), con el color medio de la suya
def load_materials(path):
    before = set(bpy.data.materials)
    bpy.ops.import_scene.gltf(filepath=path)
    healthy = {m.name: m for m in bpy.data.materials if m not in before}
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj)
    return healthy


def principled(material):
    return next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")


# La primera imagen que alimenta una entrada, aunque haya nodos por medio
def _image_behind(socket):
    pending = [link.from_node for link in socket.links]
    while pending:
        node = pending.pop()
        if node.type == "TEX_IMAGE":
            return node.image
        pending += [link.from_node for s in node.inputs for link in s.links]
    return None


# Factor de color que multiplica a la textura (nodo Mix del importador)
def _factor_behind(socket):
    for link in socket.links:
        for s in link.from_node.inputs:
            if s.type == "RGBA" and not s.is_linked and link.from_node.type == "MIX":
                return np.array(s.default_value[:3])
    return np.ones(3)


def plain_material(name, source):
    target = bpy.data.materials.new(name)
    target.use_backface_culling = False
    b = principled(target)
    if source is None:
        color, rough, metal = OWN_MATERIALS[name]
        b.inputs["Base Color"].default_value = io.hex_color(color)
        b.inputs["Roughness"].default_value = rough
        b.inputs["Metallic"].default_value = metal
        return target
    s = principled(source)
    for key in ("Base Color", "Metallic", "Roughness", "Alpha", "Coat Weight", "Coat Roughness"):
        b.inputs[key].default_value = s.inputs[key].default_value
        image = _image_behind(s.inputs[key]) if s.inputs[key].is_linked else None
        if image is None:
            continue
        pixels = np.empty(len(image.pixels), dtype=np.float32)
        image.pixels.foreach_get(pixels)
        pixels = pixels.reshape(-1, image.channels).astype(np.float64)
        if key == "Base Color":
            c = pixels[:, :3]
            c = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
            b.inputs[key].default_value = (*np.round(c.mean(axis=0) * _factor_behind(s.inputs[key]), 4), 1.0)
        elif key in ("Metallic", "Roughness"):   # glTF: rugosidad en G y metal en B
            b.inputs[key].default_value = round(float(pixels[:, 1 if key == "Roughness" else 2].mean()), 3)
    if b.inputs["Alpha"].default_value < 1:
        target.surface_render_method = "BLENDED"
    return target


def to_blender(v):
    return np.stack([v[:, 0], -v[:, 2], v[:, 1]], axis=1)


def mesh_object(part, material, root, collection):
    mesh = bpy.data.meshes.new(part.name)
    count = len(part.i)
    mesh.vertices.add(len(part.p))
    mesh.vertices.foreach_set("co", to_blender(part.p).astype(np.float32).ravel())
    mesh.loops.add(count * 3)
    mesh.loops.foreach_set("vertex_index", part.i.astype(np.int32).ravel())
    mesh.polygons.add(count)
    mesh.polygons.foreach_set("loop_start", np.arange(0, count * 3, 3, dtype=np.int32))
    corner = part.i.ravel()
    zero = np.zeros((len(part.p), 2))
    # El exportador escribe la V como 1 − v: aquí va ya girada, para que en el .glb se LEA la coordenada sana.
    # Las UV 1 y 2 se leyeron del .glb del casco sano, así que también se giran
    sane_xy = part.sane[:, :2]
    sane_z = np.stack([part.sane[:, 2], np.zeros(len(part.p))], axis=1)
    for name, uv in (("UVMap", part.uv1), ("UV2", part.uv2), ("SaneXY", sane_xy), ("SaneZ", sane_z)):
        uv = zero if uv is None else uv
        layer = mesh.uv_layers.new(name=name, do_init=False)
        layer.data.foreach_set("uv", np.stack([uv[:, 0], 1.0 - uv[:, 1]], axis=1)[corner].astype(np.float32).ravel())
    color = np.zeros((len(part.p), 4), dtype=np.float32)
    color[:, 0] = part.tear
    color[:, 3] = 1.0
    layer = mesh.color_attributes.new(name="Tear", type="FLOAT_COLOR", domain="POINT")
    layer.data.foreach_set("color", color.ravel())
    mesh.color_attributes.active_color = layer
    mesh.update(calc_edges=True)
    mesh.normals_split_custom_set_from_vertices(to_blender(part.n).astype(np.float32).tolist())
    mesh.materials.append(material)
    obj = bpy.data.objects.new(part.name, mesh)
    collection.objects.link(obj)
    obj.parent = root
    return obj


def drop_degenerate(part):
    size = np.linalg.norm(_triangle_normals(part.p, part.i), axis=1)
    part.i = part.i[size > 1e-10]


def export(path, root_name, wreck, healthy_materials):
    collection = bpy.context.scene.collection
    root = bpy.data.objects.new(root_name, None)
    collection.objects.link(root)
    # los nombres quedan libres para los materiales que se exportan
    for name, material in healthy_materials.items():
        material.name = "Healthy_" + name
    made = {}
    for part, _ in wreck.pieces:
        if part.material not in made:
            made[part.material] = plain_material(part.material, healthy_materials.get(part.material))
        mesh_object(part, made[part.material], root, collection)
    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = root
    root.select_set(True)
    for child in root.children_recursive:
        child.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=path, export_format="GLB", use_selection=True, export_yup=True, export_apply=True, export_normals=True,
        export_tangents=False, export_materials="EXPORT", export_image_format="AUTO", export_cameras=False,
        export_lights=False, export_animations=False, export_vertex_color="ACTIVE", export_all_vertex_colors=False)
    return root


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def _r4(v):
    return [round(float(c), 4) + 0.0 for c in v]


# Sin fecha: dos ejecuciones dan el mismo archivo
def write_manifest(path, glb, source, root_name, table, wreck, fire, points, groups):
    low, high = bounds(wreck)
    manifest = {
        "blender": bpy.app.version_string,
        "root": root_name,
        "source": {"file": os.path.basename(source), "sha256": sha256(source)},
        "sha256": sha256(glb),
        "triangles": sum(len(q.i) for q, _ in wreck.pieces),
        "bounds": {"min": _r4(low), "max": _r4(high)},
        "channels": {"sanePosition": ["TEXCOORD_2.x", "TEXCOORD_2.y", "TEXCOORD_3.x"], "tearWeight": "COLOR_0.r"},
        "meshes": [{"name": q.name, "material": q.material, "kind": kind, "triangles": len(q.i)} for q, kind in wreck.pieces],
        "materials": sorted({q.material for q, _ in wreck.pieces}),
        **groups,
        "tears": [{"center": _r4(t[:3]), "radius": t[3]} for t in table.tears],
        "fire": [_r4(f) for f in fire],
        "extremes": [_r4(p) for p in points],
    }
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
        f.write("\n")
    return manifest


# Todo seguido: de un casco sano a su .glb roto. Devuelve la chatarra, el manifiesto y los materiales sanos
def make(table, source, glb, manifest_path, root_name, overlays, groups, lighter, apart, merge):
    healthy, _ = read_glb(source)
    absent = [n for n in overlays if n not in {p.name for p in healthy}]
    if absent:
        raise RuntimeError("Faltan en el casco sano: " + ", ".join(absent))
    wreck = build(table, healthy, overlays, lighter, apart, merge)
    for part, _ in wreck.pieces:
        drop_degenerate(part)
    fire = warp(table, np.array(table.fire, dtype=np.float64).reshape(-1, 3)) if table.fire else np.zeros((0, 3))
    points = extremes(wreck, table.directions)
    check(table, wreck, fire, points)
    materials = load_materials(source)
    export(glb, root_name, wreck, materials)
    error = check_export(table, wreck, glb)
    manifest = write_manifest(manifest_path, glb, source, root_name, table, wreck, fire, points, groups)
    return wreck, manifest, materials, error


# ---------- Capturas ----------

# Material quemado aproximado, solo para las capturas: burnt() de la maqueta traducido a OSL. No se exporta: el del juego
# es un shader de Godot (spec 4.4)
BURNT_OSL = """
float w3(point q){point p=q*.3183099+.1;p=p-point(floor(p[0]),floor(p[1]),floor(p[2]));p*=17.;float v=p[0]*p[1]*p[2]*(p[0]+p[1]+p[2]);return v-floor(v);}
float wn(point x){point i=point(floor(x[0]),floor(x[1]),floor(x[2]));vector f=x-i;f=f*f*(3.-2.*f);
 return mix(mix(mix(w3(i),w3(i+vector(1,0,0)),f[0]),mix(w3(i+vector(0,1,0)),w3(i+vector(1,1,0)),f[0]),f[1]),
            mix(mix(w3(i+vector(0,0,1)),w3(i+vector(1,0,1)),f[0]),mix(w3(i+vector(0,1,1)),w3(i+vector(1,1,1)),f[0]),f[1]),f[2]);}
float wf(point p){return wn(p)*.5+wn(p*2.1+3.)*.27+wn(p*4.3+7.)*.15+wn(p*9.1+1.)*.08;}
shader burnt(int Tears=0,int Ribs=0,int Glass=0,color Base=0.5,float Rough=0.5,float Metal=0,float Opacity=1,
 vector SaneXY=0,vector SaneZ=0,float Tear=0,
 output color Color=0,output float Roughness=0,output float Metallic=0,output float Coat=0,output float Alpha=1,output color Glow=0){
 point O=point(SaneXY[0],1.-SaneXY[1],SaneZ[0]);
 float n=wf(O*1.35+4.),n2=wf(O*3.3+11.),nf=wn(O*26.),bE=0.;
 color c=Base;Alpha=Opacity;
 if(Ribs){float gz=abs(O[2]*2.9-floor(O[2]*2.9)-.5),gx=abs(O[0]*2.6-floor(O[0]*2.6)-.5);if(max(step(.40,gz),step(.42,gx))<.5)Alpha=0;}
 if(Tears){float h=Tear+(wf(point(O[0]*2.6,O[1]*2.6,O[2]*1.7)+20.)-.5)*2.1*(.25+min(1.,Tear*1.6))+(wn(O*11.)-.5)*.2;
  if(h>.62)Alpha=0;bE=smoothstep(.40,.62,h);}
 if(Glass&&w3(point(floor(O[0]*2.6),floor(O[1]*2.6),floor(O[2]*2.6)))>.62&&n>.45)Alpha=0;
 float tail=smoothstep(-.4,2.4,O[2])*.20+(1.-smoothstep(-3.2,-1.4,O[2]))*.20;
 float bB=max(smoothstep(.44,.60,n+tail*.8+Tear*.24),bE*.9);
 float bM=smoothstep(.74,.80,wn(point(O[0]*27.,O[1]*27.,O[2]*4.8))+Tear*.08)*smoothstep(.45,.6,n2)*(1.-bB*.8);
 color soot=mix(color(.006,.0055,.006),color(.030,.026,.023),smoothstep(.35,.75,n2));
 soot=mix(soot,color(.085,.077,.072),smoothstep(.62,.85,wf(O*2.1+31.))*.45);
 float ed=smoothstep(.05,.45,bB)*(1.-smoothstep(.45,.95,bB));
 c*=1.-.45*n2;c=mix(c,color(.16,.062,.024),ed*.55);c=mix(c,soot,bB*.97);c=mix(c,color(.33,.32,.31)*(.7+.5*nf),bM*.7);
 if(Tears)c=mix(c,color(.34,.31,.29),smoothstep(.72,.95,bE)*.7);
 if(backfacing())c=color(.022,.020,.019)*(.6+n2);
 Color=c;Roughness=mix(mix(mix(Rough,.5,.5),.93,bB),.34,bM);Metallic=mix(Metal*(1.-bB*.8),.95,bM);
 Coat=(1.-bB)*(1.-bM)*.5;
 if(Tears)Glow=color(1.9,.42,.055)*.42*smoothstep(.86,1.,bE)*smoothstep(.45,.7,wf(O*1.9+60.))*1.1;
 if(Ribs)Glow=color(1.9,.42,.055)*.42*smoothstep(.5,.8,wf(O*1.7+2.))*smoothstep(.1,.6,Tear)*.13;
}
"""


def preview_material(name, healthy, script, kind):
    source = healthy.get(name)
    material = source.copy() if source else plain_material(name, None)
    material.name = "Preview_" + name
    nodes, links = material.node_tree.nodes, material.node_tree.links
    b = principled(material)
    osl = nodes.new("ShaderNodeScript")
    osl.mode = "INTERNAL"
    osl.script = script
    osl.update()
    for key, on in (("Tears", kind in ("skin", "overlay", "livery", "decal")), ("Ribs", kind == "skeleton"), ("Glass", kind == "glass")):
        osl.inputs[key].default_value = int(on)
    for key, target in (("Base", "Base Color"), ("Rough", "Roughness"), ("Metal", "Metallic"), ("Opacity", "Alpha")):
        socket = b.inputs[target]
        if socket.is_linked:
            links.new(socket.links[0].from_socket, osl.inputs[key])
        else:
            osl.inputs[key].default_value = socket.default_value
    # la chatarra vuelve del .glb: las capas de UV se llaman como las pone el importador
    for key, layer in (("SaneXY", "UVMap.002"), ("SaneZ", "UVMap.003")):
        uv = nodes.new("ShaderNodeUVMap")
        uv.uv_map = layer
        links.new(uv.outputs[0], osl.inputs[key])
    tear = nodes.new("ShaderNodeAttribute")
    tear.attribute_name = "Color"
    split = nodes.new("ShaderNodeSeparateColor")
    links.new(tear.outputs["Color"], split.inputs[0])
    links.new(split.outputs[0], osl.inputs["Tear"])
    for key, target in (("Color", "Base Color"), ("Roughness", "Roughness"), ("Metallic", "Metallic"),
                        ("Coat", "Coat Weight"), ("Alpha", "Alpha"), ("Glow", "Emission Color")):
        links.new(osl.outputs[key], b.inputs[target])
    b.inputs["Emission Strength"].default_value = 0.0 if kind == "lights" else 1.0
    return material


# Cómo descansa la chatarra en un suelo plano, para las capturas: la cara de la envolvente de los puntos extremos que
# queda bajo el centro y es más horizontal. Devuelve la matriz (ejes del juego) que la apoya en y = 0
def rest_pose(points):
    p = np.array(points, dtype=np.float64)
    centre = np.array([0.0, 0.1, 0.4])
    best = None
    for a in range(len(p)):
        for b in range(a + 1, len(p)):
            for c in range(b + 1, len(p)):
                n = np.cross(p[b] - p[a], p[c] - p[a])
                size = np.linalg.norm(n)
                if size < 1e-6:
                    continue
                n = n / size if n[1] > 0 else -n / size
                if n[1] < 0.8 or (best and n[1] <= best[0]) or ((p - p[a]) @ n < -1e-4).any():
                    continue
                foot = centre - n * ((centre - p[a]) @ n)
                sides = [np.cross(p[j] - p[i], foot - p[i]) @ n for i, j in ((a, b), (b, c), (c, a))]
                if min(sides) >= 0 or max(sides) <= 0:
                    best = (n[1], n, (p[a] @ n))
    if best is None:
        raise RuntimeError("La chatarra no se apoya de panza")
    _, n, level = best
    side = _unit(np.cross(n, [0.0, 0.0, 1.0])[None])[0]
    pose = np.identity(4)
    pose[:3, :3] = np.stack([side, n, np.cross(side, n)])
    pose[1, 3] = -level
    return pose


# shots: (nombre, ojo, objetivo, campo de visión, con calcas), en ejes del juego. Se mira el .glb exportado, no lo de
# memoria. decal_material(nombre) da el dibujo de prueba de cada calca
def render_previews(glb, wreck, points, healthy, environment, folder, prefix, shots, decal_material):
    kinds = {q.name: (q.material, kind) for q, kind in wreck.pieces}
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj)
    bpy.ops.import_scene.gltf(filepath=glb)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.shading_system = True
    scene.cycles.samples = 48
    scene.cycles.seed = 0
    scene.cycles.use_denoising = True
    scene.cycles.transparent_max_bounces = 32
    scene.view_settings.view_transform = "Filmic"
    script = bpy.data.texts.new("burnt.osl")
    script.write(BURNT_OSL)
    made, decals = {}, []
    for obj in [o for o in bpy.data.objects if o.type == "MESH"]:
        name, kind = kinds[obj.name]
        if kind == "decal":
            decals.append(obj)
            healthy = {**healthy, obj.name: decal_material(obj.name)}
            name = obj.name
        if name not in made:
            made[name] = preview_material(name, healthy, script, kind)
        obj.data.materials[0] = made[name]
    collection = scene.collection
    root = io.empty("PreviewRoot", None, collection, rotation=(math.pi / 2, 0.0, 0.0))
    turn = np.array([[1.0, 0, 0, 0], [0, 0, -1.0, 0], [0, 1.0, 0, 0], [0, 0, 0, 1.0]])   # del juego a Blender
    ship = next(o for o in bpy.data.objects if o.type == "EMPTY" and o.children and o.name != "PreviewRoot")
    ship.matrix_world = Matrix((turn @ rest_pose(points) @ turn.T).tolist())
    ground = bpy.data.materials.new("PreviewGround")
    principled(ground).inputs["Base Color"].default_value = (0.11, 0.115, 0.125, 1.0)
    principled(ground).inputs["Roughness"].default_value = 0.8
    io.mesh_object("PreviewGround", g.plane(60.0, 60.0), ground, root, collection, g.euler_xyz((-math.pi / 2, 0.0, 0.0)))
    white = (1.0, 1.0, 1.0)
    io.preview_world(scene, environment, io.hex_color(0xB0B8C8)[:3], io.hex_color(0x403C38)[:3], 2.6, white, 0.5, (0.09, 0.10, 0.12, 1.0))
    for source, color, strength in (((4, 10, -5), 0xFFF1E0, 5.0), ((-6, 2.5, 9), 0xFF9D50, 1.6), ((8, 3, 2), 0x9FB4FF, 2.6)):
        light = io.preview_light_sun(collection, root, source, (0, 0, 0), strength)
        light.data.color = io.hex_color(color)[:3]
    paths = []
    for name, eye, target, fov, with_decals in shots:
        for obj in decals:
            obj.hide_render = not with_decals
        paths.append(os.path.join(folder, f"{prefix}_{name}.png"))
        io.render_preview(scene, collection, root, paths[-1], eye, target, fov)
    return paths


# Encuadres de las capturas, los mismos para las tres naves: nombre, ojo, objetivo, campo de visión y si van las calcas
SHOTS = [("tq", (5.6, 3.9, -6.4), (0.1, 0.65, 0.2), 32, False), ("rear", (3.6, 3.3, 8.4), (0.2, 0.7, 0.4), 32, False),
         ("top", (0.2, 12.0, 0.31), (0.2, 0.0, 0.3), 34, False), ("side", (9.5, 1.7, 0.2), (0.0, 0.8, 0.2), 30, False),
         ("livery", (-5.2, 4.6, -4.6), (0.1, 0.6, 0.1), 34, True)]


# El programa entero de una nave. hull: el módulo de su casco sano (rutas y dibujo de prueba de las calcas), que no se
# construye. decal_sizes: principio del nombre de la calca → ancho y alto de su dibujo. paint: materiales de pintura de
# muestra para las capturas, si la del .glb es una máscara neutra
def run(hull, name, root_name, table, overlays, groups, lighter, decal_sizes, apart=None, merge=None, paint=None):
    out = hull.parse_out()
    source = os.path.join(hull.ASSETS, f"{name}.glb")
    glb = os.path.join(hull.ASSETS, f"{name}_wreck.glb")
    io.clear_file()
    made, manifest, materials, error = make(table, source, glb, glb.replace(".glb", ".manifest.json"), root_name, overlays,
                                            groups, lighter, apart or {}, merge or {})
    print(f"[Wreck] {name}: {manifest['triangles']} triángulos en {len(manifest['meshes'])} mallas · "
          f"{os.path.getsize(glb)} bytes")
    for mesh in manifest["meshes"]:
        print(f"[Wreck]   {mesh['name']}: {mesh['material']}, {mesh['kind']}, {mesh['triangles']}")
    print(f"[Wreck] Caja {manifest['bounds']['min']} → {manifest['bounds']['max']} · arista más larga {made.longest:.4f} m")
    print(f"[Wreck] {made.turned} triángulos girados hacia fuera, {made.reopened} corregidos por su lado visible · "
          f".glb leído: error máximo {error * 1000:.3f} mm")
    print("[Wreck] Librea y calcas pegadas: " + ", ".join(f"{k} {v:.0%}" for k, v in made.coverage.items()))
    print(f"[Wreck] Focos {manifest['fire']} · {len(manifest['extremes'])} puntos extremos")
    print(f"[Wreck] sha256 {manifest['sha256']}")
    if "--no-previews" in sys.argv:
        return
    if paint:
        materials.update(paint(SimpleNamespace(folder=os.path.join(out, "textures", f"{name}_wreck"))))

    def decal_material(decal):
        return hull.test_decal_material(decal, *next(v for k, v in decal_sizes.items() if decal.startswith(k)))

    render_previews(glb, made, manifest["extremes"], materials, os.path.join(hull.COCKPIT_ASSETS, "cockpit_blade_env.png"),
                    os.path.join(out, "previews"), f"{name}_wreck", SHOTS, decal_material)
