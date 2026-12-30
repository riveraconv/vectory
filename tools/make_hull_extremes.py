"""Saca los puntos extremos de los cascos 3D (spec docs/naves-8-movimiento.md, 3.9) y escribe scripts/Ship/HullExtremes.cs.

Para inclinaciones de -60 a 60 grados cada 6 y cabeceos de -10, -4, 0, 4 y 10, el vertice mas bajo de cada .glb, sin
repetir. Y otra lista, solo con los que faltan de costado y boca abajo (de 66 a 294 grados), para la vuelta de campana de un
siniestro (spec docs/naves-12-choques.md, 6). Hay que volver a ejecutarlo si cambia un casco (una prueba lo comprueba). Una nave nueva se anade a HULLS.

Uso, desde la raiz del repo:  python tools/make_hull_extremes.py
"""
import json
import math
import struct

HULLS = (("Vector", "vector"), ("Blade", "blade"), ("Hammer", "hammer"))
OUT = "scripts/Ship/HullExtremes.cs"
IDENTITY = [[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0]]


def node_matrix(node):
    if "matrix" in node:
        raise SystemExit("node with matrix: not supported")
    x, y, z, w = node.get("rotation", [0, 0, 0, 1])
    t = node.get("translation", [0, 0, 0])
    s = node.get("scale", [1, 1, 1])
    r = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
         [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
         [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]
    return [[r[i][k] * s[k] for k in range(3)] + [t[i]] for i in range(3)]


def multiply(a, b):
    return [[sum(a[i][k] * b[k][c] for k in range(3)) + (a[i][3] if c == 3 else 0) for c in range(4)] for i in range(3)]


def vertices(path):
    with open(path, "rb") as f:
        data = f.read()
    length = struct.unpack_from("<I", data, 12)[0]
    gltf = json.loads(data[20:20 + length])
    binary = data[28 + length:]
    points = set()

    def visit(index, parent):
        node = gltf["nodes"][index]
        m = multiply(parent, node_matrix(node))
        if "mesh" in node:
            for primitive in gltf["meshes"][node["mesh"]]["primitives"]:
                accessor = gltf["accessors"][primitive["attributes"]["POSITION"]]
                view = gltf["bufferViews"][accessor["bufferView"]]
                start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
                stride = view.get("byteStride", 12)
                for k in range(accessor["count"]):
                    p = struct.unpack_from("<3f", binary, start + k * stride)
                    points.add(tuple(round(sum(m[r][c] * p[c] for c in range(3)) + m[r][3], 4) + 0.0 for r in range(3)))
        for child in node.get("children", []):
            visit(child, m)

    for root in gltf["scenes"][gltf.get("scene", 0)]["nodes"]:
        visit(root, IDENTITY)
    return sorted(points)


def extremes(points, first=-60, last=60, known=()):
    found = []
    for roll in range(first, last + 1, 6):
        for pitch in (-10, -4, 0, 4, 10):
            cr, sr = math.cos(math.radians(roll)), math.sin(math.radians(roll))
            cp, sp = math.cos(math.radians(pitch)), math.sin(math.radians(pitch))
            lowest = min(points, key=lambda p: (p[0] * sr + p[1] * cr) * cp - p[2] * sp)
            if lowest not in found and lowest not in known:
                found.append(lowest)
    return found


def main():
    lines = ["using System.Numerics;", "", "namespace Vectory.Ship;", "",
             "// Puntos extremos de cada casco 3D, en los ejes de la nave (spec docs/naves-8-movimiento.md, 3.9): los que pueden quedar",
             "// más bajos al inclinarse. Lo escribe tools/make_hull_extremes.py a partir de los .glb: no se toca a mano.",
             "public static class HullExtremes", "{"]
    for i, (name, file) in enumerate(HULLS):
        points = vertices(f"assets/ships/hull_{file}.glb")
        found = extremes(points)
        rolled = extremes(points, 66, 294, found)
        print(name, len(found), len(rolled))
        if i:
            lines.append("")
        for title, chosen in ((name, found), (name + "Rolled", rolled)):
            if chosen is rolled:
                lines += ["", "\t// Los que faltan de costado y boca abajo"]
            lines += [f"\tpublic static readonly Vector3[] {title} =", "\t{"]
            lines += ["\t\tnew(" + ", ".join(f"{c:g}f" for c in p) + ")," for p in chosen]
            lines.append("\t};")
    lines += ["}", ""]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))


if __name__ == "__main__":
    main()
