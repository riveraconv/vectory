# Túnel de paneles, variante C (spec docs/circuito-tunel.md, 3). Traducción de buildModule(2) y buildMouth() de
# designs/circuito-tunel.html: mismo perfil (PR, NR, UU), mismas piezas, mismos números y mismo orden.
#
# Uso: blender -b --factory-startup --python art/blender/tunnel_panels.py -- --out art/blender/out
# El .blend se regenera cada vez: todo vive en este script. Deja en assets/tunnels/ el .glb y su manifiesto, y en
# <out>/ el .blend y las capturas.
#
# Coordenadas de las piezas (3.3): x lateral (+x a la derecha de la marcha), y altura sobre la pista, z avance a lo
# largo de s. Godot no las coloca con un transform: lee sus vértices y los dobla por el marco de la pista.
import datetime
import hashlib
import json
import math
import os
import struct
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import bpy  # noqa: E402
from mathutils import Matrix, Quaternion, Vector  # noqa: E402

from lib import blender_io as io  # noqa: E402
from lib import geometry as g  # noqa: E402
from lib.textures import strip_png_text  # noqa: E402

REPO = os.path.dirname(os.path.dirname(HERE))
ASSETS = os.path.join(REPO, "assets", "tunnels")
NAME = "tunnel_panels"

# ---------- Perfil (3.4): superelipse |x/W|³ + |y/H|³ = 1, del suelo derecho (u = 0) al izquierdo (u = 1) ----------

TW = 12.0          # medio ancho de la pista de la maqueta (24 m): Godot escala la x a la pista real (4.1)
W = TW + 2.0       # 14 m
H = 11.0
NP = 41
MODULE = 8.0
MOUTH = 1.6
ZS = [0.0, 2.0, 4.0, 6.0, 8.0]


def _sign(v):
    return (v > 0) - (v < 0)


def _profile():
    pr, uu = [], []
    acc = 0.0
    for i in range(NP):
        a = math.pi * i / (NP - 1)
        c, s = math.cos(a), math.sin(a)
        pr.append((W * _sign(c) * abs(c) ** (2 / 3), H * s ** (2 / 3)))
        if i:
            acc += math.dist(pr[i], pr[i - 1])
        uu.append(acc)
    uu = [x / acc for x in uu]
    nr = []
    for i in range(NP):
        a, b = pr[max(0, i - 1)], pr[min(NP - 1, i + 1)]
        tx, ty = b[0] - a[0], b[1] - a[1]
        ln = math.hypot(tx, ty)
        tx, ty = tx / ln, ty / ln
        n = (-ty, tx)
        # La normal que apunta hacia (0, 0,45·H)
        if n[0] * (0 - pr[i][0]) + n[1] * (H * 0.45 - pr[i][1]) < 0:
            n = (-n[0], -n[1])
        nr.append(n)
    return pr, nr, uu, acc


PR, NR, UU, PERIM = _profile()


def at_u(u):
    i = 1
    while i < NP - 1 and UU[i] < u:
        i += 1
    k = (u - UU[i - 1]) / (UU[i] - UU[i - 1])
    p = (PR[i - 1][0] + (PR[i][0] - PR[i - 1][0]) * k, PR[i - 1][1] + (PR[i][1] - PR[i - 1][1]) * k)
    nx = NR[i - 1][0] + (NR[i][0] - NR[i - 1][0]) * k
    ny = NR[i - 1][1] + (NR[i][1] - NR[i - 1][1]) * k
    ln = math.hypot(nx, ny)
    tx, ty = PR[i][0] - PR[i - 1][0], PR[i][1] - PR[i - 1][1]
    lt = math.hypot(tx, ty)
    return p, (nx / ln, ny / ln), (tx / lt, ty / lt)


# ---------- Piezas: la clase Piece de la maqueta ----------

class Piece:
    def __init__(self):
        self.p = []   # (x, y, z)
        self.u = []
        self.i = []   # índices, de tres en tres

    def v(self, x, y, z, u):
        self.p.append((x, y, z))
        self.u.append(u)
        return len(self.p) - 1

    # Rejilla: columnas = funciones (z) → (x, y, u); une fila con fila
    def grid(self, cols, zs):
        base, nc = len(self.p), len(cols)
        for z in zs:
            for c in cols:
                q = c(z)
                self.v(q[0], q[1], z, q[2])
        for r in range(len(zs) - 1):
            for c in range(nc - 1):
                a = base + r * nc + c
                b, d = a + 1, a + nc
                e = d + 1
                self.i += [a, d, b, b, d, e]


def _col(x, y, u):
    return lambda z: (x, y, u)


# Banda en anillo a lo largo del perfil, metida hacia dentro `off` m, de z0 a z1
def ring(pc, z0, z1, off, first=0, last=NP - 1):
    cols = [_col(PR[i][0] + NR[i][0] * off, PR[i][1] + NR[i][1] * off, UU[i]) for i in range(first, last + 1)]
    pc.grid(cols, [z0, z1])


# Carril a lo largo, centrado en u, ancho w, metido `off`
def rail(pc, u, w, off, zs=ZS):
    p, n, t = at_u(u)
    a = (p[0] - t[0] * w / 2 + n[0] * off, p[1] - t[1] * w / 2 + n[1] * off)
    b = (p[0] + t[0] * w / 2 + n[0] * off, p[1] + t[1] * w / 2 + n[1] * off)
    pc.grid([_col(a[0], a[1], u), _col(b[0], b[1], u)], zs)


# Relieve (no está en la maqueta: lo pidió el usuario al validar la etapa 2). Secciones como listas de
# (desplazamiento, metido hacia dentro), en m, de un borde al otro: resalte con los cantos en bisel.
RIB = [(-0.08, 0.005), (-0.05, 0.08), (0.05, 0.08), (0.08, 0.005)]          # juntas: 16 cm de base, 8 cm de alto
STRIP_HALF = 0.7                                                            # franja de 1,4 m…
STRIP_OFF = 0.03                                                            # …casi a ras del tubo
LIP = [(0.7, STRIP_OFF), (0.7, 0.16), (0.85, 0.16), (0.95, 0.005)]          # reborde de la franja, de dentro a fuera


# Resalte en anillo a lo largo del perfil, centrado en z0 + 0,08 (sección: (dz, metido))
def ring_rib(pc, z0, section=RIB):
    base = len(pc.p)
    for dz, off in section:
        for i in range(NP):
            pc.v(PR[i][0] + NR[i][0] * off, PR[i][1] + NR[i][1] * off, z0 - section[0][0] + dz, UU[i])
    for r in range(len(section) - 1):
        for c in range(NP - 1):
            a = base + r * NP + c
            b, d = a + 1, a + NP
            e = d + 1
            pc.i += [a, d, b, b, d, e]


# Resalte a lo largo del módulo, centrado en u (sección: (desplazamiento por el perfil, metido)); cada columna con su u
def rail_rib(pc, u, section, zs=ZS):
    # Cada columna, sobre el perfil en su propia u (así sigue la curva y no se sale del tubo) y metida por su normal
    cols = []
    for dt, off in section:
        p, n, _ = at_u(u + dt / PERIM)
        cols.append(_col(p[0] + n[0] * off, p[1] + n[1] * off, u + dt / PERIM))
    pc.grid(cols, zs)


def shell(pc):
    pc.grid([_col(PR[i][0], PR[i][1], UU[i]) for i in range(NP)], ZS)
    # Repisa de suelo entre la barrera (12 m) y la pared (14 m)
    pc.grid([_col(TW, 0.01, 0.0), _col(W, 0.01, 0.0)], ZS)
    pc.grid([_col(-W, 0.01, 1.0), _col(-TW, 0.01, 1.0)], ZS)


# buildModule(2): tubo, juntas, franja del techo y piel exterior
def build_module():
    k = {"M_TunnelShell": Piece(), "M_TunnelSeam": Piece(), "M_TunnelStrip": Piece(), "M_TunnelOuter": Piece()}
    shell(k["M_TunnelShell"])
    for z0 in (0.0, 2.0, 4.0, 6.0):
        ring(k["M_TunnelOuter"], z0, z0 + 2.0, -0.35)
    # Juntas en resalte: anillos al principio y a mitad del módulo (dentro de z 0…8) y cuatro a lo largo
    ring_rib(k["M_TunnelSeam"], 0.0)
    ring_rib(k["M_TunnelSeam"], 4.0)
    for u in (1 / 6, 2 / 6, 4 / 6, 5 / 6):
        rail_rib(k["M_TunnelSeam"], u, RIB)
    # Franja del techo hundida entre dos rebordes del tubo (llevan su brillo, como el resto del tubo junto a la franja)
    rail(k["M_TunnelStrip"], 0.5, STRIP_HALF * 2, STRIP_OFF)
    rail_rib(k["M_TunnelShell"], 0.5, LIP)
    rail_rib(k["M_TunnelShell"], 0.5, [(-dt, off) for dt, off in reversed(LIP)])
    return k


# buildMouth: marco de 1,6 m, 1,2 m por fuera y 0,6 m hacia dentro; borde naranja en la cara frontal.
# front = z de la cara frontal: 0 en la de entrada (mira a quien llega), 1,6 en la de salida (mira a quien sale)
def build_mouth(front):
    fr, ed = Piece(), Piece()
    z_front, z_back = front, (0.0 if front else MOUTH)

    def outer(i):
        return PR[i][0] - NR[i][0] * 1.2, PR[i][1] - NR[i][1] * 1.2

    def inner(i):
        return PR[i][0] + NR[i][0] * 0.6, PR[i][1] + NR[i][1] * 0.6

    def face(z):
        base = len(fr.p)
        for i in range(NP):
            o, n = outer(i), inner(i)
            fr.v(o[0], o[1], z, UU[i])
            fr.v(n[0], n[1], z, UU[i])
        for i in range(NP - 1):
            a = base + 2 * i
            fr.i += [a, a + 1, a + 2, a + 1, a + 3, a + 2]

    face(z_front)
    face(z_back)
    fr.grid([_col(*outer(i), UU[i]) for i in range(NP)], [0.0, MOUTH])
    fr.grid([_col(*inner(i), UU[i]) for i in range(NP)], [0.0, MOUTH])
    zz = z_front + (0.02 if front else -0.02)
    for o0, o1 in ((0.65, 0.35), (-1.1, -0.8)):
        base = len(ed.p)
        for i in range(NP):
            ed.v(PR[i][0] + NR[i][0] * o0, PR[i][1] + NR[i][1] * o0, zz, UU[i])
            ed.v(PR[i][0] + NR[i][0] * o1, PR[i][1] + NR[i][1] * o1, zz, UU[i])
        for i in range(NP - 1):
            a = base + 2 * i
            ed.i += [a, a + 1, a + 2, a + 1, a + 3, a + 2]
    return {"M_TunnelFrame": fr, "M_TunnelEdge": ed}


# ---------- Contrato con Godot (3.6) ----------

PIECES = {
    "TunnelModule": ["M_TunnelShell", "M_TunnelSeam", "M_TunnelStrip", "M_TunnelOuter"],
    "TunnelMouthIn": ["M_TunnelFrame", "M_TunnelEdge"],
    "TunnelMouthOut": ["M_TunnelFrame", "M_TunnelEdge"],
}
MATERIALS = ["M_TunnelShell", "M_TunnelSeam", "M_TunnelStrip", "M_TunnelOuter", "M_TunnelFrame", "M_TunnelEdge"]

# Solo para las capturas (3.7): colores provisionales para distinguir piezas (lineales de Blender)
PREVIEW = {
    "M_TunnelShell": ((0.30, 0.34, 0.42), 0.0),
    "M_TunnelSeam": ((0.10, 0.25, 1.00), 1.5),
    "M_TunnelStrip": ((0.10, 0.90, 1.00), 3.0),
    "M_TunnelOuter": ((0.12, 0.13, 0.16), 0.0),
    "M_TunnelFrame": ((0.55, 0.58, 0.66), 0.0),
    "M_TunnelEdge": ((1.00, 0.30, 0.03), 1.2),
}


def parse_out():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "--out" in args:
        path = args[args.index("--out") + 1]
        return path if os.path.isabs(path) else os.path.join(REPO, path)
    return os.path.join(HERE, "out")


def make_materials():
    mats = {}
    for name in MATERIALS:
        mat = bpy.data.materials.new(name)
        mat.use_backface_culling = False   # caras por los dos lados (glTF doubleSided)
        mats[name] = mat
    return mats


# Un objeto por pieza, una ranura de material por superficie. UV.x = u y UV.y = y / 11; el exportador de glTF da la
# vuelta a la v (v → 1 − v), así que en Blender se guarda 1 − y / 11 para que en Godot llegue y / 11
def piece_object(name, surfaces, mats, parent, collection):
    verts, faces, uvs, face_mats = [], [], [], []
    for slot, (mat_name, pc) in enumerate(surfaces.items()):
        base = len(verts)
        verts += pc.p
        for t in range(0, len(pc.i), 3):
            tri = [pc.i[t] + base, pc.i[t + 1] + base, pc.i[t + 2] + base]
            faces.append(tri)
            face_mats.append(slot)
            for j in tri:
                uvs += [pc.u[j - base], 1.0 - verts[j][1] / H]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.uv_layers.new(name="UVMap").data.foreach_set("uv", uvs)
    for mat_name in surfaces:
        mesh.materials.append(mats[mat_name])
    mesh.polygons.foreach_set("material_index", face_mats)
    mesh.polygons.foreach_set("use_smooth", [False] * len(faces))   # sombreado plano
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    obj.parent = parent
    return obj


def check_contract(root):
    objs = {o.name: o for o in root.children_recursive}
    missing = []
    for piece, mat_names in PIECES.items():
        obj = objs.get(piece)
        if obj is None or obj.type != "MESH":
            missing.append(piece)
            continue
        have = [m.name for m in obj.data.materials if m is not None]
        used = {obj.data.materials[p.material_index].name for p in obj.data.polygons}
        missing += [f"{piece}/{m}" for m in mat_names if m not in have or m not in used]
    if missing:
        raise RuntimeError("Faltan piezas o materiales del contrato con Godot: " + ", ".join(missing))


# De Blender (Z arriba) a Godot (Y arriba), como hace el exportador
def godot_point(obj, co):
    w = obj.matrix_world @ co
    return (w.x, w.z, -w.y)


def bounds(obj, material=None):
    low, high = [float("inf")] * 3, [float("-inf")] * 3
    mesh = obj.data
    idx = None if material is None else next(i for i, m in enumerate(mesh.materials) if m.name == material)
    verts = set()
    for poly in mesh.polygons:
        if idx is None or poly.material_index == idx:
            verts.update(poly.vertices)
    for v in verts:
        p = godot_point(obj, mesh.vertices[v].co)
        for k in range(3):
            low[k] = min(low[k], p[k])
            high[k] = max(high[k], p[k])
    return low, high


# Comprobación de 3.3 antes de exportar, en coordenadas de Godot: techo del módulo en y = 11 y pared derecha a ras de
# suelo en x = 14; el módulo, de z = 0 a 8
def check_axes(objs):
    module = objs["TunnelModule"]
    low, high = bounds(module, "M_TunnelShell")
    checks = [
        ("techo del tubo y", high[1], H, 1e-4),
        ("pared derecha x", high[0], W, 1e-4),
        ("pared izquierda x", low[0], -W, 1e-4),
        ("suelo y", low[1], 0.0, 1e-4),
        ("módulo z mín", low[2], 0.0, 1e-4),
        ("módulo z máx", high[2], MODULE, 1e-4),
        ("perímetro", PERIM, 42.239, 0.01),
    ]
    floor = [godot_point(module, v.co) for v in module.data.vertices]
    right = [p for p in floor if abs(p[1]) < 1e-6 and abs(p[0] - W) < 1e-4]
    if not right:
        checks.append(("vértice (14, 0) del perfil", 1.0, 0.0, 0.0))
    _, in_high = bounds(objs["TunnelMouthIn"], "M_TunnelEdge")
    out_low, _ = bounds(objs["TunnelMouthOut"], "M_TunnelEdge")
    checks += [("borde de la boca de entrada z", in_high[2], -0.02, 1e-4),
               ("borde de la boca de salida z", out_low[2], MOUTH + 0.02, 1e-4)]
    bad = [f"{n} = {v:.5f} (debe ser {w} ± {t})" for n, v, w, t in checks if abs(v - w) > t]
    if bad:
        raise RuntimeError("Medidas mal: " + "; ".join(bad))
    return checks


# ---------- Lectura del .glb exportado: que Godot reciba lo que se espera ----------

def read_glb(path):
    with open(path, "rb") as f:
        data = f.read()
    magic, _, _ = struct.unpack_from("<III", data, 0)
    if magic != 0x46546C67:
        raise RuntimeError(f"{path} no es un GLB")
    length, kind = struct.unpack_from("<II", data, 12)
    doc = json.loads(data[20:20 + length])
    off = 20 + length
    blen, _ = struct.unpack_from("<II", data, off)
    return doc, data[off + 8:off + 8 + blen]


def _accessor(doc, binary, index):
    acc = doc["accessors"][index]
    view = doc["bufferViews"][acc["bufferView"]]
    size = {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[acc["type"]]
    if acc["componentType"] != 5126:
        raise RuntimeError("Accesor que no es float")
    stride = view.get("byteStride", 4 * size)
    start = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
    return [struct.unpack_from(f"<{size}f", binary, start + k * stride) for k in range(acc["count"])]


def _node_matrix(node):
    t = Vector(node.get("translation", (0, 0, 0)))
    r = node.get("rotation", (0, 0, 0, 1))
    s = node.get("scale", (1, 1, 1))
    m = Quaternion((r[3], r[0], r[1], r[2])).to_matrix().to_4x4()
    m = Matrix.Translation(t) @ m @ Matrix.Diagonal((s[0], s[1], s[2], 1.0))
    return m


# Posiciones (con la transformación de sus nodos) y UV de cada pieza y material, tal como las leerá Godot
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
        for prim in doc["meshes"][node["mesh"]]["primitives"]:
            mat = doc["materials"][prim["material"]]["name"]
            pos = [tuple(m @ Vector(p)) for p in _accessor(doc, binary, prim["attributes"]["POSITION"])]
            uv = _accessor(doc, binary, prim["attributes"]["TEXCOORD_0"])
            out[(node["name"], mat)] = (pos, uv, doc["materials"][prim["material"]].get("doubleSided", False))
    return out


def check_glb(path):
    surfaces = glb_surfaces(path)
    bad = []
    for piece, mats in PIECES.items():
        for mat in mats:
            if (piece, mat) not in surfaces:
                bad.append(f"falta {piece}/{mat} en el GLB")
            elif not surfaces[(piece, mat)][2]:
                bad.append(f"{piece}/{mat} no es de dos caras")
    if not bad:
        pos, uv, _ = surfaces[("TunnelModule", "M_TunnelShell")]
        for p, t in zip(pos, uv):
            # Toda la superficie: UV = (u, y / 11); el suelo derecho (14, 0) con u = 0 y el techo con y / 11 = 1
            if abs(t[1] - p[1] / H) > 1e-4:
                bad.append(f"UV.y {t[1]:.4f} en y = {p[1]:.4f}")
                break
        top = max(range(len(pos)), key=lambda k: pos[k][1])
        if abs(pos[top][1] - H) > 1e-4 or abs(uv[top][0] - 0.5) > 1e-4:
            bad.append(f"techo en {pos[top]} con u = {uv[top][0]:.4f}")
        right = [k for k in range(len(pos)) if abs(pos[k][0] - W) < 1e-4 and abs(pos[k][1]) < 1e-4]
        if not right or any(abs(uv[k][0]) > 1e-6 for k in right):
            bad.append("el suelo derecho (14, 0) no tiene u = 0")
    if bad:
        raise RuntimeError("GLB mal: " + "; ".join(bad))


# ---------- Manifiesto (3.6) ----------

def r4(v):
    return [round(c, 4) for c in v]


def write_manifest(path, objs):
    pieces = []
    for name, mats in PIECES.items():
        obj = objs[name]
        low, high = bounds(obj)
        surfaces = []
        for k, mat in enumerate(mats):
            tris = sum(1 for p in obj.data.polygons if p.material_index == k)
            surfaces.append({"material": mat, "triangles": tris})
        pieces.append({"name": name, "triangles": len(obj.data.polygons), "surfaces": surfaces,
                       "box": {"min": r4(low), "max": r4(high)}})
    manifest = {
        "blender": bpy.app.version_string,
        "exported": datetime.date.today().isoformat(),
        "width": W,
        "height": H,
        "perimeter": round(PERIM, 4),
        "profilePoints": NP,
        "moduleLength": MODULE,
        "mouthLength": MOUTH,
        "materials": MATERIALS,
        "pieces": pieces,
    }
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
        f.write("\n")
    return manifest


# ---------- Capturas (3.7) ----------

def preview_materials(mats):
    for name, (color, strength) in PREVIEW.items():
        mat = mats[name]
        nodes = mat.node_tree.nodes
        bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.8
        if strength > 0:
            bsdf.inputs["Emission Color"].default_value = (*color, 1.0)
            bsdf.inputs["Emission Strength"].default_value = strength


def copy(obj, z, root, collection):
    c = bpy.data.objects.new(obj.name + "_Preview", obj.data)
    collection.objects.link(c)
    c.parent = root
    c.location = (0.0, 0.0, z)   # local del raíz: (x, y, z) de la maqueta
    return c


def camera_shot(scene, collection, root, path, eye, target, fov):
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


def render_previews(scene, mats, objs, out):
    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    preview_materials(mats)

    world = bpy.data.worlds.new("PreviewWorld")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.02, 0.025, 0.04, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    scene.world = world

    collection = bpy.data.collections.new("Preview")
    scene.collection.children.link(collection)
    root = io.empty("PreviewRoot", None, collection, rotation=(math.pi / 2, 0.0, 0.0))

    # Un trozo de túnel para las capturas: boca de entrada, 10 módulos y boca de salida (no se exporta)
    row = [copy(objs["TunnelMouthIn"], -MOUTH, root, collection)]
    row += [copy(objs["TunnelModule"], k * MODULE, root, collection) for k in range(10)]
    row.append(copy(objs["TunnelMouthOut"], 10 * MODULE, root, collection))
    lights = []
    for k in range(11):
        light = bpy.data.lights.new(f"PreviewLamp{k}", "POINT")
        light.energy = 2500.0
        light.shadow_soft_size = 1.0
        light.use_shadow = False
        lo = bpy.data.objects.new(f"PreviewLamp{k}", light)
        collection.objects.link(lo)
        lo.parent = root
        lo.location = (0.0, 6.0, -20.0 + k * 10.0)
        lights.append(lo)
    sun = bpy.data.lights.new("PreviewSun", "SUN")
    sun.energy = 3.0
    so = bpy.data.objects.new("PreviewSun", sun)
    collection.objects.link(so)
    so.parent = root
    so.matrix_basis = Matrix([list(r) for r in g.look_at((0.0, 0.0, 0.0), (-0.6, -1.0, 0.4))])

    folder = os.path.join(out, "previews")
    for obj in objs.values():
        obj.hide_render = True
    camera_shot(scene, collection, root, os.path.join(folder, f"{NAME}_inside.png"),
                (0.0, 1.5, 4.0), (0.0, 1.5, 60.0), 70)
    camera_shot(scene, collection, root, os.path.join(folder, f"{NAME}_mouth.png"),
                (0.0, 1.5, -MOUTH - 20.0), (0.0, 4.0, 10.0), 70)
    # Tres cuartos: solo el módulo, desde fuera
    for obj in row:
        obj.hide_render = True
    objs["TunnelModule"].hide_render = False
    camera_shot(scene, collection, root, os.path.join(folder, f"{NAME}_tq.png"),
                (-22.0, 16.0, -16.0), (0.0, 4.5, 4.0), 45)
    for obj in row:
        obj.hide_render = False
    return scene.render.engine


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def main():
    out = parse_out()
    os.makedirs(out, exist_ok=True)
    glb_path = os.path.join(ASSETS, f"{NAME}.glb")
    manifest_path = os.path.join(ASSETS, f"{NAME}.manifest.json")

    io.clear_file()
    scene = bpy.context.scene
    collection = scene.collection
    mats = make_materials()

    # Raíz girada +90° en X: un punto de la maqueta (x, y, z) queda en Blender en (x, −z, y) y vuelve a ser (x, y, z)
    # en glTF
    root = io.empty("TunnelPanels", None, collection, rotation=(math.pi / 2, 0.0, 0.0))
    objs = {
        "TunnelModule": piece_object("TunnelModule", build_module(), mats, root, collection),
        "TunnelMouthIn": piece_object("TunnelMouthIn", build_mouth(0.0), mats, root, collection),
        "TunnelMouthOut": piece_object("TunnelMouthOut", build_mouth(MOUTH), mats, root, collection),
    }
    bpy.context.view_layer.update()

    check_contract(root)
    checks = check_axes(objs)
    os.makedirs(ASSETS, exist_ok=True)
    manifest = write_manifest(manifest_path, objs)
    io.export_glb(glb_path, root)
    check_glb(glb_path)

    engine = render_previews(scene, mats, objs, out)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, f"{NAME}.blend"))

    print(f"[Tunnel] Blender {bpy.app.version_string} · capturas con {engine}")
    for name, value, want, tol in checks:
        print(f"[Tunnel] {name}: {value:.4f} (spec {want} ± {tol})")
    for piece in manifest["pieces"]:
        print(f"[Tunnel] {piece['name']}: {piece['triangles']} triángulos · caja {piece['box']['min']} → {piece['box']['max']}")
    print(f"[Tunnel] GLB {os.path.getsize(glb_path)} bytes · sha256 {sha256(glb_path)}")


if __name__ == "__main__":
    main()
